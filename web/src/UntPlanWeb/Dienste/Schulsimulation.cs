using System.Globalization;
using System.Text;
using System.Text.Json;
using UntPlan.Web.Contracts;
using UntPlanWeb.Daten;

namespace UntPlanWeb.Dienste;

/// <summary>Einstellungen der Schulsimulation (Administration → Schulbetrieb simulieren).</summary>
public sealed record Simulationseinstellungen
{
    public bool Aktiv { get; init; }
    /// <summary>Beginn der Simulation (yyyy-MM-dd HH:mm): vorher liegende Stunden werden nicht nachgetragen.</summary>
    public string Start { get; init; } = "";
    /// <summary>Startwert des Zufalls (je Installation), damit Abläufe nach einem Neustart gleich bleiben.</summary>
    public long Seed { get; init; }
    /// <summary>Lehrkräfte (Kürzel), für die keine Automatik läuft (z. B. die Schulleitung, die selbst einträgt). null = Konten der Schulleitung bzw. Administration.</summary>
    public List<string>? Ausgenommen { get; init; }
    /// <summary>
    /// Frühere Einstellung „Fächer ohne Prüfungen“: gilt nur noch, solange keine Prüfungsfächer festgelegt sind (Vorbelegung der Listen unten).
    /// </summary>
    public List<string> OhnePruefung { get; init; } = Schulsimulation.StandardOhnePruefung.ToList();
    /// <summary>Fächer (Kürzel) mit Klassenarbeiten in der Sekundarstufe I. null = Deutsch, Mathematik, Englisch und zweite Fremdsprache.</summary>
    public List<string>? PruefungSekI { get; init; }
    /// <summary>Fächer (Kürzel) mit Prüfungen in der Oberstufe (EF, Q1, Q2) und in den Bildungsgängen des Berufskollegs. null = alle Unterrichtsfächer außer den Ausnahmen (Sport, Religion, Kunst, Musik …).</summary>
    public List<string>? PruefungSekII { get; init; }
    /// <summary>Weitere Aktionen der Lehrkräfte: Raumänderungen, Lehrstoff vorab, Hinweise an die Klasse.</summary>
    public bool Lehreraktionen { get; init; } = true;
    /// <summary>Anteil der Prüfungen (Prozent), für die die Lehrkraft einen eigenen Prüfungsraum festlegt (Oberstufe; in der Sek I seltener).</summary>
    public int Klausurraumanteil { get; init; } = 30;
    /// <summary>Räume (Kürzel), die als Prüfungsraum gewählt werden dürfen; leer = Automatik nach Raumart und Größe.</summary>
    public List<string> Klausurraeume { get; init; } = new();
    /// <summary>Räume (Kürzel), die die Simulation nie bucht (Raumänderungen, Prüfungsräume), z. B. Aula, Lehrerzimmer, Verwaltung.</summary>
    public List<string> RaeumeAusgeschlossen { get; init; } = new();
    public bool Klassenbuch { get; init; } = true;
    public bool Abwesenheiten { get; init; } = true;
    public bool Entschuldigungen { get; init; } = true;
    public bool Krankmeldungen { get; init; } = true;
    /// <summary>
    /// Krankmeldungen nur am Vorabend: Alle Meldungen der Lehrkräfte, die die Vertretungsplanung betreffen (Krankmeldung, Verlängerung, später
    /// kommen, nachgereichtes Ende, Gesundmeldung, „Abwesenheit melden“), kommen an Schultagen zwischen 16:00 und 22:30 Uhr bzw. an einem freien Tag davor,
    /// nie am Morgen oder während des Unterrichts. Ausfälle, die erst am Tag selbst entstehen (im Lauf des Vormittags nach Hause, Anruf der
    /// Kita), gibt es dann nicht; akute Erkrankungen werden am Abend davor gemeldet.
    /// </summary>
    public bool KrankmeldungenNurAbends { get; init; } = true;
    public bool Pruefungen { get; init; } = true;
    public bool Sprechtag { get; init; } = true;
    /// <summary>Simulierte Lehrkräfte antworten auf Mitteilungen von Benutzern (Rückfragen der Vertretungsplanung).</summary>
    public bool Antworten { get; init; } = true;
    /// <summary>Klassentermine im Klassenbuch: Exkursion, Klassen- und Studienfahrt, Praktikum, Wandertag, Sportfest, Projekttage, Unterrichtsgänge.</summary>
    public bool Klassentermine { get; init; } = true;
    /// <summary>Weitere Anliegen der Lehrkräfte an die Verteilerliste (Exkursion, Fortbildung, Stundentausch, Raumanfrage …).</summary>
    public bool Anfragen { get; init; } = true;
    /// <summary>Name der Verteilerliste im Mitteilungsmodul, an die die Lehrkräfte ihre Krankmeldungen schicken.</summary>
    public string Verteiler { get; init; } = "Vertretung";
    /// <summary>Intensität (Fehlquoten, Anteile, Häufigkeiten); null = Standardwerte.</summary>
    public Simulationsintensitaet? Intensitaet { get; init; }
    /// <summary>Intensität mit Standardwerten.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Simulationsintensitaet I => Intensitaet ?? new();
}

/// <summary>Ergebnis eines Simulationslaufs.</summary>
public sealed record Simulationslauf(int Ausgefuehrt, int Uebersprungen, string Bis);

/// <summary>
/// Schulsimulation („Schulbetrieb simulieren“): Simulierte Lehrkräfte, Klassenleitungen und Erziehungsberechtigte arbeiten im Hintergrund wie im
/// echten Schulbetrieb, damit die Schulleitung realistisch mit UntPlanWeb arbeiten kann.
/// <list type="bullet">
/// <item>Klassenbuch: je gehaltener Stunde Abwesenheitskontrolle (kurz nach Stundenbeginn), Lehrstoff mit gelegentlicher Hausaufgabe (nach Stundenende bis
///   abends, selten erst Tage später, selten nie) und gelegentliche Klassenbucheinträge. Fehlende Schüler*innen sind über mehrere Tage krank
///   (keine zufälligen Einzelstunden), Arzttermine betreffen einzelne Stunden, Verspätungen gibt es nur in der 1. bis 3. Stunde.</item>
/// <item>Entschuldigungen: Die Klassenleitung entschuldigt unregelmäßig mit einigen Tagen Verzug, mit Begründung und Nachweis; manches bleibt offen bzw. unentschuldigt.</item>
/// <item>Krankmeldungen: Lehrkräfte melden sich bei der Verteilerliste „Vertretung“ krank (Erkältung bis längerer Ausfall, meist eine kurze Meldung je Ausfall, selten eine Verlängerung bzw. Rückmeldung bei früherer Rückkehr),
///   je Schultag im Mittel etwa eine neue Meldung, höchstens zwei (unabhängig von der Größe des Kollegiums), gelegentlich ein längerer Ausfall über mehrere Wochen, wenige Lehrkräfte gleichzeitig, meist nachmittags oder abends, manchmal nachts bzw. früh morgens (mit „Krankmeldungen nur am Vorabend“ nur zwischen 16:00 und 22:30 Uhr bzw. an freien Tagen). Ein Teil meldet sich zusätzlich
///   über „Abwesenheit melden“ (teils unsauber: doppelt, überlappend, über freie Tage, nachträglich, früher zurück), was UntPlan als Absenz übernimmt;
///   sonst trägt die Schulleitung die Absenz selbst ein. Krankheitsneigung schief verteilt mit Ausreißern, Ansteckung unter engen Kontakten.</item>
/// <item>Prüfungen: je Klasse und Fach genau eine Klassenarbeit bzw. Klausur im Halbjahr (nicht in Sport, Religion, Kunst, Musik …), höchstens zwei je Woche
///   und eine je Tag, einige Wochen im Voraus eingetragen.</item>
/// <item>Sprechtag: Einladungen der Lehrkräfte und Buchungen der Erziehungsberechtigten in den Anmeldephasen.</item>
/// </list>
/// Alle Einträge laufen über die Dienste wie bei echten Benutzern (Rechte, Einstellungen, Historie) und stammen von eigenen, gesperrten Konten
/// (<see cref="KontoPraefix"/>), über die sie sich vollständig entfernen lassen. Ausgenommene Lehrkräfte (Standard: Schulleitung) bleiben unberührt.
/// Der Zufall ist je Ereignis fest (Startwert der Installation), ausgeführte Ereignisse werden vermerkt: Ein Neustart holt nach, ohne doppelt einzutragen.
/// </summary>
public sealed partial class Schulsimulation : BackgroundService
{
    public const string KontoPraefix = "sim~";
    private const string EinstellungSchluessel = "simulation.einstellungen", StandSchluessel = "simulation.stand";
    /// <summary>Höchstens so weit wird nach einer Pause nachgeholt.</summary>
    public static readonly TimeSpan Nachholen = TimeSpan.FromDays(14);
    public static readonly string[] StandardOhnePruefung = { "SP", "KR", "ER", "PPL", "KU", "MU", "FÖ", "BER", "KL", "SU", "NW", "GL" };
    /// <summary>Vorbelegung der Klassenarbeitsfächer in der Sekundarstufe I: Deutsch, Mathematik, Englisch und zweite Fremdsprache.</summary>
    public static readonly string[] StandardSekI = { "D", "M", "E", "F", "L", "S" };

