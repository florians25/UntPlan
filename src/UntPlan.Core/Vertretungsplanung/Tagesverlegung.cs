using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>Was beim Ablegen einer gezogenen Stunde im tagesaktuellen Stundenplan geschehen soll.</summary>
public enum VerlegeModus
{
    /// <summary>Nur dorthin verlegen (kollisionsfreies Ziel).</summary>
    Verlegen,
    /// <summary>Mit dortiger Unterrichtsstunde tauschen.</summary>
    Tauschen,
    /// <summary>Behindernden Unterricht verdrängen (vormerken).</summary>
    Verdraengen,
    /// <summary>Kollision erzeugen.</summary>
    Kollision,
}

/// <summary>Quelle und Ziel einer Blockstunde mit dem Unterricht, der das Ziel behindert.</summary>
public sealed record VerlegeSchritt(int VonStunde, int NachStunde, IReadOnlyList<TagesEintrag> Hindernisse);

/// <summary>Ergebnis der Prüfung vor dem Ablegen.</summary>
public sealed record VerlegeAnalyse(DateOnly Von, int VonStunde, int UnterrichtId, int? Zeile, DateOnly Ziel, int ZielStunde, IReadOnlyList<VerlegeSchritt> Schritte, bool TauschMoeglich, bool LehrerAbwesend)
{
    public bool Kollision => Schritte.Any(s => s.Hindernisse.Count > 0);
    public int? TauschUnterricht => TauschMoeglich ? Schritte[0].Hindernisse[0].Unterricht?.Id : null;

    /// <summary>
    /// Antwort „nur dorthin verlegen“ auf die Tauschfrage: eine einfache Verlegung, bei der die dortige (tauschbare) Stunde
    /// stehen bleibt – sie behindert die Verlegung nicht. Bleibt danach weiterer behindernder Unterricht übrig, folgt wie
    /// beim Ablegen auf ein belegtes Feld die Kollisionsfrage.
    /// </summary>
    public VerlegeAnalyse NurDorthin()
    {
        if (TauschUnterricht is not int t) return this;
        var schritte = Schritte.Select(s => s with { Hindernisse = s.Hindernisse.Where(h => h.Unterricht?.Id != t).ToList() }).ToList();
        return this with { Schritte = schritte, TauschMoeglich = false };
    }
}

/// <summary>
/// Stundenplan im Vertretungsmodus: Verlegen, Tauschen und Verdrängen per Drag &amp; Drop, Ablegen neben dem Plan
/// (Vormerkung) und Zurückziehen einer Vormerkung in den Plan (auch in eine andere Woche). Im Klassenplan wird die
/// ganze Kopplung verschoben (<c>zeile = null</c>), im Lehrerplan nur die Kopplungszeile des Lehrers.
/// </summary>
public static class Tagesverlegung
{
    private static List<TagesEintrag> Quelle(Tagesplan tp, int stunde, int unterrichtId, int? zeile) =>
        tp.Stunde(stunde).Where(e => (e.Findetstatt || IstVerlegbarerEntfall(e)) && !Vertretungen.IstUrsprung(e.Vertretung) && Raumvertretungen.Gehoert(e, unterrichtId, zeile)).ToList();

    /// <summary>
    /// Ganzer Block zum Ziehen: das angeklickte Feld (<paramref name="start"/>, <paramref name="laenge"/>) wird um unmittelbar angrenzende
    /// Stunden desselben Unterrichts erweitert, wenn eine der beiden Stunden eine verlegte Stunde ist (z. B. 4er-Block 1–4 nach 3–6
    /// verschoben: 3–4 regulär, 5–6 verlegt – gezogen wird wieder der ganze Block 3–6).
    /// </summary>
    public static (int Start, int Laenge) Blockumfang(Tagesplan tp, int start, int laenge, int unterrichtId, int? zeile)
    {
        TagesEintrag? Am(int s) => tp.Stunde(s).FirstOrDefault(e => e.Findetstatt && !Vertretungen.IstUrsprung(e.Vertretung) && Raumvertretungen.Gehoert(e, unterrichtId, zeile));
        static bool Verlegt(TagesEintrag? e) => e?.Vertretung is { VerlegungsId: not null, VonDatum: not null };
        laenge = Math.Max(1, laenge);
        var verlegt = Enumerable.Range(start, laenge).Any(s => Verlegt(Am(s)));
        while (true)
        {
            if (start > 1 && Am(start - 1) is { } v && (verlegt || Verlegt(v))) { start--; laenge++; verlegt |= Verlegt(v); continue; }
            if (Am(start + laenge) is { } n && (verlegt || Verlegt(n))) { laenge++; verlegt |= Verlegt(n); continue; }
            return (start, laenge);
        }
    }

