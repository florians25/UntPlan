using System.Globalization;
using System.Text.Json;
using UntPlanWeb.Daten;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Abwesenheiten von Lehrkräften, die in der Vertretungsplanung bereits eingetragen sind (Absenzen aus UntPlan): Die Lehrkraft meldet sich dazu
/// passend, sofern sie nicht ausgenommen ist und kein simulierter Ausfall denselben Zeitraum schon abdeckt. Krankheit (bzw. ohne Grund) ergibt eine
/// Krankmeldung, Fortbildung, Exkursion, Klassenfahrt, Kammerprüfung oder Praktikumsbesuch eine Anfrage an die Vertretungsplanung, Urlaub,
/// Konferenz und Ähnliches gar nichts. Gesendet wird realistisch vor Beginn, aber nie vor dem Zeitpunkt, zu dem die Abwesenheit in UntPlanWeb
/// erstmals bekannt war (keine rückdatierten Meldungen). Wird die Abwesenheit verlängert, folgt eine Verlängerung; wird sie gelöscht, nichts mehr.
/// </summary>
public sealed partial class Schulsimulation
{
    /// <summary>Eingetragene Abwesenheit: Schultage, Stunden (Teil = nur ein Teil eines einzelnen Tages), Grund und Art der Meldung.</summary>
    public sealed record EingetrageneAbsenz(string Lehrer, List<DateOnly> Tage, int StundeVon, int StundeBis, bool Teil, string Grund, string Typ)
    {
        /// <summary>Aus einer Abwesenheitsmeldung der simulierten Lehrkraft übernommen (UntPlanWeb, „Absenzen*“), nicht von der Vertretungsplanung selbst eingetragen.</summary>
        public bool AusMeldung { get; init; }
        /// <summary>
        /// Von der Vertretungsplanung eingetragen, ab diesem Tag aber durch die Abwesenheitsmeldung der simulierten Lehrkraft verlängert (beim
        /// Übernehmen zusammengeführt); null: ganz eingetragen bzw. ganz gemeldet (<see cref="AusMeldung"/>).
        /// </summary>
        public DateOnly? GemeldetAb { get; init; }
        /// <summary>Tage, die die Vertretungsplanung selbst eingetragen hat (ohne die aus Meldungen der Simulation).</summary>
        public List<DateOnly> PlanTage => AusMeldung ? new() : GemeldetAb is { } g ? Tage.Where(t => t < g).ToList() : Tage;
        public DateOnly Von => Tage[0];
        public DateOnly Bis => Tage[^1];
    }

    private const string GesehenSchluessel = "simulation.absenzen";

    /// <summary>Art der Meldung zum Grund: krank, kind, arzt, op, reha (Krankmeldung), eine Anliegenart (Anfrage) oder leer (keine Meldung).</summary>
    public static string AbsenzTyp(string? grund)
    {
        var g = (grund ?? "").Trim().ToLowerInvariant();
        if (g.Length == 0) return "krank";
        bool Hat(params string[] w) => w.Any(x => g.Contains(x, StringComparison.Ordinal));
        if (Hat("urlaub", "beurlaub", "elternzeit", "mutterschutz", "dienstbefreiung", "freistellung", "privat", "konferenz", "sitzung", "personalrat", "abordnung", "teilzeit", "sabbat")) return "";
        if (Hat("fortbildung", "dienstreise", "seminar", "tagung", "lehrgang", "schulung", "qualifizierung")) return "fortbildung";
        if (Hat("klassenfahrt", "studienfahrt", "kursfahrt", "austausch", "skifahrt")) return "klassenfahrt";
        if (Hat("exkursion", "unterrichtsgang", "wandertag", "ausflug", "besichtigung", "museum", "theater")) return "exkursion";
        if (Hat("kammer", "ihk", "hwk", "prüfungsausschuss", "pruefungsausschuss")) return "kammer";
        if (Hat("praktikum", "betriebsbesuch")) return "praktikum";
        if (Hat("kind")) return "kind";
        if (Hat("arzt", "termin")) return "arzt";
        if (Hat("reha", "kur")) return "reha";
        if (Hat("operation", " op", "op ", "krankenhaus", "klinik") || g == "op") return "op";
        if (Hat("krank", "au", "erkält", "erkaelt", "unfall", "infekt", "dienstunf")) return "krank";
        return "";
    }

