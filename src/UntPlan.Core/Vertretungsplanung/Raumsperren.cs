using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>
/// Raumabsenz bzw. Veranstaltung im Raum bei Stunden, die schon vertreten, verlegt oder in einen anderen Raum gelegt sind: Der Abgleich
/// kennt sonst nur den Raum laut Stundenplan. Hier zählt der Raum, in dem die Stunde laut Vertretungsplan tatsächlich stattfindet.
/// </summary>
public static class Raumsperren
{
    /// <summary>
    /// Der Raum wurde von Hand gewählt (bzw. gelöscht): Ein wegen einer Sperre gemerkter Raum kehrt nicht mehr zurück, und ein trotz Sperre
    /// zugeordneter Raum („Trotzdem zuordnen“) bleibt, bis diese Sperre endet.
    /// </summary>
    public static void RaumGewaehlt(Schuldatei d, Vertretung v)
    {
        v.RaumVorSperre = null;
        v.ZusatzraeumeVorSperre = null;
        var trotz = Raeume(v).Where(r => Absenzen.RaumGesperrt(d, r, v.Datum, v.Stunde)).Distinct().ToList();
        v.RaeumeTrotzSperre = trotz.Count > 0 ? trotz : null;
    }

    private static IEnumerable<int> Raeume(Vertretung v) => (v.VertretungsraumId is int r ? new[] { r } : Array.Empty<int>()).Concat(v.ZusatzraumIds);

    /// <summary>Zeilen, deren Stunde an dieser Stelle in einem Raum stattfindet (Prüfungen und Veranstaltungen haben eine eigene Raumlogik).</summary>
    private static bool Betroffen(Vertretung v) =>
        !v.IstEntfall && !v.Fixiert && !v.InVeranstaltung && v.GangId is null && !Vertretungen.IstUrsprung(v)
        && v.Art is not (VertretungsArt.Klausur or VertretungsArt.Veranstaltung or VertretungsArt.Pausenaufsicht or VertretungsArt.Raumbuchung
            or VertretungsArt.Vormerkung or VertretungsArt.SondereinsatzVormerkung or VertretungsArt.Unterricht);

    /// <summary>
    /// Gesperrte Räume aus den Zeilen des Tages nehmen (Raum offen „???“, freie Zusatzräume bleiben) und nach dem Ende der Sperre
    /// zurückgeben. Wurde inzwischen ein anderer Raum gewählt, bleibt dieser.
    /// </summary>
    internal static void Anwenden(Schuldatei d, DateOnly datum)
    {
        var sperren = d.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Raum && datum >= a.Von && datum <= a.Bis)
                      || d.Veranstaltungen.Any(va => va.RaumIds.Count > 0 && datum >= va.Von && datum <= va.Bis);
        foreach (var v in d.Vertretungen.Where(v => v.Datum == datum && Betroffen(v)).ToList())
        {
            if (!sperren && v.RaumVorSperre is null && v.ZusatzraeumeVorSperre is null && v.RaeumeTrotzSperre is null && !v.RaumGesperrt) continue;
            // abgeleitete Zeilen: Der Abgleich hat das Kennzeichen „gesperrt“ gerade neu gesetzt – es sagt nichts über eine Änderung aus
            var manuell = !Vertretungen.IstAbgeleitet(v);
            var vorher = (v.VertretungsraumId, string.Join(",", v.ZusatzraumIds), manuell && v.RaumOffen);
            Pruefen(d, v);
            if (vorher != (v.VertretungsraumId, string.Join(",", v.ZusatzraumIds), manuell && v.RaumOffen)) v.Geaendert = DateTime.Now;
        }
    }

    private static void Pruefen(Schuldatei d, Vertretung v)
    {
        bool Gesperrt(int r) => Absenzen.RaumGesperrt(d, r, v.Datum, v.Stunde);
        var manuell = !Vertretungen.IstAbgeleitet(v);
        // zurückgesetzte abgeleitete Zeile: kein gewählter Raum mehr, der zurückkehren könnte
        if (!manuell && !v.Bearbeitet)
        {
            v.RaumVorSperre = null;
            v.ZusatzraeumeVorSperre = null;
        }
        // bestätigte Zuordnung gilt nur für die damalige Sperre
        if (v.RaeumeTrotzSperre is { } trotz)
        {
            var noch = trotz.Where(r => Raeume(v).Contains(r) && Gesperrt(r)).ToList();
            v.RaeumeTrotzSperre = noch.Count > 0 ? noch : null;
        }
        bool Weg(int r) => v.RaeumeTrotzSperre?.Contains(r) != true && Gesperrt(r);

        // Zusatzräume
        var frei = (v.ZusatzraeumeVorSperre ?? new()).Where(r => !Gesperrt(r)).ToList();
        var weg = v.ZusatzraumIds.Where(Weg).ToList();
        if (frei.Count > 0 || weg.Count > 0)
        {
            var zurueck = frei.Where(r => r != v.VertretungsraumId && !v.ZusatzraumIds.Contains(r) && !Belegt(d, v, r));
            v.ZusatzraumIds = v.ZusatzraumIds.Except(weg).Concat(zurueck).ToList();
            var rest = (v.ZusatzraeumeVorSperre ?? new()).Except(frei).Union(weg).ToList();
            v.ZusatzraeumeVorSperre = rest.Count > 0 ? rest : null;
        }

        // die Sperre von Hand angelegter Zeilen bestimmt allein diese Prüfung (abgeleitete Zeilen: zuvor der Abgleich)
        if (manuell)
        {
            v.RaumGesperrt = false;
            v.RaumAbwesenheitId = null;
        }
        if (v.VertretungsraumId is int raum)
        {
            v.RaumVorSperre = null;
            if (!Weg(raum)) return;
            v.VertretungsraumId = null;
            v.RaumVorSperre = raum;
            Sperren(d, v, raum);
            return;
        }
        if (v.RaumVorSperre is int alt)
        {
            if (Gesperrt(alt)) { Sperren(d, v, alt); return; }
            v.RaumVorSperre = null;
            if (!Belegt(d, v, alt))
            {
                v.VertretungsraumId = alt;
                v.RaumVerdraengt = false;
            }
            // inzwischen anderweitig belegt: der Raum bleibt offen
            else v.RaumVerdraengt = true;
            return;
        }
        // Zeile ohne eigenen Raum findet im Raum des Unterrichts statt (nicht bei verdrängtem bzw. gelöschtem Raum)
        if (manuell && !v.RaumVerdraengt && v.Art != VertretungsArt.Raumvertretung && v.RaumId is int regel && Gesperrt(regel)) Sperren(d, v, regel);
    }

    private static void Sperren(Schuldatei d, Vertretung v, int raum)
    {
        v.RaumGesperrt = true;
        v.RaumAbwesenheitId ??= Absenzen.Raum(d, raum, v.Datum, v.Stunde)?.Id;
    }

    /// <summary>Belegt eine andere Stunde den Raum? (Kopplungszeilen desselben Unterrichts teilen ihn sich)</summary>
    private static bool Belegt(Schuldatei d, Vertretung v, int raum) =>
        Raumvertretungen.Belegung(d, v.Datum, v.Stunde, raum, e => e.Vertretung == v
            || (v.UnterrichtId is int u && (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) == u)).Count > 0;
}