    /// <summary>
    /// Entfallene Unterrichtsstunde (Entfall ohne Verlegung), die sich wie im Vorbild trotzdem verlegen lässt: ihr Entfall wird zum
    /// Ursprung der Verlegung mit „(Le.) nach“ – es entsteht keine zweite Zeile.
    /// </summary>
    public static bool IstVerlegbarerEntfall(TagesEintrag e) => e.Status == TagesStatus.Entfall && e.Regel != null && Vertretungen.IstEinfacherEntfall(e.Vertretung);

    /// <summary>
    /// Lehrkräfte der gezogenen Stunde. Bei einer offenen Stunde (Lehrkraft abwesend) zählt die eigentliche Lehrkraft mit:
    /// wird die Stunde verlegt, unterrichtet sie am Ziel wieder selbst – dort muss sie anwesend und frei sein.
    /// </summary>
    private static List<int> LehrerVon(IEnumerable<TagesEintrag> q) =>
        q.SelectMany(e => e.Status == TagesStatus.Vertreten ? e.LehrerIds
            : e.LehrerIds.Concat(new[] { e.Regel?.LehrerId ?? e.Vertretung?.LehrerId }.OfType<int>())).Distinct().ToList();

    /// <summary>
    /// Lücke durch eine kranke Lehrkraft: offene Stunde ohne Vertreter. Sie behindert eine Verlegung nicht – im Gegenteil, die
    /// Klasse ist dort frei und bekommt die verlegte Stunde statt einer Vertretung.
    /// </summary>
    public static bool IstLuecke(TagesEintrag e) => e.Status == TagesStatus.Offen && e.LehrerIds.Count == 0;

    /// <summary>Unterricht, der Lehrer oder Klassen in der Zielstunde bindet (Bereitschaften und Lücken kranker Lehrkräfte behindern nicht).</summary>
    public static List<TagesEintrag> Hindernisse(Schuldatei d, Tagesplan ziel, int stunde, int unterrichtId, IReadOnlyCollection<int> lehrer, IReadOnlyCollection<int> klassen) =>
        ziel.Stunde(stunde).Where(e => e.Findetstatt && !IstLuecke(e) && (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) != unterrichtId && !Vertretungen.IstBereitschaftsfach(d, e.FachId)
                                       && (e.LehrerIds.Intersect(lehrer).Any() || e.KlassenIds.Intersect(klassen).Any())).ToList();

    /// <summary>Offene Vertretungen in der Zielstunde, die durch die verlegte Stunde erledigt sind (alle ihre Klassen bekommen die verlegte Stunde).</summary>
    public static List<Vertretung> GefuellteLuecken(Tagesplan ziel, int stunde, int unterrichtId, IReadOnlyCollection<int> klassen) =>
        ziel.Stunde(stunde).Where(e => IstLuecke(e) && e.Vertretung is { } v && v.UnterrichtId != unterrichtId && e.KlassenIds.Count > 0 && e.KlassenIds.All(klassen.Contains))
            .Select(e => e.Vertretung!).Distinct().ToList();

