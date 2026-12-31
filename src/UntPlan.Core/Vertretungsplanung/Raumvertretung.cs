using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>Antwort auf die Frage „Kollision! Der Raum … ist bereits in einem Unterricht verplant.“</summary>
public enum RaumKollisionsLoesung
{
    /// <summary>Raum nicht verplanen.</summary>
    NichtVerplanen,
    /// <summary>Raum mit Kollision verplanen (beide Unterrichte im selben Raum).</summary>
    MitKollision,
    /// <summary>Raum ohne Kollision verplanen: der andere Unterricht verliert den Raum (erzeugt eine offene Raumvertretung).</summary>
    OhneKollision,
    /// <summary>Räume tauschen: der andere Unterricht erhält den bisherigen Raum (zwei Raumvertretungen).</summary>
    RaeumeTauschen,
    /// <summary>Mehrere Stunden gewählt: Raum nur in den Stunden verplanen, in denen er frei ist (belegte bzw. gesperrte Stunden bleiben unverändert).</summary>
    NurFreieStunden,
}

/// <summary>Eine Zeile der Liste „Mögliche Räume“ (Vertretungsvorschlag, Reiter Räume, und Dialog Raum zuordnen / löschen).</summary>
/// <param name="Ausweichraum">Ausw-Rm.: Ausweichraum des nicht verfügbaren (ursprünglichen) Raumes.</param>
/// <param name="AusweichStammraum">Ausw-Sr.: Ausweichraum des Stammraumes der Klasse.</param>
/// <param name="Belegung">Unterricht, der den Raum in einer der Stunden belegt.</param>
/// <param name="KapazitaetDiff">Kapazität des Raumes minus benötigte Kapazität (negativ = zu klein), null wenn unbekannt.</param>
/// <param name="Zeiten">Alle betrachteten Stunden (bei mehreren gewählten Stunden bzw. einem Stundenblock mehr als eine).</param>
/// <param name="GesperrteZeiten">Stunden, in denen der Raum gesperrt ist.</param>
public sealed record RaumMoeglichkeit(Raum Raum, bool Ausweichraum, bool AusweichStammraum, bool Gesperrt, IReadOnlyList<(int Stunde, TagesEintrag Eintrag)> Belegung,
    string Raumgruppen, string Gang, string Statistik, int? KapazitaetDiff,
    IReadOnlyList<(DateOnly Datum, int Stunde)>? Zeiten = null, IReadOnlyList<(DateOnly Datum, int Stunde)>? GesperrteZeiten = null,
    IReadOnlyList<(DateOnly Datum, int Stunde)>? BelegteZeiten = null)
{
    /// <summary>Spalte „Besetzt“: belegt oder gesperrt (in mindestens einer der Stunden).</summary>
    public bool Besetzt => Gesperrt || Belegung.Count > 0;

    /// <summary>Anzahl der betrachteten Stunden.</summary>
    public int StundenAnzahl => Math.Max(1, Zeiten?.Count ?? 1);

    /// <summary>Stunden, in denen der Raum belegt oder gesperrt ist.</summary>
    public IReadOnlyList<(DateOnly Datum, int Stunde)> NichtFreieZeiten =>
        (BelegteZeiten ?? Array.Empty<(DateOnly, int)>()).Concat(GesperrteZeiten ?? Array.Empty<(DateOnly, int)>()).Distinct().OrderBy(x => x.Item1).ThenBy(x => x.Item2).ToList();

    /// <summary>Anzahl der Stunden, in denen der Raum belegt bzw. gesperrt ist (ohne Stundenangaben: 1, wenn besetzt).</summary>
    public int BesetzteStunden => Zeiten is null ? (Besetzt ? 1 : 0) : NichtFreieZeiten.Count;

    /// <summary>Mehrere Stunden gewählt und der Raum ist nur in einem Teil davon belegt bzw. gesperrt.</summary>
    public bool Teilweise => Besetzt && StundenAnzahl > 1 && BesetzteStunden < StundenAnzahl;

    /// <summary>Text der Spalte „Besetzt“: Häkchen, bei teilweiser Belegung „2/4“ (belegte von gewählten Stunden).</summary>
    public string BesetztText => !Besetzt ? "" : Teilweise ? $"{BesetzteStunden}/{StundenAnzahl}" : "✔";
}

/// <summary>Prüfung eines Raumes für eine gewählte Vertretungszeile: Unterricht, der ihn zur Stunde belegt, bzw. Raumsperre.</summary>
public sealed record RaumZeitPruefung(Vertretung Zeile, IReadOnlyList<TagesEintrag> Belegung, bool Gesperrt)
{
    /// <summary>Raum ist in dieser Stunde frei.</summary>
    public bool Frei => !Gesperrt && Belegung.Count == 0;
}

