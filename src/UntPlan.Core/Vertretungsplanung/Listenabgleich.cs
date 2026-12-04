namespace UntPlan.Core.Vertretungsplanung;

/// <summary>
/// Zeilen einer gefilterten Liste (Vertretungsfenster mit „Offene Vertretungen“, „Kollisionen“ oder Elementauswahl), die
/// nach einer Bearbeitung sichtbar bleiben, auch wenn sie nicht mehr zum Filter passen (wie im Vorbild: Vertreter eintragen, danach
/// Text eingeben; die Zeile verschwindet erst, wenn der Filter erneut angewendet wird). <see cref="Zeilenwechsel"/> gibt für Listen,
/// die schon beim Wechsel in eine andere Zeile aufräumen, die behaltenen Zeilen frei.
/// </summary>
public sealed class ZeilenBehalten
{
    private readonly HashSet<int> _ids = new();
    private readonly HashSet<int> _mitgenommen = new();

    /// <summary>Werden gerade Zeilen trotz Filter gezeigt?</summary>
    public bool Aktiv => _ids.Count > 0 || _mitgenommen.Count > 0;

    /// <summary>Die bearbeiteten Zeilen selbst (ein Wechsel innerhalb dieser Zeilen gibt nichts frei).</summary>
    public IReadOnlyCollection<int> Ids => _ids;

    /// <summary>
    /// Weitere Zeilen, die nur mit sichtbar bleiben (z. B. gekoppelte Zeilen, die durch dieselbe Änderung nicht mehr offen
    /// sind, oder alle beim Bearbeiten sichtbaren Zeilen). Wer in eine davon wechselt, verlässt die bearbeitete Zeile.
    /// </summary>
    public IReadOnlyCollection<int> Mitgenommen => _mitgenommen;

    /// <summary>Bearbeitete Zeilen merken (0 = keine Vertretung, wird ignoriert), optional mit weiteren sichtbar bleibenden Zeilen.</summary>
    public void Merken(IEnumerable<int> ids, IEnumerable<int>? mitgenommen = null)
    {
        foreach (var i in ids)
            if (i != 0) _ids.Add(i);
        if (mitgenommen != null)
            foreach (var i in mitgenommen)
                if (i != 0 && !_ids.Contains(i)) _mitgenommen.Add(i);
    }

    public bool Enthaelt(int id) => _ids.Contains(id) || _mitgenommen.Contains(id);

    /// <summary>
    /// Der Benutzer hat eine Zeile gewählt. Liegt sie unter den bearbeiteten Zeilen (z. B. weitere Spalte derselben Zeile),
    /// bleibt alles, wie es ist. Sonst werden alle behaltenen Zeilen freigegeben; liefert true, wenn die Liste dafür neu
    /// aufgebaut werden muss (behaltene Zeilen verschwinden unter dem Filter).
    /// </summary>
    public bool Zeilenwechsel(int? neueId)
    {
        if (!Aktiv) return false;
        if (neueId is int i && _ids.Contains(i)) return false;
        Leeren();
        return true;
    }

    public void Leeren()
    {
        _ids.Clear();
        _mitgenommen.Clear();
    }
}

/// <summary>
/// Abgleich der angezeigten mit den neu berechneten Tabellenzeilen: Ändern sich nur Werte (dieselben Zeilen), wird an Ort
/// und Stelle aktualisiert, ohne dass Zeilen springen, Fokus, Bearbeitung oder Bildlauf verloren gehen. Sonst wird neu
/// aufgebaut und die bisherige Zeile (per Schlüssel), Spalte und Bildlaufposition wiederhergestellt.
/// </summary>
public static class Listenabgleich
{
    /// <summary>Enthalten beide Listen genau dieselben Schlüssel (Reihenfolge egal, keine Doppelten)?</summary>
    public static bool GleicheZeilen(IReadOnlyList<string> alt, IReadOnlyList<string> neu)
    {
        if (alt.Count != neu.Count) return false;
        var a = alt.ToHashSet();
        return a.Count == alt.Count && neu.All(a.Contains) && neu.Distinct().Count() == neu.Count;
    }

    /// <summary>
    /// Reihenfolge der neuen Zeilen: Sind es dieselben Zeilen wie bisher und soll nicht neu sortiert werden, bleibt die angezeigte
    /// Reihenfolge (eine bearbeitete Zeile springt nicht, z. B. wenn in der Lehreransicht nach dem Vertreter sortiert wird).
    /// Liefert null, wenn neu aufgebaut werden muss.
    /// </summary>
    public static List<T>? AmOrt<T>(IReadOnlyList<string> alt, IReadOnlyList<T> neu, Func<T, string> schluessel, bool neuSortieren = false)
    {
        var neuSchluessel = neu.Select(schluessel).ToList();
        if (!GleicheZeilen(alt, neuSchluessel)) return null;
        if (neuSortieren && !alt.SequenceEqual(neuSchluessel)) return null;
        var nachSchluessel = neu.ToDictionary(schluessel);
        return alt.Select(k => nachSchluessel[k]).ToList();
    }

