using System.Runtime.CompilerServices;

namespace UntPlan.App.Steuerelemente;

/// <summary>
/// Programmweit: Jede Auswahlliste (auch in Tabellenzellen und Symbolleisten) öffnet so breit, dass Kurz- und Langnamen
/// vollständig lesbar sind. Neue Fenster werden beim nächsten Leerlauf erfasst, später hinzugefügte Steuerelemente über ControlAdded.
/// </summary>
public static class Auswahlbreite
{
    private static readonly ConditionalWeakTable<Control, object> Erfasst = new();
    private static bool _aktiv;

    public static void Einschalten()
    {
        if (_aktiv) return;
        _aktiv = true;
        Application.Idle += (_, _) => AlleErfassen();
    }

    /// <summary>Alle offenen Fenster sofort erfassen (sonst beim nächsten Leerlauf).</summary>
    public static void AlleErfassen()
    {
        if (!_aktiv) return;
        foreach (Form f in Application.OpenForms) Erfassen(f);
    }

    private static void OhneHover(DataGridViewComboBoxColumn c)
    {
        c.DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing;
        c.DisplayStyleForCurrentCellOnly = false;
        SpaltenListeBreit(c);
    }

    /// <summary>
    /// Listenbreite schon an der Spalte festlegen: die Zelle übernimmt sie beim Öffnen des Editors (sonst setzt sie die Liste auf die
    /// Spaltenbreite zurück) – unabhängig von der Spaltenbreite immer so breit, dass Kurz- und Langnamen lesbar sind.
    /// </summary>
    internal static void SpaltenListeBreit(DataGridViewComboBoxColumn c)
    {
        var schrift = Ui.OhneFett(c.DataGridView?.Font ?? Ui.Schrift);
        int kurz = 0, lang = 0;
        foreach (var o in c.Items)
        {
            var t = o?.ToString() ?? "";
            kurz = Math.Max(kurz, TextRenderer.MeasureText(t, schrift).Width);
            if (ListenSuche.Langname(t) is { Length: > 0 } l) lang = Math.Max(lang, TextRenderer.MeasureText(l, schrift).Width);
        }
        var w = Math.Max(64, Math.Min(kurz + 10, 160)) + (lang > 0 ? lang + 22 : 0) + SystemInformation.VerticalScrollBarWidth + 18;
        c.DropDownWidth = Math.Clamp(Math.Max(w, ListenSuche.MindestListenbreite), 1, 760);
    }

