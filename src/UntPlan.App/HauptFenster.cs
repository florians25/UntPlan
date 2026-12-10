using UntPlan.App.Dialoge;
using UntPlan.App.Fenster;
using UntPlan.App.Steuerelemente;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Planung;

namespace UntPlan.App;

/// <summary>Hauptfenster: Menüband (Ribbon), Schnellzugriff, MDI-Arbeitsbereich, Eingabeassistent, Statuszeile.</summary>
public sealed partial class HauptFenster : Form
{
    private readonly Ribbon _ribbon = new();
    private readonly ToolStrip _schnell = new();
    private readonly ToolStripLabel _logoKnopf = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, Image = Symbole.LogoKlein.ToBitmap(), ImageScaling = ToolStripItemImageScaling.None, AutoToolTip = false, ToolTipText = "UntPlan" };
    private readonly ToolStripLabel _titelLabel = new() { Alignment = ToolStripItemAlignment.Right, ForeColor = Color.White, Font = Ui.SchriftFett, Margin = new Padding(0, 1, 12, 2) };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusLinks = new("Mit F1 erhalten Sie Hilfe.");
    private readonly ToolStripStatusLabel _statusMitte = new() { Spring = true };
    private readonly ToolStripStatusLabel _statusRechts = new();
    // Vertretungsmodus wie auf den Vorbild-Bildschirmfotos (1916 px): Hilfehinweis links (dehnbar), „Vertr.“ ab x 1089 in einem
    // 685 px breiten Feld, dann die Felder „DE“ (32 px) und „Vertretung“ (98 px) vor dem Größengriff
    private readonly ToolStripStatusLabel _statusSprache = new("DE") { AutoSize = false, Width = 31, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
    private readonly ToolStripStatusLabel _statusModus = new("Vertretung") { AutoSize = false, Width = 119, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
    /// <summary>Updateanzeige (GitHub-Releases) mit Hinweis rechts in der Statusleiste.</summary>
    internal Updateanzeige Updates { get; }
    private readonly Eingabeassistent _assistent;
    private readonly Splitter _assistentSplitter = new() { Dock = DockStyle.Right, Width = 4 };

    public HauptFenster(string? datei)
    {
        AppZustand.Haupt = this;
        Text = "UntPlan";
        Font = Ui.Schrift;
        IsMdiContainer = true;
        MinimumSize = new Size(1000, 640);
        FensterlageWiederherstellen();
        KeyPreview = true;
        Icon = Symbole.Logo;

        _schnell.GripStyle = ToolStripGripStyle.Hidden;
        _schnell.Renderer = new LeistenRenderer { Band = () => _ribbon.KontextBand is { Width: > 0 } b ? new Rectangle(_ribbon.Left + b.X - _schnell.Left, 0, b.Width, _schnell.Height) : Rectangle.Empty };
        _schnell.BackColor = Ui.Titel;
        _schnell.Padding = new Padding(4, 2, 4, 2);
        _schnell.ImageScalingSize = new Size(16, 16);
        _schnell.Items.AddRange(new ToolStripItem[]
        {
            // UntPlan-Logo oben links wie in allen Fenstern
            _logoKnopf,
            SKnopf("Neu", "neu", Neu), SKnopf("Öffnen", "oeffnen", Oeffnen), SKnopf("Speichern (Strg+S)", "speichern", () => Speichern()),
            new ToolStripSeparator(), SKnopf("Rückgängig (Strg+Z)", "rueckgaengig", () => Ui.Rueckgaengig()),
            SKnopf("Wiederholen (Strg+Y)", "wiederholen", () => Ui.Rueckgaengig(wiederherstellen: true)), new ToolStripSeparator(),
            SKnopf("Drucken", "drucken", () => Drucken(false)), SKnopf("Seitenansicht", "vorschau", () => Drucken(true)), _excelKnopf,
            SKnopf("Element-Rollup", "rollup", () => ElementRollup.Zeigen()), new ToolStripSeparator(),
            WebKnopf(), new ToolStripSeparator(),
            SKnopf("Stunden- / Vertretungsplanung umschalten (Strg+Umschalt+V)", "vertretungsmodus", VertretungsmodusUmschalten),
            _titelLabel,
        });
        Updates = new Updateanzeige(this);
        _status.Items.AddRange(new ToolStripItem[] { _statusLinks, _statusMitte, _statusRechts, _statusSprache, _statusModus, Updates.Label });
        _status.Font = Ui.Schrift;
        // Statusleiste wie im Vorbild (gemessen): 19 Pixel hoch direkt unter dem Rand des Arbeitsbereichs, ohne eigene Linie und
        // ohne Größengriff; Text 7 Pixel unter der Oberkante
        _status.SizingGrip = false;
        _status.AutoSize = false;
        _status.Height = LogicalToDeviceUnits(19);
        _status.Padding = new Padding(1, 1, 0, 0);
        _status.Renderer = new StatusDarstellung();

        _assistent = new Eingabeassistent { Dock = DockStyle.Right, Width = 230, Visible = AppZustand.Einstellungen.AssistentZeigen };
        _assistentSplitter.Visible = _assistent.Visible;

        Controls.Add(_assistentSplitter);
        Controls.Add(_assistent);
        Controls.Add(_ribbon);
        Controls.Add(_schnell);
        Controls.Add(_status);
        foreach (Control c in Controls)
            if (c is MdiClient mdi) mdi.BackColor = Ui.MdiHintergrund;

        RibbonAufbauen();
        KopfVorbereiten();
        ModusVorbereiten();
        KomfortVorbereiten();
        AppZustand.DokumentGewechselt += DokumentAnmelden;
        DokumentAnmelden();

        MultiUser.MultiUserSitzung.ZustandGeaendert += () => { if (!IsDisposed) BeginInvoke(() => DokGeaendert(AenderungsArt.Einstellungen)); };
        Shown += (_, _) =>
        {
            if (Program.Argumente.Any(a => a.Contains('~')) && MultiUser.MultiUserMenue.Befehlszeile(this, Program.Argumente)) return;
            if (datei != null) DateiLaden(datei);
            else if (AppZustand.Einstellungen.LetzteDateiLaden && (ModifierKeys & Keys.Shift) == 0 && AppZustand.Einstellungen.ZuletztGeoeffnet.FirstOrDefault(File.Exists) is { } letzte) DateiLaden(letzte);
            else if (AppZustand.Einstellungen.BegruessungZeigen) BegruessungDialog.Zeigen(this);
            ModusWiederherstellen();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // eigener Programmkopf: Systemrahmen in Standardfarbe lassen (kein farbiger Rand um das Fenster)
        if (!NativerRahmen) Ui.TitelleisteFaerben(this);
        RahmenAnwenden();
    }

    /// <summary>UntPlanWeb aus der obersten Leiste: öffnet das Fenster für den Datenaustausch (Export/Import mit Fortschritt).</summary>
    private ToolStripButton WebKnopf()
    {
        var b = new ToolStripButton("UntPlanWeb", Symbole.Get("web", 16)) { ToolTipText = "UntPlanWeb: Daten exportieren und Rückmeldungen importieren", ForeColor = Color.White, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText };
        b.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(AppZustand.D.Einstellungen.Portal.Adresse) && new UntPlanWebEinstellungenDialog().ShowDialog(this) != DialogResult.OK) return;
            using var d = new UntPlanWebDialog();
            d.ShowDialog(this);
        };
        return b;
    }

    private static ToolStripButton SKnopf(string text, string symbol, Action a)
    {
        var b = new ToolStripButton(Symbole.Get(symbol, 16)) { ToolTipText = text, DisplayStyle = ToolStripItemDisplayStyle.Image };
        b.Click += (_, _) => a();
        return b;
    }

    private Dokument? _angemeldet;

    private void DokumentAnmelden()
    {
        if (_angemeldet != null)
        {
            _angemeldet.Geaendert -= DokGeaendert;
            _angemeldet.Markiert -= TitelAktualisieren;
        }
        _angemeldet = AppZustand.Doc;
        _angemeldet.Geaendert += DokGeaendert;
        _angemeldet.Markiert += TitelAktualisieren;
        DokGeaendert(AenderungsArt.Alles);
    }

    private void TitelAktualisieren()
    {
        if (!IsDisposed) DokGeaendert(AenderungsArt.Einstellungen);
    }

    private void DokGeaendert(AenderungsArt art)
    {
        var d = AppZustand.D;
        var name = AppZustand.Doc.Pfad is null ? "Unbenannt" : Path.GetFileName(AppZustand.Doc.Pfad);
        if (MultiUser.MultiUserSitzung.Aktiv) name = "MultiUser " + MultiUser.MultiUserSitzung.Titel;
        // kein Text oben rechts (wie im Vorbild); Modus, Schule und Periode stehen im Fenstertitel
        _titelLabel.Text = "";
        _titelLabel.Visible = false;
        var nurLesen = AppZustand.Doc.Schreibgeschuetzt && !MultiUser.MultiUserSitzung.Aktiv;
        // Fenstertitel wie im Vorbild 2026: „Vorbild MultiUser 2026 - de_rlp_igs - Testschule DEMO - Stundenplan 2021/2022“
        var produkt = MultiUser.MultiUserSitzung.Aktiv ? "UntPlan MultiUser 2026" : "UntPlan 2026";
        if (MultiUser.MultiUserSitzung.Aktiv) name = MultiUser.MultiUserSitzung.Titel;
        Text = $"{produkt}  -  {name}{(nurLesen ? " [schreibgeschützt]" : "")}{(AppZustand.Doc.IstGeaendert && !MultiUser.MultiUserSitzung.Aktiv ? " *" : "")}  -  {d.Einstellungen.Schulname}  -  Stundenplan {d.Einstellungen.SchuljahrVon.Year}/{d.Einstellungen.SchuljahrBis.Year}";
        _statusMitte.Text = (nurLesen ? "SCHREIBGESCHÜTZT (Datei wird von jemand anderem verwendet) | " : "") + (AppZustand.Vertretungsmodus ? "Vertr." : $"Wertrechnung: {(d.Einstellungen.TagesgenaueWertrechnung ? "tagesgenau" : "alle Wochen zählen")}");
        _statusRechts.Text = $"{d.AktivePeriode.Name} | {d.Klassen.Count} Klassen | {d.Lehrer.Count} Lehrkräfte | {d.Unterrichte.Count} Unterrichte";
        _ribbon.Invalidate();
        _assistent.Aktualisieren();
    }

    // ---------------------------------------------------------------------------------------------
    // Menüband
    // ---------------------------------------------------------------------------------------------

    private static RibbonEintrag E(string text, string symbol, Action? klick, bool gross = false, List<RibbonEintrag?>? menue = null, string hinweis = "", Keys taste = Keys.None) =>
        new() { Text = text, Symbol = symbol, Klick = klick, Gross = gross, Menue = menue, Hinweis = hinweis, Tastenkuerzel = taste };

    /// <summary>
    /// Menü der großen Knöpfe Klassen, Lehrer, Räume, Fächer (Registerkarte Start) wie im Handbuch: Stammdaten | Unterricht, Alle Unterrichte |
    /// Stundenpläne (Hoch- und Querformat, Übersicht, die Formate mit „im Menü“) | Zeitwünsche (u. a.) | Fenstergruppe.
    /// </summary>
    private List<RibbonEintrag?> ElementMenue(ElementTyp typ)
    {
        var (mehrzahl, planName, symbol) = typ switch
        {
            ElementTyp.Klasse => ("Klassen", "Klassenplan", "klassen"),
            ElementTyp.Lehrer => ("Lehrer", "Lehrerplan", "lehrer"),
            ElementTyp.Raum => ("Räume", "Raumplan", "raeume"),
            _ => ("Fächer", "Fachplan", "faecher"),
        };
        var stamm = typ switch { ElementTyp.Klasse => "st:Klasse", ElementTyp.Lehrer => "st:Lehrer", ElementTyp.Raum => "st:Raum", _ => "st:Fach" };
        var liste = new List<RibbonEintrag?>
        {
            E("Stammdaten", symbol, () => Oeffnen<StammdatenFenster>(stamm, () => new StammdatenFenster(typ))),
        };
        if (typ != ElementTyp.Raum)
        {
            liste.Add(null);
            var uSchluessel = typ switch { ElementTyp.Klasse => "u:Klasse", ElementTyp.Lehrer => "u:Lehrer", _ => "u:Fach" };
            liste.Add(E("Unterricht", "unterricht", () => Oeffnen<UnterrichtFenster>(uSchluessel, () => new UnterrichtFenster(typ))));
            if (typ == ElementTyp.Klasse) liste.Add(E("Alle Unterrichte", "unterricht", () => Oeffnen<UnterrichtFenster>("u:Alle", () => new UnterrichtFenster(ElementTyp.Unterricht))));
        }
        liste.Add(null);
        // Stundenpläne: Hochformat = Einzelplan, Querformat = Übersicht (Elemente als Zeilen); die Formate mit „im Menü“ folgen
        liste.Add(E($"{planName} hoch", "stundenplan", () => StundenplanFenster.Neu(typ, null, false)));
        if (typ != ElementTyp.Fach)
        {
            liste.Add(E($"{mehrzahl} Übersicht quer", "uebersicht", () => new UebersichtFenster(typ).Show()));
            liste.Add(E($"{planName} groß", "stundenplan", () => StundenplanFenster.Neu(typ, null, true)));
        }
        if (typ == ElementTyp.Klasse) liste.Add(E($"{mehrzahl} HTML", "html", InfoStundenplan));
        foreach (var f in AppZustand.D.Formate.Where(f => f.Typ == typ && f.ImMenue))
        {
            var format = f;
            liste.Add(E(f.Name, "stundenplan", () => StundenplanFenster.Neu(format.Typ, null, format.Gross, format.Klein).FormatSetzen(format.Name)));
        }
        liste.Add(null);
        switch (typ)
        {
            case ElementTyp.Lehrer:
                liste.Add(E("Zeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Lehrer, null)));
                break;
            case ElementTyp.Raum:
                liste.Add(E("Raumgruppen", "raeume", () => Oeffnen<StammdatenFenster>("st:Raumgruppe", () => new StammdatenFenster(ElementTyp.Raumgruppe))));
                liste.Add(E("Gänge", "pausenaufsicht", () => Oeffnen<StammdatenFenster>("st:Gang", () => new StammdatenFenster(ElementTyp.Gang))));
                liste.Add(E("Zeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Raum, null)));
                break;
            case ElementTyp.Klasse:
                liste.Add(E("Schüler", "schueler", () => Oeffnen<StammdatenFenster>("st:Schueler", () => new StammdatenFenster(ElementTyp.Schueler))));
                liste.Add(E("Zeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Klasse, null)));
                break;
            default:
                liste.Add(E("Zeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Fach, null)));
                break;
        }
        liste.Add(null);
        liste.Add(E("Fenstergruppe", "uebersicht", null, menue: new()
        {
            E("Standard-Fenstergruppe", "uebersicht", StandardFenster),
            E("Fensteranordnungen…", "uebersicht", FensteranordnungMenue),
        }));
        return liste;
    }

    private void RibbonAufbauen()
    {
        _ribbon.DateiMenue.AddRange(new RibbonEintrag?[]
        {
            E("Neu…", "neu", Neu, taste: Keys.Control | Keys.N),
            E("Öffnen…", "oeffnen", Oeffnen, taste: Keys.Control | Keys.O),
            E("Zuletzt geöffnet", "oeffnen", null, menue: new List<RibbonEintrag?>()),
            null,
            E("Speichern", "speichern", () => Speichern(), taste: Keys.Control | Keys.S),
            E("Speichern unter…", "speichern", () => Speichern(true)),
            null,
            E("Import/Export", "import", null, menue: ImportExportMenue()),
            E("Web-Portal…", "web", () => new PortalDialog().ShowDialog(this)),
            E("MultiUser (Datenbank)", "datenbank", null, menue: MultiUserMenue()),
            E("UntPlanWeb", "web", null, menue: new()
            {
                E("Datenaustausch mit UntPlanWeb…", "web", () => new UntPlanWebDialog().ShowDialog(this)),
                E("Paket als Datei exportieren (JSON)…", "export", UntPlanWebDatei),
                E("Einstellungen…", "einstellungen", () => new UntPlanWebEinstellungenDialog().ShowDialog(this)),
            }),
            null,
            E("Drucken…", "drucken", () => Drucken(false), taste: Keys.Control | Keys.P),
            E("Seitenansicht…", "vorschau", () => Drucken(true)),
            null,
            E("Beispielschule öffnen", "klassen", BeispielOeffnen),
            E("Beenden", "loeschen", Close),
        });
        ZuletztAktualisieren();

        var start = _ribbon.Seite("Start");
        var g = Gruppe(start, "Übersicht");
        // Menüs werden beim Aufklappen neu erzeugt (Stundenplanformate mit „im Menü“)
        foreach (var (text, symbol, typ) in new[] { ("Klassen", "klassen", ElementTyp.Klasse), ("Lehrer", "lehrer", ElementTyp.Lehrer), ("Räume", "raeume", ElementTyp.Raum), ("Fächer", "faecher", ElementTyp.Fach) })
            g.Eintraege.Add(new RibbonEintrag { Text = text, Symbol = symbol, Gross = true, Menue = ElementMenue(typ), MenueErzeugen = () => ElementMenue(typ) });
        g = Gruppe(start, "Planungswerkzeuge");
        g.Eintraege.Add(E("Diagnose", "diagnose", () => Oeffnen<DiagnoseFenster>("diag", () => new DiagnoseFenster()), menue: new()
        {
            E("Stundenplan-Diagnose", "diagnose", () => Oeffnen<DiagnoseFenster>("diag", () => new DiagnoseFenster())),
            E("Kommentar-Übersicht", "kommentar", () => Oeffnen<KommentarUebersicht>("komm", () => new KommentarUebersicht())),
        }));
        g.Eintraege.Add(E("Gewichtung", "gewichtung", () => new GewichtungDialog().ShowDialog(this)));
        g.Eintraege.Add(E("Optimierung", "optimierung", () => OptimierungDialog.Starten(this)));
        g.Eintraege.Add(E("Planen", "planen", null, true, new()
        {
            E("Stunden mit der Hand verplanen", "stundenplan", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, false)),
            E("Alle Stunden entplanen", "loeschen", AlleEntplanen),
            E("Alle Stunden fixieren", "fixieren", () => AlleFixieren(true)),
            E("Alle Fixierungen aufheben", "fixieren", () => AlleFixieren(false)),
            null,
            E("Tauschvorschläge", "tausch", () => Ui.Info("Tauschvorschläge erhalten Sie im Stundenplanfenster einer Klasse über die Schaltfläche <Tauschvorschläge>.")),
        }));
        g.Eintraege.Add(E("Perioden", "perioden", () => new PeriodenDialog().ShowDialog(this), true));
        g = Gruppe(start, "Schule");
        g.Eintraege.Add(E("Abteilungen", "abteilungen", () => Oeffnen<StammdatenFenster>("st:Abteilung", () => new StammdatenFenster(ElementTyp.Abteilung)), true));
        g.Eintraege.Add(E("Einstellungen", "einstellungen", null, true, new()
        {
            E("Einstellungen", "einstellungen", () => new EinstellungenDialog().ShowDialog(this)),
            E("Zeitraster", "zeitraster", () => new ZeitrasterDialog().ShowDialog(this)),
            E("Ferien", "ferien", () => Oeffnen<FerienFenster>("ferien", () => new FerienFenster())),
            null,
            E("Eingabeassistent ein/aus", "assistent", AssistentUmschalten),
            E("Startbildschirm", "info", () => BegruessungDialog.Zeigen(this)),
        }));
        g.Eintraege.Add(E("Hilfethemen", "hilfe", null, true, new()
        {
            E("Hilfe (F1)", "hilfe", () => HilfeFenster.Zeigen("")),
            E("Handbuch: Erste Schritte", "hilfe", () => HilfeFenster.Zeigen("Eingabeassistent")),
            null,
            E("Nach Updates suchen", "info", () => Updates.JetztPruefen()),
            E("Über UntPlan", "info", () => Ui.Info($"UntPlan {Updates.Version}\nStundenplan- und Vertretungsplanung für Schulen in Nordrhein-Westfalen.\n\nAlle Daten werden lokal in der Schuldatei (*.up) gespeichert.\n\nSymbole: „Farm-Fresh Web Icons“ von FatCow (fatcow.com/free-icons), Lizenz CC BY 3.0.\nAndockleisten: Krypton Suite (github.com/Krypton-Suite), Lizenz BSD 3-Clause.\nLizenztexte im Programmordner unter „Lizenzen“." +
                (Updates.Stand is { UpdateVerfuegbar: true } u ? $"\n\nNeue Version verfügbar: {u.Neueste} (Hilfethemen → Nach Updates suchen)" : ""), "Über UntPlan")),
        }));
        g.Eintraege.Add(E("MultiUser", "datenbank", null, true, MultiUserMenue(), hinweis: "Gemeinsame Datenbank für mehrere Benutzer (SQLite, SQL Server, MySQL, Access)"));
        g = Gruppe(start, "Module");
        g.Eintraege.Add(new RibbonEintrag { Text = "Vertretungsplanung", Symbol = "vertretungsmodus", Klick = VertretungsmodusUmschalten, Gross = true, ImmerGross = true, Gedrueckt = () => AppZustand.Vertretungsmodus, Hinweis = "Vertretungsmodus ein/aus (Strg+Umschalt+V): eigene Fenster, grüne Oberfläche", Tastenkuerzel = Keys.Control | Keys.Shift | Keys.V });
        g.Eintraege.Add(E("Info-Stundenplan", "infostundenplan", InfoStundenplan));
        g.Eintraege.Add(E("Pausenaufsichten", "pausenaufsicht", () => Oeffnen<PausenaufsichtFenster>("pause", () => new PausenaufsichtFenster())));
        g.Eintraege.Add(E("Kalender / Ferien", "kalender", () => Oeffnen<FerienFenster>("ferien", () => new FerienFenster())));
        g.Eintraege.Add(E("Unterrichtsplanung", "wertrechnung", () => Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster())));
        g.Eintraege.Add(E("Kursplanung", "kurs", () => Oeffnen<KursplanungFenster>("kurs", () => new KursplanungFenster())));
        g.Eintraege.Add(E("Web-Portal", "web", () => new PortalDialog().ShowDialog(this)));
        g = Gruppe(start, "Werkzeuge");
        g.Eintraege.Add(E("Berichte", "drucken", null, menue: new()
        {
            E("Listenauswahl…", "uebersicht", () => ListenauswahlOeffnen(), hinweis: "Alle Berichte und Listen nach Gruppen: Übersichten, Stundenplan, Unterricht, Pausenaufsichten, Vertretungsplanung, Klausuren"),
            null,
            E("Stundenpläne drucken…", "drucken", () => DruckauswahlDialog.Stundenplaene(this, ElementTyp.Klasse)),
            E("Lehrerpläne drucken…", "drucken", () => DruckauswahlDialog.Stundenplaene(this, ElementTyp.Lehrer)),
            E("Raumpläne drucken…", "drucken", () => DruckauswahlDialog.Stundenplaene(this, ElementTyp.Raum)),
            E("Vertretungsplan (HTML)…", "vertretung", () => VertretungenFenster.HtmlAusgabe(AppZustand.Datum, 2, false)),
            // Handbuch S. 23–24: Listenauswahl „Vertretungs-Abrechnung“ (Zeitraum: Schuljahr bis heute)
            E("Vertretungs-Abrechnung…", "wertrechnung", () => StatistikBerichte.Starten(this, StatistikBerichte.Abrechnung, AppZustand.D.Einstellungen.SchuljahrVon, AppZustand.Datum)),
            null,
            E("Berichts-Einstellungen…", "einstellungen", () => BerichtseinstellungenDialog.Zeigen(this), hinweis: "Kopf- und Fußzeile aller Berichte, Drucknamen"),
        }));
        g.Eintraege.Add(E("Element-Rollup", "rollup", () => ElementRollup.Zeigen()));
        g.Eintraege.Add(E("Vergleichsmodus", "suchen", () => VergleichDialog.Zeigen(this)));
        g = Gruppe(start, "Fenster");
        g.Eintraege.Add(E("Standard-Fenstergruppe", "uebersicht", StandardFenster));
        g.Eintraege.Add(E("Fensteranordnungen", "uebersicht", FensteranordnungMenue, hinweis: "Eigene Fensteranordnungen speichern, laden und löschen"));
        g.Eintraege.Add(E("Überlappend", "uebersicht", () => LayoutMdi(MdiLayout.Cascade)));
        g.Eintraege.Add(E("Nebeneinander", "uebersicht", () => LayoutMdi(MdiLayout.TileVertical)));
        g.Eintraege.Add(E("Untereinander", "uebersicht", () => LayoutMdi(MdiLayout.TileHorizontal)));
        g.Eintraege.Add(E("Alle schließen", "loeschen", AlleSchliessen));

        var eingabe = _ribbon.Seite("Dateneingabe");
        g = Gruppe(eingabe, "Stammdaten");
        g.Eintraege.Add(E("Klassen", "klassen", () => Oeffnen<StammdatenFenster>("st:Klasse", () => new StammdatenFenster(ElementTyp.Klasse)), true));
        g.Eintraege.Add(E("Lehrer", "lehrer", () => Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer)), true));
        g.Eintraege.Add(E("Räume", "raeume", () => Oeffnen<StammdatenFenster>("st:Raum", () => new StammdatenFenster(ElementTyp.Raum)), true));
        g.Eintraege.Add(E("Fächer", "faecher", () => Oeffnen<StammdatenFenster>("st:Fach", () => new StammdatenFenster(ElementTyp.Fach)), true));
        g = Gruppe(eingabe, "Spezielle Daten");
        g.Eintraege.Add(E("Raumgruppen", "raeume", () => Oeffnen<StammdatenFenster>("st:Raumgruppe", () => new StammdatenFenster(ElementTyp.Raumgruppe))));
        g.Eintraege.Add(E("Gänge", "pausenaufsicht", () => Oeffnen<StammdatenFenster>("st:Gang", () => new StammdatenFenster(ElementTyp.Gang))));
        g.Eintraege.Add(E("Abteilungen", "abteilungen", () => Oeffnen<StammdatenFenster>("st:Abteilung", () => new StammdatenFenster(ElementTyp.Abteilung))));
        g.Eintraege.Add(E("Abwesenheitsgründe", "abwesenheit", () => Oeffnen<StammdatenFenster>("st:Grund", () => new StammdatenFenster(ElementTyp.Abwesenheitsgrund))));
        g.Eintraege.Add(E("Schüler", "schueler", () => Oeffnen<StammdatenFenster>("st:Schueler", () => new StammdatenFenster(ElementTyp.Schueler))));
        g.Eintraege.Add(E("Unterrichtsgruppen", "perioden", () => FensterOeffnen("ugruppen")));
        g.Eintraege.Add(E("Bereitschaftsplanung", "bereitschaft", () => FensterOeffnen("bereitplan")));
        g.Eintraege.Add(E("Stundentafel", "wertrechnung", () => Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(2))));
        g = Gruppe(eingabe, "Unterricht");
        g.Eintraege.Add(E("Klassen", "unterricht", () => Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)), true));
        g.Eintraege.Add(E("Lehrer", "unterricht", () => Oeffnen<UnterrichtFenster>("u:Lehrer", () => new UnterrichtFenster(ElementTyp.Lehrer)), true));
        g.Eintraege.Add(E("Fächer", "unterricht", () => Oeffnen<UnterrichtFenster>("u:Fach", () => new UnterrichtFenster(ElementTyp.Fach))));
        g.Eintraege.Add(E("Alle Unterrichte", "unterricht", () => Oeffnen<UnterrichtFenster>("u:Alle", () => new UnterrichtFenster(ElementTyp.Unterricht))));
        g.Eintraege.Add(E("Stammdatenformate", "einstellungen", () => Oeffnen<StammdatenformateFenster>("stammformate", () => new StammdatenformateFenster())));
        g = Gruppe(eingabe, "Zeit");
        g.Eintraege.Add(E("Zeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Lehrer, null), true));
        g.Eintraege.Add(E("Zeitraster", "zeitraster", () => new ZeitrasterDialog().ShowDialog(this)));
        g.Eintraege.Add(E("Ferien", "ferien", () => Oeffnen<FerienFenster>("ferien", () => new FerienFenster())));
        g.Eintraege.Add(E("Schuljahr", "kalender", () => new EinstellungenDialog().ShowDialog(this)));
        g = Gruppe(eingabe, "Hilfsmittel");
        g.Eintraege.Add(E("Eingabeassistent", "assistent", AssistentUmschalten, true));
        g.Eintraege.Add(E("Kommentare", "kommentar", () => Oeffnen<KommentarUebersicht>("komm", () => new KommentarUebersicht())));
        g.Eintraege.Add(E("Import/Export", "import", null, menue: ImportExportMenue()));
        g.Eintraege.Add(E("BAL-Import", "import", BalImportieren, hinweis: "Stundenplan aus einer WILLI2-BAL-Datei übernehmen"));

        var planung = _ribbon.Seite("Planung");
        g = Gruppe(planung, "Manuelles Planen");
        g.Eintraege.Add(E("Planen", "planen", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, false), true, hinweis: "Stundenplan öffnen und Stunden per Drag & Drop verplanen"));
        g.Eintraege.Add(E("Tauschvorschläge", "tausch", () => StundenplanFenster.AktivesOderNeu()?.TauschvorschlaegeZeigen(), true));
        g.Eintraege.Add(E("Raum zuordnen", "raumzuordnen", () => StundenplanFenster.AktivesOderNeu()?.RaumZuordnen(), true));
        // Handbuch S. 120: Planung | Planungsdialog bzw. Planungs-Stundenplan
        g.Eintraege.Add(E("Planungsdialog", "planen", () => PlanungsdialogFenster.Zeigen(), hinweis: "Stecktafel mit Klassen, Lehrern und Räumen, Tauschketten, Lupe"));
        g.Eintraege.Add(E("Planungs-Stundenplan", "stundenplan", () => PlanungsdialogFenster.PlanungsStundenplan()));
        g = Gruppe(planung, "Stundenpläne");
        g.Eintraege.Add(E("Klassen", "klassen", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, false)));
        g.Eintraege.Add(E("Lehrer", "lehrer", () => StundenplanFenster.Neu(ElementTyp.Lehrer, null, false)));
        g.Eintraege.Add(E("Räume", "raeume", () => StundenplanFenster.Neu(ElementTyp.Raum, null, false)));
        g = Gruppe(planung, "Werkzeuge");
        g.Eintraege.Add(E("Diagnose", "diagnose", () => Oeffnen<DiagnoseFenster>("diag", () => new DiagnoseFenster()), true));
        g.Eintraege.Add(E("Gewichtung", "gewichtung", () => new GewichtungDialog().ShowDialog(this), true));
        g.Eintraege.Add(E("Optimierung", "optimierung", () => OptimierungDialog.Starten(this), true));
        g.Eintraege.Add(E("Optimierte Pläne", "optimierung", () => OptimierungDialog.OptimiertePlaene(this), hinweis: "Pläne der letzten Optimierung dieser Sitzung"));
        g.Eintraege.Add(E("Totaldiagnose", "diagnose", () => Oeffnen<TotaldiagnoseFenster>("totaldiag", () => new TotaldiagnoseFenster())));
        g.Eintraege.Add(E("CCC-Analyse", "diagnose", () => Oeffnen<CccFenster>("ccc", () => new CccFenster())));
        g.Eintraege.Add(E("Lehrerteams", "lehrer", () => Lehrerteamliste.Zeigen(this, false)));
        g.Eintraege.Add(E("Unterrichtsfolgen", "unterricht", () => Oeffnen<UnterrichtsfolgenFenster>("ufolgen", () => new UnterrichtsfolgenFenster())));
        g.Eintraege.Add(E("Alle Stunden entplanen", "loeschen", AlleEntplanen));
        g.Eintraege.Add(E("Unterrichtszeitwünsche", "zeitwunsch", () => ZeitwuenscheFenster.Zeigen(ElementTyp.Unterricht, null)));
        g.Eintraege.Add(E("Fixierter/Ignorierter Unterricht", "fixieren", () => Oeffnen<FixierterUnterrichtFenster>("fixiert", () => new FixierterUnterrichtFenster()), hinweis: "Alle fixierten bzw. ignorierten Unterrichte mit der Ebene der Fixierung; Fixierungen lösen"));
        g.Eintraege.Add(E("Perioden", "perioden", () => new PeriodenDialog().ShowDialog(this)));

        // Registerkarte Stundenpläne wie im Handbuch (Kap. 6.4): Einzelpläne | Übersichtspläne | Stundenplanformate | Ausgabe
        var plaene = _ribbon.Seite("Stundenpläne");
        g = Gruppe(plaene, "Einzelpläne");
        g.Eintraege.Add(E("Hochformat", "stundenplan", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, false), true, new()
        {
            E("Klassenplan", "klassen", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, false)),
            E("Lehrerplan", "lehrer", () => StundenplanFenster.Neu(ElementTyp.Lehrer, null, false)),
            E("Raumplan", "raeume", () => StundenplanFenster.Neu(ElementTyp.Raum, null, false)),
            E("Fachplan", "faecher", () => StundenplanFenster.Neu(ElementTyp.Fach, null, false)),
        }, "Einzelplan eines Elements (Wochentage oben)"));
        g.Eintraege.Add(E("Groß", "stundenplan", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, true), true, new()
        {
            E("Klassenplan groß", "klassen", () => StundenplanFenster.Neu(ElementTyp.Klasse, null, true)),
            E("Lehrerplan groß", "lehrer", () => StundenplanFenster.Neu(ElementTyp.Lehrer, null, true)),
            E("Raumplan groß", "raeume", () => StundenplanFenster.Neu(ElementTyp.Raum, null, true)),
        }, "Einzelplan im großen Format"));
        g = Gruppe(plaene, "Übersichtspläne");
        g.Eintraege.Add(E("Querformat", "uebersicht", () => new UebersichtFenster(ElementTyp.Klasse).Show(), true, new()
        {
            E("Klassen Übersicht quer", "klassen", () => new UebersichtFenster(ElementTyp.Klasse).Show()),
            E("Lehrer Übersicht quer", "lehrer", () => new UebersichtFenster(ElementTyp.Lehrer).Show()),
            E("Räume Übersicht quer", "raeume", () => new UebersichtFenster(ElementTyp.Raum).Show()),
        }, "Übersichtsplan: Elemente als Zeilen, Tage und Stunden als Spalten"));
        g.Eintraege.Add(E("Stundenlisten", "klausur", () => new StundenlisteFenster().Show(), true, new()
        {
            E("Stundenliste Klassen", "klassen", () => new StundenlisteFenster().Show()),
            E("Stundenliste Lehrer", "lehrer", () => new StundenlisteFenster(true).Show()),
        }, "Stundenplan in Listenform, nach Klassen oder Lehrkräften sortiert"));
        g = Gruppe(plaene, "Formate");
        g.Eintraege.Add(E("Stundenplanformate", "einstellungen", () => Oeffnen<StundenplanformateFenster>("formate", () => new StundenplanformateFenster()), true, hinweis: "Formate / Stundenpläne: Name, Langname, Standard, im Menü"));
        g = Gruppe(plaene, "Ausgabe");
        g.Eintraege.Add(E("Drucken", "drucken", () => DruckauswahlDialog.Stundenplaene(this, ElementTyp.Klasse), true));
        g.Eintraege.Add(E("Info-Stundenplan (HTML)", "html", InfoStundenplan, true));
        g.Eintraege.Add(E("iCalendar", "kalender", ICalExport, true));

        var kurs = _ribbon.Seite("Kursplanung");
        g = Gruppe(kurs, "Kursplanung");
        g.Eintraege.Add(E("Kurse & Bänder", "kurs", () => Oeffnen<KursplanungFenster>("kurs", () => new KursplanungFenster()), true));
        g.Eintraege.Add(E("Schüler", "schueler", () => Oeffnen<StammdatenFenster>("st:Schueler", () => new StammdatenFenster(ElementTyp.Schueler)), true));
        g.Eintraege.Add(E("Schüler importieren", "import", ImportSchueler, true));

        // Reiter wie im Vorbild (Bild 308): auch im Vertretungsmodus Planung, Kursplanung und Module, „Vertretungsplanung“ ganz rechts
        var module = _ribbon.Seite("Module");
        g = Gruppe(module, "Unterrichtsplanung und Wertrechnung");
        g.Eintraege.Add(E("Lehrer Soll/Ist", "wertrechnung", () => Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(0)), true));
        g.Eintraege.Add(E("Unterrichts-Matrix", "uebersicht", () => Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(1)), true));
        g.Eintraege.Add(E("Stundentafel", "unterricht", () => Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(2)), true));
        g.Eintraege.Add(E("Wochenwerte", "wertrechnung", () => Oeffnen("wochenwerte", () => new WochenwerteFenster()), true, hinweis: "Je Kalenderwoche geplant, verplant, gehalten, Entfälle, Vertretungen, Sondereinsätze eines Lehrers"));
        g = Gruppe(module, "Weitere Module");
        // Handbuch Kap. 3.1: Vertretungsmodus über Module | Vertretungsplanung ein- und ausschalten
        g.Eintraege.Add(E("Vertretungs-planung", "vertretungsmodus", VertretungsmodusUmschalten, true));
        g.Eintraege.Add(E("Mehrwochen / Perioden", "perioden", () => new PeriodenDialog().ShowDialog(this), true));
        g.Eintraege.Add(E("Bereitschafts-planung", "bereitschaft", () => FensterOeffnen("bereitplan"), true));
        g.Eintraege.Add(E("Unterrichts-gruppen", "perioden", () => FensterOeffnen("ugruppen"), true, hinweis: "A/B-Wochen und weitere Wochenzyklen"));
        g.Eintraege.Add(E("Abteilungsplanung", "abteilungen", null, true, new()
        {
            E("Abteilungen", "abteilungen", () => Oeffnen<StammdatenFenster>("st:Abteilung", () => new StammdatenFenster(ElementTyp.Abteilung))),
            E("Abteilungsdatei exportieren…", "export", AbteilungExportieren),
            E("Abteilungsdatei zusammenführen…", "import", AbteilungZusammenfuehren),
        }));
        g.Eintraege.Add(E("Web-Portal", "web", () => new PortalDialog().ShowDialog(this), true));
        g.Eintraege.Add(E("Modulübersicht", "modul", () => ModuleDialog.Zeigen(this), true));

        // Dialogstarter in den Gruppenecken (Office-Menüband): öffnen den Einstellungsdialog der Gruppe. Im Vertretungsmodus wie im Vorbild
        // (Bild 308) ohne Dialogstarter.
        void Starter(RibbonSeite seite, string gruppe, Action aktion, string hinweis)
        {
            var gr = seite.Gruppen.First(x => x.Text == gruppe);
            gr.DialogStarter = aktion;
            gr.DialogStarterHinweis = hinweis;
        }
        Starter(start, "Planungswerkzeuge", () => new GewichtungDialog().ShowDialog(this), "Gewichtung der Planungsziele einstellen.");
        Starter(start, "Schule", () => new EinstellungenDialog().ShowDialog(this), "Einstellungen der Schule (Schuljahr, Schulname, Allgemeines).");
        Starter(eingabe, "Zeit", () => new ZeitrasterDialog().ShowDialog(this), "Zeitraster der Schule bearbeiten.");
        Starter(planung, "Werkzeuge", () => new GewichtungDialog().ShowDialog(this), "Gewichtung der Planungsziele einstellen.");
        Starter(plaene, "Ausgabe", () => BerichtseinstellungenDialog.Zeigen(this), "Kopf- und Fußzeile aller Ausdrucke, Drucknamen.");

        VertretungsSeiteAufbauen();
    }

    private static RibbonGruppe Gruppe(RibbonSeite s, string text)
    {
        var g = new RibbonGruppe { Text = text };
        s.Gruppen.Add(g);
        return g;
    }

    private List<RibbonEintrag?> MultiUserMenue() =>
        MultiUser.MultiUserMenue.Eintraege(this).Select(x => (RibbonEintrag?)E(x.Text, x.Symbol, x.Klick)).ToList();

    private List<RibbonEintrag?> ImportExportMenue() => new()
    {
        E("Schild-NRW: Lehrer importieren (CSV)…", "import", () => CsvImport("Lehrer")),
        E("Schild-NRW: Klassen importieren (CSV)…", "import", () => CsvImport("Klassen")),
        E("Schüler importieren (CSV)…", "import", ImportSchueler),
        E("GPU-Dateien importieren (Umstieg)…", "import", GpuImport),
        E("BAL-Datei (WILLI2) importieren…", "import", BalImportieren),
        null,
        E("GPU-Dateien exportieren…", "export", GpuExport),
        E("Info-Stundenplan (HTML)…", "html", InfoStundenplan),
        E("Lehrer-Kalender (iCal)…", "kalender", ICalExport),
        E("Unterrichtsverteilung (CSV)…", "export", UnterrichtCsv),
        null,
        E("Import Vertretungsplanung…", "import", VertretungsimportStarten, hinweis: "Daten der Vertretungsplanung aus einer zweiten Datei übernehmen (auch additiv)"),
        null,
        E("Formate/Fenstergruppen…", "export", () => Dialoge.FormatAustauschDialog.Zeigen(this), hinweis: "Stundenplan- und Stammdatenformate sowie Fenstergruppen exportieren bzw. aus einer anderen Datei importieren"),
    };

    private void ZuletztAktualisieren()
    {
        var eintrag = _ribbon.DateiMenue.FirstOrDefault(x => x?.Text == "Zuletzt geöffnet");
        if (eintrag?.Menue is null) return;
        eintrag.Menue.Clear();
        foreach (var f in AppZustand.Einstellungen.ZuletztGeoeffnet.Where(File.Exists))
        {
            var datei = f;
            eintrag.Menue.Add(E(datei, "oeffnen", () => { if (Verwerfen()) DateiLaden(datei); }));
        }
        if (eintrag.Menue.Count == 0) eintrag.Menue.Add(E("(leer)", "", null));
    }

    // ---------------------------------------------------------------------------------------------
    // Fenster
    // ---------------------------------------------------------------------------------------------

    public static T Oeffnen<T>(string schluessel, Func<T> erzeugen) where T : Form
    {
        var vorhanden = AppZustand.Haupt.MdiChildren.OfType<T>().FirstOrDefault(f => (string?)f.Tag == schluessel);
        if (vorhanden != null)
        {
            if (vorhanden.WindowState == FormWindowState.Minimized) vorhanden.WindowState = FormWindowState.Normal;
            vorhanden.Activate();
            return vorhanden;
        }
        var neu = erzeugen();
        neu.Tag = schluessel;
        neu.Show();
        return neu;
    }

    /// <summary>Anordnung wie in der Abbildung des Handbuchs: Stammdaten, Zeitwünsche, Stundenplan, Unterricht.</summary>
    public void StandardFenster()
    {
        AlleSchliessen();
        var mdi = Controls.OfType<MdiClient>().First().ClientSize;
        var w = mdi.Width;
        var h = mdi.Height;
        var links = (int)(w * 0.36);
        var mitte = (int)(w * 0.36);
        var oben = (int)(h * 0.48);
        var st = Oeffnen<StammdatenFenster>("st:Klasse", () => new StammdatenFenster(ElementTyp.Klasse));
        st.WindowState = FormWindowState.Normal;
        st.Bounds = new Rectangle(0, 0, links, oben);
        var zw = ZeitwuenscheFenster.Zeigen(ElementTyp.Klasse, AppZustand.D.Klassen.FirstOrDefault()?.Id);
        zw.Bounds = new Rectangle(links, 0, mitte, oben);
        var sp = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.FirstOrDefault()?.Id, false);
        sp.Bounds = new Rectangle(links + mitte, 0, w - links - mitte, h);
        var u = Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse));
        u.Bounds = new Rectangle(0, oben, links + mitte, h - oben);
    }

    private void AlleSchliessen()
    {
        foreach (var f in MdiChildren) f.Close();
    }

    public void AssistentUmschalten()
    {
        _assistent.Visible = !_assistent.Visible;
        _assistentSplitter.Visible = _assistent.Visible;
        AppZustand.Einstellungen.AssistentZeigen = _assistent.Visible;
        AppZustand.Einstellungen.Speichern();
    }

    // ---------------------------------------------------------------------------------------------
    // Datei
    // ---------------------------------------------------------------------------------------------

    private bool Verwerfen()
    {
        // im MultiUser-Betrieb wird jede Änderung sofort in die Datenbank geschrieben
        if (MultiUser.MultiUserSitzung.Aktiv) return true;
        if (!AppZustand.Doc.IstGeaendert) return true;
        if (AppZustand.Doc.Schreibgeschuetzt)
        {
            var w = Ui.JaNeinAbbrechen("Die Schuldatei ist schreibgeschützt geöffnet und wurde geändert.\nÄnderungen unter einem anderen Namen speichern?", "UntPlan", owner: this);
            if (w == DialogResult.Cancel) return false;
            return w == DialogResult.No || Speichern(true);
        }
        var r = Ui.JaNeinAbbrechen("Die Schuldatei wurde geändert. Änderungen speichern?", "UntPlan", owner: this);
        if (r == DialogResult.Cancel) return false;
        return r == DialogResult.No || Speichern();
    }

    public void Neu()
    {
        if (!Verwerfen()) return;
        using var dlg = new NeueDateiDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        AlleSchliessen();
        AppZustand.Setzen(new Dokument(dlg.Ergebnis!));
        if (!_assistent.Visible) AssistentUmschalten();
        if (dlg.AssistentStarten) new EinstellungenDialog().ShowDialog(this);
    }

    public void BeispielOeffnen()
    {
        if (!Verwerfen()) return;
        AlleSchliessen();
        AppZustand.Setzen(new Dokument(Demo.Beispielschule()));
        if (AppZustand.Vertretungsmodus) VertretungsStandardFenster(); else StandardFenster();
    }

    public void Oeffnen()
    {
        if (!Verwerfen()) return;
        using var ofd = new OpenFileDialog { Filter = Dokument.DateiFilter, Title = "Schuldatei öffnen", InitialDirectory = Dialoge.Einstellungsseiten.Eingetragen("Datendateien") ?? "" };
        if (ofd.ShowDialog(this) == DialogResult.OK) DateiLaden(ofd.FileName);
    }

    public void DateiLaden(string pfad)
    {
        var alt = AppZustand.Doc;
        Dateisperre? sperre = null;
        try
        {
            var nurLesen = false;
            // dieselbe Datei erneut öffnen: die eigene Sperre weiterverwenden
            if (alt.Sperre is { Aktiv: true } offen && Dateisperre.PfadGleich(offen.Datei, pfad)) sperre = offen;
            else if (!SperreAnfordern(pfad, out sperre, out nurLesen)) return;
            var d = Dokument.Laden(pfad);
            d.Sperre = sperre;
            d.Schreibgeschuetzt = nurLesen;
            AlleSchliessen();
            AppZustand.Setzen(d);
            AppZustand.Einstellungen.Merken(pfad);
            ZuletztAktualisieren();
            // Fensteranordnung des Modus aus der Datei; ältere Dateien ohne Ansicht: Standardanordnung
            if (d.Daten.Ansichtseinstellungen is null || !LayoutWiederherstellen(AppZustand.Vertretungsmodus ? GruppeVertretung : GruppeStundenplan))
            {
                if (AppZustand.Vertretungsmodus) VertretungsStandardFenster(); else StandardFenster();
            }
            if (nurLesen) _statusLinks.Text = "Schreibgeschützt geöffnet. Speichern nur unter anderem Namen möglich.";
        }
        catch (Exception ex)
        {
            if (sperre != null && !ReferenceEquals(sperre, alt.Sperre) && !ReferenceEquals(sperre, AppZustand.Doc.Sperre)) sperre.Freigeben();
            Ui.Fehler(new InvalidOperationException($"Die Datei konnte nicht geöffnet werden:\n{ex.Message}"));
        }
    }

    /// <summary>
    /// Exklusiven Zugriff auf eine Schuldatei anfordern. Wird sie bereits von jemand anderem verwendet, kann sie nur
    /// schreibgeschützt geöffnet werden; die Sperre eines anderen Rechners lässt sich nach Bestätigung aufheben.
    /// Liefert false, wenn der Benutzer abbricht.
    /// </summary>
    private bool SperreAnfordern(string pfad, out Dateisperre? sperre, out bool nurLesen)
    {
        sperre = null;
        nurLesen = false;
        var erg = Dateisperre.Anfordern(pfad, SperrInfo.Aktuell(AppZustand.Benutzer));
        if (erg.Status == SperrStatus.AndererRechner)
        {
            var r = Ui.JaNeinAbbrechen($"{erg.Meldung}\n\nWenn UntPlan dort nicht mehr läuft (z. B. nach einem Absturz), kann die Sperre aufgehoben werden.\n\n" +
                "„Sperre aufheben“ = die Datei bearbeiten\n„Schreibgeschützt öffnen“ = nur lesen\n„Abbrechen“ = nicht öffnen",
                "Datei wird verwendet", MeldungsArt.Warnung, 1, this, "Sperre aufheben", "Schreibgeschützt öffnen");
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.No)
            {
                nurLesen = true;
                return true;
            }
            if (!Ui.Frage($"Sperre von {erg.Inhaber?.Beschreibung} wirklich aufheben?\nArbeitet dort noch jemand mit der Datei, können Änderungen verloren gehen."))
                return false;
            erg = Dateisperre.Aufheben(pfad, SperrInfo.Aktuell(AppZustand.Benutzer));
        }
        switch (erg.Status)
        {
            case SperrStatus.Erhalten:
                sperre = erg.Sperre;
                if (erg.VerwaisteUebernommen) _statusLinks.Text = $"Verwaiste Sperre ({erg.Inhaber?.Beschreibung}) übernommen";
                return true;
            case SperrStatus.NichtMoeglich:
                if (!Ui.Frage($"{erg.Meldung}\n\nDie Datei schreibgeschützt öffnen?")) return false;
                nurLesen = true;
                return true;
            default:
                if (!Ui.OkAbbrechen($"{erg.Meldung}\n\nEs ist immer nur ein schreibender Zugriff möglich. Die Datei schreibgeschützt öffnen?",
                        "Datei wird verwendet", MeldungsArt.Info, this, "Schreibgeschützt öffnen")) return false;
                nurLesen = true;
                return true;
        }
    }

    public bool Speichern(bool unter = false)
    {
        // noch nicht verarbeitete Eingabezeilen der Absenzen zuerst übernehmen, damit sie mitgespeichert werden
        foreach (var abw in MdiChildren.OfType<Fenster.AbwesenheitenFenster>()) abw.EingabeAbschliessen();
        if (MultiUser.MultiUserSitzung.Aktiv)
        {
            if (unter) MultiUser.MultiUserMenue.AlsDateiExportieren(this);
            else Ui.Info("Im MultiUser-Betrieb wird jede Änderung sofort in der Datenbank gespeichert.\nÜber \"Speichern unter\" können Sie die Version als Datei exportieren.", "MultiUser");
            return true;
        }
        var doc = AppZustand.Doc;
        var pfad = doc.Pfad;
        if (doc.Schreibgeschuetzt && !unter)
        {
            if (!Ui.Frage("Die Datei ist schreibgeschützt geöffnet, weil sie von jemand anderem verwendet wird.\nÄnderungen unter einem anderen Namen speichern?")) return false;
            unter = true;
        }
        if (pfad is null || unter)
        {
            using var sfd = new SaveFileDialog { Filter = Dokument.SpeicherFilter, FileName = string.IsNullOrWhiteSpace(doc.Daten.Einstellungen.Schulname) ? "Schule" + Dokument.Dateiendung : doc.Daten.Einstellungen.Schulname + Dokument.Dateiendung };
            if (sfd.ShowDialog(this) != DialogResult.OK) return false;
            pfad = sfd.FileName;
        }
        // neue Zieldatei (neue Datei, „Speichern unter“): erst sperren – nie in eine Datei schreiben, die jemand anderes geöffnet hat
        Dateisperre? neueSperre = null;
        if (doc.Sperre is not { } eigene || !Dateisperre.PfadGleich(eigene.Datei, pfad))
        {
            if (doc.Schreibgeschuetzt && Dateisperre.PfadGleich(pfad, doc.Pfad))
            {
                Ui.Info("Die Datei wird von jemand anderem verwendet. Bitte wählen Sie einen anderen Dateinamen.");
                return false;
            }
            var erg = Dateisperre.Anfordern(pfad, SperrInfo.Aktuell(AppZustand.Benutzer));
            if (erg.Status == SperrStatus.Erhalten) neueSperre = erg.Sperre;
            else if (erg.Status != SperrStatus.NichtMoeglich)
            {
                Ui.Info($"{erg.Meldung}\n\nBitte wählen Sie einen anderen Dateinamen.");
                return false;
            }
        }
        try
        {
            doc.Speichern(pfad);
            if (neueSperre != null)
            {
                var alteSperre = doc.Sperre;
                doc.Sperre = neueSperre;
                alteSperre?.Freigeben();
            }
            doc.Schreibgeschuetzt = false;
            AppZustand.Einstellungen.Merken(pfad);
            ZuletztAktualisieren();
            DokGeaendert(AenderungsArt.Einstellungen);
            return true;
        }
        catch (Exception ex)
        {
            neueSperre?.Freigeben();
            Ui.Fehler(ex);
            return false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Verwerfen()) e.Cancel = true;
        else FensterlageMerken();
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Z when ActiveMdiChild?.ActiveControl is not TextBoxBase:
                Ui.Rueckgaengig();
                return true;
            case Keys.Control | Keys.Y when ActiveMdiChild?.ActiveControl is not TextBoxBase:
                Ui.Rueckgaengig(wiederherstellen: true);
                return true;
            // Vertretungsmodus wie im Handbuch (Kap. 4.3 Datum): Strg+T heute, Strg+M kommender, Strg+G vergangener Schultag
            case Keys.Control | Keys.T when AppZustand.Vertretungsmodus:
                AppZustand.DatumSetzen(DateOnly.FromDateTime(DateTime.Today));
                _ribbon.Invalidate();
                return true;
            case Keys.Control | Keys.T:
                VertretungsFensterOeffnen("vertr");
                return true;
            case Keys.Control | Keys.M when AppZustand.Vertretungsmodus && ActiveMdiChild?.ActiveControl is not TextBoxBase:
            case Keys.Control | Keys.G when AppZustand.Vertretungsmodus && ActiveMdiChild?.ActiveControl is not TextBoxBase:
                AppZustand.DatumSetzen(Kalender.NaechsterUnterrichtstag(AppZustand.D, AppZustand.Datum, (keyData & Keys.KeyCode) == Keys.G ? -1 : 1));
                _ribbon.Invalidate();
                return true;
            case Keys.F1 when ActiveMdiChild is null:
                HilfeFenster.Zeigen("");
                return true;
            // Vertretungsmodus: Planungsdatum ohne Maus blättern (vorheriger/nächster Unterrichtstag) – alle Fenster folgen
            case Keys.Control | Keys.PageUp when AppZustand.Vertretungsmodus:
            case Keys.Control | Keys.PageDown when AppZustand.Vertretungsmodus:
                AppZustand.DatumSetzen(Kalender.NaechsterUnterrichtstag(AppZustand.D, AppZustand.Datum, (keyData & Keys.KeyCode) == Keys.PageUp ? -1 : 1));
                _ribbon.Invalidate();
                return true;
        }
        if (_ribbon.TasteVerarbeiten(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>„Export nach Excel“ der Schnellzugriffsleiste: nur aktiv, wenn das aktive Fenster nach Excel exportieren kann (Handbuch).</summary>
    private readonly ToolStripButton _excelKnopf = ExcelKnopf();

    private static ToolStripButton ExcelKnopf()
    {
        var b = SKnopf("Export nach Excel", "excel", () => { if (AppZustand.Haupt?.ActiveMdiChild is IExcelExport x) ExcelAusgabe.Oeffnen(x); });
        b.Enabled = false;
        return b;
    }

    protected override void OnMdiChildActivate(EventArgs e)
    {
        base.OnMdiChildActivate(e);
        _excelKnopf.Enabled = ActiveMdiChild is IExcelExport;
    }

    private void Drucken(bool vorschau)
    {
        if (ActiveMdiChild is IDruckbar d) d.Drucken(vorschau);
        else DruckauswahlDialog.Stundenplaene(this, ElementTyp.Klasse);
    }

    // ---------------------------------------------------------------------------------------------
    // Planung
    // ---------------------------------------------------------------------------------------------

    private void AlleEntplanen()
    {
        if (!Ui.Frage("Alle nicht fixierten Stunden entplanen?")) return;
        AppZustand.Doc.Aendern("Alle Stunden entplanen", AenderungsArt.Stundenplan, d => Planungsdienst.AlleEntplanen(d, true));
    }

    private void AlleFixieren(bool fix) =>
        AppZustand.Doc.Aendern(fix ? "Alle Stunden fixieren" : "Fixierungen aufheben", AenderungsArt.Stundenplan, d => d.Stundenplan.ForEach(p => p.Fixiert = fix));

    // ---------------------------------------------------------------------------------------------
    // Import / Export
    // ---------------------------------------------------------------------------------------------

    private void CsvImport(string art)
    {
        using var ofd = new OpenFileDialog { Filter = "CSV/Text (*.csv;*.txt)|*.csv;*.txt|Alle Dateien|*.*", Title = $"{art} importieren (Schild-NRW)", InitialDirectory = Dialoge.Einstellungsseiten.Eingetragen("Import/Export") ?? "" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var text = Csv.DateiLesen(ofd.FileName);
        ImportBericht? b = null;
        AppZustand.Doc.Aendern($"Import {art}", AenderungsArt.Stammdaten, d => b = art == "Lehrer" ? Import.LehrerCsv(d, text) : Import.KlassenCsv(d, text));
        Ui.Info($"Import {art}: {b}");
    }

    private void ImportSchueler()
    {
        using var ofd = new OpenFileDialog { Filter = "CSV/Text (*.csv;*.txt)|*.csv;*.txt", Title = "Schüler mit Kurswahlen importieren", InitialDirectory = Dialoge.Einstellungsseiten.Eingetragen("Import/Export") ?? "" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var text = Csv.DateiLesen(ofd.FileName);
        ImportBericht? b = null;
        AppZustand.Doc.Aendern("Import Schüler", AenderungsArt.Stammdaten, d => b = Import.SchuelerCsv(d, text));
        Ui.Info($"Import Schüler: {b}");
    }

    private void GpuImport()
    {
        using var ofd = new OpenFileDialog { Filter = "GPU-Dateien (GPU*.txt)|GPU*.txt;GPU*.TXT|Alle Dateien|*.*", Multiselect = true, Title = "GPU001–GPU006 auswählen", InitialDirectory = Dialoge.Einstellungsseiten.Eingetragen("Import/Export") ?? "" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var dateien = ofd.FileNames.ToDictionary(f => Path.GetFileName(f), Csv.DateiLesen);
        ImportBericht? b = null;
        AppZustand.Doc.Aendern("GPU-Import", AenderungsArt.Alles, d => b = Import.Gpu(d, dateien!));
        Ui.Info($"GPU-Import: {b}");
    }

    /// <summary>BAL-Datei (WILLI2-Stundenplan) importieren: Zeitraster, Stammdaten, Unterricht mit Kopplungen, Stundenplan, Aufsichten.</summary>
    public void BalImportieren()
    {
        using var ofd = new OpenFileDialog { Filter = "BAL-Dateien (*.bal)|*.bal;*.BAL|Alle Dateien|*.*", Title = "BAL-Datei (WILLI2) importieren", InitialDirectory = Dialoge.Einstellungsseiten.Eingetragen("Import/Export") ?? "" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var text = BalImport.DateiLesen(ofd.FileName);
        if (!BalImport.IstBal(text) && !Ui.Frage("Die Datei sieht nicht wie eine WILLI2-BAL-Datei aus. Trotzdem importieren?")) return;
        var o = new BalOptionen();
        using (var f = new Dialog("BAL-Import", 420, 250))
        {
            var y = 14;
            var cz = Ui.Zeile(f, "", new CheckBox { Text = "Zeitraster (Tage, Stundenzeiten, Pausen)", Checked = true, AutoSize = true }, ref y, 10);
            var cs = Ui.Zeile(f, "", new CheckBox { Text = "Stammdaten (Lehrer, Klassen, Fächer, Räume, Gänge)", Checked = true, AutoSize = true }, ref y, 10);
            var cw = Ui.Zeile(f, "", new CheckBox { Text = "Verfügbarkeiten / freie Tage der Lehrer", Checked = true, AutoSize = true }, ref y, 10);
            var cu = Ui.Zeile(f, "", new CheckBox { Text = "Vorhandenen Unterricht der aktiven Periode ersetzen", Checked = true, AutoSize = true }, ref y, 10);
            var cp = Ui.Zeile(f, "", new CheckBox { Text = "Stundenplan übernehmen", Checked = true, AutoSize = true }, ref y, 10);
            var ca = Ui.Zeile(f, "", new CheckBox { Text = "Pausenaufsichten übernehmen", Checked = true, AutoSize = true }, ref y, 10);
            if (f.ShowDialog(this) != DialogResult.OK) return;
            o = new BalOptionen { Zeitraster = cz.Checked, Stammdaten = cs.Checked, Zeitwuensche = cw.Checked, UnterrichtErsetzen = cu.Checked, Stundenplan = cp.Checked, Pausenaufsichten = ca.Checked };
        }
        ImportBericht? b = null;
        try
        {
            using (new WarteCursor())
                AppZustand.Doc.Aendern("BAL-Import", AenderungsArt.Alles, d => b = BalImport.Importieren(d, text, o));
        }
        catch (Exception ex) { Ui.Fehler(ex); return; }
        Ui.Info($"BAL-Import: {b}", "BAL-Import");
        if (AppZustand.Vertretungsmodus) VertretungsStandardFenster(); else StandardFenster();
    }

    private UntPlan.Web.Contracts.WebPaket UntPlanWebPaket() =>
        UntPlanWebExport.PaketErstellen(AppZustand.D, DateOnly.FromDateTime(DateTime.Today),
            WebExportOptionen.Aus(AppZustand.D.Einstellungen.Portal));

    private void UntPlanWebDatei()
    {
        using var sfd = new SaveFileDialog { Filter = "UntPlanWeb-Paket (*.json)|*.json", FileName = $"untplanweb_{DateTime.Now:yyyyMMdd_HHmm}.json" };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(sfd.FileName, UntPlanWebExport.Json(UntPlanWebPaket()));
        Ui.Info("Das Paket (Schema untplanweb/1) wurde gespeichert.", "UntPlanWeb");
    }

    private void GpuExport()
    {
        using var fbd = new FolderBrowserDialog { Description = "Zielordner für GPU-Dateien" };
        if (fbd.ShowDialog(this) != DialogResult.OK) return;
        foreach (var (name, inhalt) in Export.Gpu(AppZustand.D)) File.WriteAllText(Path.Combine(fbd.SelectedPath, name), inhalt, System.Text.Encoding.Latin1);
        Ui.Info("GPU-Dateien wurden exportiert.");
    }

    private void InfoStundenplan()
    {
        using var fbd = new FolderBrowserDialog { Description = "Zielordner für den Info-Stundenplan (HTML)", SelectedPath = Dialoge.Einstellungsseiten.Eingetragen("HTML-Dateien") ?? "" };
        if (fbd.ShowDialog(this) != DialogResult.OK) return;
        foreach (var (name, inhalt) in Export.InfoStundenplan(AppZustand.D)) Export.HtmlSchreiben(AppZustand.D, Path.Combine(fbd.SelectedPath, name), inhalt);
        Starten(Path.Combine(fbd.SelectedPath, "index.html"));
    }

    private void ICalExport()
    {
        var l = AuswahlDialog.Element(this, ElementTyp.Lehrer, "Lehrer für den Kalenderexport wählen");
        if (l is null) return;
        using var sfd = new SaveFileDialog { Filter = "iCalendar (*.ics)|*.ics", FileName = $"Stundenplan_{l.Kurzname}.ics" };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        var heute = DateOnly.FromDateTime(DateTime.Today);
        File.WriteAllText(sfd.FileName, Export.ICal(AppZustand.D, l.Id, heute, heute.AddDays(27)));
    }

    private void UnterrichtCsv()
    {
        using var sfd = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Unterrichtsverteilung.csv" };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        var d = AppZustand.D;
        var ix = AppZustand.Doc.Index;
        var rows = new List<object?[]> { new object?[] { "U-Nr", "Wst", "Fach", "Lehrer", "Klassen", "Fachraum", "Stammraum", "Dopp.Std.", "Block", "Band", "Kurs" } };
        foreach (var u in d.Unterrichte)
            foreach (var z in u.Zeilen)
                rows.Add(new object?[] { u.Id, u.Wochenstunden, ix.KFach(z.FachId), ix.KLehrer(z.LehrerId), ix.KKlassen(z.KlassenIds), ix.KRaum(z.FachraumId), ix.KRaum(z.StammraumId), u.Doppelstunden.ToString(), u.Block, u.Band, u.Kursname });
        File.WriteAllText(sfd.FileName, Csv.Schreiben(rows));
    }

    private void AbteilungExportieren()
    {
        var a = AuswahlDialog.Element(this, ElementTyp.Abteilung, "Abteilung wählen");
        if (a is null) return;
        using var sfd = new SaveFileDialog { Filter = Dokument.SpeicherFilter, FileName = $"Abteilung_{a.Kurzname}{Dokument.Dateiendung}" };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        new Dokument(Core.Module.Abteilungen.Exportieren(AppZustand.D, a.Id)).Speichern(sfd.FileName);
        Ui.Info("Die Abteilungsdatei wurde erstellt. Unterrichte anderer Abteilungen sind darin fixiert.");
    }

    private void AbteilungZusammenfuehren()
    {
        var a = AuswahlDialog.Element(this, ElementTyp.Abteilung, "Abteilung wählen");
        if (a is null) return;
        using var ofd = new OpenFileDialog { Filter = Dokument.SpeicherFilter };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var teil = Dokument.Laden(ofd.FileName).Daten;
        var n = 0;
        AppZustand.Doc.Aendern("Abteilung zusammenführen", AenderungsArt.Alles, d => n = Core.Module.Abteilungen.Zusammenfuehren(d, teil, a.Id));
        Ui.Info($"{n} Unterrichte der Abteilung {a.Kurzname} übernommen.");
    }

    /// <summary>„Berichte ▸ Listenauswahl“: alle Berichte und Listen in einem Fenster.</summary>
    public ListenauswahlFenster ListenauswahlOeffnen() => Oeffnen("listen", () => new ListenauswahlFenster());

    public static void Starten(string pfad)
    {
        // im Selbsttest (Fehler werden protokolliert) keine externen Programme (Browser) öffnen
        if (Ui.FehlerProtokoll != null) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pfad) { UseShellExecute = true }); }
        catch (Exception ex) { Ui.Fehler(ex); }
    }

    /// <summary>Statusleiste: Fläche in der Kopffarbe ohne Randlinie (die Linie darüber ist der Rand des Arbeitsbereichs).</summary>
    private sealed class StatusDarstellung : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(e.ToolStrip.BackColor);
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
    }
}

/// <summary>Fenster, die über "Drucken"/"Seitenansicht" ausgegeben werden können.</summary>
public interface IDruckbar
{
    void Drucken(bool vorschau);
}