    /// <summary>Die verlegte Stunde füllt Lücken kranker Lehrkräfte: deren offene Vertretungen werden zum Entfall (ohne automatischen Text).</summary>
    private static void LueckenFuellen(Schuldatei d, DateOnly ziel, int stunde, int unterrichtId, IReadOnlyCollection<int> klassen, string benutzer)
    {
        var tp = Tagesplan.Berechnen(d, ziel);
        // kein automatischer Vertretungstext (der Entfall mit der Verlegung spricht für sich)
        foreach (var v in GefuellteLuecken(tp, stunde, unterrichtId, klassen))
        {
            // beim Aufheben der Verlegung wird die Lücke wieder zur offenen Vertretung
            v.ArtVorVerlegung ??= v.Art;
            v.VertreterVorVerlegung ??= v.VertreterId;
            Vertretungen.EntfallUmschalten(d, v, benutzer);
        }
    }

    /// <summary>
    /// Status eines Zielfeldes beim Ziehen: Frei (kollisionsfrei, grün), TauschMoeglich (dortige Stunde kann an die
    /// Ursprungsposition getauscht werden), VorgabeVerletzt (Lehrer abwesend) oder Kollision.
    /// </summary>
    public static Planung.Feldstatus Zielstatus(Schuldatei d, Tagesplan von, int vonStunde, int unterrichtId, int? zeile, Tagesplan ziel, int zielStunde)
    {
        if (!d.Zeitraster.Verfuegbar(ziel.Tag, zielStunde) || !Kalender.IstUnterrichtstag(d, ziel.Datum)) return Planung.Feldstatus.Kollision;
        var q = Quelle(von, vonStunde, unterrichtId, zeile);
        if (q.Count == 0) return Planung.Feldstatus.Kollision;
        if (von.Datum == ziel.Datum && vonStunde == zielStunde) return Planung.Feldstatus.Kollision;
        var lehrer = LehrerVon(q);
        var klassen = q.SelectMany(e => e.KlassenIds).Distinct().ToList();
        var h = Hindernisse(d, ziel, zielStunde, unterrichtId, lehrer, klassen);
        if (h.Count > 0) return TauschPruefen(d, von, vonStunde, unterrichtId, h) ? Planung.Feldstatus.TauschMoeglich : Planung.Feldstatus.Kollision;
        if (lehrer.Any(l => Absenzen.LehrerAbwesend(d, l, ziel.Datum, zielStunde))) return Planung.Feldstatus.VorgabeVerletzt;
        return Planung.Feldstatus.Frei;
    }

    /// <summary>Status eines Zielfeldes beim Ziehen eines ganzen Blocks (<paramref name="laenge"/> Stunden, <paramref name="zielStunde"/> = erste Stunde).</summary>
    public static Planung.Feldstatus Zielstatus(Schuldatei d, Tagesplan von, int vonStunde, int unterrichtId, int? zeile, int laenge, Tagesplan ziel, int zielStunde)
    {
        if (laenge <= 1) return Zielstatus(d, von, vonStunde, unterrichtId, zeile, ziel, zielStunde);
        if (!Kalender.IstUnterrichtstag(d, ziel.Datum) || zielStunde + laenge - 1 > d.Zeitraster.StundenProTag ||
            Enumerable.Range(zielStunde, laenge).Any(s => !d.Zeitraster.Verfuegbar(ziel.Tag, s))) return Planung.Feldstatus.Kollision;
        if (von.Datum == ziel.Datum && vonStunde == zielStunde) return Planung.Feldstatus.Kollision;
        var a = Analysieren(d, von, vonStunde, unterrichtId, zeile, laenge, ziel, zielStunde);
        if (a.Schritte.Count == 0) return Planung.Feldstatus.Kollision;
        if (a.TauschMoeglich) return Planung.Feldstatus.TauschMoeglich;
        if (a.Kollision) return Planung.Feldstatus.Kollision;
        return a.LehrerAbwesend ? Planung.Feldstatus.VorgabeVerletzt : Planung.Feldstatus.Frei;
    }

