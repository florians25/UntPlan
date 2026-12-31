using UntPlan.App.Dialoge;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Planung;
using UntPlan.Core.Vertretungsplanung;

namespace UntPlan.App.Fenster;

/// <summary>
/// Vertretungsfenster (Vertretungsmodus): alle Vertretungen des Planungszeitraums mit Ansichten Klasse/Lehrer/Druck,
/// Filter "Offene Vertretungen" und "Kollisionen", direkter Eingabe des Vertreters ("+" = Vertr. o. Lehrkr., "-" = Entfall)
/// und gleichzeitiger Bearbeitung mehrerer markierter Zeilen.
/// </summary>
public sealed class VertretungenFenster : MdiFenster, IDruckbar
{
    /// <summary>Befehle unten in der Auswahl der Ansicht (wie im Vorbild, fett): Format speichern, Format speichern als…, Bearbeiten, Löschen.</summary>
    private sealed record AnsichtBefehl(string Text)
    {
        public override string ToString() => Text;
    }

    private static readonly AnsichtBefehl BefehlSpeichern = new("Format speichern"), BefehlSpeichernAls = new("Format speichern als..."),
        BefehlBearbeiten = new("Bearbeiten"), BefehlLoeschen = new("Löschen");

    /// <summary>Alle Vertretungsformate (mitgelieferte und eigene).</summary>
    private static List<Vertretungsformat> Formate => AppZustand.Einstellungen.VertretungsformateListe;

    /// <summary>Aktuelles Vertretungsformat.</summary>
    private Vertretungsformat Fmt => _ansicht.SelectedItem as Vertretungsformat ?? _letztesFormat ?? Vertretungsformate.Finden(Formate, AppZustand.Einstellungen.Vertretungsansicht);
    private Vertretungsformat? _letztesFormat;
    /// <summary>Lehreransicht (Element „Vertreter“, Lehrerversion im Druck).</summary>
    private bool LehrerSicht => Fmt.Art == VertretungsformatArt.Lehrer && !Fmt.NurPausenaufsichten;
    private bool DruckSicht => Fmt.Druck;
    private bool PausenSicht => Fmt.NurPausenaufsichten;