/// <summary>Angaben für den linken Teil des Dialogs „Raum zuordnen / löschen“.</summary>
public sealed record RaumAuswahlInfo(int? UnterrichtId, string Stunden, int BenoetigteKapazitaet, int? UrspruenglicherRaum, int? Stammraum);

/// <summary>
/// Raumvertretungen: freie und besetzte Räume für eine Stunde bzw. einen Stundenblock suchen und zuordnen. Ist der Raum
/// besetzt, wird je nach Antwort eine Kollision erzeugt, der andere Unterricht verdrängt (offene Raumvertretung) oder
/// werden die Räume getauscht (zwei Raumvertretungen).
/// </summary>
public static class Raumvertretungen
{
    /// <summary>Stundenblock (Doppelstunde, Block) des Unterrichts an diesem Tag, der die Stunde enthält.</summary>
    public static List<int> Block(Schuldatei d, DateOnly datum, int stunde, int? unterrichtId, int? zeile)
    {
        if (unterrichtId is not int uid) return new List<int> { stunde };
        var tp = Tagesplan.Berechnen(d, datum);
        bool Hat(int s) => tp.Stunde(s).Any(e => e.Findetstatt && Gehoert(e, uid, zeile));
        if (!Hat(stunde)) return new List<int> { stunde };
        var von = stunde;
        while (von > 1 && Hat(von - 1)) von--;
        var bis = stunde;
        while (bis < d.Zeitraster.StundenProTag && Hat(bis + 1)) bis++;
        return Enumerable.Range(von, bis - von + 1).ToList();
    }

    internal static bool Gehoert(TagesEintrag e, int unterrichtId, int? zeile) =>
        (e.Regel?.Unterricht.Id ?? e.Vertretung?.UnterrichtId) == unterrichtId && (zeile is null || (e.Regel?.ZeilenIndex ?? e.Vertretung?.ZeilenIndex) == zeile);

    /// <summary>Benötigte Kapazität: Schülerzahl der Klassen, sonst Kapazität des ursprünglichen Raumes.</summary>
    public static int BenoetigteKapazitaet(Schuldatei d, IEnumerable<int> klassenIds, int? raumId)
    {
        var schueler = d.Klassen.Where(k => klassenIds.Contains(k.Id)).Sum(k => k.Schuelerzahl);
        if (schueler > 0) return schueler;
        return raumId is int r ? d.Raeume.FirstOrDefault(x => x.Id == r)?.Kapazitaet ?? 0 : 0;
    }

    /// <summary>Stammraum der (ersten) Klasse mit eingetragenem Klassenraum.</summary>
    public static int? Stammraum(Schuldatei d, IEnumerable<int> klassenIds) =>
        klassenIds.Select(k => d.Klassen.FirstOrDefault(x => x.Id == k)?.StammraumId).FirstOrDefault(x => x.HasValue);

    /// <summary>Ausweichraum-Ring eines Raumes (Ausweichraum, dessen Ausweichraum …).</summary>
    public static HashSet<int> Ausweichraeume(Schuldatei d, int? raumId)
    {
        var res = new HashSet<int>();
        if (raumId is not int x) return res;
        for (var i = 0; i < 50 && d.Raeume.FirstOrDefault(r => r.Id == x) is { AusweichraumId: int a } && a != raumId && res.Add(a); i++) x = a;
        return res;
    }

    /// <summary>Linker Teil des Dialogs: Unterricht, benötigte Kapazität, ursprünglicher Raum und Stammraum.</summary>
    public static RaumAuswahlInfo Info(Schuldatei d, Vertretung v)
    {
        var tag = Planung.Planungsdienst.TageKurz[((int)v.Datum.DayOfWeek + 6) % 7];
        return new RaumAuswahlInfo(v.UnterrichtId, $"{tag}-{v.Stunde}", BenoetigteKapazitaet(d, v.NeueKlassenIds, v.RaumId), v.RaumId, Stammraum(d, v.NeueKlassenIds));
    }

    /// <summary>
    /// Mögliche Räume für die Stunde(n): alle nicht ignorierten Räume in Stammdatenreihenfolge. Belegte und gesperrte
    /// Räume nur mit <paramref name="auchBesetzte"/>.
    /// </summary>
    /// <param name="eigene">Gehört ein Tageseintrag zur betrachteten Stunde selbst (belegt den Raum also nicht)?</param>
    public static List<RaumMoeglichkeit> MoeglicheRaeume(Schuldatei d, DateOnly datum, IReadOnlyList<int> stunden, Func<TagesEintrag, bool> eigene,
        IReadOnlyList<int> klassenIds, int? urspruenglicherRaum, bool auchBesetzte) =>
        MoeglicheRaeume(d, stunden.Distinct().Select(s => (datum, s, eigene)).ToList(), klassenIds, urspruenglicherRaum, auchBesetzte);