    /// <summary>Tausch möglich: genau ein behindernder Unterricht, der an der Ursprungsposition kollisionsfrei stattfinden kann.</summary>
    private static bool TauschPruefen(Schuldatei d, Tagesplan von, int vonStunde, int unterrichtId, List<TagesEintrag> h)
    {
        if (h.Any(x => x.Unterricht is null) || h.Select(x => x.Unterricht!.Id).Distinct().Count() != 1) return false;
        var uid = h[0].Unterricht!.Id;
        if (h.Any(x => x.Regel?.Planstunde.Fixiert == true || x.Vertretung?.Fixiert == true)) return false;
        var lehrer = LehrerVon(h);
        var klassen = h.SelectMany(e => e.KlassenIds).Distinct().ToList();
        // an der Ursprungsposition darf nur der gezogene Unterricht stören
        var zurueck = Hindernisse(d, von, vonStunde, uid, lehrer, klassen).Where(x => (x.Unterricht?.Id ?? x.Vertretung?.UnterrichtId) != unterrichtId).ToList();
        return zurueck.Count == 0 && !lehrer.Any(l => Absenzen.LehrerAbwesend(d, l, von.Datum, vonStunde));
    }

    /// <summary>Ablegen prüfen (ganzer Block: <paramref name="laenge"/> Stunden ab <paramref name="vonStunde"/>).</summary>
    public static VerlegeAnalyse Analysieren(Schuldatei d, DateOnly von, int vonStunde, int unterrichtId, int? zeile, int laenge, DateOnly ziel, int zielStunde)
    {
        var tpVon = Tagesplan.Berechnen(d, von);
        var tp = von == ziel ? tpVon : Tagesplan.Berechnen(d, ziel);
        return Analysieren(d, tpVon, vonStunde, unterrichtId, zeile, laenge, tp, zielStunde);
    }

    /// <summary>
    /// Ablegen prüfen mit bereits berechneten Tagesplänen (beim Ziehen für alle Zielfelder). Ein Block kann getauscht werden, wenn
    /// in jeder Zielstunde derselbe Unterricht liegt und jede seiner Stunden an der Ursprungsposition kollisionsfrei stattfinden kann.
    /// </summary>
    public static VerlegeAnalyse Analysieren(Schuldatei d, Tagesplan tpVon, int vonStunde, int unterrichtId, int? zeile, int laenge, Tagesplan tp, int zielStunde)
    {
        var von = tpVon.Datum;
        var ziel = tp.Datum;
        var schritte = new List<VerlegeSchritt>();
        var abwesend = false;
        for (var i = 0; i < Math.Max(1, laenge); i++)
        {
            var q = Quelle(tpVon, vonStunde + i, unterrichtId, zeile);
            if (q.Count == 0) continue;
            var lehrer = LehrerVon(q);
            var klassen = q.SelectMany(e => e.KlassenIds).Distinct().ToList();
            var h = Hindernisse(d, tp, zielStunde + i, unterrichtId, lehrer, klassen);
            // derselbe Unterricht liegt in der Zielstunde schon (z. B. Doppelstunde an einem anderen Tag, auch als offene Stunde einer kranken
            // Lehrkraft): außerhalb des eigenen verschobenen Blocks ist das ein Hindernis – sonst stünde der Unterricht dort zweimal
            var imBlock = von == ziel && zielStunde + i >= vonStunde && zielStunde + i < vonStunde + Math.Max(1, laenge);
            if (!imBlock)
                h = h.Concat(tp.Stunde(zielStunde + i).Where(e => e.Findetstatt && (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) == unterrichtId
                    && e.Vertretung is not { VerlegungsId: not null, NachDatum: not null } // offener Ursprung: Zurückverlegen ist erlaubt
                    && (zeile is null || (e.Regel?.ZeilenIndex ?? e.Vertretung?.ZeilenIndex) == zeile))).ToList();
            // bei Verschiebung im eigenen Block behindert der Unterricht sich nicht selbst
            schritte.Add(new VerlegeSchritt(vonStunde + i, zielStunde + i, h));
            abwesend |= lehrer.Any(l => Absenzen.LehrerAbwesend(d, l, ziel, zielStunde + i));
        }
        var ueberlappt = von == ziel && zielStunde < vonStunde + laenge && vonStunde < zielStunde + laenge;
        // Tausch mit sich selbst (derselbe Unterricht in der Zielstunde, z. B. eine Woche später) ist kein Tausch
        var partner = schritte.SelectMany(s => s.Hindernisse).Select(h => h.Unterricht?.Id).Distinct().ToList();
        var tausch = schritte.Count > 0 && !ueberlappt && schritte.All(s => s.Hindernisse.Count > 0) && partner.Count == 1 && partner[0] is int p && p != unterrichtId &&
                     schritte.All(s => TauschPruefen(d, tpVon, s.VonStunde, unterrichtId, s.Hindernisse.ToList()));
        return new VerlegeAnalyse(von, vonStunde, unterrichtId, zeile, ziel, zielStunde, schritte, tausch, abwesend);
    }

