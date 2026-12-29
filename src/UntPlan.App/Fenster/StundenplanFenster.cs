using UntPlan.App.Dialoge;
using UntPlan.App.Steuerelemente;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Planung;
using UntPlan.Core.Vertretungsplanung;

namespace UntPlan.App.Fenster;

/// <summary>
/// Stundenplanfenster: Detailbereich (oben), Stundenplan (Mitte), Stundenlupe (unten), nicht verplante Stunden (rechts).
/// Manuelles Planen per Drag &amp; Drop, Tauschen, Fixieren, Raum zuordnen, Tauschvorschläge, Stundenplan-Synchronisation.
/// </summary>
public sealed partial class StundenplanFenster : MdiFenster, IDruckbar
{
    private ElementTyp _typ;
    private int _id;
    private readonly bool _gross;
    private readonly PlanAnsicht _plan = new() { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel _pool = new() { Dock = DockStyle.Right, Width = 150, AutoScroll = true, BackColor = Color.FromArgb(244, 246, 250), AllowDrop = true, Padding = new Padding(4) };
    private readonly DataGridView _lupe = new() { Dock = DockStyle.Fill };
    /// <summary>Bereich der Stundenplanlupe unter dem Plan (im Vertretungsmodus mit Teilerleiste und vertieftem Rahmen wie im Vorbild).</summary>
    private readonly Panel _lupeRahmen = new() { Dock = DockStyle.Bottom, Height = 74 };
    private readonly Label _detail = new() { Dock = DockStyle.Top, Height = 54, Padding = new Padding(6, 3, 0, 0), BackColor = Color.FromArgb(248, 249, 252) };
    /// <summary>Informationsteil wie im Vorbild: Gruppe „DatumsBereich“ mit Zeitraum und Schulwochen.</summary>
    private readonly GroupBox _datumsBereich = new() { Text = "DatumsBereich", Left = 190, Top = 0, Width = 190, Height = 50 };
    private readonly Label _datumsText = new() { Left = 6, Top = 16, Width = 178, Height = 30 };
    private readonly TabControl _reiter = new() { Dock = DockStyle.Top, Height = 22, Visible = false };
    private readonly ToolStripComboBox _auswahl = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 100 };
    private readonly ToolStripButton _alleElemente;
    private readonly ToolStripButton _sync;
    private readonly ToolStripButton _wochenansicht;
    private readonly ToolStripButton _kleinKnopf;
    private readonly ToolStripButton _lupeKnopf;
    private readonly ToolStripButton _farbenKnopf;
    private readonly ToolStripButton _artKnopf;
    private readonly ToolStripButton _ansichtKnopf;
    // Vorlage: Datum immer als TT.MM.JJJJ (unabhängig von der Windows-Region) mit Pfeil „˅“, so breit wie das Datum (wie Von-Bis der Listen)
    private readonly DateTimePicker _datum = new()
    {
        Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy",
        Width = TextRenderer.MeasureText("25.11.2026", Ui.Schrift).Width + SystemInformation.VerticalScrollBarWidth + 6,
    };
    private readonly ToolStrip _leiste;
    /// <summary>Zweite Zeile wie im Vorbild: Zeitbereich (▼), Datum mit Hoch/Runter und Ende der Woche („- 16.10.2026“).</summary>
    private readonly Panel _zeitZeile = new() { Dock = DockStyle.Top, Height = 27 };
    private readonly ToolStrip _zeitLeiste;
    private readonly ToolStripLabel _bisText = new() { Margin = new Padding(2, 1, 0, 2) };
    /// <summary>Fußzeile mit der Formatauswahl unten rechts (wie im Vorbild „Rau1A - Raumplan …“).</summary>
    private readonly Fussleiste _fuss = new();
    /// <summary>Fläche des Vorbild-Stundenplanmodus um den Plan (Zeitzeile, Fuß, Ablage), gemessen in den Handbuch-Bildern: 227,233,240.</summary>
    internal static readonly Color PlanFlaeche = Color.FromArgb(227, 233, 240);
    private readonly ToolStripDropDownButton _typKnopf = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Planart: Klasse, Lehrer oder Raum" };
    private readonly PlanRahmen _planRahmen = new() { Dock = DockStyle.Fill };
    private bool _laden;
    private bool _klein;
    private Action? _planGroesse;
    /// <summary>Werkzeugleisten-Einträge, die auch im kleinen Stundenplan sichtbar bleiben.</summary>
    private readonly List<ToolStripItem> _kleinSichtbar = new();
    /// <summary>Ursprüngliche Darstellung der Leistenknöpfe (im Überlauf mit Text).</summary>
    private readonly Dictionary<ToolStripItem, ToolStripItemDisplayStyle> _darstellung = new();

    public static StundenplanFenster Neu(ElementTyp typ, int? id, bool gross, bool klein = false)
    {
        var f = new StundenplanFenster(typ, id ?? Stammdaten.Sortiert(AppZustand.D, typ).FirstOrDefault()?.Id ?? 0, gross, klein);
        f.Show();
        return f;
    }

    public static StundenplanFenster? AktivesOderNeu() =>
        AppZustand.Haupt.ActiveMdiChild as StundenplanFenster ?? AppZustand.Haupt.MdiChildren.OfType<StundenplanFenster>().FirstOrDefault() ?? Neu(ElementTyp.Klasse, null, false);

    /// <summary>Selbsttest: Elementauswahl (Werkzeugleiste) und Formatauswahl (Fußzeile).</summary>
    internal ComboBox SelbsttestAuswahl => _auswahl.ComboBox;
    internal ComboBox SelbsttestFormat => _format;

    /// <summary>Kleiner Stundenplan (schmale Zellen nur mit Fachkürzel, Pausenzeilen), z. B. mehrere nebeneinander in der Vertretungsplanung.</summary>
    public bool Klein => _klein;
    public ElementTyp Typ => _typ;
    public int ElementId => _id;
    /// <summary>Gezeichneter Plan (für Selbsttest und Synchronisation).</summary>
    internal PlanAnsicht Plan => _plan;
    /// <summary>Selbsttest: Der Plan ist höher als der sichtbare Bereich und kann gescrollt werden (Rollbalken statt Quetschen).</summary>
    internal bool PlanScrollbar => _planRahmen.AutoScroll && _plan.Height > _planRahmen.ClientSize.Height;
    /// <summary>Selbsttest: Plan mit dem Mausrad nach unten scrollen.</summary>
    internal void SelbsttestScrollen(int y) { _planRahmen.AutoScrollPosition = new Point(0, y); _planRahmen.Einrasten(); }
    internal void SelbsttestScrollen(int x, int y) { _planRahmen.AutoScrollPosition = new Point(x, y); _planRahmen.Einrasten(); _planRahmen.Update(); }
    /// <summary>Selbsttest: sichtbarer Planbereich auf dem Bildschirm und Höhe des stehenden Tageskopfs.</summary>
    internal (Rectangle Bereich, int KopfHoehe) SelbsttestPlanBereich => (_planRahmen.RectangleToScreen(_planRahmen.ClientRectangle), _plan.FixHoehe);
    /// <summary>Selbsttest: Scrollposition des Plans und ob sie auf einer Zeilen- bzw. Tagesgrenze liegt.</summary>
    internal (Point Position, bool Eingerastet) SelbsttestScrollStand => (new Point(-_planRahmen.AutoScrollPosition.X, -_planRahmen.AutoScrollPosition.Y), _planRahmen.Eingerastet);

    /// <summary>Abstand des Planrahmens zum Fensterrahmen im Vertretungsmodus (Vorbild 9 px bei 1 px Fensterrahmen, hier 3 px Rahmen).</summary>
    private const int Einzug = 9;

    /// <summary>
    /// Breite des kleinen Plans samt Fensterrahmen, Einzug und 3D-Rahmen, sodass die festen Zellen genau hineinpassen
    /// (bei 5 Tagen 247 + 2·(3 + 7 + 2) = 271 Pixel).
    /// </summary>
    private int KleineBreite() => _plan.BenoetigteBreite + LupeRand + 2 * (1 + Einzug + 2);

    /// <summary>Vorbild (Bild 308, Plan „Bon“): rechts neben dem Plan bleiben im Rahmen 16 Pixel frei (Platz für den Rollbalken).</summary>
    private const int LupeRand = 17;

    /// <summary>Höhe des Lupenbereichs: Vorbild klein (Bild 341) 3 Pixel Teiler, 2 Pixel Rahmen, Lupe mit Rollbalken (zusammen 124 Pixel).</summary>
    private int LupeHoehe => _klein ? (AppZustand.Vertretungsmodus ? 124 : 80) : 74;