    /// <summary>
    /// Mögliche Räume für mehrere Stunden (auch an verschiedenen Tagen), jede Stunde für sich geprüft. Ohne
    /// <paramref name="auchBesetzte"/> erscheinen bei mehreren Stunden auch Räume, die nur in einem Teil davon frei sind
    /// (<see cref="RaumMoeglichkeit.Teilweise"/>); Räume, die in keiner Stunde frei sind, fehlen.
    /// </summary>
    private static List<RaumMoeglichkeit> MoeglicheRaeume(Schuldatei d, IReadOnlyList<(DateOnly Datum, int Stunde, Func<TagesEintrag, bool> Eigene)> zeiten,
        IReadOnlyList<int> klassenIds, int? urspruenglicherRaum, bool auchBesetzte)
    {
        var plaene = zeiten.Select(z => z.Datum).Distinct().ToDictionary(x => x, x => Tagesplan.Berechnen(d, x));
        var ring = Ausweichraeume(d, urspruenglicherRaum);
        var ringSr = Ausweichraeume(d, Stammraum(d, klassenIds));
        var kap = BenoetigteKapazitaet(d, klassenIds, urspruenglicherRaum);
        var gaenge = d.Gaenge.ToDictionary(g => g.Id, g => g.Kurzname);
        var alle = zeiten.Select(z => (z.Datum, z.Stunde)).ToList();
        var res = new List<RaumMoeglichkeit>();
        foreach (var r in Stammdaten.Sortiert(d.Raeume).Where(r => !r.Ignorieren))
        {
            var gesperrteZeiten = zeiten.Where(z => Absenzen.RaumGesperrt(d, r.Id, z.Datum, z.Stunde)).Select(z => (z.Datum, z.Stunde)).ToList();
            var belegung = new List<(int, TagesEintrag)>();
            var belegteZeiten = new List<(DateOnly, int)>();
            foreach (var z in zeiten)
            {
                var b = plaene[z.Datum].Stunde(z.Stunde).Where(e => e.Findetstatt && e.RaumIds.Contains(r.Id) && !z.Eigene(e)).ToList();
                if (b.Count == 0) continue;
                belegteZeiten.Add((z.Datum, z.Stunde));
                belegung.AddRange(b.Select(e => (z.Stunde, e)));
            }
            var nichtFrei = belegteZeiten.Concat(gesperrteZeiten).Distinct().Count();
            // ohne „besetzte Räume“: nur Räume, die in mindestens einer Stunde frei sind (bei einer einzelnen Stunde also nur freie)
            if (nichtFrei > 0 && !auchBesetzte && (alle.Count <= 1 || nichtFrei >= alle.Count)) continue;
            res.Add(new RaumMoeglichkeit(r, ring.Contains(r.Id), ringSr.Contains(r.Id), gesperrteZeiten.Count > 0, belegung,
                string.Join(",", d.Raumgruppen.Where(g => g.RaumIds.Contains(r.Id)).Select(g => g.Kurzname)),
                r.GangId is int gid && gaenge.TryGetValue(gid, out var gn) ? gn : "", r.Statistik,
                kap > 0 && r.Kapazitaet > 0 ? r.Kapazitaet - kap : null, alle, gesperrteZeiten, belegteZeiten));
        }
        return res;
    }

    /// <summary>
    /// Mögliche Räume für mehrere gewählte Vertretungszeilen (z. B. vier markierte Stunden im Vertretungsvorschlag): jede Stunde wird
    /// einzeln geprüft, Räume mit freien und belegten Stunden sind als <see cref="RaumMoeglichkeit.Teilweise"/> gekennzeichnet.
    /// </summary>
    public static List<RaumMoeglichkeit> MoeglicheRaeume(Schuldatei d, IReadOnlyList<Vertretung> zeilen, bool auchBesetzte)
    {
        if (zeilen.Count == 0) return new();
        var v = zeilen[0];
        var zeiten = zeilen.GroupBy(x => (x.Datum, x.Stunde)).OrderBy(g => g.Key.Datum).ThenBy(g => g.Key.Stunde)
            .Select(g => (g.Key.Datum, g.Key.Stunde, (Func<TagesEintrag, bool>)(e => g.Any(x => IstEigene(e, x))))).ToList();
        return MoeglicheRaeume(d, zeiten, v.NeueKlassenIds, v.RaumId, auchBesetzte);
    }