    /// <summary>Frage beim Ablegen auf eine Stunde mit Tauschmöglichkeit: „Was wollen Sie am 26.10. in der 4. Stunde machen?“</summary>
    public static string TauschFrage(Schuldatei d, VerlegeAnalyse a)
    {
        var ix = new DatenIndex(d);
        return $"Was wollen Sie am {a.Ziel.Day}.{a.Ziel.Month}. in der {a.ZielStunde}. Stunde machen?\n\n" + string.Join("\n", a.Schritte[0].Hindernisse.Select(h => UntText(ix, h)).Distinct());
    }

    /// <summary>Frage bei Kollision: „Am 30.10. in der 5. Stunde: Kollision in Zielstunde“.</summary>
    public static string KollisionsFrage(Schuldatei d, VerlegeAnalyse a)
    {
        var ix = new DatenIndex(d);
        return string.Join("\n\n", a.Schritte.Where(s => s.Hindernisse.Count > 0).Select(s =>
            $"Am {a.Ziel.Day}.{a.Ziel.Month}. in der {s.NachStunde}. Stunde: Kollision in Zielstunde\n\n" + string.Join("\n", s.Hindernisse.Select(h => UntText(ix, h)).Distinct())));
    }

    private static string UntText(DatenIndex ix, TagesEintrag h) =>
        $"Unt. {h.Unterricht?.Id.ToString() ?? "V" + h.Vertretung?.Id}: {string.Join(",", h.LehrerIds.Select(ix.KLehrer))}{(h.LehrerIds.Count > 0 ? ", " : "")}{ix.KKlassen(h.KlassenIds)},";

    /// <summary>
    /// Verlegung ausführen. Mit <paramref name="raeume"/> werden die Räume danach laut Antwort auf „Räume mitnehmen oder
    /// belassen?“ bzw. die Belegungsfrage gesetzt (siehe <see cref="Verlegungsraeume"/>); ohne bleibt die bisherige Raumwahl.
    /// </summary>
    public static void Ausfuehren(Schuldatei d, VerlegeAnalyse a, VerlegeModus modus, string benutzer = "", VerlegeRaumWahl? raeume = null)
    {
        if (a.Schritte.Count == 0) return;
        var raumZeilen = raeume is null ? null : Verlegungsraeume.Zeilen(d, a);
        var partnerZeilen = raeume is null || modus != VerlegeModus.Tauschen ? new List<VerlegeRaumZeile>() : Verlegungsraeume.PartnerZeilen(d, a, raumZeilen!);
        var vorher = d.Vertretungen.ToDictionary(v => v.Id, v => (v.VerlegungsId, v.Datum, v.Stunde, v.NachDatum, v.NachStunde, v.VonDatum, v.VonStunde));
        AusfuehrenOhneRaeume(d, a, modus, benutzer);
        if (raeume != null) Verlegungsraeume.Anwenden(d, a, modus, raeume, raumZeilen!, partnerZeilen, benutzer);
        BlockKennzeichnen(d, vorher);
    }

