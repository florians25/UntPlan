using UntPlan.Core.Austausch;
using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>
/// Veranstaltung und Prüfung zur selben Zeit: Nimmt eine Klasse oder die Aufsicht der Prüfung an der Veranstaltung teil, entscheidet die Planung,
/// ob die Prüfung trotzdem stattfindet oder abgesagt wird.
/// </summary>
public static class Pruefungskollision
{
    /// <summary>Aktive Prüfungen, von denen eine Klasse (auch Kl-Teil) oder eine Aufsicht zur Prüfungszeit an der Veranstaltung teilnimmt.</summary>
    public static List<Klausur> Betroffen(Schuldatei d, Veranstaltung va) =>
        d.Klausuren.Where(k => k.Aktiv && k.Datum >= va.Von && k.Datum <= va.Bis
                && Enumerable.Range(k.StundeVon, Math.Max(1, k.StundeBis - k.StundeVon + 1)).Any(s => va.Deckt(k.Datum, s))
                && (k.KlassenIds.Intersect(va.AlleKlassenIds).Any() || k.LehrerIds.Any(l => va.NimmtTeil(l, k.Datum))))
            .OrderBy(k => k.Datum).ThenBy(k => k.StundeVon).ThenBy(k => k.Id).ToList();

    /// <summary>Prüfungen, die erst durch diese Eingabe betroffen sind (über schon entschiedene wird nicht erneut gefragt).</summary>
    public static List<Klausur> NeuBetroffen(Schuldatei d, Veranstaltung neu, Veranstaltung? alt)
    {
        var vorher = alt is null ? new Dictionary<int, string>() : Betroffen(d, alt).ToDictionary(k => k.Id, k => Beteiligte(k, alt));
        return Betroffen(d, neu).Where(k => !vorher.TryGetValue(k.Id, out var b) || b != Beteiligte(k, neu)).ToList();
    }

    private static string Beteiligte(Klausur k, Veranstaltung va) =>
        string.Join(",", k.KlassenIds.Intersect(va.AlleKlassenIds).Order()) + "|" + string.Join(",", k.LehrerIds.Where(l => va.NimmtTeil(l, k.Datum)).Order());

    /// <summary>Eine Zeile je Prüfung für das Entscheidungsfenster.</summary>
    public static string Beschreibung(Schuldatei d, Klausur k, Veranstaltung va)
    {
        var ix = new DatenIndex(d);
        var bis = Math.Max(k.StundeVon, k.StundeBis);
        var klassen = k.KlassenIds.Intersect(va.AlleKlassenIds).Select(i => ix.K(ElementTyp.Klasse, i)).ToList();
        var aufsicht = k.LehrerIds.Where(l => va.NimmtTeil(l, k.Datum)).Select(ix.KLehrer).ToList();
        var teil = string.Join(", ", new[] { klassen.Count > 0 ? "Klasse " + string.Join(", ", klassen) : "", aufsicht.Count > 0 ? "Aufsicht " + string.Join(", ", aufsicht) : "" }.Where(t => t.Length > 0));
        return $"{k.Datum:dd.MM.yyyy}, {k.StundeVon}.{(bis > k.StundeVon ? $" bis {bis}." : "")} Stunde: {k.Name} ({teil})";
    }

    /// <summary>
    /// Prüfung wegen der Veranstaltung absagen: Prüfung und ihre Zeilen entfernen und den Tag neu abgleichen. Der Unterricht der teilnehmenden Klassen
    /// entfällt durch die Veranstaltung; wird diese gelöscht, findet er wieder statt (kein eigener Entfall wie bei <see cref="Klausurabsage.Absagen"/>).
    /// </summary>
    public static void Absagen(Schuldatei d, IEnumerable<int> klausurIds)
    {
        var tage = new HashSet<DateOnly>();
        foreach (var k in d.Klausuren.Where(k => klausurIds.Contains(k.Id)).ToList())
        {
            d.Klausuren.Remove(k);
            StundenplanAenderungen.KlausurZeilenEntfernen(d, k);
            tage.Add(k.Datum);
        }
        foreach (var t in tage) Vertretungen.Aktualisieren(d, t);
    }
}
