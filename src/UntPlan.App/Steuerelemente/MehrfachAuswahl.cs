using UntPlan.Core.Model;

namespace UntPlan.App.Steuerelemente;

/// <summary>
/// Aufklappliste unter einer Tabellenzelle (wie die Auswahlbox der Vorbild-Spalten): Kurzname und Langname nebeneinander,
/// mit gedrückter Strg-Taste (bzw. Umschalt) mehrere Einträge wählen, Enter oder Doppelklick übernimmt, Esc bricht ab.
/// Bei Mehrfachauswahl unten „Alle“, „Inverse“, „Markierte“, „Ok“ und „Abbrechen“ wie im Dialog „Auswahl“ des Vorbilds.
/// </summary>
public static class MehrfachAuswahl
{
    public sealed record Eintrag(string Kurz, string Lang, Image? Symbol = null);

    /// <summary>
    /// Symbol der Einträge einer Elementart – dasselbe wie in den Auswahllisten der Absenzen (Lehrkraft mit Doktorhut, Klasse als
    /// Gruppe, Raum als Tür; <see cref="SuchKombi.ElementSymbol"/>).
    /// </summary>
    public static Image? Symbol(ElementTyp typ) => SuchKombi.ElementSymbol(typ);

    /// <summary>Eintrag eines Elements wie in den Auswahllisten der Absenzen: Symbol, Kurzname, Langname (Lehrkräfte ohne Langname: voller Name).</summary>
    public static Eintrag WieAbsenzen(Element e, ElementTyp typ) => new(e.Kurzname, SuchKombi.AbsenzZusatz(e), Symbol(typ));

    /// <summary>Schrift der Aufklappliste wie im Vorbild (Bilder 348, 351, 352: Segoe UI 8,25, Zeilen 16 Pixel).</summary>
    private static readonly Font ListenSchrift = new("Segoe UI", 8.25f);
    private const int ZeilenHoehe = 16;
    /// <summary>Vorbild: bis zu 21 Einträge sichtbar.</summary>
    private const int SichtbareZeilen = 21;