    /// <summary>
    /// Nach dem Verschieben: alle Verlegungen bzw. Tausche, die dabei entstanden oder verändert wurden, als ein Block kennzeichnen
    /// (<see cref="Vertretung.BlockId"/>), sobald mehr als eine Stunde betroffen ist – Rückfrage, Aufheben und Entfall gelten dann für den
    /// ganzen Block. Eine einzeln verschobene Stunde gehört zu keinem Block mehr.
    /// </summary>
    private static void BlockKennzeichnen(Schuldatei d, Dictionary<int, (int? Vid, DateOnly Datum, int Stunde, DateOnly? Nd, int? Ns, DateOnly? Vd, int? Vs)> vorher)
    {
        var vids = d.Vertretungen.Where(v => v.VerlegungsId.HasValue &&
                (!vorher.TryGetValue(v.Id, out var x) || x != (v.VerlegungsId, v.Datum, v.Stunde, v.NachDatum, v.NachStunde, v.VonDatum, v.VonStunde)))
            .Select(v => v.VerlegungsId!.Value).ToHashSet();
        if (vids.Count == 0) return;
        var zeilen = d.Vertretungen.Where(v => v.VerlegungsId is int i && vids.Contains(i)).ToList();
        var positionen = zeilen.Where(v => v.VonDatum.HasValue).GroupBy(v => v.UnterrichtId).Select(g => g.Select(v => (v.Datum, v.Stunde)).Distinct().Count()).DefaultIfEmpty(0).Max();
        int? block = positionen > 1 ? d.NeueId() : null;
        foreach (var v in zeilen) v.BlockId = block;
    }

    private static void AusfuehrenOhneRaeume(Schuldatei d, VerlegeAnalyse a, VerlegeModus modus, string benutzer)
    {
        if (modus == VerlegeModus.Tauschen)
        {
            if (a.TauschUnterricht is not int b) throw new InvalidOperationException("Ein Tausch ist an dieser Position nicht möglich.");
            // Block: Stunde für Stunde tauschen (Quelle und Ziel überschneiden sich nicht)
            foreach (var s in a.Schritte) Vertretungen.Tauschen(d, a.UnterrichtId, a.Von, s.VonStunde, b, a.Ziel, s.NachStunde, benutzer);
            return;
        }
        if (modus == VerlegeModus.Verdraengen)
            foreach (var s in a.Schritte)
                foreach (var h in s.Hindernisse.Where(h => h.Unterricht != null).Select(h => h.Unterricht!.Id).Distinct())
                    Vormerken(d, a.Ziel, s.NachStunde, h, null, VormerkungsQuelle.Verdraengung, benutzer);
        // innerhalb desselben Tages in Richtung der eigenen Stunden: Reihenfolge so wählen, dass nichts überschrieben wird
        var reihe = a.Von == a.Ziel && a.ZielStunde > a.VonStunde ? a.Schritte.Reverse() : a.Schritte;
        var tpVon = Tagesplan.Berechnen(d, a.Von);
        var klassenJeStunde = a.Schritte.ToDictionary(s => s.VonStunde, s => (IReadOnlyCollection<int>)Quelle(tpVon, s.VonStunde, a.UnterrichtId, a.Zeile).SelectMany(e => e.KlassenIds).Distinct().ToList());
        foreach (var s in reihe)
        {
            Vertretungen.Verlegen(d, a.UnterrichtId, a.Zeile, a.Von, s.VonStunde, a.Ziel, s.NachStunde, VertretungsArt.Verlegung, benutzer);
            LueckenFuellen(d, a.Ziel, s.NachStunde, a.UnterrichtId, klassenJeStunde[s.VonStunde], benutzer);
        }
        if (a.Schritte.Count > 1) ReihenfolgeOrdnen(d, a);
    }