    private readonly Steuerelemente.BleibendeTabelle _g = new() { Dock = DockStyle.Fill };
    private readonly DateTimePicker _von = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd.MM.yyyy", Width = 118 };
    private readonly DateTimePicker _bis = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd dd.MM.yyyy", Width = 118 };
    private readonly CheckBox _offen = new() { Text = "Offene Vertretungen", AutoSize = true };
    /// <summary>
    /// Bei Filter („Offene Vertretungen“, „Kollisionen“, Element): bearbeitete Zeilen bleiben sichtbar, auch nach einem Zeilenwechsel,
    /// bis der Filter erneut angewendet wird (Häkchen umschalten, Filter, Zeitraum, Element, Ansicht oder Aktualisieren), wie im Vorbild.
    /// </summary>
    private readonly ZeilenBehalten _behalten = new();
    /// <summary>Neuaufbau wurde während einer Eingabe aufgeschoben (wird beim Verlassen der Zelle nachgeholt).</summary>
    private bool _neuaufbauAusstehend;
    private bool _sortierenAusstehend;
    /// <summary>Wert der Zelle beim Beginn der Bearbeitung (unveränderte Zellen lösen keine Änderung aus).</summary>
    private string? _wertVorher;
    /// <summary>Sortierung per Klick auf die Spaltenüberschrift (wie im Vorbild); null = Standard (Datum, Klasse bzw. Lehrer, Stunde).</summary>
    private string? _sortSpalte;
    private bool _sortAbsteigend;
    private readonly CheckBox _kollisionen = new() { Text = "Kollisionen", AutoSize = true };
    /// <summary>Entfälle/Freisetzungen einer Veranstaltung je Tag in einer Zeile (siehe <see cref="Benutzereinstellungen.VeranstaltungenZusammenfassen"/>).</summary>
    private readonly CheckBox _vaSammeln = new() { Text = "Veranstaltungen zusammenfassen", AutoSize = true };
    /// <summary>Stellvertreter-Ids zusammengefasster Entfälle/Freisetzungen einer Veranstaltung (nur Anzeige, Text bearbeitbar).</summary>
    private readonly HashSet<int> _vaSammel = new();
    /// <summary>Ab so vielen Entfällen/Freisetzungen einer Veranstaltung an einem Tag werden sie zusammengefasst.</summary>
    private const int VaSammelAb = 4;
    /// <summary>„Felder der Ansicht“ während eines Neuaufbaus (sonst je Zelle neu gelesen).</summary>
    private Dictionary<string, string>? _felder;
    private readonly ComboBox _element = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 103 };
    private readonly ToolStripButton _inhalt = new("Felder mit Inhalt", Symbole.Get("uebersicht", 16)) { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Felder mit Inhalt: alle Spalten mit einer Eingabe zeigen. Ein erneuter Klick stellt die ursprünglichen Spalten wieder her." };
    /// <summary>Spalten, die vor „Felder mit Inhalt“ sichtbar waren.</summary>
    private HashSet<string>? _vorInhalt;
    /// <summary>Zusammengefasste Zeilen einer Veranstaltung (je Tag eine Zeile): Stellvertreter-Id → alle Stundenzeilen.</summary>
    private readonly Dictionary<int, List<Vertretung>> _gruppen = new();
    /// <summary>
    /// Tausch/Verlegung wie im Vorbild in einer Zeile: zur ankommenden Stunde (Schlüssel) die an derselben Position wegverlegte
    /// Stunde (Entfall mit „(Le.) nach“), deren Lehrer, Fach, Raum und Klassen in den Klammerspalten stehen.
    /// </summary>
    private readonly Dictionary<int, Vertretung> _weg = new();
    /// <summary>Beschriftung über der Elementauswahl („Klasse(n)“ bzw. „Vertreter“).</summary>
    private readonly Label _elementGruppe = new() { AutoSize = true, Margin = new Padding(0, 0, 0, 5) };
    private readonly Steuerelemente.ZeitraumAuswahl _zeitraum;
    private readonly ComboBox _ansicht = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 129 };
    /// <summary>Vtr-Nr. als Zahlenfeld mit Auf-/Ab-Pfeilen wie im Vorbild: die Pfeile springen zur nächsten bzw. vorigen Vertretung, Enter zur eingegebenen.</summary>
    // Vorbild (Bild 308): Feld 72 × 18 mit dunkelgrauem Rand, Hoch/Runter-Knopf 17 × 18 daneben
    private readonly VtrNrFeld _nr = new() { Minimum = 0, Maximum = int.MaxValue };

    private sealed class VtrNrFeld : Steuerelemente.Drehfeld
    {
        public VtrNrFeld() : base(Steuerelemente.DrehfeldStil.Abgesetzt) { }
        public Action<int>? Schritt;
        public override void UpButton() { if (Schritt is null) base.UpButton(); else Schritt(1); }
        public override void DownButton() { if (Schritt is null) base.DownButton(); else Schritt(-1); }
        /// <summary>Nummer anzeigen (leer ohne Vertretung), ohne Ereignisse auszulösen.</summary>
        public void Anzeigen(int? nr)
        {
            if (nr is int n && n >= Minimum && n <= Maximum) Value = n;
            Text = nr?.ToString() ?? "";
        }
    }
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(12, 5, 0, 0) };
    private readonly Dictionary<DateOnly, Tagesplan> _plaene = new();
    private readonly System.Windows.Forms.Timer _auswahlTimer = new() { Interval = 140 };
    private bool _laedt;
    private bool _sync = true;

    public VertretungenFenster()
    {
        Text = "Vertretungen / Klasse - Standard";
        HilfeThema = "Vertretungsplanung";
        Size = new Size(1180, 520);
        Positionieren();
        _von.Value = _bis.Value = AppZustand.Datum.ToDateTime(TimeOnly.MinValue);
        _ansicht.DrawMode = DrawMode.OwnerDrawFixed;
        _ansicht.DrawItem += AnsichtZeichnen;
        _ansicht.DropDownWidth = 190;
        _ansicht.ItemHeight = Math.Max(_ansicht.ItemHeight, 18);
        AnsichtenFuellen(AppZustand.Einstellungen.Vertretungsansicht);
        Text = "Vertretungen / " + Fmt.Langname;
        ElementeFuellen();

        // Werkzeugleiste in der Reihenfolge der Original-Symbolübersicht (Fenster Vertretungen):
        // Normalform anzeigen, Felder der Ansicht, Entfall (rotes X), Vertretungsvorschlag, Vormerkung, Planungsdialog, Raum zuordnen / löschen,
        // Vertretungsautomatik, Vertretungsdiagnose, Vertretung teilen | Filter, Sortieren, Felder mit Inhalt | Zu zählende farbig |
        // Ansicht fixieren, Seitenlayout, Aktualisieren | Einstellungen – alle weiteren eigenen Befehle im Überlauf » der Leiste
        var ts = Werkzeugleiste();
        var normalform = Knopf("Normalform anzeigen", "l_normalform", () => NormalformAnzeigen(_g));
        var felder = Knopf("Felder der Ansicht", "l_felder", FelderDialog);
        var entfall = new ToolStripButton("Entfall", Symbole.Get("entfall", 16), (_, _) => Entfall())
        {
            ToolTipText = "Entfall\nUnterricht entfällt\n(Taste - beim Vertreter; erneut klicken macht wieder eine offene Vertretung daraus)", DisplayStyle = ToolStripItemDisplayStyle.Image,
        };
        var vorschlag = Knopf("Vertretungsvorschlag", "l_vorschlag", VorschlagOeffnen);
        var vormerkung = Knopf("Vormerkung (Stunde für eine spätere Verplanung beiseitelegen)", "l_vormerkung", AlsVormerkung);
        var planung = Knopf("Planungsdialog", "l_planung", () => VertretungsPlanungsdialogFenster.Zeigen());
        var raum = Knopf("Raum zuordnen / löschen", "raumzuordnen", RaumZuordnen);
        var automatik = Knopf("Vertretungsautomatik", "l_automatik", () => VertretungsautomatikDialog.Zeigen(this, Von, Bis));
        var diagnose = Knopf("Vertretungsdiagnose", "diagnose", () => VertretungsDiagnoseDialog.Zeigen(this, Von, Bis));
        var teilen = Knopf("Vertretung teilen", "l_teilen", Teilen);
        var filterKnopf = Knopf("Filter", "filter", FilterSetzen);
        // Handbuch Kap. 13.1.1.3: Sortierkriterien der Ansicht (bleiben für dieses Vertretungsformat gespeichert)
        var sortieren = Knopf("Sortieren", "l_sortieren", SortierDialog);
        _inhalt.Image = Symbole.Get("l_inhalt", 16);
        _inhalt.CheckedChanged += (_, _) => FelderMitInhalt(_inhalt.Checked);
        // Handbuch Kap. 14.2 (Tipp Spalte „Zählen“): grün = positiv, rot = negativ gezählt
        var farbigKnopf = new ToolStripButton("Zu zählende farbig", Symbole.Get("l_farbig", 16)) { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image,
            ToolTipText = "Zu zählende farbig: zeigt, ob eine Vertretung bzw. ein Entfall gezählt wird (grün = positiv, rot = negativ)" };
        farbigKnopf.CheckedChanged += (_, _) => { _zaehlendeFarbig = farbigKnopf.Checked; _g.Invalidate(); };
        var fixieren = new ToolStripButton("Ansicht fixieren", Symbole.Get("schloss", 16)) { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image,
            ToolTipText = "Ansicht fixieren: die Liste folgt nicht der Auswahl (Vertretung, Datum) in anderen Fenstern" };
        fixieren.CheckedChanged += (_, _) => _ansichtFixiert = fixieren.Checked;
        var seitenlayout = Knopf("Seitenlayout", "l_seitenlayout", () => Druck.SeitenlayoutFenster.Zeigen(this, Von, Bis, LehrerSicht));
        var aktualisieren = Knopf("Aktualisieren (F5)", "l_aktualisieren", () => { _behalten.Leeren(); Neuaufbau(); });
        foreach (var k in new ToolStripItem[] { normalform, felder, entfall, vorschlag, vormerkung, planung, raum, automatik, diagnose, teilen, filterKnopf, sortieren, _inhalt, farbigKnopf, fixieren, seitenlayout, aktualisieren })
            ts.Items.Add(k);
        // eigene Befehle ohne Gegenstück in der Übersicht (über den Überlauf » erreichbar)
        ts.Items.Add(new ToolStripButton("Nächste offene", Steuerelemente.PfeilKnopf.Bild(true), (_, _) => NaechsteOffene()) { ToolTipText = "Zur nächsten offenen Vertretung springen (F3)", DisplayStyle = ToolStripItemDisplayStyle.Image });
        ts.Items.Add(Knopf("Vertr. o. Lehrkr. (+)", "planen", OhneLehrkraft));
        ts.Items.Add(Knopf("Lehrkraft zur Veranstaltung hinzufügen", "lehrer", LehrkraftHinzufuegen));
        ts.Items.Add(Knopf("Sondereinsatz", "neu", () => SondereinsatzDialog.Neu(this, AppZustand.Datum, Aktuelle().FirstOrDefault()?.Stunde ?? 1, Array.Empty<int>(), Array.Empty<int>())));
        ts.Items.Add(Knopf("Zurücksetzen (wieder offen)", "rueckgaengig", Zuruecksetzen));
        ts.Items.Add(Knopf("Löschen", "minus", Loeschen));
        ts.Items.Add(Knopf("Vertretung fixieren (X) / lösen", "fixieren", Fixieren));
        ts.Items.Add(Knopf("Nicht drucken (N) ein/aus", "drucken", NichtDrucken));
        ts.Items.Add(Knopf("Neu berechnen (Absenzen, Veranstaltungen, Klausuren)", "aktualisieren", NeuBerechnen));
        ts.Items.Add(Knopf("Nachrichten zum Tag", "kommentar", () => TagestextDialog.Zeigen(this, AppZustand.Datum)));
        ts.Items.Add(Knopf("Vertretungsplan (HTML)", "html", () => HtmlAusgabe(DateOnly.FromDateTime(_von.Value), Math.Max(1, (int)(_bis.Value - _von.Value).TotalDays + 1), LehrerSicht)));
        ts.Items.Add(Knopf("Vertretungsplan drucken (Aushang)", "drucken", () => Drucken(true)));
        ts.Items.Add(Knopf("Liste drucken (Felder mit „drucken“)", "vorschau", ListeDrucken));
        var einst = new ToolStripDropDownButton("Einstellungen", Symbole.Get("einstellungen", 16)) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Einstellungen" };
        einst.DropDownItems.Add("Einstellungen Vertretungsfenster (Vertretungsarten anzeigen)…", null, (_, _) => FensterEinstellungen());
        einst.DropDownItems.Add("Standardansicht (Spalten wie im Vorbild)", Symbole.Get("rollup", 16), (_, _) => Standardansicht());
        // Handbuch Kap. 14.2 (Tipp Spalte „Zählen“): bis zum Schließen des Fensters grün = positiv, rot = negativ gezählt
        var farbig = new ToolStripMenuItem("Zu zählende farbig")
        {
            ToolTipText = "Zeigt farbig, ob eine Vertretung bzw. ein Entfall gezählt wird (grün = pos., rot = neg.). Zum Deaktivieren das Vertretungsfenster schließen und erneut öffnen.",
        };
        farbig.Click += (_, _) => farbigKnopf.Checked = !farbigKnopf.Checked;
        einst.DropDownOpening += (_, _) => farbig.Checked = farbigKnopf.Checked;
        einst.DropDownItems.Add(farbig);
        einst.DropDownItems.Add("Vertretungsplanung: Farben und Bezeichnungen, Zähler, Vorschlag…", null, (_, _) => VertretungsEinstellungenDialog.Zeigen(this));
        var nurNeu = new ToolStripMenuItem("Seitenlayout: Nur neue Vertretungen drucken") { CheckOnClick = true, Checked = AppZustand.Einstellungen.Vertretungsdruck.NurNeue, ToolTipText = "Nur Vertretungen drucken, die in dieser Arbeitssitzung angelegt oder geändert wurden (Kennzeichen „Neu“)" };
        nurNeu.CheckedChanged += (_, _) => { AppZustand.Einstellungen.Vertretungsdruck.NurNeue = nurNeu.Checked; AppZustand.Einstellungen.Speichern(); };
        einst.DropDownOpening += (_, _) => nurNeu.Checked = AppZustand.Einstellungen.Vertretungsdruck.NurNeue;
        einst.DropDownItems.Add(nurNeu);
        einst.DropDownItems.Add("Seitenlayout Vertretungsplan…", Symbole.Get("drucken", 16), (_, _) => Druck.SeitenlayoutFenster.Zeigen(this, Von, Bis, LehrerSicht));
        ts.Items.Add(einst);
        OriginalLeiste = new ToolStripItem?[] { normalform, felder, entfall, vorschlag, vormerkung, null, planung, raum, automatik, diagnose, null, teilen, null,
            filterKnopf, sortieren, _inhalt, null, farbigKnopf, null, fixieren, seitenlayout, aktualisieren, null, einst };

        // Kopf wie im Vorbild: „Klasse(n)“ mit Auswahlfeld (ohne Rahmen), Rahmen „Von-Bis“ (Platz für Von, Schloss und Bis),
        // rechts daneben der Kalenderknopf, dann der Rahmen „Ansicht einschränken auf...“ mit den Kästchen untereinander
        // Beschriftungen und Häkchen wie im Original-Bildschirmfoto in Microsoft Sans Serif 8,25
        // nachgemessen (Bild 302): „Klasse(n)“ ab x 18 / y 63, Auswahlfeld 101 × 21 ab x 19 / y 79, Rahmen „Von-Bis“ 209 breit ab x 124,
        // Kalenderknopf ab x 340, „Ansicht einschränken auf...“ 210 breit ab x 391; Ansichtsname 5 Pixel unter der Rahmenlinie
        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12, 5, 0, 0), BackColor = Ui.Kopf, WrapContents = false, Font = Ui.DialogSchrift };
        var elementSpalte = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 2, 0), Padding = Padding.Empty, BackColor = Color.Transparent };
        _element.Margin = new Padding(4, 0, 0, 0);
        Ui.KlassischeDarstellung(_element);
        elementSpalte.Controls.Add(_elementGruppe);
        elementSpalte.Controls.Add(_element);
        _zeitraum = new Steuerelemente.ZeitraumAuswahl(_von, _bis, "Vertretungen", schloss: true, kalenderAussen: true);
        _elementGruppe.Text = LehrerSicht ? "Vertreter" : "Klasse(n)";
        filter.Controls.Add(elementSpalte);
        var vonBis = new GroupBox { Text = "Von-Bis", Margin = Padding.Empty };
        // Vorbild: Datum hier 8 Pixel innerhalb des Rahmens (bei den Absenzen 7)
        _zeitraum.InRahmen(vonBis, 8);
        filter.Controls.Add(vonBis);
        _zeitraum.Kalender.Margin = new Padding(7, 16, 0, 0);
        filter.Controls.Add(_zeitraum.Kalender);
        var ansicht = new GroupBox { Text = "Ansicht einschränken auf...", Size = new Size(210, 65), MinimumSize = new Size(210, 65), Margin = new Padding(16, 0, 0, 0) };
        _offen.Location = new Point(10, 22);
        _kollisionen.Location = new Point(10, 43);
        _offen.Padding = _kollisionen.Padding = Padding.Empty;
        foreach (var cb in new[] { _offen, _kollisionen, _vaSammeln }) Ui.FlachesHaekchen(cb);
        Ui.FlacheKaestchen(_offen, _kollisionen);
        ansicht.Controls.Add(_offen);
        ansicht.Controls.Add(_kollisionen);
        filter.Controls.Add(ansicht);
        // gleiche Höhe wie der Rahmen „Von-Bis“
        vonBis.SizeChanged += (_, _) => { if (ansicht.Height != vonBis.Height) ansicht.MinimumSize = ansicht.Size = new Size(ansicht.Width, vonBis.Height); };
        // „Veranstaltungen zusammenfassen“ (eigene Einstellung) liegt im Menü Einstellungen der Symbolleiste
        _vaSammeln.Checked = AppZustand.Einstellungen.VeranstaltungenZusammenfassen;
        var vaMenue = new ToolStripMenuItem("Veranstaltungen zusammenfassen") { CheckOnClick = true, Checked = _vaSammeln.Checked,
            ToolTipText = "Entfälle und Freisetzungen einer Veranstaltung (z. B. Lehrkräftekonferenz, pädagogischer Tag) je Tag in einer Zeile zeigen („Alle Klassen“, Stunde „1-6“). Ausschalten zeigt jede Stunde einzeln." };
        vaMenue.CheckedChanged += (_, _) => _vaSammeln.Checked = vaMenue.Checked;
        _vaSammeln.CheckedChanged += (_, _) => vaMenue.Checked = _vaSammeln.Checked;
        einst.DropDownItems.Insert(0, vaMenue);
        einst.DropDownItems.Insert(1, new ToolStripSeparator());

        // Fußleiste wie im Vorbild: Vtr-Nr. links, Ansicht ganz rechts (keine Zeilen-/Offen-Zählung)
        var unten = new Steuerelemente.Fussleiste { BackColor = Ui.Kopf };
        var links = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(4, 5, 0, 0), WrapContents = false, BackColor = Ui.Kopf };
        // wie in der Vorlage: „Vtr-Nr.“ links, rechts nur das Auswahlfeld der Ansicht (ohne Beschriftung)
        // Vorbild (Bild 308): „Vtr-Nr.“ 38 Pixel vom linken Fensterrand, das Feld 94 Pixel
        links.Controls.Add(new Label { Text = "Vtr-Nr.", AutoSize = true, Padding = new Padding(0, 5, 0, 0), Margin = new Padding(30, 1, 3, 0) });
        // Feld 6 Pixel unter der Fußleistenoberkante, Beschriftung 5 Pixel unter der Feldoberkante (Bild 308)
        _nr.Margin = new Padding(13, 4, 3, 0);
        links.Controls.Add(_nr);
        links.Controls.Add(_status);
        var rechts = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = Padding.Empty, Margin = Padding.Empty, WrapContents = false, BackColor = Ui.Kopf };
        _ansicht.Margin = new Padding(3, 0, 0, 0);
        rechts.Controls.Add(_ansicht);
        unten.Controls.Add(links);
        unten.Rechts = rechts;
        links.Padding = new Padding(4, 2, 0, 0);
        unten.Resize += (_, _) => links.Width = Math.Max(0, rechts.Left - 4);
        links.Dock = DockStyle.Left;

        Ui.RasterGestalten(_g, true);
        // wie im Original-Bildschirmfoto (Klasse - Standard, 100 %): Arial 9, Überschrift und Zeilen 19 Pixel hoch (samt Linie)
        _g.Font = _g.DefaultCellStyle.Font = _g.ColumnHeadersDefaultCellStyle.Font = Ui.TabellenSchrift;
        _g.RowTemplate.Height = _g.ColumnHeadersHeight = Ui.ZeilenHoehe(Ui.TabellenSchrift);
        // wie im Vorbild: keine Zeilenköpfe, vertiefter Rahmen; die erste Zelle der aktuellen Zeile hell orange (Bild 308)
        _g.RowHeadersVisible = false;
        Ui.ZeilenmarkeErsteSpalte(_g);
        _g.BorderStyle = BorderStyle.Fixed3D;
        _g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _g.MultiSelect = true;
        _g.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        foreach (var (name, kopf, _, breite, lesbar, _, _) in Spalten)
        {
            DataGridViewColumn c = name switch
            {
                // wie im Vorbild: zuerst die Lehrkräfte, am Ende „Ohne Lehrkraft“ (+++), Entfall (---) und offen (???)
                "Vertreter" => Steuerelemente.SuchKombi.Spalte(name, kopf, breite, Stammdaten.Sortiert(D.Lehrer).Select(l => l.Kurzname).Concat(new[] { "+++", "---", "???" })),
                "NRaum" => Steuerelemente.SuchKombi.Spalte(name, kopf, breite, new[] { "???" }.Concat(Stammdaten.Sortiert(D.Raeume).Select(r => r.Kurzname))),
                "NFach" => Steuerelemente.SuchKombi.Spalte(name, kopf, breite, Stammdaten.Sortiert(D.Faecher).Select(f => f.Kurzname)),
                _ => new DataGridViewTextBoxColumn { Name = name, HeaderText = kopf },
            };
            _g.Columns.Add(c);
            c.Width = breite;
            c.ReadOnly = lesbar;
            c.SortMode = DataGridViewColumnSortMode.Programmatic;
            // bearbeitbare Felder: im Vertretungsmodus weiß wie im Vorbild (nicht bearbeitbare grünlich, siehe Auswahlbreite.ZellFarben)
            if (!lesbar && !Ui.Vertretungsmodus) c.DefaultCellStyle.BackColor = Color.FromArgb(255, 255, 236);
        }
        // Reihenfolge wie im Vorbild: Vtr-Nr. Art Stunde Klasse(n) (Lehrer) Vertreter (Raum) Raum (Fach) Fach Vertr. von (Le.) nach Text …
        var reihenfolge = Reihenfolge(AnsichtName);
        for (var i = 0; i < reihenfolge.Count; i++) _g.Columns[reihenfolge[i]]!.DisplayIndex = i;
        _g.Columns["Nr"]!.Frozen = true;
        // Vorbild: Vertretungsnummer rechtsbündig
        _g.Columns["Nr"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        // Breiten wie im Original-Bildschirmfoto (Klasse - Standard, 100 %): 43 bzw. 67 Pixel, auch „Text“ (rechts bleibt die Fläche frei);
        // zu lange Überschriften werden am Spaltenrand abgeschnitten („Klasse(“, „Vertrete“)
        Ui.BreitenWieOriginal(_g);
        // mehrere Klassen untereinander umbrechen (bei fester Zeilenhöhe sichtbar, sobald die Zeile höher gezogen wird)
        _g.Columns["Klassen"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        if (_g.Columns["AKlassen"] is { } ak) ak.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        // Text wie im Original einzeilig (am Spaltenrand abgeschnitten), damit die Zeilen gleich hoch bleiben
        _g.Columns["Text"]!.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        // wie im Original-Bildschirmfoto: alle Zeilen gleich hoch (19 Pixel samt Linie) – keine automatische Zeilenhöhe
        _g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        // breitere bzw. schmalere Klassenspalte: Zeilenhöhen neu berechnen
        _g.ColumnWidthChanged += (_, e) => { if (e.Column.Name is "Klassen" or "AKlassen") foreach (DataGridViewRow r in _g.Rows) ZeilenHoeheSetzen(r); };
        // „Standard wiederherstellen“ (Spaltenmenü) bzw. „Standardansicht“: auch die Felder der Ansicht auf den Standard zurücksetzen
        Steuerelemente.TabellenFormate.BeimStandard(_g, () =>
        {
            if (AppZustand.Einstellungen.VertretungsFelder.Remove(AnsichtName)) AppZustand.Einstellungen.Speichern();
            if (_inhalt.Checked) _inhalt.Checked = false;
            ReihenfolgeAnwenden();
            FelderAnwenden();
        });
        _g.CellEndEdit += ZelleGeaendert;
        _g.CellFormatting += Formatieren;
        _g.CellPainting += KollisionZeichnen;
        // zu lange Texte wie im Original abgeschnitten, ohne „…“ (nach den eigenen Zellzeichnern)
        Ui.OhneAuslassungspunkte(_g);
        _g.CellBeginEdit += (_, e) =>
        {
            if (e.RowIndex < 0 || _g.Rows[e.RowIndex].Tag is not Vertretung v) return;
            _wertVorher = _g.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString()?.Trim() ?? "";
            // fixierte Vertretungen sind vor Veränderungen geschützt, Unterrichtszeilen sind nur Anzeige
            if (v.Id == 0) { e.Cancel = true; return; }
            if (v.Fixiert) { e.Cancel = true; _status.Text = $"Vertretung {v.Id} ist fixiert (X). Zum Ändern zuerst die Fixierung lösen."; }
            var spalte = _g.Columns[e.ColumnIndex].Name;
            if (v.Art == VertretungsArt.Veranstaltung && spalte != "Vertreter" && spalte != "Text") e.Cancel = true;
            // zusammengefasste Entfälle einer Veranstaltung: nur der Text (gilt für alle Stunden); einzeln bearbeiten nach „Veranstaltungen zusammenfassen“ aus
            if (_vaSammel.Contains(v.Id) && spalte is not ("Text" or "Text2" or "Kz"))
            {
                e.Cancel = true;
                _status.Text = "Zusammengefasste Zeile einer Veranstaltung. Zum Bearbeiten einzelner Stunden „Veranstaltungen zusammenfassen“ ausschalten (Doppelklick).";
            }
            if (v.Art == VertretungsArt.Freisetzung && spalte is "Vertreter" or "NFach" or "NRaum") e.Cancel = true;
        };
        // fixierte Vertretung: gesperrte Felder erklären (sie lassen sich nicht bearbeiten)
        _g.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && !_g.Columns[e.ColumnIndex].ReadOnly && _g.Rows[e.RowIndex].Tag is Vertretung { Fixiert: true, Id: not 0 } fv)
                _status.Text = $"Vertretung {fv.Id} ist fixiert (X). Zum Ändern zuerst die Fixierung lösen.";
            else if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && !_g.Columns[e.ColumnIndex].ReadOnly && _g.Rows[e.RowIndex].Tag is Vertretung { Id: not 0 } wv && StundenplanAenderungen.AusWebGeschuetzt(wv))
                _status.Text = StundenplanAenderungen.SchutzHinweis(D, wv);
        };
        _g.EditingControlShowing += EditorZeigen;
        Steuerelemente.SuchKombi.Aktivieren(_g, VertreterStil);
        // Auswahl aus der Liste (Maus bzw. Enter) wie im Vorbild sofort übernehmen: Bearbeitung beenden, die Zeile bleibt aktuell
        _g.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_g.CurrentCell is DataGridViewComboBoxCell zelle && _g.EditingControl is ComboBox { DroppedDown: false } && !_g.IsCurrentCellDirty &&
                Steuerelemente.SuchKombi.BearbeiteteZelle(_g) == zelle)
                // nur genau diese Zelle beenden – nie eine inzwischen in einer anderen Zeile begonnene Bearbeitung
                BeginInvoke(() => { if (!IsDisposed && _g.IsCurrentCellInEditMode && _g.CurrentCell == zelle && !_g.IsCurrentCellDirty) _g.EndEdit(); });
        };
        _g.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0) return;
            SortierenNach(_g.Columns[e.ColumnIndex].Name);
        };
        // Auswahl verzögert weitergeben: beim schnellen Blättern mit den Pfeiltasten werden die Pläne erst nach dem Anhalten aufgebaut
        _auswahlTimer.Tick += (_, _) => { _auswahlTimer.Stop(); if (!IsDisposed) Gewaehlt(); };
        _g.SelectionChanged += (_, _) =>
        {
            if (_laedt) return;
            if (!_nr.Focused) _nr.Anzeigen((_g.CurrentRow?.Tag as Vertretung)?.Id);
            _auswahlTimer.Stop();
            _auswahlTimer.Start();
        };
        Ui.Spaltenhilfe(_g, c => Spaltenhilfen.GetValueOrDefault(c.Name));
        // wie im Vorbild bleiben bearbeitete Zeilen, die nicht mehr zum Filter passen, auch nach einem Zeilenwechsel stehen (es können
        // noch Texte ergänzt werden); sie verschwinden erst, wenn der Filter erneut angewendet wird
        _g.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            // zusammengefasste Entfälle einer Veranstaltung: Doppelklick zeigt die Stunden einzeln (statt Vertretungsvorschlag)
            if (_g.Rows[e.RowIndex].Tag is Vertretung { Id: var id } && _vaSammel.Contains(id)) { _vaSammeln.Checked = false; return; }
            // Vertretung aus UntPlanWeb: Änderungsversuch in einem sonst änderbaren Feld mit Hinweis beantworten
            if (e.ColumnIndex >= 0 && !_g.Columns[e.ColumnIndex].ReadOnly && _g.Rows[e.RowIndex].Tag is Vertretung { Id: not 0 } wv && StundenplanAenderungen.AusWebGeschuetzt(wv))
            {
                WebHinweis(new[] { wv });
                return;
            }
            if (e.ColumnIndex < 0 || _g.Columns[e.ColumnIndex].ReadOnly) VorschlagOeffnen();
        };
        _g.KeyPress += TastenDruck;
        _g.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete && !_g.IsCurrentCellInEditMode) { Entfernen(); e.Handled = true; }
            if (e.KeyCode == Keys.Enter && !_g.IsCurrentCellInEditMode) { VorschlagOeffnen(); e.Handled = true; }
            if (e.KeyCode == Keys.F3) { NaechsteOffene(e.Shift ? -1 : 1); e.Handled = true; }
        };
        _g.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            var hit = _g.HitTest(e.X, e.Y);
            if (hit.RowIndex >= 0 && !_g.Rows[hit.RowIndex].Selected)
            {
                _g.ClearSelection();
                _g.Rows[hit.RowIndex].Selected = true;
                _g.CurrentCell = _g.Rows[hit.RowIndex].Cells[Math.Max(0, hit.ColumnIndex)];
            }
            Kontextmenue(e.Location);
        };

        _zeitraum.Geaendert += ZeitraumGeaendert;
        _offen.CheckedChanged += (_, _) => { _behalten.Leeren(); Neuaufbau(true); };
        _kollisionen.CheckedChanged += (_, _) => { _behalten.Leeren(); Neuaufbau(true); };
        _vaSammeln.CheckedChanged += (_, _) =>
        {
            AppZustand.Einstellungen.VeranstaltungenZusammenfassen = _vaSammeln.Checked;
            AppZustand.Einstellungen.Speichern();
            Neuaufbau(true);
        };
        _element.SelectedIndexChanged += (_, _) => { if (_laedt) return; _behalten.Leeren(); Neuaufbau(true); };
        var ansichtName = new Label { Dock = DockStyle.Top, Height = 19, Padding = new Padding(13, 0, 0, 0), BackColor = Ui.Kopf, Text = AnsichtName };
        // das Mausrad blättert nur durch die Ansichten, nie in die Befehle am Ende der Liste
        Steuerelemente.ListenSuche.NurWerte(_ansicht, o => o is not AnsichtBefehl);
        _ansicht.SelectedIndexChanged += (_, _) =>
        {
            if (_laedtAnsicht) return;
            // Befehle unten in der Liste (Format speichern als…, Bearbeiten, Löschen): ausführen, die Ansicht bleibt
            if (_ansicht.SelectedItem is AnsichtBefehl befehl)
            {
                _laedtAnsicht = true;
                _ansicht.SelectedItem = _letztesFormat;
                _laedtAnsicht = false;
                BeginInvoke(() => AnsichtBefehlAusfuehren(befehl));
                return;
            }
            _letztesFormat = Fmt;
            AppZustand.Einstellungen.Vertretungsansicht = Fmt.Langname;
            AppZustand.Einstellungen.Speichern();
            Text = "Vertretungen / " + Fmt.Langname;
            ElementeFuellen();
            _elementGruppe.Text = LehrerSicht ? "Vertreter" : "Klasse(n)";
            ansichtName.Text = Fmt.Langname;
            if (_inhalt.Checked) _inhalt.Checked = false;
            _behalten.Leeren();
            _sortSpalte = null;
            Neuaufbau(true);
            ReihenfolgeAnwenden();
            FelderAnwenden();
        };
        _nr.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || !int.TryParse(_nr.Text, out var nr)) return;
            e.SuppressKeyPress = true;
            Springen(nr);
        };
        _nr.Schritt = richtung =>
        {
            // nächste bzw. vorige vorhandene Vtr-Nr. (ausgehend von der aktuellen Vertretung bzw. der eingegebenen Nummer)
            var aktuell = (_g.CurrentRow?.Tag as Vertretung)?.Id ?? (int.TryParse(_nr.Text, out var t) ? t : 0);
            if (Vertretungsnummern.Nachbar(D.Vertretungen.Select(x => x.Id), aktuell, richtung) is int z) { Springen(z); _nr.Anzeigen(z); }
        };

        // wie im Vorbild: Name der Ansicht („Klasse - Standard“) über der Tabelle (Label oben beim Auswahlfeld angelegt)
        // Vorlage: Tabelle 9 Pixel vom linken und rechten Fensterrand eingerückt (Fensterfläche ringsum)
        // Vorbild (Bild 308): Tabellenrahmen endet direkt über der 36 Pixel hohen Fußleiste
        var tabellenFlaeche = new Panel { Dock = DockStyle.Fill, Padding = new Padding(9, 0, 9, 0), BackColor = Ui.Kopf };
        tabellenFlaeche.Controls.Add(_g);
        Controls.Add(tabellenFlaeche);
        Controls.Add(ansichtName);
        Controls.Add(filter);
        Controls.Add(unten);
        Controls.Add(ts);
        AppZustand.DatumGewechselt += DatumGewechselt;
        AppZustand.VertretungGewaehlt += FremdGewaehlt;
        FormClosed += (_, _) =>
        {
            AppZustand.DatumGewechselt -= DatumGewechselt;
            AppZustand.VertretungGewaehlt -= FremdGewaehlt;
        };
        Shown += (_, _) => { ZeitraumGeaendert(); FelderAnwenden(); };
    }

    /// <summary>
    /// Felder der Ansicht (wie im Vorbild): Spaltenname, Überschrift, Bezeichnung im Dialog „Felder der Ansicht“, Breite, nur lesen,
    /// standardmäßig aktiv, Anzeige wahlweise als Kurz- oder Langname.
    /// </summary>
    /// <summary>Kurzer Hilfetext je Spalte für die Statuszeile (Spaltenhilfe).</summary>
    internal static readonly Dictionary<string, string> Spaltenhilfen = new()
    {
        ["Nr"] = "Vertretungsnummer zur eindeutigen Kennzeichnung der Vertretung",
        ["Art"] = "Art der Vertretung (Vertretung, Entfall, Betreuung, Verlegung, Sondereinsatz …)",
        ["Datum"] = "Datum der Vertretung (TT.MM.)",
        ["Tag"] = "Wochentag der Vertretung",
        ["Std"] = "Stunde der Vertretung",
        ["Zeit"] = "Beginn- und Endzeit der Stunde laut Zeitraster",
        ["Fach"] = "(Fach): Fach laut Stundenplan",
        ["NFach"] = "Fach, das in der Vertretungsstunde unterrichtet wird",
        ["Lehrer"] = "(Lehrer): Lehrkraft laut Stundenplan, die abwesend ist",
        ["Vertreter"] = "Vertreter: Lehrkraft, die die Stunde übernimmt (--- = Entfall, +++ = ohne Lehrkraft)",
        ["AKlassen"] = "(Klasse(n)): Klassen laut Stundenplan",
        ["Klassen"] = "Klasse(n), die in der Vertretungsstunde unterrichtet werden",
        ["Raum"] = "(Raum): Raum laut Stundenplan",
        ["NRaum"] = "Raum, in dem die Vertretungsstunde stattfindet",
        ["Kz"] = "Statistik-Kennzeichen der Vertretung für eigene Auswertungen",
        ["Von"] = "Vertr. von: Stunde, aus der der Unterricht hierher verlegt wurde",
        ["Nach"] = "(Le.) nach: Stunde, in die der Unterricht wegverlegt wurde",
        ["UText"] = "Text des Unterrichts laut Unterrichtsdaten",
        ["UZText"] = "Zeilentext der Unterrichtszeile laut Unterrichtsdaten",
        ["Beschr"] = "Beschreibung der Vertretung",
        ["Text"] = "Vertretungstext, erscheint im Vertretungsplan",
        ["Entf"] = "Entfall: die Stunde findet nicht statt",
        ["Mitb"] = "Mitbetreuung: eine Lehrkraft betreut die Klasse zusätzlich zu ihrem eigenen Unterricht",
        ["Kopp"] = "Vertretungs-Kopplung: gemeinsam vertretene Kopplungszeilen",
        ["Neu"] = "Neue Vertretung seit der letzten Ausgabe des Vertretungsplans",
        ["Fix"] = "(X) Fixiert: die Vertretung wird von der Automatik nicht verändert",
        ["Grund"] = "Absenzgrund der abwesenden Lehrkraft, wird für die Zählerführung benötigt",
        ["ND"] = "N. Druck: die Vertretung erscheint nicht im gedruckten Vertretungsplan",
        ["Text2"] = "Zweiter Vertretungs-Text, z. B. für Lehrerinformationen",
        ["Ben"] = "Benachrichtigen: die Vertretung soll der Lehrkraft mitgeteilt werden",
        ["Zaehler"] = "Zählen: die Vertretung im Vertretungszähler der Lehrkraft berücksichtigen",
        ["Unterschrift"] = "Unterschrift der Lehrkraft zur Kenntnisnahme",
        ["Wert"] = "Wert bzw. Faktor der Vertretung für den Vertretungszähler",
        ["SG"] = "Schülergruppe der Vertretungsstunde",
        ["Abt"] = "Abteilung der Vertretung",
        ["Benutzer"] = "Benutzer, der die Vertretung zuletzt bearbeitet hat",
        ["Mehr"] = "Mehrarbeit: die Vertretung zählt als Mehrarbeitsstunde",
    };

    internal static readonly (string Name, string Kopf, string Feld, int Breite, bool Lesbar, bool Standard, bool Lang)[] Spalten =
    {
        // Reihenfolge und Bezeichnungen wie im Dialog „Felder der Ansicht“ des Vorbilds (Handbuch Vertretungsplanung, Kap. 7.1)
        ("Nr", "Vtr-Nr.", "Vertretungsnummer", 44, true, true, false), ("Art", "Art", "Art der Vertretung", 67, true, true, false),
        ("Datum", "Datum", "Datum (TT.MM.)", 44, true, false, false), ("Tag", "Tag", "Tag", 30, true, false, false),
        ("Std", "Stunde", "Std.", 43, true, true, false), ("Zeit", "Zeit", "Beginn- und Endzeit", 76, true, false, false),
        ("Fach", "(Fach)", "statt Fach:", 43, true, true, true), ("NFach", "Fach", "Fach", 43, false, true, true),
        ("Lehrer", "(Lehrer)", "statt Lehrer:", 43, true, true, true), ("Vertreter", "Vertreter", "Vertreter", 43, false, true, true),
        ("AKlassen", "(Klasse(n))", "statt Klasse(n):", 62, true, false, true), ("Klassen", "Klasse(n)", "Klasse(n)", 43, true, true, true),
        ("Raum", "(Raum)", "statt Raum:", 43, true, true, true), ("NRaum", "Raum", "Raum", 43, false, true, true),
        ("Kz", "Statistik", "Statistik-Kennzeichen", 50, false, false, false),
        ("Von", "Vertr. von", "Verlegung", 67, true, true, false), ("Nach", "(Le.) nach", "Wegverlegung", 67, true, true, false),
        ("UText", "Unt.-Text", "Unterrichts-Text", 90, true, false, false), ("UZText", "Unt.-Zeilentext", "Unterrichts-Zeilentext", 90, true, false, false),
        ("Beschr", "Beschr.", "Beschr.", 70, false, false, false), ("Text", "Text", "Vertretungs-Text", 67, false, true, false),
        ("Entf", "Entfall", "Entfall", 44, true, false, false), ("Mitb", "Mitbetr.", "Mitbetreuung", 50, true, false, false),
        ("Kopp", "Vtr-Kopplung", "Vertretungs-Kopplung", 50, false, false, false), ("Neu", "Neu", "Neue Vertretung", 36, true, false, false),
        ("Fix", "(X)", "(X) Fixiert", 30, true, false, false), ("Grund", "Absenzgrund", "Absenzgrund", 80, true, false, true),
        ("ND", "N.Druck (N)", "(N) Nicht Drucken", 44, true, false, false), ("Text2", "Vertr.-Text-2", "Vertretungs-Text 2", 120, false, false, false),
        ("Ben", "Benachr.", "Benachrichtigen", 54, true, false, false), ("Zaehler", "Zählen", "Zähler", 46, true, false, false),
        ("Unterschrift", "Unterschrift", "Unterschrift", 80, true, false, false), ("Wert", "Wert", "Wert bzw. Faktor", 46, false, false, false),
        ("SG", "Schülergruppe", "Schülergruppe", 110, false, false, false), ("Abt", "Abteilung", "Abteilung", 70, true, false, true),
        ("Benutzer", "Benutzer", "Benutzer", 70, true, false, false), ("Mehr", "Mehrarb.", "Mehrarbeit", 54, true, false, false),
    };

    /// <summary>
    /// Standardansicht wie im Vorbild (Desktop): Vtr-Nr. Art Stunde Klasse(n) (Lehrer) Vertreter (Raum) Raum (Fach) Fach Vertr. von (Le.) nach Text;
    /// das Datum steht (wenn eingeblendet) hinter der Art, alle übrigen Felder folgen in der Reihenfolge von <see cref="Spalten"/>.
    /// </summary>
    internal static readonly string[] StandardReihenfolge =
        { "Nr", "Art", "Datum", "Tag", "Std", "Zeit", "Klassen", "AKlassen", "Lehrer", "Vertreter", "Raum", "NRaum", "Fach", "NFach", "Von", "Nach", "Text" };

    private string AnsichtName => Fmt.Langname;

    // ----------------------------------------------------------------------------------------------
    // Sortierung (Handbuch Kap. 13.1.1.3)
    // ----------------------------------------------------------------------------------------------

    /// <summary>Gespeicherte Sortierkriterien der Ansicht (leer = Standard: Datum, Klasse bzw. Lehrer, Stunde).</summary>
    private List<VertretungsSortierkriterium> Sortierung() =>
        (AppZustand.Einstellungen.VertretungsSortierung.GetValueOrDefault(AnsichtName) ?? new List<VertretungsSortierkriterium>()).Where(k => _g.Columns.Contains(k.Feld)).ToList();

    /// <summary>
    /// Dialog „Sortierkriterien“: „Sortieren nach“ und viermal „dann nach“, je Feld (oder „--Keine--“) und Aufsteigend/Absteigend;
    /// ein weiteres Kriterium ist erst wählbar, wenn das vorige gesetzt ist. Ok, Abbrechen, Übernehmen.
    /// </summary>
    private void SortierDialog()
    {
        const string keine = "--Keine--";
        using var dlg = new Form
        {
            Text = "Sortierkriterien", Font = Ui.Schrift, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(360, 520), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, BackColor = Ui.Kopf,
        };
        var felder = Spalten.Select(s => (s.Name, Text: s.Feld)).ToList();
        var gespeichert = Sortierung();
        var kombis = new List<ComboBox>();
        var ab = new List<RadioButton>();
        for (var i = 0; i < 5; i++)
        {
            var grp = new GroupBox { Text = i == 0 ? "Sortieren nach" : "dann nach", Left = 24, Top = 12 + i * 82, Width = 312, Height = 74 };
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 10, Top = 20, Width = 290 };
            cb.Items.Add(keine);
            foreach (var f in felder) cb.Items.Add(f.Text);
            var auf = new RadioButton { Text = "Aufsteigend", Left = 10, Top = 46, AutoSize = true, Checked = true };
            var abw = new RadioButton { Text = "Absteigend", Left = 150, Top = 46, AutoSize = true };
            var k = i < gespeichert.Count ? gespeichert[i] : null;
            cb.SelectedIndex = k is null ? 0 : 1 + felder.FindIndex(f => f.Name == k.Feld);
            if (k?.Absteigend == true) abw.Checked = true;
            grp.Controls.AddRange(new Control[] { cb, auf, abw });
            dlg.Controls.Add(grp);
            kombis.Add(cb);
            ab.Add(abw);
        }
        void Freigeben()
        {
            for (var i = 0; i < kombis.Count; i++)
                kombis[i].Parent!.Enabled = i == 0 || (kombis[i - 1].Parent!.Enabled && kombis[i - 1].SelectedIndex > 0);
        }
        foreach (var cb in kombis) cb.SelectedIndexChanged += (_, _) => Freigeben();
        Freigeben();
        var ok = new Button { Text = "Ok", Left = 76, Top = 480, Width = 80, Height = 26 };
        var abbrechen = new Button { Text = "Abbrechen", Left = 164, Top = 480, Width = 80, Height = 26, DialogResult = DialogResult.Cancel };
        var uebernehmen = new Button { Text = "Übernehmen", Left = 252, Top = 480, Width = 84, Height = 26 };
        dlg.Controls.AddRange(new Control[] { ok, abbrechen, uebernehmen });
        dlg.AcceptButton = ok;
        dlg.CancelButton = abbrechen;
        void Uebernehmen()
        {
            var liste = new List<VertretungsSortierkriterium>();
            for (var i = 0; i < kombis.Count && kombis[i].Parent!.Enabled && kombis[i].SelectedIndex > 0; i++)
                liste.Add(new VertretungsSortierkriterium { Feld = felder[kombis[i].SelectedIndex - 1].Name, Absteigend = ab[i].Checked });
            if (liste.Count == 0) AppZustand.Einstellungen.VertretungsSortierung.Remove(AnsichtName);
            else AppZustand.Einstellungen.VertretungsSortierung[AnsichtName] = liste;
            AppZustand.Einstellungen.Speichern();
            // die gespeicherte Sortierung gilt, bis wieder auf eine Spaltenüberschrift geklickt wird
            _sortSpalte = null;
            Neuaufbau(true);
        }
        ok.Click += (_, _) => { Uebernehmen(); dlg.DialogResult = DialogResult.OK; };
        uebernehmen.Click += (_, _) => Uebernehmen();
        dlg.ShowDialog(this);
    }

    /// <summary>Gespeicherte Felder der Ansicht: Feld → Kennzeichen ("a" aktiv, "d" drucken, "L" Langname); fehlt = Standard.</summary>
    private Dictionary<string, string> FeldEinstellungen()
    {
        var std = StandardFelder(AnsichtName);
        if (!AppZustand.Einstellungen.VertretungsFelder.TryGetValue(AnsichtName, out var f))
            f = Spalten.ToDictionary(s => s.Name, s => StandardFeld(s.Name, std(s)));
        foreach (var s in Spalten.Where(s => !f.ContainsKey(s.Name))) f[s.Name] = StandardFeld(s.Name, std(s));
        f["Nr"] = "a" + (f["Nr"].Contains('d') ? "d" : "") + (f["Nr"].Contains('L') ? "L" : ""); // am Bildschirm nicht ausblendbar
        return f;
    }

    /// <summary>
    /// Standardfelder einer Ansicht: die „Vertretungs-Regelungsansicht“ zeigt wie in der Vorlage Vtr-Nr., Stunde, (Lehrer), Vertreter,
    /// (Klasse(n)), Klasse(n), (Fach), Fach, (Raum), Raum, Art und Text; alle übrigen Ansichten die Standardfelder aus <see cref="Spalten"/>.
    /// </summary>
    internal static Func<(string Name, string Kopf, string Feld, int Breite, bool Lesbar, bool Standard, bool Lang), bool> StandardFelder(string ansicht) =>
        ansicht == Vertretungsformate.Regelungsansicht ? s => Vertretungsformate.RegelungsFelder.Contains(s.Name) : s => s.Standard;

    /// <summary>Standard-Reihenfolge der Spalten einer Ansicht (siehe <see cref="StandardReihenfolge"/>).</summary>
    internal static IReadOnlyList<string> Reihenfolge(string ansicht)
    {
        var vorn = ansicht == Vertretungsformate.Regelungsansicht ? Vertretungsformate.RegelungsFelder : StandardReihenfolge;
        return vorn.Concat(StandardReihenfolge).Concat(Spalten.Select(x => x.Name)).Distinct().ToList();
    }

    /// <summary>
    /// Spaltenreihenfolge der gewählten Ansicht anwenden – nur solange der Benutzer keine eigene Anordnung der Tabelle gemerkt hat
    /// (gespeicherte Tabellenformate gehen immer vor).
    /// </summary>
    private void ReihenfolgeAnwenden()
    {
        // die „Vertretungs-Regelungsansicht“ hat immer ihre feste Spaltenfolge (auch nach dem Neuaufbau der Spalten)
        var regelung = AnsichtName == Vertretungsformate.Regelungsansicht;
        var warRegelung = _warRegelung;
        _warRegelung = regelung;
        var praefix = nameof(VertretungenFenster) + "/";
        var layouts = AppZustand.Einstellungen.Tabellenlayouts;
        // gemerkte Anordnung beim Wechsel in die Regelungsansicht sichern (dort wird sie durch das Ein-/Ausblenden der Felder überschrieben)
        if (regelung && !warRegelung) _layoutVorRegelung = layouts.Where(kv => kv.Key.StartsWith(praefix, StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
        if (!regelung && warRegelung && _layoutVorRegelung is { } gesichert)
        {
            foreach (var k in layouts.Keys.Where(k => k.StartsWith(praefix, StringComparison.Ordinal)).ToList()) layouts.Remove(k);
            foreach (var kv in gesichert) layouts[kv.Key] = kv.Value;
            _layoutVorRegelung = null;
            AppZustand.Einstellungen.Speichern();
        }
        if (regelung)
        {
            SpaltenfolgeSetzen();
            BeginInvoke(() => { if (!IsDisposed && AnsichtName == Vertretungsformate.Regelungsansicht) SpaltenfolgeSetzen(); });
            return;
        }
        if (AppZustand.Einstellungen.Tabellenlayouts.Any(kv => kv.Key.StartsWith(nameof(VertretungenFenster) + "/", StringComparison.Ordinal) && kv.Value.Count > 0))
        {
            if (warRegelung)
            {
                // zurück aus der Regelungsansicht: Standardfolge, darüber die gemerkte Anordnung
                SpaltenfolgeSetzen();
                Steuerelemente.TabellenFormate.ErneutAnwenden(_g);
            }
            return;
        }
        SpaltenfolgeSetzen();
    }

    private bool _warRegelung;
    private Dictionary<string, List<Tabellenspalte>>? _layoutVorRegelung;

    private void SpaltenfolgeSetzen()
    {
        var reihe = Reihenfolge(AnsichtName);
        for (var i = 0; i < reihe.Count; i++) _g.Columns[reihe[i]]!.DisplayIndex = i;
    }

    /// <summary>Standard-Kennzeichen eines Feldes: aktiv und drucken; das Datum erscheint automatisch („m“), sobald mehrere Tage gezeigt werden.</summary>
    internal static string StandardFeld(string name, bool standard) => standard ? "ad" : name == "Datum" ? "m" : "";

    /// <summary>Feld am Bildschirm ('a') bzw. im Druck ('d') zeigen – „m“ (automatisch) zeigt es bei mehreren Tagen.</summary>
    internal static bool FeldAktiv(string kennzeichen, char art, bool mehrereTage) => kennzeichen.Contains(art) || (mehrereTage && kennzeichen.Contains('m'));

    private bool MehrereTage => Bis > Von;

    private bool Langname(string spalte) => (_felder ?? FeldEinstellungen()).TryGetValue(spalte, out var x) && x.Contains('L');

    /// <summary>
    /// Standardansicht wie im Vorbild: Reihenfolge, Breiten und Überschriften der Spalten sowie die Felder der Ansicht zurücksetzen
    /// (gespeicherte Tabellenformate bleiben erhalten und lassen sich wieder wählen).
    /// </summary>
    internal void Standardansicht() => Steuerelemente.TabellenFormate.StandardWiederherstellen(_g);

    /// <summary>Selbsttest: sichtbare Spalten in Anzeigereihenfolge (Überschriften).</summary>
    internal IReadOnlyList<string> SichtbareSpalten() =>
        _g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => c.HeaderText).ToList();

    /// <summary>Selbsttest: Spalte verschieben bzw. ausblenden wie per Maus (gemerkte Anordnung).</summary>
    internal void SpalteVerschieben(string name, int anzeigeIndex) => _g.Columns[name]!.DisplayIndex = anzeigeIndex;

    /// <summary>Spalten laut „Felder der Ansicht“ ein- bzw. ausblenden.</summary>
    private void FelderAnwenden()
    {
        if (!IsHandleCreated || _inhalt.Checked) return;
        var f = FeldEinstellungen();
        foreach (var s in Spalten)
            Steuerelemente.TabellenFormate.SpalteSichtbar(_g, _g.Columns[s.Name]!, FeldAktiv(f[s.Name], 'a', MehrereTage));
    }

    /// <summary>Dialog „Felder der Ansicht“: Feld / aktiv / drucken / Anzeige von (Kurzname, Langname); Ok, Übernahme, Abbrechen.</summary>
    private void FelderDialog()
    {
        var f = FeldEinstellungen();
        // Maße wie im Handbuch-Bild (96 dpi, Kap. 7.1): Fenster 366 × 678, oben Ok / Übernahme / Abbrechen (90 × 20, Abstand 9),
        // darunter die Tabelle ab y = 37 mit Zeilen von 15 Pixeln; Spalten Feld 190, aktiv 41, drucken 44, Anzeige von 67
        using var dlg = new Form
        {
            Text = "Felder der Ansicht", Font = Ui.Schrift, FormBorderStyle = FormBorderStyle.Sizable, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(366, 678), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, BackColor = Ui.Kopf, MinimumSize = new Size(300, 300),
        };
        var ok = new Button { Text = "Ok", Left = 10, Top = 10, Width = 90, Height = 20 };
        var uebernahme = new Button { Text = "Übernahme", Left = 109, Top = 10, Width = 90, Height = 20 };
        var abbrechen = new Button { Text = "Abbrechen", Left = 208, Top = 10, Width = 90, Height = 20, DialogResult = DialogResult.Cancel };
        dlg.Controls.AddRange(new Control[] { ok, uebernahme, abbrechen });
        var t = new DataGridView { Left = 0, Top = 37, Width = 366, Height = 641, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        Ui.RasterGestalten(t, true);
        t.AllowUserToAddRows = t.AllowUserToDeleteRows = false;
        t.RowHeadersVisible = false;
        t.ColumnHeadersHeight = 17;
        t.RowTemplate.Height = Ui.ZeilenHoehe();
        t.Columns.Add(new DataGridViewTextBoxColumn { Name = "F", HeaderText = "Feld", Width = 190, ReadOnly = true });
        t.Columns.Add(new DataGridViewCheckBoxColumn { Name = "A", HeaderText = "aktiv", Width = 41 });
        t.Columns.Add(new DataGridViewCheckBoxColumn { Name = "D", HeaderText = "drucken", Width = 44 });
        t.Columns.Add(new DataGridViewComboBoxColumn { Name = "L", HeaderText = "Anzeige von", Width = 67, FlatStyle = FlatStyle.Flat, DisplayStyleForCurrentCellOnly = true, DataSource = new[] { "", "Kurzname", "Langname" } });
        t.DataError += (_, e) => e.ThrowException = false;
        t.CurrentCellDirtyStateChanged += (_, _) => Steuerelemente.SuchKombi.SofortUebernehmen(t);
        foreach (var s in Spalten)
        {
            var x = f[s.Name];
            var r = t.Rows.Add(s.Feld, x.Contains('a'), x.Contains('d'), s.Lang ? (x.Contains('L') ? "Langname" : "Kurzname") : "");
            t.Rows[r].Tag = s.Name;
            if (StandardFelder(AnsichtName)(s)) t.Rows[r].Cells[0].Style.Font = Ui.SchriftFett;
            if (s.Name == "Datum") t.Rows[r].Cells[0].ToolTipText = "Wird automatisch eingeblendet, sobald mehrere Tage angezeigt werden.";
            if (!s.Lang) t.Rows[r].Cells["L"].ReadOnly = true;
            // Vertretungsnummer kann am Bildschirm nicht ausgeblendet werden (für den Druck schon)
            if (s.Name == "Nr") { t.Rows[r].Cells["A"].ReadOnly = true; t.Rows[r].Cells["A"].Style.BackColor = Color.Gainsboro; }
        }
        void Uebernehmen()
        {
            t.EndEdit();
            var neu = new Dictionary<string, string>();
            foreach (DataGridViewRow r in t.Rows)
                neu[(string)r.Tag!] = (r.Cells["A"].Value is true ? "a" : "") + (r.Cells["D"].Value is true ? "d" : "") + (r.Cells["L"].Value as string == "Langname" ? "L" : "")
                                      + (r.Cells["A"].Value is not true && f[(string)r.Tag!].Contains('m') ? "m" : "");
            AppZustand.Einstellungen.VertretungsFelder[AnsichtName] = neu;
            AppZustand.Einstellungen.Speichern();
            if (_inhalt.Checked) _inhalt.Checked = false;
            FelderAnwenden();
            Neuaufbau(true);
        }
        ok.Click += (_, _) => { Uebernehmen(); dlg.DialogResult = DialogResult.OK; };
        uebernahme.Click += (_, _) => Uebernehmen();
        dlg.CancelButton = abbrechen;
        dlg.Controls.Add(t);
        dlg.ShowDialog(this);
    }

    /// <summary>Felder mit Inhalt: alle Spalten zeigen, die eine Eingabe enthalten; erneuter Klick stellt die vorherigen Spalten wieder her.</summary>
    private void FelderMitInhalt(bool an)
    {
        if (an)
        {
            _vorInhalt = _g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(c => c.Name).ToHashSet();
            foreach (DataGridViewColumn c in _g.Columns)
            {
                var inhalt = c.Name == "Nr" || _g.Rows.Cast<DataGridViewRow>().Any(r => r.Cells[c.Index].Value is { } v && v.ToString() is { Length: > 0 } s && s != "False");
                if (inhalt && !c.Visible) Steuerelemente.TabellenFormate.SpalteSichtbar(_g, c, true);
            }
        }
        else if (_vorInhalt != null)
        {
            foreach (DataGridViewColumn c in _g.Columns) Steuerelemente.TabellenFormate.SpalteSichtbar(_g, c, _vorInhalt.Contains(c.Name));
            _vorInhalt = null;
        }
    }

    /// <summary>Einstellungen des Vertretungsfensters: angezeigte Vertretungsarten (je Ansicht) und regulären Unterricht anzeigen.</summary>
    private void FensterEinstellungen()
    {
        using var dlg = new Dialog("Einstellungen: Vertretungen / " + AnsichtName, 380, 560);
        dlg.Controls.Add(new Label { Text = "Diese Vertretungsarten werden angezeigt:", Left = 12, Top = 10, AutoSize = true });
        var liste = new CheckedListBox { Left = 12, Top = 32, Width = 350, Height = 400, CheckOnClick = true, IntegralHeight = false };
        var arten = Enum.GetValues<VertretungsArt>().OrderBy(a => ArtAnzeige(D, a), StringComparer.Create(Format.De, true)).ToList();
        var aus = AppZustand.Einstellungen.VertretungsArtenAus.GetValueOrDefault(AnsichtName) ?? new List<string>();
        foreach (var a in arten) liste.Items.Add(ArtAnzeige(D, a), !aus.Contains(a.ToString()) && (a != VertretungsArt.Unterricht || AppZustand.Einstellungen.VertretungenUnterrichtZeigen));
        dlg.Controls.Add(liste);
        dlg.Controls.Add(new Label
        {
            Text = "„Unterricht“ blendet auch den regulär stattfindenden Unterricht ein. Bezeichnung und Farbe der Vertretungsarten: Einstellungen › Farben und Bezeichnungen.",
            Left = 12, Top = 438, Width = 350, Height = 44, ForeColor = Color.DimGray,
        });
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var neu = new List<string>();
        for (var i = 0; i < arten.Count; i++)
        {
            if (arten[i] == VertretungsArt.Unterricht) { AppZustand.Einstellungen.VertretungenUnterrichtZeigen = liste.GetItemChecked(i); continue; }
            if (!liste.GetItemChecked(i)) neu.Add(arten[i].ToString());
        }
        AppZustand.Einstellungen.VertretungsArtenAus[AnsichtName] = neu;
        AppZustand.Einstellungen.Speichern();
        Neuaufbau(true);
    }

    /// <summary>Liste drucken: Spalten laut „Felder der Ansicht“ (drucken) – auch die Vtr-Nr. kann für den Druck ausgeblendet werden.</summary>
    private void ListeDrucken()
    {
        if (_g.IsCurrentCellInEditMode) _g.EndEdit();
        var f = FeldEinstellungen();
        var vorher = _g.Columns.Cast<DataGridViewColumn>().ToDictionary(c => c, c => c.Visible);
        try
        {
            foreach (var s in Spalten) _g.Columns[s.Name]!.Visible = FeldAktiv(f[s.Name], 'd', MehrereTage);
            if (!_g.Columns.Cast<DataGridViewColumn>().Any(c => c.Visible)) _g.Columns["Art"]!.Visible = true;
            // Unterschrift: Leerfeld zum Abzeichnen; Seitenlayout „Nur neue Vertretungen“
            var nurNeue = AppZustand.Einstellungen.Vertretungsdruck.NurNeue;
            ListenDruck.DruckenTabelle(this, Text + (nurNeue ? " (nur neue)" : ""), _g, true, new HashSet<string> { _g.Columns["Unterschrift"]!.HeaderText },
                nurNeue ? r => r.Tag is Vertretung v && Vertretungen.IstNeu(v, Doc.Sitzungsbeginn) : null);
        }
        finally
        {
            foreach (var (c, v) in vorher) c.Visible = v;
        }
    }

    private bool ArtSichtbar(VertretungsArt a) =>
        a == VertretungsArt.Unterricht ? AppZustand.Einstellungen.VertretungenUnterrichtZeigen
            : !(AppZustand.Einstellungen.VertretungsArtenAus.TryGetValue(AnsichtName, out var aus) && aus.Contains(a.ToString()));

    public void AnsichtSetzen(string ansicht)
    {
        if (Formate.FirstOrDefault(f => f.Langname == ansicht) is not { } f) return;
        if (!_ansicht.Items.Contains(f)) AnsichtenFuellen(Fmt.Langname);
        _ansicht.SelectedItem = f;
    }

    /// <summary>Selbsttest: Name des aktuellen Vertretungsformats.</summary>
    internal string AktuellesFormat => Fmt.Langname;

    private bool _laedtAnsicht;

    /// <summary>Auswahl unten rechts: alle Vertretungsformate, darunter (fett) Format speichern, Format speichern als…, Bearbeiten, Löschen.</summary>
    internal void AnsichtenFuellen(string? waehlen = null)
    {
        _laedtAnsicht = true;
        try
        {
            waehlen ??= _letztesFormat?.Langname ?? AppZustand.Einstellungen.Vertretungsansicht;
            _ansicht.Items.Clear();
            foreach (var f in Formate) _ansicht.Items.Add(f);
            _ansicht.Items.AddRange(new object[] { BefehlSpeichern, BefehlSpeichernAls, BefehlBearbeiten, BefehlLoeschen });
            var neu = Vertretungsformate.Finden(Formate, waehlen);
            _ansicht.SelectedItem = neu;
            _letztesFormat = neu;
        }
        finally { _laedtAnsicht = false; }
    }

    /// <summary>Befehle fett und durch eine Linie von den Formaten abgesetzt (wie im Vorbild).</summary>
    private void AnsichtZeichnen(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0) return;
        var item = _ansicht.Items[e.Index];
        // wie alle Auswahllisten: normaler Schnitt (auch die Befehle „Speichern …“), geglättete Listenschrift
        var schrift = Ui.OhneFett(e.Font ?? _ansicht.Font);
        var text = item is Vertretungsformat f ? f.Langname : Convert.ToString(item) ?? "";
        // „Löschen“ gilt nur für eigene Formate
        var grau = ReferenceEquals(item, BefehlLoeschen) && (!(_letztesFormat?.Eigen ?? false) || (_letztesFormat?.Geschuetzt ?? false));
        var farbe = (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : grau ? SystemColors.GrayText : SystemColors.ControlText;
        Ui.ListenText(e.Graphics, text, schrift, new Rectangle(e.Bounds.X + 1, e.Bounds.Y, e.Bounds.Width - 2, e.Bounds.Height), farbe);
        if (ReferenceEquals(item, BefehlSpeichern) && (e.State & DrawItemState.ComboBoxEdit) == 0) e.Graphics.DrawLine(SystemPens.ControlDark, e.Bounds.Left, e.Bounds.Top, e.Bounds.Right, e.Bounds.Top);
    }

    private void AnsichtBefehlAusfuehren(AnsichtBefehl b)
    {
        if (IsDisposed) return;
        if (ReferenceEquals(b, BefehlSpeichern))
        {
            AppZustand.Einstellungen.Speichern();
            _status.Text = $"Format „{Fmt.Langname}“ gespeichert.";
        }
        else if (ReferenceEquals(b, BefehlSpeichernAls)) FormatSpeichernAls();
        else if (ReferenceEquals(b, BefehlBearbeiten)) AppZustand.Haupt.VertretungsformateOeffnen();
        else if (ReferenceEquals(b, BefehlLoeschen))
        {
            var f = Fmt;
            if (!f.Eigen) { Ui.Info($"Das mitgelieferte Format „{f.Langname}“ kann nicht gelöscht werden."); return; }
            if (f.Geschuetzt) { Ui.Info($"Das Format „{f.Langname}“ ist geschützt und kann nicht gelöscht werden."); return; }
            if (!Ui.LoeschenBestaetigen(1, "Vertretungsformat", "Vertretungsformate", f.Langname)) return;
            FormatLoeschen(f);
        }
    }

    /// <summary>„Format speichern als…“ (Dialog „Neues Format“: Name, Langname): Kopie des aktuellen Formats mit seinen Feldern der Ansicht.</summary>
    internal void FormatSpeichernAls()
    {
        var r = NeuesFormatDialog.Zeigen(this, "", Fmt.Langname + " 2");
        if (r is null) return;
        if (Vertretungsformate.NamePruefen(Formate, r.Value.Name, r.Value.Langname) is { } fehler) { Ui.Info(fehler); return; }
        var neu = FormatKopieren(Fmt, r.Value.Name, r.Value.Langname);
        AnsichtSetzen(neu.Langname);
    }

    /// <summary>Format kopieren samt „Felder der Ansicht“, angezeigten Vertretungsarten und Sortierkriterien.</summary>
    internal static Vertretungsformat FormatKopieren(Vertretungsformat vorlage, string name, string langname)
    {
        var e = AppZustand.Einstellungen;
        var neu = Vertretungsformate.Kopieren(e.VertretungsformateListe, vorlage, name, langname);
        e.FormatEinstellungenKopieren(vorlage.Langname, neu.Langname);
        e.Speichern();
        AlleAnsichtenAktualisieren();
        return neu;
    }

    /// <summary>Eigenes Format löschen (mit seinen gespeicherten Feldern, Vertretungsarten und Sortierkriterien).</summary>
    internal static void FormatLoeschen(Vertretungsformat f)
    {
        var e = AppZustand.Einstellungen;
        if (!Vertretungsformate.Loeschen(e.VertretungsformateListe, f)) return;
        e.FormatEinstellungenEntfernen(f.Langname);
        if (e.Vertretungsansicht == f.Langname) e.Vertretungsansicht = Vertretungsformate.Finden(e.VertretungsformateListe, null).Langname;
        e.Speichern();
        AlleAnsichtenAktualisieren();
    }

    /// <summary>Auswahl der Ansicht in allen offenen Vertretungsfenstern neu füllen (nach Anlegen, Umbenennen, Löschen).</summary>
    internal static void AlleAnsichtenAktualisieren()
    {
        foreach (var vf in AppZustand.Haupt.MdiChildren.OfType<VertretungenFenster>())
        {
            var vorher = vf._letztesFormat;
            var name = vorher is not null && Formate.Contains(vorher) ? vorher.Langname : null;
            vf.AnsichtenFuellen(name);
            if (vorher is null || !ReferenceEquals(vf._letztesFormat, vorher)) vf.AnsichtGewechselt();
        }
    }


    /// <summary>Ansicht nach Löschen des gewählten Formats neu anwenden.</summary>
    private void AnsichtGewechselt()
    {
        var f = Fmt;
        _laedtAnsicht = true;
        _ansicht.SelectedItem = null;
        _laedtAnsicht = false;
        _ansicht.SelectedItem = f;
    }

    protected override bool EigeneAenderungenAnzeigen => true;

    protected override void Aktualisieren(AenderungsArt art)
    {
        _plaene.Clear();
        _kollisionen2.Clear();
        // Änderung – egal aus welchem Fenster (Vertretungsvorschlag, Stundenplan, Kopplung …): unter einem Filter verschwindet
        // keine sichtbare Zeile; erst das erneute Anwenden des Filters räumt auf
        if (FilterAktiv) ZeilenFesthalten();
        Neuaufbau();
    }

    /// <summary>Ids der aktuell angezeigten Vertretungszeilen (zusammengefasste Veranstaltungen mit allen Stunden).</summary>
    private List<int> SichtbareIds() =>
        Erweitern(_g.Rows.Cast<DataGridViewRow>().Select(r => r.Tag).OfType<Vertretung>()).Select(v => v.Id).ToList();

    /// <summary>Aktuelle und markierte Zeile(n) als bearbeitet merken, alle übrigen sichtbaren Zeilen bleiben bis zum erneuten Anwenden des Filters mit stehen.</summary>
    private void ZeilenFesthalten()
    {
        if (_g.CurrentRow?.Tag is not Vertretung { Id: not 0 } cur) return;
        _behalten.Merken(Aktuelle().Select(v => v.Id).Append(cur.Id), SichtbareIds());
    }

    private DateOnly Von => DateOnly.FromDateTime(_von.Value);
    private DateOnly Bis => DateOnly.FromDateTime(_bis.Value);

    private void DatumGewechselt(DateOnly datum)
    {
        if (!_sync || _ansichtFixiert || IsDisposed) return;
        _laedt = true;
        // eingefrorener Tages-Abstand (Schloss bei „Von-Bis“) bleibt erhalten
        _zeitraum.DatumSetzen(datum.ToDateTime(TimeOnly.MinValue));
        _laedt = false;
        ZeitraumGeaendert();
    }

    private void FremdGewaehlt(Vertretung? v)
    {
        if (v is null || _ansichtFixiert || _laedt || IsDisposed || ContainsFocus || _g.IsCurrentCellInEditMode) return;
        foreach (DataGridViewRow r in _g.Rows)
            if (r.Tag is Vertretung x && x.Id == v.Id)
            {
                _laedt = true;
                _g.ClearSelection();
                r.Selected = true;
                _g.CurrentCell = r.Cells[0];
                _laedt = false;
                return;
            }
    }

    /// <summary>Beim Zeitraumwechsel offene Vertretungen aus Absenzen, Veranstaltungen und Klausuren erzeugen (nur wenn sich etwas ändert).</summary>
    private void ZeitraumGeaendert()
    {
        if (_laedt) return;
        var von = Von;
        var bis = Bis;
        if (bis.DayNumber - von.DayNumber <= 31)
        {
            // Probeberechnung auf einer leichten Kopie (nur Vertretungen des Zeitraums und betroffene Veranstaltungen) statt der ganzen Datei
            var probe = Dokument.VertretungsProbe(D, von, bis);
            Vertretungen.Aktualisieren(probe, von, bis);
            if (Signatur(probe, von, bis) != Signatur(D, von, bis))
                Aendern($"Vertretungen {Format.Datum(von)}{(von == bis ? "" : " bis " + Format.Datum(bis))} aktualisiert", AenderungsArt.Vertretung, d => Vertretungen.Aktualisieren(d, von, bis));
        }
        if (von == bis && AppZustand.Datum != von)
        {
            _sync = false;
            AppZustand.DatumSetzen(von);
            _sync = true;
        }
        _plaene.Clear();
        _behalten.Leeren();
        Neuaufbau(true);
        FelderAnwenden();
    }

    private static string Signatur(Schuldatei d, DateOnly von, DateOnly bis) =>
        string.Join(";", d.Vertretungen.Where(v => v.Datum >= von && v.Datum <= bis).Select(v => $"{v.UnterrichtId}/{v.ZeilenIndex}/{v.Datum}/{v.Stunde}/{v.Art}/{v.VertreterId}/{v.GangId}").OrderBy(s => s));

    private Tagesplan Plan(DateOnly datum)
    {
        if (!_plaene.TryGetValue(datum, out var tp)) _plaene[datum] = tp = Tagesplan.Berechnen(D, datum);
        return tp;
    }

    /// <summary>
    /// Kollisionen je Zeile zwischengespeichert: Formatierung und Zeichnen fragen sie für jede sichtbare Zelle bei jedem Neuzeichnen ab
    /// (bei großen Listen tausendfach je Bildlauf); verworfen bei jedem Neuaufbau bzw. jeder Änderung.
    /// </summary>
    private readonly Dictionary<Vertretung, (string? Text, bool Lehrer, bool Raum)> _kollisionen2 = new(ReferenceEqualityComparer.Instance);

    private (string? Text, bool Lehrer, bool Raum) KollisionsInfo(Vertretung v)
    {
        if (_kollisionen2.TryGetValue(v, out var k)) return k;
        var text = KollisionBerechnen(v);
        var (l, r) = text is null ? (false, false) : KollisionsFelderBerechnen(v);
        return _kollisionen2[v] = (text, l, r);
    }

    private string? Kollision(Vertretung v) => KollisionsInfo(v).Text;

    private (bool Lehrer, bool Raum) KollisionsFelder(Vertretung v)
    {
        var k = KollisionsInfo(v);
        return (k.Lehrer, k.Raum);
    }

    /// <summary>Kollision: Vertreter ist zur Stunde anderweitig belegt bzw. abwesend, Raum doppelt belegt.</summary>
    private string? KollisionBerechnen(Vertretung v)
    {
        if (v.Id == 0) return null;
        if (_gruppen.TryGetValue(v.Id, out var gruppe) && gruppe.Count > 1)
            return gruppe.Select(KollisionEinzeln).FirstOrDefault(k => k != null);
        return KollisionEinzeln(v);
    }

    /// <summary>Art der Kollision für die Hervorhebung: Lehrer (Vertreter-Feld) oder Raum.</summary>
    private (bool Lehrer, bool Raum) KollisionsFelderBerechnen(Vertretung v)
    {
        var liste = _gruppen.TryGetValue(v.Id, out var g) ? g : new List<Vertretung> { v };
        var lehrer = liste.Any(x => !x.IstEntfall && x.VertreterId is int l && x.Art != VertretungsArt.TrotzAbsenz && !x.Mitbetreuung && Vertretungen.LehrerBelegt(D, Plan(x.Datum), l, x.Stunde, x) != null);
        var raum = liste.Any(x => !x.IstEntfall && !x.RaumOffen && x.Art != VertretungsArt.Pausenaufsicht && (x.VertretungsraumId ?? x.RaumId) is int r && RaumMehrfach(Plan(x.Datum), x.Stunde, r));
        return (lehrer, raum);
    }

    /// <summary>Raum in der Stunde von mehreren Unterrichten belegt? Kopplungszeilen desselben Unterrichts teilen sich den Raum.</summary>
    private static bool RaumMehrfach(Tagesplan tp, int stunde, int raum) =>
        tp.Stunde(stunde).Where(e => e.Findetstatt && e.RaumIds.Contains(raum)).Select(e => (object?)(e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) ?? e).Distinct().Count() > 1;

    private string? KollisionEinzeln(Vertretung v)
    {
        if (v.IstEntfall) return null;
        if (v.VertreterId is int l && Vertretungen.LehrerBelegt(D, Plan(v.Datum), l, v.Stunde, v) is { } g && v.Art != VertretungsArt.TrotzAbsenz && !v.Mitbetreuung) return g;
        // offener Raum („???“): wie eine offene Lehrervertretung nur rot, nicht als Raumkollision gelb hinterlegt
        var raum = v.RaumOffen ? null : v.VertretungsraumId ?? v.RaumId;
        if (raum is int r && v.Art != VertretungsArt.Pausenaufsicht &&
            RaumMehrfach(Plan(v.Datum), v.Stunde, r)) return $"Raum {Ix.KRaum(r)} doppelt belegt";
        return null;
    }

    private bool Passt(Vertretung v)
    {
        // Ansicht „Pausenaufsichten“ zeigt nur diese; in den übrigen Ansichten stehen sie wie im Vorbild mit in der Liste
        if (PausenSicht && v.Art != VertretungsArt.Pausenaufsicht) return false;
        // bearbeitete Zeilen bleiben sichtbar, auch wenn sie nicht mehr zum Filter passen, bis der Filter erneut angewendet wird
        var behalten = _behalten.Enthaelt(v.Id);
        if (_offen.Checked && !v.OffenOderRaumOffen && !behalten) return false;
        if (_kollisionen.Checked && KollisionEinzeln(v) is null && !behalten) return false;
        // wie im Vorbild: Veranstaltungen selbst stehen nicht in der Vertretungsliste, nur die zugehörigen Freisetzungen/Entfälle
        if (v.Art == VertretungsArt.Veranstaltung) return false;
        if (!ArtSichtbar(v.Art)) return false;
        // Bereitschaften und Unterricht, der nicht vertreten wird, stehen nicht in der Vertretungsliste
        if (Vertretungen.NichtInListe(D, v) && !behalten) return false;
        if (_element.SelectedItem is Eintrag { Id: int id } && !behalten)
        {
            var treffer = LehrerSicht
                ? v.LehrerId == id || v.VertreterId == id
                : v.NeueKlassenIds.Contains(id) || v.KlassenIds.Contains(id);
            if (!treffer) return false;
        }
        return true;
    }

    private void Neuaufbau() => Neuaufbau(false);

    /// <summary>Schlüssel einer Tabellenzeile: Vtr-Nr., bei reinen Unterrichtszeilen Unterricht/Zeile/Datum/Stunde.</summary>
    private static string Schluessel(Vertretung? v) =>
        v is null ? "" : v.Id != 0 ? "V" + v.Id : $"U{v.UnterrichtId}/{v.ZeilenIndex}/{v.Datum:yyyyMMdd}/{v.Stunde}";

    private static string? Schluessel(DataGridViewRow r) => r.Tag is Vertretung v ? Schluessel(v) : null;

    /// <summary>Filter, unter dem eine bearbeitete Zeile verschwinden könnte (dann bleibt sie stehen, bis der Filter erneut angewendet wird).</summary>
    private bool FilterAktiv => _offen.Checked || _kollisionen.Checked || _element.SelectedItem is Eintrag { Id: not null } || DruckSicht;

    /// <summary>
    /// Liste aktualisieren, ohne sie ganz neu zu laden: Werte bestehender Zeilen werden an Ort und Stelle erneuert, neue Zeilen an
    /// ihrem Platz eingefügt, weggefallene entfernt – Zeile, Spalte, Markierung und Bildlauf bleiben, nichts springt
    /// (<paramref name="neuSortieren"/> erzwingt die Sortierung, z. B. nach einem Filter- oder Ansichtswechsel; dann Neuaufbau mit
    /// Wiederherstellung der aktuellen Vertretung (Vtr-Nr.), Spalte und Bildlaufposition). Während eine Zelle bearbeitet wird, wird nicht neu aufgebaut, sondern beim Verlassen der Zelle nachgeholt.
    /// </summary>
    private void Neuaufbau(bool neuSortieren)
    {
        using var _m = Core.Messung.Start("VertretungenFenster.Neuaufbau");
        using var _ix = DatenIndex.Gemeinsam(D, Ix);
        if (IsDisposed) return;
        if (_g.IsCurrentCellInEditMode)
        {
            _neuaufbauAusstehend = true;
            _sortierenAusstehend |= neuSortieren;
            return;
        }
        neuSortieren |= _sortierenAusstehend;
        _neuaufbauAusstehend = _sortierenAusstehend = false;
        var vorher = AuswahlSignatur();
        _kollisionen2.Clear();
        _gruppen.Clear();
        _vaSammel.Clear();
        _weg.Clear();
        _felder = FeldEinstellungen();
        List<Vertretung> liste;
        try { using (Core.Messung.Start("Vertretungsliste: Zeilenliste")) liste = Zeilenliste(); }
        finally { _felder = null; }
        _laedt = true;
        try
        {
            // nur betroffene Zeilen ändern: Werte an Ort und Stelle, neue Zeilen an ihren Platz, weggefallene heraus – Zeile, Spalte,
            // Markierung, Bildlauf und Reihenfolge bleiben (neu sortiert wird nur nach Filter-, Ansichts- bzw. Sortierwechsel)
            using (Core.Messung.Start("Vertretungsliste: Tabellenabgleich"))
                Steuerelemente.TabellenAbgleich.Anwenden(_g, liste, Schluessel, Schluessel, ZeileSetzen, neuSortieren);
        }
        finally
        {
            _laedt = false;
        }
        SortGlyphen();
        if (!_nr.Focused) _nr.Anzeigen((_g.CurrentRow?.Tag as Vertretung)?.Id);
        _status.Text = "";
        // andere Fenster (Vorschlag, Stundenpläne) nur benachrichtigen, wenn sich die Auswahl tatsächlich geändert hat
        if (AuswahlSignatur() != vorher)
            using (Core.Messung.Start("Vertretungsliste: Gewaehlt"))
                Gewaehlt();
    }

    private string AuswahlSignatur() =>
        Schluessel(_g.CurrentRow?.Tag as Vertretung) + "|" + string.Join(",", _g.SelectedRows.Cast<DataGridViewRow>().Select(r => Schluessel(r)).OrderBy(x => x));

    /// <summary>Zeilen der Liste: Filter, Veranstaltungen je Tag zusammengefasst, sortiert (Standard oder nach gewählter Spalte).</summary>
    private List<Vertretung> Zeilenliste()
    {
        var lehrerSicht = LehrerSicht;
        var druck = DruckSicht;
        IEnumerable<Vertretung> liste = TauschZusammenfassen(Zusammenfassen(Vertretungen.ImZeitraum(D, Von, Bis).Where(Passt).ToList()));
        if (druck) liste = liste.Where(v => !v.NichtDrucken || _behalten.Enthaelt(v.Id));
        if (AppZustand.Einstellungen.VertretungenUnterrichtZeigen && !PausenSicht && !_offen.Checked && !_kollisionen.Checked) liste = liste.Concat(Unterrichtszeilen());
        var zeilen = liste.Where(FilterPasst).ToList();
        var vergleich = StringComparer.Create(Format.De, true);
        if (_sortSpalte is { } sp && _g.Columns.Contains(sp))
        {
            var i = _g.Columns[sp]!.Index;
            var werte = zeilen.ToDictionary(v => v, v => Werte(v)[i]?.ToString() ?? "");
            var sortiert = sp switch
            {
                "Nr" => Richtung(zeilen, v => v.Id),
                "Datum" or "Tag" => Richtung(zeilen, v => v.Datum).ThenBy(v => v.Stunde),
                "Std" or "Zeit" => Richtung(zeilen, v => v.Stunde).ThenBy(v => v.Datum),
                _ => _sortAbsteigend ? zeilen.OrderByDescending(v => werte[v], vergleich) : zeilen.OrderBy(v => werte[v], vergleich),
            };
            return sortiert.ThenBy(v => v.Datum).ThenBy(v => v.Stunde).ThenBy(v => v.Id).ToList();
        }
        // gespeicherte Sortierkriterien der Ansicht („Sortieren“, Handbuch Kap. 13.1.1.3)
        if (Sortierung() is { Count: > 0 } kriterien)
        {
            var werteJe = new Dictionary<Vertretung, object?[]>(ReferenceEqualityComparer.Instance);
            foreach (var z in zeilen) werteJe[z] = Werte(z);
            IOrderedEnumerable<Vertretung>? sortiert = null;
            foreach (var k in kriterien)
            {
                var i = _g.Columns[k.Feld]!.Index;
                IComparer<Vertretung> vgl = k.Feld switch
                {
                    "Nr" => Comparer<Vertretung>.Create((a, b) => a.Id.CompareTo(b.Id)),
                    "Datum" or "Tag" => Comparer<Vertretung>.Create((a, b) => a.Datum.CompareTo(b.Datum)),
                    "Std" or "Zeit" => Comparer<Vertretung>.Create((a, b) => a.Stunde.CompareTo(b.Stunde)),
                    _ => Comparer<Vertretung>.Create((a, b) => vergleich.Compare(werteJe[a][i]?.ToString() ?? "", werteJe[b][i]?.ToString() ?? "")),
                };
                sortiert = sortiert is null
                    ? (k.Absteigend ? zeilen.OrderByDescending(v => v, vgl) : zeilen.OrderBy(v => v, vgl))
                    : (k.Absteigend ? sortiert.ThenByDescending(v => v, vgl) : sortiert.ThenBy(v => v, vgl));
            }
            return sortiert!.ThenBy(v => v.Datum).ThenBy(v => v.Stunde).ThenBy(v => v.Id).ToList();
        }
        var standard = lehrerSicht
            ? zeilen.OrderBy(v => v.Datum).ThenBy(v => Ix.KLehrer(v.VertreterId ?? v.LehrerId), vergleich).ThenBy(v => v.Stunde)
            : zeilen.OrderBy(v => v.Datum).ThenBy(v => Ix.KKlassen(v.NeueKlassenIds), vergleich).ThenBy(v => v.Stunde);
        return standard.ThenBy(v => v.Id).ToList();
    }

    private IOrderedEnumerable<Vertretung> Richtung<T>(IEnumerable<Vertretung> liste, Func<Vertretung, T> schluessel) =>
        _sortAbsteigend ? liste.OrderByDescending(schluessel) : liste.OrderBy(schluessel);

    /// <summary>Klick auf eine Spaltenüberschrift: nach dieser Spalte sortieren, erneuter Klick kehrt die Richtung um (wie im Vorbild).</summary>
    private void SortierenNach(string spalte)
    {
        if (_g.IsCurrentCellInEditMode && !_g.EndEdit()) return;
        if (_sortSpalte == spalte) _sortAbsteigend = !_sortAbsteigend;
        else
        {
            _sortSpalte = spalte;
            _sortAbsteigend = false;
        }
        Neuaufbau(true);
    }

    private void SortGlyphen()
    {
        foreach (DataGridViewColumn c in _g.Columns)
        {
            var soll = c.Name == _sortSpalte ? (_sortAbsteigend ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
            if (c.HeaderCell.SortGlyphDirection != soll) c.HeaderCell.SortGlyphDirection = soll;
        }
    }

    /// <summary>
    /// Werte einer Zeile setzen – nur Zellen, deren Inhalt sich geändert hat (die aktuelle Zelle behält Fokus und Markierung).
    /// Werte außerhalb der Auswahlliste (Veranstaltung „Cer,New,?“, Langnamen) stehen in einer Textzelle.
    /// </summary>
    private void ZeileSetzen(DataGridViewRow zeile, Vertretung v)
    {
        zeile.Tag = v;
        var werte = Werte(v);
        for (var i = 0; i < werte.Length && i < zeile.Cells.Count; i++)
        {
            var neu = werte[i];
            var zelle = zeile.Cells[i];
            if (_g.Columns[i] is DataGridViewComboBoxColumn kombi)
            {
                var text = neu?.ToString() ?? "";
                if (zelle is DataGridViewComboBoxCell && !kombi.Items.Contains(text))
                {
                    ZelleErsetzen(zeile, i, new DataGridViewTextBoxCell { Value = text });
                    ZelleSperren(zeile, i, v);
                    continue;
                }
                neu = text;
            }
            if ((zelle.Value?.ToString() ?? "") != (neu?.ToString() ?? "")) zelle.Value = neu;
            ZelleSperren(zeile, i, v);
        }
        ZeilenHoeheSetzen(zeile);
    }

    /// <summary>
    /// Zeilenhöhe wie auf dem Original-Bildschirmfoto: 19 Pixel je Textzeile – mehrere Klassen („10A, 10C“) brechen in der schmalen
    /// Spalte um und machen die Zeile entsprechend höher (2 Klassen = 38 Pixel).
    /// </summary>
    private void ZeilenHoeheSetzen(DataGridViewRow zeile)
    {
        var zeilen = 1;
        foreach (var name in new[] { "Klassen", "AKlassen" })
        {
            if (_g.Columns[name] is not { Visible: true } spalte || zeile.Cells[spalte.Index].Value?.ToString() is not { Length: > 0 } text) continue;
            var schrift = _g.DefaultCellStyle.Font ?? _g.Font;
            var hoehe = TextRenderer.MeasureText(text, schrift, new Size(Math.Max(10, spalte.Width - 4), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            zeilen = Math.Max(zeilen, Math.Max(1, (int)Math.Round(hoehe / (double)schrift.Height)));
        }
        var soll = zeilen * _g.RowTemplate.Height;
        if (zeile.Height != soll) zeile.Height = soll;
    }

    /// <summary>
    /// Je Zeile nicht bearbeitbare Felder (Freisetzung, fixiert, Unterrichtszeile, zusammengefasste Veranstaltung) sperren – sie werden
    /// wie die nicht bearbeitbaren Spalten etwas dunkler hinterlegt (siehe Auswahlbreite.ZellFarben).
    /// </summary>
    private void ZelleSperren(DataGridViewRow zeile, int spalte, Vertretung v)
    {
        if (_g.Columns[spalte].ReadOnly) return;
        var gesperrt = !Bearbeitbar(v, _g.Columns[spalte].Name);
        if (zeile.Cells[spalte].ReadOnly != gesperrt) zeile.Cells[spalte].ReadOnly = gesperrt;
    }

    /// <summary>
    /// Ist das Feld in dieser Zeile bearbeitbar? Unterrichtszeilen und fixierte Vertretungen nicht, Veranstaltungen nur Vertreter und
    /// Text, zusammengefasste Veranstaltungszeilen nur die Texte, Freisetzungen nicht Vertreter, Fach und Raum.
    /// </summary>
    private bool Bearbeitbar(Vertretung v, string spalte)
    {
        if (v.Id == 0 || v.Fixiert) return false;
        // aus einer Buchung in UntPlanWeb: Änderungen nur im Web
        if (StundenplanAenderungen.AusWebGeschuetzt(v)) return false;
        if (v.Art == VertretungsArt.Veranstaltung && spalte != "Vertreter" && spalte != "Text") return false;
        if (_vaSammel.Contains(v.Id) && spalte is not ("Text" or "Text2" or "Kz")) return false;
        return !(v.Art == VertretungsArt.Freisetzung && spalte is "Vertreter" or "NFach" or "NRaum");
    }

    /// <summary>Auswahlzelle durch eine Textzelle ersetzen; ist sie die aktuelle, bleibt sie es.</summary>
    private void ZelleErsetzen(DataGridViewRow zeile, int spalte, DataGridViewCell neu)
    {
        var aktuell = zeile.Index >= 0 && _g.CurrentCell is { } c && c.RowIndex == zeile.Index && c.ColumnIndex == spalte;
        zeile.Cells[spalte] = neu;
        if (aktuell && _g.Columns[spalte].Visible) _g.CurrentCell = zeile.Cells[spalte];
    }

    /// <summary>Zeilen einer Veranstaltung je Tag zu einer Zeile zusammenfassen (Stunde „1-8“, Vertreter „Cer,New,?“).</summary>
    private List<Vertretung> Zusammenfassen(List<Vertretung> liste)
    {
        var res = new List<Vertretung>();
        var sammeln = _vaSammeln.Checked;
        foreach (var g in liste.GroupBy(v => v.Art == VertretungsArt.Veranstaltung && v.VeranstaltungId is int va ? $"VA{va}/{v.Datum}"
                     : sammeln && Veranstaltungsfolge(v) ? $"VE{v.VeranstaltungId}/{v.Datum}/{v.Art}/{v.Text}"
                     // Kopplung wie im Vorbild: eine Zeile mit allen Klassen („HP12A, HP13A“) – Kopplungszeilen bzw. parallele Unterrichte
                     // derselben Lehrkraft mit gleichem Fach und Raum und gleicher Vertretung; Raumvertretung: wer gemeinsam aus einem Raum umzieht.
                     // Gerade bearbeitete bzw. gefilterte Zeilen bleiben zusammen, Bearbeitungen gelten für alle Zeilen der Gruppe.
                     : Vertretungen.KopplungsSchluessel(v) ?? $"#{v.Id}"))
        {
            var zeilen = g.OrderBy(v => v.Stunde).ThenBy(v => v.Id).ToList();
            // Entfälle/Freisetzungen einer Veranstaltung: erst ab einigen Zeilen zusammenfassen, sonst wie bisher einzeln
            if (g.Key.StartsWith("VE", StringComparison.Ordinal) && zeilen.Count < VaSammelAb)
            {
                res.AddRange(zeilen);
                continue;
            }
            res.Add(zeilen[0]);
            if (zeilen.Count > 1 || zeilen[0].Art == VertretungsArt.Veranstaltung) _gruppen[zeilen[0].Id] = zeilen;
            if (g.Key.StartsWith("VE", StringComparison.Ordinal)) _vaSammel.Add(zeilen[0].Id);
        }
        return res;
    }

    /// <summary>
    /// Entfall bzw. Freisetzung, die eine Veranstaltung auslöst (Unterricht findet als Veranstaltung statt, Klasse nimmt teil) – wird bei
    /// vielen Stunden je Tag zusammengefasst (gleicher Text). Fixierte, verlegte bzw. gerade bearbeitete Zeilen bleiben einzeln.
    /// </summary>
    private bool Veranstaltungsfolge(Vertretung v) =>
        v.VeranstaltungId.HasValue && v.Quelle == VertretungsQuelle.Veranstaltung && v.Art is VertretungsArt.Entfall or VertretungsArt.Freisetzung
        && !v.Fixiert && v.NachDatum is null && !_behalten.Ids.Contains(v.Id);

    /// <summary>Anzeige einer zusammengefassten Zeile: Klassen und Lehrkräfte als „Alle …“ bzw. Liste, Fach/Raum nur, wenn überall gleich.</summary>
    private void SammelWerte(object?[] werte, Vertretung v, List<Vertretung> gruppe)
    {
        var va = D.Veranstaltungen.FirstOrDefault(x => x.Id == v.VeranstaltungId);
        void Setzen(string spalte, object? wert)
        {
            var i = _g.Columns[spalte]?.Index ?? -1;
            if (i >= 0 && i < werte.Length) werte[i] = wert;
        }
        string Liste(ElementTyp typ, IEnumerable<int> ids) => VeranstaltungsAuswahl.Kurztext(D, typ, ids.Distinct().ToList(), va?.Von, va?.Bis, ", ");
        string Gleich(Func<Vertretung, int?> wert, ElementTyp typ) => gruppe.Select(wert).Distinct().ToList() is { Count: 1 } l && l[0] is int id ? Ix.K(typ, id) : "";
        var klassen = Liste(ElementTyp.Klasse, gruppe.SelectMany(x => x.KlassenIds));
        var lehrer = Liste(ElementTyp.Lehrer, gruppe.Where(x => x.LehrerId.HasValue).Select(x => x.LehrerId!.Value));
        Setzen("Art", $"{ArtAnzeige(D, v.Art)} ({gruppe.Count})");
        Setzen("AKlassen", klassen);
        Setzen("Klassen", v.Art == VertretungsArt.Freisetzung && klassen.Length > 0 ? $"({klassen})" : klassen);
        Setzen("Lehrer", lehrer);
        // Veranstaltung ohne Lehrkraft (z. B. Klassenausflug): kein „---“ beim Vertreter
        Setzen("Vertreter", v.Art == VertretungsArt.Freisetzung ? lehrer : VeranstaltungsLogik.OhneLehrer(D, v) ? "" : "---");
        Setzen("Fach", Gleich(x => x.FachId, ElementTyp.Fach));
        Setzen("Raum", Gleich(x => x.RaumId, ElementTyp.Raum));
        Setzen("UText", "");
        Setzen("UZText", "");
        if (va != null && string.IsNullOrWhiteSpace(v.Text)) Setzen("Text", va.Text);
    }

    /// <summary>Arten, bei denen Unterricht an eine andere Position kommt (geänderte Felder magenta wie im Vorbild).</summary>
    private static bool IstVerlegung(Vertretung v) => v.Art is VertretungsArt.Tausch or VertretungsArt.Verlegung or VertretungsArt.Verlegt;

    /// <summary>
    /// Wie Vorbild: an einer Position, von der Unterricht weg- und auf die anderer Unterricht hinverlegt wurde (Stundentausch),
    /// steht nur eine Zeile „Tausch“ bzw. „Verlegung“ – in Klammern der bisherige, daneben der neue Unterricht,
    /// „Vertr. von“ und „(Le.) nach“ in derselben Zeile. Bearbeitet wird die ankommende Stunde.
    /// </summary>
    private List<Vertretung> TauschZusammenfassen(List<Vertretung> liste)
    {
        // Vorziehung (Handbuch Kap. 3.5): auch die gefüllte offene Stunde der Absenz steht mit der vorgezogenen Stunde in einer Zeile „Verlegung“
        var paare = Vertretungen.ZusammengefassteZeilen(liste, q => _behalten.Ids.Contains(q.Id));
        if (paare.Count == 0) return liste;
        foreach (var (z, q) in paare) _weg[z] = q;
        var versteckt = paare.Values.Select(q => q.Id).ToHashSet();
        return liste.Where(v => !versteckt.Contains(v.Id)).ToList();
    }

    /// <summary>Regulär stattfindender Unterricht (Art „Unterricht“, nur Anzeige).</summary>
    private IEnumerable<Vertretung> Unterrichtszeilen()
    {
        foreach (var t in Kalender.Tage(Von, Bis).Where(t => Kalender.IstUnterrichtstag(D, t)))
            foreach (var e in Plan(t).Eintraege.Where(e => e.Status == TagesStatus.Regulaer && e.Regel != null))
            {
                var v = new Vertretung
                {
                    Id = 0, Datum = t, Stunde = e.Stunde, Art = VertretungsArt.Unterricht, UnterrichtId = e.Regel!.Unterricht.Id, ZeilenIndex = e.Regel.ZeilenIndex,
                    LehrerId = e.Regel.LehrerId, VertreterId = e.Regel.LehrerId, FachId = e.FachId, KlassenIds = e.KlassenIds.ToList(), RaumId = e.Regel.RaumId,
                    Schuelergruppe = VeranstaltungsLogik.Schuelergruppe(e.Regel),
                };
                if (Passt(v)) yield return v;
            }
    }

    private string Anzeige(ElementTyp typ, int? id, string spalte)
    {
        if (id is not int i) return "";
        if (!Langname(spalte)) return Ix.K(typ, i);
        var e = Ix.Element(typ, i);
        return e is Lehrer l ? l.VollerName : e is null ? "?" : string.IsNullOrEmpty(e.Langname) ? e.Kurzname : e.Langname;
    }

    /// <summary>
    /// Klassen wie in der Vorlage mit Komma und Leerzeichen getrennt („09A, 09B, 09C, 09D“); passt die Kopplung nicht in die Spalte,
    /// bricht die Zelle an den Leerzeichen um („09A, 09B,“ / „09C, 09D“) und die Zeile wird höher.
    /// </summary>
    private string Klassen(IEnumerable<int> ids, string spalte) => string.Join(", ", ids.Select(k => Anzeige(ElementTyp.Klasse, k, spalte)));

    private object?[] Werte(Vertretung v)
    {
        var tag = Planungsdienst.TageKurz[((int)v.Datum.DayOfWeek + 6) % 7];
        var gruppe = _gruppen.TryGetValue(v.Id, out var gr) ? gr : null;
        var va = v.Art == VertretungsArt.Veranstaltung && v.VeranstaltungId is int vaId ? D.Veranstaltungen.FirstOrDefault(x => x.Id == vaId) : null;
        // Entfall bzw. Freisetzung wegen einer Veranstaltung ohne Lehrkraft: Vertreter, Raum und Fach leer statt „---“
        var ohneStriche = v.IstEntfall && VeranstaltungsLogik.OhneLehrer(D, v);
        var vertreter = va != null ? VeranstaltungsLogik.LehrerText(D, va, v.Datum)
            : v.Art is VertretungsArt.VertretungOhneLehrer or VertretungsArt.EigenverantwortlichesArbeiten ? "+++"
            : v.Art == VertretungsArt.Freisetzung ? Anzeige(ElementTyp.Lehrer, v.LehrerId, "Vertreter")
            : ohneStriche ? ""
            : v.IstEntfall || v.Art == VertretungsArt.Vormerkung ? "---" : v.VertreterId is int l ? Anzeige(ElementTyp.Lehrer, l, "Vertreter") : v.Offen ? "???" : "";
        var raumNeu = ohneStriche ? "" : v.IstEntfall ? "---" : v.RaumOffen ? "???" : v.Art == VertretungsArt.Pausenaufsicht ? Ix.K(ElementTyp.Gang, v.GangId)
            : string.Join(",", new[] { v.VertretungsraumId ?? v.RaumId }.Concat(v.ZusatzraumIds.Cast<int?>()).Where(x => x.HasValue).Select(x => Anzeige(ElementTyp.Raum, x, "NRaum")));
        static string Pos(DateOnly? d, int? s) => Vertretungsanzeige.Position(d, s);
        var stunde = gruppe is { Count: > 1 } && gruppe.Min(x => x.Stunde) != gruppe.Max(x => x.Stunde)
            ? $"{gruppe.Min(x => x.Stunde)}-{gruppe.Max(x => x.Stunde)}" : Vertretungsplan.StundeText(v);
        var u = v.UnterrichtId is int uid ? Plan(v.Datum).Unterrichte.GetValueOrDefault(uid) : null;
        // „*“ vor dem Lehrer: Teil einer Kopplung
        var lehrer = va != null ? VeranstaltungsLogik.LehrerText(D, va, v.Datum, ", ")
            : (u is { Zeilen.Count: > 1 } && v.LehrerId.HasValue ? "*" : "") + Anzeige(ElementTyp.Lehrer, v.LehrerId, "Lehrer");
        // zusammengefasste Kopplungszeilen: Klassen aller Zeilen
        var kopplung = gruppe is { Count: > 1 } && !_vaSammel.Contains(v.Id) && v.Art != VertretungsArt.Veranstaltung ? gruppe : null;
        var neueKlassen = Klassen(kopplung != null ? kopplung.SelectMany(x => x.NeueKlassenIds).Distinct().ToList() : v.NeueKlassenIds, "Klassen");
        // Tausch: bisheriger Unterricht dieser Position in den Klammerspalten
        var weg = _weg.GetValueOrDefault(v.Id);
        if (weg != null) lehrer = (Plan(weg.Datum).Unterrichte.GetValueOrDefault(weg.UnterrichtId ?? -1) is { Zeilen.Count: > 1 } && weg.LehrerId.HasValue ? "*" : "") + Anzeige(ElementTyp.Lehrer, weg.LehrerId, "Lehrer");
        var neuesFach = ohneStriche ? "" : v.IstEntfall ? "---" : Anzeige(ElementTyp.Fach, v.VertretungsfachId ?? (IstVerlegung(v) ? v.FachId : null), "NFach");
        if (v.Art == VertretungsArt.Freisetzung && neueKlassen.Length > 0) neueKlassen = $"({neueKlassen})";
        var zeit = D.Zeitraster.Zeiten.FirstOrDefault(z => z.Nr == (gruppe?.Min(x => x.Stunde) ?? v.Stunde)) is { } z1 && D.Zeitraster.Zeiten.FirstOrDefault(z => z.Nr == (gruppe?.Max(x => x.Stunde) ?? v.Stunde)) is { } z2
            ? $"{z1.Beginn:HH\\:mm}-{z2.Ende:HH\\:mm}" : "";
        // Spalte „Zählen“ (Handbuch: Tipp Spalte „Zählen“): pos. / neg. / nicht gezählt laut Einstellungen zum Vertretungszähler
        var zaehler = Zaehlung.Kennzeichen(D, v);
        var abteilung = v.NeueKlassenIds.Select(k => Ix.Klassen.GetValueOrDefault(k)?.AbteilungId).FirstOrDefault(x => x.HasValue);
        var benachrichtigen = v.VertreterId is int vt && v.Datum == DateOnly.FromDateTime(DateTime.Today) &&
                              !Plan(v.Datum).VonLehrer(vt).Any(e => e.Stunde < v.Stunde && e.Vertretung != v) ? "X" : "";
        var werte = new object?[]
        {
            v.Id == 0 ? "" : v.Id, ArtAnzeige(D, v.Art), $"{v.Datum:dd.MM.}", tag, stunde, zeit,
            // „Fach“ bleibt wie im Vorbild leer, solange kein Vertretungsfach eingetragen ist (der Druck setzt dann das ursprüngliche Fach ein)
            Anzeige(ElementTyp.Fach, (weg ?? v).FachId, "Fach"), neuesFach,
            lehrer, vertreter, Klassen(weg is null && kopplung != null ? kopplung.SelectMany(x => x.KlassenIds).Distinct().ToList() : (weg ?? v).KlassenIds, "AKlassen"), neueKlassen,
            // Zielstunde einer Verlegung: der Raum der verdrängten (regulären) Stunde am Ziel, ohne solche der Raum am Ursprung – anderer Raum = Raumänderung
            v.Art == VertretungsArt.Pausenaufsicht ? Ix.K(ElementTyp.Gang, v.GangId) : Anzeige(ElementTyp.Raum, weg?.RaumId ?? Vertretungsplan.SollRaum(D, v), "Raum"), raumNeu,
            // „(Le.) nach“ wie im Vorbild: Ziel der wegverlegten Stunde, bei einem reinen Entfall „Entfall“
            Vertretungsanzeige.Von(v), weg != null ? Pos(weg.NachDatum, weg.NachStunde) : ohneStriche ? "" : Vertretungsanzeige.Nach(v), v.Text is Vertretungen.OhneLehrerText or "Vertr. o. Lehrkraft" ? "" : v.Text, v.Statistik,
            // Schülergruppe: eingetragene der Vertretung, sonst die des ursprünglichen Unterrichts (dann kursiv grau, siehe Formatieren)
            v.Schuelergruppe.Length > 0 ? v.Schuelergruppe : u != null ? Schuelergruppen.VonZeile(u, v.ZeilenIndex) : "",
            Langname("Grund") && D.Abwesenheitsgruende.FirstOrDefault(x => x.Id == v.GrundId) is { } gl ? gl.Langname : v.Grund,
            u?.Text ?? "", u != null && v.ZeilenIndex < u.Zeilen.Count ? u.Zeilen[v.ZeilenIndex].Zeilentext : "", v.Beschreibung,
            v.IstEntfall ? "X" : "", v.Mitbetreuung ? "X" : "", v.Kopplung > 0 ? v.Kopplung.ToString() : "", Vertretungen.IstNeu(v, Doc.Sitzungsbeginn) ? "Neu" : "",
            v.Fixiert ? "X" : "", v.NichtDrucken ? "N" : "", v.Text2, benachrichtigen, zaehler, "", v.Wert?.ToString("0.##") ?? "",
            Anzeige(ElementTyp.Abteilung, abteilung, "Abt"), v.Benutzer, v.Mehrarbeit ? "x" : "",
        };
        // Werte stehen oben in fester Folge (WerteFolge); die Spaltenliste darf anders sortiert sein (Felder der Ansicht wie im Handbuch)
        werte = WerteZuSpalten.Select(i => werte[i]).ToArray();
        if (gruppe != null && _vaSammel.Contains(v.Id)) SammelWerte(werte, v, gruppe);
        return werte;
    }

    /// <summary>Reihenfolge der Werte in <see cref="Werte"/> (unabhängig von der Reihenfolge der Spaltenliste).</summary>
    private static readonly string[] WerteFolge =
    {
        "Nr", "Art", "Datum", "Tag", "Std", "Zeit", "Fach", "NFach", "Lehrer", "Vertreter", "AKlassen", "Klassen", "Raum", "NRaum", "Von", "Nach",
        "Text", "Kz", "SG", "Grund", "UText", "UZText", "Beschr", "Entf", "Mitb", "Kopp", "Neu", "Fix", "ND", "Text2", "Ben", "Zaehler", "Unterschrift",
        "Wert", "Abt", "Benutzer", "Mehr",
    };
    private static readonly int[] WerteZuSpalten = Spalten.Select(x => Array.IndexOf(WerteFolge, x.Name)).ToArray();

    /// <summary>Schriftfarbe von Vertreter, Klasse(n) und Raum einer Betreuung (wie in der Vorlage grün).</summary>
    internal static readonly Color BetreuungSchrift = Color.FromArgb(0, 140, 40);

    /// <summary>Hintergrund des Vertreterfeldes einer Pausenaufsicht (wie im Vorbild türkis).</summary>
    private static readonly Color PausenFarbe = Color.FromArgb(160, 236, 246);

    /// <summary>„Zu zählende farbig“: positiv gezählt (grün) bzw. negativ gezählt (rot).</summary>
    private static readonly Color ZaehltPositiv = Color.FromArgb(150, 230, 150);
    private static readonly Color ZaehltNegativ = Color.FromArgb(255, 150, 150);

    /// <summary>
    /// Einstellung „Zu zählende farbig“ (Handbuch Kap. 14.2): gilt, bis das Vertretungsfenster geschlossen wird – wie im Vorbild wird sie
    /// durch Schließen und erneutes Öffnen des Fensters wieder deaktiviert.
    /// </summary>
    private bool _zaehlendeFarbig;
    /// <summary>„Ansicht fixieren“: die Liste folgt nicht der Auswahl bzw. dem Datum anderer Fenster.</summary>
    private bool _ansichtFixiert;
    /// <summary>Filter der Symbolleiste: nur Zeilen, die diesen Text enthalten (leer = alle).</summary>
    private string _filterText = "";

    private void FilterSetzen()
    {
        var text = Ui.Eingabe("Nur Vertretungen anzeigen, die Folgendes enthalten (leer = alle):", "Filter", _filterText);
        if (text is null) return;
        _filterText = text.Trim();
        _behalten.Leeren();
        Neuaufbau();
    }

    private bool FilterPasst(Vertretung v) => _filterText.Length == 0 ||
        Werte(v).Any(w => (w?.ToString() ?? "").Contains(_filterText, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>
    /// Bezeichnung der Vertretungsart in Anzeige und Druck des Vertretungsfensters (Handbuch Kap. 7.2: „Vtr. ohne Lehrer“). Die gemeinsamen
    /// Texte für Aushang, Web und Mobil (<see cref="Vertretungsplan.ArtText(Schuldatei, VertretungsArt)"/>) bleiben unverändert; eine eigene
    /// Bezeichnung aus „Farben und Bezeichnungen“ gilt auch hier.
    /// </summary>
    internal static string ArtAnzeige(Schuldatei d, VertretungsArt a) =>
        a == VertretungsArt.VertretungOhneLehrer && !(d.Vertretungseinstellungen.Bezeichnungen.TryGetValue(a.ToString(), out var t) && !string.IsNullOrWhiteSpace(t))
            ? "Vtr. ohne Lehrer"
            : Vertretungsplan.ArtText(d, a);

    private Font? _kursiv;

    /// <summary>Stammt die angezeigte Schülergruppe aus dem ursprünglichen Unterricht (Kopplungszeile vor Unterricht)?</summary>
    private bool SchuelergruppeAusUnterricht(Vertretung v, string gruppe) =>
        v.UnterrichtId is int uid && Plan(v.Datum).Unterrichte.GetValueOrDefault(uid) is { } u
        && string.Equals(Schuelergruppen.VonZeile(u, v.ZeilenIndex), gruppe, StringComparison.Ordinal);

    /// <summary>Geänderte Felder bei Tausch/Verlegung (Vorbild: magenta, in der markierten Zeile lila).</summary>
    internal static readonly Color VerlegungsFarbe = Color.FromArgb(255, 128, 255);
    internal static readonly Color VerlegungsFarbeMarkiert = Color.FromArgb(212, 166, 223);

    /// <summary>
    /// Darstellung wie im Vorbild: alle Werte in schwarzer Schrift; offene Felder „???“ rot (nicht fett), „---“ (Entfall) schwarz,
    /// Art in der Farbe der Vertretungsart, Pausenaufsicht türkis, Kollision gelb mit rotem Rahmen und roter Vtr-Nr.
    /// </summary>
    private void Formatieren(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.CellStyle is null || _g.Rows[e.RowIndex].Tag is not Vertretung v) return;
        var name = _g.Columns[e.ColumnIndex].Name;
        e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Color.Black;
        // Klassen einer Kopplung („09A, 09B, 09C, 09D“) brechen wie in der Vorlage an den Leerzeichen um (WrapMode der Spalten)
        // Farbe der Vertretungsart (Einstellungen › Farben und Bezeichnungen) in der Spalte „Art“: wie in den Handbuch-Bildern ist die
        // Bildschirmliste ohne eigene Einstellung schwarz auf weiß – nur selbst gewählte Vorder- bzw. Hintergrundfarben wirken hier
        if (name == "Art")
        {
            var ve = D.Vertretungseinstellungen;
            var schl = v.Art.ToString();
            if (ve.Vordergrundfarben.ContainsKey(schl)) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Ui.Farbe(VertretungsartFarben.Vordergrund(ve, schl), Color.Black);
            if (ve.Farben.ContainsKey(schl) && VertretungsartFarben.Hintergrund(ve, schl) is int hg) e.CellStyle.BackColor = Ui.Farbe(hg, Color.White);
        }
        if (name == "Vertreter" && v.Art == VertretungsArt.Pausenaufsicht) e.CellStyle.BackColor = PausenFarbe;
        // Schülergruppe wie im Vorbild: aus dem ursprünglichen Unterricht übernommen kursiv grau, von Hand eingesetzt schwarz
        if (name == "SG" && e.Value is string sg && sg.Length > 0 && SchuelergruppeAusUnterricht(v, sg))
        {
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Color.Gray;
            e.CellStyle.Font = _kursiv ??= new Font(_g.Font, FontStyle.Italic);
        }
        // Betreuung wie in der Vorlage: Vertreter, Klasse(n) und Raum in grüner Schrift
        if (v.Art == VertretungsArt.Betreuung && name is "Vertreter" or "Klassen" or "NRaum") e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = BetreuungSchrift;
        // (Fach) und Fach in der Farbe des Faches (Stammdaten), z. B. WP2IF rosa wie in der Vorlage
        if (name is "Fach" or "NFach" && e.Value is string fk && fk.Length > 0 && fk != "---" && D.Faecher.FirstOrDefault(x => x.Kurzname == fk || x.Langname == fk) is { Hintergrund: not 0 } fachFarbe)
        {
            e.CellStyle.BackColor = Ui.Farbe(fachFarbe.Hintergrund, Color.White);
            if (fachFarbe.Vordergrund != 0) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Ui.Farbe(fachFarbe.Vordergrund, Color.Black);
        }
        // „Zu zählende farbig“ (Handbuch Kap. 14.2, Tipp Spalte „Zählen“): positiv gezählt grün (Vertreter), negativ rot (entfallende Lehrkraft)
        if (_zaehlendeFarbig && v.Id != 0 && name is "Vertreter" or "Lehrer" or "Zaehler" && _g.Columns.Contains("Zaehler") &&
            _g.Rows[e.RowIndex].Cells["Zaehler"].Value is string zk && zk.Length > 0)
        {
            var positiv = zk.StartsWith('+');
            if (name == "Zaehler" || (name == "Vertreter") == positiv) e.CellStyle.BackColor = positiv ? ZaehltPositiv : ZaehltNegativ;
        }
        // offene Vertretung: rotes "???" beim Vertreter bzw. Raum – auch in markierten Zeilen
        var offen = (v.Offen && name == "Vertreter") || (v.RaumOffen && name == "NRaum") ||
                    (name == "Vertreter" && v.Art == VertretungsArt.Veranstaltung && _gruppen.TryGetValue(v.Id, out var vg) && vg.Any(x => x.VeranstaltungOffen));
        if (offen) e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Color.Red;
        if (Kollision(v) is { } k)
        {
            // Kollision: Feld gelb hinterlegt und rot umrandet (siehe KollisionZeichnen), Vertretungsnummer rot
            var (kl, kr) = KollisionsFelder(v);
            if ((name == "Vertreter" && kl) || (name == "NRaum" && kr)) e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = Color.FromArgb(255, 245, 0);
            if (name == "Nr") e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Color.Red;
            Hinweis(_g.Rows[e.RowIndex].Cells[e.ColumnIndex], "Kollision: " + k);
        }
        else if (name is "Nr" or "Vertreter" or "NRaum") Hinweis(_g.Rows[e.RowIndex].Cells[e.ColumnIndex], "");
        if (name is "Fix" or "ND" or "Entf" or "Mitb" or "Neu" or "Ben") e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        if (name is "UText" or "UZText") e.CellStyle.BackColor = Color.FromArgb(225, 225, 225);
        // Tausch/Verlegung wie im Vorbild: geänderte Felder magenta, in der markierten Zeile lila
        if (IstVerlegung(v) && name is "Klassen" or "Vertreter" or "NRaum" or "NFach" or "Text" && e.CellStyle.BackColor != Color.FromArgb(255, 245, 0))
        {
            e.CellStyle.BackColor = VerlegungsFarbe;
            e.CellStyle.SelectionBackColor = VerlegungsFarbeMarkiert;
        }
        if (v.Id == 0 && name is not "Art") e.CellStyle.BackColor = Color.FromArgb(242, 242, 242);
        // in dieser Zeile gesperrtes Feld einer bearbeitbaren Spalte: dunkler wie die nicht bearbeitbaren Spalten (auch über der
        // hellen Spaltenfarbe im Stundenplanmodus)
        else if (!_g.Columns[e.ColumnIndex].ReadOnly && _g.Rows[e.RowIndex].Cells[e.ColumnIndex].ReadOnly &&
                 (e.CellStyle.BackColor == _g.Columns[e.ColumnIndex].DefaultCellStyle.BackColor || e.CellStyle.BackColor.IsEmpty || e.CellStyle.BackColor == _g.DefaultCellStyle.BackColor))
            e.CellStyle.BackColor = Ui.ZelleGesperrt;
    }

    private static void Hinweis(DataGridViewCell zelle, string text)
    {
        if (zelle.ToolTipText != text) zelle.ToolTipText = text;
    }

    /// <summary>Kollidierende Felder rot umranden.</summary>
    private void KollisionZeichnen(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null || _g.Rows[e.RowIndex].Tag is not Vertretung v) return;
        var name = _g.Columns[e.ColumnIndex].Name;
        if (name is not ("Vertreter" or "NRaum") || Kollision(v) is null) return;
        var (kl, kr) = KollisionsFelder(v);
        if ((name == "Vertreter" && !kl) || (name == "NRaum" && !kr)) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All);
        using var p = new Pen(Color.Red, 2);
        var r = e.CellBounds;
        e.Graphics.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
        e.Handled = true;
    }

    /// <summary>
    /// Auswahlliste "Vertreter" wie im Vorbild (Kap. 3.4): Lehrersymbol, Kurzname und Langname (Nachname); Lehrkräfte mit Unterricht
    /// bzw. abwesende rot hinterlegt (Einstellung „Lehrer mit Unterricht im Auswahlmenü hervorheben“), Bereitschaft/freigesetzt grün;
    /// am Ende „Ohne Lehrkraft“ (+++). Der Grund der Belegung steht im Tooltip der Zeile bzw. im Vertretungsvorschlag.
    /// </summary>
    private Steuerelemente.ListenStil? VertreterStil(DataGridViewCell zelle, string text)
    {
        if (zelle.OwningColumn.Name == "NRaum") return RaumStil(zelle, text);
        if (zelle.OwningColumn.Name != "Vertreter") return D.Faecher.FirstOrDefault(f => f.Kurzname == text) is { } fa ? new(Color.White, Color.Black, fa.Langname) : null;
        if (zelle.OwningRow.Tag is not Vertretung v) return null;
        var l = D.Lehrer.FirstOrDefault(x => x.Kurzname == text);
        if (l is null) return text switch { "+++" => new(Color.White, Color.Black, "Ohne Lehrkraft"), "---" => new(Color.White, Color.Black, "Entfall"), _ => null };
        var symbol = Symbole.Get("unterricht", 16);
        var name = l.Langname.Length > 0 ? l.Langname : l.VollerName;
        var tp = Plan(v.Datum);
        if (AppZustand.Einstellungen.VertreterMitUnterrichtHervorheben && Vertretungen.LehrerBelegt(D, tp, l.Id, v.Stunde, v) is not null) return new(Color.FromArgb(255, 0, 0), Color.Black, name, symbol);
        if (Vertretungen.HatBereitschaft(D, tp, l.Id, v.Stunde) || Vertretungen.IstFreigesetzt(D, tp, l.Id, v.Stunde)) return new(Color.FromArgb(200, 240, 200), Color.Black, name, symbol);
        return new(Color.White, Color.Black, name, symbol);
    }

    /// <summary>Auswahlliste "Raum": belegte bzw. gesperrte Räume rot, freie grün, Langname als Zusatz.</summary>
    private Steuerelemente.ListenStil? RaumStil(DataGridViewCell zelle, string text)
    {
        if (zelle.OwningRow.Tag is not Vertretung v) return null;
        var r = D.Raeume.FirstOrDefault(x => x.Kurzname == text);
        if (r is null) return null;
        var name = r.Langname.Length > 0 && r.Langname != r.Kurzname ? r.Langname : "";
        // mehrere markierte Stunden: jede Stunde einzeln; teilweise belegte Räume orange mit Anzahl der belegten Stunden
        var zeilen = zelle.OwningRow.Selected ? Aktuelle().Where(x => x.Id != 0 && x.Art != VertretungsArt.Pausenaufsicht).GroupBy(x => (x.Datum, x.Stunde)).ToList() : null;
        if (zeilen is { Count: > 1 })
        {
            var nichtFrei = zeilen.Count(g => Absenzen.RaumGesperrt(D, r.Id, g.Key.Datum, g.Key.Stunde) ||
                Plan(g.Key.Datum).Stunde(g.Key.Stunde).Any(x => x.Findetstatt && x.RaumIds.Contains(r.Id) && (x.Vertretung is null || !g.Contains(x.Vertretung))
                                                              && !g.Any(z => z.UnterrichtId is int u && x.Unterricht?.Id == u)));
            if (nichtFrei > 0 && nichtFrei < zeilen.Count)
                return new(Color.FromArgb(255, 225, 170), Color.Black, (name + $" (in {nichtFrei} von {zeilen.Count} Stunden belegt)").Trim());
            if (nichtFrei == 0) return new(Color.FromArgb(200, 240, 200), Color.Black, name);
        }
        var gesperrt = Absenzen.RaumGesperrt(D, r.Id, v.Datum, v.Stunde);
        var belegt = Plan(v.Datum).Stunde(v.Stunde).Any(x => x.Findetstatt && x.RaumIds.Contains(r.Id) && x.Vertretung != v);
        return gesperrt ? new(Color.FromArgb(225, 40, 40), Color.White, (name + " (gesperrt)").Trim())
            : belegt ? new(Color.FromArgb(255, 205, 205), Color.Black, (name + " (belegt)").Trim())
            : new(Color.FromArgb(200, 240, 200), Color.Black, name);
    }

    private void EditorZeigen(object? sender, DataGridViewEditingControlShowingEventArgs e)
    {
        if (e.Control is not TextBox t) return;
        var name = _g.CurrentCell?.OwningColumn.Name;
        var typ = name switch { "Vertreter" => ElementTyp.Lehrer, "NFach" => ElementTyp.Fach, "NRaum" => ElementTyp.Raum, _ => (ElementTyp?)null };
        if (typ is null)
        {
            t.AutoCompleteMode = AutoCompleteMode.None;
            return;
        }
        var quelle = new AutoCompleteStringCollection();
        quelle.AddRange(D.AlleElemente(typ.Value).Where(x => !x.Ignorieren).Select(x => x.Kurzname).ToArray());
        if (typ == ElementTyp.Lehrer) quelle.AddRange(new[] { "+++", "---" });
        t.AutoCompleteCustomSource = quelle;
        t.AutoCompleteSource = AutoCompleteSource.CustomSource;
        t.AutoCompleteMode = AutoCompleteMode.Append;
    }

    /// <summary>"+" und "-" ohne Bearbeitungsmodus wirken auf alle markierten Zeilen.</summary>
    private void TastenDruck(object? sender, KeyPressEventArgs e)
    {
        // nur im Feld Vertreter bzw. in nicht editierbaren Feldern – in Text, Raum, Fach … beginnt „+“/„-“ die Eingabe
        if (_g.IsCurrentCellInEditMode || _g.CurrentCell is not { } c || (c.OwningColumn.Name != "Vertreter" && !c.OwningColumn.ReadOnly)) return;
        if (e.KeyChar == '+') { OhneLehrkraft(); e.Handled = true; }
        else if (e.KeyChar == '-') { Entfall(); e.Handled = true; }
    }

    /// <summary>
    /// Taste Entf (ohne Bearbeitung): im Feld Vertreter bzw. in nicht editierbaren Feldern wird die Vertretung wieder offen
    /// (wie im Vorbild), in einem editierbaren Feld (Text, Raum, Fach …) wird dessen Inhalt gelöscht.
    /// </summary>
    private void Entfernen()
    {
        if (_g.CurrentCell is not { } c || c.RowIndex < 0 || _g.Rows[c.RowIndex].Tag is not Vertretung v) return;
        var spalte = c.OwningColumn.Name;
        if (spalte == "Vertreter" || c.OwningColumn.ReadOnly) { Zuruecksetzen(); return; }
        if ((c.Value?.ToString() ?? "").Length == 0) return;
        if (v.Id == 0 || v.Fixiert) return;
        Uebernehmen(v, spalte, "", ZielIds(c.RowIndex));
    }

    /// <summary>Markierte Vertretungen (zusammengefasste Veranstaltungszeilen mit allen Stunden, ohne reine Unterrichtszeilen).</summary>
    private List<Vertretung> Aktuelle()
    {
        var liste = _g.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag).OfType<Vertretung>().ToList();
        if (liste.Count == 0 && _g.CurrentRow?.Tag is Vertretung v) liste.Add(v);
        return Erweitern(liste);
    }

    /// <summary>Vertretungen um die Stunden einer zusammengefassten Veranstaltung erweitern (jede andere Zeile wird einzeln bearbeitet).</summary>
    private List<Vertretung> Erweitern(IEnumerable<Vertretung> liste) =>
        liste.Where(x => x.Id != 0).SelectMany(x => _gruppen.TryGetValue(x.Id, out var g) ? g : new List<Vertretung> { x })
            .DistinctBy(x => x.Id).OrderBy(x => x.Datum).ThenBy(x => x.Stunde).ToList();

    /// <summary>
    /// Markierte Vertretungen ohne Zeilen einer Veranstaltung, ohne fixierte Zeilen und ohne Vertretungen aus UntPlanWeb (für Entfall, +,
    /// Vertreter …). Für Vertretungen aus UntPlanWeb erscheint ein Hinweis.
    /// </summary>
    private List<Vertretung> Bearbeitbare(IReadOnlyCollection<int>? ids = null)
    {
        var alle = ids is null ? Aktuelle() : D.Vertretungen.Where(v => ids.Contains(v.Id)).OrderBy(x => x.Datum).ThenBy(x => x.Stunde).ToList();
        var fix = alle.Count(v => v.Fixiert);
        if (fix > 0) _status.Text = $"{fix} fixierte Vertretung(en) wurden nicht geändert.";
        var liste = alle.Where(v => !v.Fixiert && v.Art != VertretungsArt.Veranstaltung).ToList();
        return OhneWeb(liste);
    }

    /// <summary>Vertretungen aus UntPlanWeb herausnehmen (am Desktop nicht änderbar) und dazu einen Hinweis zeigen.</summary>
    private List<Vertretung> OhneWeb(List<Vertretung> liste)
    {
        var web = liste.Where(StundenplanAenderungen.AusWebGeschuetzt).ToList();
        if (web.Count > 0) WebHinweis(web);
        return liste.Except(web).ToList();
    }

    /// <summary>Hinweis „Vertretung aus UntPlanWeb, Änderung nicht möglich …“ (je Vertretung eine Zeile, höchstens zehn).</summary>
    private void WebHinweis(IReadOnlyCollection<Vertretung> web) =>
        Ui.Info(string.Join("\n", web.Take(10).Select(v => StundenplanAenderungen.SchutzHinweis(D, v))) + (web.Count > 10 ? $"\n… und {web.Count - 10} weitere" : ""), "UntPlan - Hinweis", this);

    private void Gewaehlt()
    {
        var liste = Aktuelle();
        var aktiv = _g.CurrentRow?.Tag as Vertretung ?? liste.FirstOrDefault();
        if (!_nr.Focused) _nr.Anzeigen(aktiv?.Id);
        _laedt = true;
        AppZustand.VertretungWaehlen(aktiv, liste.Select(v => v.Id));
        _laedt = false;
    }

    private sealed record Eintrag(int? Id, string Text)
    {
        public override string ToString() => Text;
    }

    /// <summary>Elementauswahl passend zur Ansicht: Klassen bzw. Lehrer, zuerst „Alle“ (wie im Vorbild).</summary>
    private void ElementeFuellen()
    {
        var lehrer = LehrerSicht;
        var alt = (_element.SelectedItem as Eintrag)?.Id;
        _laedt = true;
        _element.Items.Clear();
        _element.Items.Add(new Eintrag(null, "Alle"));
        IEnumerable<Element> elemente = lehrer ? Stammdaten.Sortiert(D.Lehrer) : Stammdaten.Sortiert(D.Klassen);
        foreach (var e in elemente.Where(e => !e.Ignorieren)) _element.Items.Add(new Eintrag(e.Id, e.Kurzname));
        _element.SelectedItem = _element.Items.Cast<Eintrag>().FirstOrDefault(x => x.Id == alt) ?? _element.Items[0];
        _laedt = false;
    }

    /// <summary>Zur nächsten (bzw. vorherigen) offenen Vertretung springen, am Ende wieder von vorn.</summary>
    public bool NaechsteOffene(int richtung = 1)
    {
        var zeilen = _g.Rows.Cast<DataGridViewRow>().ToList();
        if (zeilen.Count == 0) return false;
        var start = _g.CurrentRow?.Index ?? -1;
        for (var i = 1; i <= zeilen.Count; i++)
        {
            var r = zeilen[((start + richtung * i) % zeilen.Count + zeilen.Count) % zeilen.Count];
            if (r.Tag is not Vertretung { OffenOderRaumOffen: true }) continue;
            _g.ClearSelection();
            r.Selected = true;
            _g.CurrentCell = r.Cells[Math.Max(0, _g.CurrentCell?.ColumnIndex ?? 0)];
            _auswahlTimer.Stop();
            Gewaehlt();
            return true;
        }
        return false;
    }

    private void Springen(int nr)
    {
        var v = D.Vertretungen.FirstOrDefault(x => x.Id == nr);
        if (v is null) { Ui.Info($"Die Vertretung Nr. {nr} gibt es nicht."); return; }
        if (v.Datum < Von || v.Datum > Bis)
        {
            _laedt = true;
            _zeitraum.DatumSetzen(v.Datum.ToDateTime(TimeOnly.MinValue));
            _laedt = false;
            ZeitraumGeaendert();
        }
        _offen.Checked = _kollisionen.Checked = false;
        _element.SelectedIndex = 0;
        foreach (DataGridViewRow r in _g.Rows)
            if (r.Tag is Vertretung x && x.Id == nr)
            {
                _g.ClearSelection();
                r.Selected = true;
                _g.CurrentCell = r.Cells[0];
            }
    }

    /// <summary>
    /// Zelle verlassen: geänderten Wert übernehmen. Die Übernahme läuft erst nach dem Zellwechsel – Rückfragen und Neuaufbau
    /// stören so den Wechsel in die nächste Zelle nicht (Fokus und Zeile bleiben). Unveränderte Zellen lösen keine Änderung aus.
    /// </summary>
    private void ZelleGeaendert(object? sender, DataGridViewCellEventArgs e)
    {
        var vorher = _wertVorher;
        _wertVorher = null;
        if (_laedt || e.RowIndex < 0 || e.RowIndex >= _g.Rows.Count || _g.Rows[e.RowIndex].Tag is not Vertretung v || v.Id == 0)
        {
            AufgeschobenNachholen();
            return;
        }
        var spalte = _g.Columns[e.ColumnIndex].Name;
        var wert = _g.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString()?.Trim() ?? "";
        if (vorher != null && wert == vorher)
        {
            AufgeschobenNachholen();
            return;
        }
        var ziel = ZielIds(e.RowIndex);
        NachZellwechsel(() =>
        {
            Uebernehmen(v, spalte, wert, ziel);
            AufgeschobenNachholen();
        });
    }

    /// <summary>Während der Eingabe aufgeschobenen Neuaufbau nachholen, sobald keine Zelle mehr bearbeitet wird.</summary>
    private void AufgeschobenNachholen()
    {
        if (_neuaufbauAusstehend) NachZellwechsel(() => { if (_neuaufbauAusstehend && !_g.IsCurrentCellInEditMode) Neuaufbau(); });
    }

    /// <summary>
    /// Ziel einer Eingabe: die bearbeitete Zeile (bei einer zusammengefassten Veranstaltung mit allen Stunden des Tages) bzw. –
    /// wenn sie markiert ist – alle markierten Zeilen (gleichzeitige Bearbeitung mehrerer markierter Stunden). Eine Doppelstunde
    /// wird nicht automatisch mitgeändert: jede Vertretungszeile wird einzeln bearbeitet.
    /// </summary>
    private List<int> ZielIds(int zeile)
    {
        if (zeile < 0 || zeile >= _g.Rows.Count || _g.Rows[zeile].Tag is not Vertretung v || v.Id == 0) return new();
        var liste = _g.Rows[zeile].Selected ? Aktuelle() : Erweitern(new[] { v });
        return liste.Select(x => x.Id).Append(v.Id).Distinct().ToList();
    }

    /// <summary>Eingabe in einer Spalte auf die Vertretung(en) anwenden.</summary>
    private void Uebernehmen(Vertretung v, string spalte, string wert, IReadOnlyList<int> ids)
    {
        if (IsDisposed) return;
        // nach Rückgängig o. Ä. ist das Objekt der Zeile nicht mehr das der Daten: aktuelle Fassung verwenden
        v = D.Vertretungen.FirstOrDefault(x => x.Id == v.Id) ?? v;
        var id = new[] { v.Id };
        switch (spalte)
        {
            case "Vertreter":
                if (v.Art == VertretungsArt.Veranstaltung) { VeranstaltungsVertreter(v, wert); return; }
                if (wert is "+" or "+++") { OhneLehrkraft(ids); return; }
                if (wert is "-" or "---") { Entfall(ids); return; }
                if (wert is "" or "???")
                {
                    var offen = Bearbeitbare(ids);
                    if (offen.Count == 0) { Neuaufbau(); return; }
                    Ausfuehren("Vertreter entfernt", offen.Select(x => x.Id).ToList(), (d, x) => Vertretungen.VertreterSetzen(d, x, null, false, AppZustand.Benutzer));
                    return;
                }
                var l = D.Lehrer.FirstOrDefault(x => x.Kurzname.Equals(wert, StringComparison.OrdinalIgnoreCase)) ?? D.Lehrer.FirstOrDefault(x => x.VollerName.Equals(wert, StringComparison.OrdinalIgnoreCase));
                if (l is null) { Ui.Info($"Der Lehrer '{wert}' ist nicht bekannt."); Neuaufbau(); return; }
                VertreterSetzen(l.Id, false, ids);
                return;
            case "NFach":
                var f = wert.Length == 0 ? null : D.Faecher.FirstOrDefault(x => x.Kurzname.Equals(wert, StringComparison.OrdinalIgnoreCase));
                if (wert.Length > 0 && f is null) { Ui.Info($"Das Fach '{wert}' ist nicht bekannt."); Neuaufbau(); return; }
                Ausfuehren("Vertretungsfach", id, (d, x) => { x.VertretungsfachId = f?.Id; x.Bearbeitet = true; });
                return;
            case "NRaum":
                if (wert == "???") wert = "";
                var r = wert.Length == 0 ? null : D.Raeume.FirstOrDefault(x => x.Kurzname.Equals(wert, StringComparison.OrdinalIgnoreCase));
                if (wert.Length > 0 && r is null) { Ui.Info($"Der Raum '{wert}' ist nicht bekannt."); Neuaufbau(); return; }
                // mehrere markierte Stunden: jede Stunde einzeln prüfen (der Raum kann in einem Teil frei, im anderen belegt sein)
                var raumZeilen = D.Vertretungen.Where(x => ids.Contains(x.Id) && x.Art != VertretungsArt.Pausenaufsicht).ToList();
                if (r != null && raumZeilen.Count > 1)
                {
                    RaumMehrereStunden(r, raumZeilen);
                    return;
                }
                if (r != null && v.Art != VertretungsArt.Pausenaufsicht)
                {
                    // gesperrter bzw. belegter Raum: erst nachfragen (wie im Dialog „Raum zuordnen“)
                    if (Absenzen.RaumGesperrt(D, r.Id, v.Datum, v.Stunde) &&
                        !Ui.Frage($"Der Raum {r.Kurzname} ist am {Format.Datum(v.Datum)} in der {v.Stunde}. Stunde gesperrt.\n\nTrotzdem zuordnen?", "UntPlan - Raum gesperrt")) { Neuaufbau(); return; }
                    var belegung = Raumvertretungen.Belegung(D, v.Datum, v.Stunde, r.Id, e => e.Vertretung == v || (e.Vertretung is null && v.UnterrichtId is int vu && e.Unterricht?.Id == vu && e.Regel?.ZeilenIndex == v.ZeilenIndex));
                    if (belegung.Count > 0)
                    {
                        var loesung = RaumZuordnenVertretungDialog.KollisionFragen(this, Raumvertretungen.KollisionsText(D, r, v.Datum, v.Stunde, belegung));
                        if (loesung is null or RaumKollisionsLoesung.NichtVerplanen) { Neuaufbau(); return; }
                        if (loesung != RaumKollisionsLoesung.MitKollision)
                        {
                            var rid = r.Id;
                            if (FilterAktiv) _behalten.Merken(id, SichtbareIds());
                            Aendern("Vertretungsraum", AenderungsArt.Vertretung, d =>
                            {
                                var x = d.Vertretungen.First(y => y.Id == v.Id);
                                foreach (var w in Raumvertretungen.Zuordnen(d, x, rid, false, loesung.Value, AppZustand.Benutzer)) Vertretungen.AlsGeaendertMarkieren(w, AppZustand.Benutzer);
                            });
                            return;
                        }
                    }
                }
                Ausfuehren("Vertretungsraum", id, (d, x) =>
                {
                    x.VertretungsraumId = r?.Id;
                    x.ZusatzraumIds.Clear();
                    Raumsperren.RaumGewaehlt(d, x);
                    if (x.Art == VertretungsArt.Vertretung && x.VertreterId == x.LehrerId) x.Art = VertretungsArt.Raumvertretung;
                    x.Bearbeitet = true;
                });
                return;
            case "Kz":
                Ausfuehren("Statistik-Kennzeichen", id, (d, x) => x.Statistik = wert);
                return;
            case "Text":
                Ausfuehren("Vertretungstext", ids, (d, x) => { x.Text = wert; x.Bearbeitet = true; });
                return;
            case "Text2":
                Ausfuehren("Vertretungstext 2", ids, (d, x) => { x.Text2 = wert; x.Bearbeitet = true; });
                return;
            case "Beschr":
                Ausfuehren("Beschreibung", ids, (d, x) => x.Beschreibung = wert);
                return;
            case "SG":
                Ausfuehren("Schülergruppe", id, (d, x) => x.Schuelergruppe = wert);
                return;
            case "Kopp":
                if (!int.TryParse(wert.Length == 0 ? "0" : wert, out var kopp) || kopp < 0) { Neuaufbau(); Steuerelemente.Tabellenbedienung.Ungueltig(_g, wert, "Vertretungs-Kopplung: bitte eine Zahl eingeben."); return; }
                Ausfuehren("Vertretungs-Kopplung", id, (d, x) => x.Kopplung = kopp);
                return;
            case "Wert":
                decimal? w = null;
                if (wert.Length > 0)
                {
                    if (decimal.TryParse(wert.Replace('.', ','), System.Globalization.NumberStyles.Number, Format.De, out var wd)) w = wd;
                    else { Neuaufbau(); Steuerelemente.Tabellenbedienung.Ungueltig(_g, wert, "Wert: bitte eine Zahl eingeben."); return; }
                }
                Ausfuehren("Wert", id, (d, x) => x.Wert = w);
                return;
        }
    }

    /// <summary>
    /// Raum für mehrere markierte Stunden: jede Stunde wird einzeln geprüft. Ist der Raum in allen frei, wird er überall eingetragen;
    /// sonst nennt die Frage genau die belegten bzw. gesperrten Stunden und bietet an, den Raum nur in den freien Stunden zu verplanen.
    /// </summary>
    private void RaumMehrereStunden(Raum r, List<Vertretung> zeilen)
    {
        var pruefung = Raumvertretungen.Pruefen(D, zeilen, r.Id);
        var freie = pruefung.Count(p => p.Frei);
        var loesung = RaumKollisionsLoesung.MitKollision;
        if (freie < pruefung.Count)
        {
            var text = Raumvertretungen.KollisionsText(D, r, pruefung);
            RaumKollisionsLoesung? w = freie == 0 && pruefung.All(p => p.Belegung.Count == 0)
                ? Ui.Frage(text + "\n\nTrotzdem zuordnen?", "UntPlan - Raum gesperrt") ? RaumKollisionsLoesung.MitKollision : null
                : RaumZuordnenVertretungDialog.KollisionFragen(this, text, freie, pruefung.Count);
            if (w is null or RaumKollisionsLoesung.NichtVerplanen) { Neuaufbau(); return; }
            loesung = w.Value;
        }
        var ids = zeilen.Select(x => x.Id).ToHashSet();
        var rid = r.Id;
        var anzahl = loesung == RaumKollisionsLoesung.NurFreieStunden ? freie : zeilen.Count;
        if (FilterAktiv) _behalten.Merken(ids, SichtbareIds());
        Aendern($"Vertretungsraum {r.Kurzname} ({anzahl} Stunden)", AenderungsArt.Vertretung, d =>
        {
            foreach (var w in Raumvertretungen.Zuordnen(d, d.Vertretungen.Where(x => ids.Contains(x.Id)).ToList(), rid, false, loesung, AppZustand.Benutzer))
                Vertretungen.AlsGeaendertMarkieren(w, AppZustand.Benutzer);
        });
    }

    /// <summary>
    /// Vertreter einer Veranstaltung („Cer,New,?“): Für einen offenen Platz („?“) eine Ersatzlehrkraft eintragen; weitere Namen
    /// sind zusätzliche Lehrkräfte (nur an diesem Tag oder für die ganze Veranstaltung). Einen Ersatz bzw. eine zusätzliche
    /// Lehrkraft aus der Liste löschen nimmt sie wieder heraus.
    /// </summary>
    private void VeranstaltungsVertreter(Vertretung v, string wert)
    {
        if (v.VeranstaltungId is not int vaId || D.Veranstaltungen.FirstOrDefault(x => x.Id == vaId) is not { } va) { Neuaufbau(); return; }
        var namen = wert.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Trim('?').Length > 0).ToList();
        var datum = v.Datum;
        var bisher = va.LehrerAm(datum);
        var neu = new List<int>();
        foreach (var n in namen)
        {
            var l = D.Lehrer.FirstOrDefault(x => x.Kurzname.Equals(n, StringComparison.OrdinalIgnoreCase));
            if (l is null) { Ui.Info($"Der Lehrer '{n}' ist nicht bekannt."); Neuaufbau(); return; }
            if (!bisher.Contains(l.Id) && !neu.Contains(l.Id)) neu.Add(l.Id);
        }
        bool Genannt(int l) => namen.Any(n => Ix.KLehrer(l).Equals(n, StringComparison.OrdinalIgnoreCase));
        var offen = va.OffenAm(datum);
        var ersatzWeg = va.Ersatz.Where(e => e.Datum == datum && e.ErsatzId is int x && !Genannt(x)).ToList();
        var zusatzWeg = va.Zusatz.Where(z => z.Datum == datum && !Genannt(z.LehrerId)).Select(z => z.LehrerId).ToList();
        if (neu.Count == 0 && ersatzWeg.Count == 0 && zusatzWeg.Count == 0) { Neuaufbau(); return; }
        var plaetze = offen.Count + ersatzWeg.Count;
        var alsErsatz = neu.Take(plaetze).ToList();
        var zusaetzlich = neu.Skip(plaetze).ToList();
        var ganze = va.Von == va.Bis;
        if (zusaetzlich.Count > 0 && !ganze)
        {
            var w = OptionenDialog.Fragen(this, "Frage",
                $"{string.Join(", ", zusaetzlich.Select(Ix.KLehrer))} zusätzlich an der Veranstaltung {va.Id} ({va.Text}) teilnehmen lassen?",
                new[] { $"nur am {datum:dd.MM.yyyy}", $"an der ganzen Veranstaltung ({va.Von:dd.MM.} bis {va.Bis:dd.MM.yyyy})" });
            if (w is null) { Neuaufbau(); return; }
            ganze = w == 1;
        }
        var stunden = VeranstaltungsLogik.Stunden(D, va, datum).ToList();
        var probleme = neu.Select(l => stunden.Select(s => Vertretungen.LehrerBelegt(D, Plan(datum), l, s, v)).FirstOrDefault(g => g != null) is { } g ? $"{Ix.KLehrer(l)}: {g}" : null).OfType<string>().ToList();
        if (probleme.Count > 0 && !Ui.Frage($"{string.Join("\n", probleme)}\n\nTrotzdem verplanen?", "UntPlan - Frage")) { Neuaufbau(); return; }
        if (FilterAktiv) _behalten.Merken(new[] { v.Id }, SichtbareIds());
        Aendern(zusaetzlich.Count > 0 ? "Lehrkraft zur Veranstaltung hinzugefügt" : "Ersatzlehrkraft für Veranstaltung", AenderungsArt.Vertretung, d =>
        {
            foreach (var e in ersatzWeg) VeranstaltungsLogik.ErsatzSetzen(d, vaId, datum, e.LehrerId, null);
            foreach (var l in zusatzWeg) VeranstaltungsLogik.ZusatzEntfernen(d, vaId, datum, l);
            foreach (var l in alsErsatz) VeranstaltungsLogik.ErsatzSetzen(d, vaId, datum, null, l);
            foreach (var l in zusaetzlich) VeranstaltungsLogik.LehrerHinzufuegen(d, vaId, datum, l, ganze);
        });
    }

    /// <summary>Kontextmenü/Symbolleiste: einer Veranstaltung eine zusätzliche Lehrkraft hinzufügen (nicht nur als Ersatz).</summary>
    private void LehrkraftHinzufuegen()
    {
        var v = Aktuelle().FirstOrDefault(x => x.Art == VertretungsArt.Veranstaltung);
        if (v?.VeranstaltungId is not int vaId || D.Veranstaltungen.FirstOrDefault(x => x.Id == vaId) is not { } va)
        {
            Ui.Info("Bitte im Vertretungsfenster die Zeile einer Veranstaltung markieren.");
            return;
        }
        var name = Ui.Eingabe($"Zusätzliche Lehrkraft für Veranstaltung {va.Id} am {v.Datum:dd.MM.yyyy} (Kurzname, mehrere mit Komma):", "Lehrkraft hinzufügen");
        if (string.IsNullOrWhiteSpace(name)) return;
        VeranstaltungsVertreter(v, string.Join(",", va.LehrerAm(v.Datum).Select(Ix.KLehrer)) + "," + name);
    }

    /// <summary>Vertretung fixieren (X): vor weiterer Veränderung schützen; erneuter Klick löst die Fixierung.</summary>
    private void Fixieren()
    {
        var liste = Aktuelle();
        if (liste.Count == 0) return;
        var ziel = !liste.All(v => v.Fixiert);
        Ausfuehren(ziel ? "Vertretung fixiert" : "Fixierung gelöst", liste.Select(v => v.Id).ToList(), (_, v) => v.Fixiert = ziel);
    }

    /// <summary>Nicht drucken (N) ein/aus.</summary>
    private void NichtDrucken()
    {
        var liste = Aktuelle();
        if (liste.Count == 0) return;
        var ziel = !liste.All(v => v.NichtDrucken);
        Ausfuehren("Nicht drucken", liste.Select(v => v.Id).ToList(), (_, v) => v.NichtDrucken = ziel);
    }

    /// <summary>
    /// Änderung auf mehrere Vertretungen (per Id) anwenden. Die Zeilen bleiben sichtbar, bis der Filter erneut angewendet wird, auch wenn
    /// sie nicht mehr zum Filter passen, und erhalten das Kennzeichen „Neue Vertretung“.
    /// </summary>
    private void Ausfuehren(string text, IReadOnlyCollection<int> ids, Action<Schuldatei, Vertretung> aktion)
    {
        if (ids.Count == 0) return;
        if (FilterAktiv) _behalten.Merken(ids, SichtbareIds());
        Aendern(ids.Count > 1 ? $"{text} ({ids.Count} Stunden)" : text, AenderungsArt.Vertretung, d =>
        {
            foreach (var v in d.Vertretungen.Where(x => ids.Contains(x.Id)).OrderBy(x => x.Datum).ThenBy(x => x.Stunde).ToList())
            {
                aktion(d, v);
                Vertretungen.AlsGeaendertMarkieren(v, AppZustand.Benutzer);
            }
        });
    }

    public void VertreterSetzen(int lehrerId, bool mitbetreuung) => VertreterSetzen(lehrerId, mitbetreuung, null);

    private void VertreterSetzen(int lehrerId, bool mitbetreuung, IReadOnlyCollection<int>? ids)
    {
        var liste = Bearbeitbare(ids);
        if (liste.Count == 0) { NachZellwechsel(Neuaufbau); return; }
        // absente Lehrkraft: Nachfrage „Trotzdem verplanen“ (Art „Trotz Absenz“)
        var absent = liste.Where(v => Absenzen.Lehrer(D, lehrerId, v.Datum, v.Stunde) != null).ToList();
        if (absent.Count > 0 && !Ui.Frage($"{Ix.KLehrer(lehrerId)} ist am {Format.Datum(absent[0].Datum)} absent.\n\nTrotzdem verplanen?", "UntPlan - Frage")) { NachZellwechsel(Neuaufbau); return; }
        var belegt = liste.Except(absent).Select(v => (v, Grund: Vertretungen.LehrerBelegt(D, Plan(v.Datum), lehrerId, v.Stunde, v))).Where(x => x.Grund != null).ToList();
        var probleme = belegt.Select(x => $"{Format.Datum(x.v.Datum)} {x.v.Stunde}. Std.: {x.Grund}").ToList();
        if (probleme.Count > 0 && !mitbetreuung)
        {
            var freie = liste.Count - belegt.Count;
            var text = $"{Ix.KLehrer(lehrerId)} ist {Raumvertretungen.ZeitenText(belegt.Select(x => (x.v.Datum, x.v.Stunde)))} nicht frei:\n{string.Join("\n", probleme)}";
            if (freie > 0)
            {
                // nur ein Teil der markierten Stunden belegt: wahlweise nur die freien Stunden besetzen
                var w = OptionenDialog.Fragen(this, "Frage", text, new[] { $"Nur in den freien Stunden als Vertreter eintragen ({freie} von {liste.Count})", "In allen Stunden als Vertreter eintragen", "Nicht eintragen" });
                if (w is null or 2) { NachZellwechsel(Neuaufbau); return; }
                if (w == 0) liste = liste.Except(belegt.Select(x => x.v)).ToList();
            }
            else if (!Ui.Frage(text + "\n\nTrotzdem als Vertreter eintragen?")) { NachZellwechsel(Neuaufbau); return; }
        }
        Ausfuehren($"Vertreter {Ix.KLehrer(lehrerId)}", liste.Select(v => v.Id).ToList(), (d, v) => Vertretungen.VertreterSetzen(d, v, lehrerId, mitbetreuung, AppZustand.Benutzer));
    }

    private void Entfall() => Entfall(null);

    private void Entfall(IReadOnlyCollection<int>? ids)
    {
        var liste = Bearbeitbare(ids).Where(v => v.Art != VertretungsArt.Freisetzung).ToList();
        if (liste.Count == 0) { NachZellwechsel(Neuaufbau); return; }
        // verlegte bzw. getauschte Stunde (Ziel oder noch offener Ursprung): „Verlegung rückgängig?“ – Ja hebt sie auf, Nein setzt
        // den Entfall, Abbrechen ändert nichts
        var anzahl = liste.Count;
        var rest = VerlegungsAbfrage.VorEntfall(liste, Aendern);
        if (rest is null || rest.Count == 0) { NachZellwechsel(Neuaufbau); return; }
        liste = rest;
        if (liste.Count != anzahl) liste = liste.Select(v => D.Vertretungen.FirstOrDefault(x => x.Id == v.Id)).OfType<Vertretung>().ToList();
        var zurueck = liste.All(v => v.Art is VertretungsArt.Entfall or VertretungsArt.BereitschaftEntfaellt);
        // Sondereinsatz auf Entfall: Rückfrage, ob er gelöscht werden soll (Nein = Entfall wie bisher)
        var seLoeschen = !zurueck && StundenplanFenster.SondereinsatzLoeschenFragen(liste.Where(Vertretungen.IstSondereinsatz)) == true;
        if (seLoeschen)
        {
            var ids2 = liste.Select(v => v.Id).ToHashSet();
            if (FilterAktiv) _behalten.Merken(ids2, SichtbareIds());
            Aendern(ids2.Count > 1 ? $"Entfall ({ids2.Count} Stunden)" : "Entfall", AenderungsArt.Vertretung, d =>
            {
                foreach (var v in d.Vertretungen.Where(x => ids2.Contains(x.Id) && x.Art is not (VertretungsArt.Entfall or VertretungsArt.BereitschaftEntfaellt)).ToList())
                    if (!Vertretungen.EntfallUmschalten(d, v, AppZustand.Benutzer, true)) Vertretungen.AlsGeaendertMarkieren(v, AppZustand.Benutzer);
            });
            return;
        }
        Ausfuehren(zurueck ? "Entfall aufgehoben" : "Entfall", liste.Select(v => v.Id).ToList(), (d, v) =>
        {
            var istEntfall = v.Art is VertretungsArt.Entfall or VertretungsArt.BereitschaftEntfaellt;
            if (istEntfall == zurueck) Vertretungen.EntfallUmschalten(d, v, AppZustand.Benutzer);
        });
    }

    private void OhneLehrkraft() => OhneLehrkraft(null);

    private void OhneLehrkraft(IReadOnlyCollection<int>? ids)
    {
        var liste = Bearbeitbare(ids).Where(v => v.Art != VertretungsArt.Pausenaufsicht).ToList();
        if (liste.Count == 0) { NachZellwechsel(Neuaufbau); return; }
        Ausfuehren("Vertr. o. Lehrkr.", liste.Select(v => v.Id).ToList(), (_, v) => Vertretungen.OhneLehrer(v, AppZustand.Benutzer));
    }

    private void Teilen()
    {
        if (OhneWeb(Aktuelle()).FirstOrDefault() is not { } v) return;
        var kl = Ui.Eingabe("Klassen der neuen Teilvertretung (Kurznamen, die übrigen bleiben in der bisherigen Zeile):", "Vertretung teilen", "");
        if (kl is null) return;
        var ids = kl.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(n => D.Klassen.FirstOrDefault(k => k.Kurzname.Equals(n, StringComparison.OrdinalIgnoreCase))?.Id)
            .Where(i => i.HasValue).Select(i => i!.Value).Where(v.NeueKlassenIds.Contains).ToList();
        Ausfuehren("Vertretung teilen", new[] { v.Id }, (d, x) =>
        {
            var n = Vertretungen.Teilen(d, x, AppZustand.Benutzer);
            if (ids.Count > 0 && ids.Count < x.NeueKlassenIds.Count)
            {
                n.VertretungsKlassenIds = ids;
                x.VertretungsKlassenIds = x.NeueKlassenIds.Except(ids).ToList();
            }
        });
    }

    private void RaumZuordnen()
    {
        if (OhneWeb(Aktuelle()).FirstOrDefault() is not { } v || v.Art == VertretungsArt.Pausenaufsicht) return;
        RaumZuordnenVertretungDialog.Zeigen(this, v);
    }

    private void AlsVormerkung()
    {
        var liste = OhneWeb(Aktuelle()).Where(v => v.UnterrichtId.HasValue && v.Art != VertretungsArt.Vormerkung).ToList();
        if (liste.Count == 0) return;
        Ausfuehren("Als Vormerkung beiseitelegen", liste.Select(v => v.Id).ToList(), (d, v) => Vertretungen.AlsVormerkung(d, v, AppZustand.Benutzer));
    }

    private void Zuruecksetzen()
    {
        var liste = Bearbeitbare();
        if (liste.Count == 0) return;
        // mehrere Zeilen bzw. manuelle Zeilen (Verlegung, Sondereinsatz – werden dabei gelöscht): erst nachfragen
        var manuell = liste.Count(v => !Vertretungen.IstAbgeleitet(v));
        if ((liste.Count > 1 || manuell > 0) && !Ui.Frage($"{liste.Count} Vertretung(en) zurücksetzen (wieder offen)?" +
                (manuell > 0 ? $"\n\n{manuell} manuell angelegte Zeile(n) (Verlegung, Sondereinsatz …) werden dabei gelöscht." : "") +
                "\n\nRückgängig mit Strg+Z.", "UntPlan - Frage")) return;
        var ids = liste.Select(v => v.Id).ToHashSet();
        if (FilterAktiv) _behalten.Merken(ids, SichtbareIds());
        Aendern("Vertretung zurückgesetzt", AenderungsArt.Vertretung, d =>
        {
            var tage = new HashSet<DateOnly>();
            foreach (var v in d.Vertretungen.Where(x => ids.Contains(x.Id)).ToList())
            {
                tage.Add(v.Datum);
                // Teil einer Verlegung bzw. eines Tausches (auch schon mit aufgehoben): die ganze Verlegung aufheben – der Ursprung wird
                // wieder, was er vorher war (offene Vertretung, Vertretung, Entfall), eine gefüllte offene Stunde wieder offen
                if (!d.Vertretungen.Contains(v)) continue;
                if (Verlegungsaufhebung.IstVerlegung(d, v))
                {
                    Verlegungsaufhebung.Aufheben(d, v);
                    continue;
                }
                if (Vertretungen.IstAbgeleitet(v))
                {
                    v.Bearbeitet = false;
                    v.VertreterId = null;
                    v.VertretungsraumId = null;
                    v.VertretungsfachId = null;
                    v.Text = "";
                    v.Mehrarbeit = false;
                    Vertretungen.AlsGeaendertMarkieren(v, AppZustand.Benutzer);
                }
                else
                {
                    // manuelle Zeile (Verlegung/Sondereinsatz) samt Gegenstück entfernen
                    d.Vertretungen.RemoveAll(x => x == v || (v.VerlegungsId.HasValue && x.VerlegungsId == v.VerlegungsId));
                }
            }
            foreach (var t in tage) Vertretungen.Aktualisieren(d, t);
        });
    }

    private void Loeschen()
    {
        // Vertretungen aus Absenzen/Veranstaltungen lassen sich nicht löschen (Entfall bzw. Absenz ändern)
        var alle = OhneWeb(Aktuelle());
        var liste = alle.Where(v => !Vertretungen.IstAbgeleitet(v)).ToList();
        if (liste.Count == 0)
        {
            if (alle.Count > 0) Ui.Info("Vertretungen, die aus einer Absenz oder Veranstaltung entstehen, können nicht gelöscht werden.\n\n" +
                "Mit X (Entfall) entfällt die Stunde, mit „Zurücksetzen“ wird sie wieder offen. Soll sie ganz verschwinden, die Absenz ändern.", "Vertretung löschen");
            return;
        }
        var nicht = alle.Count - liste.Count;
        if (!Ui.LoeschenBestaetigen(liste.Count, "Vertretung", "Vertretungen", zusatz: nicht > 0 ? $"{nicht} Zeile(n) aus Absenzen/Veranstaltungen bleiben erhalten." : null)) return;
        var ids = liste.Select(v => v.Id).ToHashSet();
        Aendern("Vertretungen löschen", AenderungsArt.Vertretung, d =>
        {
            var weg = d.Vertretungen.Where(x => ids.Contains(x.Id)).ToList();
            // Verlegungen und Tausche ganz aufheben (beide Richtungen, bisherige Zeile am Ursprung zurück), alles andere löschen
            var verlegt = weg.Where(x => Verlegungsaufhebung.IstVerlegung(d, x)).ToList();
            foreach (var x in verlegt.Where(x => Verlegungsaufhebung.IstVerlegung(d, x))) Verlegungsaufhebung.Aufheben(d, x);
            d.Vertretungen.RemoveAll(x => ids.Contains(x.Id) && !verlegt.Contains(x));
            foreach (var t in weg.Select(x => x.Datum).Distinct()) Vertretungen.Aktualisieren(d, t);
        });
    }

    private void NeuBerechnen()
    {
        UmplanungsErgebnis? erg = null;
        Aendern("Vertretungen neu berechnet", AenderungsArt.Vertretung, d =>
        {
            // im Stundenplan umgeplante Stunden nacherfassen, damit ihre Vertretungen an der neuen Lage wieder erscheinen
            erg = Umplanungsabgleich.Nacherfassen(d, AppZustand.Benutzer);
            Vertretungen.Aktualisieren(d, Von, Bis);
        });
        if (erg is { } e && (e.Uebertragen.Count > 0 || e.Hinweise.Count > 0))
            Ui.Info($"{e.Uebertragen.Count} Vertretung(en) umgeplanter Stunden übertragen." + (e.Hinweise.Count > 0 ? "\n\n" + string.Join("\n", e.Hinweise.Take(15)) : ""), "Stundenplanänderungen nacherfasst");
    }

    private void VorschlagOeffnen()
    {
        Gewaehlt();
        HauptFenster.Oeffnen("vorschlag", () => new VertretungsvorschlagFenster());
    }

    private void Kontextmenue(Point pt)
    {
        var liste = Aktuelle();
        var cm = new ContextMenuStrip { Font = Ui.Schrift };
        if (liste.Count > 0)
        {
            cm.Items.Add("Vertretungsvorschlag…", Symbole.Get("vertretung"), (_, _) => VorschlagOeffnen());
            var schnell = new ToolStripMenuItem("Vertreter (bester Vorschlag)", Symbole.Get("lehrer"));
            if (liste[0].Art != VertretungsArt.Pausenaufsicht)
                foreach (var k in VertretungsVorschlag.Berechnen(D, liste[0]).Take(8))
                {
                    var id = k.Lehrer.Id;
                    schnell.DropDownItems.Add($"{k.Lehrer.Kurzname}  ({k.Lage}, Zähler {k.Zaehler:0.#})", null, (_, _) => VertreterSetzen(id, false));
                }
            if (schnell.DropDownItems.Count > 0) cm.Items.Add(schnell);
            cm.Items.Add(new ToolStripSeparator());
            if (liste.All(v => v.Art is VertretungsArt.Entfall or VertretungsArt.BereitschaftEntfaellt))
                cm.Items.Add("Entfall rückgängig machen", Symbole.Get("rueckgaengig"), (_, _) => Entfall());
            else
                cm.Items.Add($"Entfall{(liste.Count > 1 ? $" ({liste.Count} Stunden)" : "")}", Symbole.Get("entfall"), (_, _) => Entfall());
            cm.Items.Add($"Vertr. o. Lehrkr.{(liste.Count > 1 ? $" ({liste.Count} Stunden)" : "")}", Symbole.Get("planen"), (_, _) => OhneLehrkraft());
            if (liste.Any(v => v.Art == VertretungsArt.Veranstaltung))
                cm.Items.Add("Lehrkraft zur Veranstaltung hinzufügen…", Symbole.Get("lehrer"), (_, _) => LehrkraftHinzufuegen());
            cm.Items.Add("Vertretung teilen", Symbole.Get("tausch"), (_, _) => Teilen());
            cm.Items.Add("Raum zuordnen / löschen…", Symbole.Get("raumzuordnen"), (_, _) => RaumZuordnen());
            cm.Items.Add("Als Vormerkung beiseitelegen", Symbole.Get("zurueck"), (_, _) => AlsVormerkung());
            var nicht = new ToolStripMenuItem("Nicht drucken") { Checked = liste.All(v => v.NichtDrucken) };
            nicht.Click += (_, _) => { var ziel = !nicht.Checked; Ausfuehren("Nicht drucken", liste.Select(v => v.Id).ToList(), (_, v) => v.NichtDrucken = ziel); };
            cm.Items.Add(nicht);
            var fix = new ToolStripMenuItem("(X) Fixieren", Symbole.Get("schloss")) { Checked = liste.All(v => v.Fixiert) };
            fix.Click += (_, _) => { var ziel = !fix.Checked; Ausfuehren("Fixieren", liste.Select(v => v.Id).ToList(), (_, v) => v.Fixiert = ziel); };
            cm.Items.Add(fix);
            cm.Items.Add(new ToolStripSeparator());
            if (liste[0].VertreterId is int vt) cm.Items.Add($"Lehrerplan {Ix.KLehrer(vt)} (tagesaktuell)", Symbole.Get("stundenplan"), (_, _) => StundenplanFenster.Neu(ElementTyp.Lehrer, vt, false));
            if (liste[0].LehrerId is int lt) cm.Items.Add($"Lehrerplan {Ix.KLehrer(lt)} (tagesaktuell)", Symbole.Get("stundenplan"), (_, _) => StundenplanFenster.Neu(ElementTyp.Lehrer, lt, false));
            if (liste[0].NeueKlassenIds.FirstOrDefault() is var kt && kt != 0) cm.Items.Add($"Klassenplan {Ix.KKlassen(new[] { kt })} (tagesaktuell)", Symbole.Get("stundenplan"), (_, _) => StundenplanFenster.Neu(ElementTyp.Klasse, kt, false));
            cm.Items.Add(new ToolStripSeparator());
            cm.Items.Add("Zurücksetzen (wieder offen)", Symbole.Get("rueckgaengig"), (_, _) => Zuruecksetzen());
            cm.Items.Add("Löschen", Symbole.Get("loeschen"), (_, _) => Loeschen());
            cm.Items.Add(new ToolStripSeparator());
        }
        cm.Items.Add("Sondereinsatz…", Symbole.Get("neu"), (_, _) => SondereinsatzDialog.Neu(this, AppZustand.Datum, liste.FirstOrDefault()?.Stunde ?? 1, liste.FirstOrDefault()?.NeueKlassenIds.ToArray() ?? Array.Empty<int>(), Array.Empty<int>()));
        cm.Items.Add("Nachrichten zum Tag…", Symbole.Get("kommentar"), (_, _) => TagestextDialog.Zeigen(this, AppZustand.Datum));
        cm.Items.Add("Vertretungsnachrichten…", Symbole.Get("nachricht"), (_, _) => VertretungsnachrichtenDialog.Zeigen(this, Von, Bis));
        cm.Items.Add(new ToolStripSeparator());
        // wie im Handbuch (Kap. 13.1.1): sämtliche Vertretungsformate auch über das Kontextmenü
        cm.Items.Add("Vertretungsformate", Symbole.Get("uebersicht"), (_, _) => AppZustand.Haupt.VertretungsformateOeffnen());
        cm.Items.Add("Format speichern als...", Symbole.Get("speichern"), (_, _) => FormatSpeichernAls());
        cm.Show(_g, pt);
    }

    /// <summary>
    /// Vertretungsplan der nächsten Unterrichtstage als HTML (Schüler- oder Lehrerversion) im Browser öffnen
    /// (<paramref name="imProgramm"/>: in der Berichtsansicht des Programms).
    /// </summary>
    public static void HtmlAusgabe(DateOnly ab, int tage, bool lehrer, bool imProgramm = false)
    {
        var d = AppZustand.D;
        var liste = new List<DateOnly>();
        var x = Kalender.IstUnterrichtstag(d, ab) ? ab : Kalender.NaechsterUnterrichtstag(d, ab);
        for (var i = 0; i < Math.Max(1, tage); i++)
        {
            liste.Add(x);
            x = Kalender.NaechsterUnterrichtstag(d, x);
        }
        if (imProgramm)
        {
            BerichtsansichtFenster.Zeigen(lehrer ? "Vertretungsplan (Lehrer)" : "Vertretungsplan (Schüler)", Export.VertretungsplanHtml(d, liste, lehrer));
            return;
        }
        var pfad = Path.Combine(Path.GetTempPath(), lehrer ? "UntPlan_Vertretungsplan_Lehrer.html" : "UntPlan_Vertretungsplan.html");
        File.WriteAllText(pfad, Export.VertretungsplanHtml(d, liste, lehrer));
        HauptFenster.Starten(pfad);
    }

    /// <summary>Aushang des Vertretungsplans (Klassen- bzw. Lehrerversion je nach Ansicht).</summary>
    public void Drucken(bool vorschau) => Druck.VertretungsplanDruck.Drucken(this, Von, Bis, LehrerSicht, vorschau);

    /// <summary>
    /// Selbsttest der Bearbeitung unter dem Filter „Offene Vertretungen“: Vertreter eintragen – Zeile bleibt sichtbar und aktuell,
    /// Text in derselben Zeile sofort eingeben, Neuaufbau während einer Eingabe wird aufgeschoben, auch nach einem Zeilenwechsel
    /// bleibt die Zeile stehen, erst das erneute Anwenden des Filters blendet sie aus. Wirft bei einer Abweichung.
    /// </summary>
    /// <summary>Selbsttest: die Auswahlliste „Vertreter“ öffnet breit genug für Kurz- und Langnamen (nie in Spaltenbreite).</summary>
    /// <summary>Selbsttest: ein Stundentausch steht wie im Vorbild je Position in einer Zeile „Tausch“ mit magenta hinterlegten geänderten Feldern.</summary>
    /// <summary>
    /// Selbsttest: Kopplungen stehen in EINER Zeile mit allen Klassen (keine zwei sichtbaren Zeilen mit demselben Kopplungsschlüssel).
    /// </summary>
    /// <summary>Selbsttest (Vorbild 308): Zelle „Art“ der gewählten Vertretung aktuell, Fokus in der Liste.</summary>
    internal void SelbsttestArtWaehlen()
    {
        if (_g.CurrentRow is not { } r || !_g.Columns.Contains("Art")) return;
        ActiveControl = _g;
        _g.Focus();
        _g.CurrentCell = r.Cells["Art"];
    }

    internal string SelbsttestKopplung()
    {
        var zeilen = _g.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is Vertretung { Id: > 0 }).ToList();
        var doppelt = zeilen.Select(r => Vertretungen.KopplungsSchluessel((Vertretung)r.Tag!)).Where(k => k != null).GroupBy(k => k).Where(g => g.Count() > 1).ToList();
        if (doppelt.Count > 0) throw new InvalidOperationException($"Kopplung: {doppelt.Count} Kopplung(en) in mehreren Zeilen.");
        var gekoppelt = zeilen.Where(r => _gruppen.TryGetValue(((Vertretung)r.Tag!).Id, out var g) && g.Count > 1 && !_vaSammel.Contains(((Vertretung)r.Tag!).Id)
                                          && ((Vertretung)r.Tag!).Art != VertretungsArt.Veranstaltung).ToList();
        foreach (var r in gekoppelt)
        {
            var text = r.Cells["Klassen"].FormattedValue?.ToString() ?? "";
            var fehlt = _gruppen[((Vertretung)r.Tag!).Id].SelectMany(v => v.NeueKlassenIds).Distinct().Select(k => Ix.K(ElementTyp.Klasse, k)).Where(k => !text.Contains(k)).ToList();
            if (fehlt.Count > 0) throw new InvalidOperationException($"Kopplung Vtr-Nr. {((Vertretung)r.Tag!).Id}: Klassen {string.Join(",", fehlt)} fehlen in „{text}“.");
        }
        if (gekoppelt.Count > 0)
        {
            _g.ClearSelection();
            _g.CurrentCell = gekoppelt[0].Cells["Nr"];
            _g.FirstDisplayedScrollingRowIndex = Math.Max(0, gekoppelt[0].Index - 3);
        }
        return $"Kopplungen: {gekoppelt.Count} Zeile(n) mit mehreren Kopplungszeilen" +
               (gekoppelt.Count > 0 ? $", z. B. Vtr-Nr. {((Vertretung)gekoppelt[0].Tag!).Id} „{gekoppelt[0].Cells["Klassen"].FormattedValue}“ ({_gruppen[((Vertretung)gekoppelt[0].Tag!).Id].Count} Zeilen)" : "");
    }

    internal string SelbsttestTausch()
    {
        var tausch = _g.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is Vertretung { Art: VertretungsArt.Tausch }).ToList();
        if (tausch.Count < 2) throw new InvalidOperationException($"Stundentausch: {tausch.Count} Zeile(n) „Tausch“ statt 2.");
        var paare = tausch.Select(r => (Vertretung)r.Tag!).Select(v => v.VerlegungsId).ToHashSet();
        if (_g.Rows.Cast<DataGridViewRow>().Any(r => r.Tag is Vertretung { Art: VertretungsArt.Entfall } q && paare.Contains(q.VerlegungsId)))
            throw new InvalidOperationException("Stundentausch: wegverlegte Stunden stehen zusätzlich als Entfall in der Liste.");
        var r0 = tausch[0];
        var nach = r0.Cells["Nach"].FormattedValue?.ToString() ?? "";
        var von = r0.Cells["Von"].FormattedValue?.ToString() ?? "";
        if (von.Length == 0 || nach.Length == 0) throw new InvalidOperationException("Stundentausch: „Vertr. von“ bzw. „(Le.) nach“ fehlt in der Tauschzeile.");
        _g.ClearSelection();
        _g.CurrentCell = r0.Cells["Nr"];
        return $"Tausch: {tausch.Count} Zeilen, von {von}, nach {nach}, ({r0.Cells["Lehrer"].FormattedValue}) → {r0.Cells["Vertreter"].FormattedValue}";
    }

    /// <summary>
    /// Selbsttest: Veranstaltung mit allen Lehrkräften und Klassen – ihre Entfälle/Freisetzungen stehen je Tag in wenigen Zeilen
    /// („Veranstaltungen zusammenfassen“), sind dort nicht als einzelne Vertretung bearbeitbar und lassen sich einzeln zeigen.
    /// </summary>
    internal string SelbsttestVeranstaltungAlle(int vaId, DateOnly datum, Action warten)
    {
        _offen.Checked = _kollisionen.Checked = false;
        DatumGewechselt(datum);
        _vaSammeln.Checked = true;
        warten();
        List<DataGridViewRow> Zeilen() => _g.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is Vertretung v && v.VeranstaltungId == vaId).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Neuaufbau(true);
        var ms = sw.ElapsedMilliseconds;
        var gesammelt = Zeilen();
        var sammel = gesammelt.Where(r => _vaSammel.Contains(((Vertretung)r.Tag!).Id)).ToList();
        if (sammel.Count == 0) throw new InvalidOperationException("Veranstaltung mit allen Lehrkräften: keine zusammengefasste Zeile.");
        var klassen = sammel[0].Cells["AKlassen"].FormattedValue?.ToString() ?? "";
        var stunde = sammel[0].Cells["Std"].FormattedValue?.ToString() ?? "";
        // Einzelbearbeitung der Sammelzeile ist gesperrt (nur Text)
        _g.CurrentCell = sammel[0].Cells["Vertreter"];
        _g.BeginEdit(false);
        var gesperrt = !_g.IsCurrentCellInEditMode;
        _g.CancelEdit();
        _g.EndEdit();
        if (!gesperrt) throw new InvalidOperationException("Zusammengefasste Zeile einer Veranstaltung lässt sich als Vertretung bearbeiten.");
        _vaSammeln.Checked = false;
        warten();
        var einzeln = Zeilen().Count;
        _vaSammeln.Checked = true;
        warten();
        if (einzeln <= gesammelt.Count) throw new InvalidOperationException($"Zusammenfassen: {gesammelt.Count} Zeilen zusammengefasst, {einzeln} einzeln.");
        return $"Veranstaltung alle: {einzeln} Zeilen → {gesammelt.Count} ({sammel.Count} zusammengefasst, Std. {stunde}, Klassen „{(klassen.Length > 40 ? klassen[..40] + "…" : klassen)}“), Neuaufbau {ms} ms";
    }

    /// <summary>Selbsttest: Textspalte „Text“ schlägt beim Tippen die zuletzt verwendeten Texte vor (Anfang vor „enthält“).</summary>
    internal string SelbsttestTextverlauf(Action warten, Action? foto = null)
    {
        _offen.Checked = _kollisionen.Checked = false;
        warten();
        var feld = nameof(VertretungenFenster) + ":Text";
        foreach (var t in new[] { "Raumwechsel beachten", "Arbeitsblatt im Fach", "Aufgaben im Buch S. 34" }) Steuerelemente.Textverlauf.Merken(feld, t);
        var zeile = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Vertretung { Id: > 0, Fixiert: false, Art: not VertretungsArt.Veranstaltung } x && !_vaSammel.Contains(x.Id))
                    ?? throw new InvalidOperationException("keine bearbeitbare Zeile");
        _g.Focus();
        _g.ClearSelection();
        zeile.Selected = true;
        _g.CurrentCell = zeile.Cells["Text"];
        _g.BeginEdit(true);
        warten();
        if (_g.EditingControl is not TextBox tb) throw new InvalidOperationException("kein Texteditor in der Spalte Text");
        tb.Focus();
        tb.Text = "";
        // wie beim Tippen: Zeichen am Ende anfügen (Schreibmarke dahinter)
        tb.AppendText("a");
        warten();
        var vorschlag = Steuerelemente.Textverlauf.SichtbareVorschlaege();
        if (!tb.Focused) return "Textverlauf: Editor ohne Fokus (Vorschlag nicht prüfbar)";
        // wie im Vorbild: kein Listenfenster – der Rest des zuletzt verwendeten Textes steht markiert hinter der Eingabe
        if (vorschlag.Count != 1 || !tb.Text.StartsWith("a", StringComparison.OrdinalIgnoreCase) || tb.Text.Length < 2 || tb.SelectionStart != 1 || tb.SelectionLength != tb.TextLength - 1)
            throw new InvalidOperationException($"Textverlauf: kein markierter Vorschlag im Text („{tb.Text}“, Markierung {tb.SelectionStart}/{tb.SelectionLength}).");
        // Weitertippen ersetzt den markierten Rest und schlägt neu vor
        tb.SelectedText = tb.Text.Substring(1, 1);
        warten();
        if (tb.SelectionStart != 2 || tb.SelectionLength != tb.TextLength - 2 || tb.TextLength < 3)
            throw new InvalidOperationException($"Textverlauf: nach dem zweiten Zeichen kein neuer Vorschlag („{tb.Text}“, Markierung {tb.SelectionStart}/{tb.SelectionLength}).");
        var text = tb.Text;
        foto?.Invoke();
        // Eingabefeld nie schwarz (Windows zeichnet leere/durchsichtige Farben schwarz)
        var hinter = tb.BackColor;
        if (hinter.IsEmpty || hinter.A < 255 || hinter.ToArgb() == Color.Black.ToArgb())
            throw new InvalidOperationException($"Textverlauf: Eingabefeld mit Vorschlag hat keinen hellen Hintergrund ({hinter}).");
        // auch die Fläche um das Eingabefeld (Bearbeitungs-Panel) nie schwarz
        var rand = _g.EditingPanel.BackColor;
        if (rand.IsEmpty || rand.A < 255 || rand.ToArgb() == Color.Black.ToArgb())
            throw new InvalidOperationException($"Textverlauf: Rand um das Eingabefeld ist schwarz bzw. leer ({rand}).");
        if (!Steuerelemente.Textverlauf.VorschlagBestaetigen(tb) || tb.Text != text || tb.SelectionLength != 0)
            throw new InvalidOperationException("Textverlauf: Vorschlag ließ sich nicht wie mit Tab bestätigen.");
        _g.CancelEdit();
        _g.EndEdit();
        return $"Textverlauf: „a“ → Vorschlag „{text}“ markiert im Text, mit Tab bestätigt; Feldfarbe {hinter.R},{hinter.G},{hinter.B}";
    }

    internal string SelbsttestListenbreite(Action warten)
    {
        var spalte = _g.Columns["Vertreter"] ?? throw new InvalidOperationException("Spalte Vertreter fehlt");
        var zeile = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Vertretung { Id: > 0, Fixiert: false, Art: not (VertretungsArt.Freisetzung or VertretungsArt.Veranstaltung) } &&
                        !r.Cells[spalte.Index].ReadOnly && r.Cells[spalte.Index] is DataGridViewComboBoxCell)
                    ?? throw new InvalidOperationException("keine bearbeitbare Zeile");
        var ergebnis = new List<int>();
        for (var versuch = 0; versuch < 3; versuch++)
        {
            _g.CurrentCell = zeile.Cells[spalte.Index];
            _g.BeginEdit(false);
            warten();
            if (_g.EditingControl is not ComboBox cb) throw new InvalidOperationException("keine Auswahlliste beim Bearbeiten");
            ergebnis.Add(cb.DropDownWidth);
            if (cb.DropDownWidth < Math.Max(220, spalte.Width + 60)) throw new InvalidOperationException($"Auswahlliste zu schmal: {cb.DropDownWidth} px bei Spaltenbreite {spalte.Width} px (Versuch {versuch + 1})");
            _g.CancelEdit();
            _g.EndEdit();
            _g.CurrentCell = zeile.Cells[0];
            warten();
        }
        return $"Vertreter-Liste {string.Join("/", ergebnis)} px breit (Spalte {spalte.Width} px)";
    }

    /// <summary>
    /// Selbsttest: Nach dem Ändern von Werten bzw. einer neuen Vertretung wird die Liste nicht neu geladen – aktuelle Zeile und Zelle,
    /// oberste sichtbare Zeile und Reihenfolge bleiben (auch wenn der geänderte Wert die Zeile anders einsortieren würde). Gesperrte
    /// Felder einzelner Zeilen (fixiert) sind dunkler hinterlegt.
    /// </summary>
    internal string SelbsttestZeilenStabil(Action warten)
    {
        _offen.Checked = _kollisionen.Checked = false;
        _element.SelectedIndex = 0;
        _sortSpalte = null;
        Neuaufbau(true);
        warten();
        var vertretungen = _g.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is Vertretung { Id: not 0, Fixiert: false } v && !_vaSammel.Contains(v.Id) && v.Art != VertretungsArt.Freisetzung).ToList();
        if (vertretungen.Count < 4) return $"zu wenige Vertretungen ({vertretungen.Count})";
        // nach „Text“ sortieren, dann eine Zeile so ändern, dass sie neu einsortiert ganz ans Ende gehörte
        SortierenNach("Text");
        warten();
        var zeile = _g.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is Vertretung { Id: not 0, Fixiert: false } v && !_vaSammel.Contains(v.Id) && v.Art != VertretungsArt.Freisetzung).Skip(1).First();
        var id = ((Vertretung)zeile.Tag!).Id;
        _g.ClearSelection();
        zeile.Selected = true;
        _g.CurrentCell = zeile.Cells["Text"];
        try { if (_g.Rows.Count > 6) _g.FirstDisplayedScrollingRowIndex = 1; } catch (InvalidOperationException) { }
        warten();
        var reihenfolge = _g.Rows.Cast<DataGridViewRow>().Select(r => Schluessel(r)).ToList();
        var erste = _g.FirstDisplayedScrollingRowIndex;
        var ersteSchluessel = erste >= 0 ? Schluessel(_g.Rows[erste]) : null;
        var index = zeile.Index;
        var neuaufbauten = Steuerelemente.TabellenAbgleich.Neuaufbauten;
        void Pruefen(string wann)
        {
            if (Steuerelemente.TabellenAbgleich.Neuaufbauten != neuaufbauten) throw new InvalidOperationException($"{wann}: Liste wurde ganz neu aufgebaut.");
            if (_g.CurrentRow?.Tag is not Vertretung c || c.Id != id || _g.CurrentCell?.OwningColumn.Name != "Text") throw new InvalidOperationException($"{wann}: aktuelle Zeile/Zelle verloren.");
            if (_g.CurrentRow.Index != index) throw new InvalidOperationException($"{wann}: Zeile ist verrutscht ({index} → {_g.CurrentRow.Index}).");
            var erstJetzt = _g.FirstDisplayedScrollingRowIndex;
            if (ersteSchluessel != null && (erstJetzt < 0 || Schluessel(_g.Rows[erstJetzt]) != ersteSchluessel)) throw new InvalidOperationException($"{wann}: Bildlauf verändert.");
            var jetzt = _g.Rows.Cast<DataGridViewRow>().Select(r => Schluessel(r)).ToList();
            if (!reihenfolge.Where(jetzt.Contains).SequenceEqual(jetzt.Where(reihenfolge.Contains))) throw new InvalidOperationException($"{wann}: Reihenfolge der bisherigen Zeilen verändert.");
        }
        // 1. Wert ändern (Text „zzz…“ gehört sortiert ans Ende): Zeile bleibt an ihrem Platz
        _wertVorher = _g.CurrentCell.Value?.ToString() ?? "";
        _g.CurrentCell.Value = "zzz Selbsttest stabil";
        ZelleGeaendert(_g, new DataGridViewCellEventArgs(_g.CurrentCell.ColumnIndex, _g.CurrentCell.RowIndex));
        warten();
        if (D.Vertretungen.First(x => x.Id == id).Text != "zzz Selbsttest stabil") throw new InvalidOperationException("Text wurde nicht übernommen.");
        Pruefen("Nach dem Ändern des Textes");
        // 2. Änderung aus einem anderen Fenster (Vertreter einer anderen Zeile)
        var andere = (Vertretung)vertretungen.First(r => ((Vertretung)r.Tag!).Id != id).Tag!;
        Aendern("Text (Selbsttest)", AenderungsArt.Vertretung, d => d.Vertretungen.First(x => x.Id == andere.Id).Text = "Selbsttest anderes Fenster");
        warten();
        Pruefen("Nach einer Änderung in einer anderen Zeile");
        // 3. neue Vertretung (Sondereinsatz): wird an ihrem Platz eingefügt, nichts verrutscht
        var vorher = _g.Rows.Count;
        var datum = Von;
        var lehrer = D.Lehrer.Select(l => l.Id).First(l => Tagesplan.Berechnen(D, datum).VonLehrer(l).All(e => e.Stunde != 1) && Absenzen.Lehrer(D, l, datum, 1) is null);
        Aendern("Sondereinsatz (Selbsttest)", AenderungsArt.Vertretung, d => Vertretungen.Sondereinsatz(d, datum, 1, 1, Array.Empty<int>(), new[] { lehrer }, null, null, "Selbsttest neu"));
        warten();
        if (_g.Rows.Count != vorher + 1) throw new InvalidOperationException($"Neue Vertretung nicht eingefügt ({vorher} → {_g.Rows.Count} Zeilen).");
        index = _g.CurrentRow!.Index;
        Pruefen("Nach einer neuen Vertretung");
        // 4. fixierte Zeile: bearbeitbare Felder gesperrt und dunkler hinterlegt
        Aendern("Fixiert (Selbsttest)", AenderungsArt.Vertretung, d => d.Vertretungen.First(x => x.Id == andere.Id).Fixiert = true);
        warten();
        var fix = _g.Rows.Cast<DataGridViewRow>().First(r => r.Tag is Vertretung x && x.Id == andere.Id);
        if (!fix.Cells["Text"].ReadOnly || !fix.Cells["Vertreter"].ReadOnly) throw new InvalidOperationException("Felder der fixierten Vertretung sind nicht gesperrt.");
        if (zeile.Cells["Text"].ReadOnly) throw new InvalidOperationException("Feld einer nicht fixierten Vertretung ist gesperrt.");
        var farbe = ZellFarbe(fix.Cells["Text"]);
        var hell = ZellFarbe(zeile.Cells["Vertreter"]);
        if (farbe != Ui.ZelleGesperrt) throw new InvalidOperationException($"Gesperrtes Feld nicht dunkler hinterlegt ({farbe}).");
        Aendern("Fixiert (Selbsttest)", AenderungsArt.Vertretung, d => d.Vertretungen.First(x => x.Id == andere.Id).Fixiert = false);
        warten();
        _sortSpalte = null;
        Neuaufbau(true);
        return $"Vertretung {id}: Text geändert, andere Zeile geändert, neue Vertretung eingefügt – Zeile {index}, Zelle, Bildlauf und Reihenfolge blieben; fixierte Felder gesperrt ({farbe.R},{farbe.G},{farbe.B}), bearbeitbar ({hell.R},{hell.G},{hell.B})";
    }

    /// <summary>Hintergrundfarbe einer Zelle nach allen Formatierungen (wie beim Zeichnen, ohne Markierung).</summary>
    private Color ZellFarbe(DataGridViewCell zelle)
    {
        var stil = new DataGridViewCellStyle(zelle.InheritedStyle);
        var args = new DataGridViewCellFormattingEventArgs(zelle.ColumnIndex, zelle.RowIndex, zelle.Value, typeof(string), stil);
        var methode = typeof(DataGridView).GetMethod("OnCellFormatting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(DataGridViewCellFormattingEventArgs) }, null);
        methode?.Invoke(_g, new object[] { args });
        return args.CellStyle?.BackColor ?? Color.Empty;
    }

    internal string SelbsttestBearbeiten(Action warten)
    {
        _offen.Checked = true;
        warten();
        var zeile = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Vertretung { Art: VertretungsArt.Vertretung, Offen: true, Fixiert: false });
        if (zeile?.Tag is not Vertretung v) return "keine offene Vertretung";
        var id = v.Id;
        var lehrer = VertretungsVorschlag.Berechnen(D, v).Select(k => k.Lehrer)
            .FirstOrDefault(l => Vertretungen.LehrerBelegt(D, Plan(v.Datum), l.Id, v.Stunde, v) is null && Absenzen.Lehrer(D, l.Id, v.Datum, v.Stunde) is null);
        // Nachbarstunden (z. B. Doppelstunde) bleiben unverändert – jede Zeile wird einzeln bearbeitet
        var nachbarn = D.Vertretungen.Where(x => x.Id != id && x.Datum == v.Datum && x.UnterrichtId == v.UnterrichtId && x.ZeilenIndex == v.ZeilenIndex && Math.Abs(x.Stunde - v.Stunde) == 1)
            .ToDictionary(x => x.Id, x => (x.VertreterId, x.Text));
        if (lehrer is null) return "kein freier Vertreter";
        DataGridViewRow Zeile() => _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Vertretung x && x.Id == id)
                                   ?? throw new InvalidOperationException($"Vertretung {id} ist nach der Eingabe verschwunden.");
        void Eingeben(string spalte, string wert, string vorher)
        {
            var r = Zeile();
            _g.ClearSelection();
            r.Selected = true;
            _g.CurrentCell = r.Cells[spalte];
            // wie eine abgeschlossene Eingabe: Wert in der Zelle, danach „Zelle verlassen“
            _wertVorher = vorher;
            _g.CurrentCell.Value = wert;
            ZelleGeaendert(_g, new DataGridViewCellEventArgs(_g.CurrentCell.ColumnIndex, _g.CurrentCell.RowIndex));
            warten();
            if (_g.CurrentRow?.Tag is not Vertretung c || c.Id != id || _g.CurrentCell?.OwningColumn.Name != spalte)
                throw new InvalidOperationException($"Nach der Eingabe in „{spalte}“ ist nicht mehr Vertretung {id} / {spalte} aktuell.");
        }
        Eingeben("Vertreter", lehrer.Kurzname, "???");
        if (D.Vertretungen.First(x => x.Id == id) is { Offen: true }) throw new InvalidOperationException("Vertreter wurde nicht übernommen.");

        Zeile();
        // gleich weiter in derselben Zeile: Text
        Eingeben("Text", "Selbsttest", "");
        if (D.Vertretungen.First(x => x.Id == id).Text != "Selbsttest") throw new InvalidOperationException("Text wurde nicht übernommen.");
        if (nachbarn.Any(n => D.Vertretungen.FirstOrDefault(x => x.Id == n.Key) is { } x && (x.VertreterId, x.Text) != n.Value))
            throw new InvalidOperationException("Eine Nachbarstunde wurde mitgeändert – jede Zeile soll einzeln bearbeitet werden.");
        // Neuaufbau während einer Eingabe wird aufgeschoben
        _g.CurrentCell = Zeile().Cells["Text"];
        _g.BeginEdit(false);
        Neuaufbau(true);
        if (!_g.IsCurrentCellInEditMode || !_neuaufbauAusstehend) throw new InvalidOperationException("Neuaufbau während der Eingabe wurde nicht aufgeschoben.");
        _g.CancelEdit();
        _g.EndEdit();
        warten();
        if (_neuaufbauAusstehend) throw new InvalidOperationException("Aufgeschobener Neuaufbau wurde nicht nachgeholt.");
        // Zeilenwechsel: die nicht mehr offene Zeile bleibt stehen (wie im Vorbild), erst das erneute Anwenden des Filters blendet sie aus
        var behalten = _behalten.Ids.ToHashSet();
        if (!behalten.Contains(id)) throw new InvalidOperationException("Bearbeitete Zeile wurde nicht behalten.");
        var andere = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Vertretung x && x.Id != 0 && !behalten.Contains(x.Id));
        if (andere != null)
        {
            _g.ClearSelection();
            andere.Selected = true;
            _g.CurrentCell = andere.Cells["Nr"];
            warten();
            Zeile();
        }
        _offen.Checked = false;
        _offen.Checked = true;
        warten();
        if (_g.Rows.Cast<DataGridViewRow>().Any(r => r.Tag is Vertretung { OffenOderRaumOffen: false } x && x.Id == id))
            throw new InvalidOperationException("Bearbeitete Zeile verschwindet beim erneuten Anwenden des Filters nicht.");
        return $"Vertretung {id}: Vertreter {lehrer.Kurzname} und Text eingegeben, Zeile blieb nach dem Zeilenwechsel bis zum erneuten Filtern stehen";
    }

    /// <summary>Selbsttest (Handbuch-Abläufe): angezeigte Zeile mit Werten je Spaltenname und Schriftfarbe nach der Formatierung.</summary>
    internal sealed record SelbsttestZeile(Vertretung V, Dictionary<string, string> Werte, Dictionary<string, Color> Schrift, Dictionary<string, Color> Hintergrund);

    /// <summary>Selbsttest: alle angezeigten Zeilen (ohne Filter „Offene Vertretungen“/„Kollisionen“) für ein Datum.</summary>
    internal List<SelbsttestZeile> SelbsttestZeilen(DateOnly? datum = null)
    {
        if (_offen.Checked || _kollisionen.Checked) { _offen.Checked = _kollisionen.Checked = false; }
        if (datum is { } dt && (Von != dt || Bis != dt)) DatumGewechselt(dt);
        Neuaufbau(true);
        var res = new List<SelbsttestZeile>();
        foreach (DataGridViewRow r in _g.Rows)
        {
            if (r.Tag is not Vertretung v) continue;
            var werte = new Dictionary<string, string>();
            var schrift = new Dictionary<string, Color>();
            var hinten = new Dictionary<string, Color>();
            foreach (DataGridViewColumn c in _g.Columns)
            {
                var stil = new DataGridViewCellStyle(r.Cells[c.Index].InheritedStyle);
                var e = new DataGridViewCellFormattingEventArgs(c.Index, r.Index, r.Cells[c.Index].Value, typeof(string), stil);
                Formatieren(_g, e);
                werte[c.Name] = (e.Value ?? "").ToString()!.Replace("\n", "");
                schrift[c.Name] = e.CellStyle!.ForeColor;
                hinten[c.Name] = e.CellStyle.BackColor;
            }
            res.Add(new SelbsttestZeile(v, werte, schrift, hinten));
        }
        return res;
    }

    /// <summary>Selbsttest: Zeile einer Vertretung wählen und die Schaltfläche „Entfall“ der Symbolleiste klicken.</summary>
    internal void SelbsttestEntfallKnopf(int vertretungId)
    {
        var r = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(x => x.Tag is Vertretung v && v.Id == vertretungId)
                ?? throw new InvalidOperationException($"Vertretung {vertretungId} steht nicht in der Liste.");
        _g.ClearSelection();
        r.Selected = true;
        _g.CurrentCell = r.Cells["Nr"];
        static IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(k => Alle(k).Prepend(k));
        var knopf = Alle(this).OfType<ToolStrip>().SelectMany(t => t.Items.OfType<ToolStripItem>()).FirstOrDefault(i => i.Text == "Entfall")
                    ?? throw new InvalidOperationException("Schaltfläche „Entfall“ fehlt in der Symbolleiste.");
        knopf.PerformClick();
    }

    /// <summary>Selbsttest: Wert in eine Zelle eintippen und die Zelle verlassen (z. B. Kurzname des Vertreters).</summary>
    internal void SelbsttestEingeben(int vertretungId, string spalte, string wert)
    {
        var r = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(x => x.Tag is Vertretung v && v.Id == vertretungId)
                ?? throw new InvalidOperationException($"Vertretung {vertretungId} steht nicht in der Liste.");
        _g.ClearSelection();
        r.Selected = true;
        _g.CurrentCell = r.Cells[spalte];
        _wertVorher = r.Cells[spalte].Value?.ToString()?.Trim() ?? "";
        _g.CurrentCell.Value = wert;
        ZelleGeaendert(_g, new DataGridViewCellEventArgs(_g.CurrentCell.ColumnIndex, _g.CurrentCell.RowIndex));
    }

    /// <summary>Selbsttest: die Liste (für Tasten und Rechtsklick wie vom Benutzer).</summary>
    internal DataGridView SelbsttestTabelle => _g;

    /// <summary>
    /// Selbsttest: Zelle einer Vertretung wählen, in den sichtbaren Bereich rollen und ihre Mitte (Koordinaten der Liste) liefern,
    /// z. B. für einen echten Rechtsklick; null, wenn die Vertretung nicht in der Liste steht.
    /// </summary>
    internal Point? SelbsttestZelle(int vertretungId, string spalte)
    {
        var r = _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(x => x.Tag is Vertretung v && v.Id == vertretungId);
        if (r is null || _g.Columns[spalte] is not { Visible: true } c) return null;
        _g.ClearSelection();
        _g.CurrentCell = r.Cells[c.Index];
        r.Selected = true;
        if (!r.Displayed) _g.FirstDisplayedScrollingRowIndex = r.Index;
        var rect = _g.GetCellDisplayRectangle(c.Index, r.Index, true);
        return rect.Width < 4 || rect.Height < 4 ? null : new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
    }

    /// <summary>Selbsttest: Einträge der Auswahlliste einer Spalte (z. B. „Vertreter“).</summary>
    internal List<string> SelbsttestAuswahl(string spalte) =>
        _g.Columns[spalte] is DataGridViewComboBoxColumn cb ? cb.Items.Cast<object>().Select(x => x.ToString() ?? "").ToList() : new();
}