    /// <summary>Wirksame Prüfungsfächer (Sek I, Sek II): festgelegte Listen bzw. die Vorbelegung aus den Fächern des Pakets (frühere Ausnahmen berücksichtigt).</summary>
    public static (HashSet<string> SekI, HashSet<string> SekII) Pruefungsfaecher(Stand? s, Simulationseinstellungen e)
    {
        var faecher = (s?.Paket.Elemente.Faecher ?? new()).Select(f => f.Kurz).Where(k => k.Length > 0).ToList();
        var ohne = (e.OhnePruefung ?? new()).Concat(StandardOhnePruefung).ToHashSet(Ci);
        var sekI = e.PruefungSekI ?? faecher.Where(f => StandardSekI.Contains(f, Ci) && !(e.OhnePruefung ?? new()).Contains(f, Ci)).ToList();
        // Sek II und Berufskolleg: alle Unterrichtsfächer außer Sport, Religion, Klassenleitung, Förderung und ähnlichen (auch allgemeine und berufliche Fächer des Berufskollegs)
        var ohneGruppe = new HashSet<string> { "sport", "religion", "klassenleitung", "koerper", "foerder", "musik", "kunst", "berufsorientierung" };
        string? Name(string k) => s?.Faecher.TryGetValue(k, out var f) == true ? f.Name : null;
        var sekII = e.PruefungSekII ?? faecher.Where(f => !ohne.Contains(f) && Zuordnung(f, Name(f)) is { } g && !ohneGruppe.Contains(g.Id)).ToList();
        return (sekI.ToHashSet(Ci), sekII.ToHashSet(Ci));
    }
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture, De = new("de-DE");
    private static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Wochentage = { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };

    private readonly Db _db;
    private readonly Uhr _uhr;
    private readonly Einstellungen _einstellungen;
    private readonly Paketdienst _paket;
    private readonly Plandienst _plan;
    private readonly Klassenbuchdienst _kb;
    private readonly Entschuldigungsdienst _ent;
    private readonly Mitteilungsdienst _mit;
    private readonly Benutzerdienst _bd;
    private readonly Rueckmeldungsdienst _rm;
    private readonly Listendienst _listen;
    private readonly Verwaltungsdienst _vw;
    private readonly Sprechtagdienst _st;
    private readonly ILogger<Schulsimulation> _log;
    private readonly object _sperre = new();

    public Schulsimulation(Db db, Uhr uhr, Einstellungen einstellungen, Paketdienst paket, Plandienst plan, Klassenbuchdienst kb, Entschuldigungsdienst ent,
        Mitteilungsdienst mit, Benutzerdienst bd, Rueckmeldungsdienst rm, Listendienst listen, Verwaltungsdienst vw, Sprechtagdienst st, ILogger<Schulsimulation> log)
    {
        _db = db; _uhr = uhr; _einstellungen = einstellungen; _paket = paket; _plan = plan; _kb = kb; _ent = ent; _mit = mit; _bd = bd; _rm = rm;
        _listen = listen; _vw = vw; _st = st; _log = log;
        AuftraegeLaden();
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(45), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try { if (Laden().Aktiv) Lauf(); }
            catch (Exception ex) { _log.LogWarning(ex, "Schulsimulation: Lauf fehlgeschlagen"); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
        }
    }

    // ------------------------------------------------------------------------------------------ Einstellungen