    /// <summary>Mögliche Räume für eine Vertretungszeile (Reiter „Räume“ des Vertretungsvorschlags).</summary>
    public static List<RaumMoeglichkeit> MoeglicheRaeume(Schuldatei d, Vertretung v, bool auchBesetzte, bool stundenblock)
    {
        var stunden = stundenblock ? Block(d, v.Datum, v.Stunde, v.UnterrichtId, v.ZeilenIndex) : new List<int> { v.Stunde };
        return MoeglicheRaeume(d, v.Datum, stunden, e => IstEigene(e, v), v.NeueKlassenIds, v.RaumId, auchBesetzte);
    }

    private static bool IstEigene(TagesEintrag e, Vertretung v) =>
        e.Vertretung == v || (e.Vertretung is null && v.UnterrichtId is int u && e.Regel != null && e.Regel.Unterricht.Id == u && e.Regel.ZeilenIndex == v.ZeilenIndex)
        // weitere Kopplungszeilen desselben Unterrichts belegen den Raum gemeinsam mit dieser Stunde (kein fremder Unterricht)
        || (v.UnterrichtId is int ku && (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) == ku);

    /// <summary>
    /// Gehören zwei Einträge zur selben (gekoppelten) Stunde – Kopplungszeilen desselben Unterrichts? Sie teilen sich einen Raum und
    /// sind bei einer Raumänderung kein Hindernis (sonst verlöre beim zeilenweisen Umziehen jede frühere Zeile ihren neuen Raum).
    /// </summary>
    internal static bool GleicherUnterricht(TagesEintrag a, TagesEintrag b) =>
        (a.Unterricht?.Id ?? a.Vertretung?.UnterrichtId) is int ua && ua == (b.Unterricht?.Id ?? b.Vertretung?.UnterrichtId);

    /// <summary>Bester Ersatzraum: freier Ausweichraum, dann Ausweichraum des Stammraumes, sonst (wenn erlaubt) freier Raum mit ausreichender Kapazität.</summary>
    public static Raum? BesterRaum(Schuldatei d, Vertretung v, bool nurAusweichraeume, bool stundenblock = false)
    {
        var liste = MoeglicheRaeume(d, v, false, stundenblock).Where(r => r.Raum.Id != v.RaumId && !r.Besetzt).ToList();
        return (liste.FirstOrDefault(r => r.Ausweichraum) ?? liste.FirstOrDefault(r => r.AusweichStammraum)
                ?? (nurAusweichraeume ? null : liste.Where(r => r.KapazitaetDiff is null or >= 0).OrderBy(r => r.KapazitaetDiff ?? int.MaxValue).FirstOrDefault()))?.Raum;
    }

    /// <summary>Zeile, die die Stunde eines Unterrichts im tagesaktuellen Plan beschreibt (wird bei Bedarf als Raumvertretung angelegt).</summary>
    public static Vertretung ZeileFuer(Schuldatei d, Tagesplan tp, TagesEintrag e, string benutzer = "")
    {
        if (e.Vertretung is { } v) return v;
        var r = e.Regel ?? throw new InvalidOperationException("Die Stunde gehört zu keinem Unterricht.");
        v = new Vertretung
        {
            Id = d.NeueId(), Datum = tp.Datum, Stunde = e.Stunde, UnterrichtId = r.Unterricht.Id, ZeilenIndex = r.ZeilenIndex, LehrerId = r.LehrerId, VertreterId = r.LehrerId,
            FachId = r.FachId, KlassenIds = Vertretungen.KlassenDerZeile(r), RaumId = r.RaumId, Art = VertretungsArt.Raumvertretung, Quelle = VertretungsQuelle.Manuell,
            Schuelergruppe = VeranstaltungsLogik.Schuelergruppe(r), Bearbeitet = true, Benutzer = benutzer,
        };
        d.Vertretungen.Add(v);
        return v;
    }

