using UntPlan.App.Dialoge;
using UntPlan.App.Steuerelemente;
using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;

namespace UntPlan.App.Fenster;

/// <summary>
/// Veranst. / Veranstaltungen: Exkursionen, Klassenfahrten, Schulveranstaltungen. Spalten wie im Vorbild (VA-Nr., Klasse, Kl-Teil, Lehrer, Raum,
/// Von, ab St., Bis, bis St., Grund, Text, zählen, Schülergruppe). Mehrere Klassen/Lehrer mit Komma oder in der Auswahlliste mit
/// Strg-Klick, Elemente aus dem Element-Rollup per Drag &amp; Drop, Strg+C / Strg+V kopiert eine Veranstaltung auf das eingestellte Datum.
/// Ist eine Lehrkraft wegen einer Absenz entfernt worden, steht im Feld „Lehrer“ rot „???“, bis eine Ersatzlehrkraft eingetragen ist.
/// Schnellauswahl („Hinzufügen“ bzw. Kontextmenü einer Spalte): alle Lehrkräfte/Klassen/Räume, nach Abteilung, Jahrgang, Gruppe …,
/// alles aus den Stunden der Veranstaltung oder aus der gewählten Stunde übernehmen.
/// </summary>
public sealed class VeranstaltungenFenster : MdiFenster
{
    private static Veranstaltung? _zwischenablage;
    private static string? _ablageText;
    private readonly DataGridView _g = new() { Dock = DockStyle.Fill };
    private readonly DateTimePicker _von = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 100 };
    private readonly DateTimePicker _bis = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 100 };
    // Vorbild (Bild 350): Feld 72 × 18 mit dunkelgrauem Rand, Hoch/Runter-Knopf 17 × 18 daneben
    private readonly Steuerelemente.Drehfeld _nr = new(Steuerelemente.DrehfeldStil.Abgesetzt) { Maximum = int.MaxValue, Minimum = 0 };
    private readonly ZeitraumAuswahl _zeitraum;
    private bool _laedt;
    private readonly ZellKommentare _kommentare;

    /// <summary>Kurzer Hilfetext je Spalte für die Statuszeile (Spaltenhilfe).</summary>
    internal static readonly Dictionary<string, string> Spaltenhilfen = new()
    {
        ["Nr"] = "Veranstaltungsnummer zur eindeutigen Kennzeichnung der Veranstaltung",
        ["K"] = "Teilnehmende Klasse(n), mehrere durch Komma getrennt",
        ["KT"] = "Klassenteil: nur ein Teil der Klasse nimmt teil (z. B. Schülergruppe)",
        ["L"] = "Begleitende Lehrkräfte. Ihr Unterricht in dieser Zeit muss vertreten werden.",
        ["R"] = "Raum der Veranstaltung. Er wird für diese Zeit belegt.",
        ["V"] = "Erster Tag der Veranstaltung (TT.MM.)",
        ["SV"] = "Erste Stunde am ersten Tag (leer = ab der ersten Stunde)",
        ["B"] = "Letzter Tag der Veranstaltung (TT.MM.)",
        ["SB"] = "Letzte Stunde am letzten Tag (leer = bis zur letzten Stunde)",
        ["G"] = "Grund der Veranstaltung, wird für die Zählerführung benötigt",
        ["T"] = "Text zur Veranstaltung, erscheint im Vertretungsplan",
        ["Z"] = "Zählen: Stunden der Veranstaltung im Vertretungszähler der Lehrkräfte berücksichtigen",
        ["F"] = "Fach der Veranstaltung, erscheint in den Zeilen der Vertretungsliste",
        ["ND"] = "N. Druck: die Zeilen der Veranstaltung erscheinen nicht im gedruckten Vertretungsplan",
        ["Neu"] = "Neu: Zeilen der Veranstaltung seit Beginn der Sitzung angelegt oder geändert",
        ["SG"] = "Schülergruppe, die an der Veranstaltung teilnimmt",
        ["W"] = "Selbst definierter Wert der Veranstaltung für den Vertretungszähler (leer = Wert der Stunden)",
    };

    public VeranstaltungenFenster()
    {
        // Titel wie im Vorbild (Bilder 350 bis 352)
        Text = "Veranst. / Veranstaltungen";
        HilfeThema = "Vertretungsplanung";
        Size = new Size(980, 330);
        Positionieren();
        // Symbolleiste wie im Vorbild (Bild 350): Normalform anzeigen, Felder der Ansicht, Löschen | Filter, Sortieren, Seitenlayout,
        // Bearbeiten (Zahnrad), Kalender, Aktualisieren – dieselben FatCow-Symbole wie in Absenzen und Vertretungen; alle weiteren
        // eigenen Befehle (Verknüpfen, Neu, Kopieren, Einfügen, Element-Rollup, Schnellauswahl …) im Überlauf » der Leiste
        var ts = Werkzeugleiste();
        var normalform = Knopf("Normalform anzeigen", "l_normalform", () => NormalformAnzeigen(_g));
        var felder = Knopf("Felder der Ansicht", "l_felder", () => TabellenFormate.MenueZeigen(_g, Cursor.Position));
        var loeschen = Knopf("Löschen", "l_loeschen", Loeschen);
        _filterKnopf = Knopf("Filter", "filter", FilterSetzen);
        var sortieren = new ToolStripDropDownButton("Sortieren", Symbole.Get("l_sortieren", 16)) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Sortieren", ShowDropDownArrow = false };
        foreach (var (text, art) in new[] { ("Nach Datum", 0), ("Nach Nummer (VA-Nr.)", 1), ("Nach Klasse", 2), ("Nach Text", 3) })
            sortieren.DropDownItems.Add(new ToolStripMenuItem(text, null, (_, _) => { _sortierung = art; Neuaufbau(); }));
        sortieren.DropDownOpening += (_, _) => { for (var i = 0; i < sortieren.DropDownItems.Count; i++) ((ToolStripMenuItem)sortieren.DropDownItems[i]).Checked = i == _sortierung; };
        var layout = Knopf("Seitenlayout (Seitenansicht der Liste)", "l_seitenlayout", () => Drucken(true));
        var bearbeiten = Knopf("Bearbeiten (Veranstaltung im Dialog)", "einstellungen", Bearbeiten);
        var kalender = Knopf("Kalender", "l_kalender", () => HauptFenster.Oeffnen("kal", () => new KalenderFenster()));
        var aktualisieren = Knopf("Aktualisieren", "l_aktualisieren", Neuaufbau);
        foreach (var k in new ToolStripItem[] { normalform, felder, loeschen, _filterKnopf, sortieren, layout, bearbeiten, kalender, aktualisieren }) ts.Items.Add(k);
        var verknuepfen = VerknuepfenKnopf();
        verknuepfen.Text = "Fenster verknüpfen";
        ts.Items.Add(verknuepfen);
        ts.Items.Add(Knopf("Neue Veranstaltung (Dialog)", "neu", Neu));
        ts.Items.Add(Knopf("Drucken", "drucken", () => Drucken(false)));
        ts.Items.Add(Knopf("Veranstaltung kopieren (Strg+C)", "kopieren", KopierenMerken));
        ts.Items.Add(Knopf("Veranstaltung am eingestellten Datum einfügen (Strg+V)", "import", Einfuegen));
        ts.Items.Add(Knopf("Element-Rollup", "rollup", () => ElementRollup.Zeigen(_g.CurrentCell?.OwningColumn.Name switch
        {
            "L" => ElementTyp.Lehrer, "R" => ElementTyp.Raum, _ => ElementTyp.Klasse,
        })));
        ts.Items.Add(Knopf("Vertretungen", "vertretung", () => HauptFenster.Oeffnen("vertr", () => new VertretungenFenster())));
        // Schnellauswahl: alle Klassen/Lehrkräfte/Räume, nach Abteilung, Jahrgang, Gruppe … bzw. alles aus den Stunden übernehmen
        var schnell = new ToolStripDropDownButton("Hinzufügen", Symbole.Get("plus", 16))
        {
            DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
            ToolTipText = "Schnell hinzufügen: alle Lehrkräfte, Klassen, Räume, nach Abteilung/Jahrgang/Gruppe oder alle aus Stunde/Unterricht",
        };
        schnell.DropDownItems.Add("…");
        schnell.DropDownOpening += (_, _) =>
        {
            schnell.DropDownItems.Clear();
            schnell.DropDownItems.AddRange(SchnellMenue(null).ToArray());
        };
        ts.Items.Add(schnell);
        ts.Items.Add(Knopf("Alle aus den Stunden der Veranstaltung übernehmen (Klassen, Lehrkräfte, Räume)", "unterricht", AusStundenUebernehmen));
        OriginalLeiste = new ToolStripItem?[] { normalform, felder, loeschen, null, _filterKnopf, sortieren, layout, bearbeiten, kalender, aktualisieren };

        Ui.RasterGestalten(_g, true);
        _g.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _g.MultiSelect = true;
        // Spalten und Breiten wie im Vorbild (Bild 350 vermessen, samt Rasterlinie): VA-Nr. | Klasse | Kl-Teil | Lehrer | Raum | Fa. |
        // Von TT.MM. | ab St. | Bis TT.MM. | bis St. | Grund | Text | zählen | N.Druck. (N) | Neu | Schülergruppe | Wert
        _g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Nr", HeaderText = "VA-Nr.", Width = 44, ReadOnly = true });
        foreach (var (n, k, b, typ) in new[]
        {
            ("K", "Klasse", 44, ElementTyp.Klasse), ("KT", "Kl-Teil", 42, ElementTyp.Klasse), ("L", "Lehrer", 43, ElementTyp.Lehrer), ("R", "Raum", 40, ElementTyp.Raum),
        })
            _g.Columns.Add(ListenSpalte.Neu(n, k, b, _ => Stammdaten.Sortiert(D, typ).Where(x => !x.Ignorieren).Select(x => x.Kurzname), alleErlaubt: true));
        _g.Columns.Add(SuchKombi.Spalte("F", "Fa.", 27, Stammdaten.Sortiert(D.Faecher).Select(x => x.Kurzname)));
        foreach (var (n, k, b) in new[] { ("V", "Von TT.MM.", 71), ("SV", "ab St.", 40), ("B", "Bis TT.MM.", 67), ("SB", "bis St.", 42) })
            _g.Columns.Add(n is "V" or "B" ? DatumSpalte.Neu(n, k, b) : new DataGridViewTextBoxColumn { Name = n, HeaderText = k, Width = b });
        _g.Columns.Add(SuchKombi.Spalte("G", "Grund", 42, D.Abwesenheitsgruende.Select(x => x.Kurzname)));
        _g.Columns.Add(new DataGridViewTextBoxColumn { Name = "T", HeaderText = "Text", Width = 32 });
        _g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Z", HeaderText = "zählen", Width = 43 });
        _g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "ND", HeaderText = "N.Druck. (N)", Width = 72 });
        _g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Neu", HeaderText = "Neu", Width = 31, ReadOnly = true, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter } });
        // bestehende Schülergruppen aus den Unterrichten; eine neue Schülergruppe wird einfach eingetippt
        _g.Columns.Add(ListenSpalte.Neu("SG", "Schülergruppe", 83, _ => VeranstaltungsLogik.Schuelergruppen(D), mehrfach: false, neuErlaubt: true));
        // Handbuch „Wert der Veranstaltung ändern“: selbst definierter Wert für den Vertretungszähler (Wie zählen: Werte)
        _g.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "W", HeaderText = "Wert", Width = 34, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight },
            ToolTipText = "Selbst definierter Wert der Veranstaltung für den Vertretungszähler (leer = Wert der Stunden)",
        });
        // Spaltenbreiten wie im Vorbild, lange Überschriften werden wie dort abgeschnitten (Tooltipp zeigt sie ganz)
        Ui.BreitenWieOriginal(_g);
        // Schrift und Zeilenhöhe wie die Absenzen im Vorbild (Segoe UI 8,25, Überschrift und Zeilen 19 Pixel samt Linie)
        _g.Font = _g.DefaultCellStyle.Font = _g.ColumnHeadersDefaultCellStyle.Font = Ui.AbsenzSchrift;
        _g.RowTemplate.Height = _g.ColumnHeadersHeight = Ui.ZeilenHoehe(Ui.AbsenzSchrift);
        foreach (DataGridViewColumn c in _g.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        Ui.Spaltenhilfe(_g, c => Spaltenhilfen.GetValueOrDefault(c.Name));
        foreach (var n in new[] { "K", "KT", "L", "R" }) _g.Columns[n]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        // Eingabezeile wie im Vorbild: Kontrollkästchen erst in gespeicherten Veranstaltungen
        _g.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || _g.Rows[e.RowIndex].Tag is Veranstaltung || _g.Columns[e.ColumnIndex] is not DataGridViewCheckBoxColumn) return;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
            e.Handled = true;
        };
        // alle Auswahllisten (Klasse, Kl-Teil, Lehrer, Raum, Fach, Grund, Schülergruppe) genau wie bei der Eingabe von Absenzen: Lupe, Schrift, Kurz- und Langname, Direktsuche
        SuchKombi.WieAbsenzen(_g, (zelle, text) => zelle.OwningColumn.Name switch
        {
            "G" => D.Abwesenheitsgruende.FirstOrDefault(x => x.Kurzname == text),
            "F" => D.Faecher.FirstOrDefault(x => x.Kurzname == text),
            "K" or "KT" => D.Klassen.FirstOrDefault(x => x.Kurzname == text),
            "L" => D.Lehrer.FirstOrDefault(x => x.Kurzname == text),
            "R" => D.Raeume.FirstOrDefault(x => x.Kurzname == text),
            _ => (Element?)null,
        }, lupeNurMitPlatz: true);
        _g.CellEndEdit += ZelleGeaendert;
        // während der Eingabe aufgeschobenen Neuaufbau nach dem Verlassen der Zelle nachholen
        _g.CellEndEdit += (_, _) => { if (_neuaufbauAusstehend) NachZellwechsel(() => { if (_neuaufbauAusstehend) Neuaufbau(); }); };
        _g.CellContentClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _g.Columns[e.ColumnIndex].Name is "Z" or "ND") _g.EndEdit(); };
        _g.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) Bearbeiten(); };
        _g.CellFormatting += Formatieren;
        _g.KeyDown += Taste;
        _kommentare = ZellKommentare.Aktivieren(_g, r => r.Tag is Veranstaltung va ? ("Veranstaltung:" + va.Id, "Veranstaltung Nr. " + va.Id) : null);
        // Kontextmenü: Schnellauswahl für die angeklickte Spalte (Klasse, Kl-Teil, Lehrer, Raum)
        _g.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (!_g.IsCurrentCellInEditMode) _g.CurrentCell = _g.Rows[e.RowIndex].Cells[e.ColumnIndex];
            var m = new ContextMenuStrip { Font = Ui.Schrift };
            m.Items.AddRange(SchnellMenue(FeldVon(_g.Columns[e.ColumnIndex].Name)).ToArray());
            // Kommentarfunktion wie im Vorbild (Handbuch Kap. 4.5)
            m.Items.Add(new ToolStripSeparator());
            m.Items.AddRange(_kommentare.MenueEintraege(e.RowIndex, e.ColumnIndex).ToArray());
            m.Closed += (_, _) => BeginInvoke(m.Dispose);
            m.Show(_g, _g.PointToClient(Cursor.Position));
        };
        AppZustand.StundeGewaehlt += StundeGewaehlt;
        AppZustand.VertretungGewaehlt += VertretungGewaehlt;
        FormClosed += (_, _) => { AppZustand.StundeGewaehlt -= StundeGewaehlt; AppZustand.VertretungGewaehlt -= VertretungGewaehlt; };
        // Drag & Drop aus dem Element-Rollup
        _g.AllowDrop = true;
        _g.DragOver += (_, e) => e.Effect = e.Data?.GetData(DataFormats.Text) is string s && s.StartsWith("elemente:") ? DragDropEffects.Copy : DragDropEffects.None;
        _g.DragDrop += Fallenlassen;

        _von.Value = _bis.Value = AppZustand.Datum.ToDateTime(TimeOnly.MinValue);
        _zeitraum = new ZeitraumAuswahl(_von, _bis, "Veranstaltungen", kalenderAussen: true);
        _zeitraum.Geaendert += () => { if (!_laedt) Neuaufbau(); };
        // Kopf wie im Vorbild (Bild 350): Rahmen „Von-Bis“ mit Datum, Wochentag und Pfeilen, rechts daneben der Kalenderknopf;
        // 72 Pixel bis zur Tabelle
        var kopf = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 72, Padding = new Padding(14, 5, 0, 0), BackColor = Ui.Kopf, WrapContents = false, Font = Ui.DialogSchrift };
        var gruppe = new GroupBox { Text = "Von-Bis", Margin = Padding.Empty };
        _zeitraum.InRahmen(gruppe);
        kopf.Controls.Add(gruppe);
        _zeitraum.Kalender.Margin = new Padding(5, 8, 0, 0);
        kopf.Controls.Add(_zeitraum.Kalender);
        // Fußleiste wie im Bild: 28 hoch, „VA-Nr.“ bei x = 31, Zahlenfeld 72 breit bei x = 79
        // Vorbild (Bild 350): Fußleiste 36 Pixel, „VA-Nr.“ 38 Pixel vom Fensterrand, Zahlenfeld bei 86
        var unten = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(31, 6, 0, 0), BackColor = Ui.Kopf, WrapContents = false };
        unten.Controls.Add(new Label { Text = "VA-Nr.", AutoSize = false, Padding = new Padding(0, 4, 0, 0), Margin = new Padding(3, 0, 0, 0), Width = 48, Height = 22 });
        unten.Controls.Add(_nr);
        _nr.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Springen((int)_nr.Value); } };
        // Vorbild: das Feld bleibt leer, solange keine gespeicherte Veranstaltung gewählt ist
        _nr.Text = "";
        _g.SelectionChanged += (_, _) =>
        {
            if (_laedt || _nr.Focused) return;
            if (_g.CurrentRow?.Tag is Veranstaltung v) _nr.Value = Math.Min(_nr.Maximum, v.Id);
            else _nr.Text = "";
        };
        // Tabelle wie im Vorbild 9 Pixel vom Fensterrand im vertieften Rahmen (wie die Vertretungsliste)
        _g.BorderStyle = BorderStyle.Fixed3D;
        var tabellenFlaeche = new Panel { Dock = DockStyle.Fill, Padding = new Padding(9, 0, 9, 0), BackColor = Ui.Kopf };
        tabellenFlaeche.Controls.Add(_g);
        Controls.Add(tabellenFlaeche);
        Controls.Add(kopf);
        Controls.Add(unten);
        Controls.Add(ts);
        AppZustand.DatumGewechselt += DatumGewechselt;
        FormClosed += (_, _) => AppZustand.DatumGewechselt -= DatumGewechselt;
        Neuaufbau();
    }

    private void DatumGewechselt(DateOnly datum)
    {
        if (IsDisposed || !Verknuepft || _zeitraum.Art == Zeitraumart.VonBis) return;
        _von.Value = datum.ToDateTime(TimeOnly.MinValue);
    }

    protected override bool EigeneAenderungenAnzeigen => true;
    protected override void Aktualisieren(AenderungsArt art) => Neuaufbau();

    private DateOnly Von => DateOnly.FromDateTime(_von.Value);
    private DateOnly Bis => DateOnly.FromDateTime(_bis.Value);

    private static string Datum(DateOnly d) => d.ToString("dd.MM.yyyy");

    /// <summary>Lehrer-Feld: an Tagen mit entfernter Lehrkraft ohne Ersatz „???“ an ihrer Stelle.</summary>
    private string LehrerText(Veranstaltung v)
    {
        var tag = OffenerTag(v);
        var trenner = Trenner(v.LehrerIds.Count);
        return tag is DateOnly t ? VeranstaltungsLogik.LehrerKurztext(D, v, t, trenner, "???") : VeranstaltungsAuswahl.Kurztext(D, ElementTyp.Lehrer, v.LehrerIds, v.Von, v.Bis, trenner);
    }

    /// <summary>Wenige Elemente untereinander, viele (z. B. 40 Klassen) fortlaufend – sonst würde die Zeile Dutzende Zeilen hoch.</summary>
    private static string Trenner(int anzahl) => anzahl > 6 ? ", " : ",\n";

    /// <summary>Klassen/Räume kompakt: „Alle Klassen“, „Alle Klassen außer 5a“ bzw. Liste (wieder einlesbar, siehe <see cref="VeranstaltungsAuswahl.Lesen"/>).</summary>
    private string Feldtext(Veranstaltung v, ElementTyp typ, List<int> ids) => VeranstaltungsAuswahl.Kurztext(D, typ, ids, v.Von, v.Bis, Trenner(ids.Count));

    /// <summary>Erster angezeigter Tag, an dem die Veranstaltung einen offenen Platz hat.</summary>
    private DateOnly? OffenerTag(Veranstaltung v) =>
        v.Ersatz.Where(e => e.ErsatzId is null && e.Datum >= Von && e.Datum <= Bis && v.LehrerIds.Contains(e.LehrerId)).Select(e => (DateOnly?)e.Datum).OrderBy(x => x).FirstOrDefault();

    private bool _neuaufbauAusstehend;
    /// <summary>Nach dem Anlegen: diese Veranstaltung wählen.</summary>
    private int? _springeZu;

    private static string? Schluessel(DataGridViewRow r) => r.Tag is Veranstaltung v ? "VA" + v.Id : "neu";

    /// <summary>Platzhalter der leeren Eingabezeile am Ende der Liste.</summary>
    private static readonly object EingabeZeile = new();

    private static string Schluessel(object o) => o is Veranstaltung v ? "VA" + v.Id : "neu";

    /// <summary>
    /// Liste aktualisieren, ohne sie ganz neu zu laden: geänderte Veranstaltungen an Ort und Stelle, neue an ihrem Platz, gelöschte
    /// heraus – aktuelle Veranstaltung (VA-Nr.), Spalte und Bildlauf bleiben, nichts verrutscht. Während einer Eingabe wird nicht
    /// aktualisiert, sondern beim Verlassen der Zelle nachgeholt.
    /// </summary>
    private void Neuaufbau()
    {
        if (_g.IsCurrentCellInEditMode)
        {
            _neuaufbauAusstehend = true;
            return;
        }
        _neuaufbauAusstehend = false;
        var springe = _springeZu is int sp ? "VA" + sp : null;
        _springeZu = null;
        _laedt = true;
        var auswahl = D.Veranstaltungen.Where(v => v.Bis >= Von && v.Von <= Bis && FilterPasst(v));
        auswahl = _sortierung switch
        {
            1 => auswahl.OrderBy(v => v.Id),
            2 => auswahl.OrderBy(v => Feldtext(v, ElementTyp.Klasse, v.KlassenIds), StringComparer.CurrentCultureIgnoreCase).ThenBy(v => v.Von),
            3 => auswahl.OrderBy(v => v.Text, StringComparer.CurrentCultureIgnoreCase).ThenBy(v => v.Von),
            _ => auswahl.OrderBy(v => v.Von).ThenBy(v => v.Id),
        };
        var eintraege = auswahl.Cast<object>().Append(EingabeZeile).ToList();
        try { Steuerelemente.TabellenAbgleich.Anwenden(_g, eintraege, Schluessel, Schluessel, ZeileSetzen, aktuell: springe); }
        finally { _laedt = false; }
    }

    /// <summary>Eine Zeile vollständig füllen (Werte, Tag, Format) – für bestehende und neue Zeilen.</summary>
    private void ZeileSetzen(DataGridViewRow zeile, object eintrag)
    {
        object?[] werte = eintrag is Veranstaltung v
            ? new object?[] { v.Id, Feldtext(v, ElementTyp.Klasse, v.KlassenIds), Feldtext(v, ElementTyp.Klasse, v.KlassenteilIds), LehrerText(v),
                Feldtext(v, ElementTyp.Raum, v.RaumIds), v.FachId is int fid ? Ix.K(ElementTyp.Fach, fid) : "", Datum(v.Von), v.StundeVon, Datum(v.Bis),
                v.StundeBis >= 99 ? D.Zeitraster.StundenProTag.ToString() : v.StundeBis.ToString(),
                D.Abwesenheitsgruende.FirstOrDefault(g => g.Id == v.GrundId)?.Kurzname ?? "", v.Text, v.Zaehlen, v.NichtDrucken,
                // „Neu“: Zeilen der Veranstaltung seit Beginn der Sitzung angelegt oder geändert (wie in der Vertretungsliste)
                D.Vertretungen.Any(x => x.VeranstaltungId == v.Id && Vertretungen.IstNeu(x, Doc.Sitzungsbeginn)) ? "Neu" : "", v.Schuelergruppe,
                v.Wert is decimal w ? w.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "" }
            : new object?[] { "", "", "", "", "", "", "", "", "", "", "", "", false, false, "", "", "" };
        zeile.Tag = eintrag as Veranstaltung;
        for (var i = 0; i < werte.Length && i < zeile.Cells.Count; i++)
            if (!Equals(zeile.Cells[i].Value, werte[i]) && (zeile.Cells[i].Value?.ToString() ?? "") != (werte[i]?.ToString() ?? "")) zeile.Cells[i].Value = werte[i];
        // neue Zeile wie im Vorbild (Bild 350): Zeilenfarbe wie die übrigen, nur die aktuelle Zelle hervorgehoben
        if (zeile.DefaultCellStyle.BackColor != Color.Empty) zeile.DefaultCellStyle.BackColor = Color.Empty;
    }

    private void Formatieren(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.CellStyle is null || _g.Rows[e.RowIndex].Tag is not Veranstaltung v) return;
        var name = _g.Columns[e.ColumnIndex].Name;
        if (name == "L" && OffenerTag(v) is DateOnly t)
        {
            // Lehrkraft fehlt: Feld rot, bis eine Ersatzlehrkraft eingetragen ist
            e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = Color.FromArgb(225, 40, 40);
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = Color.White;
            e.CellStyle.Font = Ui.SchriftFett;
            _g.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText = $"Am {t:dd.MM.yyyy} wurde eine Lehrkraft entfernt. Tragen Sie statt ??? eine Ersatzlehrkraft ein.";
        }
        if (name == "Nr" && OffenerTag(v) != null) e.CellStyle.ForeColor = Color.Red;
        if (v.Bis < AppZustand.Datum && name != "L") e.CellStyle.ForeColor = Color.Gray;
    }

    private void Taste(object? sender, KeyEventArgs e)
    {
        if (_g.IsCurrentCellInEditMode) return;
        if (e.Control && e.KeyCode == Keys.C) { KopierenMerken(); _ablageText = Steuerelemente.Tabellenbedienung.DatensaetzeKopieren(_g); e.Handled = true; }
        else if (e.Control && e.KeyCode == Keys.V && _zwischenablage != null && Steuerelemente.Tabellenbedienung.DatensatzEinfuegen(_ablageText)) { Einfuegen(); e.Handled = true; }
        else if (e.KeyData == (Keys.Control | Keys.Delete)) { Loeschen(); e.Handled = true; }
    }

    // ---------------------------------------------------------------- Schnellauswahl

    /// <summary>Zuletzt in einem Stundenplan bzw. in der Vertretungsliste gewählte Stunde (zum Übernehmen ihrer Elemente).</summary>
    private (Unterricht U, Planstunde? P)? _letzteStunde;

    private void StundeGewaehlt(Unterricht u, Planstunde? p, object quelle) => _letzteStunde = (u, p);

    private void VertretungGewaehlt(Vertretung? v)
    {
        if (v?.UnterrichtId is not int uid || !Ix.Unterrichte.TryGetValue(uid, out var u)) return;
        var tag = Kalender.TagIndex(D, v.Datum);
        _letzteStunde = (u, D.Stundenplan.FirstOrDefault(x => x.UnterrichtId == uid && x.Tag == tag && x.Stunde == v.Stunde));
    }

    private static VeranstaltungsAuswahl.Feld? FeldVon(string spalte) => spalte switch
    {
        "K" => VeranstaltungsAuswahl.Feld.Klassen,
        "KT" => VeranstaltungsAuswahl.Feld.Klassenteil,
        "L" => VeranstaltungsAuswahl.Feld.Lehrer,
        "R" => VeranstaltungsAuswahl.Feld.Raeume,
        _ => null,
    };

    private static string FeldText(VeranstaltungsAuswahl.Feld f) => f switch
    {
        VeranstaltungsAuswahl.Feld.Klassen => "Klassen (entfällt)",
        VeranstaltungsAuswahl.Feld.Klassenteil => "Kl-Teil (parallel)",
        VeranstaltungsAuswahl.Feld.Lehrer => "Lehrkräfte",
        _ => "Räume",
    };

    private Veranstaltung? AktuelleVeranstaltung => _g.CurrentRow?.Tag as Veranstaltung;

    /// <summary>
    /// Menü der Schnellauswahl: mit Feld (Kontextmenü einer Spalte) die Gruppen dieses Feldes direkt, sonst je Feld ein Untermenü;
    /// dazu „Alle aus den Stunden der Veranstaltung“ und „Aus gewählter Stunde“.
    /// </summary>
    private List<ToolStripItem> SchnellMenue(VeranstaltungsAuswahl.Feld? feld)
    {
        var va = AktuelleVeranstaltung;
        var res = new List<ToolStripItem>();
        if (feld is VeranstaltungsAuswahl.Feld f)
        {
            res.AddRange(GruppenEintraege(f, va));
            var leeren = new ToolStripMenuItem($"{FeldText(f)} leeren") { Enabled = va != null && Ids(va, f).Count > 0 };
            leeren.Click += (_, _) => Schnell(f, Array.Empty<int>(), true);
            res.Add(new ToolStripSeparator());
            if (f == VeranstaltungsAuswahl.Feld.Klassenteil)
            {
                var ganz = new ToolStripMenuItem("Ganze Klasse nimmt teil (Unterricht entfällt)") { Enabled = va is { KlassenteilIds.Count: > 0 } };
                ganz.Click += (_, _) => { if (AktuelleVeranstaltung is { } a) Schnell(VeranstaltungsAuswahl.Feld.Klassen, a.KlassenteilIds.ToList()); };
                res.Add(ganz);
            }
            res.Add(leeren);
        }
        else
            foreach (var x in new[] { VeranstaltungsAuswahl.Feld.Klassen, VeranstaltungsAuswahl.Feld.Klassenteil, VeranstaltungsAuswahl.Feld.Lehrer, VeranstaltungsAuswahl.Feld.Raeume })
            {
                var m = new ToolStripMenuItem(FeldText(x), Symbole.Get(x switch
                {
                    VeranstaltungsAuswahl.Feld.Lehrer => "lehrer", VeranstaltungsAuswahl.Feld.Raeume => "raeume", _ => "klassen",
                }, 16));
                m.DropDownItems.AddRange(GruppenEintraege(x, va).ToArray());
                res.Add(m);
            }
        res.Add(new ToolStripSeparator());
        var aus = new ToolStripMenuItem("Alle aus den Stunden der Veranstaltung übernehmen", Symbole.Get("unterricht", 16)) { Enabled = va != null };
        aus.Click += (_, _) => AusStundenUebernehmen();
        res.Add(aus);
        var st = _letzteStunde;
        var ausStunde = new ToolStripMenuItem(st is { } s ? $"Alle aus gewählter Stunde übernehmen (U-Nr. {s.U.Id}: {Ix.KKlassen(s.U.KlassenIds.ToList())})" : "Alle aus gewählter Stunde übernehmen (zuerst eine Stunde im Stundenplan wählen)")
        {
            Enabled = st != null,
        };
        ausStunde.Click += (_, _) => AusStundeUebernehmen();
        res.Add(ausStunde);
        return res;
    }

    private static List<int> Ids(Veranstaltung va, VeranstaltungsAuswahl.Feld f) => f switch
    {
        VeranstaltungsAuswahl.Feld.Klassen => va.KlassenIds,
        VeranstaltungsAuswahl.Feld.Klassenteil => va.KlassenteilIds,
        VeranstaltungsAuswahl.Feld.Lehrer => va.LehrerIds,
        _ => va.RaumIds,
    };

    /// <summary>Gruppen eines Feldes: „Alle …“ und Gruppen ohne Bereich direkt, die übrigen je Bereich (Abteilung, Jahrgang …) in einem Untermenü.</summary>
    private List<ToolStripItem> GruppenEintraege(VeranstaltungsAuswahl.Feld f, Veranstaltung? va)
    {
        var res = new List<ToolStripItem>();
        var gruppen = VeranstaltungsAuswahl.Gruppen(D, VeranstaltungsAuswahl.TypVon(f), va);
        ToolStripMenuItem Eintrag(ElementGruppe g)
        {
            var name = g.Bereich.Length > 0 && g.Name.StartsWith(g.Bereich + " ") ? g.Name[(g.Bereich.Length + 1)..] : g.Name;
            var m = new ToolStripMenuItem($"{name}  ({g.Ids.Count})") { ToolTipText = string.Join(", ", g.Ids.Take(40).Select(i => Ix.K(g.Typ, i))) + (g.Ids.Count > 40 ? " …" : "") };
            m.Click += (_, _) => Schnell(f, g.Ids);
            return m;
        }
        foreach (var g in gruppen.Where(g => g.Bereich.Length == 0)) res.Add(Eintrag(g));
        foreach (var b in gruppen.Where(g => g.Bereich.Length > 0).GroupBy(g => g.Bereich))
        {
            var m = new ToolStripMenuItem("Nach " + b.Key);
            m.DropDownItems.AddRange(b.Select(Eintrag).ToArray<ToolStripItem>());
            res.Add(m);
        }
        if (res.Count == 0) res.Add(new ToolStripMenuItem("(keine Elemente)") { Enabled = false });
        return res;
    }

    /// <summary>Elemente in ein Feld der aktuellen Veranstaltung übernehmen (in der leeren Zeile: neue Veranstaltung am eingestellten Datum).</summary>
    internal void Schnell(VeranstaltungsAuswahl.Feld feld, IReadOnlyList<int> ids, bool ersetzen = false)
    {
        if (_g.IsCurrentCellInEditMode) _g.EndEdit();
        var alt = AktuelleVeranstaltung;
        var v = alt is null ? new Veranstaltung { Von = Von, Bis = Von, StundeVon = 1, StundeBis = 99 } : Kopie(alt);
        var n = VeranstaltungsAuswahl.Uebernehmen(v, feld, ids, ersetzen);
        if (n == 0 && !ersetzen) { Ui.Info("Diese Elemente sind bereits eingetragen."); return; }
        if (alt is null && v.KlassenIds.Count == 0 && v.KlassenteilIds.Count == 0 && v.LehrerIds.Count == 0 && v.RaumIds.Count == 0) return;
        Speichern(v, alt);
    }

    /// <summary>Alle Klassen, Lehrkräfte und Räume der Stunden übernehmen, die in die Veranstaltung fallen.</summary>
    internal void AusStundenUebernehmen()
    {
        if (_g.IsCurrentCellInEditMode) _g.EndEdit();
        if (AktuelleVeranstaltung is not { } alt) { Ui.Info("Bitte zuerst eine Veranstaltung wählen."); return; }
        var e = VeranstaltungsAuswahl.AusStunden(D, alt);
        if (e.Leer) { Ui.Info("In den Stunden der Veranstaltung findet kein passender Unterricht statt."); return; }
        var v = Kopie(alt);
        if (VeranstaltungsAuswahl.AllesUebernehmen(v, e) == 0) { Ui.Info("Alle Elemente der Stunden sind bereits eingetragen."); return; }
        Speichern(v, alt);
    }

    /// <summary>Klassen, Lehrkräfte und Räume der zuletzt im Stundenplan bzw. in der Vertretungsliste gewählten Stunde übernehmen.</summary>
    internal void AusStundeUebernehmen(Unterricht? u = null, Planstunde? p = null)
    {
        if (_g.IsCurrentCellInEditMode) _g.EndEdit();
        if (u is null && _letzteStunde is { } st) (u, p) = st;
        if (u is null) { Ui.Info("Bitte zuerst im Stundenplan eine Stunde wählen."); return; }
        var alt = AktuelleVeranstaltung;
        var v = alt is null ? new Veranstaltung { Von = Von, Bis = Von, StundeVon = p?.Stunde ?? 1, StundeBis = p?.Stunde ?? 99 } : Kopie(alt);
        if (VeranstaltungsAuswahl.AllesUebernehmen(v, VeranstaltungsAuswahl.AusUnterricht(D, u, p, alt)) == 0) { Ui.Info("Alle Elemente der Stunde sind bereits eingetragen."); return; }
        Speichern(v, alt);
    }

    /// <summary>Selbsttest: Veranstaltung wählen (Zeile) und Auswahlliste einer Spalte öffnen.</summary>
    internal void SelbsttestWaehlen(int id, string spalte = "K")
    {
        foreach (DataGridViewRow r in _g.Rows)
            if (r.Tag is Veranstaltung x && x.Id == id) _g.CurrentCell = r.Cells[spalte];
    }

    /// <summary>Selbsttest: angezeigter Text einer Zelle der Veranstaltung.</summary>
    internal string SelbsttestZelltext(int id, string spalte) =>
        _g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Veranstaltung x && x.Id == id)?.Cells[spalte].FormattedValue?.ToString() ?? "";

    /// <summary>Selbsttest: leere Zeile (neue Veranstaltung) wählen.</summary>
    internal void SelbsttestNeueZeile() => _g.CurrentCell = _g.Rows[_g.Rows.Count - 1].Cells["K"];

    internal void SelbsttestAuswahlZeigen(string spalte)
    {
        if (_g.CurrentCell is not { } c) return;
        // wie beim Klick auf den Aufklappknopf: die Zelle der Spalte wird aktuell
        var zelle = _g.Rows[c.RowIndex].Cells[spalte];
        if (!ReferenceEquals(_g.CurrentCell, zelle)) _g.CurrentCell = zelle;
        Ui.KlickBearbeiten(_g, zelle);
    }

    /// <summary>Selbsttest: Einträge des Schnellauswahl-Menüs (Toolbar).</summary>
    internal List<string> SelbsttestMenue(VeranstaltungsAuswahl.Feld? feld) =>
        SchnellMenue(feld).OfType<ToolStripMenuItem>().SelectMany(m => m.DropDownItems.Count > 0
            ? m.DropDownItems.OfType<ToolStripMenuItem>().Select(x => $"{m.Text} > {x.Text}").Prepend(m.Text ?? "") : new[] { m.Text ?? "" }).ToList();

    private void Fallenlassen(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.Text) is not string s || ElementRollup.Text2Typ(s, out var typ, out var namen) is null) return;
        var p = _g.PointToClient(new Point(e.X, e.Y));
        var hit = _g.HitTest(p.X, p.Y);
        var zeile = hit.RowIndex >= 0 ? hit.RowIndex : _g.Rows.Count - 1;
        var spalteName = hit.ColumnIndex >= 0 ? _g.Columns[hit.ColumnIndex].Name : "";
        // Spalte passend zum Elementtyp (Klassen in Klasse bzw. Kl-Teil, Lehrer in Lehrer, Räume in Raum)
        spalteName = typ switch
        {
            ElementTyp.Klasse => spalteName == "KT" ? "KT" : "K",
            ElementTyp.Lehrer => "L",
            ElementTyp.Raum => "R",
            _ => "",
        };
        if (spalteName.Length == 0) { Ui.Info("Diese Elemente können hier nicht abgelegt werden."); return; }
        var spalte = _g.Columns[spalteName]!.Index;
        var vorhanden = (_g.Rows[zeile].Cells[spalte].Value?.ToString() ?? "").Split(new[] { ',', '\n', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
        _laedt = true;
        _g.Rows[zeile].Cells[spalte].Value = string.Join(",", vorhanden.Concat(namen).Distinct(StringComparer.OrdinalIgnoreCase));
        _laedt = false;
        _g.CurrentCell = _g.Rows[zeile].Cells[spalte];
        ZelleGeaendert(_g, new DataGridViewCellEventArgs(spalte, zeile));
    }

    private void ZelleGeaendert(object? sender, DataGridViewCellEventArgs e)
    {
        if (_laedt || e.RowIndex < 0 || e.RowIndex >= _g.Rows.Count) return;
        var zeile = _g.Rows[e.RowIndex];
        var alt = zeile.Tag as Veranstaltung;
        var start = Von;
        var v = alt is null ? new Veranstaltung { Von = start, Bis = start, StundeVon = 1, StundeBis = 99 } : Kopie(alt);
        var wert = zeile.Cells[e.ColumnIndex].Value is bool bw ? (bw ? "1" : "") : zeile.Cells[e.ColumnIndex].Value?.ToString()?.Trim() ?? "";
        var ersatz = new List<int>();
        try
        {
            switch (_g.Columns[e.ColumnIndex].Name)
            {
                case "T": v.Text = wert; break;
                case "V": v.Von = DatumLesen(wert, v.Von); if (v.Bis < v.Von || alt is null) v.Bis = v.Von; break;
                case "B": v.Bis = DatumLesen(wert, v.Bis); if (v.Bis < v.Von) v.Von = v.Bis; break;
                case "SV": v.StundeVon = wert.Length == 0 ? 1 : Math.Clamp(int.Parse(wert), 1, Math.Max(1, D.Zeitraster.StundenProTag)); break;
                case "SB": v.StundeBis = wert.Length == 0 || int.Parse(wert) >= D.Zeitraster.StundenProTag ? 99 : Math.Max(1, int.Parse(wert)); break;
                case "K": v.KlassenIds = VeranstaltungsAuswahl.Lesen(D, ElementTyp.Klasse, wert, v.Von, v.Bis); v.KlassenteilIds.RemoveAll(v.KlassenIds.Contains); break;
                case "KT": v.KlassenteilIds = VeranstaltungsAuswahl.Lesen(D, ElementTyp.Klasse, wert, v.Von, v.Bis); v.KlassenIds.RemoveAll(v.KlassenteilIds.Contains);
                    // Kl-Teil ohne Schülergruppe lässt den Unterricht der Klasse weiterlaufen. Steht die Klasse nur versehentlich in der schmalen
                    // Spalte neben „Klasse“, fiele das erst im Stundenplan auf: nachfragen, ob die ganze Klasse teilnimmt
                    var neueTeile = v.KlassenteilIds.Where(k => alt?.KlassenteilIds.Contains(k) != true).ToList();
                    if (neueTeile.Count > 0 && string.IsNullOrWhiteSpace(v.Schuelergruppe) && Ui.Frage(
                        $"Nimmt die ganze Klasse ({Ix.KKlassen(neueTeile)}) an der Veranstaltung teil?\n\n" +
                        "(Ja = der Unterricht der Klasse entfällt, Nein = nur ein Teil der Klasse nimmt teil, der Unterricht findet statt.)", "UntPlan - Frage", this))
                        VeranstaltungsAuswahl.Uebernehmen(v, VeranstaltungsAuswahl.Feld.Klassen, neueTeile);
                    break;
                case "L":
                    var namen = VeranstaltungsAuswahl.Lesen(D, ElementTyp.Lehrer, wert.Replace("???", ""), v.Von, v.Bis);
                    if (alt != null && OffenerTag(alt) is DateOnly tag)
                    {
                        // offene Plätze: neu eingetragene Lehrkräfte sind Ersatzlehrkräfte (nur für die Tage mit entfernter Lehrkraft)
                        var bisher = alt.LehrerAm(tag);
                        ersatz = namen.Where(n => !bisher.Contains(n) && !alt.LehrerIds.Contains(n)).ToList();
                        if (ersatz.Count == 0) v.LehrerIds = namen.Union(alt.Ersatz.Where(x => x.ErsatzId is null).Select(x => x.LehrerId)).Where(n => namen.Contains(n) || alt.LehrerIds.Contains(n)).Distinct().ToList();
                    }
                    else v.LehrerIds = namen;
                    break;
                case "R": v.RaumIds = VeranstaltungsAuswahl.Lesen(D, ElementTyp.Raum, wert, v.Von, v.Bis); break;
                case "G":
                    // unbekannter Grund: Hinweis, nichts ändern (nicht stillschweigend den Grund löschen)
                    v.GrundId = wert.Length == 0 ? null : D.Abwesenheitsgruende.FirstOrDefault(x => x.Kurzname.Equals(wert, StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new FormatException($"Absenzgrund \"{wert}\" ist nicht vorhanden.");
                    break;
                case "Z": v.Zaehlen = wert == "1"; break;
                case "ND": v.NichtDrucken = wert == "1"; break;
                case "F":
                    v.FachId = wert.Length == 0 ? null : D.Faecher.FirstOrDefault(x => x.Kurzname.Equals(wert, StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new FormatException($"Fach \"{wert}\" ist nicht vorhanden.");
                    break;
                case "SG":
                    // neue Schülergruppe (Handbuch Kap. 6.3): Rückfrage, ob der kollidierende Unterricht trotzdem stattfindet –
                    // Ja: die Klassen nehmen nur teilweise teil (Kl-Teil, Unterricht findet statt), Nein: Lehrkräfte werden freigesetzt
                    var neueGruppe = wert.Length > 0 && !VeranstaltungsLogik.Schuelergruppen(D).Contains(wert, StringComparer.OrdinalIgnoreCase);
                    v.Schuelergruppe = wert;
                    if (neueGruppe && v.KlassenIds.Count > 0 && Ui.Frage("Diese Schülergruppe ist noch nicht in Verwendung und wird deshalb neu angelegt.\n\n" +
                        "Soll der Unterricht, der mit der Veranstaltung kollidiert, trotzdem stattfinden?\n\n" +
                        "(Ja = keine Auswirkung auf den verplanten Unterricht, Nein = Lehrer werden freigesetzt.)", "UntPlan - Frage", this))
                    {
                        v.KlassenteilIds = v.KlassenteilIds.Union(v.KlassenIds).ToList();
                        v.KlassenIds.Clear();
                    }
                    break;
                case "W": v.Wert = wert.Length == 0 ? null : decimal.Parse(wert.Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture); break;
                default: return;
            }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException or OverflowException)
        {
            NachZellwechsel(Neuaufbau);
            Steuerelemente.Tabellenbedienung.Ungueltig(_g, e.RowIndex, e.ColumnIndex, wert,
                ex is FormatException { Message: { Length: > 0 } m } && !m.StartsWith("Input") && !m.StartsWith("The input") ? m : $"Die Eingabe „{wert}“ ist ungültig.");
            return;
        }
        if (alt is null && string.IsNullOrWhiteSpace(v.Text) && v.KlassenIds.Count == 0 && v.KlassenteilIds.Count == 0 && v.LehrerIds.Count == 0) return;
        if (ersatz.Count > 0 && alt != null)
        {
            var id = alt.Id;
            var tage = alt.Ersatz.Where(x => x.ErsatzId is null && x.Datum >= Von && x.Datum <= Bis).OrderBy(x => x.Datum).ToList();
            // mehr neue Lehrkräfte als offene Plätze (z. B. „Alle“ gewählt): die übrigen nehmen zusätzlich an der Veranstaltung teil
            var zusaetzlich = ersatz.Skip(tage.Count).ToList();
            Aendern("Ersatzlehrkraft für Veranstaltung", AenderungsArt.Vertretung, d =>
            {
                var i = 0;
                foreach (var x in tage)
                    VeranstaltungsLogik.ErsatzSetzen(d, id, x.Datum, x.LehrerId, ersatz[Math.Min(i++, ersatz.Count - 1)]);
                if (zusaetzlich.Count > 0 && d.Veranstaltungen.FirstOrDefault(x => x.Id == id) is { } va)
                {
                    VeranstaltungsAuswahl.Uebernehmen(va, VeranstaltungsAuswahl.Feld.Lehrer, zusaetzlich);
                    Vertretungen.Aktualisieren(d, va.Von, va.Bis);
                }
            });
            NachZellwechsel(Neuaufbau);
            return;
        }
        // nur hineingeklickt, nichts geändert: keine Rückgängig-Stufe, keine Umsortierung – die Zeile zeigt wieder ihren gespeicherten Stand
        if (alt != null && System.Text.Json.JsonSerializer.Serialize(v) == System.Text.Json.JsonSerializer.Serialize(alt))
        {
            _laedt = true;
            try { ZeileSetzen(zeile, alt); }
            finally { _laedt = false; }
            return;
        }
        Speichern(v, alt);
    }

    /// <summary>Datum einer Zelle lesen; ungültig: verständlicher deutscher Hinweis statt der Systemmeldung.</summary>
    private static DateOnly DatumLesen(string wert, DateOnly bisher)
    {
        try { return Ui.DatumLesen(wert, bisher); }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new FormatException($"„{wert}“ ist kein gültiges Datum. Bitte im Format TT.MM.JJJJ eingeben.");
        }
    }

    /// <summary>
    /// Entscheidungsfenster, wenn die Veranstaltung Prüfungen ihrer Klassen bzw. Aufsichten überdeckt. Ergebnis: abzusagende Prüfungen
    /// (leer = alle finden statt), null = Eingabe abgebrochen.
    /// </summary>
    private List<int>? PruefungenEntscheiden(Veranstaltung v, Veranstaltung? alt)
    {
        var absagen = new List<int>();
        var liste = Pruefungskollision.NeuBetroffen(D, v, alt);
        if (liste.Count == 0) return absagen;
        const string titel = "UntPlan - Prüfung während der Veranstaltung";
        var einzeln = liste.Count == 1;
        var zeilen = string.Join("\n", liste.Take(12).Select(k => "• " + Pruefungskollision.Beschreibung(D, k, v))) + (liste.Count > 12 ? $"\n… und {liste.Count - 12} weitere" : "");
        var knoepfe = einzeln ? new[] { "Prüfung findet statt", "Prüfung absagen" } : new[] { "Alle finden statt", "Alle absagen", "Einzeln entscheiden" };
        switch (Ui.Auswahl($"Während der Veranstaltung {(einzeln ? "ist eine Prüfung" : $"sind {liste.Count} Prüfungen")} eingetragen:\n\n{zeilen}\n\n" +
                           $"Soll{(einzeln ? " die Prüfung" : "en die Prüfungen")} trotzdem stattfinden?", titel, knoepfe, 0, null, this))
        {
            case 0: break;
            case 1: absagen.AddRange(liste.Select(k => k.Id)); break;
            case 2 when !einzeln:
                foreach (var k in liste)
                    switch (Ui.Auswahl($"{Pruefungskollision.Beschreibung(D, k, v)}\n\nSoll die Prüfung trotzdem stattfinden?", titel, new[] { "Prüfung findet statt", "Prüfung absagen" }, 0, null, this))
                    {
                        case 0: break;
                        case 1: absagen.Add(k.Id); break;
                        default: return null;
                    }
                break;
            default: return null;
        }
        return absagen;
    }

    private void Speichern(Veranstaltung v, Veranstaltung? alt)
    {
        if (PruefungenEntscheiden(v, alt) is not { } absagen) { NachZellwechsel(Neuaufbau); return; }
        Aendern(alt is null ? "Veranstaltung" : "Veranstaltung geändert", AenderungsArt.Vertretung, d =>
        {
            if (alt != null) d.Veranstaltungen.RemoveAll(x => x.Id == alt.Id);
            else v.Id = d.NeueId();
            d.Veranstaltungen.Add(v);
            if (alt is null) _springeZu = v.Id;
            var von = alt is null || v.Von < alt.Von ? v.Von : alt.Von;
            var bis = alt is null || v.Bis > alt.Bis ? v.Bis : alt.Bis;
            Vertretungen.Aktualisieren(d, von, bis);
            if (absagen.Count > 0) Pruefungskollision.Absagen(d, absagen);
        });
        NachZellwechsel(Neuaufbau);
    }

    /// <summary>Kurznamen bzw. „Alle …“ / „Alle … außer …“ lesen.</summary>
    internal static List<int> Kurznamen(ElementTyp typ, string text) => VeranstaltungsAuswahl.Lesen(AppZustand.D, typ, text);

    private static Veranstaltung Kopie(Veranstaltung v) => System.Text.Json.JsonSerializer.Deserialize<Veranstaltung>(System.Text.Json.JsonSerializer.Serialize(v))!;

    private void KopierenMerken()
    {
        if (_g.CurrentRow?.Tag is not Veranstaltung v) return;
        _zwischenablage = Kopie(v);
    }

    /// <summary>Strg+V: kopierte Veranstaltung am eingestellten Datum einfügen.</summary>
    private void Einfuegen()
    {
        if (_zwischenablage is null) { Ui.Info("Bitte zuerst eine Veranstaltung markieren und mit Strg+C kopieren."); return; }
        var neu = VeranstaltungsLogik.Kopieren(_zwischenablage, Von);
        Speichern(neu, null);
    }

    private void Springen(int nr)
    {
        if (D.Veranstaltungen.FirstOrDefault(x => x.Id == nr) is not { } va) { Ui.Info($"Die Veranstaltung Nr. {nr} gibt es nicht."); return; }
        if (va.Bis < Von || va.Von > Bis)
        {
            _zeitraum.ArtSetzen(Zeitraumart.VonBis);
            _laedt = true;
            _von.Value = va.Von.ToDateTime(TimeOnly.MinValue);
            _bis.Value = va.Bis.ToDateTime(TimeOnly.MinValue);
            _laedt = false;
            Neuaufbau();
        }
        foreach (DataGridViewRow r in _g.Rows) if (r.Tag is Veranstaltung x && x.Id == nr) _g.CurrentCell = r.Cells[1];
    }

    private int _sortierung;
    private string _filter = "";
    private ToolStripButton _filterKnopf = null!;

    private bool FilterPasst(Veranstaltung v) => _filter.Length == 0
        || new[] { v.Id.ToString(), Feldtext(v, ElementTyp.Klasse, v.KlassenIds), LehrerText(v), Feldtext(v, ElementTyp.Raum, v.RaumIds), v.Text, v.Schuelergruppe,
            D.Abwesenheitsgruende.FirstOrDefault(g => g.Id == v.GrundId)?.Kurzname ?? "" }
            .Any(t => t?.Contains(_filter, StringComparison.CurrentCultureIgnoreCase) == true);

    /// <summary>Filter wie in den Absenzen: nur Veranstaltungen, deren Nummer, Elemente, Grund oder Text den Suchtext enthalten.</summary>
    private void FilterSetzen()
    {
        var text = Ui.Eingabe("Nur Veranstaltungen anzeigen, deren Nummer, Klasse, Lehrkraft, Raum, Grund oder Text Folgendes enthält (leer = alle):", "Filter", _filter);
        if (text is null) return;
        _filter = text.Trim();
        _filterKnopf.Checked = _filter.Length > 0;
        _filterKnopf.ToolTipText = _filter.Length > 0 ? $"Filter: {_filter}" : "Filter";
        Neuaufbau();
    }

    /// <summary>Seitenlayout: Seitenansicht bzw. Druck der angezeigten Liste.</summary>
    private void Drucken(bool vorschau) =>
        ListenDruck.DruckenTabelle(this, $"Veranstaltungen: {Format.Datum(Von)}{(Bis != Von ? " bis " + Format.Datum(Bis) : "")}", _g, vorschau, zeilenFilter: r => r.Tag != null);

    private void Neu()
    {
        var v = new Veranstaltung { Von = Von, Bis = Von, Text = "Exkursion" };
        if (!VeranstaltungDialog.Zeigen(this, v)) return;
        Speichern(v, null);
    }

    private void Bearbeiten()
    {
        if (_g.CurrentRow?.Tag is not Veranstaltung alt) return;
        var v = Kopie(alt);
        if (!VeranstaltungDialog.Zeigen(this, v)) return;
        Speichern(v, alt);
    }

    private void Loeschen()
    {
        var liste = _g.SelectedCells.Cast<DataGridViewCell>().Select(c => c.OwningRow.Tag).OfType<Veranstaltung>().Distinct().ToList();
        if (!Ui.LoeschenBestaetigen(liste.Count, "Veranstaltung", "Veranstaltungen", liste.Count == 1 ? liste[0].Text : null)) return;
        var ids = liste.Select(v => v.Id).ToHashSet();
        Aendern("Veranstaltung löschen", AenderungsArt.Vertretung, d =>
        {
            d.Veranstaltungen.RemoveAll(v => ids.Contains(v.Id));
            Vertretungen.Aktualisieren(d, liste.Min(v => v.Von), liste.Max(v => v.Bis));
        });
    }
}