    /// <summary>Lehrkraft, Zeitraum und Zeitpunkt der Abwesenheitsmeldungen der simulierten Konten (offen bzw. schon übernommen).</summary>
    private Dictionary<string, List<(DateOnly Von, DateOnly Bis, DateTime Erstellt)>> SimulierteAbwesenheitsmeldungen()
    {
        var res = new Dictionary<string, List<(DateOnly, DateOnly, DateTime)>>(Ci);
        foreach (var (l, v, b, e) in _db.Liste($"SELECT lehrer, von, bis, erstellt FROM rueckmeldungen WHERE typ = 'absenz' AND benutzer_id IN {SimKonten}",
                     r => (r.TextOderNull("lehrer") ?? "", r.TextOderNull("von") ?? "", r.TextOderNull("bis") ?? "", r.TextOderNull("erstellt") ?? "")))
            if (l.Length > 0 && DateOnly.TryParse(v, CultureInfo.InvariantCulture, out var von) && DateOnly.TryParse(b.Length > 0 ? b : v, CultureInfo.InvariantCulture, out var bis))
            {
                if (!res.TryGetValue(l, out var liste)) res[l] = liste = new();
                liste.Add((von, bis, DateTime.TryParse(e, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.MinValue));
            }
        return res;
    }

    /// <summary>
    /// Herkunft einer eingetragenen Abwesenheit: erst nach einer Abwesenheitsmeldung der simulierten Lehrkraft bekannt geworden (ganz aus der
    /// Meldung, <see cref="EingetrageneAbsenz.AusMeldung"/>), oder vorher eingetragen und erst durch eine Meldung verlängert (die Übernahme führt die
    /// anschließende Meldung mit der vorhandenen Absenz zusammen, <see cref="EingetrageneAbsenz.GemeldetAb"/>). Ein Ende stammt aus einer Meldung, wenn
    /// eine vorher abgeschickte Meldung diesen Tag umfasst; eine Meldung zu einer schon eingetragenen Abwesenheit ändert nichts.
    /// </summary>
    private EingetrageneAbsenz Herkunft(EingetrageneAbsenz x, Dictionary<string, List<(DateOnly Von, DateOnly Bis, DateTime Erstellt)>> gemeldet)
    {
        if (!gemeldet.TryGetValue(x.Lehrer, out var l)) return x;
        var meldungen = l.Where(m => m.Von <= x.Bis && m.Bis >= x.Von).ToList();
        if (meldungen.Count == 0) return x;
        if (GesehenAm(x.Lehrer, x.Von) >= meldungen.Min(m => m.Erstellt)) return x with { AusMeldung = true };
        var praefix = GesehenKey(x.Lehrer, x.Von) + "|";
        var enden = Gesehen().Where(g => g.Key.StartsWith(praefix, StringComparison.OrdinalIgnoreCase))
            .Select(g => (Bis: DateOnly.TryParse(g.Key[praefix.Length..], CultureInfo.InvariantCulture, out var b) ? b : x.Bis, Zeit: g.Value))
            .Append((x.Bis, GesehenAm(x.Lehrer, x.Von, x.Bis))).ToList();
        var eingetragenBis = x.Von.AddDays(-1);
        foreach (var (bis, zeit) in enden)
            if (!meldungen.Any(m => m.Erstellt <= zeit && m.Von <= bis && m.Bis >= bis) && bis > eingetragenBis) eingetragenBis = bis;
        if (eingetragenBis >= x.Bis) return x;
        return eingetragenBis < x.Von ? x with { AusMeldung = true } : x with { GemeldetAb = x.Tage.First(t => t > eingetragenBis) };
    }

    /// <summary>Lehrer-Absenzen aus UntPlan als eingetragene Abwesenheiten (nur Schultage, ohne ausgenommene Lehrkräfte).</summary>
    public static List<EingetrageneAbsenz> EingetrageneAbsenzen(Stand s, HashSet<DateOnly> schultage, HashSet<string> ausgenommen)
    {
        var res = new List<EingetrageneAbsenz>();
        foreach (var a in s.Paket.Absenzen.Where(a => a.Art == "lehrer" && a.Element.Length > 0 && !ausgenommen.Contains(a.Element)))
        {
            if (!DateOnly.TryParse(a.Von, CultureInfo.InvariantCulture, out var von) || !DateOnly.TryParse(a.Bis.Length > 0 ? a.Bis : a.Von, CultureInfo.InvariantCulture, out var bis) || bis < von) continue;
            var tage = Enumerable.Range(0, bis.DayNumber - von.DayNumber + 1).Select(i => von.AddDays(i)).Where(schultage.Contains).ToList();
            if (tage.Count == 0) continue;
            var stundeVon = Math.Max(1, a.StundeVon);
            var stundeBis = a.StundeBis is > 0 and < 20 && a.StundeBis >= stundeVon ? a.StundeBis : 99;
            var teil = tage.Count == 1 && von == bis && (stundeVon > 1 || stundeBis < 7);
            var kuerzel = s.Lehrer.TryGetValue(a.Element, out var l) ? l.Kurz : a.Element;
            res.Add(new(kuerzel, tage, stundeVon, stundeBis, teil, a.Grund ?? "", AbsenzTyp(a.Grund)));
        }
        return res;
    }

    /// <summary>
    /// Simulierte und eingetragene Ausfälle zusammenführen: Ein simulierter Ausfall, der vor bzw. am selben Tag wie die eingetragene Abwesenheit
    /// beginnt, bleibt (die Abwesenheit wurde zu ihm eingetragen); ein später beginnender, überlappender wird verworfen. Ist die eingetragene
    /// Abwesenheit keine Krankheit (Fortbildung, Urlaub, Klassenfahrt …), gilt sie: Ein simulierter Ausfall am selben Tag entfällt, ein früher
    /// beginnender endet davor. Eingetragene Krankheiten ohne bleibenden simulierten Ausfall werden als Ausfall ergänzt.
    /// </summary>
    public static List<Ausfall> Einarbeiten(long seed, List<Ausfall> simuliert, List<EingetrageneAbsenz> eingetragen, out List<EingetrageneAbsenz> eigene)
    {
        eigene = new();
        if (eingetragen.Count == 0) return simuliert;
        bool Ueberlappt(Ausfall x, EingetrageneAbsenz e) => Ci.Equals(x.Lehrer, e.Lehrer) && x.Tage.Any(e.Tage.Contains);
        // aus der eigenen Abwesenheitsmeldung übernommen: simulierte Ausfälle bleiben (Rückfall, obwohl die Absenz wegen einer zu langen Meldung noch läuft);
        // ebenso über die Tage, um die eine eigene Meldung eine eingetragene Abwesenheit verlängert hat
        var res = simuliert.Where(x => !eingetragen.Any(e => Ci.Equals(x.Lehrer, e.Lehrer) && x.Tage.Any(e.PlanTage.Contains) && (x.Von > e.Von || x.Von == e.Von && !Krankheit(e))))
            .Select(x => x with { Tage = x.Tage.Where(t => !eingetragen.Any(e => Ci.Equals(x.Lehrer, e.Lehrer) && !Krankheit(e) && e.PlanTage.Count > 0 && e.PlanTage[0] > x.Von && t >= e.PlanTage[0]
                && x.Tage.Any(e.PlanTage.Contains))).ToList() }).Where(x => x.Tage.Count > 0).ToList();
        foreach (var eintrag in eingetragen.OrderBy(x => x.Von).ThenBy(x => x.Lehrer, StringComparer.Ordinal))
        {
            var e = eintrag;
            if (eigene.Any(x => Ci.Equals(x.Lehrer, e.Lehrer) && x.Tage.Any(e.Tage.Contains))) continue;
            if (res.Any(x => Ueberlappt(x, e)))
            {
                // eigene Meldung, beim Übernehmen mit einer davor eingetragenen Abwesenheit zusammengeführt (Verlängerung): der eingetragene Teil
                // bleibt als eigener Abschnitt (der simulierte schließt daran an, siehe Verketten), sonst fiele er weg und der simulierte Ausfall sähe
                // wie eine neue Erkrankung aus
                var plan = e.PlanTage;
                if (e.Teil || plan.Count == 0 || plan.Count == e.Tage.Count || res.Any(x => Ci.Equals(x.Lehrer, e.Lehrer) && x.Tage.Any(plan.Contains))) continue;
                e = e with { Tage = plan, GemeldetAb = null };
            }
            eigene.Add(e);
            if (e.Typ.Length == 0 || Anliegenarten.Any(a => a.Id == e.Typ)) continue;
            var z = Zufall.Fuer(seed, "ein", e.Lehrer, e.Von);
            var n = e.Tage.Count;
            var id = e.Teil ? (e.Typ == "kind" ? "kita" : "arzt")
                : e.Typ is "kind" or "op" or "reha" ? e.Typ
                : e.Typ == "arzt" ? "facharzt"
                : n == 1 ? z.Wahl(new[] { "erkaeltung", "fieber", "magen", "migraene" })
                : n <= 3 ? z.Wahl(new[] { "erkaeltung", "fieber", "infekt" })
                : n <= 6 ? z.Wahl(new[] { "infekt", "ruecken" })
                : n <= 8 ? z.Wahl(new[] { "unfall", "infekt" }) : z.Wahl(new[] { "op", "langzeit" });
            var art = Ausfallarten.First(a => a.Id == id);
            // ganztägiger Arzttermin: wie ein Termin, aber für den ganzen Tag
            res.Add(new Ausfall(e.Lehrer, art, e.Tage, art.Teil ? e.StundeVon : 0, art.Teil ? e.StundeBis : 0) { Eingetragen = true });
        }
        return res;
    }

    /// <summary>Eingetragene Abwesenheit wegen Krankheit, eines kranken Kindes, eines Arzttermins, einer Operation bzw. Reha (sonst Dienstliches bzw. Urlaub).</summary>
    private static bool Krankheit(EingetrageneAbsenz e) => e.Typ is "krank" or "kind" or "arzt" or "op" or "reha";

    // ------------------------------------------------------------------------------------------ erstmals bekannt

    private Dictionary<string, DateTime>? _gesehen;

    private Dictionary<string, DateTime> Gesehen()
    {
        if (_gesehen is { } g) return g;
        var res = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var json = _einstellungen.Lesen(GesehenSchluessel);
            if (!string.IsNullOrEmpty(json))
                foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new())
                    if (DateTime.TryParse(v, Inv, DateTimeStyles.None, out var t)) res[k] = t;
        }
        catch (JsonException) { }
        return _gesehen = res;
    }

    private static string GesehenKey(string lehrer, DateOnly von, DateOnly? bis = null) => bis is { } b ? $"{lehrer}|{von:yyyy-MM-dd}|{b:yyyy-MM-dd}" : $"{lehrer}|{von:yyyy-MM-dd}";

    /// <summary>Zeitpunkt, zu dem die Abwesenheit (bzw. dieses Ende) erstmals bekannt war; unbekannt: jetzt.</summary>
    private DateTime GesehenAm(string lehrer, DateOnly von, DateOnly? bis = null) =>
        Gesehen().TryGetValue(GesehenKey(lehrer, von, bis), out var t) ? t : _uhr.Jetzt;

    /// <summary>Eingetragene Abwesenheiten vermerken, sobald sie bekannt sind (Beginn und jedes neue Ende).</summary>
    private void AbsenzenVermerken(Stand s, Simulationseinstellungen e, DateTime jetzt)
    {
        var g = Gesehen();
        var neu = false;
        var tage = new HashSet<DateOnly>();
        foreach (var a in s.Paket.Absenzen.Where(a => a.Art == "lehrer"))
            if (DateOnly.TryParse(a.Von, CultureInfo.InvariantCulture, out var v) && DateOnly.TryParse(a.Bis.Length > 0 ? a.Bis : a.Von, CultureInfo.InvariantCulture, out var b))
                for (var d = v; d <= b && d <= v.AddDays(120); d = d.AddDays(1)) tage.Add(d);
        foreach (var a in EingetrageneAbsenzen(s, tage.Where(d => !_plan.Frei(s, d).Frei).ToHashSet(), Ausgenommen(e).ToHashSet(Ci)))
            foreach (var k in new[] { GesehenKey(a.Lehrer, a.Von), GesehenKey(a.Lehrer, a.Von, a.Bis) })
                if (g.TryAdd(k, jetzt)) neu = true;
        if (!neu) return;
        // ältere Einträge (Beginn vor mehr als einem Jahr) verwerfen
        foreach (var k in g.Where(x => x.Value < jetzt.AddDays(-400)).Select(x => x.Key).ToList()) g.Remove(k);
        _einstellungen.Schreiben(GesehenSchluessel, JsonSerializer.Serialize(g.ToDictionary(x => x.Key, x => Zeit(x.Value))));
    }

    /// <summary>Frühestes bekanntes Ende der eingetragenen Abwesenheit (das in der Erstmeldung genannte), höchstens das aktuelle.</summary>
    private DateOnly ErstesEnde(Ausfall a)
    {
        var praefix = GesehenKey(a.Lehrer, a.Von) + "|";
        var bekannt = Gesehen().Where(x => x.Key.StartsWith(praefix, StringComparison.OrdinalIgnoreCase))
            .Select(x => (Zeit: x.Value, Bis: DateOnly.TryParse(x.Key[praefix.Length..], CultureInfo.InvariantCulture, out var b) ? b : a.Bis))
            .OrderBy(x => x.Zeit).ThenBy(x => x.Bis).ToList();
        // ohne anschließende Abschnitte (siehe Verketten): die kommen als eigene Verlängerung
        var eigene = a.EigeneTage;
        var ende = bekannt.Count > 0 ? bekannt[0].Bis : eigene[^1];
        return eigene.LastOrDefault(t => t <= ende, a.Von);
    }

    // ------------------------------------------------------------------------------------------ Anfragen zu eingetragenen Abwesenheiten

    /// <summary>Anliegen (Fortbildung, Exkursion, Klassenfahrt …) zu eingetragenen Abwesenheiten, rechtzeitig vor Beginn und nie vor dem Bekanntwerden.</summary>
    private List<Anliegen> EingetrageneAnliegen(Stand s, Weltstand w)
    {
        var res = new List<Anliegen>();
        foreach (var e in w.Eingetragen.Where(x => Anliegenarten.Any(a => a.Id == x.Typ)))
        {
            var art = Anliegenarten.First(a => a.Id == e.Typ);
            var z = Zufall.Fuer(w.Seed, "vpe", e.Lehrer, e.Von);
            var ideal = Um(e.Von.AddDays(-z.Zahl(art.VorlaufMin, Math.Max(art.VorlaufMin, Math.Min(art.VorlaufMax, 21)))), z.Zahl(13 * 60, 20 * 60 + 30));
            var gesehen = GesehenAm(e.Lehrer, e.Von).AddMinutes(z.Zahl(10, 90));
            var zeit = ideal > gesehen ? ideal : gesehen;
            // spätestens am Vorabend; wer erst danach bekannt wird, meldet nichts mehr (keine rückdatierte Ankündigung)
            if (zeit > Um(e.Von.AddDays(-1), 20 * 60 + 30)) continue;
            var stunden = Unterrichtsstunden(s, e.Lehrer, e.Tage);
            var klasse = stunden.GroupBy(x => x.Klassen.Split('/')[0]).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            if (art.Id is "exkursion" or "klassenfahrt" && klasse.Length == 0) continue;
            // nur freie Tage betroffen: keine Meldung
            if (stunden.Count == 0) continue;
            var betroffen = (art.Id is "exkursion" or "klassenfahrt" ? stunden.Where(x => !x.Klassen.Split('/').Contains(klasse)) : stunden)
                .Where(b => !KlassenUnterwegs(s, w, b)).ToList();
            res.Add(new Anliegen(e.Lehrer, zeit, art, e.Tage, 0, 0, betroffen) { Klasse = klasse, Eingetragen = true });
        }
        return res;
    }
}