    /// <summary>
    /// Abgleich eines Tages: Raumvertretungen einer Kopplungszeile gelten auch für die übrigen Zeilen desselben Unterrichts, die
    /// in derselben Stunde im selben Raum stattfinden und noch keine eigene Vertretung haben (auch für ältere Dateien, in denen nur
    /// eine Zeile umgezogen ist). Die Vertretungsliste zeigt sie als eine Zeile mit allen Klassen.
    /// </summary>
    public static void KopplungAngleichen(Schuldatei d, DateOnly datum)
    {
        // neuer Raum, Zusatzraum, verdrängter oder gelöschter Raum („???“: manuelle Raumvertretung ohne Raum) – jede Raumänderung
        // (nicht bei einer Raumänderung nur dieser Zeile: der übrige Teil der Kopplung bleibt in seinem Raum)
        var quellen = d.Vertretungen.Where(v => v.Datum == datum && v.Art == VertretungsArt.Raumvertretung && v.UnterrichtId.HasValue && !v.RaumNurZeile
                                                && v.RaumId.HasValue && (v.VertretungsraumId != v.RaumId || v.ZusatzraumIds.Count > 0 || v.RaumVerdraengt)
                                                && (v.VertretungsraumId != null || v.ZusatzraumIds.Count > 0 || v.RaumVerdraengt || v.Quelle == VertretungsQuelle.Manuell)).ToList();
        if (quellen.Count == 0) return;
        var tp = Tagesplan.Berechnen(d, datum);
        foreach (var v in quellen)
            foreach (var e in tp.Stunde(v.Stunde).Where(x => x.Vertretung is null && x.Findetstatt && x.Regel is { } r
                         && GemeinsamerUnterricht(r, v.UnterrichtId!.Value, v.ZeilenIndex, v.LehrerId, v.FachId)
                         && x.RaumIds.Count > 0 && x.RaumIds[0] == v.RaumId).ToList())
            {
                var w = ZeileFuer(d, tp, e, v.Benutzer);
                w.VertretungsraumId = v.VertretungsraumId;
                w.ZusatzraumIds = v.ZusatzraumIds.ToList();
                w.RaumVerdraengt = v.RaumVerdraengt;
                w.RaumGesperrt = v.RaumGesperrt;
                w.RaumAbwesenheitId = v.RaumAbwesenheitId;
                w.RaumVorSperre = v.RaumVorSperre;
                w.ZusatzraeumeVorSperre = v.ZusatzraeumeVorSperre?.ToList();
                w.RaeumeTrotzSperre = v.RaeumeTrotzSperre?.ToList();
                e.Vertretung = w;
            }
    }

    /// <summary>
    /// Gehört die Stunde zur selben gemeinsamen Stunde: andere Zeile derselben Kopplung bzw. paralleler Unterricht derselben
    /// Lehrkraft im selben Fach (z. B. ET13 und INF13/ING13 als zwei Unterrichte) – UntPlanWeb zeigt beides als eine Karte.
    /// </summary>
    private static bool GemeinsamerUnterricht(RegelStunde r, int unterrichtId, int zeile, int? lehrerId, int? fachId) =>
        r.Unterricht.Id == unterrichtId ? r.ZeilenIndex != zeile : lehrerId is int l && r.LehrerId == l && r.FachId == fachId;

    private static void RaumSetzen(Schuldatei d, Vertretung v, int? raumId, bool zusaetzlich, int? bisheriger, string benutzer)
    {
        if (zusaetzlich && raumId is int z)
        {
            // der bisherige Raum bleibt (wird bei einer neuen Raumvertretung ausdrücklich eingetragen)
            if (v.VertretungsraumId is null && bisheriger is int b && v.Art == VertretungsArt.Raumvertretung) v.VertretungsraumId = b;
            if (!v.ZusatzraumIds.Contains(z) && v.VertretungsraumId != z) v.ZusatzraumIds.Add(z);
        }
        else
        {
            v.VertretungsraumId = raumId;
            v.ZusatzraumIds.Remove(raumId ?? -1);
            v.RaumVerdraengt = false;
            if (raumId is null && v.Art != VertretungsArt.Raumvertretung) v.RaumVerdraengt = true;
        }
        Raumsperren.RaumGewaehlt(d, v);
        if (v.Art == VertretungsArt.Vertretung && v.VertreterId != null && v.VertreterId == v.LehrerId) v.Art = VertretungsArt.Raumvertretung;
        v.Bearbeitet = true;
        v.Geaendert = DateTime.Now;
        if (!string.IsNullOrEmpty(benutzer)) v.Benutzer = benutzer;
    }

    /// <summary>Unterricht, der den Raum zur Stunde belegt (ohne die Stunde selbst).</summary>
    public static List<TagesEintrag> Belegung(Schuldatei d, DateOnly datum, int stunde, int raumId, Func<TagesEintrag, bool> eigene) =>
        Tagesplan.Berechnen(d, datum).Stunde(stunde).Where(e => e.Findetstatt && e.RaumIds.Contains(raumId) && !eigene(e)).ToList();

    /// <summary>
    /// Raum für die Stunde(n) eines Unterrichts zuordnen (null = Raum löschen). Liefert die geänderten bzw. neuen Vertretungszeilen.
    /// </summary>
    /// <param name="nurZeile">true: nur diese Kopplungszeile zieht um (die übrigen Zeilen im gemeinsamen Raum bleiben); false: die Kopplung im
    /// gemeinsamen Raum zieht mit um; null: wie bisher für diese Zeile festgelegt (neue Zeilen: die ganze Kopplung).</param>
    public static List<Vertretung> Zuordnen(Schuldatei d, int unterrichtId, int zeile, DateOnly datum, IEnumerable<int> stunden, int? raumId, bool zusaetzlich,
        RaumKollisionsLoesung loesung, string benutzer = "", bool? nurZeile = null)
    {
        var res = new List<Vertretung>();
        if (loesung == RaumKollisionsLoesung.NichtVerplanen) return res;
        foreach (var s in stunden)
        {
            var tp = Tagesplan.Berechnen(d, datum);
            var e = tp.Stunde(s).FirstOrDefault(x => x.Findetstatt && Gehoert(x, unterrichtId, zeile));
            if (e is null) continue;
            res.AddRange(ZuordnenEintrag(d, tp, e, raumId, zusaetzlich, loesung, benutzer, nurZeile));
        }
        return res;
    }