    /// <summary>Kontrollkästchen in Tabellen im Normalzustand zeichnen (die Hervorhebung beim Überfahren übernimmt <see cref="ZellFarben"/> für alle Zellen gleich).</summary>
    private static void KontrollkaestchenOhneHover(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        // Schutz vor stehen gelassener Kantenglättung eigener Zellzeichner: die Grafik wird für alle Zellen (und über den
        // Doppelpuffer für spätere Zeichenvorgänge) weiterverwendet – sonst verschwommene/versetzte Rasterlinien und Hintergründe
        if (e.Graphics is { } gr && gr.SmoothingMode != System.Drawing.Drawing2D.SmoothingMode.Default) gr.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        if (e.Handled || e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null || sender is not DataGridView g ||
            g.Rows[e.RowIndex].Cells[e.ColumnIndex] is not DataGridViewCheckBoxCell) return;
        e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
        if ((e.PaintParts & DataGridViewPaintParts.ContentForeground) != 0)
        {
            var zustand = e.FormattedValue switch
            {
                true or CheckState.Checked => System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal,
                CheckState.Indeterminate => System.Windows.Forms.VisualStyles.CheckBoxState.MixedNormal,
                _ => System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal,
            };
            var groesse = CheckBoxRenderer.GetGlyphSize(e.Graphics, zustand);
            var r = e.CellBounds;
            CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(r.X + (r.Width - groesse.Width) / 2, r.Y + (r.Height - groesse.Height) / 2), zustand);
        }
        e.Handled = true;
    }

    /// <summary>Zelle unter der Maus je Tabelle.</summary>
    private static readonly ConditionalWeakTable<DataGridView, StrongBox<Point>> HoverZelle = new();

    private static Point Hover(DataGridView g) => HoverZelle.TryGetValue(g, out var b) ? b.Value : new Point(-1, -1);

    /// <summary>Liegt die Maus über dieser Zelle (für selbst gezeichnete Zellen mit fester Hintergrundfarbe)?</summary>
    public static bool IstHover(DataGridView g, int spalte, int zeile) => Hover(g) is var h && h.X == spalte && h.Y == zeile;

    /// <summary>Hervorhebung nach dem Rollen auf die Zelle setzen, die jetzt unter der Maus liegt (nur, wenn die Maus schon in der Tabelle war).</summary>
    private static void HoverNachfuehren(DataGridView g)
    {
        if (g.IsDisposed || Hover(g) is { X: < 0 } or { Y: < 0 }) return;
        var p = g.PointToClient(Cursor.Position);
        var t = g.HitTest(p.X, p.Y);
        if (t.Type == DataGridViewHitTestType.Cell) HoverSetzen(g, t.ColumnIndex, t.RowIndex);
        else HoverSetzen(g, -1, -1);
    }

    private static void HoverSetzen(DataGridView g, int spalte, int zeile)
    {
        var alt = Hover(g);
        if (alt.X == spalte && alt.Y == zeile) return;
        HoverZelle.AddOrUpdate(g, new StrongBox<Point>(new Point(spalte, zeile)));
        if (alt.X >= 0 && alt.Y >= 0 && alt.X < g.ColumnCount && alt.Y < g.RowCount) g.InvalidateCell(alt.X, alt.Y);
        if (spalte >= 0 && zeile >= 0) g.InvalidateCell(spalte, zeile);
    }

    /// <summary>
    /// Zellfarben: die Zelle unter der Maus wird hervorgehoben; wie im Vorbild nicht bearbeitbare Felder (Spalten und einzelne
    /// gesperrte Zellen) etwas dunkler, bearbeitbare hell und im Vertretungsmodus die aktuelle Zelle orange. Eigene Farben der Fenster (Vertretungsarten, Kollision …) bleiben erhalten.
    /// </summary>
    private static void ZellFarben(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView g || e.RowIndex < 0 || e.ColumnIndex < 0 || e.CellStyle is null) return;
        var zeile = g.Rows[e.RowIndex];
        var standard = e.CellStyle.BackColor == g.DefaultCellStyle.BackColor || e.CellStyle.BackColor == g.AlternatingRowsDefaultCellStyle.BackColor ||
                       e.CellStyle.BackColor == g.RowsDefaultCellStyle.BackColor || e.CellStyle.BackColor.IsEmpty;
        if (!g.ReadOnly)
        {
            // in allen bearbeitbaren Tabellen (beide Modi): nicht bearbeitbare Spalten bzw. Zellen etwas dunkler, bearbeitbare hell
            if (standard && zeile.Cells[e.ColumnIndex].ReadOnly) e.CellStyle.BackColor = Ui.ZelleGesperrt;
            // aktuelle Zelle hell orange, außer sie ist schon wie im Vorbild dunkler beige (Zeilenmarke in der ersten Spalte, Bild 308)
            if (Ui.Vertretungsmodus && g.CurrentCell is { } c && c.RowIndex == e.RowIndex && c.ColumnIndex == e.ColumnIndex && e.CellStyle.SelectionBackColor != Ui.ZelleAktuell)
                e.CellStyle.SelectionBackColor = Ui.ZelleAktivVertretung;
        }
        var h = Hover(g);
        if (h.X == e.ColumnIndex && h.Y == e.RowIndex)
        {
            e.CellStyle.BackColor = standard || e.CellStyle.BackColor == Ui.ZelleGesperrt ? Ui.ZelleHover : Mischen(e.CellStyle.BackColor, Ui.ZelleHover);
            e.CellStyle.SelectionBackColor = Mischen(e.CellStyle.SelectionBackColor.IsEmpty ? g.DefaultCellStyle.SelectionBackColor : e.CellStyle.SelectionBackColor, Ui.ZelleHover);
        }
    }

    private static Color Mischen(Color a, Color b) => Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);

    /// <summary>Enthält die Liste Stammdaten-Kürzel mit Langnamen (Lehrer, Klassen, Räume, Fächer, Gänge)?</summary>
    public static bool MitLangnamen(ComboBox cb)
    {
        var n = 0;
        foreach (var o in cb.Items)
        {
            if (ListenSuche.Langname(cb.GetItemText(o) ?? "") != null) return true;
            if (++n > 400) break;
        }
        return false;
    }

    /// <summary>
    /// Einzelne Auswahlfelder (Dialoge, Werkzeugleisten, Kopfbereiche, Formulare) auf den gemeinsamen Baustein
    /// <see cref="ListenSuche"/> umstellen – jede Auswahlliste, unabhängig von Länge und Inhalt, verhält sich wie die Auswahlzellen
    /// der Tabellen. Freie Eingabefelder (Stil DropDown ohne Stammdaten) behalten ihren Text und bekommen nur Darstellung und Schutz.
    /// </summary>
    public static void Vereinheitlichen(ComboBox cb)
    {
        if (cb.IsDisposed || ListenSuche.IstEingerichtet(cb) || ListenSuche.IstAusgenommen(cb) || cb.Parent is DataGridView) return;
        // selbst gezeichnete Listen (Symbol, Farbe) behalten ihre Darstellung und bekommen die Tippsuche: tippen, Vorschlag, Enter
        if (cb.DrawMode != DrawMode.Normal)
        {
            if (cb.DropDownStyle == ComboBoxStyle.DropDownList) ListenSuche.TippsucheEinrichten(cb);
            return;
        }
        if (cb.DropDownStyle == ComboBoxStyle.DropDownList) Ui.Suchliste(cb);
        else if (cb.DropDownStyle == ComboBoxStyle.DropDown) ListenSuche.Einrichten(cb, frei: !MitLangnamen(cb));
    }

    /// <summary>Nutzt die Auswahlliste den gemeinsamen Baustein (bzw. ist sie bewusst ein eigenes, selbst gezeichnetes Feld)?</summary>
    public static bool Einheitlich(ComboBox cb) =>
        ListenSuche.HatMausradSchutz(cb) && !cb.Font.Bold && (ListenSuche.IstEingerichtet(cb) || ListenSuche.IstAusgenommen(cb) ||
                                                              (cb.DrawMode != DrawMode.Normal && (cb.DropDownStyle != ComboBoxStyle.DropDownList || ListenSuche.HatTippsuche(cb))));

    private static void Erfassen(Control c)
    {
        if (Erfasst.TryGetValue(c, out _)) return;
        Erfasst.Add(c, new object());
        // einheitliches Erscheinungsbild (Dialogfläche, flache Knöpfe, Registerkarten) in allen Fenstern
        Erscheinungsbild.Anwenden(c);
        switch (c)
        {
            case ComboBox cb:
                // einheitlich weiche Listenschrift in allen Auswahllisten (auch Dialoge, Symbolleisten, Tabellen-Editoren)
                Ui.ListenSchriftSetzen(cb);
                // überall gleich: Auswahllisten mit Stammdaten-Kürzeln zeigen beim ersten Betreten Kurz- und Langnamen mit Direktsuche
                // (nicht erst beim Mausklick: ein Umbau des Felds mitten im Klick würde das Öffnen verschlucken)
                if (cb.Parent is not DataGridView)
                {
                    if (cb.IsHandleCreated) cb.BeginInvoke(() => Vereinheitlichen(cb));
                    else cb.HandleCreated += (_, _) => cb.BeginInvoke(() => Vereinheitlichen(cb));
                }
                cb.VisibleChanged += (_, _) => { if (cb.Visible) Vereinheitlichen(cb); };
                cb.Enter += (_, _) => Vereinheitlichen(cb);
                // wie im Vorbild: ein vom Programm gesetzter Text eines Eingabefelds bleibt ohne blaue Markierung, solange das Feld
                // nicht bedient wird (Windows lässt den Text sonst auch in inaktiven Fenstern markiert)
                if (cb.DropDownStyle == ComboBoxStyle.DropDown && cb.Parent is not DataGridView)
                {
                    void Entmarkieren() { if (!cb.IsDisposed && cb.IsHandleCreated && !cb.Focused && cb.SelectionLength > 0) cb.SelectionLength = 0; }
                    cb.SelectedIndexChanged += (_, _) => { if (cb.IsHandleCreated && !cb.Focused) cb.BeginInvoke(Entmarkieren); };
                    cb.TextChanged += (_, _) => { if (cb.IsHandleCreated && !cb.Focused) cb.BeginInvoke(Entmarkieren); };
                    cb.Leave += (_, _) => { if (cb.IsHandleCreated) cb.BeginInvoke(Entmarkieren); };
                    if (cb.IsHandleCreated) cb.BeginInvoke(Entmarkieren);
                    else cb.HandleCreated += (_, _) => cb.BeginInvoke(Entmarkieren);
                }
                // auch eigene, selbst gezeichnete Listen: mindestens so breit wie Kurz- und Langname und immer nach unten
                cb.DropDown += (_, _) => { if (!ListenSuche.IstEingerichtet(cb)) { ListenSuche.BreiteSetzen(cb, langname: ListenSuche.Langname); ListenSuche.NachUnten(cb); } };
                // kein versehentliches Umschalten mit dem Mausrad: nur in der geöffneten Liste blättert das Rad, sonst rollt die Umgebung
                ListenSuche.MausradSchuetzen(cb);
                break;
            case DataGridView g:
                // jede Tabelle flimmerfrei (doppelte Pufferung), auch ohne gemeinsame Rastergestaltung
                Ui.DoppeltPuffern(g);
                // vertiefter Rahmen: beim Vergrößern und Rollen verschiebt Windows das vorhandene Bild samt Rahmenlinie in die Zeilen. Rechte
                // und untere Kante blieben so als Striche in Überschrift und Text stehen: die Tabelle danach ganz neu zeichnen
                g.SizeChanged += (_, _) => { if (g.IsHandleCreated) g.Invalidate(); };
                g.Scroll += (_, _) =>
                {
                    if (!g.IsHandleCreated) return;
                    g.Invalidate();
                    // die Zelle unter der ruhenden Maus ist jetzt eine andere: Hervorhebung nicht an der weggerollten Zelle stehen lassen
                    g.BeginInvoke(() => HoverNachfuehren(g));
                };
                // Auswahlzellen jeder Tabelle (auch in Dialogen) mit demselben Baustein wie die Vertretungsliste: Kurz- und Langname,
                // Direktsuche, Enter/Tab übernimmt, Esc stellt zurück, ungültige Eingabe bleibt beim alten Wert
                if (!SuchKombi.IstAktiv(g)) SuchKombi.Aktivieren(g);
                g.EditingControlShowing += (_, e) =>
                {
                    if (e.Control is not ComboBox cb) return;
                    if (g.CurrentCell?.OwningColumn is DataGridViewComboBoxColumn aktSpalte) SpaltenListeBreit(aktSpalte);
                    Erfassen(cb);
                    ListenSuche.BreiteAktualisieren(cb);
                    g.BeginInvoke(() => { if (!cb.IsDisposed) ListenSuche.BreiteAktualisieren(cb); });
                };
                // Spaltenbreite geändert oder neu gebunden: eine offene Bearbeitung behält ihre breite Liste
                g.ColumnWidthChanged += (_, _) => { if (g.EditingControl is ComboBox ec && !ec.IsDisposed) ListenSuche.BreiteAktualisieren(ec); };
                // Auswahlspalten wie im Vorbild ohne Pfeil/Hover-Hervorhebung – die Liste erscheint erst beim Bearbeiten
                foreach (var spalte in g.Columns.OfType<DataGridViewComboBoxColumn>()) OhneHover(spalte);
                g.ColumnAdded += (_, e) => { if (e.Column is DataGridViewComboBoxColumn cc) OhneHover(cc); };
                // Vorbild (Bilder 308, 350): die aktuelle Zelle einer Auswahlspalte zeigt im Vertretungsmodus den Aufklappknopf
                g.CellPainting += (_, e) =>
                {
                    if (!Ui.Vertretungsmodus || e.Handled || e.RowIndex < 0 || e.ColumnIndex < 0 || g.IsCurrentCellInEditMode || g.ReadOnly) return;
                    if (g.CurrentCell is not { } c || c.RowIndex != e.RowIndex || c.ColumnIndex != e.ColumnIndex) return;
                    if (g.Columns[e.ColumnIndex] is DataGridViewComboBoxColumn { ReadOnly: false } or ListenSpalte { ReadOnly: false } && !c.ReadOnly) MehrfachAuswahl.PfeilZeichnen(e);
                };
                // Kopieren nur als reiner Text (sichtbare Zellen, ohne HTML/CSV-Formate)
                NurText.Tabelle(g);
                // einheitliches Eingabeverhalten (Enter/Esc/F2/Entf/Strg+V/Strg+X, ungültige Eingaben) in allen Tabellen
                Tabellenbedienung.Einrichten(g);
                // Freitextspalten (Text, Bemerkung …): Vorschläge aus den zuletzt verwendeten Eingaben
                Textverlauf.Tabelle(g);
                g.CellPainting += KontrollkaestchenOhneHover;
                g.CellFormatting += ZellFarben;
                g.CellMouseEnter += (_, e) => HoverSetzen(g, e.ColumnIndex, e.RowIndex);
                g.MouseLeave += (_, _) => HoverSetzen(g, -1, -1);
                // nach Neuaufbau der Zeilen keine veraltete Hover-Zelle stehen lassen
                g.RowsRemoved += (_, _) => HoverZelle.AddOrUpdate(g, new StrongBox<Point>(new Point(-1, -1)));
                break;
            case NumericUpDown n:
                // Zahlenfelder überall mit gleich großen, gespiegelten Pfeilen (wie der eigene Hoch/Runter-Knopf)
                Drehknopf.PfeileEinheitlich(n);
                break;
            case RichTextBox rtb:
                NurText.Textfeld(rtb);
                break;
            case ToolStrip ts:
                foreach (var item in ts.Items.OfType<ToolStripComboBox>()) Erfassen(item.ComboBox);
                ts.ItemAdded += (_, e) => { if (e.Item is ToolStripComboBox tc) Erfassen(tc.ComboBox); };
                break;
        }
        foreach (Control k in c.Controls) Erfassen(k);
        c.ControlAdded += (_, e) => { if (e.Control != null) Erfassen(e.Control); };
    }
}
