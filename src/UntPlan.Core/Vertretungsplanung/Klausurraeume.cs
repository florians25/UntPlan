using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>Belegung eines Klausurraums durch anderen Unterricht.</summary>
public sealed record KlausurraumBelegung(int RaumId, int Stunde, TagesEintrag Eintrag);

/// <summary>
/// Räume einer Klausur (Handbuch Kap. 11.2): Ist ein gewählter Raum zur Klausurzeit durch anderen Unterricht belegt, wird gefragt –
/// Raum nicht verplanen, mit Kollision verplanen oder „Raum ohne Kollision verplanen (erzeugt Raumvertretung)“
/// (<see cref="Klausur.RaumVerdraengen"/>; die Raumvertretung entsteht beim Abgleich in <see cref="Vertretungen.Aktualisieren(Schuldatei, DateOnly)"/>).
/// </summary>
public static class Klausurraeume
{
    /// <summary>
    /// Unterricht, der zur Klausurzeit in einem der Klausurräume stattfindet – ohne den Unterricht, den die Klausur selbst ersetzt
    /// (Unterricht der Klausur, bei „Kollidierender Unterricht entfällt“ der Unterricht der Klassen) und ohne die Klausurzeilen.
    /// </summary>
    public static List<KlausurraumBelegung> Belegungen(Schuldatei d, Klausur k)
    {
        var res = new List<KlausurraumBelegung>();
        if (k.RaumIds.Count == 0) return res;
        var tp = Tagesplan.Berechnen(d, k.Datum);
        for (var s = k.StundeVon; s <= Math.Max(k.StundeVon, k.StundeBis); s++)
        {
            // Stunde der Prüfung ohne den Unterricht der Prüfung: der Unterricht der Klassen entfällt (siehe Vertretungen.Aktualisieren)
            var ersetztKlassen = k.UnterrichtEntfaellt || (k.UnterrichtId is int pu && !tp.Stunde(s).Any(e => (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) == pu));
            foreach (var e in tp.Stunde(s).Where(e => e.Findetstatt))
            {
                if (e.Vertretung?.KlausurId == k.Id && e.Vertretung.Art == VertretungsArt.Klausur) continue;
                var uid = e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId;
                if (k.UnterrichtId is int ku && uid == ku) continue;
                if (ersetztKlassen && e.KlassenIds.Intersect(k.KlassenIds).Any()) continue;
                foreach (var r in e.RaumIds.Where(k.RaumIds.Contains).Distinct()) res.Add(new KlausurraumBelegung(r, s, e));
            }
        }
        return res;
    }

    /// <summary>Räume einer Prüfungszeile: Raum der Zeile und Zusatzräume; ohne eigenen Raum die Räume der Prüfung bzw. der Raum des Unterrichts.</summary>
    private static List<int> Raeume(Vertretung v, Klausur k) =>
        v.VertretungsraumId is int r ? v.ZusatzraumIds.Prepend(r).Distinct().ToList()
        : k.RaumIds.Count > 0 ? k.RaumIds.ToList()
        : v.UnterrichtId.HasValue && v.RaumId is int ur ? new List<int> { ur } : new List<int>();

    /// <summary>
    /// Raumänderung am Desktop an einer Prüfungszeile (bearbeitete Zeile mit anderem Raum als die Prüfung, z. B. Raum ersetzen bzw.
    /// hinzufügen in der Vertretungsliste): Der Desktop gewinnt – die Räume der Zeile werden die Räume der ganzen Prüfung (sie ersetzen,
    /// was aus UntPlanWeb kam), alle Prüfungszeilen des Tages erhalten sie. Maßgeblich ist die zuletzt geänderte Zeile. Zeilen ohne Raum
    /// (gesperrter bzw. gelöschter Raum, noch kein Ersatz) ändern nichts. Ergebnis: geändert.
    /// </summary>
    public static bool AusZeilenUebernehmen(Schuldatei d, Klausur k)
    {
        var zeilen = d.Vertretungen.Where(v => v.KlausurId == k.Id && v.Datum == k.Datum && v.Art == VertretungsArt.Klausur).ToList();
        static bool Gleich(IEnumerable<int> a, IEnumerable<int> b) => a.ToHashSet().SetEquals(b);
        var neu = zeilen.Where(v => v.Bearbeitet && v.VertretungsraumId.HasValue && !v.RaumVerdraengt && !Gleich(Raeume(v, k), k.RaumIds)
                                    && !(k.RaumIds.Count == 0 && v.UnterrichtId.HasValue && Gleich(Raeume(v, k), new[] { v.RaumId ?? -1 })))
            .OrderByDescending(v => v.Geaendert).FirstOrDefault();
        if (neu is null) return false;
        k.RaumIds = Raeume(neu, k);
        RaeumeSetzen(zeilen, k);
        return true;
    }

    /// <summary>Alle Prüfungszeilen auf die Räume der Prüfung setzen (z. B. nach einer Raumänderung in UntPlanWeb bzw. am Desktop).</summary>
    public static void RaeumeSetzen(IEnumerable<Vertretung> zeilen, Klausur k)
    {
        foreach (var v in zeilen.Where(v => v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur))
        {
            v.VertretungsraumId = k.RaumIds.Cast<int?>().FirstOrDefault();
            v.ZusatzraumIds = k.RaumIds.Skip(1).ToList();
            v.RaumGesperrt = false;
            v.RaumAbwesenheitId = null;
        }
    }

    /// <summary>
    /// Raumabsenz bzw. Veranstaltung im Klausurraum: Die Prüfungszeile verliert den gesperrten Raum (Kennzeichen „Raum gesperrt“, offene
    /// Raumvertretung „???“ wie bei Unterricht in einem gesperrten Raum); freie weitere Räume bleiben. Ist der Raum wieder frei, erhält eine
    /// Zeile ohne Ersatzraum wieder die Räume der Prüfung. Ein am Desktop gewählter Ersatzraum (nicht gesperrt) bleibt.
    /// </summary>
    public static void SperrePruefen(Schuldatei d, Vertretung v, Klausur k)
    {
        if (v.IstEntfall || v.RaumVerdraengt) return;
        var raeume = Raeume(v, k);
        var gesperrt = raeume.Where(r => Absenzen.RaumGesperrt(d, r, v.Datum, v.Stunde)).ToList();
        if (gesperrt.Count == 0)
        {
            // wieder frei: Räume der Prüfung
            if (v.VertretungsraumId is null && k.RaumIds.Count > 0)
            {
                v.VertretungsraumId = k.RaumIds[0];
                v.ZusatzraumIds = k.RaumIds.Skip(1).ToList();
            }
            v.RaumGesperrt = false;
            v.RaumAbwesenheitId = null;
            return;
        }
        v.RaumGesperrt = true;
        v.RaumAbwesenheitId = Absenzen.Raum(d, gesperrt[0], v.Datum, v.Stunde)?.Id;
        v.VertretungsraumId = null;
        v.ZusatzraumIds = raeume.Where(r => !gesperrt.Contains(r)).ToList();
    }
}