    public Simulationseinstellungen Laden()
    {
        var json = _einstellungen.Lesen(EinstellungSchluessel);
        if (string.IsNullOrEmpty(json)) return new();
        try { return JsonSerializer.Deserialize<Simulationseinstellungen>(json, Json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    /// <summary>Ausgenommene Lehrkräfte: gespeicherte Liste bzw. die Kürzel der Konten von Schulleitung und Administration.</summary>
    public List<string> Ausgenommen(Simulationseinstellungen e) => e.Ausgenommen ?? _bd.Alle()
        .Where(b => b.Rolle is Rollen.Admin or Rollen.Leitung && b.Element.Length > 0).Select(b => b.Element).Distinct(Ci).ToList();

    /// <summary>Einstellungen speichern. Beim Einschalten beginnt die Simulation jetzt (neuer Startwert) und die Verteilerliste wird bei Bedarf angelegt.</summary>
    public Simulationseinstellungen Speichern(Benutzer ich, Simulationseinstellungen neu)
    {
        if (!ich.IstAdmin) throw new UnauthorizedAccessException("Nur für die Administration.");
        lock (_sperre)
        {
            var alt = Laden();
            var verteiler = string.IsNullOrWhiteSpace(neu.Verteiler) ? "Vertretung" : neu.Verteiler.Trim();
            if (verteiler.Length > 100) throw new ArgumentException("Der Name der Verteilerliste ist zu lang.");
            var e = neu with
            {
                Verteiler = verteiler,
                Ausgenommen = neu.Ausgenommen?.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(Ci).ToList() ?? alt.Ausgenommen ?? Ausgenommen(alt),
                OhnePruefung = neu.OhnePruefung is null ? alt.OhnePruefung : neu.OhnePruefung.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(Ci).ToList(),
                Klausurraumanteil = Math.Clamp(neu.Klausurraumanteil, 0, 100),
                Klausurraeume = Liste(neu.Klausurraeume) ?? new(),
                RaeumeAusgeschlossen = Liste(neu.RaeumeAusgeschlossen) ?? new(),
                PruefungSekI = Liste(neu.PruefungSekI) ?? alt.PruefungSekI,
                PruefungSekII = Liste(neu.PruefungSekII) ?? alt.PruefungSekII,
                Start = alt.Start, Seed = alt.Seed,
                Intensitaet = (neu.Intensitaet ?? alt.Intensitaet)?.Begrenzt(),
            };
            if (e.Aktiv && (!alt.Aktiv || alt.Start.Length == 0))
            {
                e = e with { Start = _uhr.Jetzt.ToString("yyyy-MM-dd HH:mm", Inv), Seed = alt.Seed != 0 ? alt.Seed : Random.Shared.NextInt64(1, long.MaxValue) };
                _einstellungen.Schreiben(StandSchluessel, e.Start);
                VerteilerAnlegen(ich, verteiler);
            }
            _einstellungen.Schreiben(EinstellungSchluessel, JsonSerializer.Serialize(e, Json));
            _cache.Clear();
            _tageCache.Clear();
            return e;
        }
    }

    private static List<string>? Liste(List<string>? l) => l?.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(Ci).ToList();

    /// <summary>Verteilerliste der Krankmeldungen anlegen (Schulleitung und Administration), falls es noch keine Liste dieses Namens gibt.</summary>
    private void VerteilerAnlegen(Benutzer ich, string name)
    {
        if (Verteilerliste(name) is not null) return;
        try { _mit.ListeSpeichern(ich, _paket.Aktuell, null, name, new[] { "gruppe:leitung" }); }
        catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException) { _log.LogInformation("Schulsimulation: Verteilerliste nicht angelegt ({Fehler})", ex.Message); }
    }

    private (int Besitzer, List<string> Mitglieder)? Verteilerliste(string name) => _db.Liste(
        "SELECT besitzer_id, mitglieder FROM mitteilung_listen WHERE name = @n COLLATE NOCASE ORDER BY id",
        r => ((int Besitzer, List<string> Mitglieder)?)(r.Zahl("besitzer_id"), JsonSerializer.Deserialize<List<string>>(r.Text("mitglieder")) ?? new List<string>()),
        Db.P("@n", name)).FirstOrDefault();

    /// <summary>Stand für die Verwaltungsseite: Einstellungen, Lehrkräfte und Fächer zur Auswahl, Anzahl der simulierten Einträge.</summary>
    public object Status()
    {
        var e = Laden();
        var s = _paket.Aktuell;
        int Zahl(string sql) => Convert.ToInt32(_db.Wert(sql) ?? 0);
        const string Konten = "(SELECT id FROM benutzer WHERE login LIKE 'sim~%')";
        return new
        {
            einstellungen = e with
            {
                Ausgenommen = Ausgenommen(e),
                PruefungSekI = Pruefungsfaecher(s, e).SekI.Order(StringComparer.Ordinal).ToList(),
                PruefungSekII = Pruefungsfaecher(s, e).SekII.Order(StringComparer.Ordinal).ToList(),
                Intensitaet = e.I,
            },
            intensitaetRegler = Simulationsintensitaet.Regler.Select(r => new { r.Schluessel, r.Name, r.Gruppe, r.Standard, r.Max, r.Art }),
            stand = _einstellungen.Lesen(StandSchluessel) ?? "",
            lehrer = (s?.Paket.Elemente.Lehrer ?? new()).Where(l => l.Kurz is not ("---" or "???" or "+++")).Select(l => new { l.Kurz, name = $"{l.Vorname} {l.Name}".Trim() }),
            faecher = (s?.Paket.Elemente.Faecher ?? new()).Select(f => new { f.Kurz, f.Name, gruppe = Fachbereich(Zuordnung(f.Kurz, f.Name)?.Id) }),
            raeume = (s?.Paket.Elemente.Raeume ?? new()).Where(x => x.Kurz.Length > 0).OrderBy(x => x.Kurz, StringComparer.Create(De, true))
                .Select(x => new { x.Kurz, x.Name, x.Raumart, gruppe = x.Gebaeude.Length > 0 ? x.Gebaeude : x.Raumgruppen.FirstOrDefault() ?? "" }),
            verteilerVorhanden = Verteilerliste(e.Verteiler) is not null,
            nachpflegen = _nachpflegen,
            nachbessern = _nachbessern,
            schuljahrBis = s is null ? "" : Plandienst.Iso(Halbjahre(s)[^1].Bis),
            schuljahrVon = s is null ? "" : Plandienst.Iso(Halbjahre(s)[0].Von),
            gestern = Plandienst.Iso(_uhr.Heute.AddDays(-1)),
            zahlen = new
            {
                lehrstoff = Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE thema <> '' AND benutzer_id IN {Konten}"),
                abwesenheiten = Zahl($"SELECT COUNT(*) FROM fehlzeiten WHERE benutzer_id IN {Konten}"),
                vermerke = Zahl($"SELECT COUNT(*) FROM vermerke WHERE benutzer_id IN {Konten}"),
                krankmeldungen = Zahl($"SELECT COUNT(*) FROM mitteilungen WHERE absender_id IN {Konten} AND betreff NOT LIKE 'Sprechtag%'"),
                pruefungen = Zahl($"SELECT COUNT(*) FROM rueckmeldungen WHERE typ = 'klausur' AND benutzer_id IN {Konten}"),
                sprechtag = Zahl($"SELECT COUNT(*) FROM st_termine WHERE benutzer_id IN {Konten} OR erstellt_von LIKE 'sim~%'"),
                raumaenderungen = Zahl($"SELECT COUNT(*) FROM rueckmeldungen WHERE typ = 'raumbuchung' AND benutzer_id IN {Konten}"),
                abwesenheitsmeldungen = Zahl($"SELECT COUNT(*) FROM rueckmeldungen WHERE typ IN ('absenz', 'anwesend') AND benutzer_id IN {Konten}"),
                entschuldigt = Zahl($"SELECT COUNT(*) FROM fehlzeit_entschuldigungen WHERE benutzer_id IN {Konten}"),
            },
        };
    }

    // ------------------------------------------------------------------------------------------ Entfernen

    /// <summary>Alle simulierten Datensätze und Konten entfernen (Einstellungen bleiben, die Simulation wird ausgeschaltet).</summary>
    public int Entfernen(Benutzer ich)
    {
        if (!ich.IstAdmin) throw new UnauthorizedAccessException("Nur für die Administration.");
        if (_nachpflegen.Laeuft) throw new ArgumentException("Bitte warten, bis das Nachpflegen abgeschlossen ist.");
        lock (_sperre)
        {
            var konten = _db.Liste("SELECT id FROM benutzer WHERE login LIKE 'sim~%'", r => r.Zahl("id"));
            var n = 0;
            _db.Transaktion(c =>
            {
                const string K = "(SELECT id FROM benutzer WHERE login LIKE 'sim~%')";
                foreach (var sql in new[]
                {
                    $"DELETE FROM fehlzeit_entschuldigungen WHERE benutzer_id IN {K}",
                    $"DELETE FROM fehlzeiten WHERE benutzer_id IN {K}",
                    $"DELETE FROM klassenbuch WHERE benutzer_id IN {K}",
                    $"DELETE FROM hausaufgaben_eintraege WHERE benutzer_id IN {K}",
                    $"DELETE FROM vermerke WHERE benutzer_id IN {K}",
                    $"DELETE FROM rueckmeldungen WHERE benutzer_id IN {K}",
                    $"DELETE FROM st_termine WHERE benutzer_id IN {K} OR erstellt_von LIKE 'sim~%'",
                    $"DELETE FROM mitteilung_empfaenger WHERE mitteilung_id IN (SELECT id FROM mitteilungen WHERE absender_id IN {K})",
                    $"DELETE FROM mitteilung_anhaenge WHERE mitteilung_id IN (SELECT id FROM mitteilungen WHERE absender_id IN {K})",
                    $"DELETE FROM mitteilungen WHERE absender_id IN {K}",
                    $"DELETE FROM mitteilung_empfaenger WHERE benutzer_id IN {K}",
                    $"DELETE FROM mitteilung_listen WHERE besitzer_id IN {K}",
                    $"DELETE FROM benutzer_schueler WHERE benutzer_id IN {K}",
                    $"DELETE FROM benutzer_rechte WHERE benutzer_id IN {K}",
                    "DELETE FROM benutzer WHERE login LIKE 'sim~%'",
                    "DELETE FROM simulation_ereignisse",
                })
                    n += Db.Ausfuehren(c, sql);
            });
            var e = Laden();
            _einstellungen.Schreiben(EinstellungSchluessel, JsonSerializer.Serialize(e with { Aktiv = false, Start = "" }, Json));
            _einstellungen.Schreiben(StandSchluessel, "");
            _cache.Clear();
            _tageCache.Clear();
            _konten.Clear();
            _gesehen = null;
            _log.LogInformation("Schulsimulation: {Anzahl} Datensätze von {Konten} Konten entfernt", n, konten.Count);
            return n;
        }
    }

    // ------------------------------------------------------------------------------------------ Lauf

    /// <summary>Ereignis der Simulation: fester Schlüssel, Zeitpunkt und Aktion (läuft mit dieser Zeit als „jetzt“).</summary>
    public sealed record Ereignis(string Schluessel, DateTime Zeit, Action Aktion)
    {
        /// <summary>
        /// Letzter Tag, für den das Ereignis noch etwas bedeutet (Meldungen zu einem Ausfall: sein letzter Tag); null: immer. Wird es erst
        /// mehr als einen Tag zu spät nachgeholt (Server zeitweise aus) und ist dieser Tag vorbei, entfällt es.
        /// </summary>
        public DateOnly? Relevant { get; init; }
    }

    /// <summary>Alle fälligen Ereignisse bis jetzt ausführen (Hintergrunddienst: jede Minute; Tests: mit fester Uhr).</summary>
    public Simulationslauf Lauf()
    {
        lock (_sperre)
        {
            var e = Laden();
            var jetzt = _uhr.Jetzt;
            if (!e.Aktiv || _paket.Aktuell is not { } s || !DateTime.TryParse(e.Start, Inv, DateTimeStyles.None, out var start)) return new(0, 0, "");
            var stand = DateTime.TryParse(_einstellungen.Lesen(StandSchluessel), Inv, DateTimeStyles.None, out var st) ? st : start;
            // eingetragene Abwesenheiten: Zeitpunkt merken, zu dem sie bekannt wurden (Meldungen dazu nie früher)
            if (e.Krankmeldungen || e.Anfragen) AbsenzenVermerken(s, e, jetzt);
            var von = new[] { stand, start, jetzt - Nachholen }.Max();
            if (von >= jetzt) return new(0, 0, Zeit(jetzt));
            var erledigt = _db.Liste("SELECT schluessel FROM simulation_ereignisse WHERE zeit >= @z", r => r.Text("schluessel"),
                Db.P("@z", Zeit(von.AddDays(-3)))).ToHashSet(StringComparer.Ordinal);
            var faellig = Ereignisse(s, e, start, von, jetzt).Where(x => x.Zeit > von.AddMinutes(-1) && x.Zeit <= jetzt && !erledigt.Contains(x.Schluessel))
                .OrderBy(x => x.Zeit).ThenBy(x => x.Schluessel, StringComparer.Ordinal).ToList();
            int ok = 0, weg = 0;
            foreach (var x in faellig)
            {
                string ergebnis;
                // nachgeholt (Server zeitweise aus): keine Krankmeldungen bzw. Abwesenheitsmeldungen zu Ausfällen, die schon vorbei sind, sonst kämen
                // nach einer Pause viele auf einmal
                if (x.Relevant is { } r && r < DateOnly.FromDateTime(jetzt) && x.Zeit < jetzt.AddDays(-1))
                {
                    ergebnis = "Ausfall bereits vorbei (nachgeholt)";
                    weg++;
                }
                else
                {
                    using var _ = _uhr.Simuliert(x.Zeit);
                    try { x.Aktion(); ergebnis = "ok"; ok++; }
                    catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException or FormatException)
                    { ergebnis = ex.Message.Length > 290 ? ex.Message[..290] : ex.Message; weg++; }
                }
                _db.Ausfuehren("INSERT INTO simulation_ereignisse (schluessel, zeit, ausgefuehrt, ergebnis) VALUES (@s, @z, @a, @e) ON CONFLICT(schluessel) DO NOTHING",
                    Db.P("@s", x.Schluessel.Length > 190 ? x.Schluessel[..190] : x.Schluessel), Db.P("@z", Zeit(x.Zeit)), Db.P("@a", Zeit(jetzt)), Db.P("@e", ergebnis));
            }
            _einstellungen.Schreiben(StandSchluessel, Zeit(jetzt));
            return new(ok, weg, Zeit(jetzt));
        }
    }

    private static string Zeit(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", Inv);
    private static DateTime Um(DateOnly d, int minuten) => d.ToDateTime(TimeOnly.MinValue).AddMinutes(minuten);
    private static DateTime Um(DateOnly d, string hhmm) => TimeOnly.TryParseExact(hhmm, "HH:mm", Inv, DateTimeStyles.None, out var t) ? d.ToDateTime(t) : d.ToDateTime(new TimeOnly(8, 0));

    /// <summary>Ereignisse, die im Zeitraum (von, bis] fällig werden können.</summary>
    public List<Ereignis> Ereignisse(Stand s, Simulationseinstellungen e, DateTime start, DateTime von, DateTime bis)
    {
        var res = new List<Ereignis>();
        var w = Welt(s, e, start, bis);
        // Ereignisse eines Schultages liegen zwischen dem Nachmittag davor und einigen Tagen danach (späte Einträge, Entschuldigungen)
        for (var d = DateOnly.FromDateTime(von).AddDays(-4); d <= DateOnly.FromDateTime(bis).AddDays(2); d = d.AddDays(1))
        {
            if (d < DateOnly.FromDateTime(start) || !w.Schultag(d)) continue;
            if (e.Klassenbuch || e.Abwesenheiten || e.Lehreraktionen) res.AddRange(TagesereignisseGemerkt(s, e, w, d));
            res.AddRange(Verspaetungsereignisse(s, e, w, d));
            // Klassenleitungen bearbeiten offene Abwesenheiten in ihrem Rhythmus
            if (e.Entschuldigungen && e.Abwesenheiten) res.AddRange(Klassenleitungsdurchgaenge(s, e, w, d));
        }
        if (e.Krankmeldungen) res.AddRange(w.Ausfaelle.SelectMany(a => Meldungen(s, e, w, a).Concat(Abwesenheitsereignisse(s, e, w, a))));
        if (e.Anfragen) res.AddRange(Anfrageereignisse(s, e, w, start, bis));
        if (e.Entschuldigungen && e.Abwesenheiten)
        {
            res.AddRange(w.Schuelerausfaelle.Select(a => Schuelerkrankmeldung(s, e, w, a)).OfType<Ereignis>());
        }
        if (e.Pruefungen) res.AddRange(Pruefungsereignisse(s, e, w, start, bis));
        if (e.Sprechtag) res.AddRange(Sprechtagereignisse(s, e, w, start));
        if (e.Antworten) res.AddRange(Antwortereignisse(s, e, w, start, bis));
        return res;
    }

    private readonly Dictionary<string, (DateTime Erzeugt, List<Ereignis> Liste)> _tageCache = new();

    /// <summary>Ereignisse eines Schultages, einige Minuten zwischengespeichert (jede Minute läuft die Simulation; Pläne ändern sich selten).</summary>
    private List<Ereignis> TagesereignisseGemerkt(Stand s, Simulationseinstellungen e, Weltstand w, DateOnly d)
    {
        var k = $"{d:yyyy-MM-dd}|{s.Empfangen}|{w.Seed}|{e.Start}|{e.Klassenbuch}|{e.Abwesenheiten}|{e.Lehreraktionen}|{string.Join(",", w.Ausgenommen.Order(StringComparer.Ordinal))}";
        if (_tageCache.TryGetValue(k, out var c) && DateTime.UtcNow - c.Erzeugt < TimeSpan.FromMinutes(10)) return c.Liste;
        if (_tageCache.Count > 64) _tageCache.Clear();
        var liste = Tagesereignisse(s, e, w, d).ToList();
        _tageCache[k] = (DateTime.UtcNow, liste);
        return liste;
    }

    // ------------------------------------------------------------------------------------------ Welt: Schultage, Ausfälle der Lehrkräfte und Schüler*innen

    /// <summary>Feststehende Grundlage eines Laufs (zwischengespeichert je Paket, Einstellungen und Tag).</summary>
    public sealed class Weltstand
    {
        public required long Seed { get; init; }
        public required DateOnly Start { get; init; }
        public required DateOnly Bis { get; init; }
        public required HashSet<DateOnly> Schultage { get; init; }
        public required List<DateOnly> Tagesliste { get; init; }
        public required HashSet<string> Ausgenommen { get; init; }
        public required List<Ausfall> Ausfaelle { get; init; }
        public required List<Schuelerausfall> Schuelerausfaelle { get; init; }
        public Dictionary<(int Schueler, DateOnly Tag), Schuelerausfall> SchuelerAm { get; } = new();
        public Dictionary<string, List<string>> KlassenDerLehrkraft { get; init; } = new(Ci);
        public Simulationsintensitaet Intensitaet { get; init; } = new();
        public bool Klassentermine { get; init; } = true;
        /// <summary>Meldungen der Lehrkräfte nur am Vorabend (siehe <see cref="Simulationseinstellungen.KrankmeldungenNurAbends"/>).</summary>
        public bool NurAbends { get; init; }
        /// <summary>Eingetragene Abwesenheiten, zu denen sich die Lehrkraft selbst meldet (siehe <see cref="Einarbeiten"/>).</summary>
        public List<EingetrageneAbsenz> Eingetragen { get; init; } = new();
        /// <summary>Lehrkräfte mit Unterricht bzw. Pausenaufsicht am Tag (Stundenplan); ohne Angabe: alle.</summary>
        public Func<DateOnly, Dictionary<string, List<int>>>? Einsatz { get; init; }
        public bool ImEinsatz(string lehrer, DateOnly d) => Einsatz is null || Einsatz(d).ContainsKey(lehrer);
        /// <summary>Nächster Schultag nach <paramref name="nach"/>, an dem die Lehrkraft Unterricht hat (höchstens drei Wochen voraus, sonst der nächste Schultag).</summary>
        public DateOnly NaechsterEinsatz(string lehrer, DateOnly nach)
        {
            for (var i = 1; i <= 15; i++)
            {
                var d = Schultag(nach.AddDays(1), i - 1);
                if (ImEinsatz(lehrer, d)) return d;
            }
            return Schultag(nach.AddDays(1), 0);
        }
        public bool Schultag(DateOnly d) => Schultage.Contains(d);
        public bool Krank(string lehrer, DateOnly d, int stunde) => Ausfaelle.Any(a => Ci.Equals(a.Lehrer, lehrer) && a.Tage.Contains(d) && (!a.Art.Teil || (stunde >= a.StundeVon && stunde <= a.StundeBis)));
        /// <summary>n-ter Schultag nach d (n = 0: d bzw. der nächste Schultag).</summary>
        public DateOnly Schultag(DateOnly d, int n)
        {
            var i = Tagesliste.BinarySearch(d);
            if (i < 0) i = ~i;
            i += n;
            if (i < Tagesliste.Count) return Tagesliste[Math.Max(0, i)];
            // hinter den bekannten Tagen (lange Ferien am Ende): Werktage zählen, damit nächster Unterrichtstag und Rückkehr zueinander passen
            var t = d;
            for (var k = 0; ; t = t.AddDays(1))
                if (t.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && k++ == Math.Max(0, n)) return t;
        }
    }

    /// <summary>Ausfall einer Lehrkraft: Art, Schultage, bei einem Arzttermin die Stunden.</summary>
    public sealed record Ausfall(string Lehrer, Ausfallart Art, List<DateOnly> Tage, int StundeVon, int StundeBis)
    {
        /// <summary>
        /// Bezug auf einen kurz zuvor beendeten Ausfall derselben Lehrkraft: <c>rueckfall</c> (gleicher Grund, noch nicht auskuriert),
        /// <c>folgetermin</c> (Kontroll- bzw. Nachuntersuchung nach längerem Ausfall), <c>erneut</c> (selten ein anderer Grund, mit Bezug); sonst leer.
        /// </summary>
        public string Bezug { get; init; } = "";
        /// <summary>Zu einer in der Vertretungsplanung eingetragenen Abwesenheit (nicht von der Simulation erfunden).</summary>
        public bool Eingetragen { get; init; }
        /// <summary>
        /// Unmittelbar anschließende Abschnitte (siehe <see cref="Verketten"/>): Die Lehrkraft ist dazwischen nicht wieder im Dienst, also meldet sie
        /// keine neue Erkrankung, sondern verlängert. Je Abschnitt Beginn, Ende und ob er eingetragen (sonst simuliert) ist; leer ohne Verlängerung.
        /// </summary>
        public IReadOnlyList<Fortsetzung> Folge { get; init; } = Array.Empty<Fortsetzung>();
        /// <summary>Tage des ersten Abschnitts (ohne die Fortsetzungen).</summary>
        public List<DateOnly> EigeneTage => Folge.Count == 0 ? Tage : Tage.Where(t => t < Folge[0].Von).ToList();
        public DateOnly Von => Tage[0];
        public DateOnly Bis => Tage[^1];
    }

    /// <summary>Anschließender Abschnitt eines Ausfalls: Beginn, Ende, eingetragen (Vertretungsplanung) bzw. simuliert.</summary>
    public sealed record Fortsetzung(DateOnly Von, DateOnly Bis, bool Eingetragen);

    /// <summary>
    /// Ausfälle derselben Lehrkraft, zwischen denen sie keinen einzigen Tag im Dienst ist (nur Wochenende, Feiertage oder Tage ohne Unterricht)
    /// und die höchstens fünf Kalendertage auseinanderliegen, zu einem Ausfall zusammenfassen: Wer schon krank ist, meldet sich nicht neu krank,
    /// sondern verlängert die laufende Abwesenheit. Teilausfälle (Termine, später kommen, früher gehen) bleiben eigene Ausfälle.
    /// </summary>
    public static List<Ausfall> Verketten(List<Ausfall> ausfaelle, Func<string, DateOnly, bool> imEinsatz, HashSet<DateOnly> schultage)
    {
        // Reihenfolge wie vorher (Position des ersten Abschnitts), damit Auswertungen gleich bleiben
        var res = new List<(Ausfall A, int Index)>();
        foreach (var g in ausfaelle.Select((a, i) => (A: a, Index: i)).GroupBy(x => x.A.Lehrer, Ci))
        {
            (Ausfall A, int Index)? lauf = null;
            foreach (var x in g.OrderBy(x => x.A.Von).ThenBy(x => x.A.Bis))
            {
                if (lauf is { } l && Anschluss(l.A, x.A))
                {
                    lauf = (l.A with { Tage = l.A.Tage.Concat(x.A.Tage).ToList(), Folge = l.A.Folge.Append(new Fortsetzung(x.A.Von, x.A.Bis, x.A.Eingetragen)).ToList() }, l.Index);
                    continue;
                }
                if (lauf is { } fertig) res.Add(fertig);
                lauf = x;
            }
            if (lauf is { } letzter) res.Add(letzter);
        }
        return res.OrderBy(x => x.Index).Select(x => x.A).ToList();

        // über Ferien hinweg (mehr als fünf Kalendertage) ist es eine neue Erkrankung
        bool Anschluss(Ausfall vorher, Ausfall a) => !vorher.Art.Teil && !a.Art.Teil && a.Von > vorher.Bis && a.Von.DayNumber - vorher.Bis.DayNumber <= 5
            && !Enumerable.Range(1, a.Von.DayNumber - vorher.Bis.DayNumber - 1).Select(n => vorher.Bis.AddDays(n)).Any(d => schultage.Contains(d) && imEinsatz(a.Lehrer, d));
    }

    /// <summary>Abwesenheit einer Schülerin bzw. eines Schülers: krank (ganze Tage), arzt (Stunden eines Tages), verspaetet (Minuten in der ersten Stunde).</summary>
    public sealed record Schuelerausfall(int SchuelerId, string Klasse, string Art, List<DateOnly> Tage, int StundeVon, int StundeBis, int Minuten, string Grund)
    {
        public DateOnly Von => Tage[0];
        public DateOnly Bis => Tage[^1];
    }

    private readonly Dictionary<string, Weltstand> _cache = new();

    /// <summary>Fassung der Regeln für Ausfälle der Lehrkräfte (Teil des Zwischenspeicherschlüssels: geänderte Regeln berechnen künftige Ausfälle neu).</summary>
    private const int Ausfallversion = 2;

    public Weltstand Welt(Stand s, Simulationseinstellungen e, DateTime start, DateTime bis)
    {
        var ausgenommen = Ausgenommen(e).ToHashSet(Ci);
        var bisTag = DateOnly.FromDateTime(bis).AddDays(21);
        var schluessel = $"{Ausfallversion}|{e.I.Kennung}|{e.Seed}|{e.Start}|{s.Empfangen}|{string.Join(",", ausgenommen.Order(StringComparer.Ordinal))}|{bisTag:yyyy-MM-dd}|{s.Zusatzferien.Count}|{e.KrankmeldungenNurAbends}";
        if (_cache.TryGetValue(schluessel, out var w)) return w;
        if (_cache.Count > 8) _cache.Clear();
        var startTag = DateOnly.FromDateTime(start);
        var tage = new List<DateOnly>();
        for (var d = startTag.AddDays(-7); d <= bisTag.AddDays(30); d = d.AddDays(1))
            if (!_plan.Frei(s, d).Frei) tage.Add(d);
        var klassenDerLehrkraft = new Dictionary<string, List<string>>(Ci);
        foreach (var u in s.Unterricht.Values)
            foreach (var z in u.Zeilen.Where(z => z.Lehrer.Length > 0))
            {
                if (!klassenDerLehrkraft.TryGetValue(z.Lehrer, out var l)) klassenDerLehrkraft[z.Lehrer] = l = new();
                foreach (var k in z.Klassen) if (!l.Contains(k, Ci)) l.Add(k);
            }
        var schultage = tage.ToHashSet();
        var einsatz = EinsatzFuer(s);
        var gemeldet = SimulierteAbwesenheitsmeldungen();
        var bekannt = EingetrageneAbsenzen(s, schultage, ausgenommen).Select(x => Herkunft(x, gemeldet)).ToList();
        var ausfaelle = Verketten(Einarbeiten(e.Seed, AusfaelleBerechnen(s, e.Seed, startTag, bisTag, tage, ausgenommen, klassenDerLehrkraft, e.I, einsatz, e.KrankmeldungenNurAbends),
            bekannt, out var eingetragen), (l, d) => einsatz(d).ContainsKey(l), schultage);
        w = new Weltstand
        {
            Seed = e.Seed, Klassentermine = e.Klassentermine, NurAbends = e.KrankmeldungenNurAbends, Start = startTag, Bis = bisTag, Schultage = schultage, Tagesliste = tage, Ausgenommen = ausgenommen, Eingetragen = eingetragen, Einsatz = einsatz,
            Ausfaelle = ausfaelle,
            Schuelerausfaelle = SchuelerausfaelleBerechnen(s, e.Seed, startTag, bisTag, tage, e.I), KlassenDerLehrkraft = klassenDerLehrkraft, Intensitaet = e.I,
        };
        foreach (var a in w.Schuelerausfaelle)
            foreach (var d in a.Tage) w.SchuelerAm.TryAdd((a.SchuelerId, d), a);
        _cache[schluessel] = w;
        return w;
    }

    /// <summary>
    /// Ausfälle der Lehrkräfte ab dem Tag nach dem Start: je Schultag eine kleine Zahl neuer Ausfälle (im Mittel rund einer, nie mehr als
    /// <see cref="NeueAusfaelleMax"/>, an manchen Tagen keiner; Wochentag, Jahreszeit, Ferien, Intensität), dazu gelegentlich ein längerer Ausfall
    /// über mehrere Wochen (<see cref="Langzeitrate"/>). Gleichzeitig ganztägig abwesend sind höchstens <see cref="GleichzeitigMax"/> Lehrkräfte.
    /// Wer erkrankt, hängt von der festen Krankheitsneigung der Lehrkraft ab (<see cref="Krankheitsneigung"/>: viele selten, wenige sehr oft,
    /// Ausreißer auch länger) und von Ansteckung: Nach einem ansteckenden Ausfall erkranken Lehrkräfte mit gemeinsamen Klassen bzw. aus demselben
    /// Fachbereich in den folgenden Schultagen häufiger, oft am selben Infekt. Wer im Lauf des Vormittags nach Hause geht, bleibt oft auch am nächsten
    /// Tag krank; kurz nach der Rückkehr gibt es Rückfälle. Mit <paramref name="nurAbends"/> (Meldungen nur am Vorabend) gibt es keine Ausfälle, die
    /// erst im Lauf des Tages entstehen (früher gehen).
    /// </summary>
    /// <remarks>
    /// Eingetragene Abwesenheiten ändern die Berechnung nicht: Sonst würde jede Absenz, die die Vertretungsplanung
    /// zu einer Krankmeldung einträgt, den simulierten Ausfall verdrängen und eine andere Lehrkraft am selben Tag zusätzlich erkranken lassen. Das
    /// Zusammenführen übernimmt <see cref="Einarbeiten"/>.
    /// </remarks>
    public static List<Ausfall> AusfaelleBerechnen(Stand s, long seed, DateOnly start, DateOnly bis, List<DateOnly> tage, HashSet<string> ausgenommen,
        Dictionary<string, List<string>> klassenDerLehrkraft, Simulationsintensitaet? intensitaet = null, Func<DateOnly, Dictionary<string, List<int>>>? einsatz = null,
        bool nurAbends = false)
    {
        // nur Lehrkräfte, die am Tag laut Stundenplan Unterricht bzw. eine Aufsicht haben (Teilzeitkräfte haben freie Tage)
        bool Im(string l, DateOnly d) => einsatz is null || einsatz(d).ContainsKey(l);
        // Unterrichtsstunden der Lehrkraft am Tag (Teilausfälle treffen eine davon); ohne Angabe: alle
        List<int> StundenAm(string l, DateOnly d) => einsatz?.Invoke(d).GetValueOrDefault(l) ?? new();
        var it = intensitaet ?? new();
        var faktor = Simulationsintensitaet.F(it.Lehrerausfaelle);
        var lang = Simulationsintensitaet.F(it.LangeAusfaelle);
        double Gewicht(Ausfallart a) => a.Gewicht * (a.Max >= 8 ? lang : 1);
        // nur am Vorabend gemeldet: was erst im Lauf des Tages entsteht (früher gehen), kann es nicht geben; längere Ausfälle kommen eigens (siehe unten)
        var arten = Ausfallarten.Where(a => !Langzeitart(a) && (!nurAbends || a.Modus != "frueher")).ToArray();
        var langArten = Ausfallarten.Where(Langzeitart).ToArray();
        var lehrer = s.Paket.Elemente.Lehrer.Select(l => l.Kurz).Where(k => klassenDerLehrkraft.ContainsKey(k) && !ausgenommen.Contains(k) && k is not ("---" or "???" or "+++"))
            .Order(StringComparer.Ordinal).ToList();
        var res = new List<Ausfall>();
        if (lehrer.Count == 0) return res;
        var neigung = Krankheitsneigung(seed, lehrer, it);
        // Ausreißer fallen auch länger aus: Infekt, Rücken, Unfall deutlich häufiger
        double GewichtFuer(string l, Ausfallart a) => Gewicht(a) * (!neigung[l].Ausreisser || a.Max < 6 ? 1 : 3);
        var ansteckung = Simulationsintensitaet.F(it.Ansteckung);
        var kontakte = EngeKontakte(s, lehrer, klassenDerLehrkraft);
        // ansteckende Ausfälle der letzten Schultage: Lehrkraft, Index des Beginns, Art
        var ansteckend = new List<(string Lehrer, int Index, Ausfallart Art)>();
        (double Faktor, Ausfallart? Art) Ansteckend(string l, int i)
        {
            var f = 1.0;
            Ausfallart? art = null;
            foreach (var x in ansteckend)
                if (i - x.Index is >= 1 and <= 6 && !Ci.Equals(x.Lehrer, l) && kontakte[x.Lehrer].Contains(l))
                {
                    f += 3 * ansteckung * (tage[i].Month is 11 or 12 or 1 or 2 or 3 ? 1.5 : 1.0);
                    art ??= x.Art;
                }
            return (Math.Min(f, 12), art);
        }
        var folgeArten = arten.Where(a => a.Id is "erkaeltung" or "fieber" or "magen" or "infekt" or "migraene").ToList();
        var krankBis = new Dictionary<string, DateOnly>(Ci);
        // neue Ausfälle je Schultag: Erwartung rund 1 (kleines Kollegium etwas weniger), Wochentag, Jahreszeit und erster Tag nach Ferien; gestreut,
        // höchstens NeueAusfaelleMax je Tag (alle Arten zusammen, auch längere Ausfälle an ihrem ersten Tag und Heimgehen)
        var basis = Krankmeldungsbasis(lehrer.Count) * faktor;
        var gesternNull = false;
        var neuAm = new int[tage.Count];
        // gleichzeitig ganztägig abwesende Lehrkräfte je Schultag (höchstens GleichzeitigMax)
        var abwesendAm = new int[tage.Count];
        var hoechstens = GleichzeitigMax(lehrer.Count);
        // längere Ausfälle: je Block von Schultagen einer an einem zufälligen Tag des Blocks (gleichmäßig über das Jahr, keine Häufung); geht es an
        // dem Tag nicht (Tag schon voll, niemand verfügbar), an einem der nächsten Tage
        var block = lang <= 0 ? 0 : (int)Math.Ceiling(1 / (Langzeitrate(lehrer.Count) * lang));
        int? langFaellig = null;
        // Verlauf je Lehrkraft: Ende (Index des letzten Tages), Grund und Länge des letzten Ausfalls. Kurz nach einem Ausfall (5 Schultage,
        // nach einem langen Ausfall 15) beginnt nur selten ein neuer: meist als Rückfall mit gleichem Grund, nach langem Ausfall als Kontrolltermin,
        // ganz selten ein anderer Grund mit Bezug auf die vorherige Abwesenheit
        var ende = new Dictionary<string, (int Index, Ausfallart Art, int Laenge)>(Ci);
        // kurz danach: in Schultagen und zugleich in Kalendertagen (nach den Ferien ist ein neuer Infekt kein Rückfall)
        bool Kuerzlich(string l, int i) => ende.TryGetValue(l, out var x) && i - x.Index <= (x.Laenge >= 6 ? 15 : 5)
            && tage[i].DayNumber - tage[Math.Min(x.Index, tage.Count - 1)].DayNumber <= (x.Laenge >= 6 ? 21 : 8);
        var termine = arten.Where(a => a.Modus == "termin").ToList();
        for (var i = 0; i < tage.Count; i++)
        {
            var d = tage[i];
            if (d <= start || d > bis) continue;
            var nachFerien = i > 0 && d.DayNumber - tage[i - 1].DayNumber > 3;
            var vorFerien = i + 1 < tage.Count && tage[i + 1].DayNumber - d.DayNumber > 4;
            ansteckend.RemoveAll(x => i - x.Index > 6);
            bool Verfuegbar(string l) => !(krankBis.TryGetValue(l, out var kb) && kb >= d) && Im(l, d);

            // längerer Ausfall (Unfall, Operation, Bandscheibe, längere Erkrankung, Reha): zählt an seinem ersten Tag als neuer Ausfall
            if (block > 0 && i % block == Zufall.Fuer(seed, "lzb", i / block).Zahl(0, block - 1)) langFaellig = i;
            if (langFaellig is { } lf && i - lf > 10) langFaellig = null;
            if (langFaellig is not null && neuAm[i] < NeueAusfaelleMax && abwesendAm[i] < hoechstens)
            {
                var zl = Zufall.Fuer(seed, "lz", d);
                var kandidaten = lehrer.Where(l => Verfuegbar(l) && !Kuerzlich(l, i)).ToList();
                if (kandidaten.Count > 0 && Neu(zl.Gewichtet(kandidaten, x => neigung[x].Faktor), zl.Gewichtet(langArten, a => a.Gewicht), zl, i, 10) is { } la)
                {
                    res.Add(la);
                    langFaellig = null;
                }
            }

            var z = Zufall.Fuer(seed, "lkt", d);
            var anzahl = Math.Min(Krankmeldungszahl(basis * Krankmeldungsfaktor(d, nachFerien, vorFerien), z, gesternNull), NeueAusfaelleMax - neuAm[i]);
            for (var n = 0; n < anzahl; n++)
            {
                var gesund = lehrer.Where(Verfuegbar).ToList();
                if (gesund.Count == 0) break;
                var zl = Zufall.Fuer(seed, "lk", d, n);
                var frei = gesund.Where(l => !Kuerzlich(l, i)).ToList();
                // Rückfall frühestens nach einem Tag wieder im Dienst (sonst wäre es eine Verlängerung): dazwischen mindestens ein Schultag mit
                // Unterricht der Lehrkraft (Teilzeitkräfte: ein freier Tag dazwischen zählt nicht)
                var kuerzlich = gesund.Where(l => Kuerzlich(l, i) && i - ende[l].Index >= 2
                    && Enumerable.Range(ende[l].Index + 1, i - ende[l].Index - 1).Any(j => Im(l, tage[j]))).ToList();
                // Rückfall bzw. erneuter Ausfall kurz nach der Rückkehr: häufiger bei Lehrkräften mit hoher Krankheitsneigung
                if (kuerzlich.Count > 0 && (frei.Count == 0 || zl.Chance(0.08)))
                {
                    var l = zl.Gewichtet(kuerzlich, x => neigung[x].Faktor);
                    var vorher = ende[l];
                    var w = zl.Wert();
                    var (art, bezug) = vorher.Laenge >= 6 && w < 0.5 ? (zl.Wahl(termine), "folgetermin")
                        : vorher.Art.Selbst && !vorher.Art.Teil && !Langzeitart(vorher.Art) && w < 0.8 ? (vorher.Art with { Min = 1, Max = Math.Min(3, vorher.Art.Max) }, "rueckfall")
                        : (zl.Gewichtet(arten.Where(a => a.Id != vorher.Art.Id && a.Max <= 6).ToList(), Gewicht), "erneut");
                    if (Neu(l, art, zl, i) is { } r) res.Add(r with { Bezug = bezug });
                    continue;
                }
                if (frei.Count == 0) continue;
                var wer = zl.Gewichtet(frei, x => neigung[x].Faktor * Ansteckend(x, i).Faktor);
                var (_, quelle) = Ansteckend(wer, i);
                // angesteckt: oft derselbe Infekt wie bei der Kollegin bzw. dem Kollegen
                var neuArt = quelle is not null && (!nurAbends || quelle.Modus != "frueher") && zl.Chance(0.5) ? quelle : zl.Gewichtet(arten, x => GewichtFuer(wer, x));
                if (Neu(wer, neuArt, zl, i) is not { } a) continue;
                res.Add(a);
                // im Lauf des Vormittags nach Hause gegangen: oft auch am nächsten Unterrichtstag krank (zählt dort als neuer Ausfall)
                if (a.Art.Id == "unwohl" && zl.Chance(0.5) && i + 1 < tage.Count && tage[i + 1] <= bis && tage[i + 1].DayNumber - d.DayNumber <= 4 && Im(wer, tage[i + 1])
                    && neuAm[i + 1] < NeueAusfaelleMax && Neu(wer, zl.Gewichtet(folgeArten, Gewicht), zl, i + 1) is { } h)
                    res.Add(h with { Bezug = "heimgegangen" });
            }
            gesternNull = neuAm[i] == 0;
        }
        return res;

        // neuer Ausfall ab Tag i; null, wenn am ersten Tag schon zu viele Lehrkräfte ganztägig fehlen bzw. er wegen der Höchstzahl kürzer als
        // mindestens Tage würde
        Ausfall? Neu(string l, Ausfallart art, Zufall z, int i, int mindestens = 1)
        {
            var dauer = z.Zahl(art.Min, art.Max);
            // Ausreißer erholen sich langsamer: die längere von zwei Dauern
            if (neigung[l].Ausreisser) dauer = Math.Max(dauer, z.Zahl(art.Min, art.Max));
            var t = tage.Skip(i).Take(dauer).ToList();
            // kurze Erkrankungen enden vor Ferien (keine Erkältung über zwei Wochen Herbstferien); längere Ausfälle laufen weiter
            if (!Langzeitart(art))
                for (var j = 1; j < t.Count; j++)
                    if (t[j].DayNumber - t[j - 1].DayNumber > 4) { t.RemoveRange(j, t.Count - j); break; }
            // höchstens so viele Lehrkräfte gleichzeitig ganztägig abwesend: endet vor dem ersten Tag, an dem schon genug fehlen
            if (!art.Teil)
                for (var j = 0; j < t.Count; j++)
                    if (abwesendAm[i + j] >= hoechstens) { t.RemoveRange(j, t.Count - j); break; }
            // Ende am letzten Tag mit Unterricht (freie Tage in der Mitte bleiben)
            while (t.Count > 1 && !Im(l, t[^1])) t.RemoveAt(t.Count - 1);
            if (t.Count == 0 || t.Count < mindestens) return null;
            // Teilausfall: Termin in einzelnen Stunden, später kommen (fehlt ab der 1. Stunde) bzw. früher gehen (fehlt bis Tagesende)
            var (von, bisStunde) = art.Modus switch
            {
                "termin" => z.Zahl(1, 5) is var v ? (v, Math.Min(10, v + z.Zahl(1, 3))) : default,
                "spaeter" => (1, z.Zahl(1, 3)),
                // im Lauf des Tages erkrankt: ab der 3. bis 6. Stunde nach Hause
                "frueher" => (art.Id == "unwohl" ? z.Zahl(3, 6) : z.Zahl(4, 6), 99),
                _ => (1, 99),
            };
            // Teilausfall: so legen, dass mindestens eine Unterrichtsstunde der Lehrkraft betroffen ist
            var stunden = art.Teil ? StundenAm(l, t[0]) : new();
            // „komme später“ nur, wenn der Unterricht früh beginnt (nicht „Zahnarzt, komme erst zur 8. Stunde“); sonst ein Termin in den Stunden
            if (art.Modus == "spaeter" && stunden.Count > 0 && stunden[0] > 3)
            {
                art = termine[0];
                (von, bisStunde) = (stunden[0], Math.Min(10, stunden[0] + z.Zahl(1, 2)));
            }
            if (stunden.Count > 0 && !stunden.Any(x => x >= von && x <= bisStunde))
                (von, bisStunde) = art.Modus switch
                {
                    // Termin verschieben: beginnt mit der nächsten Unterrichtsstunde (bzw. der letzten), gleiche Länge
                    "termin" => stunden.FirstOrDefault(x => x >= von, stunden[^1]) is var h ? (h, Math.Min(10, h + bisStunde - von)) : default,
                    "spaeter" => (1, stunden[0]),
                    "frueher" => (Math.Min(von, stunden[^1]), 99),
                    _ => (von, bisStunde),
                };
            var a = new Ausfall(l, art, t, von, bisStunde);
            krankBis[l] = t[^1];
            ende[l] = (i + t.Count - 1, art, t.Count);
            neuAm[i]++;
            if (!art.Teil)
                for (var k = 0; k < t.Count; k++) abwesendAm[i + k]++;
            if (art.Id is "erkaeltung" or "fieber" or "infekt" or "magen" or "corona" or "unwohl") ansteckend.Add((l, i, art));
            return a;
        }
    }

    /// <summary>Höchstens so viele neue Ausfälle je Schultag (Krankmeldungen, krankes Kind, Termine, später kommen, längere Ausfälle an ihrem ersten Tag).</summary>
    public const int NeueAusfaelleMax = 2;

    /// <summary>
    /// Höchstens gleichzeitig ganztägig abwesende Lehrkräfte (simuliert, längere Ausfälle eingeschlossen): 22 Lehrkräfte 3, 60 Lehrkräfte 4, ab
    /// rund 130 Lehrkräften 6; meist fehlen deutlich weniger.
    /// </summary>
    public static int GleichzeitigMax(int lehrkraefte) => Math.Clamp(2 + (int)Math.Round(lehrkraefte * 0.03), 3, 6);

    /// <summary>Längerer Ausfall über mehrere Wochen (Operation, Unfall mit Bruch, Bandscheibenvorfall, längere Erkrankung, Reha).</summary>
    public static bool Langzeitart(Ausfallart a) => a.Id is "op" or "reha" or "fraktur" or "bandscheibe" or "langzeit";

    /// <summary>
    /// Erwartete längere Ausfälle je Schultag: rund 1,2 je Halbjahr und 50 Lehrkräfte (130 Lehrkräfte rund 3 je Halbjahr), im kleinen Kollegium
    /// mindestens etwa einer je Halbjahr bis Schuljahr; über die Intensität (Anteil längerer Ausfälle) einstellbar.
    /// </summary>
    public static double Langzeitrate(int lehrkraefte) => lehrkraefte <= 0 ? 0 : Math.Max(0.008, 0.00025 * lehrkraefte);

    /// <summary>
    /// Erwartete neue Ausfälle je Schultag vor Wochentag und Jahreszeit: rund 1, unabhängig von der Größe des Kollegiums (nur kleine Kollegien etwas
    /// weniger: 22 Lehrkräfte 0,78, ab 50 Lehrkräften 1,0); über die Intensität (Krankmeldungen der Lehrkräfte) einstellbar.
    /// </summary>
    public static double Krankmeldungsbasis(int lehrkraefte) => lehrkraefte <= 0 ? 0 : Math.Min(1.0, 0.6 + 0.008 * lehrkraefte);

    /// <summary>
    /// Wochentag, Ferien und Jahreszeit: Montag und erster Tag nach Ferien am meisten, Freitag und letzter Tag vor Ferien ebenfalls mehr als
    /// Dienstag bis Donnerstag, Winter mehr, Spätsommer weniger.
    /// </summary>
    public static double Krankmeldungsfaktor(DateOnly d, bool nachFerien, bool vorFerien = false) =>
        (nachFerien ? 1.35 : vorFerien ? 1.2 : d.DayOfWeek switch { DayOfWeek.Monday => 1.3, DayOfWeek.Friday => 1.1, _ => 0.95 })
        * (d.Month switch { 11 or 12 or 1 or 2 => 1.25, 3 => 1.1, 6 or 7 or 8 or 9 => 0.85, _ => 1.0 });

    /// <summary>
    /// Krankheitsneigung je Lehrkraft: Faktor auf die Wahrscheinlichkeit, als Nächste zu erkranken, und ob sie ein Ausreißer ist. Schief verteilt
    /// (log-normal mit Median 1, Faktor 0,15 bis 5): viele fallen selten aus, einige deutlich häufiger. Ausreißer (Anteil
    /// <see cref="Simulationsintensitaet.Ausreisser"/>, ab zehn Lehrkräften mindestens eine) haben mindestens das Neun- bis Fünfzehnfache, dazu häufiger lange Ausfälle. Fest je Startwert und Kürzel.
    /// </summary>
    public static Dictionary<string, (double Faktor, bool Ausreisser)> Krankheitsneigung(long seed, IReadOnlyCollection<string> lehrer, Simulationsintensitaet? intensitaet = null)
    {
        var anteil = (intensitaet ?? new()).Ausreisser / 100.0;
        var anzahl = anteil <= 0 ? 0 : Math.Max(lehrer.Count >= 10 ? 1 : 0, (int)Math.Round(lehrer.Count * anteil));
        var ausreisser = lehrer.OrderBy(l => Zufall.Fuer(seed, "ausreisser", l).Wert()).ThenBy(l => l, StringComparer.Ordinal).Take(anzahl).ToHashSet(Ci);
        var res = new Dictionary<string, (double, bool)>(Ci);
        foreach (var l in lehrer)
        {
            var z = Zufall.Fuer(seed, "krankneigung", l);
            var normal = Math.Sqrt(-2 * Math.Log(1 - z.Wert())) * Math.Cos(2 * Math.PI * z.Wert());
            var f = Math.Clamp(Math.Exp(1.0 * normal), 0.15, 5.0);
            res[l] = ausreisser.Contains(l) ? (Math.Max(1.5, f) * (6 + 4 * z.Wert()), true) : (f, false);
        }
        return res;
    }

    /// <summary>
    /// Enge Kontakte je Lehrkraft (Ansteckung): bis zu fünf Kolleginnen und Kollegen mit den meisten gemeinsamen Klassen, wobei derselbe
    /// Hauptfachbereich (Fachbereich mit den meisten Unterrichten) wie zwei gemeinsame Klassen zählt.
    /// </summary>
    public static Dictionary<string, HashSet<string>> EngeKontakte(Stand s, List<string> lehrer, Dictionary<string, List<string>> klassenDerLehrkraft)
    {
        var zaehler = new Dictionary<string, Dictionary<string, int>>(Ci);
        foreach (var u in s.Unterricht.Values)
            foreach (var z in u.Zeilen.Where(z => z.Lehrer.Length > 0 && z.Fach.Length > 0))
            {
                var b = Fachbereich(Zuordnung(z.Fach, s.Faecher.TryGetValue(z.Fach, out var f) ? f.Name : null)?.Id);
                if (b is "Ohne Unterricht" or "Weitere Fächer") continue;
                if (!zaehler.TryGetValue(z.Lehrer, out var m)) zaehler[z.Lehrer] = m = new();
                m[b] = m.GetValueOrDefault(b) + 1;
            }
        var bereich = zaehler.ToDictionary(x => x.Key, x => x.Value.OrderByDescending(y => y.Value).ThenBy(y => y.Key, StringComparer.Ordinal).First().Key, Ci);
        var klassen = lehrer.ToDictionary(l => l, l => (klassenDerLehrkraft.GetValueOrDefault(l) ?? new()).ToHashSet(Ci), Ci);
        int Naehe(string a, string b) => klassen[a].Count(klassen[b].Contains)
            + (bereich.TryGetValue(a, out var ba) && bereich.TryGetValue(b, out var bb) && ba == bb ? 2 : 0);
        return lehrer.ToDictionary(l => l, l => lehrer.Where(x => !Ci.Equals(x, l)).Select(x => (x, n: Naehe(l, x))).Where(x => x.n > 0)
            .OrderByDescending(x => x.n).ThenBy(x => x.x, StringComparer.Ordinal).Take(5).Select(x => x.x).ToHashSet(Ci), Ci);
    }

    /// <summary>
    /// Zahl neuer Krankmeldungen eines Tages um die Erwartung: gleichmäßiger als zufällige Einzelfälle (Spanne rund ±35 %, selten ruhige bzw.
    /// stärkere Tage), höchstens das 1,6-Fache der Erwartung, nie zwei Schultage hintereinander ohne neue Meldung (bei einer Erwartung ab 0,5).
    /// </summary>
    public static int Krankmeldungszahl(double erwartung, Zufall z, bool gesternNull)
    {
        if (erwartung <= 0) return 0;
        var wert = erwartung * (1 + (z.Wert() + z.Wert() - 1) * 0.35);
        // gelegentlich ein ruhiger (ein Drittel weniger) bzw. ein stärkerer Tag (ein Drittel mehr)
        var w = z.Wert();
        if (w < 0.08) wert *= 0.65;
        else if (w > 0.94) wert *= 1.35;
        var n = (int)Math.Floor(wert);
        if (z.Wert() < wert - n) n++;
        n = Math.Min(n, (int)Math.Ceiling(erwartung * 1.6));
        if (n == 0 && gesternNull && erwartung >= 0.5) n = 1;
        return n;
    }

    /// <summary>Grippewelle einer Klasse im Winter: ein Zeitraum von rund zwei Wochen zwischen Dezember und Februar (unabhängig vom berechneten Zeitraum).</summary>
    public static bool InGrippewelle(long seed, string klasse, DateOnly d)
    {
        if (d.Month is not (12 or 1 or 2 or 3)) return false;
        var winter = d.Month == 12 ? d.Year : d.Year - 1;
        var z = Zufall.Fuer(seed, "grippe", klasse, winter);
        if (!z.Chance(Fehlquoten.GrippewelleAnteil)) return false;
        var beginn = new DateOnly(winter, 12, 1).AddDays(z.Zahl(0, 80));
        return d >= beginn && d < beginn.AddDays(Fehlquoten.GrippewelleTage * 7 / 5 + 1);
    }

    /// <summary>Abwesenheiten der Schüler*innen: Krankheiten über mehrere Tage, einzelne Arzttermine, seltene Verspätungen.</summary>
    public static List<Schuelerausfall> SchuelerausfaelleBerechnen(Stand s, long seed, DateOnly start, DateOnly bis, List<DateOnly> tage, Simulationsintensitaet? intensitaet = null)
    {
        var it = intensitaet ?? new();
        var fq = Simulationsintensitaet.F(it.Fehlquote);
        var fv = Simulationsintensitaet.F(it.Verspaetungen);
        var res = new List<Schuelerausfall>();
        var lauf = tage.Where(d => d >= start && d <= bis).ToList();
        var bildungsgaenge = new Dictionary<string, string>(Ci);
        foreach (var sch in s.Schueler.OrderBy(x => x.Id))
        {
            var frei = DateOnly.MinValue;
            // Berufskolleg: Vollzeit-Bildungsgänge mit mehr Fehlzeiten als Teilzeit; Berufsschule mit betrieblichen Gründen und mehr Verspätungen (Pendeln)
            if (!bildungsgaenge.TryGetValue(sch.Klasse, out var bg)) bildungsgaenge[sch.Klasse] = bg = Bildungsgang(s, sch.Klasse);
            var f = Fehlfaktor(bg);
            for (var i = 0; i < lauf.Count; i++)
            {
                var d = lauf[i];
                if (d <= frei) continue;
                var vorFerien = i + 1 < lauf.Count && lauf[i + 1].DayNumber - d.DayNumber > 4;
                var q = Fehlquoten.KrankBeginn * f * Fehlquoten.Saison(d) * Fehlquoten.Tag(d, vorFerien) * (it.Grippewellen && InGrippewelle(seed, sch.Klasse, d) ? Fehlquoten.Grippewelle : 1) * fq;
                double gKrank = q, gArzt = gKrank + Fehlquoten.Arzttermin * f * fq, gSpaet = gArzt + Fehlquoten.Verspaetung * (bg == "bs" ? 1.4 : f) * fv,
                    gBetrieb = gSpaet + (bg == "bs" ? Fehlquoten.BetrieblicheGruende * fq : 0);
                var z = Zufall.Fuer(seed, "sch", sch.Id, d);
                var w = z.Wert();
                if (w < gKrank)
                {
                    var dauer = z.Gewichtet(Fehlquoten.Dauer, x => x.Gewicht).Tage;
                    var t = lauf.Skip(i).Take(dauer).ToList();
                    // Krankheit endet vor Ferien bzw. einem langen Wochenende (keine Meldung „für 4 Tage“ über die Herbstferien)
                    for (var j = 1; j < t.Count; j++)
                        if (t[j].DayNumber - t[j - 1].DayNumber > 4) { t.RemoveRange(j, t.Count - j); break; }
                    res.Add(new(sch.Id, sch.Klasse, "krank", t, 1, 99, 0, z.Chance(0.9) ? "K" : "F"));
                    frei = t[^1];
                }
                else if (w < gArzt)
                {
                    // Arzttermin: einige Stunden am Vormittag bzw. ab der 4. Stunde nach Hause
                    var von = z.Chance(0.5) ? z.Zahl(1, 3) : z.Zahl(4, 6);
                    res.Add(new(sch.Id, sch.Klasse, "arzt", new() { d }, von, z.Chance(0.4) ? 99 : von + z.Zahl(0, 2), 0, "A"));
                    frei = d;
                }
                else if (w < gSpaet)
                {
                    res.Add(new(sch.Id, sch.Klasse, "verspaetet", new() { d }, 0, 0, z.Gewichtet(new[] { (5, 20.0), (7, 18.0), (10, 20.0), (12, 12.0), (15, 14.0), (20, 9.0), (25, 4.0), (30, 3.0) }, x => x.Item2).Item1,
                        z.Chance(bg == "bs" ? 0.7 : 0.5) ? "Z" : "v"));
                    frei = d;
                }
                else if (w < gBetrieb)
                {
                    // Berufsschule: Betrieb hält zurück (Montage, Kundentermin, Personalengpass) für einen Tag
                    res.Add(new(sch.Id, sch.Klasse, "betrieb", new() { d }, 1, 99, 0, "B"));
                    frei = d;
                }
            }
        }
        return res;
    }

    // ------------------------------------------------------------------------------------------ Konten

    /// <summary>Gesperrtes Konto der simulierten Lehrkraft (Rolle Lehrkraft, Kürzel); legt es beim ersten Bedarf an.</summary>
    /// <summary>Bereich einer Fachgruppe für die Auswahllisten (Sprachen, Mathematik und Naturwissenschaften, …).</summary>
    public static string Fachbereich(string? gruppe) => gruppe switch
    {
        null => "Ohne Unterricht",
        "deutsch" or "literatur" or "englisch" or "fachenglisch" or "franzoesisch" or "latein" or "spanisch" => "Sprachen",
        "mathe" or "biologie" or "chemie" or "physik" or "informatik" or "naturwissenschaft" => "Mathematik und Naturwissenschaften",
        "erdkunde" or "geschichte" or "politik" or "wirtschaft" or "philosophie" or "religion" => "Gesellschaft und Religion",
        "kunst" or "musik" or "sport" or "gestaltung" or "fotografie" or "koerper" => "Künste und Sport",
        "anwendungsentwicklung" or "datenbanken" or "itsysteme" or "elektrotechnik" or "bautechnik" or "holz" or "textil" or "ernaehrung" or "pflege"
            or "sozialpaedagogik" or "berufsorientierung" => "Berufliche Fächer",
        _ => "Weitere Fächer",
    };

    /// <summary>Simulierte Lehrerkonten (Login → Konto): Das Laden samt Rechten kostet je Aufruf eine Abfrage mehr, beim Nachpflegen tausende Male.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Benutzer> _konten = new(StringComparer.Ordinal);

    /// <summary>Lehrkräfte im Einsatz je Tag (Stundenplan), zwischengespeichert für die Berechnung einer Welt.</summary>
    private Func<DateOnly, Dictionary<string, List<int>>> EinsatzFuer(Stand s)
    {
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<DateOnly, Dictionary<string, List<int>>>();
        return d => cache.GetOrAdd(d, t => _plan.StundenImEinsatz(s, t));
    }

    public Benutzer LehrerKonto(Stand s, string kuerzel)
    {
        var l = s.Lehrer.TryGetValue(kuerzel, out var x) ? x : null;
        var k = l?.Kurz ?? kuerzel;
        var login = KontoPraefix + "l." + k.ToLowerInvariant();
        if (_konten.TryGetValue(login, out var b)) return b;
        b = _bd.NachLogin(login) ?? Anlegen(login, Rollen.Lehrer, k, l is null ? k : $"{l.Vorname} {l.Name}".Trim());
        _konten[login] = b;
        return b;
    }

    /// <summary>Gesperrtes Elternkonto zur Schülerin bzw. zum Schüler (Sprechtagsbuchungen).</summary>
    public Benutzer ElternKonto(Stand s, int schuelerId)
    {
        var login = KontoPraefix + "e." + schuelerId.ToString(Inv);
        if (_bd.NachLogin(login) is { } b) return b;
        var sch = s.Schueler.FirstOrDefault(x => x.Id == schuelerId);
        // Berufsschule: Ausbilderin bzw. Ausbilder des Betriebs; sonst die Familie
        var name = sch is null ? "Erziehungsberechtigte" : Bildungsgang(s, sch.Klasse) == "bs" ? $"Ausbildungsbetrieb ({sch.Vorname} {sch.Name})" : $"Familie {sch.Name}";
        var neu = Anlegen(login, Rollen.Eltern, "", name);
        _bd.SchuelerZuordnen(neu.Id, new[] { schuelerId });
        return _bd.Holen(neu.Id)!;
    }

    private Benutzer Anlegen(string login, string rolle, string element, string name)
    {
        // gesperrt und ohne bekanntes Passwort (schnell, ohne eigenes Hashen je Konto)
        return _bd.AnlegenGesperrt(login, rolle, element, name);
    }
}

/// <summary>Fester Zufall (SplitMix64) aus einem Startwert und den Teilen des Ereignisses: gleiche Eingabe, gleiche Folge.</summary>
public sealed class Zufall
{
    private ulong _s;

    public Zufall(ulong startwert) => _s = startwert;

    public static Zufall Fuer(long seed, params object[] teile)
    {
        var h = 14695981039346656037UL ^ (ulong)seed;
        foreach (var t in teile)
        {
            var text = t switch { DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), _ => Convert.ToString(t, CultureInfo.InvariantCulture) ?? "" };
            foreach (var c in text) { h ^= c; h *= 1099511628211UL; }
            h ^= '|'; h *= 1099511628211UL;
        }
        var z = new Zufall(h);
        z.Naechste();
        return z;
    }

    public ulong Naechste()
    {
        var z = _s += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Gleichverteilt in [0, 1).</summary>
    public double Wert() => (Naechste() >> 11) * (1.0 / (1UL << 53));
    public bool Chance(double p) => Wert() < p;
    /// <summary>Ganze Zahl von min bis max (einschließlich).</summary>
    public int Zahl(int min, int max) => max <= min ? min : min + (int)(Wert() * (max - min + 1));
    public T Wahl<T>(IReadOnlyList<T> l) => l[Math.Min(l.Count - 1, (int)(Wert() * l.Count))];

    public T Gewichtet<T>(IReadOnlyList<T> l, Func<T, double> gewicht)
    {
        var summe = l.Sum(gewicht);
        var x = Wert() * summe;
        foreach (var e in l) { x -= gewicht(e); if (x < 0) return e; }
        return l[^1];
    }

    /// <summary>Platzhalter {a}, {b}, {s} durch kleine Zahlen ersetzen (Buchseiten, Aufgaben).</summary>
    public string Zahlen(string text) => text.Replace("{s}", Zahl(12, 210).ToString(CultureInfo.InvariantCulture))
        .Replace("{a}", Zahl(1, 6).ToString(CultureInfo.InvariantCulture)).Replace("{b}", Zahl(7, 12).ToString(CultureInfo.InvariantCulture));
}