    /// <summary>Raum für eine Vertretungszeile zuordnen (Vertretungsfenster, Vertretungsvorschlag), auch für Stunden ohne Unterricht (Sondereinsatz).</summary>
    /// <param name="nurZeile">Siehe <see cref="Zuordnen(Schuldatei, int, int, DateOnly, IEnumerable{int}, int?, bool, RaumKollisionsLoesung, string, bool?)"/>.</param>
    public static List<Vertretung> Zuordnen(Schuldatei d, Vertretung v, int? raumId, bool zusaetzlich, RaumKollisionsLoesung loesung, string benutzer = "", bool? nurZeile = null)
    {
        if (loesung == RaumKollisionsLoesung.NichtVerplanen) return new();
        var tp = Tagesplan.Berechnen(d, v.Datum);
        var e = tp.Stunde(v.Stunde).FirstOrDefault(x => x.Vertretung == v) ?? tp.Stunde(v.Stunde).FirstOrDefault(x => x.Findetstatt && x.Vertretung is null && v.UnterrichtId is int u && Gehoert(x, u, v.ZeilenIndex));
        if (e is null)
        {
            // Stunde findet nicht statt (z. B. offene Raumvertretung einer entfallenen Stunde): nur die Zeile ändern
            RaumSetzen(d, v, raumId, zusaetzlich, v.VertretungsraumId ?? v.RaumId, benutzer);
            if (nurZeile is bool nz) v.RaumNurZeile = nz;
            return new() { v };
        }
        if (e.Vertretung is null) e.Vertretung = v;
        return ZuordnenEintrag(d, tp, e, raumId, zusaetzlich, loesung, benutzer, nurZeile);
    }

    private static List<Vertretung> ZuordnenEintrag(Schuldatei d, Tagesplan tp, TagesEintrag e, int? raumId, bool zusaetzlich, RaumKollisionsLoesung loesung, string benutzer,
        bool? nurZeile)
    {
        var res = new List<Vertretung>();
        // nur freie Stunden: belegte bzw. gesperrte Stunden bleiben unverändert
        if (loesung == RaumKollisionsLoesung.NurFreieStunden && raumId is int nf &&
            (Absenzen.RaumGesperrt(d, nf, tp.Datum, e.Stunde) || tp.Stunde(e.Stunde).Any(x => x != e && x.Findetstatt && x.RaumIds.Contains(nf) && !GleicherUnterricht(x, e))))
            return res;
        var bisher = e.RaumIds.Count > 0 ? e.RaumIds[0] : (int?)null;
        var hindernisse = raumId is int r && loesung is RaumKollisionsLoesung.OhneKollision or RaumKollisionsLoesung.RaeumeTauschen
            ? tp.Stunde(e.Stunde).Where(x => x != e && x.Findetstatt && x.RaumIds.Contains(r) && !GleicherUnterricht(x, e)).ToList()
            : new List<TagesEintrag>();
        var v = ZeileFuer(d, tp, e, benutzer);
        RaumSetzen(d, v, raumId, zusaetzlich, bisher, benutzer);
        res.Add(v);
        // Raumänderung nur dieser Zeile (Teil der Kopplung): ausdrücklich gewählt bzw. – ohne Angabe – wie bisher für die Zeile festgelegt.
        // Eine Prüfungszeile zieht nie die übrigen Zeilen mit: Zeilen anderer Lehrkräfte gehören nicht zur Prüfung (eigener Block daneben)
        var nurDiese = nurZeile ?? v.RaumNurZeile;
        if (v.Art == VertretungsArt.Raumvertretung || nurZeile.HasValue) v.RaumNurZeile = nurDiese;
        // Kopplung im gemeinsamen Raum: die übrigen Zeilen desselben Unterrichts ziehen mit um (wie im Vorbild – in der
        // Vertretungsliste eine Zeile mit allen Klassen); Zeilen in eigenen Räumen bzw. mit anderer Vertretung bleiben. Ist diese Zeile
        // zuvor allein umgezogen (Teil der Kopplung), kommen die Zeilen mit, die noch im gemeinsamen Raum laut Stundenplan sitzen
        if (e.Regel is { } er && bisher is int gemeinsam && !nurDiese && v.Art != VertretungsArt.Klausur)
            foreach (var k in tp.Stunde(e.Stunde).Where(x => x != e && x.Findetstatt && x.Regel is { } kr
                         && GemeinsamerUnterricht(kr, er.Unterricht.Id, er.ZeilenIndex, er.LehrerId, er.FachId)
                         && x.RaumIds.Count > 0 && (x.RaumIds[0] == gemeinsam || (er.RaumId is int ur && kr.RaumId == ur && x.RaumIds[0] == ur))
                         && (x.Vertretung is null || x.Vertretung.Art == VertretungsArt.Raumvertretung)).ToList())
            {
                var w = ZeileFuer(d, tp, k, benutzer);
                RaumSetzen(d, w, raumId, zusaetzlich, k.RaumIds[0], benutzer);
                w.RaumNurZeile = false;
                res.Add(w);
            }
        foreach (var h in hindernisse)
        {
            var w = h.Vertretung ?? (h.Regel != null ? ZeileFuer(d, tp, h, benutzer) : null);
            if (w is null) continue;
            if (w.ZusatzraumIds.Remove(raumId!.Value) && w.VertretungsraumId != raumId && h.RaumIds.Count > 1) { res.Add(w); continue; }
            if (loesung == RaumKollisionsLoesung.RaeumeTauschen && bisher is int alt && alt != raumId)
                RaumSetzen(d, w, alt, false, null, benutzer);
            else
            {
                // Raum freigeben: der andere Unterricht hat keinen Raum mehr (offen „???“)
                w.VertretungsraumId = null;
                w.RaumVerdraengt = true;
                if (w.Art == VertretungsArt.Vertretung && w.VertreterId != null && w.VertreterId == w.LehrerId) w.Art = VertretungsArt.Raumvertretung;
                w.Bearbeitet = true;
                w.Geaendert = DateTime.Now;
                if (!string.IsNullOrEmpty(benutzer)) w.Benutzer = benutzer;
            }
            res.Add(w);
        }
        return res;
    }