    /// <summary>
    /// Zeilen nach einer Änderung zusammenführen, ohne dass etwas verrutscht: Bisherige Zeilen, die es noch gibt, behalten ihre
    /// angezeigte Reihenfolge (auch wenn ein geänderter Wert sie anders einsortieren würde), weggefallene Zeilen verschwinden und neue
    /// Zeilen kommen an ihren Platz laut neuer Sortierung (hinter die Zeile, die ihnen in <paramref name="neu"/> vorausgeht).
    /// Liefert null bei doppelten Schlüsseln (dann muss neu aufgebaut werden).
    /// </summary>
    public static List<T>? Zusammenfuehren<T>(IReadOnlyList<string> alt, IReadOnlyList<T> neu, Func<T, string> schluessel)
    {
        var neuSchluessel = neu.Select(schluessel).ToList();
        var nachSchluessel = new Dictionary<string, T>(neu.Count);
        for (var i = 0; i < neu.Count; i++)
            if (!nachSchluessel.TryAdd(neuSchluessel[i], neu[i])) return null;
        if (alt.Distinct().Count() != alt.Count) return null;
        // bisherige Zeilen in angezeigter Reihenfolge, soweit noch vorhanden
        var ergebnis = new LinkedList<string>();
        var knoten = new Dictionary<string, LinkedListNode<string>>(neu.Count);
        foreach (var k in alt)
            if (nachSchluessel.ContainsKey(k)) knoten[k] = ergebnis.AddLast(k);
        if (knoten.Count == 0) return neu.ToList();
        // neue Zeilen hinter ihren Vorgänger (laut neuer Sortierung); ohne Vorgänger vor den ersten Nachfolger
        for (var i = 0; i < neuSchluessel.Count; i++)
        {
            var k = neuSchluessel[i];
            if (knoten.ContainsKey(k)) continue;
            LinkedListNode<string>? vor = null;
            for (var j = i - 1; j >= 0 && vor is null; j--) knoten.TryGetValue(neuSchluessel[j], out vor);
            if (vor != null) { knoten[k] = ergebnis.AddAfter(vor, k); continue; }
            LinkedListNode<string>? nach = null;
            for (var j = i + 1; j < neuSchluessel.Count && nach is null; j++) knoten.TryGetValue(neuSchluessel[j], out nach);
            knoten[k] = nach != null ? ergebnis.AddBefore(nach, k) : ergebnis.AddLast(k);
        }
        return ergebnis.Select(k => nachSchluessel[k]).ToList();
    }

    /// <summary>
    /// Zeile, die nach dem Neuaufbau aktuell sein soll: dieselbe Zeile (Schlüssel), sonst die Zeile an der bisherigen Position
    /// (also die nachfolgende; am Ende die letzte). -1 bei leerer Liste.
    /// </summary>
    public static int Zielzeile(IReadOnlyList<string> neu, string? aktuell, int alterIndex)
    {
        if (neu.Count == 0) return -1;
        if (aktuell != null)
        {
            var i = IndexVon(neu, aktuell);
            if (i >= 0) return i;
        }
        return alterIndex < 0 ? 0 : Math.Min(alterIndex, neu.Count - 1);
    }

    /// <summary>
    /// Erste sichtbare Zeile nach dem Neuaufbau: dieselbe Zeile wie vorher oben im Bild, sonst die bisherige Position –
    /// jeweils so, dass die aktuelle Zeile sichtbar bleibt (<paramref name="sichtbar"/> = Anzahl Zeilen im Bild).
    /// </summary>
    public static int ErsteSichtbare(IReadOnlyList<string> neu, string? ersteAlt, int alterErsterIndex, int zielzeile, int sichtbar)
    {
        if (neu.Count == 0) return -1;
        var erste = ersteAlt is null ? -1 : IndexVon(neu, ersteAlt);
        if (erste < 0) erste = Math.Clamp(alterErsterIndex, 0, neu.Count - 1);
        sichtbar = Math.Max(1, sichtbar);
        if (zielzeile >= 0)
        {
            if (zielzeile < erste) erste = zielzeile;
            else if (zielzeile >= erste + sichtbar) erste = zielzeile - sichtbar + 1;
        }
        return Math.Clamp(erste, 0, neu.Count - 1);
    }

    private static int IndexVon(IReadOnlyList<string> liste, string schluessel)
    {
        for (var i = 0; i < liste.Count; i++)
            if (liste[i] == schluessel) return i;
        return -1;
    }
}

/// <summary>Vtr-Nr. im Vertretungsfenster (Zahlenfeld mit Auf-/Ab-Pfeilen wie im Vorbild).</summary>
public static class Vertretungsnummern
{
    /// <summary>
    /// Nächste (<paramref name="richtung"/> &gt; 0) bzw. vorige vorhandene Vertretungsnummer ausgehend von <paramref name="aktuell"/>;
    /// null, wenn es in dieser Richtung keine weitere gibt.
    /// </summary>
    public static int? Nachbar(IEnumerable<int> vorhandene, int aktuell, int richtung)
    {
        int? ziel = null;
        foreach (var n in vorhandene)
        {
            if (n <= 0) continue;
            if (richtung > 0 ? n > aktuell && (ziel is null || n < ziel) : n < aktuell && (ziel is null || n > ziel)) ziel = n;
        }
        return ziel;
    }
}
