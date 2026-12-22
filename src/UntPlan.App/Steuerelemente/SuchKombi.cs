using System.Runtime.InteropServices;
using UntPlan.Core.Model;

namespace UntPlan.App.Steuerelemente;

/// <summary>Darstellung eines Eintrags in einer Auswahlliste (Hintergrund z. B. rot = nicht verfügbar, Zusatztext = Langname).</summary>
public readonly record struct ListenStil(Color Hintergrund, Color Text, string Zusatz, Image? Symbol = null);

/// <summary>
/// Auswahllisten in Tabellen mit Direktsuche (siehe <see cref="ListenSuche"/>): In Auswahlspalten kann getippt werden, die Liste
/// öffnet sich und markiert den passenden Eintrag. Optional farbige Einträge mit Zusatztext (z. B. Lehrer rot, wenn belegt).
/// </summary>
public static class SuchKombi
{
    private static readonly HashSet<DataGridView> Aktiv = new();

    /// <summary>
    /// Laufende Bearbeitung einer Tabelle: die Zelle, in der die Bearbeitung begann, und ihr Ausgangswert. Die Auswahlliste wird
    /// von der Tabelle für jede Zelle wiederverwendet – Prüfung und Übernahme gelten ausschließlich dieser Zelle, nie der Zelle,
    /// in die der Benutzer inzwischen geklickt hat (sonst landete der Wert der zuletzt bearbeiteten Zeile in der neuen Zeile).
    /// </summary>
    private sealed class Bearbeitung
    {
        public DataGridViewCell? Zelle;
        public string Ausgang = "";
        /// <summary>Die Liste wird gerade auf den Wert der Zelle gesetzt (keine sofortige Übernahme auslösen).</summary>
        public bool Abgleich;
        /// <summary>Darstellung der Einträge (Farbe, Zusatztext) – vom Fenster gesetzt, sonst Kurz- und Langname.</summary>
        public Func<DataGridViewCell, string, ListenStil?>? Stil;
        /// <summary>Suchsymbol (Lupe) im Eingabefeld zeigen: Absenzen und die Fenster mit denselben Auswahllisten (<see cref="WieAbsenzen"/>).</summary>
        public bool Suchsymbol;
        /// <summary>Schrift der Auswahlliste unabhängig von der Tabellenschrift (<see cref="WieAbsenzen"/>: Schrift der Absenzen).</summary>
        public Font? Schrift;
        /// <summary>Lupe nur, wenn daneben noch Text Platz hat (sehr schmale Spalten der Veranstaltungen).</summary>
        public bool LupeNurMitPlatz;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, Bearbeitung> Laufend = new();

    /// <summary>Zelle mit Auswahlliste (Auswahlspalte oder <see cref="ListenSpalte"/>)?</summary>
    public static bool IstAuswahl(DataGridViewCell? c) => c is DataGridViewComboBoxCell or ListenZelle;

    public static bool IstAktiv(DataGridView g) => Aktiv.Contains(g);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComboBox, object> PfeilTabelle = new();

    private static class Pfeile
    {
        public static bool Add(ComboBox cb)
        {
            if (PfeilTabelle.TryGetValue(cb, out _)) return false;
            PfeilTabelle.Add(cb, new object());
            return true;
        }
    }