    /// <summary>
    /// Raum für jede gewählte Vertretungszeile einzeln prüfen: Unterricht, der ihn zur Stunde belegt (ohne die Stunde selbst und
    /// ohne Kopplungszeilen desselben Unterrichts), bzw. Raumsperre. Pausenaufsichten belegen keinen Raum und gelten als frei.
    /// </summary>
    public static List<RaumZeitPruefung> Pruefen(Schuldatei d, IEnumerable<Vertretung> zeilen, int raumId)
    {
        var plaene = new Dictionary<DateOnly, Tagesplan>();
        var res = new List<RaumZeitPruefung>();
        foreach (var v in zeilen.OrderBy(x => x.Datum).ThenBy(x => x.Stunde))
        {
            if (v.Art == VertretungsArt.Pausenaufsicht) { res.Add(new RaumZeitPruefung(v, Array.Empty<TagesEintrag>(), false)); continue; }
            if (!plaene.TryGetValue(v.Datum, out var tp)) plaene[v.Datum] = tp = Tagesplan.Berechnen(d, v.Datum);
            var belegung = tp.Stunde(v.Stunde).Where(e => e.Findetstatt && e.RaumIds.Contains(raumId) && !IstEigene(e, v)).ToList();
            res.Add(new RaumZeitPruefung(v, belegung, Absenzen.RaumGesperrt(d, raumId, v.Datum, v.Stunde)));
        }
        return res;
    }

    /// <summary>
    /// Raum mehreren Vertretungszeilen zuordnen. Bei <see cref="RaumKollisionsLoesung.NurFreieStunden"/> erhalten nur die Zeilen den
    /// Raum, in deren Stunde er frei ist; die übrigen bleiben unverändert. Liefert die geänderten bzw. neuen Vertretungszeilen.
    /// </summary>
    public static List<Vertretung> Zuordnen(Schuldatei d, IEnumerable<Vertretung> zeilen, int raumId, bool zusaetzlich, RaumKollisionsLoesung loesung, string benutzer = "")
    {
        var res = new List<Vertretung>();
        if (loesung == RaumKollisionsLoesung.NichtVerplanen) return res;
        var liste = zeilen.ToList();
        if (loesung == RaumKollisionsLoesung.NurFreieStunden)
        {
            liste = Pruefen(d, liste, raumId).Where(p => p.Frei).Select(p => p.Zeile).ToList();
            loesung = RaumKollisionsLoesung.MitKollision;
        }
        foreach (var v in liste.OrderBy(x => x.Datum).ThenBy(x => x.Stunde))
            foreach (var w in Zuordnen(d, v, raumId, zusaetzlich, loesung, benutzer))
                if (!res.Contains(w)) res.Add(w);
        return res;
    }