    /// <summary>Liste unter der Zelle zeigen; <paramref name="fertig"/> erhält die gewählten Kurznamen (in Listenreihenfolge).</summary>
    /// <param name="zeilenHoehe">Zeilenhöhe der Liste; Vorbild: 16 Pixel (Veranstaltungen, Unterricht), 15 Pixel im Dialog Sondereinsätze (Bild 348).</param>
    public static void Zeigen(DataGridView g, int zeile, int spalte, IReadOnlyList<Eintrag> eintraege, IEnumerable<string> gewaehlt, bool mehrfach, Action<List<string>> fertig,
        int zeilenHoehe = ZeilenHoehe)
    {
        // wie im Vorbild zeigt die Zelle bei offener Liste den gedrückten Aufklappknopf (kein Texteditor darüber)
        if (g.IsCurrentCellInEditMode && g.CurrentCell is { } aktuell && aktuell.RowIndex == zeile && aktuell.ColumnIndex == spalte) g.EndEdit();
        var liste = new ListBox
        {
            SelectionMode = mehrfach ? SelectionMode.MultiExtended : SelectionMode.One, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = zeilenHoehe,
            BorderStyle = BorderStyle.None, Font = ListenSchrift, IntegralHeight = false, BackColor = Color.White,
        };
        foreach (var e in eintraege) liste.Items.Add(e);
        var tastatur = false;
        var vorher = gewaehlt.Select(x => x.Trim()).Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < eintraege.Count; i++)
            if (vorher.Contains(eintraege[i].Kurz)) liste.SetSelected(i, true);
        // gewählte Einträge unabhängig von Suche und Filter (Mehrfachauswahl: die Liste zeigt evtl. nur einen Teil)
        var auswahl = new HashSet<Eintrag>(eintraege.Where(e => vorher.Contains(e.Kurz)));
        var umbau = false;
        liste.SelectedIndexChanged += (_, _) =>
        {
            if (umbau) return;
            for (var i = 0; i < liste.Items.Count; i++)
            {
                var en = (Eintrag)liste.Items[i];
                if (liste.GetSelected(i)) auswahl.Add(en); else auswahl.Remove(en);
            }
        };
        var suchtext = "";
        // Vorbild: Symbol 6 Pixel vom Rand, Kurzname 24 Pixel nach dem Symbolanfang, Langname 48 Pixel nach dem Kurznamen
        var mitSymbol = eintraege.Any(e => e.Symbol != null);
        var einzug = mitSymbol ? 30 : 4;
        var breiteKurz = Math.Max(48, eintraege.Select(e => TextRenderer.MeasureText(e.Kurz, ListenSchrift).Width).DefaultIfEmpty(40).Max() + 8);
        var breiteLang = eintraege.Select(e => TextRenderer.MeasureText(e.Lang, ListenSchrift).Width).DefaultIfEmpty(60).Max() + 12;
        // Listenbreite wie im Vorbild (Bilder 348, 351, 352): Klassen 141 Pixel, Lehrkräfte 187 Pixel samt Rollbalken; längere Langnamen
        // werden wie dort ohne Auslassungspunkte abgeschnitten (vollständig im Tooltipp)
        var erstes = eintraege.FirstOrDefault()?.Symbol;
        int? vorbildBreite = erstes is null ? null
            : ReferenceEquals(erstes, Symbol(ElementTyp.Klasse)) ? 141 : ReferenceEquals(erstes, Symbol(ElementTyp.Lehrer)) ? 187 : null;
        liste.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var x = (Eintrag)liste.Items[e.Index];
            var sel = (e.State & DrawItemState.Selected) != 0;
            // weiße Liste wie im Vorbild; gewählte Einträge in der hellen Auswahlfarbe, der aktuelle Eintrag mit dünnem Rahmen
            using (var br = new SolidBrush(sel ? Aufklappliste.AuswahlHintergrund : Color.White)) e.Graphics.FillRectangle(br, e.Bounds);
            if (x.Symbol is { } sym) e.Graphics.DrawImage(sym, new Rectangle(e.Bounds.X + 6, e.Bounds.Y + (e.Bounds.Height - 16) / 2, 16, 16));
            var farbe = sel ? Aufklappliste.AuswahlText : Color.Black;
            if (suchtext.Length > 0)
            {
                var rk = new Rectangle(e.Bounds.X + einzug, e.Bounds.Y, breiteKurz, e.Bounds.Height);
                if (Aufklappliste.Stelle(x.Kurz, suchtext).Laenge > 0) Aufklappliste.TrefferHinterlegen(e.Graphics, x.Kurz, suchtext, ListenSchrift, rk, sel);
                else Aufklappliste.TrefferHinterlegen(e.Graphics, x.Lang, suchtext, ListenSchrift,
                    new Rectangle(e.Bounds.X + einzug + breiteKurz, e.Bounds.Y, e.Bounds.Width - breiteKurz - einzug, e.Bounds.Height), sel);
            }
            Ui.ListenText(e.Graphics, x.Kurz, ListenSchrift, new Rectangle(e.Bounds.X + einzug, e.Bounds.Y, breiteKurz, e.Bounds.Height), farbe, false);
            Ui.ListenText(e.Graphics, x.Lang, ListenSchrift, new Rectangle(e.Bounds.X + einzug + breiteKurz, e.Bounds.Y, e.Bounds.Width - breiteKurz - einzug, e.Bounds.Height), farbe, vorbildBreite is null);
            if ((e.State & DrawItemState.Focus) != 0 && tastatur)
                using (var p = new Pen(Color.FromArgb(120, 120, 120))) e.Graphics.DrawRectangle(p, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
        };
        var breite = vorbildBreite ?? Math.Min(420, Math.Max(g.Columns[spalte].Width, einzug + breiteKurz + breiteLang + SystemInformation.VerticalScrollBarWidth + 2));
        // abgeschnittene Langnamen vollständig im Tooltipp
        var tipp = new ToolTip { InitialDelay = 400, ReshowDelay = 100 };
        var tippZeile = -1;
        liste.MouseMove += (_, e) =>
        {
            var i = liste.IndexFromPoint(e.Location);
            if (i == tippZeile) return;
            tippZeile = i;
            var text = i >= 0 && i < liste.Items.Count && liste.Items[i] is Eintrag en
                ? Aufklappliste.Tooltip(en.Kurz, en.Lang, ListenSchrift, liste.ClientSize.Width - einzug - breiteKurz) : "";
            tipp.SetToolTip(liste, text);
        };
        liste.Disposed += (_, _) => tipp.Dispose();
        var hoehe = Math.Min(SichtbareZeilen * zeilenHoehe + 2, Math.Max(3, eintraege.Count) * zeilenHoehe + 2);
        // Mehrfachauswahl wie der Dialog „Auswahl“ im Vorbild (Bild 349): unten „Alle“, „Inverse“, „Markierte“, darunter „Ok“ und
        // „Abbrechen“ mittig; „Keine“ im Kontextmenü der Liste
        Control inhalt = liste;
        var alle = eintraege.ToList();
        var nurMarkierte = false;
        Action? leisteZeigen = null;
        Action? anzeigen = null;
        TextBox? suchfeld = null;
        if (mehrfach)
        {
            // die Liste öffnet wie im Vorbild ohne Knöpfe; sobald mehrere Einträge gewählt sind (Strg/Umschalt, Kontextmenü oder
            // bereits beim Öffnen), erscheint darunter die Knopfleiste
            var leiste = new Panel { Dock = DockStyle.Bottom, Height = LeistenHoehe, BackColor = Ui.Kopf, Visible = false };
            Button Knopf(string text, Action aktion)
            {
                var b = new Button { Text = text, Height = 22, Font = ListenSchrift, UseVisualStyleBackColor = true, TabStop = false };
                b.Click += (_, _) => { aktion(); if (!liste.IsDisposed) liste.Focus(); };
                leiste.Controls.Add(b);
                return b;
            }
            void Umkehren()
            {
                liste.BeginUpdate();
                for (var i = 0; i < liste.Items.Count; i++) liste.SetSelected(i, !liste.GetSelected(i));
                liste.EndUpdate();
            }
            var kAlle = Knopf("Alle", () => AlleSetzen(liste, true));
            var kInverse = Knopf("Inverse", Umkehren);
            var kMarkierte = Knopf("Markierte", () =>
            {
                // nur die gewählten Einträge zeigen (erneut: wieder alle)
                nurMarkierte = !nurMarkierte && auswahl.Count > 0;
                anzeigen?.Invoke();
            });
            var kOk = Knopf("Ok", () => _uebernehmen?.Invoke());
            var kAbbrechen = Knopf("Abbrechen", () => { _abbrechen?.Invoke(); });
            leiste.Resize += (_, _) =>
            {
                var w = (leiste.Width - 4 * 6) / 3;
                kAlle.SetBounds(6, 6, w, 22);
                kInverse.SetBounds(12 + w, 6, w, 22);
                kMarkierte.SetBounds(leiste.Width - 6 - w, 6, w, 22);
                var m = leiste.Width / 2;
                kOk.SetBounds(m - 4 - 73, 34, 73, 22);
                kAbbrechen.SetBounds(m + 4, 34, 75, 22);
            };
            var kontext = new ContextMenuStrip();
            kontext.Items.Add("Alle", null, (_, _) => { AlleSetzen(liste, true); leisteZeigen?.Invoke(); });
            kontext.Items.Add("Keine", null, (_, _) => { AlleSetzen(liste, false); leisteZeigen?.Invoke(); });
            kontext.Items.Add("Inverse", null, (_, _) => { Umkehren(); leisteZeigen?.Invoke(); });
            liste.ContextMenuStrip = kontext;
            liste.Dock = DockStyle.Fill;
            // Suchfeld oben: Tippen filtert die Liste (mitten im Wort, ohne Rücksicht auf Groß-/Kleinschreibung und Umlaute); die
            // Auswahl bleibt dabei erhalten
            suchfeld = new TextBox { Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle, Font = ListenSchrift, PlaceholderText = "Suchen", TabStop = false };
            var panel = new Panel { Size = new Size(breite, hoehe + SuchHoehe), Margin = Padding.Empty, Padding = Padding.Empty };
            panel.Controls.Add(liste);
            panel.Controls.Add(suchfeld);
            panel.Controls.Add(leiste);
            inhalt = panel;
            hoehe += SuchHoehe;
            var listenHoehe = hoehe;
            anzeigen = () =>
            {
                umbau = true;
                liste.BeginUpdate();
                liste.Items.Clear();
                foreach (var en in alle.Where(en => (!nurMarkierte || auswahl.Contains(en))
                                                     && (suchtext.Length == 0 || Aufklappliste.Stelle(en.Kurz, suchtext).Laenge > 0 || Aufklappliste.Stelle(en.Lang, suchtext).Laenge > 0)))
                    liste.Items.Add(en);
                for (var i = 0; i < liste.Items.Count; i++) if (auswahl.Contains((Eintrag)liste.Items[i])) liste.SetSelected(i, true);
                liste.EndUpdate();
                umbau = false;
                if (suchfeld.Text != suchtext) suchfeld.Text = suchtext;
            };
            suchfeld.TextChanged += (_, _) => { if (suchfeld.Text != suchtext) { suchtext = suchfeld.Text; anzeigen(); } };
            suchfeld.KeyDown += (_, e) =>
            {
                if (e.KeyCode is Keys.Down or Keys.Up or Keys.Enter or Keys.Escape or Keys.Tab) { liste.Focus(); Aufklappliste.Taste(liste, e); e.Handled = e.SuppressKeyPress = true; }
            };
            leisteZeigen = () =>
            {
                if (leiste.Visible || _offenesFenster is not { IsDisposed: false } offen || offen.Items.Count == 0) return;
                var w = Math.Max(breite, 3 * 64 + 4 * 6);
                leiste.Visible = true;
                var neu = new Size(w, listenHoehe + LeistenHoehe);
                if (panel.Parent is { } rahmenNeu) rahmenNeu.Size = neu;
                offen.Items[0].Size = neu;
                offen.PerformLayout();
            };
        }
        // Rahmen wie im Vorbild (Bilder 348, 351, 352): 1 Pixel (100, 100, 100) um die ganze Liste
        var rahmen = new Panel { Size = new Size(breite, hoehe), Padding = new Padding(1), BackColor = Color.FromArgb(100, 100, 100), Margin = Padding.Empty };
        inhalt.Dock = DockStyle.Fill;
        rahmen.Controls.Add(inhalt);
        var host = new ToolStripControlHost(rahmen) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
        host.Size = new Size(breite, hoehe);
        // Rahmen wie im Vorbild (Bilder 348, 351, 352): 1 Pixel (100, 100, 100)
        var dd = new ToolStripDropDown { Padding = Padding.Empty, AutoClose = true, DropShadowEnabled = true, Renderer = new ToolStripProfessionalRenderer(new ListenRahmen()) };
        dd.Items.Add(host);
        _offenesFenster = dd;
        var uebernommen = false;
        void Uebernehmen()
        {
            if (uebernommen) return;
            uebernommen = true;
            _uebernehmen = null;
            Offen = null;
            var res = mehrfach ? alle.Where(auswahl.Contains).Select(e => e.Kurz).ToList() : liste.SelectedItems.Cast<Eintrag>().Select(e => e.Kurz).ToList();
            dd.Close();
            fertig(res);
        }
        _uebernehmen = Uebernehmen;
        _offeneZelle = (zeile, spalte);
        g.InvalidateCell(spalte, zeile);
        dd.Closed += (_, _) =>
        {
            if (_offeneZelle == (zeile, spalte)) _offeneZelle = null;
            if (!g.IsDisposed && zeile < g.Rows.Count && spalte < g.Columns.Count) g.InvalidateCell(spalte, zeile);
        };
        _leisteZeigen = leisteZeigen;
        _abbrechen = () => { uebernommen = true; dd.Close(); };
        Offen = liste;
        dd.Closed += (_, _) => { if (ReferenceEquals(Offen, liste)) { Offen = null; _uebernehmen = null; } };
        // Tastatur wie in jeder Aufklappliste (Aufklappliste): Tippen markiert den besten Treffer (Kurzname, dann Langname),
        // Enter, Tab und Alt+↑ übernehmen, Esc schließt ohne Änderung, ↑/↓ und Bild auf/ab blättern
        var letzteTaste = DateTime.MinValue;
        Eintrag? tippTreffer = null;
        var tippTrefferVorher = false;
        void Tippen(char zeichen)
        {
            // Mehrfachauswahl: das Suchfeld filtert; Einfachauswahl: springt zum besten Treffer (nach einer Pause beginnt die Suche neu)
            if (!mehrfach && DateTime.Now - letzteTaste > Aufklappliste.TippPause) suchtext = "";
            letzteTaste = DateTime.Now;
            suchtext = zeichen == '\b' ? suchtext.Length > 0 ? suchtext[..^1] : "" : suchtext + zeichen;
            if (mehrfach)
            {
                // die Liste zeigt nur passende Einträge; der beste Treffer ist (wie in jeder Aufklappliste) gewählt, ein vorher durch
                // Tippen gewählter Treffer wird dabei wieder abgewählt, die übrige Auswahl bleibt
                if (tippTreffer != null && !tippTrefferVorher) auswahl.Remove(tippTreffer);
                tippTreffer = null;
                if (suchtext.Length > 0)
                {
                    var i0 = Aufklappliste.Treffer(alle.Select(x => x.Kurz).ToList(), alle.Select(x => x.Lang).ToList(), suchtext);
                    if (i0 >= 0) { tippTreffer = alle[i0]; tippTrefferVorher = !auswahl.Add(tippTreffer); }
                }
                anzeigen?.Invoke();
                if (tippTreffer != null && liste.Items.IndexOf(tippTreffer) is var k and >= 0) liste.TopIndex = Math.Max(0, k - 3);
                liste.Invalidate();
                return;
            }
            liste.Invalidate();
            if (suchtext.Length == 0) return;
            var sichtbar = liste.Items.Cast<Eintrag>().ToList();
            var i = Aufklappliste.Treffer(sichtbar.Select(x => x.Kurz).ToList(), sichtbar.Select(x => x.Lang).ToList(), suchtext);
            if (i < 0) return;
            liste.BeginUpdate();
            liste.ClearSelected();
            liste.SetSelected(i, true);
            liste.EndUpdate();
            liste.TopIndex = Math.Max(0, i - 3);
        }
        liste.KeyPress += (_, e) =>
        {
            // Leertaste in der Mehrfachauswahl schaltet den aktuellen Eintrag (siehe KeyDown), sonst ist sie Teil der Suche
            if (mehrfach && e.KeyChar == ' ' && suchtext.Length == 0) { e.Handled = true; return; }
            if (e.KeyChar == '\b' || !char.IsControl(e.KeyChar)) { e.Handled = true; Tippen(e.KeyChar); }
        };
        liste.PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Tab) e.IsInputKey = true; };
        liste.KeyDown += (_, e) =>
        {
            // Fokusrahmen erst bei Bedienung mit der Tastatur (das Vorbild öffnet die Liste ohne Rahmen)
            if (!tastatur) { tastatur = true; liste.Invalidate(); }
            if (e.KeyCode is Keys.Enter or Keys.Tab || e.KeyCode == Keys.Up && e.Alt || e.KeyCode == Keys.F4) { e.Handled = e.SuppressKeyPress = true; Uebernehmen(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; uebernommen = true; dd.Close(); }
            else if (mehrfach && e.KeyCode == Keys.A && e.Control) { e.Handled = e.SuppressKeyPress = true; tippTreffer = null; AlleSetzen(liste, true); leisteZeigen?.Invoke(); }
            else if (mehrfach && e.KeyCode == Keys.Space && !e.Control && liste.Items.Count > 0)
            {
                // Leertaste schaltet den aktuellen Eintrag (wie Strg+Klick), die übrigen bleiben gewählt
                e.Handled = e.SuppressKeyPress = true;
                tippTreffer = null;
                var i = Aufklappliste.AktuellerIndex(liste);
                if (i < 0) i = 0;
                liste.SetSelected(i, !liste.GetSelected(i));
                leisteZeigen?.Invoke();
            }
        };
        liste.MouseDoubleClick += (_, _) => Uebernehmen();
        // Einfachauswahl: ein Klick genügt; Mehrfachauswahl: ohne Strg/Umschalt ebenfalls sofort übernehmen
        liste.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (!mehrfach || (Control.ModifierKeys & (Keys.Control | Keys.Shift)) == 0) Uebernehmen();
            else leisteZeigen?.Invoke();
        };
        // Schließen durch Klick daneben: Auswahl der Mehrfachliste übernehmen (wie im Vorbild)
        dd.Closed += (_, e) => { if (mehrfach && e.CloseReason == ToolStripDropDownCloseReason.AppClicked) Uebernehmen(); };
        // Vorbild: Liste 2 Pixel rechts der Zellkante, ihr Rahmen liegt auf der unteren Rasterlinie der Zelle
        var r = g.GetCellDisplayRectangle(spalte, zeile, false);
        dd.Show(g, new Point(r.Left + 2, r.Bottom - 1));
        liste.Focus();
        if (liste.SelectedIndices.Count > 1) leisteZeigen?.Invoke();
        if (liste.SelectedIndex >= 0) liste.TopIndex = Math.Max(0, liste.SelectedIndex - 3);
    }

    private const int LeistenHoehe = 62;
    private const int SuchHoehe = 20;
    private static Action? _abbrechen;
    private static Action? _leisteZeigen;

    /// <summary>
    /// Selbsttest: zwei Einträge wählen wie mit Strg+Klick; liefert die Beschriftungen der dann sichtbaren Knopfleiste
    /// (leer, solange sie verborgen ist) und die Breite der Liste vorher/nachher.
    /// </summary>
    internal static (List<string> Knoepfe, int BreiteVorher, int BreiteNachher) SelbsttestMehrfach()
    {
        if (Offen is not { } l || l.Items.Count < 2) return (new(), 0, 0);
        Control aussen = l;
        while (aussen.Parent is { } p && p is not ToolStripDropDown) aussen = p;
        var vorher = aussen.Width;
        l.SetSelected(0, true);
        l.SetSelected(1, true);
        _leisteZeigen?.Invoke();
        var leiste = l.Parent?.Controls.OfType<Panel>().FirstOrDefault(p => p.Visible);
        return (leiste?.Controls.OfType<Button>().Select(b => b.Text).ToList() ?? new(), vorher, aussen.Width);
    }
    private static ToolStripDropDown? _offenesFenster;

    /// <summary>Selbsttest: geöffnete Liste ohne Übernahme schließen.</summary>
    internal static void SelbsttestSchliessen()
    {
        _uebernehmen = null;
        Offen = null;
        if (_offenesFenster is { IsDisposed: false } d) d.Close(ToolStripDropDownCloseReason.CloseCalled);
        _offenesFenster = null;
    }
    private static Action? _uebernehmen;

    /// <summary>Geöffnete Auswahlliste (Selbsttest), null wenn keine offen ist.</summary>
    internal static ListBox? Offen { get; private set; }

    /// <summary>Selbsttest: in der offenen Liste alle bzw. keine Einträge wählen und übernehmen.</summary>
    internal static bool SelbsttestAlleUebernehmen(bool alle)
    {
        if (Offen is not { } l || _uebernehmen is not { } u) return false;
        AlleSetzen(l, alle);
        u();
        return true;
    }

    private static void AlleSetzen(ListBox liste, bool an)
    {
        liste.BeginUpdate();
        for (var i = 0; i < liste.Items.Count; i++) liste.SetSelected(i, an);
        liste.EndUpdate();
    }

    /// <summary>
    /// Aufklappknopf rechts in der aktuellen Zelle wie im Vorbild (Bild 350 vermessen): 17 Pixel breit, 1 Pixel unter und über den
    /// Rasterlinien, fast weiß mit hellgrauem Rand (unten etwas dunkler), darin ein dünner grauer Winkel 8 × 4 Pixel.
    /// </summary>
    public static void PfeilZeichnen(DataGridViewCellPaintingEventArgs e)
    {
        if (e.Graphics is null) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All);
        var b = e.CellBounds;
        if (_offeneZelle is { } oz && oz.Zeile == e.RowIndex && oz.Spalte == e.ColumnIndex && Offen != null)
        {
            OffenZeichnen(e.Graphics, b);
            e.Handled = true;
            return;
        }
        var r = new Rectangle(b.Right - 19, b.Top + 1, 17, b.Height - 3);
        var g = e.Graphics;
        using (var f = new SolidBrush(Color.FromArgb(253, 253, 253))) g.FillRectangle(f, r);
        using (var rand = new Pen(Color.FromArgb(210, 210, 210)))
        {
            g.DrawLine(rand, r.Left + 1, r.Top, r.Right - 2, r.Top);
            g.DrawLine(rand, r.Left, r.Top + 1, r.Left, r.Bottom - 2);
            g.DrawLine(rand, r.Right - 1, r.Top + 1, r.Right - 1, r.Bottom - 2);
        }
        using (var unten = new Pen(Color.FromArgb(188, 188, 188))) g.DrawLine(unten, r.Left + 1, r.Bottom - 1, r.Right - 2, r.Bottom - 1);
        using var dunkel = new SolidBrush(Color.FromArgb(110, 110, 110));
        using var weich = new SolidBrush(Color.FromArgb(204, 204, 204));
        var x0 = r.Left + 4;
        var y0 = r.Top + (r.Height - 4) / 2;
        for (var k = 0; k < 4; k++)
        {
            g.FillRectangle(dunkel, x0 + k, y0 + k, 1, 1);
            g.FillRectangle(dunkel, x0 + 7 - k, y0 + k, 1, 1);
            if (k < 3) { g.FillRectangle(weich, x0 + k + 1, y0 + k, 1, 1); g.FillRectangle(weich, x0 + 6 - k, y0 + k, 1, 1); }
        }
        e.Handled = true;
    }

    /// <summary>Zelle, unter der die Liste gerade offen ist (Zeile, Spalte).</summary>
    private static (int Zeile, int Spalte)? _offeneZelle;

    /// <summary>
    /// Zelle mit offener Liste wie im Vorbild (Bild 351 pixelweise): vertieftes Eingabefeld über die Zelle, rechts der gedrückte
    /// Aufklappknopf (24 Pixel, Fläche 145/205/181, Rand 175/208/195) mit schwarzem Dreieck 8 × 4 Pixel.
    /// </summary>
    private static void OffenZeichnen(Graphics g, Rectangle b)
    {
        int l = b.Left, t = b.Top, r = b.Right, u = b.Bottom - 1;
        void Linie(Color c, int x0, int y0, int x1, int y1) { using var p = new Pen(c); g.DrawLine(p, x0, y0, x1, y1); }
        g.FillRectangle(Brushes.White, l, t, r - l - 1, u - t);
        Linie(Color.FromArgb(160, 160, 160), l, t, r - 3, t);
        Linie(Color.FromArgb(160, 160, 160), l, t, l, u - 1);
        Linie(Color.White, r - 2, t, r - 2, u - 1);
        Linie(Color.FromArgb(105, 105, 105), l + 1, t + 1, r - 4, t + 1);
        Linie(Color.FromArgb(105, 105, 105), l + 1, t + 1, l + 1, u - 1);
        Linie(Color.FromArgb(227, 227, 227), r - 3, t + 1, r - 3, u - 1);
        // Eingabemarke im leeren Feld wie im Vorbild (Bild 351): 1 Pixel breit, 7 Pixel hoch, weich auslaufend
        int[] marke = { 237, 166, 103, 74, 79, 135, 229 };
        for (var i = 0; i < marke.Length; i++)
            using (var m = new SolidBrush(Color.FromArgb(marke[i], marke[i], marke[i]))) g.FillRectangle(m, l + 3, t + 3 + i, 1, 1);
        var knopf = Rectangle.FromLTRB(r - 27, t + 2, r - 3, u);
        using (var f = new SolidBrush(Color.FromArgb(145, 205, 181))) g.FillRectangle(f, knopf);
        using (var p = new Pen(Color.FromArgb(175, 208, 195))) g.DrawRectangle(p, knopf.X, knopf.Y, knopf.Width - 1, knopf.Height - 1);
        var ox = r - 18;
        var oy = knopf.Y + (knopf.Height - 4) / 2;
        for (var i = 0; i < 4; i++) g.FillRectangle(Brushes.Black, ox + i, oy + i, 8 - 2 * i, 1);
    }

    /// <summary>
    /// Zellen mit Aufklappliste an einer Tabelle anmelden (für alle Tabellen gleich): die aktuelle Zelle zeigt den Aufklappknopf,
    /// Klick auf den Knopf, Alt+↓ und F4 öffnen die Liste, auf Wunsch auch ein Doppelklick. <paramref name="hatListe"/> entscheidet
    /// je Zelle, ob sie eine Liste hat (schreibgeschützte Zellen nie); <paramref name="zeigen"/> öffnet sie (Zeile, Spalte).
    /// </summary>
    public static void Anbinden(DataGridView g, Func<DataGridViewCell, bool> hatListe, Action<int, int> zeigen, bool doppelklick = true)
    {
        bool Hat(int zeile, int spalte) => zeile >= 0 && spalte >= 0 && zeile < g.RowCount && spalte < g.ColumnCount && g[spalte, zeile] is { ReadOnly: false } z && hatListe(z);
        g.CellPainting += (_, e) =>
        {
            if (e.Handled || g.CurrentCell is not { } c || c.RowIndex != e.RowIndex || c.ColumnIndex != e.ColumnIndex || g.IsCurrentCellInEditMode) return;
            if (Hat(e.RowIndex, e.ColumnIndex)) PfeilZeichnen(e);
        };
        g.CellMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && Hat(e.RowIndex, e.ColumnIndex) && AufPfeil(g, e)) zeigen(e.RowIndex, e.ColumnIndex);
        };
        if (doppelklick) g.CellDoubleClick += (_, e) => { if (Hat(e.RowIndex, e.ColumnIndex)) zeigen(e.RowIndex, e.ColumnIndex); };
        g.KeyDown += (_, e) =>
        {
            if (e.Handled || g.IsCurrentCellInEditMode || g.CurrentCell is not { } c || !(e.KeyCode == Keys.F4 || e.Alt && e.KeyCode == Keys.Down)) return;
            if (!Hat(c.RowIndex, c.ColumnIndex)) return;
            e.Handled = e.SuppressKeyPress = true;
            zeigen(c.RowIndex, c.ColumnIndex);
        };
        Angebunden.AddOrUpdate(g, new object());
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, object> Angebunden = new();

    /// <summary>Hat die Tabelle Zellen mit Aufklappliste über <see cref="Anbinden"/> (Selbsttest)?</summary>
    public static bool IstAngebunden(DataGridView g) => Angebunden.TryGetValue(g, out _);

    /// <summary>Liegt der Mauspunkt (Zellkoordinaten) auf dem Aufklappdreieck?</summary>
    public static bool AufPfeil(DataGridView g, DataGridViewCellMouseEventArgs e) => e.X >= g.Columns[e.ColumnIndex].Width - 19;

    private sealed class ListenRahmen : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(100, 100, 100);
        public override Color ToolStripDropDownBackground => Color.White;
    }
}