    /// <summary>
    /// Pfeil auf/ab in einer geschlossenen Auswahlliste einer Tabelle (ohne Suchtext): Eingabe übernehmen und in die Zeile
    /// darüber bzw. darunter wechseln – wie in jeder anderen Zelle, statt still den nächsten Listeneintrag zu wählen.
    /// Bei offener Liste bzw. mit Alt blättern die Pfeile wie gewohnt in der Liste.
    /// </summary>
    private static void ZeileWechseln(ComboBox cb, KeyEventArgs k)
    {
        if (k.KeyCode is not (Keys.Up or Keys.Down) || k.Alt || k.Control || cb.DroppedDown || ListenSuche.HatSuchtext(cb)) return;
        if (cb is not IDataGridViewEditingControl { EditingControlDataGridView: { } g } || g.CurrentCell is not { } c) return;
        k.Handled = k.SuppressKeyPress = true;
        var spalte = c.ColumnIndex;
        var zeile = c.RowIndex;
        if (!g.EndEdit()) return;
        var richtung = k.KeyCode == Keys.Down ? 1 : -1;
        for (var z = zeile + richtung; z >= 0 && z < g.Rows.Count; z += richtung)
        {
            if (!g.Rows[z].Visible) continue;
            try { g.CurrentCell = g.Rows[z].Cells[spalte]; } catch (InvalidOperationException) { }
            if (g.SelectionMode == DataGridViewSelectionMode.FullRowSelect && g.CurrentRow is { } r) { g.ClearSelection(); r.Selected = true; }
            return;
        }
    }

    /// <summary>
    /// Klick in eine andere Zelle der Tabelle, während die Liste offen ist (z. B. nach dem Suchen): Windows schließt die Liste und
    /// verwirft den Klick. Die angeklickte Zelle wird dann trotzdem gewählt und wie bei einem Klick bearbeitet – ein Klick genügt.
    /// </summary>
    private static void KlickWeitergeben(ComboBox cb)
    {
        if ((Control.MouseButtons & MouseButtons.Left) == 0 || cb is not IDataGridViewEditingControl { EditingControlDataGridView: { } g }) return;
        var maus = Cursor.Position;
        if (ListenSuche.ListenFenster(cb) is { } liste && liste.Contains(maus)) return;
        if (cb.RectangleToScreen(cb.ClientRectangle).Contains(maus)) return;
        var p = g.PointToClient(maus);
        var treffer = g.HitTest(p.X, p.Y);
        if (treffer.Type != DataGridViewHitTestType.Cell || treffer.RowIndex < 0 || treffer.ColumnIndex < 0) return;
        var zeile = g.Rows[treffer.RowIndex];
        var spalte = treffer.ColumnIndex;
        // erst nach dem Schließen (Übernahme bzw. Prüfung der Eingabe läuft über dieselbe Warteschlange)
        g.BeginInvoke(() =>
        {
            if (g.IsDisposed || zeile.DataGridView != g || zeile.Index < 0 || !zeile.Visible || spalte >= g.ColumnCount) return;
            var ziel = zeile.Cells[spalte];
            if (g.CurrentCell == ziel && g.IsCurrentCellInEditMode) return;
            try
            {
                if (g.CurrentCell != ziel)
                {
                    if (g.IsCurrentCellInEditMode && !g.EndEdit()) return;
                    g.CurrentCell = ziel;
                    if (g.CurrentCell != ziel) return;
                    g.ClearSelection();
                    ziel.Selected = true;
                }
                Ui.KlickBearbeiten(g, ziel);
            }
            catch (InvalidOperationException) { }
        });
    }

    /// <summary>Zelle, deren Bearbeitung gerade läuft (null ohne Bearbeitung bzw. ohne Direktsuche).</summary>
    public static DataGridViewCell? BearbeiteteZelle(DataGridView g) =>
        Laufend.TryGetValue(g, out var b) && g.IsCurrentCellInEditMode && b.Zelle is { DataGridView: not null } z && z == g.CurrentCell ? z : null;

    /// <summary>Gehört die laufende Bearbeitung zu genau dieser Zelle (Zeile und Spalte)?</summary>
    private static bool IstZiel(DataGridView g, Bearbeitung b, int zeile, int spalte) =>
        b.Zelle is { } z && z.DataGridView == g && z.RowIndex == zeile && z.ColumnIndex == spalte;