    /// <summary>„3.“, „3. und 4.“ bzw. „1., 3. und 4.“</summary>
    public static string StundenText(IEnumerable<int> stunden)
    {
        var l = stunden.Distinct().OrderBy(x => x).Select(x => $"{x}.").ToList();
        return l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " und " + l[^1];
    }

    /// <summary>„am 7.11. in der 3. und 4. Stunde“; bei mehreren Tagen je Tag „am 7.11. in der 3. Stunde, am 8.11. in der 2. Stunde“.</summary>
    public static string ZeitenText(IEnumerable<(DateOnly Datum, int Stunde)> zeiten) =>
        string.Join(", ", zeiten.GroupBy(z => z.Datum).OrderBy(g => g.Key).Select(g => $"am {g.Key.Day}.{g.Key.Month}. in der {StundenText(g.Select(x => x.Stunde))} Stunde"));

    private static string EintragText(DatenIndex ix, TagesEintrag e) =>
        $"Unt. {e.Unterricht?.Id.ToString() ?? "V" + e.Vertretung?.Id}: " +
        string.Join(", ", new[] { ix.KKlassen(e.KlassenIds), string.Join(",", e.LehrerIds.Select(ix.KLehrer)), ix.KFach(e.FachId), string.Join(",", e.RaumIds.Select(ix.KRaum)) }.Where(x => x.Length > 0));

    /// <summary>
    /// Text der Kollisionsfrage für mehrere gewählte Stunden, jede Stunde einzeln geprüft: „Kollision! Der Raum A207 ist am 7.11. in
    /// der 3. und 4. Stunde nicht frei (2 von 4 gewählten Stunden).“, je belegter Stunde der belegende Unterricht bzw. „Raum gesperrt“
    /// und die Stunden, in denen der Raum frei ist. Bei einer einzelnen Stunde der bisherige Text.
    /// </summary>
    public static string KollisionsText(Schuldatei d, Raum raum, IReadOnlyList<RaumZeitPruefung> pruefung)
    {
        var zeiten = pruefung.GroupBy(p => (p.Zeile.Datum, p.Zeile.Stunde)).OrderBy(g => g.Key.Datum).ThenBy(g => g.Key.Stunde).ToList();
        var nichtFrei = zeiten.Where(g => g.Any(p => !p.Frei)).ToList();
        if (zeiten.Count == 1 && nichtFrei.Count == 1 && nichtFrei[0].All(p => !p.Gesperrt))
            return KollisionsText(d, raum, zeiten[0].Key.Datum, zeiten[0].Key.Stunde, nichtFrei[0].SelectMany(p => p.Belegung).Distinct());
        var ix = new DatenIndex(d);
        var zeilen = new List<string>();
        foreach (var g in nichtFrei)
        {
            var grund = g.SelectMany(p => p.Belegung).Distinct().Select(e => EintragText(ix, e)).Distinct().ToList();
            if (g.Any(p => p.Gesperrt)) grund.Insert(0, "Raum gesperrt");
            zeilen.Add($"{g.Key.Datum.Day}.{g.Key.Datum.Month}., {g.Key.Stunde}. Stunde: {string.Join("; ", grund)}");
        }
        var frei = zeiten.Where(g => g.All(p => p.Frei)).Select(g => g.Key).ToList();
        var text = $"Kollision! Der Raum {raum.Kurzname} ist {ZeitenText(nichtFrei.Select(g => g.Key))} nicht frei ({nichtFrei.Count} von {zeiten.Count} gewählten Stunden).\n\n"
                   + string.Join("\n", zeilen);
        text += frei.Count > 0 ? $"\n\nFrei ist der Raum {ZeitenText(frei)}." : "\n\nIn keiner der gewählten Stunden ist der Raum frei.";
        return text;
    }

    /// <summary>Text der Kollisionsfrage: „Kollision! Der Raum R1b ist am 7.11. in der 5. Stunde bereits in einem Unterricht verplant.“ und „Unt. 64: 1b, Cer, Bio, R1b“.</summary>
    public static string KollisionsText(Schuldatei d, Raum raum, DateOnly datum, int stunde, IEnumerable<TagesEintrag> belegung)
    {
        var ix = new DatenIndex(d);
        var zeilen = belegung.Select(e => $"Unt. {e.Unterricht?.Id.ToString() ?? "V" + e.Vertretung?.Id}: " +
                                          string.Join(", ", new[] { ix.KKlassen(e.KlassenIds), string.Join(",", e.LehrerIds.Select(ix.KLehrer)), ix.KFach(e.FachId), string.Join(",", e.RaumIds.Select(ix.KRaum)) }.Where(x => x.Length > 0)));
        return $"Kollision! Der Raum {raum.Kurzname} ist am {datum.Day}.{datum.Month}. in der {stunde}. Stunde bereits in einem Unterricht verplant.\n\n" + string.Join("\n", zeilen.Distinct());
    }
}