    /// <summary>
    /// Vertiefter Rahmen wie im Vorbild um Plan und Lupe: außen oben/links (160,160,160), innen (240,240,240), unten/rechts innen
    /// (240,240,240) und außen weiß (nicht der Windows-Rahmen mit dunkelgrauer Innenkante).
    /// </summary>
    internal static void VorbildRahmen(Graphics g, Rectangle r, bool unten = true)
    {
        using var dunkel = new Pen(Color.FromArgb(160, 160, 160));
        using var hell = new Pen(Color.FromArgb(240, 240, 240));
        using var weiss = new Pen(Color.White);
        g.DrawLine(dunkel, r.Left, r.Top, r.Right - 1, r.Top);
        g.DrawLine(dunkel, r.Left, r.Top, r.Left, r.Bottom - 1);
        g.DrawLine(hell, r.Left + 1, r.Top + 1, r.Right - 2, r.Top + 1);
        g.DrawLine(hell, r.Left + 1, r.Top + 1, r.Left + 1, r.Bottom - 2);
        g.DrawLine(hell, r.Right - 2, r.Top + 1, r.Right - 2, r.Bottom - 2);
        g.DrawLine(weiss, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1);
        if (!unten) return;
        g.DrawLine(hell, r.Left + 1, r.Bottom - 2, r.Right - 2, r.Bottom - 2);
        g.DrawLine(weiss, r.Left, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
    }

    public StundenplanFenster(ElementTyp typ, int id, bool gross, bool klein = false)
    {
        _typ = typ;
        _id = id;
        _gross = gross;
        _klein = klein;
        HilfeThema = "Stundenpläne";
        Size = klein ? new Size(196, 330) : gross ? new Size(820, 640) : new Size(560, 520);
        Positionieren();

        var ts = Werkzeugleiste();
        _leiste = ts;
        ts.Items.Add(_auswahl);
        _kleinSichtbar.Add(_auswahl);
        _auswahl.SelectedIndexChanged += (_, _) =>
        {
            if (_laden || _auswahl.SelectedItem is not Eintrag e) return;
            _id = e.E.Id;
            Neuaufbau();
            // Fensterverknüpfung: andere Fenster (Stammdaten, Unterricht, Zeitwünsche, Pläne desselben Typs) folgen
            if (Verknuepft) AppZustand.Waehlen(_typ, _id, this);
        };
        // Elementauswahl wie im Vorbild (Bild 312, gemessen): klassisches Auswahlfeld mit vertieftem Rahmen und eigenem Knopf,
        // Schrift Microsoft Sans Serif 8,25 – nicht das flache, höhere Windows-11-Feld
        _auswahl.Font = Ui.DialogSchrift;
        _auswahl.FlatStyle = FlatStyle.Standard;
        Ui.KlassischeDarstellung(_auswahl.ComboBox);
        // Vorbild (Bild 312, gemessen): Elementauswahl 18 Pixel hoch, Werkzeugleiste 25 Pixel
        Steuerelemente.ListenSuche.FeldHoehe(_auswahl.ComboBox, 18);
        // Mausrad über der geschlossenen Elementauswahl blättert wie im Vorbild zum vorherigen/nächsten Element (je Rastung ein Plan)
        Steuerelemente.ListenSuche.MausradBlaettern(_auswahl.ComboBox, Blaettern);
        // Hoch/Runter neben der Elementauswahl und Planart-Symbol mit Auswahl (Klasse, Lehrer, Raum) wie im Vorbild
        var dreh = new Steuerelemente.Drehknopf("Nächstes / vorheriges Element");
        dreh.Gedreht += r => Blaettern(r);
        ts.Items.Add(new ToolStripControlHost(dreh) { Margin = new Padding(1, 1, 1, 0), AutoSize = false, Size = dreh.Size });
        _kleinSichtbar.Add(ts.Items[^1]);
        foreach (var (t, name, symbol) in new[] { (ElementTyp.Klasse, "Klasse", "klassen"), (ElementTyp.Lehrer, "Lehrer", "lehrer"), (ElementTyp.Raum, "Raum", "raeume"), (ElementTyp.Fach, "Fach", "faecher") })
            _typKnopf.DropDownItems.Add(name, Symbole.Get(symbol, 16), (_, _) => TypSetzen(t));
        // Vorbild (Bild 312): Symbol 9 Pixel nach dem Hoch/Runter-Knopf, Pfeil 20 Pixel nach dem Symbolanfang
        _typKnopf.AutoSize = false;
        _typKnopf.Size = new Size(34, 22);
        _typKnopf.Margin = new Padding(3, 1, 0, 2);
        ts.Items.Add(_typKnopf);
        _kleinSichtbar.Add(_typKnopf);
        // blaue Durchschaltknöpfe im Fenstertitel
        Titelleiste.Durchschalten = Blaettern;
        // Fensterverknüpfung (Vorbild-Kettensymbol): Plan folgt dem gewählten Element bzw. der gewählten Stunde anderer Fenster
        Verknuepft = AppZustand.Einstellungen.StundenplanSynchronisieren;
        // eigener Befehl: im kleinen Plan (wie im Vorbild ohne Kette) im Überlauf » der Leiste
        _sync = Verknuepfung.Knopf(Verknuepft, v => Verknuepft = v);
        _sync.Text = "Fenster verknüpfen";
        ts.Items.Add(_sync);
        // Vorbild (Bild 312): Trennstrich nach der Planart
        ts.Items.Add(new ToolStripSeparator());
        _kleinSichtbar.Add(ts.Items[^1]);
        // Vorbild-Symbolleiste: Normalform anzeigen | Raum zuordnen / löschen, Unterr.-Std. fixieren (F7), Tauschvorschläge,
        // Änderungen rückgängig | Unterrichts-Farben anzeigen, Art fixieren, Ansicht fixiert | Seitenlayout, Einstellungen |
        // Alle Elemente im Unterricht; danach die eigenen Schaltflächen (klein, Lupe, Entplanen, Druck, HTML, Woche)
        ts.Items.Add(Knopf("Normalform anzeigen", "normalform", NormalformAnzeigen));
        _kleinSichtbar.Add(ts.Items[^1]);
        ts.Items.Add(new ToolStripSeparator());
        _kleinSichtbar.Add(ts.Items[^1]);
        ts.Items.Add(Knopf("Raum zuordnen / löschen", "raumzuordnen", RaumZuordnen));
        _kleinSichtbar.Add(ts.Items[^1]);
        ts.Items.Add(Knopf("Unterr.-Std. fixieren (F7)", "fixieren", Fixieren));
        _kleinSichtbar.Add(ts.Items[^1]);
        ts.Items.Add(Knopf("Tauschvorschläge", "tausch", TauschvorschlaegeZeigen));
        ts.Items.Add(Knopf("Änderungen rückgängig", "rueckgaengig", AenderungenRueckgaengig));
        _kleinSichtbar.Add(ts.Items[^1]);
        ts.Items.Add(new ToolStripSeparator());
        _kleinSichtbar.Add(ts.Items[^1]);
        _farbenKnopf = new ToolStripButton(Symbole.Get("farbe")) { ToolTipText = "Unterrichts-Farben anzeigen", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image };
        _farbenKnopf.Click += (_, _) => FarbenUmschalten(_farbenKnopf.Checked);
        ts.Items.Add(_farbenKnopf);
        _artKnopf = new ToolStripButton(Symbole.Get("fixieren")) { ToolTipText = "Art fixieren", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image };
        _artKnopf.Click += (_, _) => ArtFixierenSetzen(_artKnopf.Checked);
        ts.Items.Add(_artKnopf);
        _ansichtKnopf = new ToolStripButton(Symbole.Get("schloss")) { ToolTipText = "Ansicht fixiert", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image };
        _ansichtKnopf.Click += (_, _) => AnsichtFixierenSetzen(_ansichtKnopf.Checked);
        ts.Items.Add(_ansichtKnopf);
        // kleiner Plan wie im Vorbild (Bilder 308, 312, 340 bis 344): Normalform | Raum, Fixieren, Rückgängig | Farben, Art, Ansicht,
        // so viele wie in die Fensterbreite passen; alles Weitere im Überlauf »
        _kleinSichtbar.AddRange(new ToolStripItem[] { _farbenKnopf, _artKnopf, _ansichtKnopf });
        ts.Items.Add(new ToolStripSeparator());
        var seitenlayout = new ToolStripSplitButton(Symbole.Get("vorschau")) { ToolTipText = "Seitenlayout\nEinstellungen für den Druck der aktuellen Ansicht.", DisplayStyle = ToolStripItemDisplayStyle.Image };
        seitenlayout.ButtonClick += (_, _) => Seitenlayout();
        seitenlayout.DropDownItems.Add("Seitenansicht", Symbole.Get("vorschau", 16), (_, _) => Drucken(true));
        seitenlayout.DropDownItems.Add("Seitenlayout", Symbole.Get("einstellungen", 16), (_, _) => Seitenlayout());
        ts.Items.Add(seitenlayout);
        ts.Items.Add(Knopf("Einstellungen", "einstellungen", Einstellungen));
        ts.Items.Add(new ToolStripSeparator());
        _format.SelectedIndexChanged += (_, _) => FormatAuswahlGeaendert();
        _alleElemente = new ToolStripButton(Symbole.Get("uebersicht")) { ToolTipText = "Alle Elemente im Unterricht", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image };
        _alleElemente.CheckedChanged += (_, _) => { _reiter.Visible = _alleElemente.Checked; ReiterAufbauen(); };
        ts.Items.Add(_alleElemente);
        ts.Items.Add(new ToolStripSeparator());
        _kleinKnopf = new ToolStripButton("klein") { CheckOnClick = true, Checked = klein, DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Kleiner Stundenplan (nur Fachkürzel, Pausenzeilen), z. B. für mehrere Pläne nebeneinander in der Vertretungsplanung" };
        _kleinKnopf.CheckedChanged += (_, _) => { if (!_laden) KleinSetzen(_kleinKnopf.Checked); };
        ts.Items.Add(_kleinKnopf);
        _lupeKnopf = new ToolStripButton("Lupe") { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Stundenplanlupe unter dem Plan ein-/ausblenden" };
        _lupeKnopf.CheckedChanged += (_, _) => { if (!_laden) LupeUmschalten(_lupeKnopf.Checked); };
        ts.Items.Add(_lupeKnopf);
        ts.Items.Add(Knopf("Stunde entplanen", "loeschen", Entplanen));
        ts.Items.Add(new ToolStripSeparator());
        ts.Items.Add(Knopf("Drucken", "drucken", () => Drucken(false)));
        ts.Items.Add(Knopf("Seitenansicht", "vorschau", () => Drucken(true)));
        ts.Items.Add(Knopf("HTML-Ausgabe", "html", HtmlAusgabe));
        ts.Items.Add(new ToolStripSeparator());
        _wochenansicht = new ToolStripButton("Woche", Symbole.Get("kalender")) { ToolTipText = "Wochenansicht mit Vertretungen", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText };
        _wochenansicht.CheckedChanged += (_, _) => WocheSetzen();
        ts.Items.Add(_wochenansicht);
        ts.Items.Add(MehrMenueAufbauen(ts));

        // zweite Zeile: Zeitbereich, Datum, Hoch/Runter, Ende der Woche
        _zeitLeiste = Werkzeugleiste();
        _zeitLeiste.Dock = DockStyle.Fill;
        _zeitLeiste.CanOverflow = false;
        var zeitbereich = new ToolStripDropDownButton { DisplayStyle = ToolStripItemDisplayStyle.None, ShowDropDownArrow = true, ToolTipText = "Zeitbereich: Tag, Woche oder Periode", AutoSize = false, Size = new Size(19, 19), Margin = new Padding(5, 0, 11, 6) };
        zeitbereich.DropDownItems.Add("…");
        // Vorlage: weißes Kästchen 19 × 19 Pixel mit grauem Rand (171,171,171) und schwarzem Dreieck (8 Pixel breit, 4 hoch)
        zeitbereich.Paint += (_, e) =>
        {
            var gr = e.Graphics;
            using (var b = new SolidBrush(zeitbereich.Selected || zeitbereich.Pressed ? Ui.Hover : Color.White)) gr.FillRectangle(b, 0, 0, 19, 19);
            using (var p = new Pen(Color.FromArgb(171, 171, 171))) gr.DrawRectangle(p, 0, 0, 18, 18);
            for (var i = 0; i < 4; i++) gr.FillRectangle(Brushes.Black, 5 + i, 7 + i, 8 - 2 * i, 1);
        };
        zeitbereich.DropDownOpening += (_, _) =>
        {
            var m = ZeitbereichMenue();
            var eintraege = m.DropDownItems.Cast<ToolStripItem>().ToArray();
            zeitbereich.DropDownItems.Clear();
            zeitbereich.DropDownItems.AddRange(eintraege);
        };
        _zeitLeiste.Items.Add(zeitbereich);
        _zeitLeiste.Items.Add(new ToolStripControlHost(_datum) { Margin = new Padding(0, 1, 2, 1) });
        var datumDreh = new Steuerelemente.Drehknopf("Nächster / vorheriger Zeitraum");
        datumDreh.Gedreht += r => { if (_plan.Woche.HasValue && _nurTag) TagBlaettern(r); else WocheBlaettern(7 * r); };
        _zeitLeiste.Items.Add(new ToolStripControlHost(datumDreh) { AutoSize = false, Size = datumDreh.Size, Margin = new Padding(0, 1, 2, 0) });
        _zeitLeiste.Items.Add(_bisText);
        // Vorbild: Kalendersymbol rechts in der Zeitzeile mit „Zeitbereich: Woche“ / „Zeitbereich: Periode“
        var kalender = new ToolStripDropDownButton(Symbole.Get("kalender")) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Zeitbereich", Margin = new Padding(16, 1, 2, 2) };
        kalender.DropDownItems.Add("…");
        kalender.DropDownOpening += (_, _) =>
        {
            var eintraege = ZeitbereichMenue().DropDownItems.Cast<ToolStripItem>().ToArray();
            kalender.DropDownItems.Clear();
            kalender.DropDownItems.AddRange(eintraege);
        };
        _zeitLeiste.Items.Add(kalender);
        _zeitZeile.Controls.Add(_zeitLeiste);
        _datum.Value = AppZustand.Datum.ToDateTime(TimeOnly.MinValue);
        // Einstellungen | Diverses | Stundenplan, „Datumssynchronisation“: aus = Datumswechsel gilt nur für diesen Stundenplan
        _datum.ValueChanged += (_, _) => { if (!_laden) { if (AppZustand.Einstellungen.Datumssynchronisation || AppZustand.Vertretungsmodus) AppZustand.DatumSetzen(DateOnly.FromDateTime(_datum.Value)); WocheSetzen(); } };

        // Fußzeile: Formatauswahl unten rechts mit Abstand zum Fensterrand, Größengriff frei (wie im Vorbild „Kla1 - Klasse 1“)
        _fuss.Rechts = _format;
        _format.DrawMode = DrawMode.OwnerDrawFixed;
        _format.ItemHeight = 18;
        _format.DrawItem += FormatEintragZeichnen;
        // das Mausrad blättert nur durch die Formate, nie in Trenner oder Befehle („Neues Format…“)
        Steuerelemente.ListenSuche.NurWerte(_format, o => o is string);
        _format.DropDown += (_, _) => _format.DropDownWidth = Math.Max(_format.Width, FormatListenbreite());

        _letztePeriode = D.AktivePeriodeId;
        _plan.Format = FormatHolen();
        FormateFuellen();
        _plan.AuswahlGeaendert += AuswahlGeaendert;
        FormClosed += (_, _) => _poolTipps.Dispose();
        _plan.LeereZelleGewaehlt += LeereZelleGewaehlt;
        _plan.Abgelegt += Abgelegt;
        _plan.Doppelklick += p => { var u = Ix.Unterrichte.GetValueOrDefault(p.UnterrichtId); if (u != null) UnterrichtFenster.Zeigen(_typ is ElementTyp.Raum ? ElementTyp.Unterricht : _typ, _typ is ElementTyp.Raum ? null : _id); };
        _plan.Kontext += Kontextmenue;
        _plan.TagesKontext += TagesKontextmenue;
        _plan.TagesDoppelklick += (datum, e) => EntfallDirektAufheben(datum, e);
        _plan.TagesAuswahlGeaendert += (datum, e) =>
        {
            TagesLupe(e);
            if (e?.Vertretung is { } v) AppZustand.VertretungWaehlen(v);
            else if (e?.Unterricht is { } u)
            {
                // regulärer Unterricht im tagesaktuellen Plan: die anderen Pläne zeigen Klasse, Lehrkraft und Raum dieser Stunde
                var tag = Kalender.TagIndex(D, datum);
                var p = D.Stundenplan.FirstOrDefault(x => x.UnterrichtId == u.Id && x.Tag == tag && x.Stunde == e.Stunde) ?? new Planstunde { UnterrichtId = u.Id, Tag = tag, Stunde = e.Stunde };
                AppZustand.StundeWaehlen(u, p, this, e.KlassenIds, e.LehrerIds, e.RaumIds, datum);
            }
        };

        _datumsBereich.Controls.Add(_datumsText);
        _detail.Controls.Add(_datumsBereich);
        Ui.RasterGestalten(_lupe, false);
        _lupe.ColumnHeaderMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) LupeKopfMenue(_lupe.PointToClient(Cursor.Position)); };
        _lupe.RowHeadersVisible = false;
        Ui.BreitenWieOriginal(_lupe);
        LupeSpalten(false);

        _pool.DragEnter += (_, e) => e.Effect = (e.Data?.GetData(DataFormats.Text) as string) is string x && (x.StartsWith("plan:") || (_plan.Tagesmodus && x.StartsWith("tag:"))) ? DragDropEffects.Move : DragDropEffects.None;
        _pool.DragDrop += (_, e) =>
        {
            // Vertretungsmodus: Stunde neben den Stundenplan legen = Vormerkung (später, auch in einer anderen Woche, wieder einplanen)
            if (_plan.Tagesmodus && e.Data?.GetData(DataFormats.Text) is string tx && tx.StartsWith("tag:"))
            {
                var t = tx.Split(':');
                var datum = DateOnly.ParseExact(t[1], "yyyyMMdd");
                var st = int.Parse(t[2]);
                var uid = int.Parse(t[3]);
                int? zeile = int.Parse(t[4]) is var zz && zz >= 0 ? zz : null;
                var laenge = t.Length > 5 && int.TryParse(t[5], out var l5) ? Math.Max(1, l5) : 1;
                Aendern(laenge > 1 ? $"Vormerkung ({laenge} Stunden)" : "Vormerkung", AenderungsArt.Vertretung, d =>
                {
                    for (var i = 0; i < laenge; i++) Tagesverlegung.Vormerken(d, datum, st + i, uid, zeile, VormerkungsQuelle.Stundenplan, AppZustand.Benutzer);
                });
                Neuaufbau(false);
                return;
            }
            if (e.Data?.GetData(DataFormats.Text) is string s && s.StartsWith("plan:") && !RegelplanNurAnzeige)
            {
                StundenEntplanen(PlanAnsicht.PlanDaten(s).Item2);
            }
        };
        // Stunde in die Lupe ziehen = Entfall (tagesaktueller Plan) bzw. Entplanen (Regelplan)
        _lupe.AllowDrop = true;
        _lupe.DragEnter += (_, e) => e.Effect = e.Data?.GetData(DataFormats.Text) is string x && (x.StartsWith("tag:") || x.StartsWith("plan:")) ? DragDropEffects.Move : DragDropEffects.None;
        _lupe.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.Text) is not string x) return;
            if (x.StartsWith("plan:") && RegelplanNurAnzeige) return;
            if (x.StartsWith("plan:")) { StundenEntplanen(PlanAnsicht.PlanDaten(x).Item2); return; }
            var t = x.Split(':');
            var datum = DateOnly.ParseExact(t[1], "yyyyMMdd");
            var stunde = int.Parse(t[2]);
            var uid = int.Parse(t[3]);
            var zeile = int.Parse(t[4]);
            var laenge = t.Length > 5 && int.TryParse(t[5], out var l5) ? Math.Max(1, l5) : 1;
            // verlegte Stunde: erst fragen, ob die Verlegung rückgängig gemacht werden soll (dann kein Entfall)
            if (VerlegungsAbfrage.VorEntfall(datum, stunde, uid, Aendern)) { Neuaufbau(false); return; }
            var seLoeschen = SondereinsatzLoeschenFragen(Enumerable.Range(stunde, laenge).SelectMany(s => Vertretungen.SondereinsaetzeBeiEntfall(D, uid, zeile < 0 ? null : zeile, datum, s)));
            Aendern(laenge > 1 ? $"Entfall ({laenge} Stunden)" : "Entfall", AenderungsArt.Vertretung, d =>
            {
                for (var i = 0; i < laenge; i++) Vertretungen.Entfallen(d, uid, zeile < 0 ? null : zeile, datum, stunde + i, AppZustand.Benutzer, seLoeschen);
            });
            Neuaufbau(false);
        };
        var poolMenue = new ContextMenuStrip();
        poolMenue.Items.Add("Nicht verplante Stunden neu gruppieren", null, (_, _) => PoolAufbauen());
        _pool.ContextMenuStrip = poolMenue;

        _reiter.SelectedIndexChanged += (_, _) =>
        {
            if (_laden || _reiter.SelectedTab?.Tag is not (ElementTyp t, int i)) return;
            _typ = t;
            _id = i;
            _formatName = null;
            _plan.Format = FormatHolen();
            FormateFuellen();
            _planGroesse?.Invoke();
            Neuaufbau(false);
        };

        var mitte = new Panel { Dock = DockStyle.Fill };
        // Plan scrollt senkrecht, wenn die Zellen für alle Werte untereinander höher sein müssen als das Fenster
        var planRahmen = _planRahmen;
        _plan.Dock = DockStyle.None;
        planRahmen.Controls.Add(_plan);
        planRahmen.Plan = _plan;
        void PlanGroesse()
        {
            // Vertretungsmodus wie auf den Vorbild-Bildschirmfotos: Plan in einem vertieften Rahmen (3D, 2 px), links und rechts
            // 9 px vom Fensterrand (hier 7 px plus 2 px breiterer Fensterrahmen), der Plan beginnt direkt am Rahmen
            // Rahmen selbst gezeichnet (siehe VorbildRahmen), 2 Pixel um den Planbereich
            mitte.Padding = AppZustand.Vertretungsmodus ? new Padding(Einzug + 2, 2, Einzug + 2, 2) : Padding.Empty;
            planRahmen.BorderStyle = BorderStyle.None;
            LupeRahmenAnwenden();
            mitte.Invalidate();
            mitte.BackColor = planRahmen.BackColor;
            var rahmen = planRahmen.BorderStyle == BorderStyle.Fixed3D ? 4 : 0;
            var innenB = planRahmen.Width - rahmen;
            var innenH = planRahmen.Height - rahmen;
            if (_klein)
            {
                // kleiner Plan: feste Zellen wie gemessen (Stundenspalte 41, Tage 41, Stunden 25, Pausen 16, Kopf 37) statt Stauchen –
                // passt er nicht in das Fenster, erscheinen Rollbalken; Tageskopf und Stundenspalte bleiben dabei stehen
                planRahmen.AutoScroll = true;
                planRahmen.AutoScrollMinSize = Size.Empty;
                _plan.SetBounds(planRahmen.AutoScrollPosition.X, planRahmen.AutoScrollPosition.Y, _plan.BenoetigteBreite, _plan.BenoetigteHoehe);
                return;
            }
            // normaler Plan: füllt das Fenster, wird aber nie unter die lesbare Mindestgröße gestaucht (dann Rollbalken)
            var noetig = _plan.BenoetigteHoehe;
            var blaettern = noetig > innenH;
            var quer = _plan.MindestBreite > innenB - (blaettern ? SystemInformation.VerticalScrollBarWidth : 0);
            if (!blaettern && quer) blaettern = noetig > innenH - SystemInformation.HorizontalScrollBarHeight;
            if (planRahmen.AutoScroll != (blaettern || quer))
            {
                planRahmen.AutoScroll = blaettern || quer;
                if (!blaettern && !quer) planRahmen.AutoScrollPosition = Point.Empty;
            }
            // entfällt eine Richtung, steht auch ihre Scrollposition wieder am Anfang (sonst bliebe der Plan versetzt)
            if (planRahmen.AutoScroll && ((!blaettern && planRahmen.AutoScrollPosition.Y != 0) || (!quer && planRahmen.AutoScrollPosition.X != 0)))
                planRahmen.AutoScrollPosition = new Point(quer ? -planRahmen.AutoScrollPosition.X : 0, blaettern ? -planRahmen.AutoScrollPosition.Y : 0);
            var breite = quer ? _plan.MindestBreite : innenB - (blaettern ? SystemInformation.VerticalScrollBarWidth : 0);
            var hoehe = blaettern ? noetig : innenH - (quer ? SystemInformation.HorizontalScrollBarHeight : 0);
            _plan.SetBounds(quer ? planRahmen.AutoScrollPosition.X : 0, blaettern ? planRahmen.AutoScrollPosition.Y : 0, Math.Max(100, breite), Math.Max(60, hoehe));
        }
        planRahmen.Resize += (_, _) => PlanGroesse();
        mitte.Paint += (_, e) =>
        {
            if (!AppZustand.Vertretungsmodus) return;
            VorbildRahmen(e.Graphics, Rectangle.Inflate(planRahmen.Bounds, 2, 2));
        };
        _lupeRahmen.Paint += (_, e) =>
        {
            if (!AppZustand.Vertretungsmodus) return;
            // Teilerleiste (3 Pixel) über dem Lupenrahmen wie im Vorbild, nur so breit wie der Planrahmen
            var b = _lupeRahmen.ClientSize.Width - 2 * Einzug;
            using (var t = new SolidBrush(Color.FromArgb(240, 240, 240))) e.Graphics.FillRectangle(t, Einzug, 0, b, 3);
            VorbildRahmen(e.Graphics, new Rectangle(Einzug, 3, b, _lupeRahmen.ClientSize.Height - 3 + 2), unten: false);
        };
        _planGroesse = PlanGroesse;
        mitte.Controls.Add(planRahmen);
        mitte.Controls.Add(_pool);
        Controls.Add(mitte);
        ZiehenEinrichten(mitte);
        Controls.Add(_reiter);
        _lupeRahmen.Controls.Add(_lupe);
        Controls.Add(_lupeRahmen);
        Controls.Add(_fuss);
        Controls.Add(_detail);
        Controls.Add(_zeitZeile);
        Controls.Add(ts);
        // kompakt wie im Vorbild (Bild 312, gemessen): Werkzeugleiste 25 Pixel hoch, Einträge senkrecht mittig
        ts.AutoSize = false;
        ts.Height = ts.LogicalToDeviceUnits(25);
        KleinAnwenden();
        if (klein) Size = new Size(KleineBreite(), KleineHoehe());
        ModusAnwenden();
        Neuaufbau();
        AppZustand.ElementGewaehlt += ElementGewaehlt;
        AppZustand.StundeGewaehlt += StundeGewaehlt;
        AppZustand.ZelleGewaehlt += ZelleGewaehlt;
        AppZustand.DatumGewechselt += DatumGewechselt;
        AppZustand.ModusGewechselt += ModusAnwenden;
        AppZustand.VertretungGewaehlt += VertretungGewaehlt;
        FormClosed += (_, _) =>
        {
            AppZustand.VertretungGewaehlt -= VertretungGewaehlt;
            AppZustand.ElementGewaehlt -= ElementGewaehlt;
            AppZustand.StundeGewaehlt -= StundeGewaehlt;
            AppZustand.ZelleGewaehlt -= ZelleGewaehlt;
            AppZustand.DatumGewechselt -= DatumGewechselt;
            AppZustand.ModusGewechselt -= ModusAnwenden;
        };
    }

    /// <summary>Im Vertretungsmodus zeigt der Stundenplan immer den tagesaktuellen Plan der gewählten Woche.</summary>
    private void ModusAnwenden()
    {
        // Vorbild-Farben des Vertretungsmodus für die Zeilen um den Plan
        // Vorbild: die Datumszeile liegt auf der Fensterfläche (nicht auf der hellen Werkzeugleiste), Datum 5 px unter der Leiste
        _zeitLeiste.BackColor = AppZustand.Vertretungsmodus ? Ui.Kopf : PlanFlaeche;
        if (_zeitLeiste is Fensterleiste zl)
        {
            zl.Einziehen = false;
            zl.Grundabstand = AppZustand.Vertretungsmodus ? new Padding(2, 4, 2, 1) : new Padding(2, 1, 2, 1);
            zl.EinzugAnwenden();
        }
        // Fläche um den Plan wie auf den Vorbild-Bildschirmfotos (229,239,235)
        _zeitZeile.BackColor = _fuss.BackColor = _planRahmen.BackColor = AppZustand.Vertretungsmodus ? Ui.Kopf : PlanFlaeche;
        // Datumszeile im Vertretungsmodus wie gemessen 38 px hoch (Zeitbereich-Knopf und Datum oben, darunter Luft bis zum Planrahmen)
        _zeitZeile.Height = AppZustand.Vertretungsmodus ? 38 : 27;
        _zeitLeiste.Dock = AppZustand.Vertretungsmodus ? DockStyle.Top : DockStyle.Fill;
        _pool.BackColor = AppZustand.Vertretungsmodus ? Color.FromArgb(244, 246, 250) : Color.FromArgb(232, 244, 255);
        _detail.BackColor = AppZustand.Vertretungsmodus ? Color.FromArgb(248, 249, 252) : PlanFlaeche;
        _detail.Visible = !_klein && !AppZustand.Vertretungsmodus;
        LupeRahmenAnwenden();
        _laden = true;
        _wochenansicht.Checked = AppZustand.Vertretungsmodus || _wochenansicht.Checked && !AppZustand.Vertretungsmodus;
        _wochenansicht.Enabled = true;
        if (!AppZustand.Vertretungsmodus) _wochenansicht.Checked = false;
        _datum.Value = AppZustand.Datum.ToDateTime(TimeOnly.MinValue);
        _laden = false;
        WocheSetzen();
        // im Vertretungsmodus kompakter, damit der Plan ohne Blättern auf die Seite passt
        _planGroesse?.Invoke();
    }

    private void DatumGewechselt(DateOnly datum)
    {
        if (IsDisposed || !Verknuepft) return;
        _laden = true;
        _datum.Value = datum.ToDateTime(TimeOnly.MinValue);
        _laden = false;
        if (_plan.Woche.HasValue && (Kalender.Montag(datum) != _plan.Woche || _nurTag)) WocheSetzen();
        else { _plan.Anzeigewoche = Kalender.Montag(datum); BisTextSetzen(); _plan.Invalidate(); }
    }

    /// <summary>Ende des angezeigten Zeitraums neben dem Datum („- 16.10.2026“ bzw. Ende der Periode).</summary>
    private void BisTextSetzen()
    {
        if (_plan.Woche is DateOnly w) _bisText.Text = _nurTag ? "" : $"- {w.AddDays(D.Zeitraster.TageProWoche - 1):d.M.yyyy}";
        else _bisText.Text = $"- {D.AktivePeriode.Bis ?? D.Einstellungen.SchuljahrBis:d.M.yyyy}";
    }

    /// <summary>Formatauswahl in der Fußzeile rechts ausrichten (im kleinen Plan über fast die ganze Breite).</summary>
    private void FussAnordnen()
    {
        _fuss.Wunschbreite = _klein ? 130 : 190;
        _fuss.Anordnen();
    }

    /// <summary>Anzeige eines Formats wie im Vorbild: „Kla1 - Klassenplan klein“, große Pläne „Kla1A - Klassenplan groß“.</summary>
    private string FormatAnzeige(string name)
    {
        // eigener Kurzname des Formats (Dialog „Neues Stundenplanformat“: Name, Langname)
        if (D.Formate.FirstOrDefault(x => x.Typ == _typ && x.Name == name && x.Klein == _klein) is { Kurzname.Length: > 0 } eigen) return $"{eigen.Kurzname} - {name}";
        var i = Math.Max(0, _format.Items.IndexOf(name));
        var kurz = _typ switch { ElementTyp.Klasse => "Kla", ElementTyp.Lehrer => "Leh", ElementTyp.Raum => "Rau", ElementTyp.Fach => "Fa", _ => "Stp" };
        return $"{kurz}{i + 1}{(_gross && !_klein ? "A" : "")} - {name}";
    }

    /// <summary>Selbsttest: Formatauswahl liegt mit Abstand zum unteren und rechten Rand in der Fußleiste.</summary>
    internal bool FormatauswahlFrei => _fuss.AuswahlFrei && _fuss.Visible;

    /// <summary>Planart wechseln (Symbol neben der Elementauswahl): Klasse, Lehrer, Raum oder Fach.</summary>
    /// <summary>„Art fixieren“: die Planart (Klasse/Lehrer/Raum) lässt sich nicht mehr umschalten.</summary>
    internal bool ArtFixiert { get; private set; }

    /// <summary>„Ansicht fixiert“: der Plan folgt nicht mehr der Auswahl in anderen Fenstern.</summary>
    internal bool AnsichtFixiert { get; private set; }

    /// <summary>Menü „»“ am Ende der Werkzeugleiste wie im Vorbild (für den Selbsttest erreichbar).</summary>
    internal ToolStripDropDownButton MehrMenue { get; private set; } = null!;

    /// <summary>
    /// Menü „»“ wie im Vorbild: Unterrichts-Farben anzeigen, Art fixieren, Ansicht fixiert, Seitenlayout ▸ (Seitenansicht, Seitenlayout),
    /// Einstellungen, Alle Elemente im Unterricht, Schaltflächen hinzufügen oder entfernen ▸.
    /// </summary>
    private ToolStripDropDownButton MehrMenueAufbauen(ToolStrip ts)
    {
        var mehr = new ToolStripDropDownButton("»") { Alignment = ToolStripItemAlignment.Right, Overflow = ToolStripItemOverflow.Never, DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = "Weitere Optionen", ShowDropDownArrow = true, Font = new Font(Ui.Schrift, FontStyle.Bold) };
        var farben = new ToolStripMenuItem("Unterrichts-Farben anzeigen", Symbole.Get("farbe", 16)) { CheckOnClick = true };
        farben.Click += (_, _) => FarbenUmschalten(farben.Checked);
        var art = new ToolStripMenuItem("Art fixieren", Symbole.Get("fixieren", 16)) { CheckOnClick = true };
        art.Click += (_, _) => ArtFixierenSetzen(art.Checked);
        var ansicht = new ToolStripMenuItem("Ansicht fixiert", Symbole.Get("schloss", 16)) { CheckOnClick = true };
        ansicht.Click += (_, _) => AnsichtFixierenSetzen(ansicht.Checked);
        var layout = new ToolStripMenuItem("Seitenlayout", Symbole.Get("einstellungen", 16));
        layout.DropDownItems.Add("Seitenansicht", Symbole.Get("vorschau", 16), (_, _) => Drucken(true));
        layout.DropDownItems.Add("Seitenlayout", Symbole.Get("einstellungen", 16), (_, _) => Seitenlayout());
        var einstellungen = new ToolStripMenuItem("Einstellungen", Symbole.Get("einstellungen", 16), (_, _) => Einstellungen());
        var alle = new ToolStripMenuItem("Alle Elemente im Unterricht", Symbole.Get("uebersicht", 16)) { CheckOnClick = true };
        alle.Click += (_, _) => _alleElemente.Checked = alle.Checked;
        var knoepfe = new ToolStripMenuItem("Schaltflächen hinzufügen oder entfernen");
        mehr.DropDownItems.AddRange(new ToolStripItem[] { farben, art, ansicht, layout, einstellungen, alle, knoepfe });
        mehr.DropDownOpening += (_, _) =>
        {
            farben.Checked = _plan.Format.Farbe != FarbeNach.Keine;
            art.Checked = ArtFixiert;
            ansicht.Checked = AnsichtFixiert;
            alle.Checked = _alleElemente.Checked;
            // alle Schaltflächen der Leiste ein-/ausblendbar (Auswahlfeld und das Menü selbst bleiben immer sichtbar)
            knoepfe.DropDownItems.Clear();
            foreach (ToolStripItem it in ts.Items)
            {
                if (it == mehr || it == _auswahl || it is ToolStripSeparator) continue;
                var titel = !string.IsNullOrEmpty(it.ToolTipText) ? it.ToolTipText.Split('\n')[0] : it.Text;
                if (string.IsNullOrWhiteSpace(titel)) continue;
                var eintrag = new ToolStripMenuItem(titel, it.Image) { Checked = it.Available, CheckOnClick = true };
                var ziel = it;
                eintrag.Click += (_, _) => ziel.Available = eintrag.Checked;
                knoepfe.DropDownItems.Add(eintrag);
            }
        };
        MehrMenue = mehr;
        return mehr;
    }

    /// <summary>„Unterrichts-Farben anzeigen“ (Farbpalette): ohne Farben ist die aktive Stunde rosa, die übrigen des Unterrichts hellblau.</summary>
    private void FarbenUmschalten(bool an)
    {
        var f = Kopie(_plan.Format);
        f.Farbe = an ? (f.Farbe == FarbeNach.Keine ? FarbeNach.Fach : f.Farbe) : FarbeNach.Keine;
        FormatSpeichern(f, f.Name);
        _farbenKnopf.Checked = an;
    }

    private void ArtFixierenSetzen(bool an)
    {
        ArtFixiert = an;
        _typKnopf.Enabled = !an;
        _artKnopf.Checked = an;
    }

    private void AnsichtFixierenSetzen(bool an)
    {
        AnsichtFixiert = an;
        if (an) Verknuepft = false;
        _sync.Enabled = !an;
        _sync.Checked = Verknuepft;
        _ansichtKnopf.Checked = an;
    }

    /// <summary>„Normalform anzeigen“: Fenstergröße an den angezeigten Stundenplan anpassen.</summary>
    private void NormalformAnzeigen()
    {
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        if (_klein) { Size = new Size(KleineBreite(), KleineHoehe()); return; }
        var rand = Size - _planRahmen.ClientSize;
        var breite = Math.Max(_plan.BenoetigteBreite, _gross ? 600 : 400);
        var hoehe = _plan.BenoetigteHoehe;
        Size = new Size(Math.Max(MinimumSize.Width, rand.Width + breite), Math.Max(MinimumSize.Height, rand.Height + hoehe));
    }

    /// <summary>Seitenlayout des Stundenplans wie im Vorbild: Seitenansicht mit Auswahl der Pläne und Druckeinstellungen.</summary>
    private void Seitenlayout() => Druck.StundenplanSeitenlayout.Zeigen(this, _typ, new[] { _id }, _plan.Format, _plan.Woche);

    private void TypSetzen(ElementTyp typ)
    {
        if (typ == _typ) return;
        _typ = typ;
        _id = Stammdaten.Sortiert(D, typ).FirstOrDefault()?.Id ?? 0;
        _formatName = null;
        _plan.Format = FormatHolen();
        _plan.AuswahlLeeren();
        FormateFuellen();
        TypSymbol();
        _planGroesse?.Invoke();
        Neuaufbau();
    }

    private void TypSymbol() => _typKnopf.Image = Symbole.Get(_typ switch { ElementTyp.Lehrer => "lehrer", ElementTyp.Raum => "raeume", ElementTyp.Fach => "faecher", _ => "klassen" }, 16);

    private sealed record Eintrag(Element E)
    {
        public override string ToString() => E.Kurzname;
    }

    private string FormatSchluessel => _typ + (_klein ? " klein" : _gross ? " groß" : "");

    private string StandardName => (_typ switch { ElementTyp.Klasse => "Klassenplan", ElementTyp.Lehrer => "Lehrerplan", ElementTyp.Raum => "Raumplan", ElementTyp.Fach => "Fachplan", _ => "Stundenplan" }) + (_klein ? " klein" : _gross ? " groß" : "");

    /// <summary>Gewähltes Format (eigenes Format nach Name, sonst das erste passende bzw. ein Standardformat); kleine Pläne nur mit kleinen Formaten.</summary>
    private StundenplanFormat FormatHolen()
    {
        AppZustand.Einstellungen.Stundenplanformate.TryGetValue(FormatSchluessel, out var gewaehlt);
        var name = _formatName ?? gewaehlt;
        // Vorbild „Formate / Stundenpläne“: ohne gewähltes Format zuerst das als „Standard“ gekennzeichnete
        var f = (name is null ? null : D.Formate.FirstOrDefault(x => x.Typ == _typ && x.Name == name && x.Klein == _klein)) ??
                D.Formate.FirstOrDefault(x => x.Typ == _typ && x.Klein == _klein && x.Standard && (_klein || x.Gross == _gross)) ??
                D.Formate.FirstOrDefault(x => x.Typ == _typ && x.Klein == _klein && (_klein || x.Gross == _gross));
        return f ?? (_klein ? StundenplanFormat.KleinesFormat(_typ, StandardName) : new StundenplanFormat { Name = StandardName, Typ = _typ, Gross = _gross, Schriftgroesse = _gross ? 10 : 9 });
    }

    /// <summary>Zwischen normalem und kleinem Stundenplan umschalten (Fenstergröße, Werkzeugleiste, Format).</summary>
    public void KleinSetzen(bool klein)
    {
        if (_klein == klein) return;
        _klein = klein;
        _formatName = null;
        _plan.Format = FormatHolen();
        FormateFuellen();
        if (WindowState == FormWindowState.Normal)
            Size = klein ? new Size(KleineBreite(), KleineHoehe()) : _gross ? new Size(820, 640) : new Size(560, 520);
        ModusAnwenden();
        KleinAnwenden();
        Neuaufbau(false);
    }

    /// <summary>Passende Fensterhöhe des kleinen Plans (Plan ohne Blättern, Werkzeugleiste, Titel, ggf. Lupe).</summary>
    private int KleineHoehe() => _plan.BenoetigteHoehe + FensterTitel.Hoehe + 2 * 3 + 25 + _zeitZeile.Height + _fuss.Height + (_lupeSichtbar ? LupeHoehe : 0) + 2 + 2;

    /// <summary>Sichtbarkeit der Bereiche: Der kleine Plan zeigt nur Werkzeugleiste (Element, Blättern, Verknüpfung) und Plan, optional die Lupe.</summary>
    private void KleinAnwenden()
    {
        _laden = true;
        _kleinKnopf.Checked = _klein;
        _laden = false;
        // kleiner Plan wie im Vorbild: Elementauswahl, Hoch/Runter, Planart und Verknüpfung sichtbar, alles Weitere hinter „»“
        foreach (ToolStripItem it in _leiste.Items)
        {
            it.Visible = true;
            if (!_darstellung.ContainsKey(it)) _darstellung[it] = it.DisplayStyle;
            var ueberlauf = it.Name == SpaltenKnopfName || _klein && !_kleinSichtbar.Contains(it);
            it.Overflow = ueberlauf ? ToolStripItemOverflow.Always : ToolStripItemOverflow.AsNeeded;
            // im Überlauf mit Beschriftung (in der Leiste nur das Symbol)
            it.DisplayStyle = ueberlauf && _darstellung[it] == ToolStripItemDisplayStyle.Image && !string.IsNullOrEmpty(it.Text) ? ToolStripItemDisplayStyle.ImageAndText : _darstellung[it];
        }
        _auswahl.Width = _klein ? 76 : 100; // Vorbild klein: Elementauswahl 76 px samt Pfeil
        // Vorlage: Durchschalter auch im kleinen Plan rechts nach dem (gekürzten) Titel vor den Fensterknöpfen
        Titelleiste.DurchschalterLinks = false;
        Titelleiste.Invalidate();
        TypSymbol();
        FussAnordnen();
        _detail.Visible = !_klein && !AppZustand.Vertretungsmodus;
        _pool.Visible = !_klein;
        if (_klein) _reiter.Visible = false;
        else _reiter.Visible = _alleElemente.Checked;
        _lupeRahmen.Height = LupeHoehe;
        LupeUmschalten(_klein ? _plan.Format.StundenplanlupeAnzeigen : true);
        _planGroesse?.Invoke();
    }

    /// <summary>Lupenbereich je Modus: im Vertretungsmodus Teilerleiste, Vorbildrahmen und Lupe mit vertieftem Windows-Rahmen.</summary>
    private void LupeRahmenAnwenden()
    {
        var vm = AppZustand.Vertretungsmodus;
        var pad = vm ? new Padding(Einzug + 2, 5, Einzug + 2, 0) : Padding.Empty;
        if (_lupeRahmen.Padding != pad) _lupeRahmen.Padding = pad;
        _lupeRahmen.BackColor = vm ? Ui.Kopf : PlanFlaeche;
        _lupe.BorderStyle = vm ? BorderStyle.Fixed3D : BorderStyle.None;
        if (_lupeRahmen.Height != LupeHoehe) _lupeRahmen.Height = LupeHoehe;
        _lupeRahmen.Invalidate();
    }

    private void LupeUmschalten(bool sichtbar)
    {
        _laden = true;
        _lupeKnopf.Checked = sichtbar;
        _laden = false;
        // eigener Zustand: Visible meldet vor dem Anzeigen des Fensters immer false
        if (_lupeSichtbar == sichtbar) return;
        _lupeSichtbar = sichtbar;
        _lupeRahmen.Visible = sichtbar;
        _lupeRahmen.Height = LupeHoehe;
        if (_klein && WindowState == FormWindowState.Normal) Height = Math.Max(200, Height + (sichtbar ? _lupeRahmen.Height : -_lupeRahmen.Height));
        _planGroesse?.Invoke();
    }

    private bool _lupeSichtbar = true;
    private string? _formatName;
    private readonly ComboBox _format = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };

    /// <summary>Auswahl der Formate dieser Planart füllen.</summary>
    private void FormateFuellen()
    {
        _laden = true;
        _format.Items.Clear();
        var namen = D.Formate.Where(x => x.Typ == _typ && x.Klein == _klein).Select(x => x.Name).Where(n => n.Length > 0).Distinct().ToList();
        if (!namen.Contains(_plan.Format.Name)) namen.Insert(0, _plan.Format.Name);
        foreach (var n in namen) _format.Items.Add(n);
        _format.Items.Add(FormatTrenner);
        _format.Items.Add(new FormatBefehl("Format speichern", FormatAktuellSpeichern));
        _format.Items.Add(new FormatBefehl("Format speichern als…", FormatSpeichernAls));
        _format.Items.Add(new FormatBefehl("Neues Format…", FormatNeu));
        _format.Items.Add(new FormatBefehl("Bearbeiten", Einstellungen));
        _format.Items.Add(new FormatBefehl("Löschen", FormatLoeschen));
        _format.SelectedItem = _plan.Format.Name;
        _laden = false;
    }

    // ------------------------------------------------------------------ Formatauswahl unten: Formate und Befehle

    /// <summary>Befehl in der Formatauswahl (unter den Formaten, fett wie im Vorbild).</summary>
    private sealed record FormatBefehl(string Text, Action Aktion)
    {
        public override string ToString() => Text;
    }

    /// <summary>Trennlinie der Formatauswahl (leerer Text: wird von der Tippsuche nie vorgeschlagen).</summary>
    private sealed class Trennlinie { public override string ToString() => ""; }
    private static readonly object FormatTrenner = new Trennlinie();

    private void FormatAuswahlGeaendert()
    {
        if (_laden) return;
        switch (_format.SelectedItem)
        {
            case string n: FormatWaehlen(n); break;
            case FormatBefehl b:
                // zurück auf das aktuelle Format, dann den Befehl ausführen
                _laden = true;
                _format.SelectedItem = _plan.Format.Name;
                _laden = false;
                BeginInvoke(b.Aktion);
                break;
            default:
                _laden = true;
                _format.SelectedItem = _plan.Format.Name;
                _laden = false;
                break;
        }
    }

    private int FormatListenbreite()
    {
        using var g = _format.CreateGraphics();
        var schrift = Ui.OhneFett(_format.Font);
        var w = 0;
        foreach (var o in _format.Items)
            w = Math.Max(w, TextRenderer.MeasureText(g, o is string n ? FormatAnzeige(n) : o.ToString(), schrift).Width);
        return w + 16 + (_format.Items.Count > _format.MaxDropDownItems ? SystemInformation.VerticalScrollBarWidth : 0);
    }

    private void FormatEintragZeichnen(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var o = _format.Items[e.Index];
        var imFeld = (e.State & DrawItemState.ComboBoxEdit) != 0;
        if (o == FormatTrenner)
        {
            using var hg = new SolidBrush(_format.BackColor);
            e.Graphics.FillRectangle(hg, e.Bounds);
            var y = e.Bounds.Top + e.Bounds.Height / 2;
            e.Graphics.DrawLine(SystemPens.ControlDark, e.Bounds.Left + 2, y, e.Bounds.Right - 2, y);
            return;
        }
        e.DrawBackground();
        var text = o is string n ? FormatAnzeige(n) : o?.ToString() ?? "";
        // Befehle („Format speichern …“) wie alle Listeneinträge ohne Fettdruck
        Ui.ListenText(e.Graphics, text, Ui.OhneFett(e.Font ?? _format.Font), new Rectangle(e.Bounds.X + 1, e.Bounds.Y, e.Bounds.Width - 2, e.Bounds.Height),
            (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : _format.ForeColor);
        e.DrawFocusRectangle();
    }

    /// <summary>„Format speichern“: das aktuelle Format (auch ein noch nicht gespeichertes Standardformat) in der Datei ablegen.</summary>
    private void FormatAktuellSpeichern()
    {
        var f = Kopie(_plan.Format);
        if (f.Name.Length == 0) f.Name = FormatAnzeige(_plan.Format.Name);
        f.Typ = _typ;
        FormatSpeichern(f, _plan.Format.Name);
        AppZustand.Haupt.StatusMelden($"Stundenplanformat „{f.Name}“ gespeichert.");
    }

    /// <summary>„Format speichern als…“: Kopie des aktuellen Formats unter neuem Namen.</summary>
    private void FormatSpeichernAls()
    {
        if (NeuesFormatAbfragen(_plan.Format.Kurzname, _plan.Format.Name + " 2") is not { } neu) return;
        if (D.Formate.Any(x => x.Typ == _typ && x.Name == neu.Lang) && !Ui.Frage($"Das Format \"{neu.Lang}\" gibt es bereits. Überschreiben?")) return;
        var f = Kopie(_plan.Format);
        f.Name = neu.Lang;
        f.Kurzname = neu.Kurz;
        f.Typ = _typ;
        FormatSpeichern(f, neu.Lang);
    }

    /// <summary>Vorbild-Dialog „Neues Stundenplanformat“: Name (Kurzname, z. B. „Le-Dru“) und Langname (z. B. „LehrerDruck“).</summary>
    private (string Kurz, string Lang)? NeuesFormatAbfragen(string kurz, string lang)
    {
        using var d = KurznameDialog.Erzeugen(kurz, lang, out var k, out var l);
        d.Text = "Neues Stundenplanformat";
        d.ClientSize = new Size(360, d.ClientSize.Height);
        k.Width = 110;
        l.Width = 240;
        foreach (var lb in d.Controls.OfType<Label>()) lb.Left = lb.Text == "Name" ? 130 : 260;
        if (d.ShowDialog(this) != DialogResult.OK) return null;
        var langname = l.Text.Trim().Length > 0 ? l.Text.Trim() : k.Text.Trim();
        return string.IsNullOrWhiteSpace(langname) ? null : (k.Text.Trim(), langname);
    }

    /// <summary>Format nach Namen wählen (z. B. aus dem Fenster „Formate / Stundenpläne“).</summary>
    public void FormatSetzen(string name) => FormatWaehlen(name);

    private void FormatWaehlen(string name)
    {
        _formatName = name;
        AppZustand.Einstellungen.Stundenplanformate[FormatSchluessel] = name;
        AppZustand.Einstellungen.Speichern();
        _plan.Format = FormatHolen();
        _planGroesse?.Invoke();
        Neuaufbau(false);
    }

    private void FormatNeu()
    {
        // wie im Vorbild: zuerst die Grundform wählen (Format 01, 10, 11, 20, 21, 30, 40)
        if (StundenplanGrundformDialog.Zeigen(this, _plan.Format.Grundform) is not { } grundform) return;
        if (NeuesFormatAbfragen("", _plan.Format.Name + " 2") is not { } neu) return;
        var name = neu.Lang;
        if (D.Formate.Any(x => x.Typ == _typ && x.Name == name)) { Ui.Info($"Das Format \"{name}\" gibt es bereits."); return; }
        var f = Kopie(_plan.Format);
        f.Name = name;
        f.Kurzname = neu.Kurz;
        f.Typ = _typ;
        f.Grundform = grundform;
        Aendern("Neues Stundenplanformat", AenderungsArt.Einstellungen, d => d.Formate.Add(f));
        FormatWaehlen(name);
        FormateFuellen();
        Einstellungen();
    }

    private void FormatUmbenennen()
    {
        var alt = _plan.Format.Name;
        var name = Ui.Eingabe("Neuer Name des Stundenplanformats:", "Format umbenennen", alt);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == alt) return;
        var f = Kopie(_plan.Format);
        f.Name = name.Trim();
        FormatSpeichern(f, alt);
    }

    private void FormatLoeschen()
    {
        var name = _plan.Format.Name;
        if (!D.Formate.Any(x => x.Typ == _typ && x.Name == name)) { Ui.Info("Das Standardformat ist nicht gespeichert und kann nicht gelöscht werden."); return; }
        if (!Ui.LoeschenBestaetigen(1, "Stundenplanformat", "Stundenplanformate", name)) return;
        Aendern("Stundenplanformat löschen", AenderungsArt.Einstellungen, d => d.Formate.RemoveAll(x => x.Typ == _typ && x.Name == name));
        _formatName = null;
        AppZustand.Einstellungen.Stundenplanformate.Remove(FormatSchluessel);
        _plan.Format = FormatHolen();
        FormateFuellen();
        _planGroesse?.Invoke();
        Neuaufbau(false);
    }

    private void ElementGewaehlt(ElementTyp typ, int id, object quelle)
    {
        if (quelle == this || typ != _typ || _reiter.Visible || !Verknuepft || IsDisposed || id == _id) return;
        _id = id;
        _plan.MarkierterUnterricht = null;
        Neuaufbau();
    }

    /// <summary>Stundenplan-Synchronisation: andere Pläne zeigen die Elemente der aktivierten Stunde.</summary>
    /// <summary>Position dieses Fensters unter den geöffneten Plänen desselben Typs (1. Lehrerplan, 2. Lehrerplan …).</summary>
    private int FensterIndex(object? quelle) =>
        Math.Max(0, AppZustand.Haupt.MdiChildren.OfType<StundenplanFenster>().Where(f => f != quelle && f._typ == _typ && !f._reiter.Visible).ToList().IndexOf(this));

    private static int? Wahl(IReadOnlyList<int> ids, int index) => ids.Count == 0 ? null : ids[index % ids.Count];

    /// <summary>Stundenplan-Synchronisation: andere Pläne zeigen die Elemente der aktivierten Stunde (bei mehreren Plänen desselben Typs der Reihe nach).</summary>
    private void StundeGewaehlt(Unterricht u, Planstunde? p, object quelle)
    {
        if (quelle == this || !Verknuepft || _reiter.Visible || IsDisposed) return;
        var k = FensterIndex(quelle);
        // Elemente der angeklickten Zeile haben Vorrang (z. B. Lehrerplan → Klasse dieser Lehrkraft)
        int? neu = _typ switch
        {
            ElementTyp.Lehrer => Wahl((AppZustand.AuswahlLehrer is { Count: > 0 } al ? al : u.LehrerIds).ToList(), k),
            ElementTyp.Klasse => Wahl((AppZustand.AuswahlKlassen is { Count: > 0 } ak ? ak : u.KlassenIds).ToList(), k),
            ElementTyp.Raum => Wahl(AppZustand.AuswahlRaeume is { Count: > 0 } ar ? ar.ToList() :
                p?.Raeume.Where(r => r.HasValue).Select(r => r!.Value).ToList() ?? u.Zeilen.Where(z => z.FachraumId.HasValue).Select(z => z.FachraumId!.Value).ToList(), k),
            ElementTyp.Fach => u.HauptfachId,
            _ => null,
        };
        var datum = AppZustand.AuswahlDatum;
        if (neu is not null && neu != _id)
        {
            _id = neu.Value;
            Neuaufbau();
        }
        // dieselbe Stunde markieren; ohne Stunde (Auswahl im Unterrichtsfenster) alle Stunden des Unterrichts gestrichelt
        _plan.MarkierterUnterricht = u.Id;
        if (_plan.Tagesmodus && datum is DateOnly dt && p != null) _plan.TagesAuswaehlen(dt, p.Stunde, u.Id);
        else if (_plan.Tagesmodus && p != null) _plan.TagesAuswaehlen(AppZustand.Datum, p.Stunde, u.Id);
        else if (p != null)
        {
            _plan.Mehrfach.Clear();
            _plan.Ausgewaehlt = D.Stundenplan.Contains(p) ? p : D.Stundenplan.FirstOrDefault(x => x.UnterrichtId == p.UnterrichtId && x.Tag == p.Tag && x.Stunde == p.Stunde);
        }
        else _plan.Ausgewaehlt = null;
        _plan.Invalidate();
        if (neu is not null) LupeFuellen(p);
    }

    /// <summary>Nicht verplante Stunde angeklickt: verknüpfte Pläne auf denselben Tag und dieselbe Stunde setzen.</summary>
    private void LeereZelleGewaehlt(int spalte, int stunde)
    {
        _plan.MarkierterUnterricht = null;
        if (_plan.Tagesmodus) TagesLupe(null);
        else LupeFuellen(null);
        if (Core.Planung.PlanSynchronisation.AusSpalte(D, spalte, stunde, _plan.Woche) is { } z) AppZustand.ZelleWaehlen(z, _typ, _id, this);
    }

    /// <summary>
    /// Stundenplan-Synchronisation für leere Zellen: das angezeigte Element bleibt, die bisherige Auswahl wird aufgehoben und dieselbe
    /// Stunde am selben (Wochen-)Tag markiert – auch wenn das Element dort keinen Unterricht hat.
    /// </summary>
    private void ZelleGewaehlt(Core.Planung.PlanZelle z, ElementTyp typ, int id, object quelle)
    {
        if (quelle == this || !Verknuepft || _reiter.Visible || IsDisposed) return;
        var spalte = Core.Planung.PlanSynchronisation.ZielSpalte(D, z, _plan.Woche, _plan.Spalten);
        if (spalte is int s) _plan.ZelleMarkieren(s, z.Stunde);
        else _plan.AuswahlLeeren();
        _plan.MarkierterUnterricht = null;
        if (_plan.Tagesmodus) TagesLupe(null);
        else LupeFuellen(null);
    }

    /// <summary>Selbsttest: leere Zelle (Spalte, Stunde) anklicken wie mit der Maus.</summary>
    internal void LeereZelleAnklicken(int spalte, int stunde)
    {
        _plan.ZelleMarkieren(spalte, stunde);
        AuswahlGeaendert(null);
        LeereZelleGewaehlt(spalte, stunde);
    }

    /// <summary>
    /// Auswahl im Vertretungsvorschlag (Lehrkraft, Raum, Klasse): der verknüpfte Plan dieses Typs zeigt das Element in der Woche
    /// der Vertretung und markiert deren Stunde. Bei mehreren Lehrerplänen zeigt der zweite den Kandidaten (der erste behält
    /// die vertretene Lehrkraft), sonst der einzige. Liefert true, wenn ein Plan umgeschaltet wurde.
    /// </summary>
    internal static bool VorschlagAnzeigen(ElementTyp typ, int id, Vertretung v)
    {
        var plaene = AppZustand.Haupt.MdiChildren.OfType<StundenplanFenster>().Where(f => !f.IsDisposed && f._typ == typ && f.Verknuepft && !f._reiter.Visible).ToList();
        var ziel = typ == ElementTyp.Lehrer && plaene.Count > 1 ? plaene[1] : plaene.FirstOrDefault();
        if (ziel is null) return false;
        ziel.ElementAmTagZeigen(id, v);
        return true;
    }

    /// <summary>
    /// Vorziehungsvorschlag gewählt (Handbuch Vertretungsplanung Kap. 3.5): alle verknüpften tagesaktuellen Pläne zeigen mit roten Pfeilen,
    /// wie sich der Stundenplan ändern würde (Schritt 1: vorgezogene Stunde → offene Stunde, Schritt 2: → Lücke bzw. zweite Blockstunde);
    /// null entfernt die Pfeile. Liefert die Zahl der Pläne, in denen ein Pfeil sichtbar ist.
    /// </summary>
    internal static int VorziehungAnzeigen(Vorziehung? vz, Vertretung? v)
    {
        var pfeile = new List<(DateOnly, int, DateOnly, int)>();
        if (vz != null && v != null)
        {
            pfeile.Add((vz.Datum, vz.Stunde, v.Datum, v.Stunde));
            if (vz.Schritt2 is { } s2)
            {
                var (datum2, stunde2) = vz.Schritt2VertretungId is int id2 && AppZustand.D.Vertretungen.FirstOrDefault(x => x.Id == id2) is { } v2 ? (v2.Datum, v2.Stunde) : (vz.Datum, vz.Stunde);
                pfeile.Add((s2.Datum, s2.Stunde, datum2, stunde2));
            }
        }
        var n = 0;
        foreach (var f in AppZustand.Haupt.MdiChildren.OfType<StundenplanFenster>().Where(f => !f.IsDisposed))
        {
            f._plan.VorschauPfeileSetzen(pfeile);
            if (f._plan.VorschauPfeileSichtbar > 0) n++;
        }
        return n;
    }

    /// <summary>
    /// Alle zusammen mit <paramref name="v"/> markierten Vertretungen (Mehrfachauswahl im Vertretungsfenster), einschließlich
    /// <paramref name="v"/> selbst; ist <paramref name="v"/> nicht unter den markierten, nur sie.
    /// </summary>
    internal static List<Vertretung> MarkierteVertretungen(Vertretung v)
    {
        var ids = AppZustand.MarkierteVertretungen;
        if (!ids.Contains(v.Id) || ids.Count < 2) return new List<Vertretung> { v };
        var menge = ids.ToHashSet();
        var liste = AppZustand.D.Vertretungen.Where(x => menge.Contains(x.Id)).ToList();
        if (!liste.Any(x => x.Id == v.Id)) liste.Insert(0, v);
        return liste;
    }

    /// <summary>Weitere markierte Vertretungen neben <paramref name="v"/> im Plan mit umranden (zwei markierte Zeilen → beide Stunden umrandet).</summary>
    private void WeitereMarkieren(Vertretung v) =>
        _plan.ZusatzAuswahlSetzen(MarkierteVertretungen(v).Where(x => x.Id != v.Id).Select(x => (x.Datum, x.Stunde, x.UnterrichtId ?? 0, (int?)x.Id)));

    private void ElementAmTagZeigen(int id, Vertretung v)
    {
        var wocheAnders = _plan.Woche.HasValue && Kalender.Montag(v.Datum) != _plan.Woche;
        if (wocheAnders)
        {
            _laden = true;
            _datum.Value = v.Datum.ToDateTime(TimeOnly.MinValue);
            _laden = false;
        }
        // nur neu aufbauen, wenn sich wirklich etwas ändert (kein Flackern beim Blättern durch die Vorschlagsliste)
        if (id != _id)
        {
            _id = id;
            Neuaufbau();
        }
        if (wocheAnders) WocheSetzen();
        if (_plan.DatumVon(0) is DateOnly montag && v.Datum.DayNumber - montag.DayNumber is var tag and >= 0 && _plan.Tagesmodus)
        {
            // Stunde der Vertretung markieren: eigener Eintrag (z. B. Raumplan mit der Stunde) oder die leere Zelle beim Kandidaten
            _plan.TagesAuswaehlen(v.Datum, v.Stunde, v.UnterrichtId ?? 0, v.Id);
            if (_plan.TagesAuswahl is null) _plan.ZelleMarkieren(tag, v.Stunde);
            WeitereMarkieren(v);
        }
        else _plan.Invalidate();
    }

    /// <summary>Gewählte Vertretung: Klassenplan der Klasse, Lehrerpläne von (Lehrer) und Vertreter, Raumplan – tagesaktuell zur Woche der Vertretung.</summary>
    private void VertretungGewaehlt(Vertretung? v)
    {
        if (v is null || IsDisposed || !Verknuepft || _reiter.Visible || ContainsFocus) return;
        var k = FensterIndex(null);
        int? neu = _typ switch
        {
            ElementTyp.Klasse => Wahl(v.NeueKlassenIds.ToList(), k),
            ElementTyp.Lehrer => Wahl(new[] { v.LehrerId, v.VertreterId }.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList(), k),
            ElementTyp.Raum => Wahl(new[] { v.VertretungsraumId, v.RaumId }.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList(), k),
            ElementTyp.Fach => v.VertretungsfachId ?? v.FachId,
            _ => null,
        };
        var wocheAnders = _plan.Woche.HasValue && Kalender.Montag(v.Datum) != _plan.Woche;
        if (wocheAnders)
        {
            _laden = true;
            _datum.Value = v.Datum.ToDateTime(TimeOnly.MinValue);
            _laden = false;
        }
        if (neu is int n && n != _id)
        {
            _id = n;
            Neuaufbau();
        }
        if (wocheAnders) WocheSetzen();
        // gewählte Vertretung im Plan markieren (dieselbe Stunde wie im Vertretungsfenster)
        _plan.MarkierterUnterricht = v.UnterrichtId;
        if (_plan.Tagesmodus)
        {
            _plan.TagesAuswaehlen(v.Datum, v.Stunde, v.UnterrichtId ?? 0, v.Id);
            WeitereMarkieren(v);
        }
        else _plan.Invalidate();
    }

    protected override void Aktualisieren(AenderungsArt art)
    {
        PeriodenwechselPruefen();
        if (_plan.Tagesmodus) _plan.TageNeu();
        // Elemente können hinzugekommen, umbenannt oder gelöscht sein (Stammdaten, Rückgängig, Neuladen im MultiUser-Betrieb)
        Neuaufbau(art is AenderungsArt.Stammdaten or AenderungsArt.Alles);
    }
    protected override bool EigeneAenderungenAnzeigen => false;

    private void Blaettern(int r)
    {
        if (_auswahl.Items.Count == 0) return;
        _auswahl.SelectedIndex = Math.Clamp(_auswahl.SelectedIndex + r, 0, _auswahl.Items.Count - 1);
    }

    /// <summary>Vertretungsmodus, Zeitbereich „Periode“: Regelplan nur zur Ansicht (Stundenplanänderungen gehören in den Stundenplanmodus).</summary>
    private bool RegelplanNurAnzeige => AppZustand.Vertretungsmodus && !_plan.Tagesmodus;

    /// <summary>
    /// Kontextmenü „Zeitbereich“ wie im Vorbild: Woche (tagesaktueller Plan der Woche mit allen Vertretungen) oder Periode
    /// (Regelplan der aktiven Periode). Im Vertretungsmodus ist „Woche“ der Standard, „Periode“ dient zum Nachsehen.
    /// </summary>
    private ToolStripMenuItem ZeitbereichMenue()
    {
        var woche = _plan.Woche.HasValue;
        var tag = woche && _nurTag;
        var m = new ToolStripMenuItem("Zeitbereich: " + (tag ? "Tag" : woche ? "Woche" : "Periode"));
        var t = new ToolStripMenuItem("Zeitbereich: Tag") { Checked = tag, ToolTipText = "Nur der gewählte Tag, tagesaktuell" };
        t.Click += (_, _) => ZeitbereichSetzen(true, true);
        var w = new ToolStripMenuItem("Zeitbereich: Woche") { Checked = woche && !tag, ToolTipText = "Tagesaktuell mit Vertretungen (Strg+D)" };
        w.Click += (_, _) => ZeitbereichSetzen(true, false);
        var p = new ToolStripMenuItem("Zeitbereich: Periode") { Checked = !woche, ToolTipText = $"Regelplan der Periode {D.AktivePeriode.Name} (Strg+D)" };
        p.Click += (_, _) => ZeitbereichSetzen(false, false);
        m.DropDownItems.Add(t);
        m.DropDownItems.Add(w);
        m.DropDownItems.Add(p);
        if (woche)
        {
            m.DropDownItems.Add(new ToolStripSeparator());
            if (tag)
            {
                m.DropDownItems.Add("Vorheriger Tag", null, (_, _) => TagBlaettern(-1));
                m.DropDownItems.Add("Nächster Tag", null, (_, _) => TagBlaettern(1));
            }
            m.DropDownItems.Add("Vorherige Woche", null, (_, _) => WocheBlaettern(-7));
            m.DropDownItems.Add("Nächste Woche", null, (_, _) => WocheBlaettern(7));
        }
        return m;
    }

    /// <summary>Zeitbereich „Tag“: nur der gewählte Tag über die ganze Fensterbreite.</summary>
    private bool _nurTag;

    private void ZeitbereichSetzen(bool woche, bool tag)
    {
        _nurTag = tag;
        if (_wochenansicht.Checked != woche) _wochenansicht.Checked = woche; // ruft WocheSetzen auf
        else WocheSetzen();
    }

    /// <summary>Zum vorherigen bzw. nächsten Schultag der Woche blättern.</summary>
    private void TagBlaettern(int richtung)
    {
        var ziel = DateOnly.FromDateTime(_datum.Value);
        for (var i = 0; i < 14; i++)
        {
            ziel = ziel.AddDays(richtung);
            if (ziel < D.Einstellungen.SchuljahrVon || ziel > D.Einstellungen.SchuljahrBis) return;
            if (Kalender.TagIndex(D, ziel) >= 0) break; // Wochenende überspringen, Ferien werden angezeigt
        }
        _datum.Value = ziel.ToDateTime(TimeOnly.MinValue);
    }

    /// <summary>Selbsttest: Zeitbereich umschalten (Woche bzw. Periode) und prüfen.</summary>
    internal void SelbsttestZeitbereich(bool woche, bool tag = false)
    {
        ZeitbereichSetzen(woche, tag);
        if (tag && _plan.NurTag is null) throw new InvalidOperationException("Zeitbereich „Tag“ zeigt nicht nur einen Tag.");
        if (!tag && _plan.NurTag is not null) throw new InvalidOperationException("Zeitbereich zeigt noch nur einen Tag.");
        if (tag) return;
        if (_plan.Woche.HasValue != woche) throw new InvalidOperationException("Zeitbereich wurde nicht umgeschaltet.");
        if (ZeitbereichMenue().Text != "Zeitbereich: " + (woche ? "Woche" : "Periode")) throw new InvalidOperationException("Kontextmenü Zeitbereich zeigt den falschen Zustand.");
    }

    private void WocheBlaettern(int tage)
    {
        var ziel = DateOnly.FromDateTime(_datum.Value).AddDays(tage);
        if (ziel < D.Einstellungen.SchuljahrVon || ziel > D.Einstellungen.SchuljahrBis) return;
        _datum.Value = ziel.ToDateTime(TimeOnly.MinValue);
    }

    private void WocheSetzen()
    {
        _plan.Woche = _wochenansicht.Checked ? Kalender.Montag(DateOnly.FromDateTime(_datum.Value)) : null;
        _plan.Anzeigewoche = Kalender.Montag(DateOnly.FromDateTime(_datum.Value));
        _plan.NurTag = _nurTag && _wochenansicht.Checked ? Kalender.TagIndex(D, DateOnly.FromDateTime(_datum.Value)) : null;
        _plan.AuswahlLeeren();
        LupeSpalten(_plan.Tagesmodus);
        _lupe.Rows.Clear();
        BisTextSetzen();
        DetailAktualisieren();
        PoolAufbauen();
    }

    /// <summary>Anzahl der Planaufbauten (Selbsttest: je Mausradrastung genau ein Aufbau).</summary>
    internal int Ladungen { get; private set; }
    /// <summary>Elementauswahl (Selbsttest).</summary>
    internal ComboBox ElementAuswahl => _auswahl.ComboBox;
    /// <summary>Formatauswahl unten (Selbsttest: Mausrad blättert hier nicht).</summary>
    internal ComboBox FormatAuswahl => _format;
    /// <summary>Planrahmen (Selbsttest: Bereich über dem stehenden Kopf).</summary>
    internal Control PlanRahmenSteuerelement => _planRahmen;

    public void Neuaufbau(bool auswahlListe = true)
    {
        if (IsDisposed) return;
        _laden = true;
        if (auswahlListe || _auswahl.Items.Count == 0 || ((Eintrag?)_auswahl.Items[0])?.E.Typ != _typ)
        {
            _auswahl.Items.Clear();
            foreach (var e in Stammdaten.Sortiert(D, _typ)) _auswahl.Items.Add(new Eintrag(e));
        }
        _auswahl.SelectedItem = _auswahl.Items.Cast<Eintrag>().FirstOrDefault(x => x.E.Id == _id);
        _laden = false;
        Ladungen++;
        var el = Ix.Element(_typ, _id);
        var fmtName = _plan.Format.Name.Length > 0 ? _plan.Format.Name : FormatHolen().Name;
        // Vorbild: „05A - Class_05A Stundenplan (Kla1)“, ohne Langnamen „A206 - Stundenplan (Rau1)“
        var lang = el is Lehrer l ? l.VollerName : el?.Langname ?? "";
        Text = el is null ? $"Stundenplan ({fmtName})" : $"{el.Kurzname} - {(string.IsNullOrWhiteSpace(lang) ? "" : lang + " ")}Stundenplan ({fmtName})";
        Tag = $"sp:{_typ}:{_id}:{(_gross ? 1 : 0)}" + (_klein ? ":k" : "");
        _plan.Typ = _typ;
        _plan.ElementId = _id;
        _farbenKnopf.Checked = _plan.Format.Farbe != FarbeNach.Keine;
        _plan.AuswahlAktualisieren();
        if (_plan.Tagesmodus) _plan.TageNeu();
        _plan.Invalidate();
        DetailAktualisieren();
        PoolAufbauen();
        LupeFuellen(_plan.Ausgewaehlt);
    }

    private void DetailAktualisieren()
    {
        var unts = _typ == ElementTyp.Raum ? Enumerable.Empty<Unterricht>() : Ix.UnterrichteVon(_typ, _id).Where(u => !u.Ignorieren).ToList();
        var wst = _typ == ElementTyp.Raum ? Ix.PlanVon(ElementTyp.Raum, _id).Count() : unts.Sum(u => u.Wochenstunden);
        var nv = unts.Sum(u => Ix.NichtVerplant(u));
        var periode = D.AktivePeriode;
        _plan.Ecke = $"Nvpl Std.\n{nv}/{wst}";
        if (_plan.Woche is DateOnly w)
        {
            // nicht verplant: Stunden neben dem Plan (Vormerkungen) / Stunden der Woche
            if (_plan.Tagesmodus)
            {
                var neben = D.Vormerkungen.Where(v => v.Offen > 0 && (_typ == ElementTyp.Klasse ? v.KlassenIds.Contains(_id) : _typ == ElementTyp.Lehrer && v.LehrerIds.Contains(_id))).Sum(v => v.Offen);
                _plan.Ecke = $"Nvpl Std.\n{neben}/{_plan.StundenDerWoche()}";
            }
            var p = D.PeriodeAm(w);
            _detail.Text = $"Woche {Format.Datum(w)} bis {Format.Datum(w.AddDays(D.Zeitraster.TageProWoche - 1))} ({Kalender.Wochenbezeichnung(D, w, AppZustand.Einstellungen.WochenanzeigeKalenderwochen)}, {Kalender.WochenTyp(D, w)}-Woche, {p.Name})   Tagesaktueller Stundenplan: Änderungen rot, Entfälle durchgestrichen.";
            _datumsBereich.Visible = false;
            return;
        }
        // Vorbild: links Wochenstunden, nicht verplante Stunden und Text des Elements (Klassen: Klassenlehrer), rechts „DatumsBereich“
        var el = Ix.Element(_typ, _id);
        // Handbuch 6.2.1: Text und Beschreibung aus den Stammdaten, bei Klassen zusätzlich der Klassenlehrer
        var zusatz = string.Join("  ", new[]
        {
            el is Klasse kl && kl.KlassenlehrerIds.Count > 0 ? "KL: " + string.Join(", ", kl.KlassenlehrerIds.Select(Ix.KLehrer)) : "",
            el?.Text ?? "", el?.Beschreibung ?? "",
        }.Where(x => x.Length > 0));
        _detail.Text = $"{wst} Wochenstunden\n{nv} Nicht verplante Std.\n{zusatz}";
        var bis = periode.Bis ?? D.Einstellungen.SchuljahrBis;
        _datumsText.Text = $"{periode.Von:d.M.yyyy} - {bis:d.M.yyyy}\n{Kalender.Wochenbereich(D, periode.Von, bis, AppZustand.Einstellungen.WochenanzeigeKalenderwochen)}";
        _datumsBereich.Visible = true;
    }

    /// <summary>Hinweise aller Kacheln der Ablage (eine gemeinsame Sprechblase statt einer je Kachel).</summary>
    private readonly ToolTip _poolTipps = new();

    /// <summary>
    /// Steuerelemente entfernen und freigeben. Freigegeben wird erst danach: die Kachel kann selbst noch im Ziehen bzw. in ihrem
    /// Mausereignis stecken. Ohne Freigabe sammeln sich bei langer Planung Fensterhandles an, bis Windows keine neuen mehr vergibt.
    /// </summary>
    private void LeerenUndFreigeben(List<Control> alte, Action leeren)
    {
        leeren();
        if (alte.Count == 0) return;
        void Freigeben() { foreach (var c in alte) c.Dispose(); }
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Freigeben);
        else Freigeben();
    }

    private void PoolAufbauen()
    {
        _pool.SuspendLayout();
        _poolTipps.RemoveAll();
        LeerenUndFreigeben(_pool.Controls.Cast<Control>().ToList(), () => _pool.Controls.Clear());
        if (_plan.Tagesmodus)
        {
            _pool.Controls.Add(new Label
            {
                Text = "Ablage", Image = Symbole.Get("vormerkung", 32), ImageAlign = ContentAlignment.TopCenter, TextAlign = ContentAlignment.BottomCenter, Width = 64, Height = 54,
                BorderStyle = BorderStyle.FixedSingle, BackColor = Ui.BlauSehrHell, Margin = new Padding(3, 3, 3, 6),
            });
            _poolTipps.SetToolTip(_pool.Controls[^1], "Stunde hierher ziehen = neben den Stundenplan legen (Vormerkung). Von hier in eine andere Position oder Woche ziehen.");
            foreach (var vm in D.Vormerkungen.Where(v => v.Offen > 0 && (_typ switch
                     {
                         ElementTyp.Klasse => v.KlassenIds.Contains(_id),
                         ElementTyp.Lehrer => v.LehrerIds.Contains(_id),
                         _ => false,
                     })))
            {
                var fach = vm.FachId is int fid ? Ix.Faecher.GetValueOrDefault(fid) : null;
                var kachel = new Stapel(null, vm.Offen, 1, Ui.Farbe(fach?.Hintergrund ?? 0, Color.FromArgb(255, 236, 200)), fach?.Kurzname ?? "?", _typ == ElementTyp.Lehrer ? Ix.KKlassen(vm.KlassenIds) : string.Join(",", vm.LehrerIds.Select(Ix.KLehrer)), $"Vormerkung {vm.Id}: {vm.Text}");
                var id = vm.Id;
                Steuerelemente.Ziehschwelle.Anbinden(kachel, _ => "vormerkung:" + id, DragDropEffects.Move);
                _pool.Controls.Add(kachel);
                _poolTipps.SetToolTip(kachel, kachel.Tipp);
            }
            _pool.ResumeLayout();
            return;
        }
        var offenGesamt = _typ == ElementTyp.Raum ? 0 : Ix.UnterrichteVon(_typ, _id).Where(u => !u.Ignorieren).Sum(u => Ix.NichtVerplant(u));
        var titel = new Label { Text = $"Nicht verplant ({offenGesamt})", Font = Ui.SchriftFett, AutoSize = true, Margin = new Padding(2, 2, 2, 6) };
        _pool.Controls.Add(titel);
        _pool.SetFlowBreak(titel, true);
        if (_typ != ElementTyp.Raum)
        {
            // offene Stunden als Stapel in ihrer Blockgröße (Doppelstunde doppelt hoch), mehrere gleich lange Blöcke gestapelt;
            // Strg+Klick in die Ablage teilt Doppelstunden und Blöcke in Einzelstunden (Handbuch 5.2.1)
            foreach (var u in Ix.UnterrichteVon(_typ, _id).Where(u => !u.Ignorieren && Ix.NichtVerplant(u) > 0).OrderBy(u => u.Id))
            {
                var fach = string.Join(",", u.FachIds.Select(f => Ix.KFach(f)).Distinct());
                var info = _typ == ElementTyp.Lehrer ? Ix.KKlassen(u.KlassenIds) : string.Join(",", u.LehrerIds.Select(Ix.KLehrer));
                var fachFarbe = u.FachIds.Select(f => Ix.Faecher.GetValueOrDefault(f)).FirstOrDefault(f => f is { Hintergrund: not 0 });
                foreach (var (b, anzahl) in PoolStapel(u))
                {
                    var block = new PoolBlock(u, b, fach.Length > 0 ? fach : "?", info, (u.Zeilen.Count > 1 ? "." : ""), anzahl, Ix.NichtVerplant(u),
                        fachFarbe is null ? PlanAnsicht.Grund : Ui.Farbe(fachFarbe.Hintergrund, PlanAnsicht.Grund));
                    block.MouseDown += (_, e) =>
                    {
                        if (e.Button != MouseButtons.Left) return;
                        // Strg+Klick: Doppelstunden teilen bzw. wieder zusammenfassen
                        if ((ModifierKeys & Keys.Control) != 0) { PoolTeilen(); return; }
                        // Umschalt+Klick: mehrere Unterrichte markieren und gemeinsam verplanen
                        if ((ModifierKeys & Keys.Shift) != 0)
                        {
                            var neu = !block.Markiert;
                            foreach (var x in _pool.Controls.OfType<PoolBlock>().Where(x => x.Unterricht == u)) { x.Markiert = neu; x.Invalidate(); }
                            return;
                        }
                        LupeFuellen(null, u);
                    };
                    // Verplanen durch Ziehen erst nach echter Mausbewegung (ein Klick zeigt nur die Lupe)
                    Steuerelemente.Ziehschwelle.Anbinden(block, _ =>
                    {
                        if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) return null;
                        var markiert = _pool.Controls.OfType<PoolBlock>().Where(x => x.Markiert).Select(x => x.Unterricht.Id).Distinct().ToList();
                        return markiert.Count > 1 && markiert.Contains(u.Id) ? "unterricht:" + string.Join(",", markiert) : $"unterricht:{u.Id}|{block.Laenge}";
                    }, DragDropEffects.Move);
                    _pool.Controls.Add(block);
                    _poolTipps.SetToolTip(block, block.Tipp);
                }
            }
        }
        _pool.ResumeLayout();
    }

    /// <summary>Selbsttest: Blöcke unter „nicht verplant“ (U-Nr., Blocklänge, Höhe).</summary>
    internal List<(int Unterricht, int Laenge, int Hoehe)> PoolBloecke => _pool.Controls.OfType<PoolBlock>().Select(b => (b.Unterricht.Id, b.Laenge, b.Height)).ToList();

    /// <summary>
    /// Nicht verplanter Block eines Unterrichts in seiner Blockgröße wie im Vorbild: eine Einzelstunde als Kästchen, eine Doppelstunde
    /// doppelt so hoch usw. – mit Fach, Klasse bzw. Lehrer und Blocklänge; zum Verplanen in den Stundenplan ziehen.
    /// </summary>
    private sealed class PoolBlock : Control
    {
        /// <summary>Hinweistext der Kachel.</summary>
        public string Tipp { get; }
        /// <summary>Höhe einer Stunde im Block.</summary>
        public const int Einheit = 32;
        public Unterricht Unterricht { get; }
        public int Laenge { get; }
        public bool Markiert { get; set; }
        private readonly string _fach;
        private readonly string _info;
        private readonly string _praefix;

        /// <summary>Anzahl gleich langer Blöcke im Stapel.</summary>
        public int Anzahl { get; }
        private readonly int _offen;
        private readonly Color _farbe;

        public PoolBlock(Unterricht u, int laenge, string fach, string info, string praefix, int anzahl = 1, int offen = 0, Color? farbe = null)
        {
            Unterricht = u;
            Laenge = Math.Max(1, laenge);
            Anzahl = Math.Max(1, anzahl);
            _offen = offen;
            _farbe = farbe ?? PlanAnsicht.Grund;
            _fach = fach;
            _info = info;
            _praefix = praefix;
            Size = new Size(64, Laenge * Einheit + 2);
            Margin = new Padding(3);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Tipp = ($"U-Nr. {u.Id}: {(anzahl > 1 ? $"{anzahl} × " : "")}{(Laenge > 1 ? $"{Laenge}er-Block (Doppelstunde = 2)" : "Einzelstunde")} nicht verplant.\n" +
                "In den Stundenplan ziehen zum Verplanen. Strg+Klick teilt Doppelstunden in Einzelstunden, Umschalt+Klick markiert mehrere Unterrichte.");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Color.White);
            // gestapelt wie im Handbuch: weitere gleich lange Blöcke versetzt dahinter (innerhalb der Blockhöhe)
            var tiefe = Math.Min(Anzahl - 1, 3) * 3;
            for (var i = tiefe; i > 0; i -= 3)
            {
                var hinten = new Rectangle(i, tiefe - i, Width - 1 - tiefe, Height - 1 - tiefe);
                using (var b = new SolidBrush(_farbe)) g.FillRectangle(b, hinten);
                g.DrawRectangle(Pens.DimGray, hinten);
            }
            var r = new Rectangle(0, tiefe, Width - 1 - tiefe, Height - 1 - tiefe);
            using (var b = new SolidBrush(_farbe)) g.FillRectangle(b, r);
            var tf = Ui.Textfarbe(_farbe);
            // Stundenlinien im Block (gestrichelt) wie die Zeilen im Plan
            using (var p = new Pen(Color.FromArgb(150, 170, 190)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
                for (var i = 1; i < Laenge; i++) g.DrawLine(p, 2, r.Y + i * r.Height / Laenge, r.Right - 2, r.Y + i * r.Height / Laenge);
            g.DrawRectangle(Pens.Black, r);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var mitte = r.Y + Math.Max(1, (r.Height - 30) / 2);
            TextRenderer.DrawText(g, _praefix + _fach, Ui.SchriftFett, new Rectangle(2, mitte, r.Width - 3, 15), tf, flags);
            TextRenderer.DrawText(g, _info, Ui.SchriftKlein, new Rectangle(2, mitte + 15, r.Width - 3, 14), tf, flags);
            if (Laenge > 1) TextRenderer.DrawText(g, $"{Laenge} Std.", Ui.SchriftKlein, new Rectangle(2, r.Bottom - 14, r.Width - 4, 13), tf == Color.Black ? Color.FromArgb(40, 70, 120) : tf, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            // mehr als drei nicht verplante Stunden: Anzahl im Kreis (Handbuch 5.2.1)
            if (_offen > 3)
            {
                var kreis = new Rectangle(r.X + r.Width / 2 - 8, r.Y + 1, 16, 14);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White, kreis);
                g.DrawEllipse(Pens.Black, kreis);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                TextRenderer.DrawText(g, _offen.ToString(), Ui.SchriftKlein, kreis, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            if (Markiert) using (var p = new Pen(Color.FromArgb(255, 140, 0), 2.5f)) g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        }
    }

    /// <summary>Stapel nicht verplanter Stunden eines Unterrichts (bei mehr als drei Stunden mit Anzahl).</summary>
    private sealed class Stapel : Control
    {
        /// <summary>Hinweistext der Kachel.</summary>
        public string Tipp { get; }
        public Unterricht? Unterricht { get; }
        public bool Markiert { get; set; }
        private readonly int _anzahl;
        private readonly Color _farbe;
        private readonly string _fach;
        private readonly string _info;
        private readonly int _block;

        public Stapel(Unterricht? u, int anzahl, int block, Color farbe, string fach, string info, string? tip = null)
        {
            Unterricht = u;
            _anzahl = anzahl;
            _farbe = farbe;
            _fach = fach;
            _info = info;
            _block = block;
            Size = new Size(64, 42 + Math.Min(anzahl - 1, 3) * 3);
            Margin = new Padding(3);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Tipp = (tip ?? $"U-Nr. {u?.Id}: {anzahl} nicht verplante Stunde(n){(block > 1 ? $", Blocklänge {block}" : "")}. Strg+Klick markiert mehrere Unterrichte.");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var tiefe = Math.Min(_anzahl - 1, 3);
            for (var i = tiefe; i >= 0; i--)
            {
                var r = new Rectangle(i * 3, (tiefe - i) * 3, Width - 1 - tiefe * 3, Height - 1 - tiefe * 3);
                using (var b = new SolidBrush(_farbe)) g.FillRectangle(b, r);
                g.DrawRectangle(Pens.DimGray, r);
            }
            var top = new Rectangle(0, tiefe * 3, Width - 1 - tiefe * 3, Height - 1 - tiefe * 3);
            var tf = Ui.Textfarbe(_farbe);
            TextRenderer.DrawText(g, _fach + (_block > 1 ? $" ({_block})" : ""), Ui.SchriftFett, new Rectangle(top.X + 2, top.Y + 2, top.Width - 4, 16), tf, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, _info, Ui.SchriftKlein, new Rectangle(top.X + 2, top.Y + 18, top.Width - 4, 14), tf, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            if (_anzahl > 3) TextRenderer.DrawText(g, _anzahl.ToString(), Ui.SchriftFett, new Rectangle(top.Right - 16, top.Bottom - 15, 14, 14), Color.DarkRed, TextFormatFlags.Right);
            if (Markiert) using (var p = new Pen(Color.FromArgb(255, 140, 0), 2.5f)) g.DrawRectangle(p, top.X + 1, top.Y + 1, top.Width - 2, top.Height - 2);
        }
    }

    /// <summary>Stunde wählen wie per Mausklick (markiert sie und meldet sie an die verknüpften Fenster) – für Selbsttest und Tastatur.</summary>
    internal void StundeAnklicken(Planstunde p)
    {
        _plan.Mehrfach.Clear();
        _plan.Ausgewaehlt = p;
        _plan.Invalidate();
        AuswahlGeaendert(p);
    }

    /// <summary>Selbsttest: Ablegen wie per Drag &amp; Drop (z. B. „unterricht:12|2“ aus „nicht verplant“) an (tag, stunde).</summary>
    internal void SelbsttestAblegen(string daten, int tag, int stunde) => Abgelegt(daten, tag, stunde);

    /// <summary>Format nur für die Anzeige setzen (ohne Speichern), z. B. Einzelstunden mit Pausen im Selbsttest.</summary>
    internal void FormatAnzeigen(StundenplanFormat f)
    {
        _plan.Format = f;
        _planGroesse?.Invoke();
        _plan.Invalidate();
    }

    private void AuswahlGeaendert(Planstunde? p)
    {
        _plan.MarkierterUnterricht = p?.UnterrichtId;
        LupeFuellen(p);
        ReiterAufbauen();
        if (p == null || !Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u)) return;
        // nur die Zeilen des angezeigten Elements weitergeben (Kopplungen: Klassen dieses Lehrers, Lehrer dieser Klasse)
        var zeilen = Enumerable.Range(0, u.Zeilen.Count).Where(i => _typ switch
        {
            ElementTyp.Lehrer => u.Zeilen[i].LehrerId == _id,
            ElementTyp.Klasse => u.Zeilen[i].KlassenIds.Contains(_id),
            ElementTyp.Raum => p.RaumFuerZeile(i) == _id,
            _ => true,
        }).ToList();
        if (zeilen.Count == 0) zeilen = Enumerable.Range(0, u.Zeilen.Count).ToList();
        AppZustand.StundeWaehlen(u, p, this,
            zeilen.SelectMany(i => u.Zeilen[i].KlassenIds).Distinct().ToList(),
            zeilen.Select(i => u.Zeilen[i].LehrerId).Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList(),
            zeilen.Select(i => p.RaumFuerZeile(i)).Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList());
    }

    private bool? _lupeTages;

    /// <summary>Spalten der Stundenplanlupe: Regelplan (U-Nr, Lehr., Fa., Rm., Kla., Wst …) bzw. tagesaktuell (U-Nr, Lehr./Fa./Rm., Kla., Zeit, Schulwoche, Studt, Sondertext, Band).</summary>
    private void LupeSpalten(bool tages)
    {
        if (_lupeTages == tages) return;
        _lupeTages = tages;
        _lupe.Rows.Clear();
        _lupe.Columns.Clear();
        // Vorbild: dieselbe Unterrichtsliste im Stunden- und im Vertretungsmodus (U-Nr, „Lehr., Fa., Rm.“, Kla., Zeit, Schulwoche …)
        // Breiten wie im Original-Bildschirmfoto (kleiner Plan, 100 %): U-Nr 38 | Lehr., Fa., Rm. 94 | Kla. 33 | Zeit 32 | Schulwoche …
        var spalten = new[] { ("U", "U-Nr", 38), ("LFR", "Lehr., Fa., Rm.", 94), ("K", "Kla.", 33), ("Z", "Zeit", 32), ("W", "Schulwoche", 76), ("S", "Studt", 44), ("T", "Sondertext", 80), ("B", "Band", 40), ("Z2", "ZeilenText-2", 84), ("G", "Schülergruppe", 90) };
        foreach (var (n, t, w) in spalten)
            _lupe.Columns.Add(new DataGridViewTextBoxColumn { Name = n, HeaderText = t, Width = w, SortMode = DataGridViewColumnSortMode.NotSortable });
        _lupe.Columns[0].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        // Vorbild: Spalten über das Kontextmenü der Überschriftszeile ein- bzw. ausblenden
        LupeSpaltenSichtbarkeit();
        // Vorbild: Kopf „Lehr., Fa., Rm.“ orange hinterlegt
        _lupe.Columns["LFR"]!.HeaderCell.Style.BackColor = Ui.Erste;
    }

    /// <summary>Ausgeblendete Spalten der Lupe laut Format, Schriftgröße laut „Schriftgröße in %: Stundenlupe“.</summary>
    private void LupeSpaltenSichtbarkeit()
    {
        foreach (DataGridViewColumn c in _lupe.Columns) c.Visible = c.Index == 0 || !_plan.Format.LupeAusgeblendet.Contains(c.Name);
        // Schrift wie im Original-Bildschirmfoto: Arial 9 (100 %), Überschrift und Zeilen 21 Pixel hoch
        var groesse = Ui.TabellenSchrift.Size * Math.Clamp(_plan.Format.LupeSchriftProzent, 50, 300) / 100f;
        if (Math.Abs((_lupe.DefaultCellStyle.Font?.Size ?? 0f) - groesse) > 0.1f || _lupe.DefaultCellStyle.Font?.Name != Ui.TabellenSchrift.Name)
        {
            _lupe.DefaultCellStyle.Font = new Font(Ui.TabellenSchrift.FontFamily, groesse);
            _lupe.ColumnHeadersDefaultCellStyle.Font = Ui.TabellenSchrift;
            _lupe.RowTemplate.Height = _lupe.ColumnHeadersHeight = Math.Max(21, _lupe.DefaultCellStyle.Font.Height + 6);
        }
    }

    /// <summary>Vorbild: Kontextmenü der Überschriftszeile der Lupe – Spalten ein- bzw. ausblenden (wird im Format gespeichert).</summary>
    private void LupeKopfMenue(Point pt)
    {
        var cm = new ContextMenuStrip { Font = Ui.Schrift };
        foreach (DataGridViewColumn c in _lupe.Columns)
        {
            if (c.Index == 0) continue;
            var spalte = c;
            var it = new ToolStripMenuItem(c.HeaderText) { Checked = c.Visible, CheckOnClick = true };
            it.Click += (_, _) =>
            {
                var f = Kopie(_plan.Format);
                f.LupeAusgeblendet.Remove(spalte.Name);
                if (!it.Checked) f.LupeAusgeblendet.Add(spalte.Name);
                FormatSpeichern(f, f.Name);
                LupeSpaltenSichtbarkeit();
            };
            cm.Items.Add(it);
        }
        cm.Show(_lupe, pt);
    }

    private void LupeFuellen(Planstunde? p, Unterricht? unv = null)
    {
        LupeSpaltenSichtbarkeit();
        if (_plan.Tagesmodus) return;
        LupeSpalten(false);
        _lupe.Rows.Clear();
        var u = unv ?? (p != null ? Ix.Unterrichte.GetValueOrDefault(p.UnterrichtId) : null);
        if (u != null)
        {
            var zeit = p != null && D.Zeitraster.Zeit(p.Tag, p.Stunde) is { } zt ? $"{zt.Beginn:H\\:mm}-{zt.Ende:H\\:mm}" : "";
            var wochen = Wochen(u.VonDatum ?? D.Einstellungen.SchuljahrVon, u.BisDatum ?? D.Einstellungen.SchuljahrBis);
            for (var i = 0; i < u.Zeilen.Count; i++)
            {
                var z = u.Zeilen[i];
                var raum = p is null ? Ix.KRaum(z.Wunschraum) : Ix.KRaum(p.RaumFuerZeile(i));
                // Vorbild: anderer Raum als beim Unterricht eingetragen (z. B. Ausweichraum) – eingetragener Raum in Klammern
                if (p is not null && z.Wunschraum is int wr && p.RaumFuerZeile(i) is int vr && vr != wr) raum += $" ({Ix.KRaum(wr)})";
                var lfr = string.Join(", ", new[] { Ix.KLehrer(z.LehrerId), Ix.KFach(z.FachId), raum }.Where(x => x.Length > 0));
                var studt = D.Klassen.Where(k => z.KlassenIds.Contains(k.Id)).Sum(k => k.Schuelerzahl);
                // Vorbild: Sondertext = Text bzw. Beschreibung des Unterrichts, Zeilentext der Kopplungszeile und Text zu dieser Stundenplanstunde
                var sonder = string.Join(" ", new[] { i == 0 ? u.Text : "", i == 0 ? u.Kommentar : "", z.Zeilentext, i == 0 ? p?.Text ?? "" : "" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var r = _lupe.Rows.Add(i == 0 ? u.Id + (p?.Fixiert == true ? "*" : "") : "", lfr, Ix.KKlassen(z.KlassenIds), zeit, wochen, studt > 0 ? studt.ToString() : "",
                    sonder, u.Band, z.Zeilentext2, u.Schuelergruppe);
                _lupe.Rows[r].Tag = u;
            }
        }
        // Vorbild: letzte Zeile mit der Zahl der noch nicht verplanten Stunden – „+3“ für den gewählten Unterricht, „-3“ für das Element
        var offen = u != null ? Ix.NichtVerplant(u) : _typ == ElementTyp.Raum ? 0 : Ix.UnterrichteVon(_typ, _id).Where(x => !x.Ignorieren).Sum(x => Ix.NichtVerplant(x));
        var summe = _lupe.Rows.Add((u != null ? "+" : "-") + offen, "", "", "", "", "", "", "", "", "");
        var zeile = _lupe.Rows[summe];
        zeile.Cells[0].ToolTipText = u != null ? $"{offen} nicht verplante Stunde(n) von U-Nr. {u.Id}" : $"{offen} nicht verplante Stunde(n) von {Ix.Element(_typ, _id)?.Kurzname}";
        if (u is null)
            foreach (var c in new[] { 0, 1 }) { zeile.Cells[c].Style.BackColor = Ui.ZelleAktivVertretung; zeile.Cells[c].Style.SelectionBackColor = Ui.ZelleAktivVertretung; }
        _lupe.ClearSelection();
    }

    /// <summary>Selbsttest: Text der Zeile mit den nicht verplanten Stunden („+3“ bzw. „-3“).</summary>
    internal string LupeOffenText => _lupe.Rows.Count > 0 ? _lupe.Rows[^1].Cells[0].Value?.ToString() ?? "" : "";

    private void ReiterAufbauen()
    {
        if (!_alleElemente.Checked) return;
        var p = _plan.Ausgewaehlt;
        if (p is null || !Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u)) return;
        _laden = true;
        LeerenUndFreigeben(_reiter.TabPages.Cast<Control>().ToList(), () => _reiter.TabPages.Clear());
        void Add(ElementTyp t, int id)
        {
            var e = Ix.Element(t, id);
            if (e is null) return;
            var tp = new TabPage(e.Kurzname) { Tag = (t, id) };
            _reiter.TabPages.Add(tp);
            if (t == _typ && id == _id) _reiter.SelectedTab = tp;
        }
        foreach (var k in u.KlassenIds) Add(ElementTyp.Klasse, k);
        foreach (var l in u.LehrerIds) Add(ElementTyp.Lehrer, l);
        foreach (var r in p.Raeume.Where(r => r.HasValue)) Add(ElementTyp.Raum, r!.Value);
        _laden = false;
    }

    // ------------------------------------------------------------------------------------------
    // Planen
    // ------------------------------------------------------------------------------------------

    private void Abgelegt(string daten, int tag, int stunde)
    {
        if (daten.StartsWith("tag:") || daten.StartsWith("vormerkung:")) { TagesAbgelegt(daten, tag, stunde); return; }
        if (_plan.Tagesmodus) return;
        if (RegelplanNurAnzeige) { Ui.Info("Im Vertretungsmodus zeigt der Zeitbereich „Periode“ den Regelplan nur an. Zum Verlegen bitte den Zeitbereich „Woche“ wählen (rechte Maustaste › Zeitbereich)."); return; }
        if (daten.StartsWith("plan:"))
        {
            var (prim, alle) = PlanAnsicht.PlanDaten(daten);
            if (prim is null) return;
            var dt = tag - prim.Tag;
            var ds = stunde - prim.Stunde;
            if (dt == 0 && ds == 0) return;
            // eine Stunde bzw. ein ganzer Block eines Unterrichts: frei = verschieben, sonst Rückfrage „Block speichern“ (Handbuch 5.2.5/5.2.8)
            // (einzeln markierte Stunden mit Lücke behalten ihren Abstand, siehe MehrereVerschieben)
            if (alle.All(x => x.UnterrichtId == prim.UnterrichtId && x.Tag == prim.Tag) && alle.Max(x => x.Stunde) - alle.Min(x => x.Stunde) + 1 == alle.Count)
            {
                BlockAblegen(alle, tag, alle.Min(x => x.Stunde) + ds);
                return;
            }
            MehrereVerschieben(alle, dt, ds);
        }
        else if (daten.StartsWith("unterricht:"))
        {
            var (uids, gewuenscht) = UnterrichtDaten(daten);
            uids = uids.Where(i => Ix.Unterrichte.ContainsKey(i)).ToList();
            if (uids.Count == 0) return;
            var unts = uids.Select(i => Ix.Unterrichte[i]).Where(u => Ix.NichtVerplant(u) > 0).ToList();
            if (unts.Count == 0) { Ui.Info("Alle Stunden dieses Unterrichts sind bereits verplant."); return; }
            // Einzelner Unterricht: ganzen Block (Doppelstunde, 3er-, 4er-Block) verplanen – bzw. den gezogenen Block aus „nicht verplant“
            var laenge = unts.Count == 1 ? Math.Min(Ix.NichtVerplant(unts[0]), Math.Max(1, gewuenscht ?? NaechsterBlock(unts[0]))) : 1;
            if (stunde + laenge - 1 > D.Zeitraster.StundenProTag) laenge = 1;
            if (unts.FirstOrDefault(u => Planungsdienst.EigeneAmZiel(D, u.Id, tag, stunde, laenge)) is { } doppelt) { SchonVerplantMelden(doppelt.Id, tag, stunde); return; }
            if (unts.Count == 1 && FachZweimalAmTag(unts[0], tag, stunde, null)
                && !Warnhinweis.Frage(this, "fach2x", $"Fach 2x / Tag\nTrotzdem verplanen ? (Unterricht: {unts[0].Id})", dauerhaft: true)) return;
            var stellen = Enumerable.Range(stunde, laenge).Select(s => (tag, s)).ToList();
            var behindernd = unts.SelectMany(u => Behinderung.AnStellen(D, Ix, u, stellen)).Where(h => !uids.Contains(h.Unterricht.Id))
                .DistinctBy(h => D.Stundenplan.IndexOf(h.Planstunde)).ToList();
            var weg = new List<int>();
            var raumKollision = false;
            if (behindernd.Count > 0)
            {
                var anlass = unts.Count > 1 ? $"{unts.Count} Unterrichte gleichzeitig in {Planungsdienst.Tagname(D, tag)}-{stunde} verplanen"
                    : $"{(laenge > 1 ? $"{laenge}er-Block" : "Stunde")} verplanen: U-Nr. {unts[0].Id} {Ix.UnterrichtText(unts[0])} in {Planungsdienst.Tagname(D, tag)}-{stunde}";
                // ein Unterricht: Rückfrage „Block speichern“ wie im Handbuch (Kap. 5.2.8), mehrere: „Soll behindernder Unterricht entplant werden?“
                if (unts.Count == 1)
                {
                    if (NeuAblegenFragen(unts[0], tag, stunde, laenge, behindernd) is not { } a) return;
                    if (a.Entplanen) weg = behindernd.Select(h => D.Stundenplan.IndexOf(h.Planstunde)).Where(i => i >= 0).ToList();
                    raumKollision = a.RaumKollision;
                }
                else
                {
                    var antwort = BehinderungsAbfrage.Fragen(this, D, Ix, behindernd, anlass);
                    if (antwort == BehinderungsAntwort.Abbrechen) return;
                    if (antwort == BehinderungsAntwort.Entplanen) weg = behindernd.Select(h => D.Stundenplan.IndexOf(h.Planstunde)).Where(i => i >= 0).ToList();
                }
            }
            // Violettes Feld (Handbuch 5.2.1): Raum und Ausweichräume belegt – verdrängen, Kollision erzeugen oder Raum nicht verplanen
            var raumWahl = RaumBelegtWahl.RaumNichtVerplanen;
            if (behindernd.Count == 0 && unts.Count == 1 && Planungsdienst.Status(D, Ix, unts[0], tag, stunde, laenge) == Feldstatus.KeinRaum)
            {
                var probe = new Planstunde { UnterrichtId = unts[0].Id, Tag = tag, Stunde = stunde, Raeume = Planungsdienst.RaeumeSuchen(D, Ix, unts[0], tag, stunde) };
                var w = OptionenDialog.Fragen(this, "Raum belegt", RaumBelegtVerplanen.Fragetext(D, Ix, probe), RaumBelegtVerplanen.Optionen, 2);
                if (w is null) return;
                raumWahl = (RaumBelegtWahl)w.Value;
            }
            Planstunde? neu = null;
            Aendern(laenge > 1 ? $"{laenge}er-Block verplanen" : unts.Count > 1 ? "Stunden gleichzeitig verplanen" : "Stunde verplanen", AenderungsArt.Stundenplan, d =>
            {
                var entfernen = weg.Select(i => d.Stundenplan[i]).ToList();
                foreach (var x in entfernen) d.Stundenplan.Remove(x);
                foreach (var u in unts.Select(x => d.Unterrichte.First(y => y.Id == x.Id)))
                    for (var k = 0; k < laenge; k++)
                    {
                        // nicht „neu ??= Verplanen(…)“: das würde nach der ersten Stunde nichts mehr verplanen
                        var p = Planungsdienst.Verplanen(d, u, tag, stunde + k, false);
                        RaumBelegtVerplanen.Anwenden(d, p, raumWahl);
                        if (raumKollision) Ziehbewertung.RaumKollisionSetzen(new DatenIndex(d), u, p);
                        neu ??= p;
                    }
            });
            _plan.Ausgewaehlt = neu;
            Neuaufbau(false);
        }
    }

    /// <summary>
    /// Stünde der Unterricht danach zweimal am Tag (nicht als Doppelstunde bzw. Block direkt daneben)? Wie im Vorbild „Fach 2x / Tag“.
    /// </summary>
    private bool FachZweimalAmTag(Unterricht u, int tag, int stunde, Planstunde? ausser)
    {
        var andere = D.Stundenplan.Where(x => x.UnterrichtId == u.Id && !ReferenceEquals(x, ausser) && x.Tag == tag).Select(x => x.Stunde).ToHashSet();
        if (andere.Count == 0) return false;
        // zusammenhängend (Block): von der Zielstunde aus lückenlos erreichbar
        var block = new HashSet<int> { stunde };
        for (var s = stunde - 1; andere.Contains(s); s--) block.Add(s);
        for (var s = stunde + 1; andere.Contains(s); s++) block.Add(s);
        return andere.Any(s => !block.Contains(s));
    }

    /// <summary>Wie im Vorbild: konnte ein bisheriger Raum am Ziel nicht verplant werden (gesperrt bzw. zu klein), kurzer Hinweis.</summary>
    private void RaeumeNichtVerplantMelden(List<int> vorher, Planstunde? neu)
    {
        if (neu is null || vorher.Count == 0) return;
        var jetzt = neu.Raeume.Where(r => r.HasValue).Select(r => r!.Value).ToHashSet();
        foreach (var r in vorher.Where(r => !jetzt.Contains(r)))
            Warnhinweis.Hinweis(this, "raumNichtVerplant", $"{Ix.KRaum(r)}: Raum gesperrt oder zu klein\nRaum nicht verplant");
    }

    /// <summary>Länge des nächsten noch nicht verplanten Blocks (Blöcke und Doppelstunden laut Unterricht).</summary>
    private int NaechsterBlock(Unterricht u) => Planungsdienst.OffeneBloecke(D, Ix, u).FirstOrDefault(1);

    /// <summary>Gezogene Unterrichte („unterricht:12,13“) und ggf. die Blocklänge des gezogenen Blocks („unterricht:12|2“).</summary>
    internal static (List<int> Ids, int? Laenge) UnterrichtDaten(string daten)
    {
        var teile = daten[11..].Split('|');
        var ids = teile[0].Split(',').Select(x => int.TryParse(x, out var i) ? i : -1).Where(i => i >= 0).ToList();
        int? laenge = teile.Length > 1 && int.TryParse(teile[1], out var l) && l > 0 ? l : null;
        return (ids, laenge);
    }

    /// <summary>Mehrere markierte Stunden (oder einen Block) gemeinsam um denselben Abstand verschieben.</summary>
    private void MehrereVerschieben(List<Planstunde> alle, int dt, int ds, bool kollisionErzeugen = false)
    {
        var konflikte = new List<string>();
        foreach (var p in alle)
        {
            if (!Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u)) return;
            int t = p.Tag + dt, st = p.Stunde + ds;
            if (t < 0 || t >= D.Zeitraster.TageProWoche || st < 1 || st > D.Zeitraster.StundenProTag) { Ui.Info("Die Stunden passen an dieser Position nicht in das Zeitraster."); return; }
            if (Planungsdienst.EigeneAmZiel(D, u.Id, t, st, 1, alle)) { SchonVerplantMelden(u.Id, t, st); return; }
            konflikte.AddRange(Planungsdienst.Hindernisse(D, Ix, u, t, st, alle).Select(h => $"{Planungsdienst.Tagname(D, t)} {st}.: U-Nr. {h.Unterricht.Id} {Ix.UnterrichtText(h.Unterricht)} ({h.Grund})"));
        }
        if (alle.Any(p => p.Fixiert) && !Ui.Frage("Unter den Stunden sind fixierte Stunden. Trotzdem verschieben?")) return;
        var entplanen = false;
        if (konflikte.Count > 0 && !kollisionErzeugen)
        {
            var hind = alle.SelectMany(p => Planungsdienst.Hindernisse(D, Ix, Ix.Unterrichte[p.UnterrichtId], p.Tag + dt, p.Stunde + ds, alle)).DistinctBy(h => D.Stundenplan.IndexOf(h.Planstunde)).ToList();
            var antwort = BehinderungsAbfrage.Fragen(this, D, Ix, hind, $"{alle.Count} Stunden verschieben");
            if (antwort == BehinderungsAntwort.Abbrechen) return;
            entplanen = antwort == BehinderungsAntwort.Entplanen;
        }
        var idxs = alle.Select(p => D.Stundenplan.IndexOf(p)).ToList();
        if (idxs.Any(i => i < 0)) return;
        Aendern($"{alle.Count} Stunden verschieben", AenderungsArt.Stundenplan, d =>
        {
            var stunden = idxs.Select(i => d.Stundenplan[i]).ToList();
            var ix = new DatenIndex(d);
            if (entplanen)
                foreach (var p in stunden)
                    foreach (var h in Planungsdienst.Hindernisse(d, ix, ix.Unterrichte[p.UnterrichtId], p.Tag + dt, p.Stunde + ds, stunden)) d.Stundenplan.Remove(h.Planstunde);
            foreach (var p in stunden) { p.Tag += dt; p.Stunde += ds; }
            // nacheinander, mit den übrigen verschobenen Stunden: von Hand gewählte Räume bleiben, kein Raum wird doppelt vergeben
            foreach (var p in stunden) p.Raeume = Planungsdienst.RaeumeSuchen(d, ix, ix.Unterrichte[p.UnterrichtId], p.Tag, p.Stunde, new[] { p }, p.Raeume);
        });
        Neuaufbau(false);
    }

    /// <summary>
    /// Tagesaktueller Plan: Verlegung, Tausch oder Vormerkung verplanen. Auf einer Stunde mit Tauschmöglichkeit fragt
    /// „Was wollen Sie … machen?“ (tauschen / nur dorthin verlegen), bei Kollision „Kollision in Zielstunde“
    /// (nicht verplanen / verdrängen (vormerken) / Kollision erzeugen).
    /// </summary>
    private void TagesAbgelegt(string daten, int tag, int stunde)
    {
        if (_plan.DatumVon(tag) is not DateOnly ziel) return;
        if (daten.StartsWith("vormerkung:") && int.TryParse(daten[11..], out var vid))
        {
            Aendern("Vormerkung verplanen", AenderungsArt.Vertretung, d => Tagesverlegung.VormerkungVerplanen(d, d.Vormerkungen.First(v => v.Id == vid), ziel, stunde, AppZustand.Benutzer));
            Neuaufbau(false);
            return;
        }
        var t = daten.Split(':');
        var von = DateOnly.ParseExact(t[1], "yyyyMMdd");
        var vonStunde = int.Parse(t[2]);
        var uid = int.Parse(t[3]);
        int? zeile = int.Parse(t[4]) is var z && z >= 0 ? z : null;
        var laenge = t.Length > 5 && int.TryParse(t[5], out var l5) ? Math.Max(1, l5) : 1;
        if (von == ziel && vonStunde == stunde) return;
        if (stunde + laenge - 1 > D.Zeitraster.StundenProTag) { Ui.Info("Der Block passt an dieser Position nicht mehr in den Tag."); return; }
        var a = Tagesverlegung.Analysieren(D, von, vonStunde, uid, zeile, laenge, ziel, stunde);
        if (a.Schritte.Count == 0) return;
        var tpVon = Tagesplan.Berechnen(D, von);
        if (a.Schritte.Any(x => tpVon.Stunde(x.VonStunde).Any(e => (e.Regel?.Unterricht.Id ?? e.Vertretung?.UnterrichtId) == uid &&
                (e.Regel?.Planstunde.Fixiert == true || e.Vertretung?.Fixiert == true))) &&
            !Ui.Frage($"Eine Unterrichtsstunde ist für die Vertretungsplanung fixiert.\n{Planungsdienst.TageKurz[((int)von.DayOfWeek + 6) % 7]}-{vonStunde}\nU-Nr {uid}\n\nTrotzdem fortfahren?")) return;
        var modus = VerlegeModus.Verlegen;
        if (a.TauschMoeglich)
        {
            var w = OptionenDialog.Fragen(this, "Frage", Tagesverlegung.TauschFrage(D, a), new[] { "mit dortiger Unterrichtsstunde tauschen", "nur dorthin verlegen" });
            if (w is null) return;
            if (w == 0) modus = VerlegeModus.Tauschen;
            // „nur dorthin verlegen“: einfache Verlegung, die dortige Stunde bleibt stehen (Kollisionsfrage nur bei weiterem Unterricht)
            else a = a.NurDorthin();
        }
        if (modus != VerlegeModus.Tauschen && a.Kollision)
        {
            var w = OptionenDialog.Fragen(this, "Frage", Tagesverlegung.KollisionsFrage(D, a), new[] { "Unterricht nicht verplanen.", "Behindernden Unterricht verdrängen (vormerken)", "Kollision erzeugen" }, 1);
            if (w is null or 0) return;
            modus = w == 1 ? VerlegeModus.Verdraengen : VerlegeModus.Kollision;
        }
        if (modus != VerlegeModus.Tauschen && a.LehrerAbwesend && !Ui.Frage("Ein beteiligter Lehrer ist zu diesem Zeitpunkt abwesend. Trotzdem verlegen? (Es entsteht eine offene Vertretung.)")) return;
        if (RaumWahl(a, modus) is not { } raeume) return;
        var offenVorher = D.Vertretungen.Where(v => v.RaumOffen).Select(v => v.Id).ToHashSet();
        var ok = Aendern(modus switch
        {
            VerlegeModus.Tauschen => "Stundentausch",
            VerlegeModus.Verdraengen => "Verlegung mit Verdrängung",
            _ => laenge > 1 ? $"Block verlegen ({laenge} Stunden)" : "Stundenverlegung",
        }, AenderungsArt.Vertretung, d => Tagesverlegung.Ausfuehren(d, a, modus, AppZustand.Benutzer, raeume));
        Neuaufbau(false);
        if (ok) RaumOffenHinweis(raeume, offenVorher);
    }

    /// <summary>
    /// Räume beim Verlegen: unterscheidet sich der bisherige Raum vom Raum zur neuen Zeit, „Räume mitnehmen oder belassen?“;
    /// ist der gewählte Raum dann belegt oder gesperrt, wird gefragt, wer eine Raumvertretung erhält bzw. ob eine Kollision
    /// entstehen soll. null = abgebrochen.
    /// </summary>
    private VerlegeRaumWahl? RaumWahl(VerlegeAnalyse a, VerlegeModus modus)
    {
        var zeilen = Verlegungsraeume.Zeilen(D, a);
        var mitnahme = RaumMitnahme.Automatisch;
        if (Verlegungsraeume.MitnahmeFrageNoetig(zeilen))
        {
            var w = Ui.Auswahl(Verlegungsraeume.MitnahmeText(D, a, zeilen), "UntPlan - Räume mitnehmen oder belassen?", new[] { "Mitnehmen", "Belassen" });
            if (w is null) return null;
            mitnahme = w == 0 ? RaumMitnahme.Mitnehmen : RaumMitnahme.Belassen;
        }
        var konflikte = Verlegungsraeume.Konflikte(D, a, modus, mitnahme, zeilen);
        if (konflikte.Count == 0) return new VerlegeRaumWahl(mitnahme);
        var andere = Verlegungsraeume.AndereRaumvertretungMoeglich(konflikte);
        var antwort = Ui.Auswahl(Verlegungsraeume.KonfliktText(D, a.Ziel, konflikte), konflikte.Any(k => k.Gesperrt) ? "UntPlan - Raum gesperrt" : "UntPlan - Raum belegt",
            new[] { "Verlegen und Raumvertretung für meinen Unterricht", "Raumvertretung für den anderen Unterricht", "Kollision erzeugen" }, 0, new[] { true, andere, true });
        if (antwort is null) return null;
        if (antwort == 2 && konflikte.Any(k => k.Gesperrt) && !Ui.Frage("Der Raum ist gesperrt. Trotzdem dort verplanen?", "UntPlan - Frage")) return null;
        return new VerlegeRaumWahl(mitnahme, antwort switch { 0 => RaumBelegtLoesung.EigeneRaumvertretung, 1 => RaumBelegtLoesung.AndereRaumvertretung, _ => RaumBelegtLoesung.Kollision });
    }

    /// <summary>Nach der Verlegung: hat eine Stunde keinen freien Raum bekommen („???“), den Dialog „Raum zuordnen“ anbieten.</summary>
    private void RaumOffenHinweis(VerlegeRaumWahl raeume, HashSet<int> offenVorher)
    {
        if (raeume.Belegt is not (RaumBelegtLoesung.EigeneRaumvertretung or RaumBelegtLoesung.AndereRaumvertretung)) return;
        var offen = D.Vertretungen.Where(v => v.RaumOffen && !offenVorher.Contains(v.Id)).ToList();
        if (offen.Count == 0) return;
        if (Ui.Frage($"Für {offen.Count} Stunde(n) wurde kein freier Raum gefunden (Raum offen „???“).\n\nJetzt einen Raum zuordnen?", "UntPlan - Raumvertretung"))
            RaumZuordnenVertretungDialog.Zeigen(this, offen[0]);
    }

    /// <summary>Stundenplanlupe im tagesaktuellen Plan (Stunde hierher ziehen = Entfall).</summary>
    private void TagesLupe(TagesEintrag? e)
    {
        LupeSpalten(true);
        _lupe.Rows.Clear();
        if (e is null) return;
        var v = e.Vertretung;
        var u = e.Unterricht;
        var lehrer = string.Join(",", e.LehrerIds.Select(Ix.KLehrer)) + (v?.LehrerId is int l && !e.LehrerIds.Contains(l) ? $" ({Ix.KLehrer(l)})" : "");
        var lfr = string.Join(", ", new[] { lehrer, Ix.KFach(e.FachId), string.Join(",", e.RaumIds.Select(Ix.KRaum)) }.Where(x => x.Length > 0));
        var zeit = D.Zeitraster.Zeit(e.Regel?.Planstunde.Tag ?? -1, e.Stunde) is { } z ? $"{z.Beginn:H\\:mm}-{z.Ende:H\\:mm}" : "";
        var von = u?.VonDatum ?? D.Einstellungen.SchuljahrVon;
        var bis = u?.BisDatum ?? D.Einstellungen.SchuljahrBis;
        var wochen = Wochen(von, bis);
        var studt = D.Klassen.Where(k => e.KlassenIds.Contains(k.Id)).Sum(k => k.Schuelerzahl);
        var sondertext = v is null ? u?.Text ?? "" : $"{Core.Vertretungsplanung.Vertretungsplan.ArtText(v.Art)} {v.Text}".Trim();
        var zeile = e.Regel?.ZeilenIndex ?? v?.ZeilenIndex ?? 0;
        var zeilenText = u?.Zeilen.ElementAtOrDefault(zeile)?.Zeilentext2 ?? "";
        // Vertretung/Änderung wie im Vorbild mit „*“ hinter der Nummer
        var nr = u is null ? (v != null ? "V" + v.Id : "") : u.Id + (v != null ? "*" : "");
        var r = _lupe.Rows.Add(nr, lfr, Ix.KKlassen(e.KlassenIds), zeit, wochen, studt > 0 ? studt.ToString() : "", sondertext, u?.Band ?? "", zeilenText, u?.Schuelergruppe ?? "");
        // gewählte Stunde orange wie im Vorbild
        _lupe.Rows[r].DefaultCellStyle.BackColor = Ui.ZelleAktivVertretung;
        _lupe.Rows[r].DefaultCellStyle.SelectionBackColor = Ui.ZelleAktivVertretung;
    }

    /// <summary>Entfall eines Sondereinsatzes: Rückfrage, ob er gelöscht werden soll (null = kein Sondereinsatz betroffen).</summary>
    internal static bool? SondereinsatzLoeschenFragen(IEnumerable<Vertretung> sondereinsaetze) =>
        sondereinsaetze.Any() ? Ui.Frage(Vertretungen.SondereinsatzLoeschenFrage, "UntPlan - Frage") : null;

    /// <summary>Alle Änderungen der gewählten Stunde zurücknehmen (manuelle Vertretungszeilen löschen).</summary>
    private void AenderungenRueckgaengig()
    {
        if (_plan.TagesAuswahl is not { } ta || ta.Eintrag.Vertretung is not { } v) { Ui.Info("Bitte im tagesaktuellen Stundenplan eine geänderte Stunde anklicken."); return; }
        Aendern("Änderungen rückgängig", AenderungsArt.Vertretung, d =>
        {
            // Verlegung bzw. Tausch: ganz aufheben (Ursprung wieder wie vorher, gefüllte offene Stunde wieder offen)
            if (d.Vertretungen.FirstOrDefault(x => x.Id == v.Id) is { } dv && Verlegungsaufhebung.IstVerlegung(d, dv))
            {
                Verlegungsaufhebung.Aufheben(d, dv);
                return;
            }
            var weg = d.Vertretungen.Where(x => x.Id == v.Id).ToList();
            foreach (var x in weg) d.Vertretungen.Remove(x);
            foreach (var t in weg.Select(x => x.Datum).Distinct()) Vertretungen.Aktualisieren(d, t);
        });
        Neuaufbau(false);
    }

    /// <summary>Einträge der Stunde für „Stunde ändern“: im Klassenplan alle Kopplungszeilen, im Lehrerplan nur die des Lehrers.</summary>
    private List<TagesEintrag> StundenEintraege(DateOnly datum, int stunde, TagesEintrag e)
    {
        var uid = e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId;
        if (uid is null || _typ == ElementTyp.Lehrer) return new() { e };
        return Tagesplan.Berechnen(D, datum).Stunde(stunde).Where(x => x.Findetstatt && (x.Unterricht?.Id ?? x.Vertretung?.UnterrichtId) == uid)
            .GroupBy(x => x.Regel?.ZeilenIndex ?? x.Vertretung?.ZeilenIndex ?? 0).Select(g => g.First()).ToList();
    }

    /// <summary>Kontextmenü des tagesaktuellen Stundenplans (wie im Original).</summary>
    private void TagesKontextmenue(Point pt, DateOnly datum, int stunde, TagesEintrag? e) => TagesMenue(datum, stunde, e).Show(_plan, pt);

    /// <summary>Selbsttest: Kontextmenü des tagesaktuellen Plans für eine Stunde aufbauen (ohne es anzuzeigen).</summary>
    internal ContextMenuStrip SelbsttestTagesMenue(DateOnly datum, int stunde, TagesEintrag? e) => TagesMenue(datum, stunde, e);

    private ContextMenuStrip TagesMenue(DateOnly datum, int stunde, TagesEintrag? e)
    {
        var cm = new ContextMenuStrip { Font = Ui.Schrift };
        var uid = e?.Unterricht?.Id ?? e?.Vertretung?.UnterrichtId;
        var zeile = e?.Regel?.ZeilenIndex ?? e?.Vertretung?.ZeilenIndex ?? 0;
        var findet = e?.Findetstatt == true;
        cm.Items.Add("Einstellungen", null, (_, _) => Einstellungen());
        var stpl = cm.Items.Add("Stundenplan-Stunde", null, (_, _) =>
        {
            if (uid is int u && Ix.Unterrichte.ContainsKey(u)) UnterrichtFenster.Zeigen(_typ is ElementTyp.Raum or ElementTyp.Fach ? ElementTyp.Unterricht : _typ, _typ is ElementTyp.Raum or ElementTyp.Fach ? null : _id);
        });
        stpl.Enabled = uid is int;
        var raum = cm.Items.Add("Raum zuordnen / löschen", null, (_, _) =>
        {
            if (RaumZuordnenVertretungDialog.Zeigen(this, datum, stunde, uid, uid.HasValue ? zeile : null, e?.Vertretung)) Neuaufbau(false);
        });
        raum.Enabled = findet;
        cm.Items.Add("Sondereinsatz / Stunde ändern", null, (_, _) =>
        {
            if (findet && e != null && uid is int) { if (StundeAendernDialog.Zeigen(this, datum, stunde, StundenEintraege(datum, stunde, e))) Neuaufbau(false); }
            else if (StundeAendernDialog.Neu(this, datum, stunde, _typ == ElementTyp.Klasse ? new[] { _id } : Array.Empty<int>(), _typ == ElementTyp.Lehrer ? new[] { _id } : Array.Empty<int>())) Neuaufbau(false);
        });
        var entfall = cm.Items.Add("Stunde entfallen lassen", null, (_, _) =>
        {
            if (uid is int uu) StundeEntfallenLassen(datum, stunde, uu, zeile);
        });
        entfall.Enabled = findet && uid is int;
        // Entfall rückgängig: angeklickte entfallene Stunde bzw. alle entfallenen Stunden der Zelle (auch Kopplungszeilen und
        // Entfälle neben einer stattfindenden Stunde); bei Doppelstunden/Blöcken wahlweise der ganze Block
        var kandidaten = EntfallKandidaten(datum, stunde, e);
        foreach (var k in kandidaten)
        {
            var name = kandidaten.Count > 1 ? $"Entfall rückgängig: {EntfallBeschreibung(k.Eintrag)}" : "Entfall rückgängig";
            var hinweis = EntfallWirkungText(datum, stunde, k.Unterricht, k.Zeile);
            var block = Entfallaufhebung.Block(D, k.Unterricht, k.Zeile, datum, stunde);
            if (block.Count > 1)
            {
                var b = (ToolStripMenuItem)cm.Items.Add($"{name} (Block {block[0]}.–{block[^1]}. Stunde)", Symbole.Get("rueckgaengig"), (_, _) => EntfallAufheben(datum, stunde, k.Unterricht, k.Zeile, true));
                b.ToolTipText = hinweis;
                var einzeln = (ToolStripMenuItem)cm.Items.Add($"{name} (nur {stunde}. Stunde)", null, (_, _) => EntfallAufheben(datum, stunde, k.Unterricht, k.Zeile, false));
                einzeln.ToolTipText = hinweis;
            }
            else
            {
                var i = (ToolStripMenuItem)cm.Items.Add(name, Symbole.Get("rueckgaengig"), (_, _) => EntfallAufheben(datum, stunde, k.Unterricht, k.Zeile, false));
                i.ToolTipText = hinweis;
            }
        }
        cm.Items.Add("Klausur erstellen", null, (_, _) => KlausurDialog.Neu(this, datum, stunde, e));
        var std = new ToolStripMenuItem("Stpl-Stunde: Standardformat") { Checked = _plan.Format.Standardformat };
        std.Click += (_, _) => { var f = Kopie(_plan.Format); f.Standardformat = !f.Standardformat; FormatSpeichern(f, f.Name); };
        cm.Items.Add(std);
        var text = cm.Items.Add("Text", null, (_, _) => TextZurVertretung(datum, stunde, e!));
        text.Enabled = findet && uid is int;
        var schueler = uid is int us ? D.Schueler.Where(x => x.KurswahlIds.Contains(us)).ToList() : new List<Schueler>();
        var stud = cm.Items.Add("Studenten", null, (_, _) => Ui.Info(string.Join("\n", schueler.Select(x => $"{x.Langname}, {x.Vorname}")), $"Studenten: U-Nr. {uid}"));
        stud.Enabled = schueler.Count > 0;
        cm.Items.Add(ZeitbereichMenue());
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add("Im HTML-Format kopieren", null, (_, _) => HtmlKopieren());
        // weitere Funktionen des Vertretungsmodus
        cm.Items.Add(new ToolStripSeparator());
        if (findet && uid is int uv)
            cm.Items.Add("Neben den Plan legen (Vormerkung)", Symbole.Get("vormerkung"), (_, _) =>
            {
                Aendern("Vormerkung", AenderungsArt.Vertretung, d => Tagesverlegung.Vormerken(d, datum, stunde, uv, _typ == ElementTyp.Lehrer ? zeile : null, VormerkungsQuelle.Stundenplan, AppZustand.Benutzer));
                Neuaufbau(false);
            });
        if (e?.Vertretung != null)
        {
            cm.Items.Add("Vertretungsvorschlag", Symbole.Get("vertretung"), (_, _) => { AppZustand.VertretungWaehlen(e.Vertretung); HauptFenster.Oeffnen("vorschlag", () => new VertretungsvorschlagFenster()); });
            cm.Items.Add("Änderungen rückgängig", Symbole.Get("rueckgaengig"), (_, _) => AenderungenRueckgaengig());
        }
        if (cm.Items[^1] is ToolStripSeparator) cm.Items.RemoveAt(cm.Items.Count - 1);
        return cm;
    }

    /// <summary>„Stunde entfallen lassen“ (Kontextmenü, Taste „-“).</summary>
    private void StundeEntfallenLassen(DateOnly datum, int stunde, int uid, int zeile)
    {
        if (VerlegungsAbfrage.VorEntfall(datum, stunde, uid, Aendern)) { Neuaufbau(false); return; }
        var zi = _typ == ElementTyp.Lehrer ? zeile : (int?)null;
        var seLoeschen = SondereinsatzLoeschenFragen(Vertretungen.SondereinsaetzeBeiEntfall(D, uid, zi, datum, stunde));
        Aendern("Entfall", AenderungsArt.Vertretung, d => Vertretungen.Entfallen(d, uid, zi, datum, stunde, AppZustand.Benutzer, seLoeschen));
        Neuaufbau(false);
    }

    /// <summary>
    /// Entfallene Stunden einer Zelle, die sich wiederherstellen lassen: zuerst die angeklickte, dann weitere Entfälle der Zelle.
    /// Im Lehrerplan je Kopplungszeile der Lehrkraft, sonst je Unterricht (alle entfallenen Kopplungszeilen).
    /// </summary>
    internal List<(int Unterricht, int? Zeile, TagesEintrag Eintrag)> EntfallKandidaten(DateOnly datum, int stunde, TagesEintrag? e)
    {
        var res = new List<(int Unterricht, int? Zeile, TagesEintrag Eintrag)>();
        void Pruefen(TagesEintrag x)
        {
            if ((x.Unterricht?.Id ?? x.Vertretung?.UnterrichtId) is not int u) return;
            int? zi = _typ == ElementTyp.Lehrer ? x.Regel?.ZeilenIndex ?? x.Vertretung?.ZeilenIndex ?? 0 : null;
            if (res.Any(r => r.Unterricht == u && r.Zeile == zi)) return;
            if (Entfallaufhebung.Moeglich(D, u, zi, datum, stunde)) res.Add((u, zi, x));
        }
        if (e != null) Pruefen(e);
        foreach (var x in _plan.EintraegeAmDatum(datum, stunde).Where(x => x.Status == TagesStatus.Entfall)) Pruefen(x);
        return res;
    }

    private string EntfallBeschreibung(TagesEintrag e) =>
        string.Join(" ", new[] { Ix.KFach(e.FachId), string.Join(",", (e.Regel?.LehrerId is int l ? new[] { l } : e.LehrerIds.ToArray()).Select(Ix.KLehrer)), Ix.KKlassen(e.KlassenIds) }.Where(t => t.Length > 0));

    private string EntfallWirkungText(DateOnly datum, int stunde, int uid, int? zeile)
    {
        var zeilen = Entfallaufhebung.Zeilen(D, uid, zeile, datum, stunde);
        var offen = zeilen.Count(v => Entfallaufhebung.WirkungVon(D, v) == Entfallaufhebung.Wirkung.Offen);
        return offen == 0 ? "Die Stunde findet wieder regulär statt."
            : offen == zeilen.Count ? "Die Lehrkraft ist abwesend: Die Stunde wird zur offenen Vertretung (???)."
            : "Teilweise: Stunden anwesender Lehrkräfte finden wieder statt, die übrigen werden offene Vertretungen (???).";
    }

    /// <summary>Entfall aufheben (Kontextmenü, Doppelklick, Taste „-“): wieder regulärer Unterricht bzw. offene Vertretung.</summary>
    internal int EntfallAufheben(DateOnly datum, int stunde, int uid, int? zeile, bool block)
    {
        var stunden = block ? Entfallaufhebung.Block(D, uid, zeile, datum, stunde) : new List<int> { stunde };
        if (stunden.Count == 0) return 0;
        var hinweis = EntfallWirkungText(datum, stunde, uid, zeile);
        var n = 0;
        if (!Aendern(stunden.Count > 1 ? $"Entfall aufgehoben ({stunden.Count} Stunden)" : "Entfall aufgehoben", AenderungsArt.Vertretung,
                d => { n = 0; foreach (var s in stunden) n += Entfallaufhebung.Aufheben(d, uid, zeile, datum, s, AppZustand.Benutzer); })) return 0;
        Neuaufbau(false);
        _plan.TagesAuswaehlen(datum, stunde, uid);
        AppZustand.Haupt?.StatusMelden($"Entfall aufgehoben ({Format.Datum(datum)}, {stunden[0]}.{(stunden.Count > 1 ? $"–{stunden[^1]}." : "")} Stunde): {hinweis}");
        return n;
    }

    /// <summary>Doppelklick bzw. Taste „-“ auf eine entfallene Stunde: Entfall des ganzen Blocks aufheben.</summary>
    private bool EntfallDirektAufheben(DateOnly datum, TagesEintrag e)
    {
        if (e.Status != TagesStatus.Entfall) return false;
        var k = EntfallKandidaten(datum, e.Stunde, e).FirstOrDefault(x => x.Eintrag == e);
        if (k.Eintrag is null) return false;
        EntfallAufheben(datum, e.Stunde, k.Unterricht, k.Zeile, true);
        return true;
    }

    private void TextZurVertretung(DateOnly datum, int stunde, TagesEintrag e)
    {
        var uu = e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId;
        if (uu is null) return;
        var zeile = e.Regel?.ZeilenIndex ?? e.Vertretung?.ZeilenIndex ?? 0;
        var text = Ui.Eingabe("Text zur Stunde (wird im Stundenplan und im Vertretungsplan ausgegeben):", "Text", e.Vertretung?.Text ?? "");
        if (text is null) return;
        Aendern("Text zur Vertretung", AenderungsArt.Vertretung, d =>
        {
            var v = e.Vertretung is { } x ? d.Vertretungen.First(y => y.Id == x.Id) : null;
            if (v is null)
            {
                v = new Vertretung
                {
                    Id = d.NeueId(), Datum = datum, Stunde = stunde, UnterrichtId = uu, ZeilenIndex = zeile, LehrerId = e.Regel?.LehrerId, VertreterId = e.Regel?.LehrerId,
                    FachId = e.FachId, KlassenIds = e.KlassenIds.ToList(), RaumId = e.Regel?.RaumId, VertretungsraumId = e.Regel?.RaumId, Art = VertretungsArt.UnterrichtGeaendert,
                    Quelle = VertretungsQuelle.Manuell, Bearbeitet = true,
                };
                d.Vertretungen.Add(v);
            }
            v.Text = text;
        });
        Neuaufbau(false);
    }

    /// <summary>Stundenplan im HTML-Format in die Zwischenablage (CF_HTML) kopieren.</summary>
    private void HtmlKopieren()
    {
        var html = Export.StundenplanHtml(D, _typ, _id);
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.Html, ClipboardHtml(html));
            data.SetData(DataFormats.Text, html);
            Clipboard.SetDataObject(data, true);
        }
        catch (Exception ex) { Ui.Fehler(ex); }
    }

    private static string ClipboardHtml(string fragment)
    {
        const string kopf = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        var vor = "<html><body><!--StartFragment-->";
        var nach = "<!--EndFragment--></body></html>";
        var laenge = string.Format(kopf, 0, 0, 0, 0).Length;
        var enc = System.Text.Encoding.UTF8;
        var startHtml = laenge;
        var startFrag = startHtml + enc.GetByteCount(vor);
        var endFrag = startFrag + enc.GetByteCount(fragment);
        var endHtml = endFrag + enc.GetByteCount(nach);
        return string.Format(kopf, startHtml, endHtml, startFrag, endFrag) + vor + fragment + nach;
    }

    /// <summary>
    /// Planen per Tastatur: Pfeiltasten wählen die benachbarte Stunde des Elements (links/rechts = Tag, oben/unten = Stunde),
    /// Strg+Pfeil verschiebt die gewählte Stunde bzw. den ganzen Block um einen Tag oder eine Stunde (mit den Rückfragen wie beim Ziehen).
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var taste = keyData & Keys.KeyCode;
        if (!_plan.Tagesmodus && !RegelplanNurAnzeige && taste is Keys.Left or Keys.Right or Keys.Up or Keys.Down
            && (keyData & ~Keys.KeyCode) is Keys.None or Keys.Control && ActiveControl is not (TextBoxBase or ComboBox or ToolStrip or DataGridView)
            && _plan.Ausgewaehlt is { } p && D.Stundenplan.Contains(p))
        {
            var (dt, ds) = taste switch { Keys.Left => (-1, 0), Keys.Right => (1, 0), Keys.Up => (0, -1), _ => (0, 1) };
            if ((keyData & Keys.Control) != 0) TastaturVerschieben(p, dt, ds);
            else TastaturWaehlen(p, dt, ds);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Selbsttest: Taste wie vom Benutzer (Pfeile, Strg+Pfeile).</summary>
    internal bool TasteSimulieren(Keys k) { var m = new Message(); return ProcessCmdKey(ref m, k); }

    /// <summary>Selbsttest: gewählte Stunde setzen.</summary>
    internal void StundeWaehlen(Planstunde? p) { _plan.Ausgewaehlt = p; ActiveControl = _plan; _plan.Invalidate(); }

    internal Planstunde? GewaehlteStunde => _plan.Ausgewaehlt;

    /// <summary>Selbsttest: Zustand, der die Tastaturplanung zulässt bzw. verhindert.</summary>
    internal string TastaturZustand => $"Tagesmodus {_plan.Tagesmodus}, nur Anzeige {RegelplanNurAnzeige}, Fokus {ActiveControl?.GetType().Name ?? "keiner"}, " +
        $"Auswahl {(_plan.Ausgewaehlt is { } p ? (D.Stundenplan.Contains(p) ? "im Plan" : "nicht im Plan") : "keine")}";

    /// <summary>Stunden des angezeigten Elements (Klasse, Lehrkraft bzw. Raum).</summary>
    private bool GehoertZumElement(Planstunde p) => Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u) && _typ switch
    {
        ElementTyp.Klasse => u.KlassenIds.Contains(_id),
        ElementTyp.Lehrer => u.LehrerIds.Contains(_id),
        ElementTyp.Raum => p.Raeume.Contains(_id),
        ElementTyp.Fach => u.FachIds.Contains(_id),
        _ => true,
    };

    private void TastaturWaehlen(Planstunde p, int dt, int ds)
    {
        var kandidaten = D.Stundenplan.Where(x => x != p && GehoertZumElement(x)).ToList();
        Planstunde? ziel = ds != 0
            ? kandidaten.Where(x => x.Tag == p.Tag && Math.Sign(x.Stunde - p.Stunde) == ds).OrderBy(x => Math.Abs(x.Stunde - p.Stunde)).FirstOrDefault()
            : kandidaten.Where(x => Math.Sign(x.Tag - p.Tag) == dt).OrderBy(x => Math.Abs(x.Tag - p.Tag)).ThenBy(x => Math.Abs(x.Stunde - p.Stunde)).FirstOrDefault();
        if (ziel is null) return;
        _plan.Ausgewaehlt = ziel;
        LupeFuellen(ziel);
        _plan.Invalidate();
    }

    private void TastaturVerschieben(Planstunde p, int dt, int ds)
    {
        var block = Planungsdienst.BlockVon(D, p);
        var start = block.Min(x => x.Stunde) + ds;
        var tag = p.Tag + dt;
        if (tag < 0 || tag >= D.Zeitraster.TageProWoche || start < 1 || start + block.Count - 1 > D.Zeitraster.StundenProTag) return;
        BlockAblegen(block, tag, start);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // tagesaktueller Plan: „-“ wie in der Vertretungsliste – Stunde entfallen lassen bzw. Entfall wieder aufheben
        if (_plan.Tagesmodus && ActiveControl is not (TextBoxBase or ComboBox or ToolStrip or DataGridView) && e.Modifiers == Keys.None &&
            e.KeyCode is Keys.OemMinus or Keys.Subtract && _plan.TagesAuswahl is { } ta)
        {
            if (!EntfallDirektAufheben(ta.Datum, ta.Eintrag) && ta.Eintrag.Findetstatt && (ta.Eintrag.Unterricht?.Id ?? ta.Eintrag.Vertretung?.UnterrichtId) is int u)
                StundeEntfallenLassen(ta.Datum, ta.Eintrag.Stunde, u, ta.Eintrag.Regel?.ZeilenIndex ?? ta.Eintrag.Vertretung?.ZeilenIndex ?? 0);
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        var keineEingabe = ActiveControl is not (TextBoxBase or ComboBox or ToolStrip or DataGridView);
        // Bild auf/ab sowie Strg+Pos1/Ende scrollen den Plan zeilenweise (nie eine halbe Zeile unter dem Tageskopf)
        if (keineEingabe && _planRahmen.AutoScroll && _planRahmen.VerticalScroll.Visible &&
            e.KeyData is Keys.PageDown or Keys.PageUp or (Keys.Control | Keys.Home) or (Keys.Control | Keys.End))
        {
            if (e.KeyData == Keys.PageDown) _planRahmen.Seite(true, 1);
            else if (e.KeyData == Keys.PageUp) _planRahmen.Seite(true, -1);
            else _planRahmen.Schritte(true, e.KeyData == (Keys.Control | Keys.Home) ? -10000 : 10000);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        // Vorbild: Strg+D wechselt den Zeitbereich (Woche / Periode), Strg+R Raumdialog, F7 Stunde fixieren
        if (e.KeyData == (Keys.Control | Keys.D)) { ZeitbereichSetzen(!_plan.Woche.HasValue, false); e.Handled = e.SuppressKeyPress = true; return; }
        // Vorbild „Anzeige eines beliebigen Elementes“: Namen eintippen und mit der Eingabetaste bestätigen
        if (keineEingabe && e.KeyData == Keys.Enter && _eingetippt.Length > 0)
        {
            ElementEintippen(_eingetippt.ToString());
            _eingetippt.Clear();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (keineEingabe && e.KeyData == Keys.Escape) _eingetippt.Clear();
        // ein vergessener Buchstabe sperrt Entf und F7 nicht dauerhaft
        if ((DateTime.Now - _letzteTaste).TotalSeconds > 3) _eingetippt.Clear();
        // Entf = entplanen, F = fixieren (nicht während einer Texteingabe)
        if (keineEingabe && e.Modifiers == Keys.None && !RegelplanNurAnzeige && _eingetippt.Length == 0)
        {
            if (e.KeyCode == Keys.Delete) { Entplanen(); e.Handled = true; }
            else if (e.KeyCode is Keys.F or Keys.F7) { Fixieren(); e.Handled = true; }
        }
        // Handbuch (Manuelles Planen): F7 fixiert bzw. löst die Fixierung, Strg+R öffnet „Raum zuordnen / löschen“
        if (ActiveControl is not (TextBoxBase or ComboBox or ToolStrip or DataGridView) && e.Modifiers == Keys.Control && e.KeyCode == Keys.R && !RegelplanNurAnzeige)
        {
            RaumZuordnen();
            e.Handled = true;
        }
        // Handbuch 6.8: Strg+C kopiert den Stundenplan in die Zwischenablage (als Grafik, zusätzlich im HTML-Format)
        if (ActiveControl is not (TextBoxBase or ComboBox or DataGridView) && e.Modifiers == Keys.Control && e.KeyCode == Keys.C)
        {
            AlsGrafikKopieren();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    /// <summary>Eingetippter Name (Vorbild: Element bzw. Unterrichtsnummer eintippen und mit der Eingabetaste anzeigen).</summary>
    private readonly System.Text.StringBuilder _eingetippt = new();
    private DateTime _letzteTaste;

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        // Auswahllisten mit Fokus (Element-, Formatauswahl) haben ihre eigene Tippsuche – auch wenn ActiveControl noch nicht nachgezogen ist
        if (ActiveControl is not (TextBoxBase or ComboBox or ToolStrip or DataGridView) && !_format.Focused && !_auswahl.ComboBox.Focused && !char.IsControl(e.KeyChar))
        {
            // „F“ allein fixiert weiterhin; ein Name beginnt erst, wenn schon getippt wird oder das Zeichen kein „f“ ist
            if ((DateTime.Now - _letzteTaste).TotalSeconds > 3) _eingetippt.Clear();
            _letzteTaste = DateTime.Now;
            if (_eingetippt.Length > 0 || char.ToLowerInvariant(e.KeyChar) != 'f')
            {
                _eingetippt.Append(e.KeyChar);
                AppZustand.Haupt.StatusMelden($"Element anzeigen: {_eingetippt} (Eingabetaste)");
                e.Handled = true;
            }
        }
        base.OnKeyPress(e);
    }

    /// <summary>Eingetipptes Element anzeigen: zuerst die aktuelle Planart, sonst (Art nicht fixiert) Klassen, Lehrer, Räume, Fächer; Zahl = Unterrichtsnummer.</summary>
    private void ElementEintippen(string text)
    {
        text = text.Trim();
        if (int.TryParse(text, out var unr) && Ix.Unterrichte.TryGetValue(unr, out var u) && D.Stundenplan.FirstOrDefault(p => p.UnterrichtId == unr) is { } ps)
        {
            if (_typ is ElementTyp.Klasse && u.KlassenIds.FirstOrDefault() is var k && k != 0 && !u.KlassenIds.Contains(_id)) { _id = k; Neuaufbau(); }
            else if (_typ is ElementTyp.Lehrer && u.LehrerIds.FirstOrDefault() is var l && l != 0 && !u.LehrerIds.Contains(_id)) { _id = l; Neuaufbau(); }
            StundeAnklicken(ps);
            return;
        }
        var typen = new[] { _typ }.Concat(ArtFixiert ? Array.Empty<ElementTyp>() : new[] { ElementTyp.Klasse, ElementTyp.Lehrer, ElementTyp.Raum, ElementTyp.Fach }).Distinct();
        foreach (var t in typen)
        {
            if (Stammdaten.Sortiert(D, t).FirstOrDefault(x => x.Kurzname.Equals(text, StringComparison.CurrentCultureIgnoreCase)) is not { } el) continue;
            if (t != _typ) TypSetzen(t);
            _id = el.Id;
            Neuaufbau();
            return;
        }
        AppZustand.Haupt.StatusMelden($"Kein Element „{text}“ gefunden.");
    }

    private List<Planstunde> Markierte() => _plan.Mehrfach.Count > 0 ? _plan.Mehrfach.ToList() : _plan.Ausgewaehlt is { } p ? new() { p } : new();

    private void Fixieren()
    {
        if (RegelplanNurAnzeige) return;
        var m = Markierte();
        if (m.Count == 0) return;
        var idxs = m.Select(p => D.Stundenplan.IndexOf(p)).Where(i => i >= 0).ToList();
        var ziel = !m[0].Fixiert;
        Aendern(ziel ? "Stunden fixieren" : "Fixierung lösen", AenderungsArt.Stundenplan, d => { foreach (var i in idxs) d.Stundenplan[i].Fixiert = ziel; });
        Neuaufbau(false);
    }

    private void Entplanen()
    {
        if (RegelplanNurAnzeige) return;
        StundenEntplanen(Markierte());
    }

    /// <summary>Stunden entplanen (Entf, Ziehen in die Ablage bzw. Lupe): fixierte nur nach Rückfrage.</summary>
    private void StundenEntplanen(IReadOnlyCollection<Planstunde> stunden)
    {
        if (stunden.Count == 0) return;
        if (stunden.Any(p => p.Fixiert) && !Ui.Frage("Fixierte Stunden entplanen?")) return;
        var idxs = stunden.Select(x => D.Stundenplan.IndexOf(x)).Where(i => i >= 0).Distinct().OrderByDescending(i => i).ToList();
        if (idxs.Count == 0) return;
        Aendern(idxs.Count > 1 ? "Stunden entplanen" : "Stunde entplanen", AenderungsArt.Stundenplan, d => { foreach (var i in idxs) d.Stundenplan.RemoveAt(i); });
        _plan.AuswahlLeeren();
        Neuaufbau(false);
    }

    public void RaumZuordnen()
    {
        if (_plan.Tagesmodus)
        {
            // Vertretungsmodus: Raum der gewählten Stunde an diesem Tag ändern (Raumvertretung)
            if (_plan.TagesAuswahl is not { } ta || !ta.Eintrag.Findetstatt) { Ui.Info("Bitte zuerst eine Stunde im Stundenplan anklicken."); return; }
            var e = ta.Eintrag;
            var uid = e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId;
            if (RaumZuordnenVertretungDialog.Zeigen(this, ta.Datum, e.Stunde, uid, uid.HasValue ? e.Regel?.ZeilenIndex ?? e.Vertretung?.ZeilenIndex : null, e.Vertretung)) Neuaufbau(false);
            return;
        }
        if (RegelplanNurAnzeige) return;
        if (_plan.Ausgewaehlt is not { } p) { Ui.Info("Bitte zuerst eine Stunde im Stundenplan anklicken."); return; }
        if (RaumZuordnenDialog.Zeigen(this, p)) Neuaufbau(false);
    }

    public void TauschvorschlaegeZeigen()
    {
        if (RegelplanNurAnzeige) return;
        if (_plan.Ausgewaehlt is not { } p) { Ui.Info("Bitte zuerst eine Stunde im Stundenplan einer Klasse anklicken."); return; }
        TauschvorschlaegeDialog.Zeigen(this, D.Stundenplan.IndexOf(p), zuege =>
        {
            Aendern("Tauschvorschlag", AenderungsArt.Stundenplan, d => Tauschvorschlaege.Ausfuehren(d, zuege));
            Neuaufbau(false);
        });
        Neuaufbau(false);
    }

    private void Kontextmenue(Point pt, Planstunde? p)
    {
        var cm = new ContextMenuStrip { Font = Ui.Schrift };
        cm.Items.Add("Stundenplan-Einstellungen…", Symbole.Get("einstellungen"), (_, _) => Einstellungen());
        var std = new ToolStripMenuItem("Stpl-Stunde: Standardformat") { Checked = _plan.Format.Standardformat };
        std.Click += (_, _) => { var f = Kopie(_plan.Format); f.Standardformat = !f.Standardformat; FormatSpeichern(f, f.Name); };
        cm.Items.Add(std);
        cm.Items.Add(ZeitbereichMenue());
        cm.Items.Add(new ToolStripSeparator());
        if (_plan.Tagesmodus) return;
        // Vertretungsmodus mit Zeitbereich „Periode“: der Regelplan wird nur angezeigt, nicht verändert
        if (RegelplanNurAnzeige)
        {
            cm.Items.RemoveAt(cm.Items.Count - 1);
            cm.Show(_plan, pt);
            return;
        }
        if (_plan.Mehrfach.Count > 1)
        {
            cm.Items.Add($"{_plan.Mehrfach.Count} markierte Stunden entplanen", Symbole.Get("loeschen"), (_, _) => Entplanen());
            cm.Items.Add("Markierte Stunden fixieren / lösen", Symbole.Get("fixieren"), (_, _) => Fixieren());
            cm.Items.Add("Markierung aufheben", null, (_, _) => { _plan.Mehrfach.Clear(); _plan.Invalidate(); });
            cm.Items.Add(new ToolStripSeparator());
        }
        if (p != null)
        {
            cm.Items.Add("Unterricht bearbeiten…", Symbole.Get("unterricht"), (_, _) => UnterrichtFenster.Zeigen(_typ is ElementTyp.Raum or ElementTyp.Fach ? ElementTyp.Unterricht : _typ, _typ is ElementTyp.Raum or ElementTyp.Fach ? null : _id));
            cm.Items.Add("Ganzen Block markieren", null, (_, _) => { _plan.Mehrfach.Clear(); _plan.Mehrfach.AddRange(PlanAnsicht.Block(p)); _plan.Invalidate(); });
            cm.Items.Add(p.Fixiert ? "Fixierung lösen" : "Unterr.-Std. fixieren", Symbole.Get("fixieren"), (_, _) => Fixieren());
            cm.Items.Add("Raum zuordnen / löschen…", Symbole.Get("raumzuordnen"), (_, _) => RaumZuordnen());
            cm.Items.Add("Lehrer zuordnen…", Symbole.Get("lehrer"), (_, _) => { if (LehrerZuordnenDialog.Zeigen(this, p.UnterrichtId)) Neuaufbau(false); });
            // Handbuch 5.2.11: Lehrer ändern / Lehrer hinzufügen (für eine Stunde entsteht ein neuer einstündiger Unterricht)
            cm.Items.Add("Lehrer ändern…", Symbole.Get("lehrer"), (_, _) => { if (StundenLehrerDialog.Zeigen(this, D.Stundenplan.IndexOf(p), false)) Neuaufbau(false); });
            cm.Items.Add("Lehrer hinzufügen…", Symbole.Get("lehrer"), (_, _) => { if (StundenLehrerDialog.Zeigen(this, D.Stundenplan.IndexOf(p), true)) Neuaufbau(false); });
            cm.Items.Add("Tauschvorschläge…", Symbole.Get("tausch"), (_, _) => TauschvorschlaegeZeigen());
            cm.Items.Add("Stunde vom Unterricht entplanen", Symbole.Get("loeschen"), (_, _) => Entplanen());
            if (Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var gekoppelt) && gekoppelt.Zeilen.Count > 1)
                cm.Items.Add("Entkoppeln…", Symbole.Get("minus"), (_, _) => Entkoppeln(p));
            cm.Items.Add("Zeitwünsche des Unterrichts", Symbole.Get("zeitwunsch"), (_, _) => ZeitwuenscheFenster.Zeigen(ElementTyp.Unterricht, p.UnterrichtId));
            cm.Items.Add(p.Text.Length > 0 ? $"Text zu Stundenplanstunde („{p.Text}“)…" : "Text zu Stundenplanstunde…", null, (_, _) => StundentextBearbeiten(p));
            cm.Items.Add(new ToolStripSeparator());
        }
        cm.Items.Add("Im HTML-Format ausgeben", Symbole.Get("html"), (_, _) => HtmlAusgabe());
        cm.Items.Add("Kopieren (Strg+C)", Symbole.Get("kopieren", 16), (_, _) => AlsGrafikKopieren());
        cm.Show(_plan, pt);
    }

    /// <summary>
    /// Entkoppeln im Stundenplan (Handbuch 5.2.9): gewählte Kopplungszeilen werden eigene Unterrichte, die zunächst zur selben Zeit verplant
    /// bleiben und danach per Drag &amp; Drop verlegt werden können. Im Lehrerplan ist die Zeile der angezeigten Lehrkraft vorgewählt.
    /// </summary>
    private void Entkoppeln(Planstunde p)
    {
        if (!Ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u0) || u0.Zeilen.Count < 2) return;
        using var d = new Dialoge.Dialog("Entkoppeln", 420, 250);
        d.Controls.Add(new Label { Text = $"Unterricht {u0.Id}: Kopplungszeilen, die aus der Kopplung genommen werden sollen", Left = 10, Top = 8, Width = 400 });
        var liste = new CheckedListBox { Left = 10, Top = 30, Width = 400, Height = 170, CheckOnClick = true };
        for (var i = 0; i < u0.Zeilen.Count; i++)
        {
            var z = u0.Zeilen[i];
            liste.Items.Add($"{i + 1}:  {Ix.KLehrer(z.LehrerId),-8} {Ix.KFach(z.FachId),-6} {Ix.KKlassen(z.KlassenIds)}", i > 0 && _typ == ElementTyp.Lehrer && z.LehrerId == _id);
        }
        d.Controls.Add(liste);
        d.Ok.Text = "Ok";
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var auswahl = liste.CheckedIndices.Cast<int>().OrderByDescending(i => i).ToList();
        if (auswahl.Count == u0.Zeilen.Count) auswahl.RemoveAt(auswahl.Count - 1);
        if (auswahl.Count == 0) return;
        Aendern("Entkoppeln", AenderungsArt.Unterricht, dd =>
        {
            var u = dd.Unterrichte.First(x => x.Id == u0.Id);
            var stunden = dd.Stundenplan.Where(x => x.UnterrichtId == u.Id).ToList();
            foreach (var i in auswahl)
            {
                var neu = u.Kopie(dd.NeueId());
                neu.Zeilen = new List<Kopplungszeile> { u.Zeilen[i].Kopie() };
                dd.Unterrichte.Add(neu);
                foreach (var st in stunden)
                {
                    dd.Stundenplan.Add(new Planstunde { UnterrichtId = neu.Id, Tag = st.Tag, Stunde = st.Stunde, Fixiert = st.Fixiert, Raeume = new List<int?> { st.RaumFuerZeile(i) } });
                    if (st.Raeume.Count > i && !(st.Raeume.Count == 1 && u.Zeilen.Count > 1)) st.Raeume.RemoveAt(i);
                }
                u.Zeilen.RemoveAt(i);
            }
        });
        Neuaufbau(false);
    }

    private static StundenplanFormat Kopie(StundenplanFormat f) => System.Text.Json.JsonSerializer.Deserialize<StundenplanFormat>(System.Text.Json.JsonSerializer.Serialize(f))!;

    private void Einstellungen()
    {
        var alt = _plan.Format.Name;
        var f = StundenplanEinstellungenDialog.Zeigen(this, Kopie(_plan.Format), _typ, _id, sofort: neu => { FormatSpeichern(Kopie(neu), alt); alt = neu.Name; });
        if (f != null) FormatSpeichern(f, alt);
    }

    /// <summary>Format speichern; ersetzt das Format gleichen (bzw. bisherigen) Namens dieser Planart.</summary>
    private void FormatSpeichern(StundenplanFormat f, string alterName)
    {
        Aendern("Stundenplan-Format", AenderungsArt.Einstellungen, d =>
        {
            d.Formate.RemoveAll(x => x.Typ == f.Typ && (x.Name == alterName || x.Name == f.Name || (x.Name.Length == 0 && x.Gross == f.Gross)));
            d.Formate.Add(f);
        });
        _formatName = f.Name;
        AppZustand.Einstellungen.Stundenplanformate[FormatSchluessel] = f.Name;
        _plan.Format = f;
        if (f.Klein != _klein)
        {
            // „Kleiner Stundenplan“ im Format umgeschaltet: Fenster passt sich an
            _klein = f.Klein;
            AppZustand.Einstellungen.Stundenplanformate[FormatSchluessel] = f.Name;
            KleinAnwenden();
        }
        FormateFuellen();
        _planGroesse?.Invoke();
        Neuaufbau(false);
        foreach (var w in AppZustand.Haupt.MdiChildren.OfType<StundenplanFenster>().Where(w => w != this && w._typ == f.Typ && (w._plan.Format.Name == alterName || w._plan.Format.Name == f.Name)))
        {
            w._plan.Format = f;
            w._planGroesse?.Invoke();
            w._plan.Invalidate();
        }
    }

    private void HtmlAusgabe()
    {
        // Kurznamen wie „EF/Q1“ enthalten Zeichen, die in Dateinamen nicht erlaubt sind
        var name = string.Concat((Ix.Element(_typ, _id)?.Kurzname ?? "plan").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var pfad = Path.Combine(Path.GetTempPath(), $"UntPlan_{name}.html");
        File.WriteAllText(pfad, Export.Seite("Stundenplan", Export.StundenplanHtml(D, _typ, _id)));
        HauptFenster.Starten(pfad);
    }

    public void Drucken(bool vorschau) => StundenplanDruck.Drucken(this, _typ, new List<int> { _id }, _plan.Format, vorschau, _plan.Woche);
}