    /// <summary>
    /// Block überlappend verschoben (Ketten gekürzt, siehe <see cref="Vertretungen.KettenKuerzen"/>): Ursprünge und Ziele je Kopplungszeile in
    /// der Reihenfolge der Stunden zuordnen – aus 1–4 nach 4–7 wird 1→5, 2→6, 3→7 (nicht 1→7, 2→5, 3→6). Der Bezugsraum (Raum am Ursprung)
    /// wandert mit dem Ursprung.
    /// </summary>
    private static void ReihenfolgeOrdnen(Schuldatei d, VerlegeAnalyse a)
    {
        static bool IstZiel(Vertretung v) => v is { Art: VertretungsArt.Verlegung or VertretungsArt.Verlegt, VonDatum: not null, VerlegungsId: not null, VormerkungId: null };
        var ziele = d.Vertretungen.Where(v => v.UnterrichtId == a.UnterrichtId && v.Datum == a.Ziel && IstZiel(v) &&
                                              a.Schritte.Any(s => s.NachStunde == v.Stunde)).ToList();
        foreach (var gruppe in ziele.GroupBy(v => v.ZeilenIndex))
        {
            var paare = gruppe.Select(z => (Z: z, Q: d.Vertretungen.FirstOrDefault(x => x != z && x.VerlegungsId == z.VerlegungsId && Vertretungen.IstUrsprung(x))))
                .Where(p => p.Q != null).ToList();
            if (paare.Count < 2) continue;
            var raum = paare.ToDictionary(p => p.Q!, p => p.Z.ZielraumId);
            var q = paare.Select(p => p.Q!).OrderBy(x => x.Datum).ThenBy(x => x.Stunde).ToList();
            var z = paare.Select(p => p.Z).OrderBy(x => x.Datum).ThenBy(x => x.Stunde).ToList();
            for (var i = 0; i < q.Count; i++)
            {
                z[i].VerlegungsId = q[i].VerlegungsId;
                z[i].VonDatum = q[i].Datum;
                z[i].VonStunde = q[i].Stunde;
                z[i].ZielraumId = raum[q[i]];
                q[i].NachDatum = z[i].Datum;
                q[i].NachStunde = z[i].Stunde;
            }
        }
    }

    /// <summary>
    /// Stunde neben den Stundenplan legen (bzw. verdrängen): an der Position entfällt der Unterricht, die Stunde liegt als
    /// Vormerkung bereit. Eine bereits verlegte Stunde wird an ihrem Ursprung vorgemerkt.
    /// </summary>
    public static Vormerkung? Vormerken(Schuldatei d, DateOnly datum, int stunde, int unterrichtId, int? zeile, VormerkungsQuelle quelle = VormerkungsQuelle.Stundenplan, string benutzer = "")
    {
        var tp = Tagesplan.Berechnen(d, datum);
        var eintraege = Quelle(tp, stunde, unterrichtId, zeile);
        if (eintraege.Count == 0) return null;
        // bereits verlegte Stunde: Verlegung aufheben, Ursprung (Entfall) wird zur Vormerkung
        var verlegt = eintraege.Select(e => e.Vertretung).FirstOrDefault(v => v is { Art: VertretungsArt.Verlegung or VertretungsArt.Tausch, VerlegungsId: not null });
        if (verlegt != null && d.Vertretungen.FirstOrDefault(x => x != verlegt && x.VerlegungsId == verlegt.VerlegungsId) is { } ursprung)
        {
            foreach (var z in eintraege.Select(e => e.Vertretung).OfType<Vertretung>().Where(v => v.VerlegungsId == verlegt.VerlegungsId)) d.Vertretungen.Remove(z);
            ursprung.NachDatum = null;
            ursprung.NachStunde = null;
            ursprung.VerlegungsId = null;
            ursprung.BlockId = null;
            ursprung.ArtVorVerlegung = null;
            ursprung.VertreterVorVerlegung = null;
            // eine Lücke, die die verlegte Stunde gefüllt hatte, ist wieder offen
            Vertretungen.GefuellteStundeOeffnen(d, verlegt.Datum, verlegt.Stunde, verlegt.KlassenIds);
            var vm1 = Vertretungen.AlsVormerkung(d, ursprung, benutzer);
            vm1.Quelle = quelle;
            return vm1;
        }
        Vertretungen.Entfallen(d, unterrichtId, zeile, datum, stunde, benutzer);
        var v = d.Vertretungen.Where(x => x.Datum == datum && x.Stunde == stunde && x.UnterrichtId == unterrichtId && (zeile is null || x.ZeilenIndex == zeile) && x.Art == VertretungsArt.Entfall).ToList();
        if (v.Count == 0) return null;
        var vm = Vertretungen.AlsVormerkung(d, v[0], benutzer);
        vm.Quelle = quelle;
        // weitere Kopplungszeilen derselben Stunde gehören zur selben Vormerkung
        foreach (var w in v.Skip(1))
        {
            w.Art = VertretungsArt.Vormerkung;
            w.VormerkungId = vm.Id;
            if (w.LehrerId is int l && !vm.LehrerIds.Contains(l)) vm.LehrerIds.Add(l);
            foreach (var k in w.KlassenIds.Where(k => !vm.KlassenIds.Contains(k))) vm.KlassenIds.Add(k);
        }
        return vm;
    }