    /// <summary>
    /// Auswahlliste auf den Wert der Zelle setzen, deren Bearbeitung gerade beginnt. Die wiederverwendete Liste behielt sonst
    /// manchmal Auswahl bzw. Text der zuvor bearbeiteten Zeile (z. B. wenn der Wert der neuen Zelle nicht in der Liste steht).
    /// </summary>
    internal static void Abgleichen(ComboBox cb, string wert)
    {
        var namen = cb.Items.Cast<object>().Select(o => cb.GetItemText(o) ?? "").ToList();
        var i = namen.FindIndex(x => string.Equals(x, wert, StringComparison.Ordinal));
        if (i < 0) i = namen.FindIndex(x => string.Equals(x, wert, StringComparison.CurrentCultureIgnoreCase));
        if (i >= 0)
        {
            if (cb.SelectedIndex != i) cb.SelectedIndex = i;
            if (cb.Text != namen[i]) cb.Text = namen[i];
        }
        else
        {
            if (cb.SelectedIndex != -1) cb.SelectedIndex = -1;
            if (cb.DropDownStyle != ComboBoxStyle.DropDownList && cb.Text != wert) cb.Text = wert;
        }
        ListenSuche.AusgangswertMerken(cb);
    }

    /// <summary>
    /// Änderung in Kontrollkästchen- bzw. Auswahlzellen sofort übernehmen (für CurrentCellDirtyStateChanged) – nur während einer
    /// Bearbeitung und nur in der Zelle, in der sie begann (nie mit einem veralteten Listenwert in einer anderen Zeile).
    /// </summary>
    public static void SofortUebernehmen(DataGridView g, bool kontrollkaestchen = true, bool auswahl = true)
    {
        if (!g.IsCurrentCellDirty || g.CurrentCell is not { } c) return;
        if (c is DataGridViewCheckBoxCell ? !kontrollkaestchen : c is DataGridViewComboBoxCell ? !auswahl : true) return;
        if (c is DataGridViewComboBoxCell && (!g.IsCurrentCellInEditMode || (IstAktiv(g) && Laufend.TryGetValue(g, out var b) && (b.Abgleich || b.Zelle != c)))) return;
        g.CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    /// <summary>
    /// Auswahlzellen der Tabelle auf den gemeinsamen Baustein <see cref="ListenSuche"/> umstellen. Mit <paramref name="suchsymbol"/>
    /// zeigt das Eingabefeld links eine Lupe (Absenzen und alle Tabellen mit <see cref="WieAbsenzen"/>). Jede Tabelle wird programmweit
    /// automatisch erfasst (<see cref="Auswahlbreite"/>); ein Fenster kann jederzeit – auch danach – eine eigene Darstellung
    /// (z. B. belegte Lehrkräfte rot) angeben.
    /// </summary>
    public static void Aktivieren(DataGridView g, Func<DataGridViewCell, string, ListenStil?>? stil = null, bool suchsymbol = false)
    {
        var b = Laufend.GetValue(g, _ => new Bearbeitung());
        if (stil != null) b.Stil = stil;
        if (suchsymbol) b.Suchsymbol = true;
        if (!Aktiv.Add(g)) return;
        g.Disposed += (_, _) => Aktiv.Remove(g);
        g.EditingControlShowing += (_, e) =>
        {
            // Beginn einer Bearbeitung: Zielzelle und Ausgangswert festhalten (gilt auch für Textzellen)
            b.Zelle = g.CurrentCell;
            b.Ausgang = g.CurrentCell?.FormattedValue?.ToString() ?? "";
            if (g.CurrentCell is ListenZelle) b.Ausgang = ListenSpalte.Einzeilig(b.Ausgang);
            if (e.Control is not ComboBox cb || g.CurrentCell is not { } zelle || !IstAuswahl(zelle)) return;
            var st = b.Stil;
            // eigene Listenschrift (wie bei den Absenzen) vor dem Einrichten setzen: Zeilenhöhe und Breite richten sich danach
            // die Tabelle wendet ihren Zellstil (Schrift) nach diesem Ereignis erneut auf das Eingabefeld an: deshalb auch im Zellstil setzen
            if (b.Schrift is { } schrift)
            {
                if (!Equals(e.CellStyle.Font, schrift)) e.CellStyle.Font = schrift;
                if (!cb.Font.Equals(schrift)) cb.Font = schrift;
            }
            // wie im Vorbild: vor jedem Eintrag das Symbol seiner Elementart (Lehrkraft mit Doktorhut, Klasse, Raum)
            var symbol = ArtSymbol(cb);
            ListenSuche.Einrichten(cb, st is null && symbol is null ? null : text => MitSymbol(st?.Invoke(zelle, text), text, symbol));
            if (zelle.OwningColumn is ListenSpalte ls) ListenSuche.ArtSetzen(cb, ls.Mehrfach, ls.NeuErlaubt, ls.AlleErlaubt);
            // Suchsymbol nur, wo das Fenster es ausdrücklich verlangt (Absenzen, Veranstaltungen, Sondereinsätze); die übrigen bleiben ohne Lupe
            if (b.Suchsymbol) Lupe.Anbringen(cb, !b.LupeNurMitPlatz || PlatzFuerLupe(cb));
            if (Pfeile.Add(cb))
            {
                cb.KeyDown += (_, k) => ZeileWechseln(cb, k);
                cb.DropDownClosed += (_, _) => KlickWeitergeben(cb);
            }
            // die Liste zeigt genau den Wert dieser Zelle (nie einen Rest der vorher bearbeiteten Zeile)
            if (cb.Text != b.Ausgang || (cb.SelectedIndex >= 0 && cb.GetItemText(cb.SelectedItem) != b.Ausgang))
            {
                b.Abgleich = true;
                try { Abgleichen(cb, b.Ausgang); }
                finally { b.Abgleich = false; }
            }
            // die Zelle setzt die Listenbreite bei jeder Bearbeitung auf die Spaltenbreite – gleich wieder verbreitern
            ListenSuche.BreiteAktualisieren(cb);
            g.BeginInvoke(() => { if (!cb.IsDisposed) ListenSuche.BreiteAktualisieren(cb); });
        };
        g.CellEndEdit += (_, _) => b.Zelle = null;
        g.CellValidating += (_, e) =>
        {
            // eine vorher registrierte Prüfung hat die Eingabe abgelehnt (Hinweis statt stiller Ersetzung durch „leer“)
            if (e.Cancel) return;
            if (g.Columns[e.ColumnIndex] is not (DataGridViewComboBoxColumn or ListenSpalte) || g.EditingControl is not ComboBox cb) return;
            // beim Tippen eingegrenzte Liste wieder vollständig: geprüft wird gegen alle Einträge
            ListenSuche.FilterAufheben(cb);
            if (cb.Items.Count == 0) return;
            // nur die Zelle prüfen, deren Bearbeitung läuft – nie eine andere Zeile mit dem Inhalt der Liste beschreiben
            if (!g.IsCurrentCellInEditMode || !IstZiel(g, b, e.RowIndex, e.ColumnIndex)) return;
            var text = cb.Text.Trim();
            // unverändert (kein Suchtext, derselbe Wert wie zu Beginn): nichts ersetzen – auch Werte außerhalb der Liste bleiben
            if (!ListenSuche.HatSuchtext(cb) && string.Equals(text, b.Ausgang.Trim(), StringComparison.Ordinal)) return;
            if (g.Columns[e.ColumnIndex] is ListenSpalte)
            {
                var fertig = ListenSuche.Aufgeloest(cb, text);
                if (fertig is null) ListenSuche.UngueltigMelden(cb, text);
                ListenSuche.TextSetzen(cb, fertig ?? b.Ausgang, true);
                return;
            }
            var namen = cb.Items.Cast<object>().Select(o => cb.GetItemText(o) ?? "").ToList();
            var i = text.Length == 0 ? namen.FindIndex(x => x.Length == 0) : ListenSuche.Treffer(cb, text);
            // ungültige Eingabe: vorherigen Wert der Zelle wiederherstellen statt etwas anderes (z. B. „leer“) zu übernehmen
            if (i < 0 && ListenSuche.VorherText(cb) is { } vorher) i = namen.FindIndex(x => string.Equals(x, vorher, StringComparison.CurrentCulture));
            if (i < 0) i = namen.FindIndex(x => x == b.Ausgang);
            if (i < 0)
            {
                // nichts Passendes: Ausgangswert der Zelle behalten
                if (cb.DropDownStyle != ComboBoxStyle.DropDownList) cb.Text = b.Ausgang;
                ListenSuche.UngueltigMelden(cb, text);
                return;
            }
            // ungültige Eingabe durch den alten Wert ersetzt: darauf hinweisen
            if (text.Length > 0 && ListenSuche.Treffer(cb, text) < 0) ListenSuche.UngueltigMelden(cb, text);
            if (cb.SelectedIndex != i) cb.SelectedIndex = i;
            cb.Text = namen[i];
            if (g.CurrentCell is { } c && c.RowIndex == e.RowIndex && c.ColumnIndex == e.ColumnIndex) g.NotifyCurrentCellDirty(true);
        };
        g.CurrentCellDirtyStateChanged += (_, _) =>
        {
            // Auswahl mit der Maus sofort übernehmen – nur in der Zelle, deren Bearbeitung läuft
            if (b.Abgleich || !g.IsCurrentCellInEditMode || g.CurrentCell is not { } cur || cur != b.Zelle) return;
            if (g.IsCurrentCellDirty && cur is DataGridViewComboBoxCell && g.EditingControl is ComboBox { DroppedDown: false } cb && cb.SelectedIndex >= 0 &&
                string.Equals(cb.GetItemText(cb.SelectedItem), cb.Text, StringComparison.Ordinal))
                g.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        g.DataError += (_, e) => e.ThrowException = false;
    }

    /// <summary>
    /// Auswahlspalten einer Tabelle genau wie bei der Eingabe von Absenzen einrichten (gemeinsamer Baustein für Absenzen,
    /// Veranstaltungen und Sondereinsätze): Direktsuche mit Lupe im Eingabefeld, Schrift der Absenzen (Segoe UI 8,25),
    /// Einträge mit Symbol der Elementart, Kurz- und Langname (Lehrkräfte mit dem vollen Namen, wenn kein Langname
    /// gepflegt ist). <paramref name="element"/> liefert zum Kurznamen einer Zelle das Stammdatenelement (null = ohne Zusatz).
    /// Mit <paramref name="lupeNurMitPlatz"/> bleibt die Lupe in Spalten weg, die neben Lupe und Aufklappknopf keinen Text mehr zeigen.
    /// </summary>
    public static void WieAbsenzen(DataGridView g, Func<DataGridViewCell, string, Element?> element, bool lupeNurMitPlatz = false)
    {
        Aktivieren(g, (zelle, text) => AbsenzStil(element(zelle, text)), suchsymbol: true);
        if (!Laufend.TryGetValue(g, out var b)) return;
        b.Schrift = Ui.AbsenzSchrift;
        b.LupeNurMitPlatz = lupeNurMitPlatz;
    }

    /// <summary>Richtet die Tabelle ihre Auswahllisten wie die Absenzen ein (<see cref="WieAbsenzen"/>)?</summary>
    public static bool IstWieAbsenzen(DataGridView g) =>
        IstAktiv(g) && Laufend.TryGetValue(g, out var b) && b.Suchsymbol && ReferenceEquals(b.Schrift, Ui.AbsenzSchrift) && b.Stil != null;

    /// <summary>
    /// Darstellung eines Eintrags wie in den Auswahllisten der Absenzen: Lehrkräfte mit Symbol und Langname (sonst voller Name),
    /// alle übrigen Einträge mit ihrem Langnamen auf weißem Grund.
    /// </summary>
    public static ListenStil? AbsenzStil(Element? el)
    {
        if (el is Lehrer l) return new ListenStil(Color.White, Color.Black, AbsenzZusatz(l), ElementSymbol(ElementTyp.Lehrer));
        return el is null ? null : new ListenStil(Color.White, Color.Black, el.Langname);
    }

    /// <summary>Zusatztext eines Elements in den Auswahllisten der Absenzen (Lehrkräfte ohne Langname: voller Name).</summary>
    public static string AbsenzZusatz(Element el) => el is Lehrer l && l.Langname.Length == 0 ? l.VollerName : el.Langname;

    /// <summary>Symbol einer Elementart in allen Auswahllisten (Lehrkraft mit Doktorhut, Klasse als Gruppe, Raum als Tür).</summary>
    public static Image? ElementSymbol(ElementTyp typ) => typ switch
    {
        ElementTyp.Lehrer => Symbole.Get("unterricht", 16),
        ElementTyp.Klasse => Symbole.Get("klassen", 16),
        ElementTyp.Raum => Symbole.Get("raeume", 16),
        _ => null,
    };

    /// <summary>Selbsttest: zeigt das Eingabefeld der Auswahlliste die Lupe?</summary>
    internal static bool HatLupe(ComboBox cb) => Lupe.IstAngebracht(cb);

    /// <summary>
    /// Bleibt neben Lupe und Aufklappknopf noch Platz für den Text? Sehr schmale Spalten (z. B. „Fa.“ in den Veranstaltungen)
    /// zeigen sonst nichts vom Getippten – dort bleibt die Lupe weg, alles andere ist gleich.
    /// </summary>
    internal static bool PlatzFuerLupe(ComboBox cb) =>
        // maßgeblich ist die Spalte: das Eingabefeld bekommt die Größe der Zelle erst nach dem Beginn der Bearbeitung
        (cb is IDataGridViewEditingControl { EditingControlDataGridView.CurrentCell.OwningColumn: { } spalte } ? spalte.Width : cb.Width) >= cb.LogicalToDeviceUnits(16) + 3 + SystemInformation.VerticalScrollBarWidth + cb.LogicalToDeviceUnits(24);

    /// <summary>
    /// Symbol der Elementart, zu der die Einträge der Liste gehören (Lehrkräfte, Klassen oder Räume; null bei anderen Listen wie
    /// Absenzgründen). Maßgeblich ist die Art, zu der die meisten Einträge passen.
    /// </summary>
    private static Func<string, Image?>? ArtSymbol(ComboBox cb)
    {
        if (AppZustand.Doc is null) return null;
        var d = AppZustand.D;
        var namen = cb.Items.Cast<object>().Select(o => cb.GetItemText(o) ?? "").Where(t => t.Length > 0).ToList();
        if (namen.Count == 0) return null;
        (ElementTyp Typ, HashSet<string> Kurz)[] arten =
        {
            (ElementTyp.Lehrer, d.Lehrer.Select(x => x.Kurzname).ToHashSet(StringComparer.OrdinalIgnoreCase)),
            (ElementTyp.Klasse, d.Klassen.Select(x => x.Kurzname).ToHashSet(StringComparer.OrdinalIgnoreCase)),
            (ElementTyp.Raum, d.Raeume.Select(x => x.Kurzname).ToHashSet(StringComparer.OrdinalIgnoreCase)),
        };
        var beste = arten.Select(a => (a.Kurz, a.Typ, Anzahl: namen.Count(a.Kurz.Contains))).OrderByDescending(a => a.Anzahl).First();
        if (beste.Anzahl * 2 < namen.Count) return null;
        var bild = ElementSymbol(beste.Typ);
        return text => beste.Kurz.Contains(text) ? bild : null;
    }

    /// <summary>Darstellung des Fensters um das Symbol der Elementart ergänzen (ein eigenes Symbol des Fensters hat Vorrang).</summary>
    private static ListenStil? MitSymbol(ListenStil? stil, string text, Func<string, Image?>? symbol)
    {
        if (stil?.Symbol != null || symbol?.Invoke(text) is not { } bild) return stil;
        return stil is { } s ? s with { Symbol = bild } : new ListenStil(Color.Empty, Color.Empty, "", bild);
    }

    /// <summary>
    /// Lupe links im Eingabefeld einer Auswahlzelle wie im Vorbild: zeigt, dass Tippen die Liste durchsucht. Das Eingabefeld bekommt
    /// links einen Rand (der Text läuft nie unter die Lupe), die Lupe wird nach jedem Zeichnen des Felds in diesen Rand gesetzt.
    /// </summary>
    private sealed class Lupe : NativeWindow
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComboBox, Lupe> Angebracht = new();
        private readonly ComboBox _cb;
        /// <summary>Zeigt die gerade bearbeitete Zelle die Lupe? (Das Eingabefeld wird für jede Zelle wiederverwendet.)</summary>
        private bool _an;

        private Lupe(ComboBox cb) => _cb = cb;

        public static bool IstAngebracht(ComboBox cb) => Angebracht.TryGetValue(cb, out var l) && l._an && l.Handle != IntPtr.Zero;

        public static void Anbringen(ComboBox cb, bool an)
        {
            if (cb.DropDownStyle == ComboBoxStyle.DropDownList) return;
            if (!Angebracht.TryGetValue(cb, out var l))
            {
                l = new Lupe(cb);
                Angebracht.Add(cb, l);
                // das Auswahlfeld wird z. B. beim Umstellen auf Eingabe neu erzeugt: dann wieder anbringen
                cb.HandleCreated += (_, _) => cb.BeginInvoke(l.Verbinden);
                cb.HandleDestroyed += (_, _) => l.Trennen();
                cb.FontChanged += (_, _) => { if (cb.IsHandleCreated) cb.BeginInvoke(l.Verbinden); };
            }
            l._an = an;
            l.Verbinden();
            // die Tabelle setzt Schrift und Größe beim Beginn der Bearbeitung: Rand danach noch einmal setzen
            if (cb.IsHandleCreated) cb.BeginInvoke(l.Verbinden);
        }

        private int Breite => _an ? _cb.LogicalToDeviceUnits(16) + 3 : 0;

        private void Verbinden()
        {
            if (_cb.IsDisposed || !_cb.IsHandleCreated) return;
            var edit = ListenSuche.EingabeFenster(_cb);
            if (edit == IntPtr.Zero) return;
            if (Handle != edit)
            {
                if (Handle != IntPtr.Zero) ReleaseHandle();
                AssignHandle(edit);
            }
            // EM_SETMARGINS, nur linker Rand
            try { SendMessage(edit, 0x00D3, (IntPtr)1, (IntPtr)Breite); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
            InvalidateRect(edit, IntPtr.Zero, true);
        }

        private void Trennen()
        {
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            const int WM_PAINT = 0x000F, WM_SETFONT = 0x0030, WM_NCDESTROY = 0x0082;
            if (m.Msg == WM_NCDESTROY) return;
            if (m.Msg == WM_SETFONT) { try { SendMessage(Handle, 0x00D3, (IntPtr)1, (IntPtr)Breite); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { } }
            if (!_an || m.Msg != WM_PAINT || Handle == IntPtr.Zero) return;
            try
            {
                using var g = Graphics.FromHwnd(Handle);
                var h = (int)g.VisibleClipBounds.Height;
                var groesse = Math.Min(_cb.LogicalToDeviceUnits(16), Math.Max(8, h));
                var bild = Symbole.Get("suchen", 16);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(bild, new Rectangle(1, Math.Max(0, (h - groesse) / 2), groesse, groesse));
            }
            catch (Exception ex) when (ex is ExternalException or ArgumentException or InvalidOperationException) { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
    }

    /// <summary>Auswahlspalte mit Direktsuche (Werte: Kurznamen; leerer Eintrag zuerst).</summary>
    public static DataGridViewComboBoxColumn Spalte(string name, string kopf, int breite, IEnumerable<string> werte, bool leer = true)
    {
        var c = new DataGridViewComboBoxColumn
        {
            Name = name, HeaderText = kopf, Width = breite, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox,
            DisplayStyleForCurrentCellOnly = true, AutoComplete = false, SortMode = DataGridViewColumnSortMode.NotSortable,
            MaxDropDownItems = ListenSuche.SichtbareEintraege,
        };
        if (leer) c.Items.Add("");
        foreach (var w in werte.Distinct()) c.Items.Add(w);
        return c;
    }
}