    /// <summary>
    /// Vormerkung zurück in den Plan ziehen. Stammt sie aus einer Unterrichtsstunde, entsteht eine Verlegung (am Ursprung
    /// Entfall, am Ziel Verlegung) – auch in eine andere Woche. Sonst wird sie als Sondereinsatz verplant.
    /// </summary>
    public static Vertretung VormerkungVerplanen(Schuldatei d, Vormerkung vm, DateOnly ziel, int stunde, string benutzer = "")
    {
        var ursprung = d.Vertretungen.Where(v => v.VormerkungId == vm.Id && v.Art == VertretungsArt.Vormerkung && v.UnterrichtId.HasValue).OrderBy(v => v.ZeilenIndex).ToList();
        if (ursprung.Count == 0 || vm.Offen <= 0) return Vertretungen.VormerkungVerplanen(d, vm, ziel, stunde, benutzer);
        var tp = Tagesplan.Berechnen(d, ziel);
        var vid = d.NeueId();
        Vertretung? erste = null;
        foreach (var q in ursprung)
        {
            q.Art = VertretungsArt.Entfall;
            q.NachDatum = ziel;
            q.NachStunde = stunde;
            q.VerlegungsId = vid;
            q.Bearbeitet = true;
            var lehrer = q.LehrerId is int l && !Absenzen.LehrerAbwesend(d, l, ziel, stunde) ? l : (int?)null;
            var z = new Vertretung
            {
                Id = d.NeueId(), Datum = ziel, Stunde = stunde, Art = VertretungsArt.Verlegung, Quelle = VertretungsQuelle.Verlegung, UnterrichtId = q.UnterrichtId,
                ZeilenIndex = q.ZeilenIndex, LehrerId = q.LehrerId, VertreterId = lehrer, FachId = q.FachId, VertretungsfachId = q.VertretungsfachId, KlassenIds = q.KlassenIds.ToList(),
                RaumId = q.RaumId, VonDatum = q.Datum, VonStunde = q.Stunde, VerlegungsId = vid, VormerkungId = vm.Id, Bearbeitet = true, Benutzer = benutzer, Schuelergruppe = q.Schuelergruppe,
            };
            var raum = q.VertretungsraumId ?? q.RaumId;
            z.VertretungsraumId = raum is int r && !tp.Stunde(stunde).Any(e => e.Findetstatt && e.RaumIds.Contains(r)) && !Absenzen.RaumGesperrt(d, r, ziel, stunde) ? r : null;
            d.Vertretungen.Add(z);
            erste ??= z;
        }
        vm.VerplantAm.Add(ziel);
        LueckenFuellen(d, ziel, stunde, erste!.UnterrichtId ?? 0, ursprung.SelectMany(q => q.KlassenIds).Distinct().ToList(), benutzer);
        return erste!;
    }
}
