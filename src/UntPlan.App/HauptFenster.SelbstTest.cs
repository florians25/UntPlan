using UntPlan.App.Dialoge;
using UntPlan.App.Fenster;
using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Optimierung;

namespace UntPlan.App;

/// <summary>
/// Selbsttest (Aufruf: UntPlan.exe --selbsttest=Ordner): öffnet mit der Beispielschule nacheinander alle Fenster
/// und Dialoge, speichert je ein Bildschirmfoto und protokolliert Fehler in selbsttest.log. Für CI und Dokumentation.
/// </summary>
public sealed partial class HauptFenster
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, int daten, UIntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte taste, byte scan, uint flags, UIntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr ctx);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [System.Runtime.InteropServices.DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int art, out uint x, out uint y);

    /// <summary>Selbsttest V44: gleicher Inhalt auf verschiedenen Zeichenwegen (0 direkt GDI, 1 doppelt gepuffert, 2 GDI+, 3 eigener kompatibler Puffer).</summary>
    private sealed class DpiProbe : Control
    {
        private readonly int _art;
        public DpiProbe(int art)
        {
            _art = art;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, art == 1);
        }
        private void Inhalt(Graphics g)
        {
            g.Clear(Color.White);
            using var p = new Pen(Color.Black);
            g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            for (var x = 30; x < Width; x += 30) g.DrawLine(p, x, 0, x, 40);
            g.DrawLine(p, 0, 40, Width, 40);
            if (_art == 2) g.DrawString("Mo Di .?E? 0123", Ui.Schrift, Brushes.Black, 4, 48);
            else TextRenderer.DrawText(g, "Mo Di .?E? 0123", Ui.Schrift, new Point(4, 48), Color.Black);
            TextRenderer.DrawText(g, "Stundenplan", new Font("Arial", 8.25f, FontStyle.Bold), new Point(4, 68), Color.Black);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (_art != 3) { Inhalt(e.Graphics); return; }
            var hdc = e.Graphics.GetHdc();
            try
            {
                var mem = CreateCompatibleDC(hdc);
                var bmp = CreateCompatibleBitmap(hdc, Width, Height);
                var alt = SelectObject(mem, bmp);
                using (var g = Graphics.FromHdc(mem)) Inhalt(g);
                BitBlt(hdc, 0, 0, Width, Height, mem, 0, 0, 0x00CC0020);
                SelectObject(mem, alt);
                DeleteObject(bmp);
                DeleteDC(mem);
            }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr o);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr ziel, int x, int y, int w, int h, IntPtr quelle, int qx, int qy, uint rop);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr hwnd, int index);

    /// <summary>Schnelle Druckprobe (UntPlan.exe --druckprobe=Ordner): Beispielschule planen, Stundenplandrucke als Bilder speichern, beenden.</summary>
    internal void Druckprobe(string ordner)
    {
        Directory.CreateDirectory(ordner);
        var d = Demo.Beispielschule();
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Seed = 1 });
        d.AktivePeriode.Plan = erg.OrderBy(e => e.Kennzahlen.Bewertung).First().Plan;
        d.Einstellungen.Adresse = "Asselborner Weg 101, 51429 Bergisch Gladbach";
        AppZustand.Setzen(new Dokument(d));
        // ein einzelner Plan im kleinen Format: trotzdem das vollständige Formular mit Unterrichtsliste
        StundenplanDruck.Bilder(ElementTyp.Klasse, new List<int> { d.Klassen[0].Id }, new StundenplanFormat { Typ = ElementTyp.Klasse, Gross = false, Schriftgroesse = 8 })[0]
            .Save(Path.Combine(ordner, "druck_einzeln_klein.png"));
        foreach (var (typ, name) in new[] { (ElementTyp.Klasse, "klasse"), (ElementTyp.Lehrer, "lehrer"), (ElementTyp.Raum, "raum") })
        {
            var ids = Stammdaten.Sortiert(d, typ).Take(2).Select(e => e.Id).ToList();
            StundenplanDruck.Bilder(typ, ids, new StundenplanFormat { Typ = typ, Gross = true, Schriftgroesse = 10 })[0].Save(Path.Combine(ordner, $"druck_{name}.png"));
            StundenplanDruck.Bilder(typ, ids, new StundenplanFormat { Typ = typ, Gross = false, Schriftgroesse = 8 })[0].Save(Path.Combine(ordner, $"druck_{name}_klein.png"));
        }
        File.WriteAllText(Path.Combine(ordner, "druckprobe.log"), "ENDE");
        Close();
    }

    /// <summary>
    /// Selbsttestszene wie im Vorbild (Bilder 308, 348 bis 352): größere Schule (vierfach: Jahrgänge 5 bis 10 mit je vier Parallelklassen) und Kürzel im Aufbau des
    /// Vorbilds, Klassen zweistellig mit Großbuchstaben („05A“), Lehrkräfte fünf Zeichen aus Nach- und Vorname („MülAn“), Räume mit
    /// Gebäudebuchstabe („A101“). Alle Namen sind frei erfunden; die Nutzerdaten bleiben unberührt (nur in der Szene verwendet).
    /// </summary>
    internal static void VorbildDaten(Schuldatei x)
    {
        var klassen0 = x.Klassen.Count;
        var lehrer0 = x.Lehrer.Count;
        var raeume0 = x.Raeume.Count;
        Demo.Vervielfachen(x, 4);
        // weitere erfundene Namen für die Kopien der Lehrkräfte
        string[] nach = { "Albers", "Bauer", "Conrad", "Dietz", "Ebert", "Franke", "Graf", "Haas", "Ilg", "Jansen", "Kaiser", "Lorenz", "Mertens", "Nagel",
            "Otto", "Peters", "Quast", "Roth", "Seidel", "Thiel", "Ulrich", "Vogt", "Winter", "Xander", "Yilmaz", "Ziegler", "Arnold", "Brandt", "Busch", "Dorn",
            "Engel", "Fuchs", "Gerber", "Hahn", "Jung", "Kraus", "Lindner", "Marx", "Nowak", "Pohl", "Rausch", "Sauer", "Ternes", "Voss" };
        string[] vor = { "Anja", "Bernd", "Carla", "Dirk", "Eva", "Felix", "Greta", "Holger", "Ines", "Jonas", "Karin", "Lukas", "Maren", "Nils", "Olga",
            "Paul", "Rita", "Sven", "Tanja", "Uwe", "Vera", "Willi" };
        for (var i = lehrer0; i < x.Lehrer.Count; i++)
        {
            x.Lehrer[i].Langname = nach[(i - lehrer0) % nach.Length];
            x.Lehrer[i].Vorname = vor[(i - lehrer0 + (i - lehrer0) / nach.Length) % vor.Length];
        }
        var vergeben = new HashSet<string>();
        foreach (var l in x.Lehrer)
        {
            static string Teil(string t, int n) => t.Length <= n ? t : t[..n];
            var k = Teil(l.Langname, 3) + Teil(l.Vorname, 2);
            var basis = k;
            for (var n = 2; !vergeben.Add(k); n++) k = Teil(basis, 4) + n;
            l.Kurzname = k;
        }
        // Klassen: Jahrgang zweistellig, Parallelklassen fortlaufend A, B, C … (über die Kopien hinweg); Oberstufe EF, Q1, Q2
        // Kopien 2 und 4 werden zu den Jahrgängen 8 bis 10, Kopien 3 und 4 liefern die Parallelklassen C und D
        var oberstufe = new[] { "EF", "Q1", "Q2", "IK" };
        var zaehler = new Dictionary<string, int>();
        var ob = 0;
        for (var i = 0; i < x.Klassen.Count; i++)
        {
            var k = x.Klassen[i];
            var kopie = i / Math.Max(1, klassen0);
            if (int.TryParse(k.Jahrgang, out var jg))
            {
                if (kopie % 2 == 1) { jg += 3; k.Jahrgang = jg.ToString(); }
                var n = zaehler[k.Jahrgang] = zaehler.GetValueOrDefault(k.Jahrgang) + 1;
                k.Kurzname = $"{jg:00}{(char)('A' + n - 1)}";
            }
            else k.Kurzname = oberstufe[Math.Min(ob++, oberstufe.Length - 1)];
            k.Langname = "Klasse " + k.Kurzname;
        }
        // Räume: Klassenräume mit Gebäudebuchstabe je Kopie (A101, B101, C101), Fachräume fortlaufend nummeriert
        var fach = new Dictionary<string, int>();
        for (var i = 0; i < x.Raeume.Count; i++)
        {
            var r = x.Raeume[i];
            var kopie = i / Math.Max(1, raeume0);
            var basis = new string(r.Kurzname.TakeWhile(char.IsLetter).ToArray());
            var ziffern = new string(r.Kurzname.SkipWhile(char.IsLetter).TakeWhile(char.IsDigit).ToArray());
            if (basis == "R" && ziffern.Length >= 3) r.Kurzname = $"{(char)('A' + kopie)}{ziffern[..3]}";
            else { var n = fach[basis] = fach.GetValueOrDefault(basis) + 1; r.Kurzname = $"{basis}{n}"; }
        }
        // Fächer wie im Vorbild ohne eigene Farben (Spalte „Stundenplan“ im Vertretungsvorschlag weiß mit schwarzer Schrift)
        foreach (var f in x.Faecher) { f.Hintergrund = 0; f.Vordergrund = 0; }
        // Reihenfolge der Listen wie im Vorbild alphabetisch nach Kürzel (05A, 05B, 05C …)
        var i0 = 0;
        foreach (var k in x.Klassen.OrderBy(k => k.Kurzname, StringComparer.Ordinal)) k.Sortierung = i0++;
        i0 = 0;
        foreach (var l in x.Lehrer.OrderBy(l => l.Kurzname, StringComparer.Ordinal)) l.Sortierung = i0++;
        i0 = 0;
        foreach (var r in x.Raeume.OrderBy(r => r.Kurzname, StringComparer.Ordinal)) r.Sortierung = i0++;
    }

    internal void SelbstTest(string ordner)
    {
        Directory.CreateDirectory(ordner);
        WindowState = FormWindowState.Normal;
        Bounds = Screen.PrimaryScreen?.Bounds ?? Bounds;
        var log = new List<string>();
        Ui.FehlerProtokoll = new List<string>();
        var d = Demo.Beispielschule();
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Seed = 1 });
        d.AktivePeriode.Plan = erg.OrderBy(e => e.Kennzahlen.Bewertung).First().Plan;
        var heute = DateOnly.FromDateTime(DateTime.Today);
        var tag = Kalender.IstUnterrichtstag(d, heute) ? heute : Kalender.NaechsterUnterrichtstag(d, heute);
        var krank = d.Lehrer.OrderByDescending(l => d.Unterrichte.Count(u => u.LehrerIds.Contains(l.Id))).First();
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = krank.Id, Von = tag, Bis = tag, GrundId = d.Abwesenheitsgruende.FirstOrDefault()?.Id });
        if (d.Klassen.FirstOrDefault(k => k.Jahrgang == "7") is { } fahrt)
            d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Klasse, ElementId = fahrt.Id, Von = tag, Bis = tag, Text = "Exkursion" });
        // Veranstaltung (Sportwoche) mit einer wegen Krankheit entfernten Lehrkraft: Vertreter „…,?“ und rotes ??? im Veranstaltungsfenster
        if (d.Klassen.FirstOrDefault(k => k.Jahrgang == "5") is { } sportKlasse)
        {
            var vaLehrer = d.Lehrer.Where(l => l.Id != krank.Id).Take(2).Select(l => l.Id).Append(krank.Id).ToList();
            var va = new Veranstaltung { Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = 1, StundeBis = 99, KlassenIds = new() { sportKlasse.Id }, LehrerIds = vaLehrer, Text = "Sportwoche" };
            d.Veranstaltungen.Add(va);
            va.Ersatz.Add(new VeranstaltungsErsatz { Datum = tag, LehrerId = krank.Id, AbwesenheitId = d.Abwesenheiten[0].Id });
        }
        Core.Module.Pausenaufsichten.Optimieren(d);
        d.Tagestexte.Add(new Tagestext { Datum = tag, Text = "Heute 7. Stunde Lehrerkonferenz – Unterricht endet nach der 6. Stunde." });
        AppZustand.Setzen(new Dokument(d));

        // gespeicherte Spaltenlayouts bzw. Ansicht der Vertretungsliste (aus früheren Läufen) nicht übernehmen: Standard wie im Vorbild
        foreach (var k in AppZustand.Einstellungen.Tabellenlayouts.Keys.Where(k => k.StartsWith("VertretungenFenster", StringComparison.Ordinal)).ToList())
            AppZustand.Einstellungen.Tabellenlayouts.Remove(k);
        AppZustand.Einstellungen.Vertretungsansicht = "Klasse - Standard";
        AppZustand.Einstellungen.VertretungsFelder.Clear();
        // Ja/Nein-Abfragen (z. B. „Soll die Verlegung rückgängig gemacht werden?“) nicht modal: mit Ja beantworten und protokollieren
        var fragen = new List<string>();
        Ui.FrageAntwort = (text, _) => { fragen.Add(text); return true; };
        // Hinweise (z. B. „Stundenplanänderungen nacherfasst“) nicht modal: protokollieren
        var hinweise = new List<string>();
        Ui.InfoAntwort = (text, _) => hinweise.Add(text);
        var logPfad = Path.Combine(ordner, "selbsttest.log");
        File.WriteAllText(logPfad, "");
        // UNTPLAN_SCHRITTE (regulärer Ausdruck): nur passende Schritte ausführen (schnelle Prüfung einzelner Fenster, z. B. bei 150 % Skalierung)
        var schrittFilter = Environment.GetEnvironmentVariable("UNTPLAN_SCHRITTE") is { Length: > 0 } sf ? new System.Text.RegularExpressions.Regex(sf) : null;
        void Schritt(string name, Action aktion, int ribbonSeite = -1, bool schliessen = true)
        {
            if (schrittFilter != null && !schrittFilter.IsMatch(name)) return;
            var vorher = log.Count;
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            File.AppendAllText(logPfad, $"START {name}{Environment.NewLine}");
            try
            {
                if (schliessen) AlleSchliessen();
                if (ribbonSeite >= 0) { _ribbon.AktiveSeite = ribbonSeite; _ribbon.Invalidate(); }
                aktion();
                Warten(900);
                Foto(Path.Combine(ordner, name + ".png"));
                // jede Tabellenzelle wird beim Überfahren mit der Maus hervorgehoben (Text-, Auswahl- und Kontrollkästchen-Zellen)
                Steuerelemente.Auswahlbreite.AlleErfassen();
                // UP5: Rasterlinien aller Tabellen vollständig (keine verschwommenen/fehlenden Linien nach eigenen Zellzeichnern)
                var raster = Application.OpenForms.Cast<Form>().Where(f => f.Visible && f != this).SelectMany(RasterPruefen).ToList();
                if (raster.Count > 0) log.Add($"INFO  {name}: Rasterlinien abweichend (eigene Zellrahmen?): {string.Join(", ", raster)}");
                var hover = Application.OpenForms.Cast<Form>().Where(f => f.Visible && f != this).SelectMany(HoverPruefen).ToList();
                if (hover.Count > 0) log.Add($"FEHLER {name}: Zellen ohne Hover-Hervorhebung: {string.Join(", ", hover)}");
                if (Ui.FehlerProtokoll is { Count: > 0 } fp)
                {
                    log.Add($"FEHLER {name}: {string.Join(Environment.NewLine, fp)}");
                    fp.Clear();
                }
                else log.Add($"OK    {name}");
            }
            catch (Exception ex)
            {
                log.Add($"FEHLER {name}: {ex}");
            }
            foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f != this && f.Owner == this && !f.IsMdiChild).ToList()) f.Close();
            // Laufzeit langer Schritte (Build-Selbsttest muss deutlich unter 20 Minuten bleiben)
            if (uhr.Elapsed.TotalSeconds >= 10) log.Add($"ZEIT  {name}: {uhr.Elapsed.TotalSeconds:0} s");
            // schrittweise mitschreiben, damit bei einem Absturz sichtbar bleibt, wo er passierte
            File.AppendAllLines(logPfad, log.Skip(vorher));
        }

        T Max<T>(T f) where T : Form
        {
            f.WindowState = FormWindowState.Maximized;
            return f;
        }

        Schritt("01_Arbeitsbereich", StandardFenster, 0);
        void KopfPruefen(string modus)
        {
            // Sprint 6: Programmkopf wie im Vorbild 2026 – keine Windows-Titelleiste, ein Balken in der Modusfarbe, Titel mittig, helle Registerkarte
            if (!NativerRahmen && FormBorderStyle != FormBorderStyle.None) throw new InvalidOperationException("Hauptfenster hat noch die Windows-Titelleiste");
            if (_schnell.BackColor != Ui.Titel || _ribbon.Rechts.BackColor != Ui.Titel) throw new InvalidOperationException($"Kopf nicht in der Modusfarbe ({modus})");
            _schnell.Refresh();
            var t = KopfTitelBereich;
            if (t.IsEmpty) throw new InvalidOperationException("Fenstertitel wird im Kopf nicht gezeichnet");
            var mitte = t.X + t.Width / 2;
            if (Math.Abs(mitte - _schnell.Width / 2) > _schnell.Width / 6) throw new InvalidOperationException($"Titel nicht mittig: {t} bei Breite {_schnell.Width}");
            // wie im Vorbild (Bild 308): Trennlinie, Fensterknöpfe 1 bis 3, Trennlinie, Knopf der Fensteranordnungen
            if (_ribbon.Rechts.Items.OfType<ToolStripButton>().Count() != 4 || _ribbon.Rechts.Items.OfType<ToolStripSeparator>().Count() != 2)
                throw new InvalidOperationException("Fensterknöpfe rechts in der Registerleiste nicht wie im Vorbild");
            if (!Text.StartsWith("UntPlan") || !Text.Contains("-  Stundenplan ")) throw new InvalidOperationException("Fenstertitel nicht wie im Vorbild: " + Text);
            using var bild = new Bitmap(_ribbon.Width, _ribbon.Height);
            _ribbon.DrawToBitmap(bild, new Rectangle(Point.Empty, bild.Size));
            // gewählte Registerkarte: Akzentlinie bzw. im Vertretungsmodus (Vorlage) das dunkle Kontextband über „Vertretungsplanung“
            var akzentGefunden = Enumerable.Range(0, Math.Min(bild.Width, 900)).Any(x => bild.GetPixel(x, 3).ToArgb() == Steuerelemente.Ribbon.Akzent.ToArgb() ||
                (Ui.Vertretungsmodus && bild.GetPixel(x, 1).ToArgb() == Steuerelemente.Ribbon.KontextDunkel.ToArgb()));
            if (!akzentGefunden) throw new InvalidOperationException("Gewählte Registerkarte ohne Akzentlinie");
            log.Add($"INFO  Kopf ({modus}): „{Text}“ mittig bei {mitte}/{_schnell.Width}, Farbe {Ui.Titel.R},{Ui.Titel.G},{Ui.Titel.B}");
        }
        Schritt("01a_Programmkopf", () => KopfPruefen("Stundenplanung"), 1, false);
        Schritt("02_Klassen", () => Max(Oeffnen<StammdatenFenster>("st:Klasse", () => new StammdatenFenster(ElementTyp.Klasse))), 1);
        Schritt("03_Lehrer", () => Max(Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer))), 1);
        Schritt("04_Raeume", () => Max(Oeffnen<StammdatenFenster>("st:Raum", () => new StammdatenFenster(ElementTyp.Raum))), 1);
        Schritt("05_Faecher", () => Max(Oeffnen<StammdatenFenster>("st:Fach", () => new StammdatenFenster(ElementTyp.Fach))), 1);
        Schritt("06_Zeitwuensche", () => Max(ZeitwuenscheFenster.Zeigen(ElementTyp.Lehrer, AppZustand.D.Lehrer.First().Id)), 1);
        Schritt("07_Unterricht", () => Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse))), 1);
        Schritt("08_Stundenplan_Klasse", () => Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false)), 3);
        Schritt("09_Stundenplan_Lehrer", () => Max(StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false)), 3);
        Schritt("09a_Stundenplan_Einzelstunden_Pausen", () =>
        {
            var f = Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false));
            f.FormatAnzeigen(new StundenplanFormat { Name = "Klassenplan Einzelstunden", Typ = ElementTyp.Klasse, Einzelstunden = true, PausenAnzeigen = true, Schriftgroesse = 9 });
            if (AppZustand.D.Stundenplan.FirstOrDefault(p => f.Plan.StundenAm(p.Tag, p.Stunde).Contains(p)) is { } erste) f.StundeAnklicken(erste);
        }, 3);
        // Sprint 6: Formatdialog wie im Vorbild (Allgemein | Auswahl (Bereich) | Layout 1 | Layout 2 | HTML), Grundformen, Stundenplan-Stunde
        Form? formatDialog = null;
        StundenplanFormat FormatTest() => new() { Name = "Klassenplan", Typ = ElementTyp.Klasse, Einzelstunden = true, PausenAnzeigen = true, Farbe = FarbeNach.Lehrer };
        Bitmap PlanBild(Steuerelemente.PlanAnsicht pa)
        {
            var bmp = new Bitmap(Math.Max(10, pa.Width), Math.Max(10, pa.Height));
            pa.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
            return bmp;
        }
        T Feld<T>(Form f, string name) where T : Control => StundenplanEinstellungenDialog.AlleKontrollen(f).OfType<T>().First(c => c.Name == name || c.Text == name);
        void FormatKarte(string karte, Action<Form>? aktion = null)
        {
            formatDialog = StundenplanEinstellungenDialog.Anzeigen(this, FormatTest(), ElementTyp.Klasse, AppZustand.D.Klassen.First().Id);
            if (!formatDialog.Text.StartsWith("Format 01 - Einzelstundenplan Tage waagrecht, Stunden senkrecht")) throw new InvalidOperationException("Titel des Formatdialogs: " + formatDialog.Text);
            StundenplanEinstellungenDialog.KarteWaehlen(formatDialog, karte);
            Warten(150);
            aktion?.Invoke(formatDialog);
        }
        Schritt("09b_Stundenplan_Formatdialog", () => FormatKarte("Allgemein"), 3);
        Schritt("09b1_Format_Auswahl_Bereich", () => FormatKarte("Auswahl (Bereich)", d =>
        {
            Feld<TextBox>(d, "VonStunde").Text = "2";
            Feld<TextBox>(d, "BisStunde").Text = "5";
            Feld<TextBox>(d, "BisWochenstunde").Text = Core.Planung.Planungsdienst.Tagname(AppZustand.D, 3) + "-5";
            Warten(100);
            var v = StundenplanEinstellungenDialog.Vorschau(d);
            using var _ = PlanBild(v);
            if (v.SichtbarerBereich != (2, 5, 0, 3)) throw new InvalidOperationException($"Bereich wirkt nicht auf die Vorschau: {v.SichtbarerBereich}");
            if (Feld<TextBox>(d, "VonWochenstunde").Text != Core.Planung.Planungsdienst.Tagname(AppZustand.D, 0) + "-2") throw new InvalidOperationException("Wochenstunden folgen nicht der Stunden-Nummer: " + Feld<TextBox>(d, "VonWochenstunde").Text);
            log.Add($"INFO  Format-Bereich: Stunden {v.SichtbarerBereich.VonStunde}–{v.SichtbarerBereich.BisStunde}, Tage {v.SichtbarerBereich.VonTag}–{v.SichtbarerBereich.BisTag}");
        }), 3);
        Schritt("09b2_Format_Layout1", () => FormatKarte("Layout 1", d =>
        {
            Feld<TextBox>(d, "DickerStrichVor").Text = "3";
            Feld<TextBox>(d, "DoppelstrichVor").Text = "5";
            Feld<CheckBox>(d, "TrennstrichTage").Checked = true;
            var versenkt = StundenplanEinstellungenDialog.AlleKontrollen(d).OfType<GroupBox>().First(g => g.Text == "Freie Stunden").Controls.Cast<Control>()
                .SelectMany(StundenplanEinstellungenDialog.AlleKontrollen).OfType<RadioButton>().First(r => r.Text == "Versenkt");
            versenkt.Checked = true;
            Warten(100);
            var v = StundenplanEinstellungenDialog.Vorschau(d);
            using var _ = PlanBild(v);
            if (!v.GezeichneteLinien.Contains("dick vor 3") || !v.GezeichneteLinien.Contains("doppelt vor 5") || !v.GezeichneteLinien.Any(x => x.StartsWith("tag vor")))
                throw new InvalidOperationException("Linien aus Layout 1 fehlen: " + string.Join(", ", v.GezeichneteLinien));
            if (v.Format.FreieStunden.Raeumlich != Raeumlich.Versenkt) throw new InvalidOperationException("Räumliche Gestaltung wird nicht übernommen");
            log.Add("INFO  Layout 1: " + string.Join(", ", v.GezeichneteLinien));
        }), 3);
        Schritt("09b3_Format_Layout2", () => FormatKarte("Layout 2", d =>
        {
            var stern = Feld<CheckBox>(d, "Fixierung mit * kennzeichnen");
            stern.Checked = false;
            if (StundenplanEinstellungenDialog.Vorschau(d).Format.FixierungMitStern) throw new InvalidOperationException("Layout 2 wird nicht übernommen");
            stern.Checked = true;
        }), 3);
        Schritt("09b4_Format_HTML", () => FormatKarte("HTML"), 3);
        Schritt("09b5_Stundenplanformate_Grundformen", () =>
        {
            var g = StundenplanGrundformDialog.Anzeigen(this);
            var formen = StundenplanEinstellungenDialog.AlleKontrollen(g).OfType<RadioButton>().Select(r => r.Text).ToList();
            if (!new[] { "Format 01", "Format 10", "Format 11", "Format 20", "Format 21", "Format 30", "Format 40" }.All(formen.Contains))
                throw new InvalidOperationException("Grundformen unvollständig: " + string.Join(", ", formen));
        }, 3);
        Schritt("09b6_Stundenplan_Stunde_Editor", () =>
        {
            var f = FormatTest();
            var d = StundenplanStundeDialog.Anzeigen(this, f, ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, out var ergebnis);
            d.WindowState = FormWindowState.Normal;
            var ed = StundenplanStundeDialog.EditorVon(d);
            ed.Hinzufuegen(StundenFeldArt.Fach, null);
            ed.Hinzufuegen(StundenFeldArt.Lehrer, null);
            ed.Ausgewaehlt!.Kursiv = true;
            ed.Hinzufuegen(StundenFeldArt.Raum, null);
            ed.Ausrichten();
            Warten(150);
            var neu = ergebnis();
            if (neu.Felder.Count != 3 || neu.Standardformat) throw new InvalidOperationException($"Editor liefert {neu.Felder.Count} Felder, Standardformat={neu.Standardformat}");
            if (ed.Felder[1].Beschriftung != "1Lehrer") throw new InvalidOperationException("Beschriftung wie im Vorbild erwartet („1Lehrer“): " + ed.Felder[1].Beschriftung);
            // der Stundenplan zeichnet die eigenen Felder
            var plan = new Steuerelemente.PlanAnsicht { Typ = ElementTyp.Klasse, ElementId = AppZustand.D.Klassen.First().Id, Format = neu, Width = 700, Height = 520, Bearbeitbar = false };
            using (PlanBild(plan)) { }
            var arten = plan.GezeichneteFelder.Select(x => x.Art).Distinct().ToList();
            if (!arten.Contains(StundenFeldArt.Lehrer) || !arten.Contains(StundenFeldArt.Fach)) throw new InvalidOperationException("Plan zeichnet die eigenen Felder nicht: " + string.Join(",", arten));
            log.Add($"INFO  Stundenplan-Stunde: {neu.Felder.Count} Felder, gezeichnet {plan.GezeichneteFelder.Count} (z. B. {string.Join(" | ", plan.GezeichneteFelder.Take(3).Select(x => x.Text))})");
            plan.Dispose();
        }, 3);
        Schritt("09b7_Format10_Stunden_waagrecht", () =>
        {
            var f = FormatTest();
            f.Grundform = Grundform.Format10;
            f.Name = "Format 10 (Selbsttest)";
            var sp = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false);
            sp.WindowState = FormWindowState.Normal;
            sp.Bounds = new Rectangle(10, 10, 900, 420);
            sp.Plan.Format = f;
            Warten(200);
            sp.Plan.Refresh();
            using (PlanBild(sp.Plan)) { }
            if (!sp.Plan.Transponiert) throw new InvalidOperationException("Format 10 nicht transponiert");
            log.Add("INFO  Format 10: Stunden waagrecht, Tage senkrecht");
        }, 3);
        Schritt("09c_Tauschpfeil_Stundenplan", () =>
        {
            // Stunde einer Klasse „ziehen“ und über eine Stunde stellen, mit der kollisionsfrei getauscht werden kann
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            foreach (var k in dd.Klassen)
                foreach (var p in ix.PlanVon(ElementTyp.Klasse, k.Id).ToList())
                {
                    var block = Core.Planung.Planungsdienst.BlockVon(dd, p);
                    if (block[0] != p) continue;
                    for (var t = 0; t < dd.Zeitraster.TageProWoche; t++)
                        for (var s = 1; s <= dd.Zeitraster.StundenProTag; s++)
                        {
                            if (Core.Planung.Planungsdienst.Zielstatus(dd, ix, block, t, s) != Core.Planung.Feldstatus.TauschMoeglich) continue;
                            var f = Max(StundenplanFenster.Neu(ElementTyp.Klasse, k.Id, false));
                            f.Plan.Ziehvorschau($"plan:{dd.Stundenplan.IndexOf(p)};{string.Join(",", block.Select(x => dd.Stundenplan.IndexOf(x)))}", t, s);
                            if (f.Plan.ZielstatusUnterMaus != Core.Planung.Feldstatus.TauschMoeglich) throw new InvalidOperationException("Tauschanzeige: Ziel unter der Maus ist kein Tauschpartner.");
                            return;
                        }
                }
            throw new InvalidOperationException("Kein Tausch im Beispielplan gefunden.");
        }, 3);
        Schritt("09d_Fensterverknuepfung", () =>
        {
            var kl = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false);
            var le = StundenplanFenster.Neu(ElementTyp.Lehrer, null, false);
            var un = Oeffnen<UnterrichtFenster>("u:Lehrer", () => new UnterrichtFenster(ElementTyp.Lehrer));
            var st = Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer));
            LayoutMdi(MdiLayout.TileVertical);
            var p = AppZustand.Doc.Index.PlanVon(ElementTyp.Klasse, kl.ElementId).OrderBy(x => x.Tag).ThenBy(x => x.Stunde).Skip(3).First();
            kl.StundeAnklicken(p);
            Warten(300);
            var u = AppZustand.Doc.Index.Unterrichte[p.UnterrichtId];
            if (!u.LehrerIds.Contains(le.ElementId)) throw new InvalidOperationException("Fensterverknüpfung: Der Lehrerplan folgt der gewählten Stunde nicht.");
            if (le.Plan.Ausgewaehlt != p) throw new InvalidOperationException("Fensterverknüpfung: Die Stunde ist im Lehrerplan nicht markiert.");
            _ = un;
            _ = st;
        }, 3);
        // Sprint 27: Klick auf eine nicht verplante Stunde (leere Zelle) aktualisiert die verknüpften Pläne trotzdem
        void LeereZellePruefen(bool tages)
        {
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var kl = StundenplanFenster.Neu(ElementTyp.Klasse, dd.Klassen.First().Id, false);
            var le = StundenplanFenster.Neu(ElementTyp.Lehrer, null, false);
            var ra = StundenplanFenster.Neu(ElementTyp.Raum, null, false);
            LayoutMdi(MdiLayout.TileVertical);
            Warten(200);
            if (tages != kl.Plan.Tagesmodus) throw new InvalidOperationException($"Leere Zelle: Plan ist {(kl.Plan.Tagesmodus ? "" : "nicht ")}tagesaktuell.");
            // zuerst eine Stunde wählen (die anderen Pläne folgen), dann eine leere Zelle desselben Klassenplans
            var p = ix.PlanVon(ElementTyp.Klasse, kl.ElementId).OrderBy(x => x.Tag).ThenBy(x => x.Stunde).First();
            kl.StundeAnklicken(p);
            Warten(150);
            var lehrer = le.ElementId;
            var raum = ra.ElementId;
            var belegt = ix.PlanVon(ElementTyp.Klasse, kl.ElementId).Select(x => (x.Tag, x.Stunde)).ToHashSet();
            var leer = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag).Select(st => (Tag: t, Stunde: st)))
                .Where(z => !belegt.Contains(z)).OrderByDescending(z => z.Stunde).ThenBy(z => z.Tag).First();
            // tagesaktuell: Spalte = Tage ab Montag der angezeigten Woche
            var spalte = tages ? (leer.Tag + dd.Zeitraster.ErsterSchultag) % 7 : leer.Tag;
            kl.LeereZelleAnklicken(spalte, leer.Stunde);
            Warten(150);
            foreach (var (f, id, name) in new[] { (le, lehrer, "Lehrerplan"), (ra, raum, "Raumplan") })
            {
                if (f.ElementId != id) throw new InvalidOperationException($"Leere Zelle: {name} hat das Element gewechselt.");
                if (f.Plan.Ausgewaehlt != null || f.Plan.TagesAuswahl != null || f.Plan.MarkierterUnterricht != null)
                    throw new InvalidOperationException($"Leere Zelle: {name} behält die vorherige Auswahl.");
                if (f.Plan.MarkierteZelle != (spalte, leer.Stunde))
                    throw new InvalidOperationException($"Leere Zelle: {name} markiert nicht Tag {spalte}/Stunde {leer.Stunde} (sondern {f.Plan.MarkierteZelle}).");
            }
            if (kl.Plan.Ausgewaehlt != null) throw new InvalidOperationException("Leere Zelle: Klassenplan behält die vorherige Stunde.");
            log.Add($"INFO  Leere Zelle ({(tages ? "tagesaktuell" : "Regelplan")}): Tag {spalte}, Stunde {leer.Stunde} – Lehrer- und Raumplan synchron, Element unverändert");
        }
        Schritt("27b_Leere_Zelle_Synchronisation", () => LeereZellePruefen(false), 3);
        // ---------------------------------------------------------------- UP5: Stundenplanmodus nach Vorbild (65/66)
        StundenplanFenster[] DreiPlaene(bool klein, bool gross)
        {
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var kl = dd.Klassen.OrderByDescending(k => ix.UnterrichteVon(ElementTyp.Klasse, k.Id).Count(u => u.Zeilen.Select(z => z.FachId).Distinct().Count() > 1)).First();
            var le = dd.Lehrer.OrderByDescending(l => ix.PlanVon(ElementTyp.Lehrer, l.Id).Count()).First();
            var ra = dd.Raeume.OrderByDescending(r => ix.PlanVon(ElementTyp.Raum, r.Id).Count()).First();
            var f = new[] { StundenplanFenster.Neu(ElementTyp.Klasse, kl.Id, gross, klein), StundenplanFenster.Neu(ElementTyp.Lehrer, le.Id, gross, klein), StundenplanFenster.Neu(ElementTyp.Raum, ra.Id, gross, klein) };
            var x = 10;
            foreach (var p in f)
            {
                if (!klein) p.Size = new Size(520, 700);
                else p.Size = new Size(300, p.Height + 60);
                p.Location = new Point(x, 10);
                x += p.Width + 14;
            }
            return f;
        }
        void Up5PlanPruefen(StundenplanFenster[] f)
        {
            Warten(300);
            foreach (var p in f)
            {
                if (!p.FormatauswahlFrei) throw new InvalidOperationException($"{p.Text}: Formatauswahl liegt am Fensterrand bzw. ist abgeschnitten.");
                if (p.Plan.SelbsttestBlockPruefung() is { Count: > 0 } fb) throw new InvalidOperationException($"{p.Text}: " + string.Join("; ", fb));
            }
        }
        // Daten vor den UP5-Schritten sichern: die Schritte ändern Unterricht und Stundenplan, danach wird der Stand wiederhergestellt
        var up5Sicherung = Dokument.Klonen(AppZustand.D);
        void Up5Zurueck() => AppZustand.Setzen(new Dokument(Dokument.Klonen(up5Sicherung)), false);
        Schritt("09e_Stundenplan_Menue", () =>
        {
            // Sprint 6: Menü „»“ im Stundenplanfenster wie im Vorbild
            var sp = StundenplanFenster.Neu(ElementTyp.Raum, AppZustand.D.Raeume.First().Id, false);
            sp.WindowState = FormWindowState.Normal;
            sp.Bounds = new Rectangle(60, 10, 380, 420);
            Warten(300);
            var m = sp.MehrMenue;
            var texte = m.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).ToList();
            var soll = new[] { "Unterrichts-Farben anzeigen", "Art fixieren", "Ansicht fixiert", "Seitenlayout", "Einstellungen", "Alle Elemente im Unterricht", "Schaltflächen hinzufügen oder entfernen" };
            if (!texte.SequenceEqual(soll)) throw new InvalidOperationException("Menü »: " + string.Join(" | ", texte));
            m.ShowDropDown();
            Warten(200);
            var art = (ToolStripMenuItem)m.DropDownItems[1];
            art.PerformClick();
            if (!sp.ArtFixiert) throw new InvalidOperationException("Art fixieren wirkt nicht");
            var knoepfe = (ToolStripMenuItem)m.DropDownItems[6];
            if (knoepfe.DropDownItems.Count < 8) throw new InvalidOperationException($"Schaltflächen-Liste unvollständig ({knoepfe.DropDownItems.Count})");
            var layout = (ToolStripMenuItem)m.DropDownItems[3];
            if (!m.DropDown.Visible) m.ShowDropDown();
            layout.ShowDropDown();
            if (layout.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).FirstOrDefault() != "Seitenansicht") throw new InvalidOperationException("Seitenlayout ▸ Seitenansicht fehlt");
            log.Add($"INFO  Menü »: {texte.Count} Einträge, {knoepfe.DropDownItems.Count} Schaltflächen ein-/ausblendbar");
        }, 3);
        Schritt("09e1_Stundenplan_Menue_zu", () => { foreach (var f in MdiChildren.OfType<StundenplanFenster>()) f.MehrMenue.HideDropDown(); }, 3);
        Schritt("UP5a_Kleine_Plaene_Stundenplanmodus", () =>
        {
            AppZustand.DatumSetzen(tag);
            var f = DreiPlaene(true, false);
            var p = AppZustand.Doc.Index.PlanVon(ElementTyp.Klasse, f[0].ElementId).OrderBy(x => x.Tag).ThenBy(x => x.Stunde).First();
            f[0].StundeAnklicken(p);
            Up5PlanPruefen(f);
            if (!f[0].LupeOffenText.StartsWith("+")) throw new InvalidOperationException($"Unterrichtsliste: Zeile mit offenen Stunden fehlt ({f[0].LupeOffenText}).");
            log.Add($"INFO  UP5a Unterrichtsliste: {f[0].LupeOffenText} / {f[1].LupeOffenText} / {f[2].LupeOffenText}");
        }, 3);
        Schritt("UP5b_Grosse_Plaene_Stundenplanmodus", () =>
        {
            AppZustand.DatumSetzen(tag);
            // unterrichtsfreier Tag in der Woche: senkrechter Text über die ganze Spalte
            var frei = Kalender.Montag(tag).AddDays(AppZustand.D.Zeitraster.TageProWoche - 1);
            if (frei == tag) frei = Kalender.Montag(tag);
            AppZustand.Doc.Aendern("Selbsttest Feiertag", AenderungsArt.Alles, x => x.Kalender.Add(new Kalendertag { Datum = frei, Feiertag = true }));
            var f = DreiPlaene(false, true);
            Up5PlanPruefen(f);
            Warten(300);
            var zeilen = f.SelectMany(p => p.Plan.GezeichneteZeilen).ToList();
            if (zeilen.Count == 0) throw new InvalidOperationException("Große Pläne: keine Stundentexte gezeichnet.");
            if (!f[0].Plan.FreiBeschriftungen.Any()) throw new InvalidOperationException("Unterrichtsfreier Tag wird im Regelplan nicht gezeigt.");
            log.Add($"INFO  UP5b Zeilen (Auszug): {string.Join(" | ", zeilen.Take(12))}; frei: {string.Join(",", f[0].Plan.FreiBeschriftungen.Select(b => b.Text))}");
        }, 3);
        Schritt("UP5b1_Feiertag_zurueck", () => { Up5Zurueck(); Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, true)); }, 3);
        Schritt("UP5c_Nicht_verplant_Bloecke", () =>
        {
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            // Doppelstunde einer Klasse entplanen: erscheint als doppelt hoher Block unter „nicht verplant“
            var block = dd.Stundenplan.Select(p => Core.Planung.Planungsdienst.BlockVon(dd, p)).First(b => b.Count == 2 && ix.Unterrichte[b[0].UnterrichtId].KlassenIds.Any());
            var uid = block[0].UnterrichtId;
            var kl = ix.Unterrichte[uid].KlassenIds.First();
            var (bt, bs) = (block[0].Tag, block[0].Stunde);
            AppZustand.Doc.Aendern("Selbsttest entplanen", AenderungsArt.Stundenplan, x => { foreach (var p in x.Stundenplan.Where(p => p.UnterrichtId == uid && p.Tag == bt).ToList()) x.Stundenplan.Remove(p); });
            var f = Max(StundenplanFenster.Neu(ElementTyp.Klasse, kl, false));
            Warten(300);
            var bloecke = f.PoolBloecke;
            var doppel = bloecke.FirstOrDefault(b => b.Unterricht == uid && b.Laenge == 2);
            var einzel = bloecke.FirstOrDefault(b => b.Laenge == 1);
            if (doppel == default) throw new InvalidOperationException($"Entplante Doppelstunde fehlt unter „nicht verplant“ ({string.Join(",", bloecke)}).");
            if (einzel != default && doppel.Hoehe < einzel.Hoehe * 1.7) throw new InvalidOperationException("Doppelstunde ist nicht doppelt so hoch wie eine Einzelstunde.");
            // Block auf belegte Stunden ziehen: Rückfrage „Block speichern“ → Block speichern (behindernder Unterricht wird entplant)
            var vorher = fragen.Count;
            dd = AppZustand.D;
            ix = AppZustand.Doc.Index;
            var unt = ix.Unterrichte[uid];
            var ziel = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag - 1).Select(s => (t, s)))
                .First(z => z.t != bt && Core.Planung.Planungsdienst.Hindernisse(dd, ix, unt, z.t, z.s).Count > 0 && dd.Zeitraster.Verfuegbar(z.t, z.s + 1));
            f.SelbsttestAblegen($"unterricht:{uid}|2", ziel.t, ziel.s);
            Warten(300);
            // Handbuch 5.2.8: Ablegen auf ein belegtes Feld fragt mit „Block speichern - Unterricht: …“ (früher „Soll behindernder Unterricht entplant werden?“)
            if (fragen.Count == vorher || !fragen[^1].StartsWith("Block speichern - Unterricht: ") || !fragen[^1].Contains("Anderer Unterricht behindert Verplanung")) throw new InvalidOperationException($"Keine Abfrage „Block speichern“ (U{uid} nach {ziel.t}/{ziel.s}, Hinweis: {hinweise.LastOrDefault()}, Plan: {string.Join(",", AppZustand.D.Stundenplan.Where(p => p.UnterrichtId == uid).Select(p => $"{p.Tag}/{p.Stunde}"))}).");
            var gesetzt = AppZustand.D.Stundenplan.Count(p => p.UnterrichtId == uid && p.Tag == ziel.t && (p.Stunde == ziel.s || p.Stunde == ziel.s + 1));
            if (gesetzt != 2) throw new InvalidOperationException($"Block wurde nicht als Doppelstunde gesetzt ({gesetzt}; Ziel {ziel.t}/{ziel.s}; Plan U{uid}: {string.Join(",", AppZustand.D.Stundenplan.Where(p => p.UnterrichtId == uid).Select(p => $"{p.Tag}/{p.Stunde}"))}; Frage: {fragen[^1].Replace("\n", " / ")}).");
            if (AppZustand.Doc.Index.PlanVon(ElementTyp.Klasse, kl).Any(p => p.Tag == ziel.t && p.Stunde == ziel.s && p.UnterrichtId != uid && !AppZustand.Doc.Index.Unterrichte[p.UnterrichtId].Band.Any()))
                log.Add("INFO  UP5c: parallele Stunde (Kopplung/anderer Lehrer) bleibt erhalten");
            log.Add($"INFO  UP5c Abfrage: {fragen[^1].Replace("\n", " / ")}");
            log.Add($"INFO  UP5c Pool danach: {string.Join(", ", f.PoolBloecke.Select(b => $"U{b.Unterricht}:{b.Laenge}"))}");
        }, 3);
        Schritt("UP5c1_Pool_zurueck", () => { Up5Zurueck(); Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false)); }, 3);
        Schritt("UP5c2_Ziehen_Farben_Hohlstunden_Ablage", () =>
        {
            // Handbuch 5.2.1–5.2.6: Grünschattierung und Legende beim Ziehen, Vorschläge für Hohlstunden, Strg+Klick teilt Doppelstunden in der Ablage
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var kl = dd.Klassen.First();
            var f = Max(StundenplanFenster.Neu(ElementTyp.Klasse, kl.Id, false));
            Warten(200);
            var p = ix.PlanVon(ElementTyp.Klasse, kl.Id).FirstOrDefault(x => !x.Fixiert && Core.Planung.Planungsdienst.BlockVon(dd, x).Count == 1);
            if (p != null)
            {
                var frei = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag).Select(st => (t, st)))
                    .FirstOrDefault(z => Core.Planung.Planungsdienst.Zielstatus(dd, ix, new[] { p }, z.t, z.st) == Core.Planung.Feldstatus.Frei);
                if (frei.st < 1) frei = (0, 1);
                f.Plan.Ziehvorschau($"plan:{dd.Stundenplan.IndexOf(p)};{dd.Stundenplan.IndexOf(p)}", frei.t, frei.st);
                if (!f.LegendenTexte.Contains("Tauschkette möglich")) throw new InvalidOperationException("Legende der Ziehfarben fehlt: " + string.Join(", ", f.LegendenTexte));
                var stufen = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag).Select(st => f.Plan.Gruenstufe(t, st))).Where(x => x >= 0).Distinct().OrderBy(x => x).ToList();
                log.Add($"INFO  UP5c2 Grünstufen: {string.Join(",", stufen)}");
                f.Plan.ZiehenBeenden();
            }
            var leer = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag).Select(st => (t, st)))
                .FirstOrDefault(z => dd.Zeitraster.Verfuegbar(z.t, z.st) && !ix.PlanVon(ElementTyp.Klasse, kl.Id).Any(x => x.Tag == z.t && x.Stunde == z.st));
            f.Plan.HohlstundenZeigen(leer.t, leer.st);
            if (f.Plan.HohlstundenVorschlaege.Any(x => !ix.PlanVon(ElementTyp.Klasse, kl.Id).Contains(x))) throw new InvalidOperationException("Hohlstunden-Vorschlag gehört nicht zur Klasse.");
            log.Add($"INFO  UP5c2 Hohlstunden-Vorschläge für {leer.t}/{leer.st}: {f.Plan.HohlstundenVorschlaege.Count}");
            f.Plan.HohlstundenEnde();
            f.PoolTeilen();
            if (!f.PoolEinzeln || f.PoolBloecke.Any(b => b.Laenge != 1)) throw new InvalidOperationException("Strg+Klick in die Ablage teilt die Doppelstunden nicht.");
            f.PoolTeilen();
        }, 3);
        Schritt("UP5d_Unterrichtseingabe", () =>
        {
            var dd = AppZustand.D;
            var f = Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
            var klasse = dd.Klassen.First();
            f.ElementSetzen(klasse.Id);
            Warten(200);
            // unbekanntes Kürzel: verständlicher Hinweis, Eingabe bleibt offen
            f.SelbsttestWaehlen(null, "Fach");
            if (f.SelbsttestEingabe("XYZQ")) throw new InvalidOperationException($"Unbekanntes Fach wurde übernommen (geprüft: {f.LetztePruefung}, Hinweis: {f.HinweisText}, Position {f.SelbsttestPosition}).");
            if (!f.HinweisText.Contains("nicht vorhanden")) throw new InvalidOperationException("Kein Hinweis zum unbekannten Fach: " + f.HinweisText);
            log.Add("INFO  UP5d Hinweis: " + f.HinweisText);
            f.SelbsttestVerwerfen();
            // neuer Unterricht: Fach (kleingeschrieben) → Enter springt zum Lehrer
            var anzahl = dd.Unterrichte.Count;
            var fach = dd.Faecher.First(x => !x.Bereitschaft);
            var lehrer = dd.Lehrer.First();
            f.SelbsttestWaehlen(null, "Fach");
            if (!f.SelbsttestEingabe(fach.Kurzname.ToLowerInvariant())) throw new InvalidOperationException("Fach wurde nicht übernommen: " + f.HinweisText);
            Warten(300);
            if (AppZustand.D.Unterrichte.Count != anzahl + 1) throw new InvalidOperationException("Kein neuer Unterricht angelegt.");
            var neu = AppZustand.D.Unterrichte.OrderBy(u => u.Id).Last();
            var pos = f.SelbsttestPosition;
            // Spaltenfolge wie im Handbuch (Lehrer, Fach, Klasse(n)): Enter geht zur nächsten Spalte des neuen Unterrichts
            if (pos.Unterricht != neu.Id || pos.Spalte == "Fach") throw new InvalidOperationException($"Eingabeposition nach dem Anlegen: U{pos.Unterricht}/{pos.Spalte} statt nächster Spalte von U{neu.Id}.");
            f.SelbsttestWaehlen(neu.Id, "Lehrer");
            if (!f.SelbsttestEingabe(lehrer.Kurzname.ToLowerInvariant())) throw new InvalidOperationException("Lehrer wurde nicht übernommen: " + f.HinweisText);
            Warten(300);
            neu = AppZustand.D.Unterrichte.First(u => u.Id == neu.Id);
            if (neu.Zeilen[0].FachId != fach.Id || neu.Zeilen[0].LehrerId != lehrer.Id || !neu.Zeilen[0].KlassenIds.Contains(klasse.Id))
                throw new InvalidOperationException("Neuer Unterricht unvollständig gespeichert.");
            log.Add($"INFO  UP5d neu: U{neu.Id} {AppZustand.Doc.Index.UnterrichtText(neu)}; Position {f.SelbsttestPosition}; Hinweis: {f.HinweisText}");
            f.SelbsttestKopplungszeile();
            Warten(300);
            if (AppZustand.D.Unterrichte.First(u => u.Id == neu.Id).Zeilen.Count != 2 || f.SelbsttestPosition.Zeile != 1) throw new InvalidOperationException("Kopplungszeile nicht angelegt bzw. nicht gewählt.");
            log.Add("INFO  UP5d Kopplung: " + f.HinweisText);
        }, 1);
        Schritt("UP5d1_Klasse_hinzufuegen_behindernd", () =>
        {
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            // verplanter Unterricht einer Klasse + andere Klasse, die zu einer verplanten Zeit schon Unterricht hat
            foreach (var u in dd.Unterrichte.Where(u => u.Zeilen.Count == 1 && u.KlassenIds.Count() == 1 && ix.Verplant(u) > 0 && string.IsNullOrEmpty(u.Band)))
            {
                var p = ix.PlanJeUnterricht[u.Id][0];
                var andere = dd.Stundenplan.Where(x => x.Tag == p.Tag && x.Stunde == p.Stunde && x.UnterrichtId != u.Id).Select(x => ix.Unterrichte[x.UnterrichtId])
                    .SelectMany(x => x.KlassenIds).Where(k => !u.KlassenIds.Contains(k)).Select(k => dd.Klassen.First(c => c.Id == k)).FirstOrDefault();
                if (andere is null) continue;
                var f = Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
                f.ElementSetzen(u.KlassenIds.First());
                Warten(200);
                f.SelbsttestWaehlen(u.Id, "Klassen");
                var vorher = fragen.Count;
                f.SelbsttestEingabe(ix.KKlassen(u.KlassenIds) + "," + andere.Kurzname);
                Warten(400);
                if (fragen.Count == vorher || !fragen[^1].Contains("Soll behindernder Unterricht entplant werden?")) throw new InvalidOperationException("Keine Abfrage beim Hinzufügen einer Klasse.");
                if (!AppZustand.D.Unterrichte.First(x => x.Id == u.Id).KlassenIds.Contains(andere.Id)) throw new InvalidOperationException("Klasse wurde nicht hinzugefügt.");
                var nachher = new DatenIndex(AppZustand.D);
                if (Core.Planung.Planungsdienst.Hindernisse(AppZustand.D, nachher, nachher.Unterrichte[u.Id], p.Tag, p.Stunde).Count > 0) throw new InvalidOperationException("Behindernder Unterricht wurde nicht entplant.");
                log.Add($"INFO  UP5d1 Abfrage: {fragen[^1].Replace("\n", " / ")} // {f.HinweisText}");
                return;
            }
            throw new InvalidOperationException("Kein passender Unterricht für den Test gefunden.");
        }, 1);
        Schritt("UP5d1a_Zeilenwechsel_Auswahlliste", () =>
        {
            // Wert der Auswahlliste in Zeile A, dann Klick bzw. Pfeiltaste in Zeile B: B bleibt unverändert, A hat den Wert
            Up5Zurueck();
            var f = Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
            var klasse = AppZustand.D.Klassen.OrderByDescending(k => AppZustand.D.Unterrichte.Count(u => u.KlassenIds.Contains(k.Id) && u.Zeilen.Count == 1)).First();
            f.ElementSetzen(klasse.Id);
            Warten(300);
            log.Add("INFO  " + f.SelbsttestZeilenwechsel(() => Warten(250)));
        }, 1);
        Schritt("UP5d1b_Unterricht_ohne_Klasse_Zeilen_stabil", () =>
        {
            // Lehrkräfte können Unterricht ohne Klassen haben: in der Lehreransicht anlegen, keine Pflicht-Klasse; Ändern eines Werts
            // lädt die Liste nicht neu (Zeile, Bildlauf und Reihenfolge bleiben)
            var dd = AppZustand.D;
            var lehrer = dd.Lehrer.OrderByDescending(l => dd.Unterrichte.Count(u => u.LehrerIds.Contains(l.Id))).First();
            var f = Max(Oeffnen<UnterrichtFenster>("u:Lehrer", () => new UnterrichtFenster(ElementTyp.Lehrer)));
            f.ElementSetzen(lehrer.Id);
            Warten(300);
            log.Add("INFO  UP5d1b " + f.SelbsttestStabil(() => Warten(250)));
            var anzahl = AppZustand.D.Unterrichte.Count;
            var fach = AppZustand.D.Faecher.First(x => !x.Bereitschaft && !x.KeineVertretung);
            f.SelbsttestWaehlen(null, "Fach");
            if (!f.SelbsttestEingabe(fach.Kurzname)) throw new InvalidOperationException("Fach wurde nicht übernommen: " + f.HinweisText);
            Warten(300);
            if (AppZustand.D.Unterrichte.Count != anzahl + 1) throw new InvalidOperationException("Kein Unterricht ohne Klasse angelegt.");
            var neu = AppZustand.D.Unterrichte.OrderBy(u => u.Id).Last();
            if (neu.KlassenIds.Any() || neu.Zeilen[0].LehrerId != lehrer.Id) throw new InvalidOperationException("Neuer Unterricht hat eine Klasse bzw. nicht die Lehrkraft.");
            if (f.HinweisText.Contains("Klasse fehlt") || f.SelbsttestFehlertext(neu.Id, "Klassen").Length > 0)
                throw new InvalidOperationException("Unterricht ohne Klasse wird als unvollständig gemeldet: " + f.HinweisText + " / " + f.SelbsttestFehlertext(neu.Id, "Klassen"));
            if (Core.Planung.Unterrichtseingabe.Pflichthinweise(neu, AppZustand.D).Any(x => x.StartsWith("Klasse fehlt"))) throw new InvalidOperationException("Pflichthinweis „Klasse fehlt“.");
            log.Add($"INFO  UP5d1b ohne Klasse: U{neu.Id} {AppZustand.Doc.Index.UnterrichtText(neu)} – {f.HinweisText}");
        }, 1);
        Schritt("UP5d2_Unterricht_zurueck", () =>
        {
            Up5Zurueck();
            Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
        }, 1);
        Schritt("10_Uebersicht", () => Max(new UebersichtFenster(ElementTyp.Klasse)).Show(), 3);
        Schritt("11_Diagnose", () => Max(Oeffnen<DiagnoseFenster>("diag", () => new DiagnoseFenster())), 2);
        Schritt("11a_Totaldiagnose", () => Max(Oeffnen<TotaldiagnoseFenster>("totaldiag", () => new TotaldiagnoseFenster())), 2);
        Schritt("11b_CCC_Analyse", () => Max(Oeffnen<CccFenster>("ccc", () => new CccFenster())), 2);
        Schritt("12_Gewichtung", () => new GewichtungDialog().Show(this), 2);
        Schritt("13_Zeitraster", () => new ZeitrasterDialog().Show(this), 0);
        Schritt("14_Einstellungen", () => new EinstellungenDialog().Show(this), 0);
        Schritt("14a_Einstellungen_Anpassen", () => new EinstellungenDialog("Anpassen").Show(this), 0);
        Schritt("14b_Einstellungen_Ueberschriften", () => new EinstellungenDialog("Überschriften").Show(this), 0);
        Schritt("15_Ferien", () => Max(Oeffnen<FerienFenster>("ferien", () => new FerienFenster())), 0);
        Schritt("15a_Ferien_Kalender", () =>
        {
            // UP-04: Ferienfenster wie im Vorbild – eintägig unterrichtsfrei (Name „3.9“), Feiertag, Jahreskalender, Allgemeine Daten
            var f = Max(Oeffnen<FerienFenster>("ferien", () => new FerienFenster()));
            var dd = AppZustand.D;
            var frei = Kalender.Tage(dd.Einstellungen.SchuljahrVon, dd.Einstellungen.SchuljahrBis).First(t => t.DayOfWeek == DayOfWeek.Friday && Kalender.IstUnterrichtstag(dd, t));
            var vorher = f.Entwurf.Count;
            f.Neu(frei, frei, $"{frei.Day}.{frei.Month}", $"{frei.Day}.{frei.Month}.{frei.Year}");
            if (f.Entwurf.Count != vorher + 1) throw new InvalidOperationException("Ferien: neuer Eintrag fehlt im Entwurf.");
            if (dd.Ferien.Any(x => x.Von == frei && x.Bis == frei && x.Kurzname == $"{frei.Day}.{frei.Month}")) throw new InvalidOperationException("Ferien: Entwurf wurde vor der Übernahme gespeichert.");
            if (!f.Uebernehmen()) throw new InvalidOperationException("Ferien: Übernahme fehlgeschlagen.");
            if (!AppZustand.D.Ferien.Any(x => x.Von == frei && x.Bis == frei)) throw new InvalidOperationException("Ferien: Übernahme hat den Eintrag nicht gespeichert.");
            if (Kalender.IstUnterrichtstag(AppZustand.D, frei)) throw new InvalidOperationException("Ferien: Tag ist nach der Übernahme noch Unterrichtstag.");
            f.DatumWaehlen(frei);
        }, 0);
        Schritt("15b_Kurzname_Neuanlegen", () =>
        {
            // Neuanlegen von Stammdaten: Dialog „Kurzname“ (Name, Langname) wie im Vorbild
            Max(Oeffnen<StammdatenFenster>("st:Schueler", () => new StammdatenFenster(ElementTyp.Schueler)));
            var vorschlag = KurznameDialog.Vorschlag(AppZustand.D.AlleElemente(ElementTyp.Schueler).Select(e => e.Kurzname));
            var dlg = KurznameDialog.Erzeugen(vorschlag.Length > 0 ? vorschlag : "S68", "Student 80", out _, out _);
            dlg.StartPosition = FormStartPosition.CenterScreen;
            dlg.Show(this);
            log.Add($"INFO  Kurzname-Dialog: Vorschlag „{vorschlag}“");
        }, 1);
        Schritt("16_Vertretungsmodus", () => { VertretungsmodusUmschalten(); Warten(300); KopfPruefen("Vertretungsplanung"); }, -1, false);
        Schritt("17_Vertretungen", () => Max(FensterOeffnen("vertr")!), -1);
        Schritt("17_0_Vertretungsliste_Standardansicht", () =>
        {
            // Standardansicht wie im Vorbild; verschobene Spalten bleiben gemerkt, „Standardansicht“ stellt die Reihenfolge wieder her
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            var soll = new[] { "Vtr-Nr.", "Art", "Stunde", "Klasse(n)", "(Lehrer)", "Vertreter", "(Raum)", "Raum", "(Fach)", "Fach", "Vertr. von", "(Le.) nach", "Text" };
            void Pruefen(string wann)
            {
                var ist = f.SichtbareSpalten();
                if (!ist.SequenceEqual(soll)) throw new InvalidOperationException($"Spalten {wann} nicht wie im Vorbild: {string.Join(" | ", ist)}");
            }
            Pruefen("beim Öffnen");
            f.SpalteVerschieben("Text", 1);
            Warten(200);
            if (f.SichtbareSpalten()[1] != "Text") throw new InvalidOperationException("Spalte ließ sich nicht verschieben");
            f.Standardansicht();
            Warten(200);
            Pruefen("nach „Standardansicht“");
            log.Add("INFO  Vertretungsliste Standardansicht: " + string.Join(" | ", soll));
            // Vertretungs-Regelungsansicht wie in der Vorlage (eigene Felder und Reihenfolge), danach zurück zur Standardansicht
            f.AnsichtSetzen(Core.Vertretungsplanung.Vertretungsformate.Regelungsansicht);
            Warten(300);
            var regelung = new[] { "Vtr-Nr.", "Stunde", "(Lehrer)", "Vertreter", "(Klasse(n))", "Klasse(n)", "(Fach)", "Fach", "(Raum)", "Raum", "Art", "Text" };
            var istRegelung = f.SichtbareSpalten();
            f.AnsichtSetzen("Klasse - Standard");
            Warten(300);
            if (!istRegelung.SequenceEqual(regelung)) throw new InvalidOperationException($"Spalten der Vertretungs-Regelungsansicht nicht wie in der Vorlage: {string.Join(" | ", istRegelung)}");
            Pruefen("zurück in „Klasse - Standard“");
        }, -1);
        Schritt("17_0a_Vertretungsliste_Zeilen_stabil", () =>
        {
            // Ändern von Werten bzw. neue Vertretungen: kein Neuaufbau, Zeile/Zelle/Bildlauf/Reihenfolge bleiben; gesperrte Felder dunkler
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  " + f.SelbsttestZeilenStabil(() => Warten(300)));
        }, -1);
        Schritt("17a_Vertretungen_Eingabe_Offene", () =>
        {
            // Vertreter und Text unter dem Filter „Offene Vertretungen“ eingeben: Zeile bleibt auch nach dem Zeilenwechsel bis zum erneuten Filtern, Fokus bleibt
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  " + f.SelbsttestBearbeiten(() => Warten(400)));
        }, -1);
        Schritt("17a1_Vertreterliste_breit", () =>
        {
            // Auswahllisten in Tabellenzellen öffnen immer breit (auch beim wiederholten Bearbeiten)
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  " + f.SelbsttestListenbreite(() => Warten(300)));
        }, -1);
        Schritt("17b_Stundenplan_Zeitbereich", () =>
        {
            // Zeitbereich „Periode“ im Vertretungsmodus (Regelplan nur zur Ansicht), danach wieder „Woche“
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false));
            sp.SelbsttestZeitbereich(false);
            Warten(300);
            sp.SelbsttestZeitbereich(true);
        }, -1);
        Schritt("17b1_Stundenplan_Zeitbereich_Tag", () =>
        {
            // Zeitbereich „Tag“: nur der gewählte Tag über die ganze Breite
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false));
            sp.SelbsttestZeitbereich(true, true);
        }, -1);
        // offene Vertretung (möglichst mit Vorziehungen) für den Vertretungsvorschlag
        Vertretung? OffeneVertretung()
        {
            var liste = AppZustand.D.Vertretungen.Where(v => v.Datum == AppZustand.Datum).OrderByDescending(v => v.Offen && v.Art == VertretungsArt.Vertretung).ThenByDescending(v => v.Offen).ThenBy(v => v.Stunde).ToList();
            return liste.Where(v => v.Offen && v.Art == VertretungsArt.Vertretung).FirstOrDefault(v => Core.Vertretungsplanung.VertretungsVorschlag.Vorziehungen(AppZustand.D, v).Count > 0) ?? liste.FirstOrDefault();
        }
        Schritt("17c_Vertretungen_Tausch", () =>
        {
            // Stundentausch zweier Stunden einer Klasse: wie im Vorbild je Position eine Zeile „Tausch“, geänderte Felder magenta
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            bool Frei(Core.Vertretungsplanung.TagesEintrag e) => e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht is { Zeilen.Count: 1 } && e.KlassenIds.Count == 1 && !e.LehrerIds.Contains(krank.Id);
            var paar = (from k in dd.Klassen
                        from a in tp.VonKlasse(k.Id).Where(Frei)
                        from b in tp.VonKlasse(k.Id).Where(Frei)
                        where b.Stunde > a.Stunde && b.Unterricht!.Id != a.Unterricht!.Id && !a.LehrerIds.SequenceEqual(b.LehrerIds)
                        select (a, b))
                .FirstOrDefault(p => Core.Vertretungsplanung.Tagesverlegung.Zielstatus(dd, tp, p.a.Stunde, p.a.Unterricht!.Id, null, tp, p.b.Stunde) == Core.Planung.Feldstatus.TauschMoeglich);
            if (paar.a is null) throw new InvalidOperationException("Kein Stundentausch möglich.");
            Core.Vertretungsplanung.Vertretungen.Tauschen(dd, paar.a.Unterricht!.Id, tag, paar.a.Stunde, paar.b.Unterricht!.Id, tag, paar.b.Stunde);
            // wie im Vorbild bleiben beide Ursprünge zunächst offen („???“); auf Entfall gesetzt (Rückfrage: Nein) zeigt die Liste je Position eine Zeile „Tausch“
            var urspruenge = dd.Vertretungen.Where(v => v.Datum == tag && Core.Vertretungsplanung.Vertretungen.IstUrsprung(v) && (v.UnterrichtId == paar.a.Unterricht!.Id || v.UnterrichtId == paar.b.Unterricht!.Id)).ToList();
            if (urspruenge.Count != 2 || !urspruenge.All(v => v.Offen)) throw new InvalidOperationException($"Stundentausch: Ursprünge nicht offen ({urspruenge.Count}).");
            foreach (var q in urspruenge) Core.Vertretungsplanung.Verlegungsaufhebung.AufEntfallSetzen(dd, q);
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  " + f.SelbsttestTausch());
        }, -1);
        Schritt("18_Vertretungsvorschlag", () =>
        {
            AppZustand.VertretungWaehlen(OffeneVertretung());
            var f = Max(FensterOeffnen("vorschlag")!) as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            Warten(300);
            log.Add("INFO  " + f.SelbsttestPruefen());
        }, -1);
        Schritt("18a_Vertretungsvorschlag_Betreuungen", () =>
        {
            AppZustand.VertretungWaehlen(OffeneVertretung());
            var f = Max(FensterOeffnen("vorschlag")!) as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            f.SelbsttestReiter(1);
        }, -1);
        Schritt("18b_Vertretungsvorschlag_Raeume_Vorziehungen", () =>
        {
            AppZustand.VertretungWaehlen(OffeneVertretung());
            var f = Max(FensterOeffnen("vorschlag")!) as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            f.SelbsttestReiter(2);
            f.SelbsttestAufklappen(true, true);
        }, -1);
        Schritt("18c_Vorschlag_Plaene_folgen", () =>
        {
            // Auswahl im Vertretungsvorschlag: der verknüpfte Lehrerplan zeigt die gewählte Lehrkraft in der Woche der Vertretung
            AppZustand.VertretungWaehlen(OffeneVertretung());
            var sp = StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false);
            var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            LayoutMdi(MdiLayout.TileVertical);
            Warten(300);
            log.Add("INFO  " + f.SelbsttestPlaeneFolgen());
        }, -1);
        Schritt("18c1_Vorschlag_zwei_Vertretungen_umrandet", () =>
        {
            // zwei markierte Vertretungen (benachbarte Stunden derselben Lehrkraft): im Vorschlag und im Lehrerplan beide Stunden umrandet
            var offen = AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.Offen && v.Art == VertretungsArt.Vertretung).OrderBy(v => v.Stunde).ToList();
            var paar = offen.SelectMany(a => offen.Where(b => b.Stunde - a.Stunde is 1 or 2 && b.LehrerId == a.LehrerId).Select(b => (a, b))).FirstOrDefault();
            if (paar.a is null) paar = offen.SelectMany(a => offen.Where(b => b.Stunde - a.Stunde is 1 or 2).Select(b => (a, b))).FirstOrDefault();
            if (paar.a is null) { log.Add("INFO  Mehrfachmarkierung: keine zwei offenen Vertretungen in benachbarten Stunden"); return; }
            AppZustand.VertretungWaehlen(paar.a, new[] { paar.a.Id, paar.b.Id });
            StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false);
            var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            LayoutMdi(MdiLayout.TileVertical);
            Warten(300);
            log.Add("INFO  " + f.SelbsttestMehrfachMarkiert());
        }, -1);
        Schritt("18d_Verlegung_Raeume_Frage", () =>
        {
            // Verlegung mit anderem Raum am Ziel: „Räume mitnehmen oder belassen?“ bzw. belegter Raum (Knopf-Fragen)
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            Core.Vertretungsplanung.VerlegeAnalyse? gefunden = null;
            List<Core.Vertretungsplanung.VerlegeRaumZeile>? zeilen = null;
            foreach (var e in tp.Eintraege.Where(e => e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht is { Zeilen.Count: 1 } && e.RaumIds.Count > 0))
            {
                foreach (var ziel in Enumerable.Range(1, dd.Zeitraster.StundenProTag).Where(s => s != e.Stunde))
                {
                    var a = Core.Vertretungsplanung.Tagesverlegung.Analysieren(dd, tag, e.Stunde, e.Unterricht!.Id, null, 1, tag, ziel);
                    if (a.Schritte.Count == 0 || a.Kollision) continue;
                    var z = Core.Vertretungsplanung.Verlegungsraeume.Zeilen(dd, a);
                    if (!Core.Vertretungsplanung.Verlegungsraeume.MitnahmeFrageNoetig(z)) continue;
                    (gefunden, zeilen) = (a, z);
                    break;
                }
                if (gefunden != null) break;
            }
            if (gefunden is null || zeilen is null) { log.Add("INFO  Verlegung: keine Stunde mit anderem Raum am Ziel gefunden"); return; }
            var konflikte = Core.Vertretungsplanung.Verlegungsraeume.Konflikte(dd, gefunden, Core.Vertretungsplanung.VerlegeModus.Verlegen, Core.Vertretungsplanung.RaumMitnahme.Belassen, zeilen);
            var text = Core.Vertretungsplanung.Verlegungsraeume.MitnahmeText(dd, gefunden, zeilen);
            var fenster = Ui.AuswahlFenster(text, "UntPlan - Räume mitnehmen oder belassen?", new[] { "Mitnehmen", "Belassen" }, 0, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            fenster.StartPosition = FormStartPosition.CenterScreen;
            fenster.Show(this);
            if (konflikte.Count > 0)
            {
                var k = Ui.AuswahlFenster(Core.Vertretungsplanung.Verlegungsraeume.KonfliktText(dd, gefunden.Ziel, konflikte), "UntPlan - Raum belegt",
                    new[] { "Verlegen und Raumvertretung für meinen Unterricht", "Raumvertretung für den anderen Unterricht", "Kollision erzeugen" }, 0,
                    new[] { true, Core.Vertretungsplanung.Verlegungsraeume.AndereRaumvertretungMoeglich(konflikte), true }, new System.Runtime.CompilerServices.StrongBox<int?>());
                k.StartPosition = FormStartPosition.Manual;
                k.Location = new Point(fenster.Left + 40, fenster.Bottom + 10);
                k.Show(this);
            }
            log.Add($"INFO  Verlegung U{gefunden.UnterrichtId} {gefunden.VonStunde}. → {gefunden.ZielStunde}. Std.: Raumfrage, {konflikte.Count} Belegung(en) bei „Belassen“");
        }, -1);
        Schritt("18e_Textverlauf_Vertretungstext", () =>
        {
            // Freitext „Text“: Vorschläge aus den zuletzt verwendeten Texten
            var f = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  " + f.SelbsttestTextverlauf(() => Warten(300), () => Foto(Path.Combine(ordner, "18e1_Textvorschlag_im_Feld.png"))));
        }, -1);
        // V1–V5: Vergleich mit den Original-Bildschirmfotos (Fensterausschnitt „V…_F.png“ und Maße aller Tabellen als „MASS“-Zeilen)
        void Vergleich(string name, Form f, Size ausschnitt)
        {
            Warten(600);
            f.Refresh();
            var r = f.RectangleToScreen(f.ClientRectangle);
            if (f.IsMdiChild) r = f.Parent!.RectangleToScreen(f.Bounds);
            r = new Rectangle(r.Location, new Size(Math.Min(r.Width, ausschnitt.Width), Math.Min(r.Height, ausschnitt.Height)));
            using (var bmp = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, name + "_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Alle(x)));
            foreach (var g in Alle(f).OfType<DataGridView>().Where(g => g.Visible))
            {
                var spalten = g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => $"{c.HeaderText}={c.Width}");
                var schrift = g.DefaultCellStyle.Font ?? g.Font;
                log.Add($"MASS  {name} {g.Name}: Kopf {g.ColumnHeadersHeight}, Zeile {g.RowTemplate.Height} ({(g.Rows.Count > 0 ? g.Rows[0].Height : -1)}), Schrift {schrift.Name} {schrift.SizeInPoints}, Spalten {string.Join(" | ", spalten)}");
            }
        }
        Schritt("V0_Schriften", () =>
        {
            // Probetexte in den in Frage kommenden Schriften (zum Ausmessen gegen die Original-Bildschirmfotos)
            var texte = new[] { "Entfall", "Anrechnung", "Vtr-Nr.", "Vertr. von", "Name", "Stundenblock", "Lehr., Fa., Rm.", "Stundenplan", "Absenztage",
                "Offene Vertretungen", "Klasse(n)", "329 Tage", "Vertretungsvorschläge (16)", "Auch besetzte Räume anzeigen" };
            var schriften = new[] { ("Segoe UI", 8.25f), ("Segoe UI", 9f), ("Tahoma", 8.25f), ("Tahoma", 9f), ("Microsoft Sans Serif", 8.25f), ("Arial", 8.25f), ("Arial", 9f) };
            using var bmp = new Bitmap(texte.Length * 180, schriften.Length * 20);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                for (var z = 0; z < schriften.Length; z++)
                {
                    using var f = new Font(schriften[z].Item1, schriften[z].Item2);
                    for (var s = 0; s < texte.Length; s++)
                        TextRenderer.DrawText(g, texte[s], f, new Point(s * 180 + 4, z * 20 + 2), Color.Black, Color.White, TextFormatFlags.NoPadding);
                    log.Add($"MASS  V0 {schriften[z].Item1} {schriften[z].Item2}: Höhe {f.Height}");
                }
            }
            bmp.Save(Path.Combine(ordner, "V0_Schriften_F.png"), System.Drawing.Imaging.ImageFormat.Png);
        }, -1);
        Schritt("V1_Absenzen", () => Vergleich("V1_Absenzen", Max(FensterOeffnen("abw")!), new Size(800, 300)), -1);
        Schritt("V2_Vertretungen", () => Vergleich("V2_Vertretungen", Max(FensterOeffnen("vertr")!), new Size(800, 330)), -1);
        Form VorschlagNormal(int reiter)
        {
            AppZustand.VertretungWaehlen(OffeneVertretung());
            var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            f.WindowState = FormWindowState.Normal;
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            f.Bounds = new Rectangle(Math.Max(0, mdi.Width - 450), 0, 450, Math.Min(770, mdi.Height));
            f.SelbsttestReiter(reiter);
            return f;
        }
        Schritt("V3_Vorschlag", () => Vergleich("V3_Vorschlag", VorschlagNormal(0), new Size(450, 520)), -1);
        Schritt("V4_Vorschlag_Raeume", () => Vergleich("V4_Vorschlag_Raeume", VorschlagNormal(2), new Size(450, 520)), -1);
        Schritt("V5_Kleiner_Stundenplan", () =>
        {
            // kleiner Klassenplan mit Stundenplanlupe (Format „Kla1 - Klasse 1“) in der Größe des Originals
            var f = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, true);
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(100, 0, 272, 567);
            Vergleich("V5_Kleiner_Stundenplan", f, new Size(272, 567));
        }, -1);
        Schritt("V7_Kalender", () =>
        {
            // Kalender in der Größe des Originals (Bild 308: 497 × 297 Pixel samt Rahmen), Detailbereich eingeklappt wie dort
            AppZustand.Einstellungen.KalenderDetailOffen = false;
            var f = FensterOeffnen("kal")!;
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(0, 0, 497, 297);
            Vergleich("V7_Kalender", f, new Size(497, 297));
        }, -1);
        Schritt("V8_Plan_gescrollt", () =>
        {
            // kleiner Plan niedriger als nötig und nach unten gerollt (Stundenspalte bleibt stehen, je Zeile genau eine Nummer),
            // daneben schmal und nach unten/rechts gerollt (Tageskopf, Stundenspalte und Ecke)
            var f = StundenplanFenster.Neu(ElementTyp.Lehrer, null, false, true);
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(100, 0, 272, 470);
            Warten(400);
            // ungerade Pixelwerte: der Plan rastet wie im Vorbild auf ganze Zeilen ein (nie eine halbe Zeile unter dem Kopf)
            void Gerastet(string wo)
            {
                var (pos, ok) = f.SelbsttestScrollStand;
                if (!ok) throw new InvalidOperationException($"{wo}: Scrollposition {pos} liegt nicht auf einer Zeilen-/Tagesgrenze");
                log.Add($"INFO  {wo}: Scrollposition {pos.X}/{pos.Y} (eingerastet)");
            }
            f.SelbsttestScrollen(0, 13);
            Warten(200);
            Gerastet("V8 13");
            f.SelbsttestScrollen(0, 38);
            Warten(200);
            Gerastet("V8 38");
            f.SelbsttestScrollen(0, 67);
            Warten(300);
            Gerastet("V8 67");
            Vergleich("V8_Plan_gescrollt", f, new Size(272, 470));
            f.Bounds = new Rectangle(100, 0, 190, 420);
            Warten(400);
            f.SelbsttestScrollen(17, 47);
            Warten(200);
            Gerastet("V8b 17/47");
            f.SelbsttestScrollen(2000, 121);
            Warten(300);
            Gerastet("V8b 2000/121");
            Vergleich("V8b_Plan_quer_gescrollt", f, new Size(190, 420));
            f.Close();
        }, -1);
        Schritt("V9_Vorschlag_Trennlinien", () =>
        {
            // Spalte „Stundenplan“ breiter als die Stunden bis Tagesende: Trennlinien trotzdem zwischen allen Plätzen
            var f = VorschlagNormal(0);
            IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Alle(x)));
            var g = Alle(f).OfType<DataGridView>().FirstOrDefault(x => x.Visible && x.Columns.Contains("S1"));
            if (g is null) { log.Add("INFO  V9: keine Spalte „Stundenplan“"); return; }
            var alt = g.Columns["S1"]!.Width;
            g.Columns["S1"]!.Width = 8 * 53 + 1;
            Vergleich("V9_Vorschlag_Trennlinien", f, new Size(450, 300));
            g.Columns["S1"]!.Width = alt;
        }, -1);
        Schritt("V10_Kopf", () =>
        {
            // Kopf mit Kontextband über „Vertretungsplanung“ (nicht hinter dem Schnellzugriff) und eingedrücktem großen Knopf
            var vorher = WindowState;
            WindowState = FormWindowState.Maximized;
            Warten(400);
            Refresh();
            var r = RectangleToScreen(new Rectangle(0, 0, Math.Min(ClientSize.Width, 1300), _schnell.Height + _ribbon.Height));
            using (var bmp = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, "V10_Kopf_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            var band = _ribbon.KontextBand;
            log.Add($"MASS  V10_Kopf: Kontextband x {_ribbon.Left + band.X}–{_ribbon.Left + band.Right}, Schnellzugriff bis {_schnell.Items.Cast<ToolStripItem>().Where(i => i.Visible && i.Alignment == ToolStripItemAlignment.Left).Select(i => i.Bounds.Right).DefaultIfEmpty(0).Max()}");
            WindowState = vorher;
        }, -1);
        Schritt("V11_Kopplung_Aenderungen", () =>
        {
            // gekoppelte Stunden im tagesaktuellen Klassenplan: 1. Kopplung ein Element vertreten (oben rot „.Fach“), eines unverändert
            // (darunter); 2. Kopplung ein Element offen („.?Fach“), eines einzeln entfallen (rot durchgestrichen, kein Entfall der
            // ganzen Stunde), eines unverändert
            var sicherung = Dokument.Klonen(AppZustand.D);
            var dd = Dokument.Klonen(AppZustand.D);
            var datum = AppZustand.Datum;
            bool Geeignet(Core.Vertretungsplanung.RegelStunde r) => r.Stunde is >= 1 and <= 6 && r.Unterricht.Zeilen.Count == 1 && r.LehrerId.HasValue
                && r.KlassenIds.Count == 1 && !Core.Vertretungsplanung.Absenzen.KlasseAbwesend(dd, r.KlassenIds[0], datum, r.Stunde)
                && !Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, r.LehrerId.Value, datum, r.Stunde)
                && !dd.Vertretungen.Any(v => v.Datum == datum && v.Stunde == r.Stunde && (v.UnterrichtId == r.Unterricht.Id || v.KlassenIds.Contains(r.KlassenIds[0])));
            var kandidaten = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, datum).Where(Geeignet).ToList();
            var paar = kandidaten.SelectMany(a => kandidaten.Where(b => b.KlassenIds[0] == a.KlassenIds[0] && b.Stunde > a.Stunde && b.Unterricht.Id != a.Unterricht.Id
                && !dd.AktivePeriode.Plan.Any(p => p.UnterrichtId == a.Unterricht.Id && p.Tag == b.Planstunde.Tag && p.Stunde == b.Stunde)
                && !dd.AktivePeriode.Plan.Any(p => p.UnterrichtId == b.Unterricht.Id && p.Tag == a.Planstunde.Tag && p.Stunde == a.Stunde)).Select(b => (a, b))).FirstOrDefault();
            if (paar.a is null) { log.Add("INFO  V11: keine geeignete Stunde"); return; }
            var klasse = paar.a.KlassenIds[0];
            var andere = dd.Lehrer.Where(l => !l.Ignorieren && l.Id != paar.a.LehrerId && l.Id != paar.b.LehrerId).Select(l => l.Id).Take(4).ToList();
            var faecher = dd.Faecher.Where(f => f.Id != paar.a.FachId && f.Id != paar.b.FachId && f.Kurzname.Length is > 0 and <= 4).Select(f => f.Id).Take(3).ToList();
            paar.a.Unterricht.Zeilen.Add(new Kopplungszeile { LehrerId = andere[0], FachId = faecher[0], KlassenIds = new() { klasse } });
            for (var i = 1; i < 3; i++) paar.b.Unterricht.Zeilen.Add(new Kopplungszeile { LehrerId = andere[i], FachId = faecher[i], KlassenIds = new() { klasse } });
            Vertretung V(Core.Vertretungsplanung.RegelStunde r, int zeile, VertretungsArt art, int? vertreter) => new()
            {
                Id = dd.NeueId(), Datum = datum, Stunde = r.Stunde, Art = art, Quelle = VertretungsQuelle.Manuell, UnterrichtId = r.Unterricht.Id, ZeilenIndex = zeile,
                LehrerId = r.Unterricht.Zeilen[zeile].LehrerId, VertreterId = vertreter, FachId = r.Unterricht.Zeilen[zeile].FachId, KlassenIds = new() { klasse },
            };
            dd.Vertretungen.Add(V(paar.a, 0, VertretungsArt.Vertretung, andere[3]));
            dd.Vertretungen.Add(V(paar.b, 1, VertretungsArt.Vertretung, null));
            dd.Vertretungen.Add(V(paar.b, 2, VertretungsArt.Entfall, null));
            AppZustand.Setzen(new Dokument(dd), false);
            try
            {
                var f = StundenplanFenster.Neu(ElementTyp.Klasse, klasse, false, true);
                f.WindowState = FormWindowState.Normal;
                f.Bounds = new Rectangle(100, 0, 272, 567);
                Warten(400);
                Vergleich("V11_Kopplung_klein", f, new Size(272, 567));
                var zeilen = f.Plan.GezeichneteKopplungen.ToList();
                var gross = StundenplanFenster.Neu(ElementTyp.Klasse, klasse, false);
                gross.WindowState = FormWindowState.Normal;
                gross.Bounds = new Rectangle(380, 0, 760, 560);
                Warten(400);
                Vergleich("V11b_Kopplung_gross", gross, new Size(760, 560));
                zeilen.AddRange(gross.Plan.GezeichneteKopplungen);
                log.Add($"INFO  V11 Kopplungen {dd.Klassen.First(k => k.Id == klasse).Kurzname} {paar.a.Stunde}./{paar.b.Stunde}. Stunde: {string.Join(" | ", zeilen.Select(z => z.Text + (z.Rot ? " (rot)" : "") + (z.Weg ? " (durchgestrichen)" : "")))}");
                var fehlt = new List<string>();
                if (!zeilen.Any(z => z.Rot && !z.Weg && z.Text.StartsWith('.') && !z.Text.StartsWith(".?"))) fehlt.Add("Änderung rot mit „.“");
                if (!zeilen.Any(z => z.Rot && z.Text.StartsWith(".?"))) fehlt.Add("offene Änderung „.?“");
                if (!zeilen.Any(z => z.Rot && z.Weg)) fehlt.Add("einzeln entfallenes Element durchgestrichen");
                if (!zeilen.Any(z => !z.Rot && !z.Text.StartsWith('.'))) fehlt.Add("unverändertes Element");
                if (fehlt.Count > 0) log.Add($"FEHLER V11: gekoppelte Stunde ohne {string.Join(", ", fehlt)}");
                // Reihenfolge im kleinen Plan: Änderungen oben, offene darunter, unveränderte unten
                var klein = f.Plan.GezeichneteKopplungen.Select(z => z.Text).ToList();
                var folge = string.Concat(klein.Select(t => t.StartsWith(".?") ? "O" : t.StartsWith('.') ? "A" : "U"));
                if (folge.Replace("AOU", "").Replace("AU", "").Length > 0)
                    log.Add($"FEHLER V11: Reihenfolge im kleinen Plan {folge} ({string.Join(" / ", klein)})");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("V14_Plan_Vertretungsstaende", () =>
        {
            // kleiner Klassenplan wie in den Vorbild-Bildern 340/341: offene Vertretung „?Fach?“ (gewählt, rot-gelb umrandet), vertretene
            // Stunde rot, Entfall rot durchgestrichen, verlegte Stunde rot am Ziel – jeweils weißes Feld im mintgrünen Rahmen.
            // Danach niedriger und gescrollt: Der stehende Tageskopf muss nach mehrfachem Scrollen pixelgleich zum ungescrollten sein.
            var sicherung = Dokument.Klonen(AppZustand.D);
            var dd = Dokument.Klonen(AppZustand.D);
            var datum = AppZustand.Datum;
            bool Geeignet(Core.Vertretungsplanung.RegelStunde r) => r.Stunde is >= 1 and <= 6 && r.Unterricht.Zeilen.Count == 1 && r.LehrerId.HasValue && r.KlassenIds.Count == 1
                && !Core.Vertretungsplanung.Absenzen.KlasseAbwesend(dd, r.KlassenIds[0], datum, r.Stunde)
                && !Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, r.LehrerId.Value, datum, r.Stunde)
                && !dd.Vertretungen.Any(v => v.Datum == datum && v.Stunde == r.Stunde && (v.UnterrichtId == r.Unterricht.Id || v.KlassenIds.Contains(r.KlassenIds[0])));
            var alle = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, datum).ToList();
            var gruppe = alle.Where(Geeignet).GroupBy(r => r.KlassenIds[0]).Where(g => g.Select(r => r.Stunde).Distinct().Count() >= 4).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (gruppe is null) { log.Add("INFO  V14: keine Klasse mit vier geeigneten Stunden"); return; }
            var klasse = gruppe.Key;
            var stunden = gruppe.GroupBy(r => r.Stunde).Select(g => g.First()).OrderBy(r => r.Stunde).ToList();
            var andere = dd.Lehrer.Where(l => !l.Ignorieren && !stunden.Any(r => r.LehrerId == l.Id)).Select(l => l.Id).First();
            Vertretung V(Core.Vertretungsplanung.RegelStunde r, VertretungsArt art, int? vertreter) => new()
            {
                Id = dd.NeueId(), Datum = datum, Stunde = r.Stunde, Art = art, Quelle = VertretungsQuelle.Manuell, UnterrichtId = r.Unterricht.Id, ZeilenIndex = 0,
                LehrerId = r.LehrerId, VertreterId = vertreter, FachId = r.Unterricht.Zeilen[0].FachId, KlassenIds = new() { klasse },
            };
            var offen = V(stunden[0], VertretungsArt.Vertretung, null);
            dd.Vertretungen.Add(offen);
            dd.Vertretungen.Add(V(stunden[1], VertretungsArt.Vertretung, andere));
            dd.Vertretungen.Add(V(stunden[2], VertretungsArt.Entfall, null));
            // Verlegung in eine freie Stunde der Klasse (Ursprung entfällt)
            var belegt = alle.Where(r => r.KlassenIds.Contains(klasse)).Select(r => r.Stunde).ToHashSet();
            var frei = Enumerable.Range(1, Math.Min(8, dd.Zeitraster.StundenProTag)).Where(s => !belegt.Contains(s) && s > stunden[3].Stunde).DefaultIfEmpty(-1).First();
            if (frei > 0) Core.Vertretungsplanung.Vertretungen.Verlegen(dd, stunden[3].Unterricht.Id, null, datum, stunden[3].Stunde, datum, frei, ursprungEntfall: true);
            AppZustand.Setzen(new Dokument(dd), false);
            try
            {
                AppZustand.VertretungWaehlen(AppZustand.D.Vertretungen.FirstOrDefault(v => v.Id == offen.Id));
                var f = StundenplanFenster.Neu(ElementTyp.Klasse, klasse, false, true);
                f.WindowState = FormWindowState.Normal;
                f.Bounds = new Rectangle(100, 0, 272, 567);
                Warten(400);
                // offene Vertretung gewählt (rot-gelb), übrige Stunden desselben Unterrichts blau-gelb wie im Vorbild
                if (AppZustand.D.Vertretungen.FirstOrDefault(v => v.Id == offen.Id) is { } ov)
                {
                    f.Plan.MarkierterUnterricht = ov.UnterrichtId;
                    f.Plan.TagesAuswaehlen(ov.Datum, ov.Stunde, ov.UnterrichtId ?? 0, ov.Id);
                }
                Warten(300);
                Vergleich("V14_Plan_Vertretungsstaende", f, new Size(272, 567));
                log.Add($"INFO  V14 {dd.Klassen.First(k => k.Id == klasse).Kurzname}: offen {stunden[0].Stunde}., vertreten {stunden[1].Stunde}., Entfall {stunden[2].Stunde}., verlegt {stunden[3].Stunde}. → {frei}.");
                // Kopf ungescrollt (Bildschirm), dann mehrfach scrollen und wieder vergleichen
                Bitmap Kopf()
                {
                    f.Refresh();
                    var (bereich, kopf) = f.SelbsttestPlanBereich;
                    var b = new Bitmap(bereich.Width, kopf);
                    using var g = Graphics.FromImage(b);
                    g.CopyFromScreen(bereich.Location, Point.Empty, b.Size);
                    return b;
                }
                f.Bounds = new Rectangle(100, 0, 272, 330);
                Warten(300);
                using var vorher = Kopf();
                foreach (var y in new[] { 30, 60, 90, 25, 120, 60, 200, 90 }) { f.SelbsttestScrollen(0, y); Warten(60); }
                f.SelbsttestScrollen(0, 60);
                Warten(300);
                using var nachher = Kopf();
                var anders = 0;
                for (var x = 0; x < Math.Min(vorher.Width, nachher.Width); x++)
                    for (var y = 0; y < Math.Min(vorher.Height, nachher.Height); y++)
                        if (vorher.GetPixel(x, y) != nachher.GetPixel(x, y)) anders++;
                var (pos, _) = f.SelbsttestScrollStand;
                log.Add($"INFO  V14 Kopf nach dem Scrollen (Position {pos.Y}): {anders} von {vorher.Width * vorher.Height} Bildpunkten anders");
                if (pos.Y > 0 && anders > vorher.Width * vorher.Height / 200) log.Add($"FEHLER V14: stehender Tageskopf nach dem Scrollen verändert ({anders} Bildpunkte)");
                Vergleich("V14b_Plan_Vertretung_gescrollt", f, new Size(272, 330));
            }
            finally
            {
                AlleSchliessen();
                AppZustand.VertretungWaehlen(null);
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("V15_Fenstersymbole", () =>
        {
            // jedes Fenster zeigt oben links das UntPlan-Logo: Arbeitsfenster (eigene Titelleiste), Dialog mit festem Rahmen, Meldungsfenster
            var plan = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, true);
            plan.WindowState = FormWindowState.Normal;
            plan.Bounds = new Rectangle(0, 0, 272, 200);
            var d = Dialoge.KurznameDialog.Erzeugen("Kla1", "Klasse 1", out _, out _);
            d.StartPosition = FormStartPosition.Manual;
            d.Location = new Point(420, 260);
            d.Show(this);
            var m = Ui.MeldungsFenster("Verlegung rückgängig?", "UntPlan - Frage", MeldungsArt.Frage, new[] { "Ja", "Nein", "Abbrechen" }, 0, true, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            m.StartPosition = FormStartPosition.Manual;
            m.Location = new Point(720, 260);
            m.Show(this);
            Warten(600);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            Warten(200);
            foreach (Form f in Application.OpenForms)
            {
                var werkzeug = f.FormBorderStyle is FormBorderStyle.FixedToolWindow or FormBorderStyle.SizableToolWindow;
                if (!ReferenceEquals(f.Icon, Symbole.Logo) || (!f.ShowIcon && !werkzeug && f.FormBorderStyle != FormBorderStyle.None))
                    log.Add($"FEHLER V15: Fenster „{f.Text}“ ({f.GetType().Name}) ohne UntPlan-Logo");
                // Dialograhmenstil (WS_EX_DLGMODALFRAME) unterdrückt das Symbol in der Titelleiste
                else if (!werkzeug && f.FormBorderStyle != FormBorderStyle.None && OperatingSystem.IsWindows() && (FensterExStil(f.Handle) & 0x1) != 0)
                    log.Add($"FEHLER V15: Fenster „{f.Text}“ ({f.GetType().Name}) mit Dialograhmen ohne Symbol");
            }
            if (OperatingSystem.IsWindows()) log.Add($"INFO  V15 Dialog: Stil {FensterExStilRoh(d.Handle, -16):X8}, erweitert {FensterExStil(d.Handle):X8}, ShowIcon {d.ShowIcon}, Rahmen {d.FormBorderStyle}");
            void Ausschnitt(string name, Rectangle r)
            {
                using var bmp = new Bitmap(r.Width, r.Height);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, name + "_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            plan.Refresh(); d.Refresh(); m.Refresh();
            Ausschnitt("V15a_Symbol_Arbeitsfenster", plan.Parent!.RectangleToScreen(new Rectangle(plan.Left, plan.Top, 272, 40)));
            Ausschnitt("V15b_Symbol_Dialog", new Rectangle(d.Left, d.Top, Math.Min(d.Width, 300), 50));
            Ausschnitt("V15c_Symbol_Meldung", new Rectangle(m.Left, m.Top, Math.Min(m.Width, 400), 50));
            Ausschnitt("V15d_Symbol_Hauptfenster", RectangleToScreen(new Rectangle(0, 0, 360, 40)));
            m.Close();
            d.Close();
        }, -1);
        void KopfFoto(string datei)
        {
            Refresh();
            _ribbon.Refresh();
            var r = RectangleToScreen(new Rectangle(0, 0, Math.Min(ClientSize.Width, 1300), _schnell.Height + _ribbon.Height));
            using var bmp = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            bmp.Save(Path.Combine(ordner, datei), System.Drawing.Imaging.ImageFormat.Png);
        }
        Schritt("V46_KeyTips", () =>
        {
            // Alt allein blendet die Zugriffstasten der Registerkarten ein, die Taste einer Registerkarte die ihrer Befehle; ein Befehl wird
            // über seine Taste ausgeführt; Esc geht stufenweise zurück; F10 wirkt wie Alt
            ModusFuerBild(true);
            var vorher = WindowState;
            WindowState = FormWindowState.Maximized;
            Warten(400);
            var filter = new KeyTipFilter(this);
            Message Nachricht(int msg, Keys k, long lp = 0) => Message.Create(Handle, msg, (IntPtr)(int)k, (IntPtr)lp);
            bool Senden(int msg, Keys k, long lp = 0) { var m = Nachricht(msg, k, lp); return filter.PreFilterMessage(ref m); }
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
            // Alt mit weiterer Taste (z. B. Alt+Tab) zeigt keine Zugriffstasten
            Senden(WM_SYSKEYDOWN, Keys.Menu); Senden(WM_SYSKEYDOWN, Keys.Tab); Senden(WM_SYSKEYUP, Keys.Menu);
            Pruefen(_ribbon.KeyTipStufe == 0, "Alt+weitere Taste hat die Zugriffstasten eingeblendet.");
            Senden(WM_SYSKEYDOWN, Keys.Menu);
            Pruefen(Senden(WM_SYSKEYUP, Keys.Menu) && _ribbon.KeyTipStufe == 1, "Alt allein blendet die Zugriffstasten nicht ein.");
            var register = _ribbon.KeyTipZiele();
            Pruefen(register.Select(z => z.Taste).Distinct().Count() == register.Count && register.All(z => z.Taste.Length > 0), "Zugriffstasten der Registerkarten nicht eindeutig.");
            KopfFoto("V46_KeyTips_Register_F.png");
            var vp = register.First(z => z.Name == "Vertretungsplanung");
            foreach (var ch in vp.Taste) Senden(WM_KEYDOWN, ch is >= '0' and <= '9' ? Keys.D0 + (ch - '0') : Keys.A + (ch - 'A'));
            Pruefen(_ribbon.KeyTipStufe == 2 && _ribbon.Seiten[_ribbon.AktiveSeite].Text == "Vertretungsplanung", "Taste der Registerkarte wählt sie nicht.");
            var befehle = _ribbon.KeyTipZiele();
            Pruefen(befehle.Select(z => z.Taste).Distinct().Count() == befehle.Count && befehle.All(z => z.Taste.Length > 0), "Zugriffstasten der Befehle nicht eindeutig.");
            // keine Taste ist Anfang einer anderen (sonst wäre die längere nicht erreichbar)
            Pruefen(!befehle.Any(a => befehle.Any(b => b != a && b.Taste.StartsWith(a.Taste, StringComparison.Ordinal))), "Zugriffstaste ist Anfang einer anderen.");
            KopfFoto("V46_KeyTips_Befehle_F.png");
            log.Add($"INFO  V46: Registerkarten {string.Join(" ", register.Select(z => z.Name + "=" + z.Taste))}; Befehle {string.Join(" ", befehle.Select(z => z.Name + "=" + z.Taste))}");
            Senden(WM_KEYDOWN, Keys.Escape);
            Pruefen(_ribbon.KeyTipStufe == 1, "Esc geht nicht zur Registerkartenstufe zurück.");
            Senden(WM_KEYDOWN, Keys.Escape);
            Pruefen(_ribbon.KeyTipStufe == 0, "Esc beendet die Zugriffstasten nicht.");
            // F10, Registerkarte, Befehl „Vertretungen“ öffnet das Fenster
            AlleSchliessen();
            Pruefen(Senden(WM_SYSKEYDOWN, Keys.F10) && _ribbon.KeyTipStufe == 1, "F10 blendet die Zugriffstasten nicht ein.");
            foreach (var ch in vp.Taste) Senden(WM_KEYDOWN, Keys.A + (ch - 'A'));
            var vertr = _ribbon.KeyTipZiele().First(z => z.Name == "Vertretungen");
            foreach (var ch in vertr.Taste) Senden(WM_KEYDOWN, ch is >= '0' and <= '9' ? Keys.D0 + (ch - '0') : Keys.A + (ch - 'A'));
            Warten(500);
            Pruefen(_ribbon.KeyTipStufe == 0, "Zugriffstasten bleiben nach dem Befehl stehen.");
            Pruefen(MdiChildren.OfType<VertretungenFenster>().Any(), "Zugriffstaste „Vertretungen“ öffnet das Fenster nicht.");
            // Mausklick beendet die Anzeige
            _ribbon.KeyTipsStarten();
            var klick = Message.Create(_ribbon.Handle, 0x201, IntPtr.Zero, IntPtr.Zero);
            filter.PreFilterMessage(ref klick);
            Pruefen(_ribbon.KeyTipStufe == 0, "Mausklick beendet die Zugriffstasten nicht.");
            // Trennlinien der Gruppen wie im Vorbild (Bild 308 gemessen: 98, 391, 523, 795, 902, 1040, 1160)
            _ribbon.LayoutStand();
            var trenner = _ribbon.Seiten[_ribbon.AktiveSeite].Gruppen.Select(x => _ribbon.Left + x.Bounds.Right).ToList();
            int[] vorbild = { 98, 391, 523, 795, 902, 1040, 1160 };
            log.Add($"MASS  V46 Gruppentrenner: {string.Join(", ", trenner)} (Vorbild {string.Join(", ", vorbild)}; Abweichung {string.Join(", ", trenner.Zip(vorbild, (a, b) => (a - b).ToString("+0;-0;0")))})");
            WindowState = vorher;
        }, -1);
        Schritt("V47_Dialogstarter", () =>
        {
            // Dialogstarter in der Gruppenecke öffnet den Einstellungsdialog (Stundenplanmodus); im Vertretungsmodus wie im Vorbild keiner
            ModusFuerBild(false);
            var vorher = WindowState;
            WindowState = FormWindowState.Maximized;
            _ribbon.AktiveSeite = 0;
            _ribbon.LayoutStand();
            _ribbon.Invalidate();
            Warten(400);
            var gr = _ribbon.Seiten[0].Gruppen.First(x => x.Text == "Schule");
            Pruefen(!gr.StarterBounds.IsEmpty && gr.Bounds.Contains(gr.StarterBounds), "Dialogstarter der Gruppe „Schule“ fehlt oder liegt außerhalb.");
            KopfFoto("V47_Dialogstarter_F.png");
            var gefunden = false;
            var t = new System.Windows.Forms.Timer { Interval = 700 };
            t.Tick += (_, _) =>
            {
                t.Stop();
                var d = Application.OpenForms.OfType<EinstellungenDialog>().FirstOrDefault();
                gefunden = d != null;
                d?.Close();
            };
            t.Start();
            var mitte = new Point(gr.StarterBounds.X + 5, gr.StarterBounds.Y + 5);
            _ribbon.GetType().GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(_ribbon, new object[] { new MouseEventArgs(MouseButtons.Left, 1, mitte.X, mitte.Y, 0) });
            t.Dispose();
            Pruefen(gefunden, "Dialogstarter öffnet die Einstellungen nicht.");
            ModusFuerBild(true);
            _ribbon.AktiveSeite = _ribbon.Seiten.FindIndex(x => x.Text == "Vertretungsplanung");
            _ribbon.LayoutStand();
            Pruefen(_ribbon.Seiten[_ribbon.AktiveSeite].Gruppen.All(x => x.StarterBounds.IsEmpty), "Im Menüband Vertretungsplanung erscheint ein Dialogstarter (Vorbild: keiner).");
            WindowState = vorher;
        }, -1);
        Schritt("V48_Tabellen_Kopfgruppen", () =>
        {
            // alle Tabellen flimmerfrei (doppelt gepuffert); Kopfgruppen im Vertretungsvorschlag; zweizeilige Kopfgruppen bleiben beim
            // Bildlauf durchgehend; Füllzeit von 1000 Zeilen als Messwert
            ModusFuerBild(true);
            var vorschlag = VorschlagNormal(0);
            FensterOeffnen("abw");
            FensterOeffnen("vertr");
            FensterOeffnen("kal");
            Warten(300);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            var ohne = MdiChildren.SelectMany(Ui.Tabellen).Where(t => !Ui.IstDoppeltGepuffert(t)).Select(t => $"{t.FindForm()?.Text}/{t.Name}").ToList();
            Pruefen(ohne.Count == 0, "Tabellen ohne doppelte Pufferung: " + string.Join(", ", ohne));
            var vg = Ui.Tabellen(vorschlag).First(t => t.Name == "Vorschlag");
            var vz = Ui.Tabellen(vorschlag).First(t => t.Name == "Vorziehung2");
            Pruefen(Steuerelemente.KopfGruppen.Aktiv(vg) && !Steuerelemente.KopfGruppen.Zweizeilig(vg), "Vorschlag: verbundener Kopf „Stundenplan“ fehlt.");
            Pruefen(Steuerelemente.KopfGruppen.Zweizeilig(vz) && vz.ColumnHeadersHeight >= 2 * vz.RowTemplate.Height - 2, "Vorziehungen: zweizeiliger Kopf „Schritt 1/Schritt 2“ fehlt.");
            // Muster: zweizeilige Gruppen über einer breiten Tabelle, dann waagrecht gerollt
            using var f = new Form { Text = "Kopfgruppen", ClientSize = new Size(620, 200), StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), ShowInTaskbar = false, TopMost = true };
            var g = new Steuerelemente.BleibendeTabelle { Dock = DockStyle.Fill, Name = "Muster" };
            f.Controls.Add(g);
            Ui.RasterGestalten(g, false);
            g.RowHeadersVisible = false;
            foreach (var (n, t) in new[] { ("Nr", "Nr."), ("Name", "Name"), ("Tag", "von"), ("Merker", "Merker"), ("Name2", "Name"), ("Tag2", "von"), ("Merker2", "Merker"), ("Text", "Text") })
                g.Columns[g.Columns.Add(n, t)].Width = 90;
            Steuerelemente.KopfGruppen.Einrichten(g, true, new Steuerelemente.KopfGruppen.Gruppe("Schritt 1", "Name", "Tag", "Merker"), new Steuerelemente.KopfGruppen.Gruppe("Schritt 2", "Name2", "Tag2", "Merker2"));
            g.CellPainting += (_, e) => { if (e.RowIndex == -1) Steuerelemente.KopfGruppen.Zeichnen(g, e, Ui.Kopf); };
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            var zeilen = Enumerable.Range(1, 1000).Select(i => { var r = new DataGridViewRow(); r.CreateCells(g, i, "KRU", "Mo-" + (i % 8 + 1), "x", "NEU", "Di-2", "", "Text " + i); return r; }).ToArray();
            g.Rows.AddRange(zeilen);
            uhr.Stop();
            f.Show(this);
            Warten(400);
            var kopf = g.ColumnHeadersHeight;
            Pruefen(kopf >= 2 * g.RowTemplate.Height - 2, "Muster: zweizeiliger Kopf zu niedrig.");
            g.HorizontalScrollingOffset = 120;
            Warten(300);
            f.Refresh();
            var r1 = f.RectangleToScreen(f.ClientRectangle);
            using (var foto = new Bitmap(r1.Width, r1.Height))
            {
                using (var gg = Graphics.FromImage(foto)) gg.CopyFromScreen(r1.Location, Point.Empty, r1.Size);
                foto.Save(Path.Combine(ordner, "V48_Kopfgruppen_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            // Prüfung am selbst gezeichneten Bild (unabhängig von der Bildschirmskalierung)
            using (var bmp = new Bitmap(g.Width, g.Height))
            {
                g.DrawToBitmap(bmp, new Rectangle(0, 0, g.Width, g.Height));
                // Gruppentitel „Schritt 2“ sichtbar: dunkle Schriftpixel in der oberen Kopfhälfte über der Gruppe
                var b2 = Steuerelemente.KopfGruppen.Bereich(g, new Steuerelemente.KopfGruppen.Gruppe("Schritt 2", "Name2", "Tag2", "Merker2"));
                var dunkel = 0;
                for (var x = b2.X + 2; x < Math.Min(b2.X + 60, bmp.Width); x++)
                    for (var y = 2; y < kopf / 2 - 1; y++)
                        if (bmp.GetPixel(x, y).GetBrightness() < 0.4f) dunkel++;
                Pruefen(dunkel > 10, "Gruppentitel „Schritt 2“ nach dem Bildlauf nicht sichtbar.");
            }
            log.Add($"MASS  V48: 1000 Zeilen in {uhr.ElapsedMilliseconds} ms gefüllt, Kopf {kopf} Pixel (Zeile {g.RowTemplate.Height}), doppelt gepuffert {Ui.IstDoppeltGepuffert(g)}");
            f.Close();
        }, -1);
        Schritt("V49_Leisten", () =>
        {
            // Werkzeugleisten wie im Vorbild: kleiner Plan 25 Pixel hoch mit 18 Pixel hoher Elementauswahl (Bild 312), Trennstriche
            // hellgrau, eingedrückte Umschalter als grüne Fläche, graue Aufklappdreiecke, „»“ über dem Dreieck bei Überlauf
            ModusFuerBild(true);
            var plan = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, true);
            plan.WindowState = FormWindowState.Normal;
            plan.Location = new Point(0, 0);
            Warten(600);
            var leiste = plan.Controls.OfType<ToolStrip>().First(t => t.Items.OfType<ToolStripComboBox>().Any());
            var auswahl = leiste.Items.OfType<ToolStripComboBox>().First().ComboBox;
            log.Add($"MASS  V49 kleiner Plan: Leiste {leiste.Height} Pixel (Vorbild {leiste.LogicalToDeviceUnits(25)}), Elementauswahl {auswahl.Height} (Vorbild {auswahl.LogicalToDeviceUnits(18)}), Überlauf {leiste.OverflowButton.HasDropDownItems}");
            Pruefen(leiste.Height == leiste.LogicalToDeviceUnits(25), $"Leiste des kleinen Plans {leiste.Height} statt {leiste.LogicalToDeviceUnits(25)} Pixel hoch.");
            Pruefen(Math.Abs(auswahl.Height - auswahl.LogicalToDeviceUnits(18)) <= 1, $"Elementauswahl {auswahl.Height} statt {auswahl.LogicalToDeviceUnits(18)} Pixel hoch.");
            Bitmap Ausschnitt(Control c)
            {
                c.Refresh();
                var r = c.RectangleToScreen(c.ClientRectangle);
                var bmp = new Bitmap(r.Width, r.Height);
                using var g = Graphics.FromImage(bmp);
                g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                return bmp;
            }
            // Prüfungen am selbst gezeichneten Bild (unabhängig von der Bildschirmskalierung)
            Bitmap Gezeichnet(Control c)
            {
                var bmp = new Bitmap(c.Width, c.Height);
                c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                return bmp;
            }
            using (var b = Ausschnitt(plan)) b.Clone(new Rectangle(0, 0, Math.Min(b.Width, 430), Math.Min(b.Height, 120)), b.PixelFormat).Save(Path.Combine(ordner, "V49_Leiste_kleiner_Plan_F.png"));
            if (leiste.OverflowButton.HasDropDownItems)
            {
                using var b = Gezeichnet(leiste);
                var ob = leiste.OverflowButton.Bounds;
                var dunkel = 0;
                for (var x = ob.X; x < Math.Min(ob.Right, b.Width); x++)
                    for (var y = 2; y < 11; y++)
                        if (b.GetPixel(x, y).R < 170) dunkel++;
                Pruefen(dunkel >= 6, "Überlaufknopf ohne „»“ trotz verborgener Befehle.");
            }
            // Vertretungen: Umschalter „Zu zählende farbig“ eingedrückt, Trennstriche hellgrau
            var vertr = FensterOeffnen("vertr")!;
            vertr.WindowState = FormWindowState.Normal;
            vertr.Bounds = new Rectangle(0, 0, 1000, 400);
            var vl = vertr.Controls.OfType<ToolStrip>().First(t => t.Items.Count > 10);
            var farbig = vl.Items.OfType<ToolStripButton>().First(i => i.Text == "Zu zählende farbig");
            var war = farbig.Checked;
            farbig.Checked = true;
            Warten(400);
            using (var foto = Ausschnitt(vl)) foto.Save(Path.Combine(ordner, "V49_Leiste_Vertretungen_F.png"));
            using (var b = Gezeichnet(vl))
            {
                var fb = farbig.Bounds;
                var c = b.GetPixel(fb.X + 2, fb.Y + 3);
                Pruefen(Math.Abs(c.R - 104) + Math.Abs(c.G - 174) + Math.Abs(c.B - 146) < 12, $"Eingedrückter Umschalter nicht in der Vorbildfarbe (104,174,146): {c}.");
                var sep = vl.Items.OfType<ToolStripSeparator>().First(x => x.Visible && x.Bounds.Width > 0).Bounds;
                var sc = b.GetPixel(sep.X + sep.Width / 2, vl.Height / 2);
                Pruefen(sc.R == 213 && sc.G == 213 && sc.B == 213, $"Trennstrich nicht hellgrau (213,213,213): {sc}.");
                log.Add($"MASS  V49 Vertretungen: Leiste {vl.Height} Pixel (Vorbild 25), Umschalter {c}, Trennstrich {sc}");
            }
            farbig.Checked = war;
        }, -1);
        Schritt("V50_Andockleiste", () =>
        {
            // wahlweise Andockleiste (Krypton.Docking) für das Element-Rollup: rechts andocken, schweben, lösen; Kopf, Menüband,
            // Statuszeile, MDI-Arbeitsfenster und die eigene Darstellung der Menüs bleiben unverändert
            ModusFuerBild(true);
            var vorher = WindowState;
            WindowState = FormWindowState.Maximized;
            Warten(400);
            var mdi = Controls.OfType<MdiClient>().First();
            var mdiVorher = mdi.Bounds;
            var ribbonVorher = _ribbon.Bounds;
            var statusVorher = _status.Bounds;
            var zeichner = ToolStripManager.Renderer;
            var vertr = FensterOeffnen("vertr")!;
            ElementRollup.AndockleisteKante(DockStyle.Right);
            try
            {
                Warten(700);
                Pruefen(ElementRollup.InAndockleiste, "Rollup nicht in der Andockleiste.");
                var lage = Andockleiste.Lage("ElementRollup");
                Pruefen(lage.Contains("Docked"), "Rollup nicht angedockt: " + lage);
                Pruefen(mdi.Width < mdiVorher.Width && mdi.Left == mdiVorher.Left && mdi.Top == mdiVorher.Top, $"Arbeitsbereich nicht neben der Andockleiste: {mdi.Bounds} (vorher {mdiVorher}).");
                if (_ribbon.Bounds != ribbonVorher || _status.Bounds != statusVorher)
                    log.Add("INFO  V50 Steuerelemente: " + string.Join(" | ", Controls.Cast<Control>().Select(c => $"{Controls.GetChildIndex(c)} {c.GetType().Name} {c.Dock} {c.Bounds}")) +
                        $"; Menüband {_ribbon.Bounds} (vorher {ribbonVorher}), Statuszeile {_status.Bounds} (vorher {statusVorher})");
                Pruefen(_ribbon.Bounds == ribbonVorher && _status.Bounds == statusVorher, "Menüband oder Statuszeile durch die Andockleiste verschoben.");
                Pruefen(vertr.IsMdiChild && vertr.MdiParent == this, "Arbeitsfenster ist kein MDI-Fenster mehr.");
                Pruefen(ReferenceEquals(ToolStripManager.Renderer, zeichner), "Krypton hat den globalen Zeichner der Menüs ersetzt.");
                var seite = Andockleiste.Seite("ElementRollup")!;
                log.Add($"MASS  V50: angedockt {seite.RectangleToScreen(seite.ClientRectangle)}, Arbeitsbereich {mdi.Bounds} (vorher {mdiVorher})");
                Pruefen(AppZustand.Einstellungen.RollupAngedockt == "Leiste:Right", "Andockart nicht gemerkt: " + AppZustand.Einstellungen.RollupAngedockt);
                Foto(Path.Combine(ordner, "V50_Andockleiste_F.png"));
                // Kopf der angedockten Zelle in der Titelfarbe der Arbeitsfenster (nicht Kryptons Grau bzw. Gelb)
                Control zelle = seite;
                while (zelle.Parent != null && zelle is not Krypton.Navigator.KryptonNavigator) zelle = zelle.Parent;
                using (var bild = new Bitmap(zelle.Width, 30))
                {
                    var oben = zelle.RectangleToScreen(new Rectangle(0, 0, zelle.Width, 30));
                    using (var g = Graphics.FromImage(bild)) g.CopyFromScreen(oben.Location, Point.Empty, oben.Size);
                    bool Titelfarbe(Color c) => new[] { Steuerelemente.FensterTitel.Farbe(true), Steuerelemente.FensterTitel.Farbe(false) }
                        .Any(t => Math.Abs(c.R - t.R) + Math.Abs(c.G - t.G) + Math.Abs(c.B - t.B) <= 6);
                    var treffer = Enumerable.Range(0, 30).Count(y => Titelfarbe(bild.GetPixel(Math.Min(bild.Width - 1, 60), y)));
                    Pruefen(treffer >= 12, $"Kopf der Andockleiste nicht in der Titelfarbe ({treffer} Pixel, Mitte {bild.GetPixel(Math.Min(bild.Width - 1, 60), 10)}).");
                }
                AppZustand.Einstellungen.RollupSchwebend = "";
                Andockleiste.Schweben("ElementRollup");
                Warten(700);
                lage = Andockleiste.Lage("ElementRollup");
                Pruefen(lage.Contains("Floating"), "Rollup schwebt nicht: " + lage);
                Pruefen(AppZustand.Einstellungen.RollupAngedockt == "Leiste:Schwebend", "Schweben nicht gemerkt: " + AppZustand.Einstellungen.RollupAngedockt);
                var schwebend = Application.OpenForms.OfType<Krypton.Docking.KryptonFloatingWindow>().FirstOrDefault(f => f.Visible);
                Pruefen(schwebend != null, "Schwebendes Fenster der Andockleiste fehlt.");
                var mitte = new Point(schwebend!.Left + schwebend.Width / 2, schwebend.Top + schwebend.Height / 2);
                var hauptMitte = new Point(Left + Width / 2, Top + Height / 2);
                log.Add($"MASS  V50b: schwebend {schwebend.Bounds} „{schwebend.Text}“, Mitte Hauptfenster {hauptMitte}");
                Pruefen(Math.Abs(mitte.X - hauptMitte.X) <= 60 && Math.Abs(mitte.Y - hauptMitte.Y) <= 60, $"Schwebendes Rollup nicht mittig über dem Hauptfenster: {schwebend.Bounds}.");
                Pruefen(schwebend.Text == "Element-Rollup", "Titel des schwebenden Fensters: " + schwebend.Text);
                Pruefen(mdi.Bounds == mdiVorher, $"Arbeitsbereich nach dem Schweben nicht wieder voll: {mdi.Bounds}.");
                Foto(Path.Combine(ordner, "V50b_Andockleiste_schwebend_F.png"));
                ElementRollup.AndockleisteKante(DockStyle.None);
                Warten(500);
                Pruefen(!ElementRollup.InAndockleiste && Application.OpenForms.OfType<ElementRollup>().Any(f => f.TopLevel && f.Visible), "Rollup nach dem Lösen nicht wieder als Fenster sichtbar.");
                Pruefen(mdi.Bounds == mdiVorher, $"Arbeitsbereich nach dem Lösen verändert: {mdi.Bounds}.");
                // das eigene Andocken bleibt daneben unverändert nutzbar
                ElementRollup.KanteSetzen(DockStyle.Left);
                Warten(300);
                Pruefen(ElementRollup.Kante == DockStyle.Left, "Eigenes Andocken des Rollups funktioniert nicht mehr.");
                ElementRollup.KanteSetzen(DockStyle.None);
                Warten(300);
                Pruefen(Application.OpenForms.OfType<ElementRollup>().Any(f => f.TopLevel && f.Visible), "Rollup nach dem Lösen vom eigenen Rand nicht sichtbar.");
            }
            finally
            {
                // auch nach einem Fehler nichts angedockt lassen (die folgenden Bildschirmfotos brauchen den vollen Arbeitsbereich)
                if (ElementRollup.InAndockleiste) ElementRollup.AndockleisteKante(DockStyle.None);
                if (ElementRollup.Kante != DockStyle.None) ElementRollup.KanteSetzen(DockStyle.None);
                foreach (var r in Application.OpenForms.OfType<ElementRollup>().ToList()) r.Close();
                AppZustand.Einstellungen.RollupAngedockt = "";
                WindowState = vorher;
            }
        }, -1);
        Schritt("V51_Vorbild308", () =>
        {
            // Gesamtbild wie Bild 308 des Vorbilds (1:1 vermessen): Montag, 30.08.2021 (Schuljahr 2021/2022), eine Entfallstunde in der
            // 1. Stunde, Kalender und Absenzen links, Vertretungen aktiv in der Mitte, drei kleine Pläne (Klasse, Lehrkraft, Raum) darunter,
            // Vertretungsvorschlag rechts; Fensterlagen in Pixeln des Arbeitsbereichs wie im Vorbild
            var sicherung = Dokument.Klonen(AppZustand.D);
            var datumVorher = AppZustand.Datum;
            var vorherZustand = WindowState;
            var detailVorher = AppZustand.Einstellungen.KalenderDetailOffen;
            var assistentVorher = _assistent.Visible;
            try
            {
                ModusFuerBild(true);
                // Bildschirm des Vorbilds: 1920 × 1080 mit Taskleiste, das maximierte Fenster ist 1032 Pixel hoch (der Runner hat keine Taskleiste)
                SelbsttestHoehe = 1032;
                // Vorbild-Bildschirmfoto 1919 Pixel breit: der Arbeitsbereich ist damit 1 Pixel schmaler als der Vorschlag reicht, daher
                // zeigt er wie dort auch den waagrechten Rollbalken
                SelbsttestBreite = 1919;
                WindowState = FormWindowState.Normal;
                MaximalgroesseSetzen();
                WindowState = FormWindowState.Maximized;
                Warten(400);
                if (_assistent.Visible) { _assistent.Visible = false; _assistentSplitter.Visible = false; }
                var vorbildTag = new DateOnly(2021, 8, 30);
                Vertretung? entfall = null;
                AppZustand.Doc.Aendern("Vorbild 308", AenderungsArt.Alles, x =>
                {
                    VorbildDaten(x);
                    var altVon = x.Einstellungen.SchuljahrVon;
                    x.Einstellungen.SchuljahrVon = new DateOnly(2021, 8, 18);
                    x.Einstellungen.SchuljahrBis = new DateOnly(2022, 6, 24);
                    foreach (var p in x.Perioden.Where(p => p.Von <= altVon)) p.Von = x.Einstellungen.SchuljahrVon;
                    // Zeitraster wie im Vorbild: 9 Stunden, Frühaufsicht „FA“ vor der 1. Stunde (nur in dieser Szene, nicht in den Nutzerdaten)
                    x.Stundenplan.RemoveAll(p => p.Stunde > 9);
                    x.Zeitraster.StundenProTag = 9;
                    // im Vorbild sind alle Stunden aller Tage verfügbar (keine grauen Felder am Freitagnachmittag)
                    foreach (var k in x.Zeitraster.Belegung.Where(b => b.Value == Tageszeit.Leer).Select(b => b.Key).ToList()) x.Zeitraster.Belegung.Remove(k);
                    if (!x.Zeitraster.Pausen.Any(p => p.NachStunde == 0))
                        x.Zeitraster.Pausen.Insert(0, new Pause { NachStunde = 0, Bezeichnung = "FA", DauerMinuten = 15 });
                    Nrw.FerienEintragen(x);
                    var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(x, vorbildTag);
                    // wie im Vorbild: Entfall der 1. Stunde einer höheren Klasse (dort 10A), ohne Absenz
                    var e1 = x.Klassen.AsEnumerable().Reverse().SelectMany(k => tp.VonKlasse(k.Id))
                        .First(e => e.Stunde == 1 && e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht is { } && e.KlassenIds.Count == 1 && e.LehrerIds.Count == 1);
                    Core.Vertretungsplanung.Vertretungen.Entfallen(x, e1.Unterricht!.Id, null, vorbildTag, 1);
                });
                AppZustand.DatumSetzen(vorbildTag);
                entfall = AppZustand.D.Vertretungen.FirstOrDefault(v => v.Datum == vorbildTag) ?? throw new InvalidOperationException("Vorbild 308: keine Entfallstunde entstanden");
                AppZustand.VertretungWaehlen(entfall);
                AppZustand.Einstellungen.KalenderDetailOffen = false;
                var dd = AppZustand.D;
                var tp2 = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, vorbildTag);
                // wie im Vorbild: Klassenplan voll in den Stunden 1 bis 6 und frei am Nachmittag, Lehrerplan möglichst voll
                var unt = dd.Unterrichte.ToDictionary(u => u.Id);
                var wochenplan = dd.AktivePeriode.Plan.Where(p => unt.ContainsKey(p.UnterrichtId)).ToList();
                int KlassenWert(Klasse k)
                {
                    var stunden = wochenplan.Where(p => unt[p.UnterrichtId].Zeilen.Any(z => z.KlassenIds.Contains(k.Id))).Select(p => (p.Tag, p.Stunde)).Distinct().ToList();
                    return stunden.Count(t => t.Stunde <= 6) - 2 * stunden.Count(t => t.Stunde > 6);
                }
                var klasse = dd.Klassen.Where(k => k.Kurzname.Length == 3 && char.IsDigit(k.Kurzname[0])).OrderByDescending(KlassenWert)
                    .ThenBy(k => k.Kurzname, StringComparer.Ordinal).FirstOrDefault() ?? dd.Klassen.First();
                int LehrerWoche(Lehrer l) => wochenplan.Where(p => unt[p.UnterrichtId].Zeilen.Any(z => z.LehrerId == l.Id)).Select(p => (p.Tag, p.Stunde)).Distinct().Count();
                var lehrer = dd.Lehrer.Where(l => l.Id != entfall.LehrerId).OrderByDescending(LehrerWoche).ThenByDescending(l => tp2.VonLehrer(l.Id).Count()).First();
                var raum = dd.Raeume.OrderByDescending(r => tp2.Eintraege.Count(e => e.Findetstatt && e.RaumIds.Contains(r.Id))).First();
                Form Lage(Form f, Rectangle r) { f.WindowState = FormWindowState.Normal; f.Bounds = r; return f; }
                MdiFenster.SelbsttestOhneKlemmen = true;
                var kleinePlaene = new List<StundenplanFenster>();
                // Vorbild (Bildschirmpixel minus Ursprung des Arbeitsbereichs 2/155)
                var kalender = (KalenderFenster)Lage(FensterOeffnen("kal")!, new Rectangle(0, 8, 500, 300));
                var absenzen = (AbwesenheitenFenster)Lage(FensterOeffnen("abw")!, new Rectangle(0, 308, 500, 400));
                // wie im Vorbild: Zeitraumart „Von-Bis“ vom 30.08.2021 bis 24.07.2022 (329 Tage), Schloss offen
                absenzen.SelbsttestZeitraum.SelbsttestSetzen(Steuerelemente.Zeitraumart.VonBis, new DateTime(2021, 8, 30), new DateTime(2022, 7, 24));
                // die drei Pläne zeigen wie im Vorbild eigene Elemente (sie folgen der gewählten Entfallstunde nicht)
                // gemessen: Klassenplan 309 breit ab 500/408, Lehrerplan 287 ab 807/406, Raumplan 362 ab 1094/403 (die beiden ersten reichen unter
                // den Arbeitsbereich, daher Rollbalken wie im Vorbild)
                foreach (var (typ, id, x, y, w, h) in new[] { (ElementTyp.Klasse, klasse.Id, 500, 408, 309, 590), (ElementTyp.Lehrer, lehrer.Id, 807, 406, 287, 590), (ElementTyp.Raum, raum.Id, 1094, 403, 362, 560) })
                {
                    var plan = StundenplanFenster.Neu(typ, id, false, true);
                    plan.Verknuepft = false;
                    Lage(plan, new Rectangle(x, y, w, h));
                    kleinePlaene.Add(plan);
                }
                Lage(FensterOeffnen("vorschlag")!, new Rectangle(1455, 7, 444, 769));
                var vertr = Lage(FensterOeffnen("vertr")!, new Rectangle(500, 8, 950, 400));
                vertr.Activate();
                Warten(500);
                AppZustand.VertretungWaehlen(entfall);
                // wie im Vorbild: im Klassenplan Montag, in Lehrer- und Raumplan Freitag der 5. Stunde gewählt (Tag und Stunde rosa)
                foreach (var (plan, tag) in kleinePlaene.Zip(new[] { 0, 4, 4 })) { plan.Plan.ZelleMarkieren(tag, 5); plan.Plan.Invalidate(); }
                // wie im Vorbild: Fokus in der Vertretungsliste, aktuelle Zelle „Art“
                ((VertretungenFenster)vertr).SelbsttestArtWaehlen();
                // wie im Vorbild: im Kalender die letzte Spalte des Tags gewählt (Liste nach rechts gerollt)
                kalender.SelbsttestLetzteSpalte();
                Steuerelemente.Auswahlbreite.AlleErfassen();
                Warten(900);
                var mdi = Controls.OfType<MdiClient>().First();
                kalender.SelbsttestLetzteSpalte();
                // wie im Vorbild: in den Absenzen die Spalte „Lehrer“ der Eingabezeile aktuell
                absenzen.SelbsttestWaehlen("E");
                foreach (var m in MdiChildren.OfType<MdiFenster>()) m.AuswahlMarkierungenAufheben();
                // Statuszeile wie im Vorbild: Grundtext (dort wurde die Spalte nicht zuletzt per Tastatur gewechselt)
                _statusLinks.Text = "Mit F1 erhalten Sie Hilfe.";
                Warten(300);
                foreach (var f in MdiChildren) foreach (var rl in R3cAlle(f).OfType<Steuerelemente.Reiterleiste>()) log.Add($"MASS  V51 Reiter {f.Text}: {rl.SelbsttestMasse()}");
                log.Add("MASS  V51 Auswahlfelder: " + string.Join(" | ", MdiChildren.SelectMany(MdiFenster.AlleAuswahlfelder).Where(c => c.Visible)
                    .Select(c => $"{c.Text}:{c.DropDownStyle}/{c.SelectionLength}/{(c.Focused ? "F" : "-")}")) + $"; Vertretungen Fokus {vertr.ContainsFocus}, aktiv {Form.ActiveForm?.Text}, Kind {ActiveMdiChild?.Text}");
                log.Add($"MASS  V51_Vorbild308: Arbeitsbereich {mdi.RectangleToScreen(mdi.ClientRectangle)}, Entfall {entfall.Stunde}. Stunde, Klasse {klasse.Kurzname}, Lehrkraft {lehrer.Kurzname}, Raum {raum.Kurzname}");
                foreach (var f in MdiChildren) log.Add($"MASS  V51 Fenster „{f.Text}“: {f.Bounds}, Client {f.ClientSize}");
                R3DRollbereich(mdi.Handle, 0, out var hMin, out var hMax);
                R3DRollbereich(mdi.Handle, 1, out var vMin, out var vMax);
                log.Add($"MASS  V51 Arbeitsbereich-Rollbalken: Stil {FensterExStilRoh(mdi.Handle, -16) & 0x300000:X}, waagrecht {hMin}..{hMax}, senkrecht {vMin}..{vMax}");
                Foto(Path.Combine(ordner, "V51_Vorbild308_F.png"));
                // Messwerte zur Abstimmung auf das Vorbild: Registerkarten (Lage, Textbreite GDI) und Gruppen des Menübands
                var tabSchrift = new Font("Segoe UI", 9f);
                log.Add("MASS  V51 Register: " + string.Join(" | ", _ribbon.Seiten.Where(x => x.IstSichtbar).Select(x =>
                    $"{x.Text} {x.TabBounds.X}+{x.TabBounds.Width} t{TextRenderer.MeasureText(x.Text, tabSchrift, Size.Empty, TextFormatFlags.NoPadding).Width}")));
                if (_ribbon.Seiten.ElementAtOrDefault(_ribbon.AktiveSeite) is { } aktiveSeite)
                    log.Add("MASS  V51 Gruppen: " + string.Join(" | ", aktiveSeite.Gruppen.Select(gr => $"{gr.Text} {gr.Bounds.X}-{gr.Bounds.Right}: " +
                        string.Join(",", gr.Eintraege.Select(e => $"{e.Text}@{e.Bounds.X}+{e.Bounds.Width}")))));
            }
            finally
            {
                AlleSchliessen();
                SelbsttestHoehe = null;
                SelbsttestBreite = null;
                MaximalgroesseSetzen();
                if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; WindowState = FormWindowState.Maximized; }
                MdiFenster.SelbsttestOhneKlemmen = false;
                AppZustand.Einstellungen.KalenderDetailOffen = detailVorher;
                if (assistentVorher) { _assistent.Visible = true; _assistentSplitter.Visible = true; }
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
                AppZustand.DatumSetzen(datumVorher);
                WindowState = vorherZustand;
            }
        }, -1);
        Schritt("V52_Aufklapplisten", () =>
        {
            // Vorbild-Bilder 348 bis 352: Veranstaltungen mit Aufklappknopf in der aktuellen Zelle und den Aufklapplisten Lehrer und Klasse,
            // Sondereinsätze mit offener Lehrerliste und der Dialog „Auswahl“ (Klassen)
            ModusFuerBild(true);
            var vorher = WindowState;
            var datumVorher = AppZustand.Datum;
            var sicherung = Dokument.Klonen(AppZustand.D);
            WindowState = FormWindowState.Maximized;
            Warten(400);
            try
            {
                // wie im Vorbild: Montag, 30.08.2021 (Schuljahr 2021/2022) ohne Veranstaltungen (leere Liste, nur die Eingabezeile),
                // Daten im Aufbau des Vorbilds
                var vorbildTag = new DateOnly(2021, 8, 30);
                AppZustand.Doc.Aendern("Vorbild 348", AenderungsArt.Alles, x =>
                {
                    VorbildDaten(x);
                    var altVon = x.Einstellungen.SchuljahrVon;
                    x.Einstellungen.SchuljahrVon = new DateOnly(2021, 8, 18);
                    x.Einstellungen.SchuljahrBis = new DateOnly(2022, 6, 24);
                    foreach (var p in x.Perioden.Where(p => p.Von <= altVon)) p.Von = x.Einstellungen.SchuljahrVon;
                    x.Veranstaltungen.RemoveAll(v => v.Von <= vorbildTag && v.Bis >= vorbildTag);
                });
                AppZustand.DatumSetzen(vorbildTag);
                var va = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                va.WindowState = FormWindowState.Normal;
                va.Bounds = new Rectangle(131, 45, 988, 416);
                va.Activate();
                va.SelbsttestNeueZeile();
                Warten(500);
                Foto(Path.Combine(ordner, "V52a_Veranstaltungen_F.png"));
                foreach (var (spalte, bild) in new[] { ("L", "V52b_Liste_Lehrer_F.png"), ("K", "V52c_Liste_Klasse_F.png") })
                {
                    va.SelbsttestAuswahlZeigen(spalte);
                    Warten(500);
                    var gl = Ui.Tabellen(va).First();
                    Pruefen(gl.EditingControl is ComboBox { DroppedDown: true }, $"Aufklappliste der Spalte {spalte} nicht offen.");
                    var l = (ComboBox)gl.EditingControl!;
                    log.Add($"MASS  V52 Liste {spalte}: {l.RectangleToScreen(l.ClientRectangle)}, Breite {l.DropDownWidth}, Schrift {l.Font.Name} {l.Font.SizeInPoints}");
                    Foto(Path.Combine(ordner, bild));
                    l.DroppedDown = false;
                    gl.CancelEdit();
                    gl.EndEdit();
                    Warten(200);
                }
                va.Close();
                // Sondereinsätze (modal): Lehrerliste in der leeren Zeile öffnen, danach „Klassen“ (Dialog „Auswahl“)
                var stufe = 0;
                var fehler = "";
                var t = new System.Windows.Forms.Timer { Interval = 600 };
                t.Tick += (_, _) =>
                {
                    var f = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Text == "Sondereinsätze");
                    if (f is null) { if (++stufe > 20) t.Stop(); return; }
                    try
                    {
                        var g = Ui.Tabellen(f).First();
                        switch (stufe++)
                        {
                            case 0:
                                f.Location = new Point(Math.Max(0, Left + 330), Top + 290);
                                g.Focus();
                                g.CurrentCell = g.Rows[g.Rows.Count - 1].Cells["L"];
                                // Liste der Zelle öffnen wie mit Alt+↓ (der gepostete Mausklick erreichte die Zelle im Runner nicht zuverlässig)
                                f.Activate();
                                SendKeys.Send("%{DOWN}");
                                break;
                            case 1:
                                if (g.EditingControl is not ComboBox { DroppedDown: true } offen) { fehler = "Lehrerliste öffnet mit Alt+↓ nicht."; break; }
                                Foto(Path.Combine(ordner, "V52d_Sondereinsaetze_Lehrer_F.png"));
                                offen.DroppedDown = false;
                                g.CancelEdit();
                                g.EndEdit();
                                break;
                            case 2:
                                var t2 = new System.Windows.Forms.Timer { Interval = 700 };
                                t2.Tick += (_, _) =>
                                {
                                    t2.Stop();
                                    var a = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Text == "Auswahl");
                                    if (a is null) { fehler = "Dialog „Auswahl“ nicht geöffnet."; return; }
                                    a.Location = new Point(f.Left + 293, f.Top - 70);
                                    Warten(300);
                                    Foto(Path.Combine(ordner, "V52e_Auswahl_F.png"));
                                    a.DialogResult = DialogResult.Cancel;
                                    a.Close();
                                };
                                t2.Start();
                                f.Controls.OfType<Button>().First(b => b.Text == "Klassen").PerformClick();
                                t2.Dispose();
                                break;
                            default:
                                t.Stop();
                                f.DialogResult = DialogResult.Cancel;
                                f.Close();
                                break;
                        }
                    }
                    catch (Exception ex) { fehler = ex.Message; t.Stop(); f.Close(); }
                };
                t.Start();
                SondereinsatzDialog.Neu(this, AppZustand.Datum, 1, Array.Empty<int>(), Array.Empty<int>());
                t.Stop();
                t.Dispose();
                Pruefen(fehler.Length == 0, "Sondereinsätze: " + fehler);
            }
            finally
            {
                Steuerelemente.MehrfachAuswahl.SelbsttestSchliessen();
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
                AppZustand.DatumSetzen(datumVorher);
                WindowState = vorher;
            }
        }, -1);
        Schritt("V56_Aufklapplisten_einheitlich", () =>
        {
            // eine Regel für alle Aufklapplisten (Steuerelemente.Aufklappliste): auch die Listen unter Tabellenzellen (Veranstaltungen,
            // Unterricht, Sondereinsätze) öffnen mit Knopf, Alt+↓ und F4, Tippen markiert den besten Treffer, Tab/Enter übernehmen,
            // Esc schließt ohne Änderung
            var sicherung = Dokument.Klonen(AppZustand.D);
            var fehler = new List<string>();
            try
            {
                ModusFuerBild(false);
                var va = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                va.WindowState = FormWindowState.Normal;
                va.Bounds = new Rectangle(60, 40, 988, 416);
                va.Activate();
                va.SelbsttestNeueZeile();
                Warten(300);
                var g = Ui.Tabellen(va).First();
                ComboBox? Offen() => g.EditingControl is ComboBox { DroppedDown: true } c && g.IsCurrentCellInEditMode ? c : null;
                var klassen = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Klasse).Where(k => !k.Ignorieren).Select(k => k.Kurzname).ToList();
                var (k1, k2) = (klassen[1], klassen[2]);
                // Alt+↓ öffnet, Tippen und Tab übernehmen
                g.Focus();
                SendKeys.SendWait("%{DOWN}");
                Warten(300);
                if (Offen() is not { } liste) fehler.Add("Alt+↓ öffnet die Klassenliste nicht");
                else
                {
                    // mehrere Klassen nacheinander: nach dem Komma wird mit dem nächsten Namen gesucht
                    Steuerelemente.ListenSuche.SelbsttestTippen(liste, k1 + "," + k2);
                    Warten(200);
                    Steuerelemente.ListenSuche.SelbsttestTaste(liste, Keys.Enter);
                    Warten(100);
                    if (liste.Text != k1 + "," + k2) fehler.Add($"Enter nach „{k1},{k2}“ ergibt „{liste.Text}“");
                    g.EndEdit();
                    Warten(300);
                    if (!AppZustand.D.Veranstaltungen.Any(v => v.KlassenIds.Count == 2 && v.KlassenIds.All(i => AppZustand.D.Klassen.First(x => x.Id == i).Kurzname is { } n && (n == k1 || n == k2))))
                        fehler.Add("zwei getippte Klassen nicht gespeichert");
                }
                // F4 öffnet, Esc verwirft
                va.SelbsttestNeueZeile();
                Warten(150);
                g.Focus();
                SendKeys.SendWait("{F4}");
                Warten(300);
                if (Offen() is not { } l2) fehler.Add("F4 öffnet die Liste nicht");
                else
                {
                    var zahl = AppZustand.D.Veranstaltungen.Count;
                    Steuerelemente.ListenSuche.SelbsttestTippen(l2, k1);
                    Steuerelemente.ListenSuche.SelbsttestTaste(l2, Keys.Escape);
                    Warten(200);
                    if (l2.DroppedDown) fehler.Add("Esc schließt die Liste nicht");
                    if (l2.Text.Length > 0) fehler.Add($"Esc lässt „{l2.Text}“ stehen");
                    g.EndEdit();
                    Warten(200);
                    if (AppZustand.D.Veranstaltungen.Count != zahl) fehler.Add("Esc hat trotzdem einen Eintrag übernommen");
                }
                va.Close();
                // Unterricht (Spalte Klassen) nutzt denselben Baustein
                if (FensterOeffnen("u:Klasse") is { } uf)
                {
                    Warten(300);
                    if (!Ui.Tabellen(uf).Any(Steuerelemente.MehrfachAuswahl.IstAngebunden)) fehler.Add("Unterricht: Klassenzellen nicht über den gemeinsamen Baustein");
                    uf.Close();
                }
            }
            finally
            {
                Steuerelemente.MehrfachAuswahl.SelbsttestSchliessen();
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
            if (fehler.Count > 0) throw new InvalidOperationException("Aufklapplisten uneinheitlich: " + string.Join("; ", fehler));
            log.Add("INFO  V56 Aufklapplisten: Zellenlisten mit Alt+↓, F4, Tippen, Tab und Esc wie alle Auswahllisten");
        }, -1);
        Schritt("V57_Auswahllisten_wie_Absenzen", () =>
        {
            // alle Auswahllisten der Veranstaltungen und der Sondereinsätze sehen aus und verhalten sich genau
            // wie bei der Eingabe von Absenzen (Lehrer, Grund): gemeinsamer Baustein SuchKombi.WieAbsenzen, gleiche Spalteneinstellung,
            // gleiche Schrift, Lupe, Direktsuche (Aufklappen, Tippen, Enter), Liste mit Kurz- und Langnamen; die Mehrfachauswahl
            // (Klassen, Lehrer, Räume) zeigt dieselben Symbole und Langnamen wie die Absenzen
            var sicherung = Dokument.Klonen(AppZustand.D);
            var fehler = new List<string>();
            var protokoll = new List<string>();
            // Bearbeitung der Zelle beginnen und die Einstellungen der Auswahlliste lesen (danach ohne Änderung abbrechen)
            string? Listenkennung(string ort, DataGridView g, string spalte, bool lupeOptional)
            {
                if (g.Columns[spalte] is not { } c || c is not (DataGridViewComboBoxColumn or Steuerelemente.ListenSpalte)) { fehler.Add($"{ort} {spalte}: keine Auswahlspalte"); return null; }
                var zeile = g.Rows.Cast<DataGridViewRow>().LastOrDefault(r => r.Visible && !r.Cells[c.Index].ReadOnly && Steuerelemente.SuchKombi.IstAuswahl(r.Cells[c.Index]));
                if (zeile is null) { fehler.Add($"{ort} {spalte}: keine bearbeitbare Zeile"); return null; }
                g.Focus();
                g.CurrentCell = zeile.Cells[c.Index];
                if (!g.BeginEdit(true) || g.EditingControl is not ComboBox cb) { fehler.Add($"{ort} {spalte}: Bearbeitung beginnt nicht"); return null; }
                Warten(150);
                var lupe = Steuerelemente.SuchKombi.HatLupe(cb);
                if (!lupe && !(lupeOptional && !Steuerelemente.SuchKombi.PlatzFuerLupe(cb))) fehler.Add($"{ort} {spalte}: ohne Lupe");
                if (!Steuerelemente.ListenSuche.IstEingerichtet(cb)) fehler.Add($"{ort} {spalte}: ohne Direktsuche");
                // Langname des ersten Stammdateneintrags wird angezeigt (eigene Darstellung wie bei den Absenzen)
                cb.DroppedDown = true;
                Warten(120);
                var breite = cb.DropDownWidth;
                cb.DroppedDown = false;
                var k = $"Stil={cb.DropDownStyle} AutoComplete={cb.AutoCompleteMode} Zeichnen={cb.DrawMode} Sichtbar={cb.MaxDropDownItems} Schrift={cb.Font.Name} {cb.Font.SizeInPoints} " +
                        $"Zeile={cb.ItemHeight} Breite>={(breite >= Steuerelemente.ListenSuche.MindestListenbreite ? "ok" : breite.ToString())}";
                protokoll.Add($"{ort} {spalte}: {k} Lupe={lupe}");
                g.CancelEdit();
                g.EndEdit();
                return k;
            }
            try
            {
                ModusFuerBild(true);
                var abw = FensterOeffnen("abw")!;
                Warten(300);
                var ga = Ui.Tabellen(abw).First(t => t.Columns.Contains("E") && t.Columns.Contains("G"));
                if (!Steuerelemente.SuchKombi.IstWieAbsenzen(ga)) fehler.Add("Absenzen: nicht über SuchKombi.WieAbsenzen");
                var vorbild = Listenkennung("Absenzen", ga, "G", false);
                var vorbildName = Listenkennung("Absenzen", ga, "E", false);
                abw.Close();
                var va = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                va.WindowState = FormWindowState.Normal;
                va.Bounds = new Rectangle(60, 40, 988, 416);
                va.Activate();
                va.SelbsttestNeueZeile();
                Warten(300);
                var gv = Ui.Tabellen(va).First();
                if (!Steuerelemente.SuchKombi.IstWieAbsenzen(gv)) fehler.Add("Veranstaltungen: nicht über SuchKombi.WieAbsenzen");
                foreach (var sp in new[] { "K", "KT", "L", "R", "F", "G", "SG" })
                    if (Listenkennung("Veranstaltungen", gv, sp, true) is { } k && vorbild != null && k != vorbild) fehler.Add($"Veranstaltungen {sp}: {k} statt {vorbild}");
                va.Close();
                // Sondereinsätze (modal): Tabelle prüfen, dann abbrechen
                var stufe = 0;
                var t = new System.Windows.Forms.Timer { Interval = 400 };
                t.Tick += (_, _) =>
                {
                    var f = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Text == "Sondereinsätze");
                    if (f is null) { if (++stufe > 30) t.Stop(); return; }
                    t.Stop();
                    try
                    {
                        var g = Ui.Tabellen(f).First();
                        if (!Steuerelemente.SuchKombi.IstWieAbsenzen(g)) fehler.Add("Sondereinsätze: nicht über SuchKombi.WieAbsenzen");
                        foreach (var sp in new[] { "L", "K", "F", "R", "G" })
                            if (Listenkennung("Sondereinsätze", g, sp, false) is { } k && vorbild != null && k != vorbild) fehler.Add($"Sondereinsätze {sp}: {k} statt {vorbild}");
                    }
                    catch (Exception ex) { fehler.Add("Sondereinsätze: " + ex.Message); }
                    f.DialogResult = DialogResult.Cancel;
                    f.Close();
                };
                t.Start();
                SondereinsatzDialog.Neu(this, AppZustand.Datum, 1, Array.Empty<int>(), Array.Empty<int>());
                t.Stop();
                t.Dispose();
                // Mehrfachauswahl (Veranstaltungen, Sondereinsätze): Symbole und Langnamen wie in der Lehrerliste der Absenzen
                foreach (var typ in new[] { ElementTyp.Lehrer, ElementTyp.Klasse, ElementTyp.Raum })
                    if (!ReferenceEquals(Steuerelemente.MehrfachAuswahl.Symbol(typ), Steuerelemente.SuchKombi.ElementSymbol(typ))) fehler.Add($"Mehrfachauswahl {typ}: anderes Symbol als bei den Absenzen");
                if (AppZustand.D.Lehrer.FirstOrDefault() is { } l &&
                    Steuerelemente.MehrfachAuswahl.WieAbsenzen(l, ElementTyp.Lehrer).Lang != Steuerelemente.SuchKombi.AbsenzStil(l)?.Zusatz) fehler.Add("Mehrfachauswahl: Langname der Lehrkraft anders als bei den Absenzen");
                if (vorbildName is null) fehler.Add("Absenzen: Namensliste nicht geprüft");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
            foreach (var p in protokoll) log.Add("MASS  V57 " + p);
            if (fehler.Count > 0) throw new InvalidOperationException("Auswahllisten nicht wie bei den Absenzen: " + string.Join("; ", fehler));
            log.Add("INFO  V57 Auswahllisten: Veranstaltungen und Sondereinsätze wie die Absenzen (Lupe, Schrift, Direktsuche, Kurz- und Langname)");
        }, -1);
        Schritt("V59_Veranstaltung_Pruefung", () =>
        {
            // Veranstaltung über einer Prüfung: das Entscheidungsfenster kommt; stattfinden, absagen und abbrechen wirken wie beschriftet
            var sicherung = Dokument.Klonen(AppZustand.D);
            var hook = Ui.AuswahlAntwort;
            var fehler = new List<string>();
            try
            {
                ModusFuerBild(true);
                var klasse = AppZustand.D.Klassen.First(x => !x.Ignorieren).Id;
                foreach (var (antwort, wort) in new (int?, string)[] { (0, "stattfinden"), (1, "absagen"), (null, "abbrechen") })
                {
                    var d = Dokument.Klonen(sicherung);
                    d.Klausuren.Clear();
                    d.Veranstaltungen.Clear();
                    var k = new Klausur { Id = d.NeueId(), Name = "Probearbeit", Datum = AppZustand.Datum, StundeVon = 2, StundeBis = 3, KlassenIds = { klasse } };
                    d.Klausuren.Add(k);
                    Core.Vertretungsplanung.Vertretungen.Aktualisieren(d, AppZustand.Datum);
                    AppZustand.Setzen(new Dokument(d), false);
                    var fragen = new List<(string Text, IReadOnlyList<string> Knoepfe)>();
                    Ui.AuswahlAntwort = (t, o) => { fragen.Add((t, o)); return antwort; };
                    var va = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                    Warten(300);
                    va.SelbsttestNeueZeile();
                    va.Schnell(Core.Vertretungsplanung.VeranstaltungsAuswahl.Feld.Klassen, new[] { klasse });
                    Warten(300);
                    if (fragen.Count != 1) fehler.Add($"{wort}: {fragen.Count} Abfragen statt 1");
                    if ((AppZustand.D.Veranstaltungen.Count == 1) != (antwort != null)) fehler.Add($"{wort}: {AppZustand.D.Veranstaltungen.Count} Veranstaltungen");
                    if (AppZustand.D.Klausuren.Any(x => x.Id == k.Id) != (antwort != 1)) fehler.Add($"{wort}: Prüfung {(antwort == 1 ? "noch da" : "fehlt")}");
                    if (antwort == 0 && fragen.Count > 0)
                    {
                        var f = Ui.AuswahlFenster(fragen[0].Text, "UntPlan - Prüfung während der Veranstaltung", fragen[0].Knoepfe, 0, null, new System.Runtime.CompilerServices.StrongBox<int?>());
                        f.Show(this);
                        Warten(300);
                        Foto(Path.Combine(ordner, "V59_Veranstaltung_Pruefung_F.png"));
                        f.Close();
                    }
                    va.Close();
                }
            }
            finally
            {
                Ui.AuswahlAntwort = hook;
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
            if (fehler.Count > 0) throw new InvalidOperationException(string.Join("; ", fehler));
        }, -1);
        Schritt("V58_Auswahllisten_ein_Klick", () =>
        {
            // Bedienung mit echter Maus (Eingabe des Systems) in Veranstaltungen und Sondereinsätzen: ein Klick in eine Auswahlzelle
            // öffnet die Liste; ein Klick in das Eingabefeld bei offener Liste (um zu suchen) lässt sie offen; ein Klick in eine
            // andere Zelle bei offener Liste wählt diese Zelle sofort und öffnet dort die Liste – nie ein zweiter Klick nötig
            var sicherung = Dokument.Klonen(AppZustand.D);
            var fehler = new List<string>();
            void Klick(Point bildschirm)
            {
                Cursor.Position = bildschirm;
                Warten(80);
                mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                Warten(350);
            }
            Point Zelle(DataGridView g, DataGridViewRow r, string spalte)
            {
                var rect = g.GetCellDisplayRectangle(g.Columns[spalte]!.Index, r.Index, false);
                return g.PointToScreen(new Point(rect.Left + Math.Min(10, rect.Width / 3), rect.Top + rect.Height / 2));
            }
            void Pruefen(string ort, DataGridView g, DataGridViewRow r, string a, string b)
            {
                Klick(Zelle(g, r, a));
                if (g.CurrentCell?.OwningColumn.Name != a || !g.IsCurrentCellInEditMode || g.EditingControl is not ComboBox cb || !cb.DroppedDown)
                {
                    fehler.Add($"{ort} {a}: ein Klick öffnet die Liste nicht (Zelle {g.CurrentCell?.OwningColumn.Name}, Bearbeitung {g.IsCurrentCellInEditMode})");
                    return;
                }
                // in das Eingabefeld klicken, um zu suchen: die Liste bleibt offen
                Klick(cb.PointToScreen(new Point(Math.Max(4, (cb.Width - SystemInformation.VerticalScrollBarWidth) / 2), cb.Height / 2)));
                if (!cb.DroppedDown || !g.IsCurrentCellInEditMode) fehler.Add($"{ort} {a}: Klick in das Eingabefeld schließt die Liste");
                // bei offener Liste in eine andere Auswahlzelle klicken: sofort dort, mit offener Liste
                if (!cb.DroppedDown) { cb.DroppedDown = true; Warten(150); }
                Klick(Zelle(g, r, b));
                if (g.CurrentCell?.OwningColumn.Name != b || !g.IsCurrentCellInEditMode || g.EditingControl is not ComboBox cb2 || !cb2.DroppedDown)
                    fehler.Add($"{ort} {a} → {b}: Klick in die andere Zelle bei offener Liste nicht angekommen (Zelle {g.CurrentCell?.OwningColumn.Name}, Bearbeitung {g.IsCurrentCellInEditMode})");
                if (g.EditingControl is ComboBox offen) offen.DroppedDown = false;
                Warten(100);
                g.CancelEdit();
                g.EndEdit();
            }
            try
            {
                ModusFuerBild(true);
                var va = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                va.WindowState = FormWindowState.Normal;
                va.Bounds = new Rectangle(60, 40, 988, 416);
                va.Activate();
                va.SelbsttestNeueZeile();
                Warten(300);
                var gv = Ui.Tabellen(va).First();
                var neueZeile = gv.Rows[gv.Rows.Count - 1];
                foreach (var (a, b) in new[] { ("F", "G"), ("K", "KT"), ("L", "R"), ("R", "K"), ("KT", "L"), ("G", "SG") }) Pruefen("Veranstaltungen", gv, neueZeile, a, b);
                // neue Schülergruppe mit Leerzeichen eintippen (Tastatur des Systems)
                Klick(Zelle(gv, neueZeile, "SG"));
                SendKeys.SendWait("Neu AG");
                Warten(200);
                if (gv.EditingControl?.Text != "Neu AG") fehler.Add($"Schülergruppe „Neu AG“ getippt ergibt „{gv.EditingControl?.Text}“");
                if (gv.EditingControl is ComboBox sg) sg.DroppedDown = false;
                Warten(100);
                gv.CancelEdit();
                gv.EndEdit();
                // Strg+Klick in der offenen Liste sammelt mehrere Klassen, die Liste bleibt dabei offen
                Klick(Zelle(gv, neueZeile, "K"));
                if (gv.EditingControl is not ComboBox { DroppedDown: true } sammeln || Steuerelemente.ListenSuche.ListenFenster(sammeln) is not { } feld) fehler.Add("Klassenliste für Strg+Klick nicht offen");
                else
                {
                    var hoehe = sammeln.ItemHeight;
                    keybd_event(0x11, 0, 0, UIntPtr.Zero);
                    try
                    {
                        // Einträge 1 und 2 (Eintrag 0 ist leer)
                        foreach (var n in new[] { 1, 2 }) Klick(new Point(feld.Left + 30, feld.Top + 1 + n * hoehe + hoehe / 2));
                    }
                    finally { keybd_event(0x11, 0, 2, UIntPtr.Zero); }
                    Warten(200);
                    var erwartet = $"{sammeln.Items[1]},{sammeln.Items[2]}";
                    if (sammeln.Text != erwartet) fehler.Add($"Strg+Klick auf zwei Klassen ergibt „{sammeln.Text}“ statt „{erwartet}“");
                    if (!sammeln.DroppedDown) fehler.Add("Strg+Klick schließt die Klassenliste");
                    Foto(Path.Combine(ordner, "V58a_Klassen_mehrfach_F.png"));
                    sammeln.DroppedDown = false;
                    Warten(150);
                    gv.EndEdit();
                    Warten(300);
                    if (!AppZustand.D.Veranstaltungen.Any(v => string.Join(",", v.KlassenIds.Select(i => AppZustand.D.Klassen.First(x => x.Id == i).Kurzname)) == erwartet)) fehler.Add("Strg+Klick: beide Klassen nicht gespeichert");
                }
                // Veranstaltung wie im Alltag erfassen (Klasse tippen, weiter über Kl-Teil zur Lehrkraft, Text): die Klasse bleibt in der Spalte
                // „Klasse“, Kl-Teil bleibt leer und der Unterricht der Klasse entfällt
                {
                    var klasse = AppZustand.D.Klassen.First(x => !x.Ignorieren && x.Kurzname.Length > 1 && x.Kurzname.All(char.IsLetterOrDigit)).Kurzname;
                    var lehrer = AppZustand.D.Lehrer.First(x => !x.Ignorieren && x.Kurzname.Length > 1 && x.Kurzname.All(char.IsLetterOrDigit)).Kurzname;
                    var vorher = AppZustand.D.Veranstaltungen.Select(v => v.Id).ToHashSet();
                    va.SelbsttestNeueZeile();
                    Warten(200);
                    Klick(Zelle(gv, gv.Rows[gv.Rows.Count - 1], "K"));
                    SendKeys.SendWait(klasse);
                    Warten(250);
                    SendKeys.SendWait("{TAB}");
                    Warten(500);
                    if (AppZustand.D.Veranstaltungen.FirstOrDefault(v => !vorher.Contains(v.Id)) is not { } neu) fehler.Add($"Klasse „{klasse}“ getippt: keine Veranstaltung angelegt");
                    else
                    {
                        DataGridViewRow Zeile() => gv.Rows.Cast<DataGridViewRow>().First(r => r.Tag is Veranstaltung x && x.Id == neu.Id);
                        Klick(Zelle(gv, Zeile(), "KT"));
                        Klick(Zelle(gv, Zeile(), "L"));
                        SendKeys.SendWait(lehrer);
                        Warten(250);
                        SendKeys.SendWait("{TAB}");
                        Warten(500);
                        var da = AppZustand.D.Veranstaltungen.First(v => v.Id == neu.Id);
                        string Namen(IEnumerable<int> ids) => string.Join(",", ids.Select(i => AppZustand.D.Klassen.First(x => x.Id == i).Kurzname));
                        log.Add($"INFO  V58 erfasst: Klasse „{Namen(da.KlassenIds)}“, Kl-Teil „{Namen(da.KlassenteilIds)}“, {da.LehrerIds.Count} Lehrkraft");
                        if (Namen(da.KlassenIds) != klasse || da.KlassenteilIds.Count > 0) fehler.Add($"Veranstaltung erfasst: Klasse „{Namen(da.KlassenIds)}“, Kl-Teil „{Namen(da.KlassenteilIds)}“ statt Klasse „{klasse}“");
                        if (da.LehrerIds.Count != 1) fehler.Add($"Veranstaltung erfasst: {da.LehrerIds.Count} Lehrkräfte statt 1");
                    }
                }
                va.Close();
                var stufe = 0;
                var t = new System.Windows.Forms.Timer { Interval = 400 };
                t.Tick += (_, _) =>
                {
                    var f = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Visible && x.Text == "Sondereinsätze");
                    if (f is null) { if (++stufe > 30) t.Stop(); return; }
                    t.Stop();
                    try
                    {
                        f.Activate();
                        Warten(200);
                        var g = Ui.Tabellen(f).First();
                        var zeile = g.Rows.Cast<DataGridViewRow>().LastOrDefault(r => r.Visible && r.Cells["F"] is DataGridViewComboBoxCell { ReadOnly: false } && !r.Cells["R"].ReadOnly);
                        if (zeile is null) fehler.Add("Sondereinsätze: keine bearbeitbare Zeile");
                        else
                            foreach (var (a, b) in new[] { ("F", "R"), ("L", "K"), ("K", "G"), ("G", "L") }) Pruefen("Sondereinsätze", g, zeile, a, b);
                    }
                    catch (Exception ex) { fehler.Add("Sondereinsätze: " + ex.Message); }
                    f.DialogResult = DialogResult.Cancel;
                    f.Close();
                };
                t.Start();
                SondereinsatzDialog.Neu(this, AppZustand.Datum, 1, Array.Empty<int>(), Array.Empty<int>());
                t.Stop();
                t.Dispose();
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
            if (fehler.Count > 0) throw new InvalidOperationException("Auswahllisten brauchen einen zweiten Klick: " + string.Join("; ", fehler));
            log.Add("INFO  V58 Auswahllisten: ein Klick genügt (Öffnen, Suchen im Eingabefeld, Wechsel in eine andere Zelle)");
        }, -1);
        Schritt("V59_Stundenliste_ohne_Streifen", () =>
        {
            // Stundenliste unter dem Plan: nach dem Vergrößern (in kleinen Schritten wie beim Ziehen) und nach waagerechtem Rollen
            // zeigt der Bildschirm genau dasselbe wie nach vollständigem Neuzeichnen (keine stehen gebliebenen senkrechten Striche)
            ModusFuerBild(true);
            try
            {
                var sp = StundenplanFenster.Neu(ElementTyp.Lehrer, null, false);
                sp.WindowState = FormWindowState.Normal;
                sp.Bounds = new Rectangle(60, 40, 420, 520);
                sp.Activate();
                Warten(400);
                var g = Ui.Tabellen(sp).First(t => t.Columns.Contains("LFR"));
                Bitmap Bild()
                {
                    var r = g.RectangleToScreen(g.ClientRectangle);
                    var b = new Bitmap(r.Width, r.Height);
                    using var gr = Graphics.FromImage(b);
                    gr.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    return b;
                }
                int Abweichung(string name)
                {
                    using var vorher = Bild();
                    Foto(Path.Combine(ordner, $"V59_{name}_F.png"));
                    g.Invalidate(true);
                    g.Update();
                    Warten(150);
                    using var nachher = Bild();
                    var n = 0;
                    for (var y = 0; y < vorher.Height; y += 2)
                        for (var x = 0; x < vorher.Width; x++)
                            if (vorher.GetPixel(x, y) != nachher.GetPixel(x, y)) n++;
                    log.Add($"MASS  V59 {name}: {n} abweichende Bildpunkte ({vorher.Width} x {vorher.Height})");
                    return n;
                }
                var summe = 0;
                for (var i = 0; i < 40; i++) { sp.Width += 2 + i % 6; Application.DoEvents(); }
                Warten(200);
                summe += Abweichung("groesser");
                for (var i = 0; i < 30; i++) { sp.Width -= 2 + i % 6; Application.DoEvents(); }
                Warten(200);
                summe += Abweichung("kleiner");
                for (var i = 0; i < 25; i++) { g.HorizontalScrollingOffset += 5; Application.DoEvents(); }
                Warten(200);
                summe += Abweichung("gerollt");
                Pruefen(summe == 0, $"Stundenliste: {summe} Bildpunkte bleiben nach Vergrößern bzw. Rollen stehen.");
            }
            finally { AlleSchliessen(); }
        }, -1);
        Schritt("V53_Schriftprobe", () =>
        {
            // Abstimmung der Menübandschrift auf das Vorbild (Bild 308): dieselben Beschriftungen mit GDI (TextRenderer) und GDI+
            // (DrawString in verschiedenen Darstellungsarten) auf der Menübandfarbe; Breite der Tinte und Lage bei mittiger Ausrichtung
            var worte = new[] { "Kalender", "Absenzen", "Ausgabe", "Planungsdialog", "Vormerkungen", "Pausenaufsichten", "Veranstaltungen", "Vertretungsformate", "Stundenpläne" };
            var arten = new[] { "GDI", "GDI+ ClearTypeGridFit", "GDI+ ClearTypeGridFit typografisch", "GDI 8,75", "GDI+ 8,75", "GDI+ 11,5 px", "GDI+ 8,75 typografisch" };
            using var schrift = new Font("Segoe UI", 9f);
            using var schrift875 = new Font("Segoe UI", 8.75f);
            using var schrift115 = new Font("Segoe UI", 11.5f, GraphicsUnit.Pixel);
            const int zeile = 24, spalte = 150;
            // so viele Wörter je Zeile, wie auf den Bildschirm passen (der Build-Runner hat einen kleineren Bildschirm als 1920 Pixel)
            var proZeile = Math.Clamp((Screen.PrimaryScreen!.WorkingArea.Width - 100) / spalte, 1, worte.Length);
            var bloecke = (worte.Length + proZeile - 1) / proZeile;
            Rectangle Zelle(int a, int w) => new(10 + w % proZeile * spalte, 10 + (a * bloecke + w / proZeile) * zeile, spalte - 10, zeile);
            using var probe = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(60, 60),
                Size = new Size(spalte * proZeile + 20, zeile * arten.Length * bloecke + 20), BackColor = Ui.Menueband, ShowInTaskbar = false, TopMost = true };
            probe.Paint += (_, e) =>
            {
                var g = e.Graphics;
                for (var a = 0; a < arten.Length; a++)
                    for (var w = 0; w < worte.Length; w++)
                    {
                        var r = Zelle(a, w);
                        if (a == 0 || a == 3) { TextRenderer.DrawText(g, worte[w], a == 0 ? schrift : schrift875, r, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix); continue; }
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                        using var sf = new StringFormat(a is 2 or 6 ? StringFormat.GenericTypographic : StringFormat.GenericDefault) { Alignment = StringAlignment.Center };
                        g.DrawString(worte[w], a switch { 4 or 6 => schrift875, 5 => schrift115, _ => schrift }, Brushes.Black, r, sf);
                    }
            };
            probe.Show(this);
            Warten(700);
            probe.Refresh();
            Warten(300);
            var bereich = probe.RectangleToScreen(probe.ClientRectangle);
            using var bmp = new Bitmap(bereich.Width, bereich.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(bereich.Location, Point.Empty, bereich.Size);
            bmp.Save(Path.Combine(ordner, "V53_Schriftprobe_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            using var mg = probe.CreateGraphics();
            for (var a = 0; a < arten.Length; a++)
            {
                var teile = new List<string>();
                for (var w = 0; w < worte.Length; w++)
                {
                    var z = Zelle(a, w);
                    var x0 = z.X;
                    int? l = null, rr = null;
                    for (var x = x0; x < Math.Min(z.Right, bmp.Width); x++)
                        for (var y = z.Y; y < Math.Min(z.Bottom, bmp.Height); y++)
                        {
                            var c = bmp.GetPixel(x, y);
                            if ((c.R + c.G + c.B) / 3 < 110) { l ??= x; rr = x; break; }
                        }
                    var mitte = x0 + (spalte - 10) / 2.0;
                    var gemessen = a is 0 or 3 ? TextRenderer.MeasureText(mg, worte[w], a == 0 ? schrift : schrift875, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width
                        : mg.MeasureString(worte[w], a switch { 4 or 6 => schrift875, 5 => schrift115, _ => schrift }, PointF.Empty, a is 2 or 6 ? StringFormat.GenericTypographic : StringFormat.GenericDefault).Width;
                    teile.Add(l is int li && rr is int ri ? $"{worte[w]} {ri - li + 1} ({(li + ri) / 2.0 - mitte:+0.0;-0.0}, m {gemessen:0.0})" : $"{worte[w]} -");
                }
                log.Add($"MASS  V53 {arten[a]}: {string.Join(" | ", teile)}");
            }
            probe.Close();
        }, -1);
        Schritt("V54_Drehfeld", () =>
        {
            // eigenes Zahlenfeld wie im Vorbild: Maße je Stil, Begrenzung, Pfeiltasten, Mausrad, Knöpfe, Eingabe und Ereignisse
            using var f = new Form { Text = "Drehfeld", StartPosition = FormStartPosition.Manual, Location = new Point(300, 300), ClientSize = new Size(320, 120), BackColor = Ui.Kopf, Font = Ui.DialogSchrift };
            var a = new Steuerelemente.Drehfeld(Steuerelemente.DrehfeldStil.Abgesetzt) { Location = new Point(10, 10), Minimum = 0, Maximum = 500 };
            var b = new Steuerelemente.Drehfeld(Steuerelemente.DrehfeldStil.Eingebettet) { Location = new Point(10, 40), Minimum = 1, Maximum = 9, Value = 1 };
            var c = new Steuerelemente.Drehfeld(Steuerelemente.DrehfeldStil.Frei) { Location = new Point(10, 70), Minimum = 1, Maximum = 53, Value = 35 };
            f.Controls.AddRange(new Control[] { a, b, c });
            var aenderungen = 0;
            b.ValueChanged += (_, _) => aenderungen++;
            f.Show(this);
            Warten(400);
            Pruefen(a.Height == 18 && a.Width == 89 && a.KnopfFlaeche.Size == new Size(17, 18), $"Drehfeld „Abgesetzt“ {a.Size}, Knopf {a.KnopfFlaeche} statt 89 × 18 / 17 × 18.");
            Pruefen(b.Height == 20 && b.Width == 64 && b.KnopfFlaeche.Size == new Size(16, 18), $"Drehfeld „Eingebettet“ {b.Size}, Knopf {b.KnopfFlaeche} statt 64 × 20 / 16 × 18.");
            Pruefen(c.Height == 23 && c.KnopfFlaeche.Size == new Size(17, 23), $"Drehfeld „Frei“ {c.Size}, Knopf {c.KnopfFlaeche} statt 17 × 23.");
            // Begrenzung und Knöpfe
            b.Value = 50;
            Pruefen(b.Value == 9 && b.Text == "9", $"Maximum nicht eingehalten: {b.Value} / „{b.Text}“.");
            b.UpButton();
            Pruefen(b.Value == 9, "Hoch über das Maximum hinaus.");
            b.DownButton(); b.DownButton();
            Pruefen(b.Value == 7, $"Runter: {b.Value} statt 7.");
            // Tastatur: Pfeil hoch/runter, Bild auf, Ziffern, Buchstaben abgewiesen, Enter übernimmt
            b.Eingabe.Focus();
            Warten(100);
            SendKeys.SendWait("{UP}");
            Warten(100);
            Pruefen(b.Value == 8, $"Pfeil hoch: {b.Value} statt 8.");
            SendKeys.SendWait("{DOWN}{DOWN}{DOWN}");
            Warten(100);
            Pruefen(b.Value == 5, $"Pfeil runter: {b.Value} statt 5.");
            b.Eingabe.SelectAll();
            SendKeys.SendWait("x3{ENTER}");
            Warten(150);
            Pruefen(b.Value == 3 && b.Text == "3", $"Eingabe „x3“ + Enter: {b.Value} / „{b.Text}“ statt 3.");
            b.Eingabe.SelectAll();
            SendKeys.SendWait("77");
            a.Eingabe.Focus();
            Warten(150);
            Pruefen(b.Value == 9 && b.Text == "9", $"Eingabe 77 beim Verlassen nicht auf 9 begrenzt: {b.Value} / „{b.Text}“.");
            // Mausrad (eine Raste hoch) und Klick auf den unteren Knopf
            b.Eingabe.Focus();
            b.Value = 4;
            R3BPostMessage(b.Eingabe.Handle, 0x020A, (IntPtr)(120 << 16), (IntPtr)(((b.PointToScreen(Point.Empty).Y + 5) << 16) | (b.PointToScreen(Point.Empty).X + 5)));
            Warten(200);
            Pruefen(b.Value == 5, $"Mausrad: {b.Value} statt 5.");
            var k = b.KnopfFlaeche;
            var lp = (IntPtr)(((k.Bottom - 4) << 16) | (k.X + k.Width / 2));
            R3BPostMessage(b.Handle, 0x201, (IntPtr)1, lp);
            R3BPostMessage(b.Handle, 0x202, IntPtr.Zero, lp);
            Warten(200);
            Pruefen(b.Value == 4, $"Klick auf den unteren Knopf: {b.Value} statt 4.");
            Pruefen(aenderungen >= 8, $"ValueChanged nur {aenderungen}-mal ausgelöst.");
            // leerer Text (Vtr-Nr. ohne gewählte Vertretung) bleibt leer, bis eine Zahl eingegeben wird
            a.Text = "";
            Pruefen(a.Text == "" && a.Value == 0, "Leeres Feld nicht leer.");
            Warten(200);
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(Path.Combine(ordner, "V54_Drehfeld_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            log.Add($"MASS  V54 Drehfeld: Abgesetzt {a.Size} Knopf {a.KnopfFlaeche}, Eingebettet {b.Size} Knopf {b.KnopfFlaeche}, Frei {c.Size} Knopf {c.KnopfFlaeche}");
            f.Close();
            // eingebaut: Vtr-Nr. (Vertretungen) und Kalenderwoche (Kalender) wie im Vorbild
            ModusFuerBild(true);
            var vt = FensterOeffnen("vertr")!;
            var kal = FensterOeffnen("kal")!;
            Warten(400);
            var nr = R3cAlle(vt).OfType<Steuerelemente.Drehfeld>().FirstOrDefault();
            var kw = R3cAlle(kal).OfType<Steuerelemente.Drehfeld>().FirstOrDefault();
            Pruefen(nr is { Height: 18, Width: 89 }, $"Vtr-Nr.: {nr?.Size} statt 89 × 18.");
            Pruefen(kw is { Height: 23 }, $"Kalenderwoche: {kw?.Size} statt 23 hoch.");
        }, -1);
        Schritt("V55_Absenzen_Zeitraum", () =>
        {
            // Absenzen im Zeitraummodus „Von-Bis“ wie im Vorbild (Bild 308): zwei Datumsfelder mit Wochentag und Pfeilen, dazwischen das
            // Schloss, rechts „329 Tage“; das Schloss friert den Tages-Abstand ein, „Tag“ zeigt wieder nur ein Datum
            ModusFuerBild(true);
            var abw = (AbwesenheitenFenster)FensterOeffnen("abw")!;
            abw.WindowState = FormWindowState.Normal;
            abw.Bounds = new Rectangle(0, 308, 500, 400);
            var z = abw.SelbsttestZeitraum;
            var schlossVorher = z.Schloss?.Checked ?? false;
            var artVorher = z.Art;
            var datumVorher = AppZustand.Datum;
            try
            {
                z.SelbsttestSetzen(Steuerelemente.Zeitraumart.VonBis, new DateTime(2021, 8, 30), new DateTime(2022, 7, 24));
                Warten(300);
                Pruefen(abw.SelbsttestTage == "329 Tage", $"Anzahl der Tage „{abw.SelbsttestTage}“ statt „329 Tage“.");
                Pruefen(z.Schloss is { Visible: true }, "Schloss im Zeitraummodus „Von-Bis“ nicht sichtbar.");
                Pruefen(abw.SelbsttestZeitraum.Art == Steuerelemente.Zeitraumart.VonBis, "Zeitraumart nicht „Von-Bis“.");
                Foto(Path.Combine(ordner, "V55_Absenzen_Zeitraum_F.png"));
                // Schloss: Abstand bleibt beim Verschieben des Von-Datums
                z.SelbsttestSetzen(Steuerelemente.Zeitraumart.VonBis, new DateTime(2021, 9, 6), new DateTime(2021, 9, 10));
                z.Schloss!.Checked = true;
                Pruefen(z.Gesperrt, "Schloss sperrt den Tages-Abstand nicht.");
                z.DatumSetzen(new DateTime(2021, 9, 13));
                Warten(200);
                Pruefen(abw.SelbsttestTage == "5 Tage", $"Gesperrter Abstand: „{abw.SelbsttestTage}“ statt „5 Tage“.");
                z.Schloss.Checked = false;
                // zurück auf einen Tag: Schloss und Bis-Datum ausgeblendet
                z.SelbsttestSetzen(Steuerelemente.Zeitraumart.Tag, new DateTime(2021, 8, 30), new DateTime(2021, 8, 30));
                Warten(200);
                Pruefen(abw.SelbsttestTage == "1 Tag" && !z.Schloss.Visible, $"Tagesmodus: „{abw.SelbsttestTage}“, Schloss sichtbar {z.Schloss.Visible}.");
            }
            finally
            {
                if (z.Schloss is { } s) s.Checked = schlossVorher;
                z.ArtSetzen(artVorher, false);
                AppZustand.DatumSetzen(datumVorher);
            }
        }, -1);
        Schritt("V45_Krypton_Muster", () =>
        {
            // Entscheidungsgrundlage Bibliothek oder Eigenbau: Menüband und Tabelle als Krypton-Steuerelemente neben dem Vorbild.
            // Krypton darf dabei die eigene Darstellung der Menüs und Leisten nicht ersetzen.
            var vorher = ToolStripManager.Renderer;
            var band = Steuerelemente.KryptonPruefung.MenuebandMuster();
            var tabelle = Steuerelemente.KryptonPruefung.TabellenMuster();
            band.TopMost = tabelle.TopMost = true;
            band.Show(this);
            tabelle.Show(this);
            Warten(800);
            band.Refresh();
            tabelle.Refresh();
            foreach (var (form, name) in new[] { (band, "V45_Krypton_Menueband_F.png"), (tabelle, "V45_Krypton_Tabelle_F.png") })
            {
                var r = form.RectangleToScreen(form.ClientRectangle);
                using var bmp = new Bitmap(r.Width, r.Height);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, name), System.Drawing.Imaging.ImageFormat.Png);
            }
            var rib = band.Controls.OfType<Krypton.Ribbon.KryptonRibbon>().First();
            log.Add($"MASS  V45_Krypton: Menüband {rib.Height} Pixel hoch (eigenes {_ribbon.Height})");
            band.Close();
            tabelle.Close();
            if (!ReferenceEquals(ToolStripManager.Renderer, vorher)) throw new InvalidOperationException("Krypton hat den globalen ToolStrip-Zeichner ersetzt.");
        }, -1);
        Schritt("V6_Gesamt", () =>
        {
            // Gesamtfenster wie auf dem Original-Bildschirmfoto: Absenzen oben, Vertretungen darunter, Vertretungsvorschlag rechts
            // (offene Vertretung einer Unterrichtsstunde, Eingabeassistent ausgeblendet wie im Original)
            // Hauptfenster maximiert wie auf dem Original-Bildschirmfoto (danach wieder wie vorher)
            var vorherZustand = WindowState;
            WindowState = FormWindowState.Maximized;
            Warten(400);
            AppZustand.VertretungWaehlen(AppZustand.D.Vertretungen.FirstOrDefault(v => v.Datum == AppZustand.Datum && v.Offen && v.Art == VertretungsArt.Vertretung) ?? OffeneVertretung());
            if (_assistent.Visible) { _assistent.Visible = false; _assistentSplitter.Visible = false; }
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            var rechts = Math.Max(300, mdi.Width - 450);
            Form Lage(Form f, Rectangle r) { f.WindowState = FormWindowState.Normal; f.Bounds = r; return f; }
            Lage(FensterOeffnen("abw")!, new Rectangle(33, 21, rechts - 33, Math.Min(225, mdi.Height / 3)));
            var vorschlag = Lage(FensterOeffnen("vorschlag")!, new Rectangle(rechts, 20, 450, Math.Min(770, mdi.Height - 20)));
            var vertr = Lage(FensterOeffnen("vertr")!, new Rectangle(0, Math.Min(250, mdi.Height / 3 + 25), rechts, Math.Max(200, mdi.Height - Math.Min(250, mdi.Height / 3 + 25) - 25)));
            vertr.Activate();
            vorschlag.Activate();
            // erst nach dem Aktivieren wählen: die Vertretungsliste wählt beim Aktivieren ihre aktuelle Zeile
            if (AppZustand.D.Vertretungen.FirstOrDefault(v => v.Datum == AppZustand.Datum && v.Offen && v.Art == VertretungsArt.Vertretung) is { } offen)
                AppZustand.VertretungWaehlen(offen);
            Warten(600);
            // die Vertretungsliste wählt nach dem Aufbau ggf. ihre erste Zeile: Unterrichtsvertretung erneut wählen
            if (AppZustand.D.Vertretungen.FirstOrDefault(v => v.Datum == AppZustand.Datum && v.Offen && v.Art == VertretungsArt.Vertretung) is { } offen2)
            {
                AppZustand.VertretungWaehlen(offen2);
                Warten(400);
            }
            var b = Screen.PrimaryScreen?.Bounds ?? Bounds;
            log.Add($"MASS  V6_Gesamt: Bildschirm {b.Width}×{b.Height}, MDI {mdi.Width}×{mdi.Height}, Kopf {_schnell.Height}, Menüband {_ribbon.Height}, Statusleiste {_status.Height}");
            Foto(Path.Combine(ordner, "V6_Gesamt_F.png"));
            WindowState = vorherZustand;
        }, -1);
        // V12/V13: sichere und schnelle Absenzeingabe (Direktsuche, Prüfung mit roter Markierung, Überschneidungen, Esc, Entf, Strg+Z)
        // sowie mehrere Elemente aus dem Element-Rollup auf einmal absent setzen und Grund bzw. Text für alle eintragen
        void AbsenzFoto(string name, Form f, bool ganzerBildschirm = false)
        {
            Warten(500);
            f.Refresh();
            if (ganzerBildschirm) { Foto(Path.Combine(ordner, name + "_F.png")); return; }
            var r = f.IsMdiChild ? f.Parent!.RectangleToScreen(f.Bounds) : f.RectangleToScreen(f.ClientRectangle);
            r = new Rectangle(r.Location, new Size(Math.Min(r.Width, 1000), Math.Min(r.Height, 420)));
            using var bmp = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            bmp.Save(Path.Combine(ordner, name + "_F.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        void Pruefen(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); }
        Schritt("V12_Absenzeingabe_sicher", () =>
        {
            var sicherung = Dokument.Klonen(AppZustand.D);
            var auswahlFragen = new List<string>();
            var antwort = 0;
            Ui.AuswahlAntwort = (text, knoepfe) => { auswahlFragen.Add(text + " [" + string.Join("|", knoepfe) + "]"); return antwort; };
            try
            {
                var datum = AppZustand.Datum;
                var dd = AppZustand.D;
                var f = Max(FensterOeffnen("abw")!) as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
                f.SelbsttestReiter(0);
                Warten(400);
                // Lehrkraft ohne Absenz an diesem Tag; kürzester eindeutiger Anfang des Kurznamens, klein geschrieben (Direktsuche)
                var lehrer = dd.Lehrer.Where(l => l.Id != krank.Id && !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id))
                    .OrderBy(l => l.Kurzname.Length).First();
                var anfang = Enumerable.Range(1, lehrer.Kurzname.Length).Select(n => lehrer.Kurzname[..n])
                    .FirstOrDefault(p => dd.Lehrer.Where(x => x.Kurzname.StartsWith(p, StringComparison.CurrentCultureIgnoreCase)).Select(x => x.Id).SequenceEqual(new[] { lehrer.Id }) &&
                                         !Stammdaten.Sortiert(dd, ElementTyp.Lehrer).TakeWhile(x => x.Id != lehrer.Id).Any(x => x.Kurzname.Contains(p, StringComparison.CurrentCultureIgnoreCase)))
                    ?? lehrer.Kurzname;
                List<Abwesenheit> Absenzen() => AppZustand.D.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == lehrer.Id).ToList();
                Pruefen(f.SelbsttestTippen("E", anfang.ToLowerInvariant()), $"Direktsuche „{anfang.ToLowerInvariant()}“ nicht übernommen");
                Warten(300);
                // erst beim Verlassen der Zeile verarbeitet
                Pruefen(f.SelbsttestEntwurfOffen && Absenzen().Count == 0, "Absenz schon vor dem Verlassen der Zeile angelegt");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                var abs = Absenzen();
                Pruefen(abs.Count == 1 && abs[0].Von == datum && abs[0].Bis == datum && abs[0].StundeVon == 1 && abs[0].StundeBis >= dd.Zeitraster.StundenProTag,
                    $"Absenz nach Direktsuche: {string.Join("; ", abs.Select(a => $"{a.Von:dd.MM.} {a.StundeVon}-{a.StundeBis}"))}");
                var id = abs[0].Id;
                log.Add($"INFO  V12: „{anfang.ToLowerInvariant()}“ eingetippt: {lehrer.Kurzname} am {datum:dd.MM.} ganztägig absent (Nr. {id})");
                // ungültige Stunde: abgelehnt, rot markiert, nichts gespeichert
                var zaehler = Ui.EingabeHinweisZaehler;
                Pruefen(!f.SelbsttestTippen("SV", "99", id), "Stunde 99 wurde angenommen");
                Pruefen(f.SelbsttestRot && f.SelbsttestFehlertext.Length > 0 && Ui.EingabeHinweisZaehler > zaehler, "ungültige Stunde nicht rot markiert bzw. ohne Hinweis");
                log.Add($"INFO  V12: ab St. 99 abgelehnt: {f.SelbsttestFehlertext}");
                AbsenzFoto("V12_Absenz_Fehler", f);
                f.SelbsttestTaste(Keys.Escape);
                Warten(200);
                Pruefen(!f.SelbsttestRot && Absenzen().Single().StundeVon == 1, "Esc hat die ungültige Eingabe nicht verworfen");
                // ab 4. Stunde gültig, bis 2. Stunde am selben Tag ungültig; Bis vor Von ungültig; Datum außerhalb des Schuljahres ungültig
                Pruefen(f.SelbsttestTippen("SV", "4", id), "ab St. 4 abgelehnt");
                Warten(300);
                Pruefen(Absenzen().Single().StundeVon == 1, "ab St. 4 schon vor dem Verlassen der Zeile gespeichert");
                f.SelbsttestZeileVerlassen();
                Warten(400);
                Pruefen(Absenzen().Single().StundeVon == 4, "ab St. 4 nach dem Verlassen der Zeile nicht gespeichert");
                Pruefen(!f.SelbsttestTippen("SB", "2", id), "bis St. 2 vor ab St. 4 angenommen");
                log.Add($"INFO  V12: bis St. 2 abgelehnt: {f.SelbsttestFehlertext}");
                f.SelbsttestTaste(Keys.Escape);
                Pruefen(!f.SelbsttestTippen("B", $"{datum.AddDays(-1):dd.MM.}", id), "Bis vor Von angenommen");
                log.Add($"INFO  V12: Bis vor Von abgelehnt: {f.SelbsttestFehlertext}");
                f.SelbsttestTaste(Keys.Escape);
                var ausserhalb = dd.Einstellungen.SchuljahrBis.AddDays(3);
                Pruefen(!f.SelbsttestTippen("B", $"{ausserhalb:dd.MM.yyyy}", id), "Bis außerhalb des Schuljahres angenommen");
                f.SelbsttestTaste(Keys.Escape);
                Warten(200);
                var nachFehlern = Absenzen().Single();
                Pruefen(nachFehlern.Bis == datum && nachFehlern.StundeVon == 4, "abgelehnte Eingaben haben die Absenz verändert");
                // zweite Absenz derselben Lehrkraft (ganzer Tag) überschneidet die vorhandene: Zusammenfassen statt Doppelung
                antwort = 0;
                Pruefen(f.SelbsttestTippen("E", lehrer.Kurzname), "Lehrkraft in der Eingabezeile abgelehnt");
                Warten(300);
                Pruefen(auswahlFragen.Count == 0, "Rückfrage zur Überschneidung schon vor dem Verlassen der Zeile");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                abs = Absenzen();
                Pruefen(auswahlFragen.Count == 1 && auswahlFragen[0].Contains("Zusammenfassen"), "keine Frage zur Überschneidung: " + string.Join(" / ", auswahlFragen));
                Pruefen(abs.Count == 1 && abs[0].StundeVon == 1, $"Überschneidung nicht zusammengefasst: {abs.Count} Absenzen, ab St. {abs.FirstOrDefault()?.StundeVon}");
                id = abs[0].Id;
                // nochmals derselbe Tag: liegt ganz in der vorhandenen Absenz, keine zweite Absenz
                Pruefen(f.SelbsttestTippen("E", lehrer.Kurzname), "Lehrkraft in der Eingabezeile abgelehnt (2)");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                Pruefen(auswahlFragen.Count == 2 && auswahlFragen[1].Contains("bereits abwesend") && Absenzen().Count == 1, "doppelte Absenz angelegt bzw. ohne Hinweis");
                log.Add($"INFO  V12: Überschneidung zusammengefasst, Doppelung verhindert ({auswahlFragen.Count} Rückfragen)");
                // bis St. eingeben (Enter springt in derselben Zeile weiter): noch nicht verarbeitet; Esc verwirft die Eingaben der Zeile
                var bisSt = Math.Max(1, dd.Zeitraster.StundenProTag - 1);
                Pruefen(f.SelbsttestTippen("SB", bisSt.ToString(), id), "bis St. abgelehnt");
                Warten(400);
                Pruefen(f.SelbsttestEntwurfOffen && Absenzen().Single().StundeBis >= dd.Zeitraster.StundenProTag, "bis St. schon vor dem Verlassen der Zeile gespeichert");
                f.SelbsttestTaste(Keys.Escape);
                Warten(400);
                Pruefen(!f.SelbsttestEntwurfOffen && Absenzen().Single().StundeBis >= dd.Zeitraster.StundenProTag, "Esc hat die Eingabe der Zeile nicht verworfen");
                // Entf auf dem Element löscht nach einer Rückfrage, Strg+Z stellt wieder her
                var fragenVorher = fragen.Count;
                f.SelbsttestWaehlen("E", id);
                f.SelbsttestTaste(Keys.Delete);
                Warten(400);
                Pruefen(fragen.Count == fragenVorher + 1 && Absenzen().Count == 0, "Entf ohne genau eine Rückfrage bzw. nicht gelöscht");
                Ui.Rueckgaengig();
                Warten(400);
                Pruefen(Absenzen().Count == 1, "Strg+Z hat die gelöschte Absenz nicht wiederhergestellt");
                log.Add($"INFO  V12: Esc nimmt Zeile zurück, Entf fragt einmal, Strg+Z stellt wieder her");
            }
            finally
            {
                Ui.AuswahlAntwort = null;
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("V12b_Absenzeingabe_bleibt_unten", () =>
        {
            var sicherung = Dokument.Klonen(AppZustand.D);
            Ui.AuswahlAntwort = (_, _) => 0;
            try
            {
                var dd = AppZustand.D;
                var f = Max(FensterOeffnen("abw")!) as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
                f.SelbsttestReiter(0);
                Warten(400);
                // zwei Lehrkräfte ohne Absenz, alphabetisch weit vorn: erst die spätere (B), dann die frühere (A) eingeben
                var vergleich = StringComparer.Create(Format.De, true);
                var frei = dd.Lehrer.Where(l => !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id))
                    .OrderBy(l => l.Kurzname, vergleich).Take(2).ToList();
                Pruefen(frei.Count == 2, "keine zwei Lehrkräfte ohne Absenz");
                var (lA, lB) = (frei[0], frei[1]);
                int IdVon(Lehrer l) => AppZustand.D.Abwesenheiten.Single(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id).Id;
                Pruefen(f.SelbsttestTippen("E", lB.Kurzname), $"{lB.Kurzname} in der Eingabezeile abgelehnt");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                Pruefen(f.SelbsttestTippen("E", lA.Kurzname), $"{lA.Kurzname} in der Eingabezeile abgelehnt");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                var (idA, idB) = (IdVon(lA), IdVon(lB));
                string Liste() => string.Join(", ", f.SelbsttestReihenfolge().Select(x => $"{x.Id} {x.Name}"));
                bool Unten() => f.SelbsttestReihenfolge().Select(x => x.Id).TakeLast(2).SequenceEqual(new[] { idB, idA });
                Pruefen(Unten(), $"neue Absenzen nicht unten in Eingabereihenfolge: {Liste()}");
                // zur ersten neuen Zeile zurück und Text nachtragen: beide bleiben unten, die Zeile bleibt aktuell
                Pruefen(f.SelbsttestTippen("T", "Nachtrag", idB), "Text abgelehnt");
                f.SelbsttestZeileVerlassen();
                Warten(500);
                Pruefen(AppZustand.D.Abwesenheiten.Any(a => a.Id == idB && a.Text == "Nachtrag"), "Text nicht gespeichert");
                Pruefen(Unten(), $"nach dem Nachtragen einsortiert: {Liste()}");
                // bis St. nachtragen (Enter springt in derselben Zeile weiter – nach dem Text, der letzten Spalte, ginge es in die
                // nächste Zeile): die Zeile bleibt aktuell und unten, die Eingabe ist noch nicht verarbeitet
                var bisSt = Math.Max(1, dd.Zeitraster.StundenProTag - 1);
                Pruefen(f.SelbsttestTippen("SB", bisSt.ToString(), idB), "bis St. abgelehnt");
                Warten(500);
                Pruefen(f.SelbsttestEntwurfOffen && AppZustand.D.Abwesenheiten.Any(a => a.Id == idB && a.StundeBis != bisSt), "bis St. schon vor dem Verlassen der Zeile gespeichert");
                Pruefen(Unten(), $"nach dem Nachtragen von bis St. einsortiert: {Liste()}");
                Pruefen(f.SelbsttestAktuelleId == idB, $"aktuelle Zeile gesprungen: {f.SelbsttestAktuelleId} statt {idB}");
                AbsenzFoto("V12b_Absenzen_unten", f);
                // Fenster verliert den Fokus: Eingabe verarbeitet und einsortiert, die gewählte Absenz bleibt aktuell
                f.SelbsttestFokusVerloren();
                Warten(500);
                Pruefen(AppZustand.D.Abwesenheiten.Any(a => a.Id == idB && a.StundeBis == bisSt), "bis St. beim Fensterwechsel nicht gespeichert");
                var namen = f.SelbsttestReihenfolge().Select(x => x.Name).ToList();
                Pruefen(namen.SequenceEqual(namen.OrderBy(x => x, vergleich)), $"nach dem Fensterwechsel nicht einsortiert: {Liste()}");
                Pruefen(f.SelbsttestAktuelleId == idB, $"aktuelle Zeile nach dem Einsortieren: {f.SelbsttestAktuelleId}");
                log.Add($"INFO  V12b: {lB.Kurzname}, {lA.Kurzname} bleiben unten bis zum Fensterwechsel, dann einsortiert");
            }
            finally
            {
                Ui.AuswahlAntwort = null;
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("V12c_Absenz_erst_beim_Verlassen", () =>
        {
            // Absenz einzelner Stunden: nach dem Lehrer-Kürzel bleiben ab St./bis St. ein Entwurf – verarbeitet (Absenz gespeichert,
            // Vertretungen erzeugt) wird erst beim Verlassen der Zeile bzw. beim Wechsel in ein anderes Fenster, und zwar nur für die
            // eingegebenen Stunden (keine vorübergehenden Vertretungen für den ganzen Tag)
            var sicherung = Dokument.Klonen(AppZustand.D);
            var datumVorher = AppZustand.Datum;
            Ui.AuswahlAntwort = (_, _) => 0;
            try
            {
                var dd = AppZustand.D;
                // Unterrichtstag mit mindestens zwei Lehrkräften ohne Absenzen und Vertretungen, die an drei verschiedenen Stunden unterrichten
                List<Lehrer> Kandidaten(DateOnly t)
                {
                    var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, t);
                    return dd.Lehrer.Where(l => !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id) &&
                                                !dd.Vertretungen.Any(v => v.Datum == t && v.LehrerId == l.Id) &&
                                                tp.Regel.Where(r => r.LehrerId == l.Id).Select(r => r.Stunde).Distinct().Count() >= 3)
                        .Take(2).ToList();
                }
                var tag = Enumerable.Range(0, 21).Select(i => datumVorher.AddDays(i)).FirstOrDefault(t => Kandidaten(t).Count == 2);
                Pruefen(tag != default, "kein Unterrichtstag mit zwei geeigneten Lehrkräften gefunden");
                AppZustand.DatumSetzen(tag);
                var kandidaten = Kandidaten(tag);
                var plan = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
                var f = Max(FensterOeffnen("abw")!) as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
                f.SelbsttestReiter(0);
                Warten(400);
                List<Abwesenheit> Absenzen(Lehrer l) => AppZustand.D.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id).ToList();
                List<Vertretung> Zeilen(Lehrer l) => AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.LehrerId == l.Id && v.Art != VertretungsArt.Pausenaufsicht).ToList();
                // Kürzel, ab St. und bis St. eintippen (die zweite Unterrichtsstunde der Lehrkraft); bis dahin nichts verarbeitet
                (int Von, int Bis, int Soll) Eintippen(Lehrer l, string variante)
                {
                    var stunden = plan.Regel.Where(r => r.LehrerId == l.Id).Select(r => r.Stunde).Distinct().OrderBy(x => x).ToList();
                    var (sv, sb) = (stunden[1], stunden[1]);
                    var soll = plan.Regel.Count(r => r.LehrerId == l.Id && r.Stunde >= sv && r.Stunde <= sb);
                    Pruefen(f.SelbsttestTippen("E", l.Kurzname), $"{variante}: {l.Kurzname} in der Eingabezeile abgelehnt");
                    Warten(300);
                    Pruefen(f.SelbsttestEntwurfOffen && Absenzen(l).Count == 0 && Zeilen(l).Count == 0,
                        $"{variante}: nach dem Kürzel schon verarbeitet ({Absenzen(l).Count} Absenzen, {Zeilen(l).Count} Vertretungszeilen)");
                    Pruefen(f.SelbsttestTippen("SV", sv.ToString()), $"{variante}: ab St. {sv} abgelehnt");
                    Pruefen(f.SelbsttestTippen("SB", sb.ToString()), $"{variante}: bis St. {sb} abgelehnt");
                    Warten(300);
                    Pruefen(f.SelbsttestEntwurfOffen && Absenzen(l).Count == 0 && Zeilen(l).Count == 0,
                        $"{variante}: nach ab St./bis St. schon verarbeitet ({Absenzen(l).Count} Absenzen, {Zeilen(l).Count} Vertretungszeilen)");
                    return (sv, sb, soll);
                }
                void Verarbeitet(Lehrer l, (int Von, int Bis, int Soll) e, string variante)
                {
                    var abs = Absenzen(l);
                    Pruefen(abs.Count == 1 && abs[0].Von == tag && abs[0].Bis == tag && abs[0].StundeVon == e.Von && abs[0].StundeBis == e.Bis,
                        $"{variante}: Absenzen {string.Join("; ", abs.Select(a => $"{a.Von:dd.MM.} {a.StundeVon}-{a.StundeBis}"))} statt {tag:dd.MM.} {e.Von}-{e.Bis}");
                    var zeilen = Zeilen(l);
                    Pruefen(zeilen.Count == e.Soll && zeilen.All(v => v.Stunde >= e.Von && v.Stunde <= e.Bis),
                        $"{variante}: Vertretungszeilen in den Stunden {string.Join(", ", zeilen.Select(v => v.Stunde))} statt {e.Soll} in {e.Von}.–{e.Bis}. Std.");
                    log.Add($"INFO  V12c: {variante}: {l.Kurzname} am {tag:dd.MM.} {e.Von}.–{e.Bis}. Std. absent, {zeilen.Count} Vertretungszeile(n)");
                }
                // 1. Zeile verlassen
                var (l1, l2) = (kandidaten[0], kandidaten[1]);
                var e1 = Eintippen(l1, "Zeile verlassen");
                AbsenzFoto("V12c_Absenz_Entwurf", f);
                f.SelbsttestZeileVerlassen();
                Warten(500);
                Pruefen(!f.SelbsttestEntwurfOffen, "Zeile verlassen: Entwurf noch offen");
                Verarbeitet(l1, e1, "Zeile verlassen");
                // 2. Wechsel in ein anderes Fenster (Vertretungen), ohne die Zeile zu verlassen
                var e2 = Eintippen(l2, "Fensterwechsel");
                var vertr = FensterOeffnen("vertr") ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
                vertr.Activate();
                Warten(500);
                Pruefen(!f.SelbsttestEntwurfOffen, "Fensterwechsel: Entwurf noch offen");
                Verarbeitet(l2, e2, "Fensterwechsel");
            }
            finally
            {
                Ui.AuswahlAntwort = null;
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
                AppZustand.DatumSetzen(datumVorher);
            }
        }, -1);
        Schritt("V13_Absenzen_mehrere_Elemente", () =>
        {
            var sicherung = Dokument.Klonen(AppZustand.D);
            try
            {
                var datum = AppZustand.Datum;
                var dd = AppZustand.D;
                var f = FensterOeffnen("abw") as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
                f.WindowState = FormWindowState.Normal;
                f.Bounds = new Rectangle(10, 10, 760, 330);
                f.SelbsttestReiter(0);
                ElementRollup.Zeigen(ElementTyp.Lehrer);
                Warten(400);
                var frei = dd.Lehrer.Where(l => !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id)).Take(4).ToList();
                var text = ElementRollup.SelbsttestMarkieren(frei.Select(l => l.Kurzname)) ?? throw new InvalidOperationException("Rollup ohne Markierung");
                Pruefen(text.StartsWith("elemente:Lehrer:") && text.Split(',').Length == frei.Count, "Ziehtext: " + text);
                f.SelbsttestFallenlassen(text);
                Warten(500);
                var neu = AppZustand.D.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer && frei.Any(l => l.Id == a.ElementId)).OrderBy(a => a.Id).ToList();
                Pruefen(neu.Count == frei.Count, $"{neu.Count} statt {frei.Count} Absenzen angelegt");
                Pruefen(neu.All(a => a.Von == datum && a.Bis == datum && a.StundeVon == 1 && a.StundeBis >= dd.Zeitraster.StundenProTag), "Absenzen nicht ganztägig am eingestellten Tag");
                Pruefen(neu.Zip(neu.Skip(1)).All(x => x.Second.Id == x.First.Id + 1), "Absenznummern nicht fortlaufend: " + string.Join(",", neu.Select(a => a.Id)));
                var ids = neu.Select(a => a.Id).ToList();
                Pruefen(f.SelbsttestMarkierte("G").SequenceEqual(ids), "Grund-Felder der neuen Absenzen nicht markiert");
                var grund = dd.Abwesenheitsgruende.FirstOrDefault() ?? throw new InvalidOperationException("kein Absenzgrund");
                Pruefen(f.SelbsttestMehrfach("G", ids, grund.Kurzname), "Grund für alle abgelehnt");
                Warten(500);
                Pruefen(AppZustand.D.Abwesenheiten.Where(a => ids.Contains(a.Id)).All(a => a.GrundId == grund.Id), "Grund nicht für alle markierten Absenzen gesetzt");
                Pruefen(f.SelbsttestMehrfach("T", ids, "Exkursion Probe"), "Text für alle abgelehnt");
                Warten(500);
                Pruefen(AppZustand.D.Abwesenheiten.Where(a => ids.Contains(a.Id)).All(a => a.Text == "Exkursion Probe"), "Text nicht für alle markierten Absenzen gesetzt");
                // erneut dieselben Lehrkräfte ablegen: alle überschneiden sich, es entstehen keine Doppelungen (Vorgabe „Nur die übrigen“)
                var anzahl = AppZustand.D.Abwesenheiten.Count;
                f.SelbsttestFallenlassen(text);
                Warten(400);
                Pruefen(AppZustand.D.Abwesenheiten.Count == anzahl, "doppelte Absenzen beim erneuten Ablegen");
                log.Add($"INFO  V13: {ids.Count} Lehrkräfte aus dem Rollup abgelegt (Nr. {ids.First()} bis {ids.Last()}), Grund {grund.Kurzname} und Text für alle gesetzt");
                AbsenzFoto("V13_Absenzen_mehrere", f, ganzerBildschirm: true);
            }
            finally
            {
                AlleSchliessen();
                if (Application.OpenForms.OfType<ElementRollup>().FirstOrDefault() is { } ro) ro.Close();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        // V20–V39: einheitliches Erscheinungsbild aller Fenster und Dialoge beider Modi (Vergleichsbilder für die Gestaltung)
        void ModusFuerBild(bool vertretung)
        {
            if (AppZustand.Vertretungsmodus != vertretung) VertretungsmodusUmschalten();
            AlleSchliessen();
            Warten(200);
        }
        void Gesamtbild(string name, Form? dialog = null)
        {
            // wie im Betrieb nach dem ersten Leerlauf: gemeinsame Gestaltung aller offenen Fenster angewandt
            Steuerelemente.Auswahlbreite.AlleErfassen();
            Warten(500);
            if (dialog is null || dialog.IsMdiChild)
            {
                // Hauptfenster maximiert (Statusleiste sichtbar, nicht hinter der Taskleiste), danach wie vorher
                var vorherZustand = WindowState;
                if (vorherZustand != FormWindowState.Maximized) { WindowState = FormWindowState.Maximized; Warten(500); }
                Foto(Path.Combine(ordner, name + "_F.png"));
                if (vorherZustand != FormWindowState.Maximized) WindowState = vorherZustand;
                return;
            }
            dialog.Refresh();
            var r = Rectangle.Inflate(dialog.Bounds, 8, 8);
            r.Intersect(Screen.PrimaryScreen?.Bounds ?? r);
            using var bmp = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            bmp.Save(Path.Combine(ordner, name + "_F.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Form NeuesterDialog() => Application.OpenForms.Cast<Form>().Last(f => f != this && f.Visible && !f.IsMdiChild);
        Schritt("V20_Klassen", () =>
        {
            ModusFuerBild(false);
            var f = Max(FensterOeffnen("st:Klasse")!);
            Gesamtbild("V20_Klassen");
            // wie im Vorbild: Liste ohne Zeilenköpfe
            IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Alle(x)));
            if (Alle(f).OfType<DataGridView>().FirstOrDefault(g => g.Visible && g.RowHeadersVisible) is { } mitKopf) throw new InvalidOperationException($"Stammdatenliste mit Zeilenköpfen: {mitKopf.Name}");
        }, 1);
        Schritt("V21_Unterricht", () => { ModusFuerBild(false); Max(FensterOeffnen("u:Klasse")!); Gesamtbild("V21_Unterricht"); }, 1);
        Schritt("V22_Stundenplan", () => { ModusFuerBild(false); Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false)); Gesamtbild("V22_Stundenplan"); }, 3);
        Schritt("V23_Planungsdialog", () => { ModusFuerBild(false); Max(PlanungsdialogFenster.Zeigen()); Gesamtbild("V23_Planungsdialog"); }, 3);
        Schritt("V24_Einstellungen", () =>
        {
            ModusFuerBild(false);
            var f = new EinstellungenDialog();
            f.Show(this);
            Gesamtbild("V24_Einstellungen", f);
            // gemeinsames Erscheinungsbild: Dialogfläche in der Modusfarbe, flache weiße Knöpfe, Standardknopf mit Rand in der Modusfarbe
            if (f.BackColor != Ui.DialogFlaeche) throw new InvalidOperationException($"Dialogfläche {f.BackColor} statt {Ui.DialogFlaeche}");
            if (f.Ok.FlatStyle != FlatStyle.Flat || f.Ok.BackColor != Ui.StandardKnopfFlaeche || f.Ok.FlatAppearance.BorderColor != Ui.MeldungKnopfRand || f.Abbrechen.FlatStyle != FlatStyle.Flat)
                throw new InvalidOperationException("Dialogknöpfe nicht im gemeinsamen Erscheinungsbild");
        }, 0);
        Schritt("V25_Optimierung", () => { ModusFuerBild(false); var f = new OptimierungDialog(); f.Show(this); Gesamtbild("V25_Optimierung", f); }, 2);
        Schritt("V26_Zeitraster", () => { ModusFuerBild(false); var f = new ZeitrasterDialog(); f.Show(this); Gesamtbild("V26_Zeitraster", f); }, 0);
        Schritt("V27_Stundenplanformat", () => { ModusFuerBild(false); FormatKarte("Allgemein"); Gesamtbild("V27_Stundenplanformat", NeuesterDialog()); }, 3);
        Schritt("V28_Dateimenue", () => { ModusFuerBild(false); WindowState = FormWindowState.Maximized; Warten(400); var m = _ribbon.DateiMenueOeffnen(); Warten(400); Foto(Path.Combine(ordner, "V28_Dateimenue_F.png")); m.Close(); WindowState = FormWindowState.Normal; }, 0);
        Schritt("V29_Meldung", () =>
        {
            ModusFuerBild(false);
            var f = Ui.MeldungsFenster("Raum R104 ist in der 3. Stunde bereits belegt.", "UntPlan - Hinweis", MeldungsArt.Warnung, new[] { "Ja", "Nein" }, 0, true, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            f.Show(this);
            Gesamtbild("V29_Meldung", f);
            f.Close();
        }, 0);
        Schritt("V30_Veranstaltungen", () => { ModusFuerBild(true); Max(FensterOeffnen("veranst")!); Gesamtbild("V30_Veranstaltungen"); }, -1);
        Schritt("V31_Statistik", () => { ModusFuerBild(true); Max(FensterOeffnen("stat")!); Gesamtbild("V31_Statistik"); }, -1);
        Schritt("V32_Vertretungsautomatik", () => { ModusFuerBild(true); VertretungsautomatikDialog.Anzeigen(this, tag, tag); Gesamtbild("V32_Vertretungsautomatik", NeuesterDialog()); }, -1);
        Schritt("V33_Seitenlayout", () => { ModusFuerBild(true); var f = Druck.SeitenlayoutFenster.Zeigen(this, tag, tag, false); f.WindowState = FormWindowState.Maximized; f.Activate(); Gesamtbild("V33_Seitenlayout", f); }, -1);
        Schritt("V34_Planungsdialog_Vertretung", () => { ModusFuerBild(true); Max(VertretungsPlanungsdialogFenster.Zeigen()); Gesamtbild("V34_Planungsdialog_Vertretung"); }, -1);
        Schritt("V35_Pausenaufsichten", () => { ModusFuerBild(true); Max(FensterOeffnen("pause")!); Gesamtbild("V35_Pausenaufsichten"); }, -1);
        Schritt("19_Absenzen", () => Max(FensterOeffnen("abw")!), -1);
        Schritt("19a_Tagesplan_Lehrer", () => Max(StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false)), -1);
        Schritt("27c_Leere_Zelle_Synchronisation_tagesaktuell", () => LeereZellePruefen(true), -1);
        Schritt("19a1_Kleine_Stundenplaene", () =>
        {
            var vertr = FensterOeffnen("vertr")!;
            var plaene = KleinePlaeneOeffnen();
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            vertr.Bounds = new Rectangle(0, 0, Math.Max(300, mdi.Width - plaene.Sum(p => p.Width)), mdi.Height);
            // zweite Reihe: kleiner Plan mit Stundenplanlupe
            var mitLupe = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.Skip(1).First().Id, false, true);
            mitLupe.Location = new Point(plaene[0].Left, plaene.Max(p => p.Bottom));
            // kleine Pläne nach Vorlage (Bilder 308–312): Raster 247 px, Fenster 271 px, in der Vorlage 286 bis 362 px breit
            if (plaene.Any(p => !p.Klein || p.Width > 380)) throw new InvalidOperationException("Kleine Stundenpläne sind nicht klein.");
        }, -1);
        Schritt("19a2_Tauschpfeil_Vertretung", () =>
        {
            var dd = AppZustand.D;
            var montag = Kalender.Montag(tag);
            foreach (var k in dd.Klassen)
            {
                var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
                var eintraege = tp.VonKlasse(k.Id).Where(e => e.Findetstatt && e.Unterricht != null).ToList();
                foreach (var a in eintraege)
                    foreach (var b in eintraege.Where(b => b.Stunde != a.Stunde && b.Unterricht!.Id != a.Unterricht!.Id))
                    {
                        if (Core.Vertretungsplanung.Tagesverlegung.Zielstatus(dd, tp, a.Stunde, a.Unterricht!.Id, null, tp, b.Stunde) != Core.Planung.Feldstatus.TauschMoeglich) continue;
                        var f = Max(StundenplanFenster.Neu(ElementTyp.Klasse, k.Id, false));
                        f.Plan.Ziehvorschau($"tag:{tag:yyyyMMdd}:{a.Stunde}:{a.Unterricht.Id}:-1:1", tag.DayNumber - montag.DayNumber, b.Stunde);
                        return;
                    }
            }
            throw new InvalidOperationException("Kein Tausch im tagesaktuellen Plan gefunden.");
        }, -1);
        // UP-01: 14 Stunden pro Tag (mit Pausenzeilen) – Miniplan und Stundenplan scrollen statt zu quetschen, Blöcke nie über Pausen
        var stundenVorher = AppZustand.D.Zeitraster.StundenProTag;
        void VierzehnStunden(bool an) => AppZustand.Doc.Aendern(an ? "14 Stunden (Selbsttest)" : "Stunden zurück (Selbsttest)", AenderungsArt.Alles, x =>
        {
            var z = x.Zeitraster;
            z.StundenProTag = an ? 14 : stundenVorher;
            for (var nr = 1; nr <= 14; nr++)
                if (an && z.Zeit(nr) is null)
                {
                    var beginn = (z.Zeit(nr - 1)?.Ende ?? new TimeOnly(7, 0)).AddMinutes(5);
                    z.Zeiten.Add(new Stundenzeit { Nr = nr, Beginn = beginn, Ende = beginn.AddMinutes(45) });
                }
            if (an && !z.Pausen.Any(p => p.NachStunde == 0)) z.Pausen.Add(new Pause { NachStunde = 0, Bezeichnung = "FA", DauerMinuten = 10 });
            if (!an) z.Pausen.RemoveAll(p => p.NachStunde == 0 && p.Bezeichnung == "FA");
        });
        Schritt("19a3_Miniplan_14_Stunden", () =>
        {
            VierzehnStunden(true);
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            var vertr = FensterOeffnen("vertr")!;
            vertr.Bounds = new Rectangle(0, 0, mdi.Width - 420, mdi.Height);
            // kleiner Lehrerplan wie im Fehlerbild: niedriges Fenster → Mindestzeilenhöhe und Rollbalken
            var klein = StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false, true);
            klein.Bounds = new Rectangle(mdi.Width - 420, 0, 200, 300);
            var hoch = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, true);
            hoch.Bounds = new Rectangle(mdi.Width - 216, 0, 200, Math.Min(mdi.Height, hoch.Height));
            Warten(300);
            if (!klein.Klein) throw new InvalidOperationException("Miniplan ist nicht klein.");
            if (!klein.PlanScrollbar) throw new InvalidOperationException("Miniplan mit 14 Stunden scrollt nicht (Zeilen werden gequetscht).");
            var fehler = klein.Plan.SelbsttestBlockPruefung().Concat(hoch.Plan.SelbsttestBlockPruefung()).ToList();
            if (fehler.Count > 0) throw new InvalidOperationException("Miniplan-Blöcke: " + string.Join("; ", fehler));
            log.Add($"INFO  Miniplan 14 Stunden: Planhöhe {klein.Plan.Height} px, Mindesthöhe {klein.Plan.MindestHoehe} px, Zeile ≥ {klein.Plan.MindestZeile} px, scrollbar");
        }, -1);
        Schritt("19a4_Miniplan_14_Stunden_gescrollt", () =>
        {
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            var klein = StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false, true);
            klein.Bounds = new Rectangle(10, 10, 200, 300);
            var gross = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false);
            gross.Bounds = new Rectangle(220, 10, Math.Min(760, mdi.Width - 230), Math.Min(420, mdi.Height - 20));
            Warten(300);
            klein.SelbsttestScrollen(10000);
            if (!gross.PlanScrollbar) throw new InvalidOperationException("Stundenplan mit 14 Stunden scrollt nicht.");
            gross.SelbsttestScrollen(10000);
            var fehler = klein.Plan.SelbsttestBlockPruefung().Concat(gross.Plan.SelbsttestBlockPruefung()).ToList();
            if (fehler.Count > 0) throw new InvalidOperationException("Stundenplan-Blöcke: " + string.Join("; ", fehler));
        }, -1);
        Schritt("19a5_Stunden_zurueck", () => { VierzehnStunden(false); Max(StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false)); }, -1);
        Schritt("19b_Pausenaufsichten", () =>
        {
            // Vertretungsmodus: Aufsicht des Planungsdatums neu besetzen – wird als Vertretung erfasst, der Aufsichtsplan bleibt
            var dd = AppZustand.D;
            var datum = AppZustand.Datum;
            var wt = Kalender.TagIndex(dd, datum);
            var a = dd.Pausenaufsichten.FirstOrDefault(x => x.Tag == wt && x.Datum is null);
            if (a != null)
            {
                var ta = Core.Module.Pausenaufsichten.AmDatum(dd, datum, a.GangId, a.NachStunde).First(x => x.Regulaer == a.LehrerId);
                if (Core.Module.Pausenaufsichten.LehrervorschlagAmDatum(dd, datum, ta).FirstOrDefault() is { } b)
                {
                    var vorher = dd.Pausenaufsichten.Count;
                    Core.Module.Pausenaufsichten.VertretungSetzen(dd, datum, ta, b.Lehrer.Id);
                    if (dd.Pausenaufsichten.Count != vorher || !dd.Vertretungen.Any(v => v.Datum == datum && v.GangId == a.GangId && v.VertreterId == b.Lehrer.Id))
                        throw new InvalidOperationException("Pausenaufsicht im Vertretungsmodus nicht als Vertretung erfasst.");
                }
            }
            var f = (PausenaufsichtFenster)FensterOeffnen("pause")!;
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(0, 0, 640, 360);
            if (!f.Text.Contains("Vertretung")) throw new InvalidOperationException("Pausenaufsichten zeigen im Vertretungsmodus nicht die Woche: " + f.Text);
            var planVorher = dd.Pausenaufsichten.Count;
            f.SelbsttestUebernahme();
            if (dd.Pausenaufsichten.Count != planVorher) throw new InvalidOperationException("Übernahme im Vertretungsmodus hat den Aufsichtsplan geändert.");
        }, -1);
        Schritt("19c_Statistik", () => Max(FensterOeffnen("stat")!), -1);
        Schritt("19c1_Listenauswahl_Berichtsansicht", () =>
        {
            // Listenauswahl: alle Gruppen mit Listen; „Fach-Stunden-Liste“ und „Freie Stunden“ erscheinen in der Berichtsansicht (mit Berichtskopf)
            var lf = Max(ListenauswahlOeffnen());
            var listen = lf.SelbsttestListen();
            foreach (var gruppe in ListenauswahlFenster.Gruppen)
                if (!listen.TryGetValue(gruppe, out var l) || l.Count == 0) throw new InvalidOperationException($"Listenauswahl: Gruppe „{gruppe}“ fehlt oder ist leer");
            foreach (var n in StatistikBerichte.Namen.Append(Listenberichte.FreieStundenTitel).Append(Listenberichte.FachStundenTitel))
                if (!listen.Values.Any(l => l.Contains(n))) throw new InvalidOperationException($"Listenauswahl: Liste „{n}“ fehlt");
            foreach (var titel in new[] { Listenberichte.FachStundenTitel, Listenberichte.FreieStundenTitel, Listenberichte.KlausurenTitel, Listenberichte.PausenaufsichtenTitel })
            {
                lf.SelbsttestAusgeben(titel);
                Warten(300);
                var bf = MdiChildren.OfType<BerichtsansichtFenster>().FirstOrDefault(f => f.Titel == titel) ?? throw new InvalidOperationException($"Berichtsansicht „{titel}“ nicht geöffnet");
                if (!bf.Html.Contains("Schuljahr ") || !bf.Html.Contains("class=\"bkopf\"")) throw new InvalidOperationException($"Berichtsansicht „{titel}“ ohne Berichtskopf");
                if (bf is not IDruckbar) throw new InvalidOperationException("Berichtsansicht ohne Drucken/Seitenansicht");
                // Export nach Excel: Schnellzugriff aktiv, Arbeitsmappe mit den Tabellenzeilen des Berichts
                if (!_excelKnopf.Enabled || bf.ExcelBlaetter().Sum(b => b.Zeilen.Count) < 2) throw new InvalidOperationException($"Berichtsansicht „{titel}“ ohne Excel-Export");
            }
            var zahl = MdiChildren.OfType<BerichtsansichtFenster>().Count();
            lf.SelbsttestAusgeben(Listenberichte.FachStundenTitel);
            Warten(200);
            if (MdiChildren.OfType<BerichtsansichtFenster>().Count() != zahl) throw new InvalidOperationException("Erneute Ausgabe desselben Berichts öffnet ein zweites Fenster");
            // Spaltenhilfe der Statuszeile: jede Spalte der Vertretungsliste hat einen Hilfetext
            var ohne = VertretungenFenster.Spalten.Select(x => x.Name).Where(n => !VertretungenFenster.Spaltenhilfen.ContainsKey(n)).ToList();
            if (ohne.Count > 0) throw new InvalidOperationException("Spalten ohne Spaltenhilfe: " + string.Join(", ", ohne));
            log.Add($"INFO  19c1: {listen.Sum(x => x.Value.Count)} Listen in {listen.Count} Gruppen, {zahl} Berichtsfenster");
        }, -1);
        Schritt("19d_Kalender_Bereitschaften", () => { FensterOeffnen("kal"); FensterOeffnen("bereit"); FensterOeffnen("vorm"); LayoutMdi(MdiLayout.TileVertical); }, -1);
        Schritt("19d1_Veranstaltungen", () => Max(FensterOeffnen("veranst")!), -1);
        Schritt("19d2_Klausuren", () => Max(FensterOeffnen("klaus")!), -1);
        Schritt("27a_Veranstaltung_Schnellauswahl", () =>
        {
            // Sprint 27: in einer Veranstaltung schnell alle Lehrkräfte / Klassen / Räume, nach Gruppe oder alles aus den Stunden hinzufügen
            var sicherung = Dokument.Klonen(AppZustand.D);
            try
            {
                var dd = AppZustand.D;
                var va = dd.Veranstaltungen.First(v => v.Text == "Sportwoche");
                var f = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                Max(f);
                Warten(150);
                f.SelbsttestWaehlen(va.Id, "R");
                var menue = f.SelbsttestMenue(null);
                foreach (var erwartet in new[] { "Lehrkräfte > Alle Lehrkräfte", "Klassen (entfällt) > Alle Klassen", "Räume > Alle Räume", "Klassen (entfällt) > Nach Jahrgang", "Alle aus den Stunden der Veranstaltung übernehmen" })
                    if (!menue.Any(m => m.StartsWith(erwartet))) throw new InvalidOperationException($"Schnellauswahl ohne „{erwartet}“: {string.Join(" | ", menue)}");
                if (!f.SelbsttestMenue(Core.Vertretungsplanung.VeranstaltungsAuswahl.Feld.Lehrer).Any(m => m.StartsWith("Lehrkräfte der Klassen")))
                    throw new InvalidOperationException("Kontextmenü Lehrer ohne „Lehrkräfte der Klassen“.");
                // alle Räume
                f.Schnell(Core.Vertretungsplanung.VeranstaltungsAuswahl.Feld.Raeume, Core.Vertretungsplanung.VeranstaltungsAuswahl.Alle(dd, ElementTyp.Raum));
                Warten(150);
                var nachher = AppZustand.D.Veranstaltungen.First(v => v.Id == va.Id);
                if (nachher.RaumIds.Count != AppZustand.D.Raeume.Count(r => !r.Ignorieren)) throw new InvalidOperationException($"Alle Räume: {nachher.RaumIds.Count} statt {AppZustand.D.Raeume.Count}.");
                // Jahrgang 6 dazu (Gruppe)
                var jg = Core.Vertretungsplanung.VeranstaltungsAuswahl.Gruppen(AppZustand.D, ElementTyp.Klasse, nachher).First(g => g.Bereich == "Jahrgang" && g.Name != "Jahrgang 5");
                f.SelbsttestWaehlen(va.Id, "K");
                f.Schnell(Core.Vertretungsplanung.VeranstaltungsAuswahl.Feld.Klassen, jg.Ids);
                Warten(150);
                nachher = AppZustand.D.Veranstaltungen.First(v => v.Id == va.Id);
                if (!jg.Ids.All(nachher.KlassenIds.Contains)) throw new InvalidOperationException($"{jg.Name} wurde nicht übernommen.");
                // alles aus den Stunden der Veranstaltung
                f.SelbsttestWaehlen(va.Id, "L");
                var lehrerVorher = nachher.LehrerIds.Count;
                f.AusStundenUebernehmen();
                Warten(150);
                nachher = AppZustand.D.Veranstaltungen.First(v => v.Id == va.Id);
                if (nachher.LehrerIds.Count <= lehrerVorher) throw new InvalidOperationException("Aus den Stunden wurden keine Lehrkräfte übernommen.");
                // Spalte Lehrer: Liste öffnet, „Alle“ eintippen und übernehmen
                var tabelle = Ui.Tabellen(f).First();
                void Eintippen(string spalte, string text)
                {
                    f.SelbsttestWaehlen(va.Id, spalte);
                    f.SelbsttestAuswahlZeigen(spalte);
                    Warten(150);
                    if (tabelle.EditingControl is not ComboBox { DroppedDown: true } cb) throw new InvalidOperationException($"Auswahlliste {spalte} öffnet nicht.");
                    cb.Focus();
                    // echte Tasten; das Öffnen hat den bisherigen Text markiert, Tippen bzw. Entf ersetzt ihn
                    SendKeys.SendWait(text.Length == 0 ? "{DEL}" : text);
                    Warten(150);
                    var getippt = cb.Text;
                    Steuerelemente.ListenSuche.SelbsttestTaste(cb, Keys.Enter);
                    Warten(100);
                    var uebernommen = cb.Text;
                    tabelle.EndEdit();
                    log.Add($"MASS  27a {spalte}: getippt „{getippt}“, nach Enter „{uebernommen}“, Hinweis „{Steuerelemente.ListenSuche.LetzterHinweis}“ / „{Ui.LetzterEingabeHinweis}“");
                    Warten(200);
                }
                Eintippen("L", "Alle Lehrkräfte");
                nachher = AppZustand.D.Veranstaltungen.First(v => v.Id == va.Id);
                var alleLehrer = AppZustand.D.Lehrer.Count(l => !l.Ignorieren);
                // offener Platz (???) wird mit der ersten neuen Lehrkraft besetzt, die übrigen nehmen zusätzlich teil
                var teilnehmer = nachher.LehrerIds.Concat(nachher.Ersatz.Where(x => x.ErsatzId.HasValue).Select(x => x.ErsatzId!.Value)).Distinct().Count();
                if (teilnehmer < alleLehrer) throw new InvalidOperationException($"„Alle“ in der Auswahlliste: {teilnehmer} von {alleLehrer} Lehrkräften.");
                // gelöschter Text leert die Spalte Räume
                Eintippen("R", "");
                if (AppZustand.D.Veranstaltungen.First(v => v.Id == va.Id).RaumIds.Count != 0) throw new InvalidOperationException("Gelöschter Text hat die Räume nicht geleert.");
                // aus einer im Stundenplan gewählten Stunde: neue Veranstaltung in der leeren Zeile
                var r = Core.Vertretungsplanung.Tagesplan.Regulaer(AppZustand.D, tag).First(x => x.LehrerId.HasValue && x.KlassenIds.Count > 0);
                var anzahl = AppZustand.D.Veranstaltungen.Count;
                f.SelbsttestNeueZeile();
                f.AusStundeUebernehmen(r.Unterricht, r.Planstunde);
                Warten(150);
                if (AppZustand.D.Veranstaltungen.Count != anzahl + 1) throw new InvalidOperationException("Aus der gewählten Stunde wurde keine Veranstaltung angelegt.");
                var neu = AppZustand.D.Veranstaltungen.OrderBy(v => v.Id).Last();
                if (!r.Unterricht.LehrerIds.All(neu.LehrerIds.Contains) || !r.Unterricht.KlassenIds.All(neu.KlassenIds.Contains))
                    throw new InvalidOperationException("Aus der gewählten Stunde: Klassen bzw. Lehrkräfte fehlen.");
                f.SelbsttestWaehlen(va.Id, "L");
                log.Add($"INFO  Veranstaltung Schnellauswahl: {nachher.LehrerIds.Count} Lehrkräfte, {nachher.KlassenIds.Count} Klassen; aus Stunde U{r.Unterricht.Id} → VA {neu.Id}");
            }
            finally
            {
                Warten(100);
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("27s_Veranstaltung_alle_Lehrkraefte", () =>
        {
            // Lehrkräftekonferenz bzw. pädagogischer Tag mit allen Lehrkräften und allen Klassen: eine Zeile statt Hunderter,
            // „Alle Lehrkräfte“/„Alle Klassen“ statt endloser Listen – im Vertretungs- und Veranstaltungsfenster, im Aushang und im Export
            var sicherung = Dokument.Klonen(AppZustand.D);
            try
            {
                var vaId = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                AppZustand.Doc.Aendern("Lehrkräftekonferenz (Selbsttest)", AenderungsArt.Vertretung, x =>
                {
                    var va = new Veranstaltung
                    {
                        Id = x.NeueId(), Text = "Lehrkräftekonferenz", Von = tag, Bis = tag, StundeVon = 1, StundeBis = 99,
                        KlassenIds = Core.Vertretungsplanung.VeranstaltungsAuswahl.Alle(x, ElementTyp.Klasse, tag, tag),
                        LehrerIds = Core.Vertretungsplanung.VeranstaltungsAuswahl.Alle(x, ElementTyp.Lehrer, tag, tag),
                    };
                    x.Veranstaltungen.Add(va);
                    vaId = va.Id;
                    Core.Vertretungsplanung.Vertretungen.Aktualisieren(x, tag);
                });
                var anlegen = sw.ElapsedMilliseconds;
                var vf = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
                Warten(300);
                log.Add("INFO  " + vf.SelbsttestVeranstaltungAlle(vaId, tag, () => Warten(300)));
                var f = (VeranstaltungenFenster)FensterOeffnen("veranst")!;
                Max(f);
                Warten(200);
                var lehrerText = f.SelbsttestZelltext(vaId, "L");
                var klassenText = f.SelbsttestZelltext(vaId, "K");
                if (lehrerText != "Alle Lehrkräfte" || klassenText != "Alle Klassen")
                    throw new InvalidOperationException($"Veranstaltungsfenster: Lehrer „{lehrerText}“, Klassen „{klassenText}“ statt „Alle …“.");
                // Aushang: je Stunde eine Zeile „Alle Lehrkräfte“ (ggf. „außer …“ für abwesende) statt einer je Lehrkraft
                var aushang = Core.Vertretungsplanung.Vertretungsplan.Zeilen(AppZustand.D, tag).Where(z => z.VeranstaltungId == vaId).ToList();
                if (aushang.Count == 0 || aushang.Count > AppZustand.D.Zeitraster.StundenProTag || aushang.Any(z => !z.Vertreter.StartsWith("Alle Lehrkräfte", StringComparison.Ordinal) || z.Klassen != "Alle Klassen"))
                    throw new InvalidOperationException($"Aushang: {aushang.Count} Zeile(n) der Veranstaltung: {string.Join(" | ", aushang.Take(3).Select(z => $"{z.Stunde} {z.Vertreter} {z.Klassen}"))}");
                // Export: je Stunde eine Veranstaltungsstunde und eine Vertretungszeile, Termin mit „alle“-Kennzeichen
                var paket = Core.Austausch.UntPlanWebExport.PaketErstellen(AppZustand.D, tag, new Core.Austausch.WebExportOptionen { TageVoraus = 1, TageZurueck = 0 });
                var tagIso = tag.ToString("yyyy-MM-dd");
                var stunden = paket.Tage.Single(t => t.Datum == tagIso).Stunden.Count(x => x.Veranstaltung == vaId && x.Status == "zusaetzlich");
                var zeilenExport = paket.Vertretungen.Count(x => x.Veranstaltung == vaId && x.Datum == tagIso);
                var termin = paket.Termine.Single(t => t.Id == vaId);
                if (stunden != aushang.Count || zeilenExport != aushang.Count || !termin.AlleLehrer || !termin.AlleKlassen)
                    throw new InvalidOperationException($"Export: {stunden} Stunden, {zeilenExport} Vertretungszeilen, Termin alle Lehrer {termin.AlleLehrer}, alle Klassen {termin.AlleKlassen}.");
                log.Add($"INFO  Lehrkräftekonferenz: {AppZustand.D.Vertretungen.Count(v => v.Datum == tag && v.VeranstaltungId == vaId)} Zeilen in den Daten, Aushang {aushang.Count}, Export {stunden} Stunden; anlegen {anlegen} ms");
            }
            finally
            {
                Warten(100);
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("19d2a_Klausur_loeschen_Liste", () =>
        {
            // gelöschte Klausur verschwindet sofort aus der Liste – auch wenn eine Zelle gerade bearbeitet wird
            var kl = AppZustand.D.Klassen[0].Id;
            var a = new Klausur { Name = "Selbsttest A", Datum = tag, StundeVon = 1, StundeBis = 1, KlassenIds = { kl } };
            var b = new Klausur { Name = "Selbsttest B", Datum = tag, StundeVon = 2, StundeBis = 2, KlassenIds = { kl } };
            AppZustand.Doc.Aendern("Klausuren (Selbsttest)", AenderungsArt.Vertretung, x => { a.Id = x.NeueId(); x.Klausuren.Add(a); b.Id = x.NeueId(); x.Klausuren.Add(b); });
            var f = (KlausurenFenster)FensterOeffnen("klaus")!;
            Warten(100);
            if (f.SelbsttestLoeschen(a.Id) != 0) throw new InvalidOperationException("Gelöschte Klausur steht noch in der Liste.");
            if (AppZustand.D.Klausuren.Any(k => k.Id == a.Id)) throw new InvalidOperationException("Klausur wurde nicht gelöscht.");
            if (f.SelbsttestAktuelleZeile < 0) throw new InvalidOperationException("Nach dem Löschen ist keine Zeile ausgewählt.");
            if (f.SelbsttestLoeschen(b.Id) != 0) throw new InvalidOperationException("Zweite gelöschte Klausur steht noch in der Liste.");
        }, -1);
        Schritt("19d3_Raum_zuordnen_Vertretung", () =>
        {
            var r = Core.Vertretungsplanung.Tagesplan.Regulaer(AppZustand.D, tag).First(x => x.RaumId.HasValue);
            RaumZuordnenVertretungDialog.Anzeigen(this, tag, r.Stunde, r.Unterricht.Id, r.ZeilenIndex);
        }, -1);
        Schritt("19d4_Vertretungsautomatik", () => VertretungsautomatikDialog.Anzeigen(this, tag, tag), -1);
        Schritt("19d5_Stunde_aendern", () =>
        {
            var e = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag).Eintraege.First(x => x.Findetstatt && x.Unterricht != null);
            StundeAendernDialog.Anzeigen(this, tag, e.Stunde, new[] { e });
        }, -1);
        Schritt("19d6_Stundenplanaenderungen_UntPlanWeb", () =>
        {
            var r = Core.Vertretungsplanung.Tagesplan.Regulaer(AppZustand.D, tag).First(x => x.LehrerId.HasValue);
            var ix = AppZustand.Doc.Index;
            new StundenplanAenderungenDialog(new[]
            {
                new Web.Contracts.WebRueckmeldung { Id = "B510", Typ = Web.Contracts.WebRueckmeldungsTypen.Raumbuchung, Absender = "admin", Lehrer = ix.KLehrer(r.LehrerId), Von = tag.ToString("yyyy-MM-dd"), StundeVon = r.Stunde, Raum = AppZustand.D.Raeume[0].Kurzname },
                new Web.Contracts.WebRueckmeldung { Id = "E68", Typ = Web.Contracts.WebRueckmeldungsTypen.Klausur, Absender = "admin", Lehrer = ix.KLehrer(r.LehrerId), Von = tag.ToString("yyyy-MM-dd"), StundeVon = 4, Klassen = { AppZustand.D.Klassen[0].Kurzname }, Titel = "Mathe Schularbeit" },
            }).Show(this);
        }, -1);
        Schritt("19d7_Tagestext_formatiert", () =>
        {
            // UP-02: Dialog „Tagestexte“ mit B K U und Farbe; gespeichert als Rich Text und bereinigtes HTML (Export: textHtml)
            var kal = FensterOeffnen("kal")!;
            kal.WindowState = FormWindowState.Normal;
            kal.Bounds = new Rectangle(0, 0, 640, 560);
            var t = new Tagestext { Datum = AppZustand.Datum };
            var dlg = new TagestextFormatDialog(AppZustand.Datum, t) { StartPosition = FormStartPosition.Manual, Location = new Point(PointToScreen(Point.Empty).X + 660, PointToScreen(Point.Empty).Y + 160) };
            dlg.Show(this);
            var rtb = dlg.Textfeld;
            rtb.Text = "Heute Lehrerkonferenz um 14:15 Uhr\nBitte Klassenbücher mitbringen.";
            rtb.Select(0, 5); dlg.StilUmschalten(FontStyle.Bold);
            rtb.Select(6, 15); dlg.StilUmschalten(FontStyle.Italic);
            rtb.Select(25, 9); dlg.FarbeSetzen(Color.Red); dlg.StilUmschalten(FontStyle.Underline);
            rtb.Select(rtb.TextLength, 0);
            dlg.Uebernehmen();
            if (!dlg.Html.Contains("<b>Heute</b>") || !dlg.Html.Contains("<i>") || !dlg.Html.Contains("color:#ff0000") || !dlg.Html.Contains("<u>"))
                throw new InvalidOperationException("Tagestext-HTML unvollständig: " + dlg.Html);
            if (dlg.Rtf.Length == 0) throw new InvalidOperationException("Tagestext: Rich Text fehlt.");
            var neu = new Tagestext { Datum = AppZustand.Datum, Text = dlg.Klartext, TextRtf = dlg.Rtf, TextHtml = dlg.Html };
            AppZustand.Doc.Aendern("Tagestext formatiert", AenderungsArt.Vertretung, x => x.Tagestexte.Add(neu));
            var paket = Core.Austausch.UntPlanWebExport.PaketErstellen(AppZustand.D, AppZustand.Datum);
            var web = paket.Tagestexte.FirstOrDefault(x => x.Text == neu.Text) ?? throw new InvalidOperationException("Export: formatierter Tagestext fehlt.");
            if (web.TextHtml is not { } html || !html.Contains("<b>Heute</b>")) throw new InvalidOperationException("Export: TextHtml ohne Formatierung: " + web.TextHtml);
            log.Add("INFO  Tagestext-HTML: " + dlg.Html);
        }, -1);
        Schritt("19d8_Kalendertag_unterrichtsfrei", () =>
        {
            // UP-03: Kalendertag wie im Vorbild (Normaler Schultag / Feiertag / Unterrichtsfrei [Grund] / Nur diese Stunden …, Notiz)
            var dd = AppZustand.D;
            // eine Woche ohne Ferien bzw. Feiertage (sonst zeigt der Plan dort die Ferien statt der eingetragenen Kalendertage)
            var montag = Kalender.Montag(tag);
            for (var w = 0; w < 20 && Enumerable.Range(0, 5).Any(i => !Kalender.IstUnterrichtstag(dd, montag.AddDays(i)) && montag.AddDays(i) != tag); w++) montag = montag.AddDays(7);
            var tage = Enumerable.Range(0, 5).Select(i => montag.AddDays(i)).Where(t => t != tag).ToList();
            var grund = dd.Abwesenheitsgruende.FirstOrDefault();
            AppZustand.Doc.Aendern("Unterrichtsfrei (Selbsttest)", AenderungsArt.Vertretung, x =>
            {
                x.Kalender.RemoveAll(k => tage.Contains(k.Datum));
                x.Kalender.Add(new Kalendertag { Datum = tage[0], Unterrichtsfrei = true });
                var lang = new Abwesenheitsgrund { Id = x.NeueId(), Kurzname = "PTF", Langname = "Pädagogischer Tag mit ganztägiger Fortbildung des Kollegiums" };
                x.Abwesenheitsgruende.Add(lang);
                x.Kalender.Add(new Kalendertag { Datum = tage[1], Unterrichtsfrei = true, GrundId = lang.Id });
                if (grund != null) x.Kalender.Add(new Kalendertag { Datum = tage[2], FreieStunden = "5-6", Notiz = "Sportfest" });
                Kalender.CacheLeeren();
                foreach (var t in tage) Core.Vertretungsplanung.Vertretungen.Aktualisieren(x, t);
            });
            AppZustand.DatumSetzen(tage[1]);
            var kal = FensterOeffnen("kal") as KalenderFenster ?? throw new InvalidOperationException("Kalenderfenster fehlt");
            kal.WindowState = FormWindowState.Normal;
            kal.Bounds = new Rectangle(0, 0, 600, 560);
            kal.SelbsttestKalendertag();
            var sp = StundenplanFenster.Neu(ElementTyp.Klasse, dd.Klassen.First().Id, false);
            sp.WindowState = FormWindowState.Normal;
            var mdi = Controls.OfType<MdiClient>().First().ClientSize;
            // feste Größe statt Bildschirmrest: auf dem kleinen Windows-Runner (1024 px) wäre die Spalte zu schmal für das volle Datum
            sp.Bounds = new Rectangle(610, 0, 1000, 640);
            var klein = StundenplanFenster.Neu(ElementTyp.Klasse, dd.Klassen.First().Id, false, true);
            klein.WindowState = FormWindowState.Normal;
            klein.Location = new Point(610, Math.Max(0, Math.Min(640, mdi.Height - klein.Height)));
            Warten(400);
            // unabhängig von Fensterüberdeckung zeichnen (Windows schickt verdeckten MDI-Fenstern kein WM_PAINT)
            foreach (var pa in new[] { sp.Plan, klein.Plan })
            {
                using var bild = new Bitmap(Math.Max(1, pa.Width), Math.Max(1, pa.Height));
                pa.DrawToBitmap(bild, new Rectangle(Point.Empty, bild.Size));
            }
            var texte = sp.Plan.FreiBeschriftungen.Select(x => x.Text).ToList();
            var kurz = $"{tage[0].Day}.{tage[0].Month}.{tage[0].Year}";
            if (!texte.Contains(kurz)) throw new InvalidOperationException($"Unterrichtsfrei ohne Bezeichnung zeigt nicht das Datum {kurz}: {string.Join(" | ", texte)}");
            if (!texte.Any(x => x.StartsWith("Päd") && x.EndsWith("…"))) throw new InvalidOperationException("Überlange Bezeichnung wird nicht mit „…“ gekürzt: " + string.Join(" | ", texte));
            if (!klein.Plan.FreiBeschriftungen.Any(x => x.Text.EndsWith("…"))) throw new InvalidOperationException("Miniplan kürzt die Bezeichnung nicht: " + string.Join(" | ", klein.Plan.FreiBeschriftungen.Select(x => x.Text)));
            log.Add("INFO  Unterrichtsfrei: " + string.Join(" | ", texte) + " / klein: " + string.Join(" | ", klein.Plan.FreiBeschriftungen.Select(x => x.Text)));
        }, -1);
        Schritt("V36_Verlegung_Rueckfrage", () =>
        {
            // Verlegen: der Ursprung bleibt offene Vertretung („???“, Lehrkraft fehlt dort); Entfall darauf fragt wie im Vorbild
            // „Verlegung rückgängig?“ (Ja = Verlegung rückgängig, Nein = Entfall, Abbrechen = nichts)
            AppZustand.DatumSetzen(tag);
            var dd = AppZustand.D;
            bool Aendern3(string text, AenderungsArt art, Action<Schuldatei> a) { AppZustand.Doc.Aendern(text, art, a); return true; }
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            var r = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, tag).First(x => x.LehrerId is int l && l != krank.Id && tp.Stunde(x.Stunde).Any(e => e.Findetstatt && e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht?.Id == x.Unterricht.Id) && !dd.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == x.Unterricht.Id) && !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l && a.Von <= tag && a.Bis >= tag) && x.Unterricht.Zeilen.Count == 1 && string.IsNullOrEmpty(x.Unterricht.Band) &&
                Enumerable.Range(1, dd.Zeitraster.StundenProTag).Any(s => s != x.Stunde && !tp.Regel.Any(y => y.Unterricht.Id == x.Unterricht.Id && y.Stunde == s) && Core.Vertretungsplanung.Vertretungen.Feldstatus(dd, tp, new[] { l }, x.KlassenIds, s, x.Unterricht.Id, x.RaumId) == Core.Planung.Feldstatus.Frei));
            var ziel = Enumerable.Range(1, dd.Zeitraster.StundenProTag).First(s => s != r.Stunde && !tp.Regel.Any(y => y.Unterricht.Id == r.Unterricht.Id && y.Stunde == s) && Core.Vertretungsplanung.Vertretungen.Feldstatus(dd, tp, new[] { r.LehrerId!.Value }, r.KlassenIds, s, r.Unterricht.Id, r.RaumId) == Core.Planung.Feldstatus.Frei);
            var offenVorher = Core.Vertretungsplanung.Kalenderkennzahlen.Tag(dd, tag).Offen;
            void Verlegen() => AppZustand.Doc.Aendern("Verlegen (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Verlegen(x, r.Unterricht.Id, null, tag, r.Stunde, tag, ziel));
            Vertretung Ursprung() => AppZustand.D.Vertretungen.Single(v => v.Datum == tag && v.Stunde == r.Stunde && v.UnterrichtId == r.Unterricht.Id);
            Verlegen();
            var q = Ursprung();
            if (!q.Offen || !Core.Vertretungsplanung.Vertretungen.IstOffenerUrsprung(q) || q.NachStunde != ziel) throw new InvalidOperationException($"Verlegung: Ursprung nicht offen ({q.Art}, nach {q.NachStunde}).");
            if (Core.Vertretungsplanung.Vertretungsanzeige.Vertreter(AppZustand.D, q) != "???") throw new InvalidOperationException("Verlegung: offener Ursprung ohne „???“.");
            var offenNachher = Core.Vertretungsplanung.Kalenderkennzahlen.Tag(AppZustand.D, tag).Offen;
            if (offenNachher != offenVorher + 1) throw new InvalidOperationException($"Kalender: offen {offenVorher} → {offenNachher} statt +1.");
            var vf = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            // Rückfrage wie im Vorbild zeigen und fotografieren, dann per Knopf „Nein“ beantworten
            var text = Core.Vertretungsplanung.Verlegungsaufhebung.RueckfrageText(AppZustand.D, q);
            var antwort = new System.Runtime.CompilerServices.StrongBox<int?>();
            var frage = Ui.MeldungsFenster(text, VerlegungsAbfrage.Titel, MeldungsArt.Frage, new[] { "Ja", "Nein" }, 0, true, null, antwort);
            frage.StartPosition = FormStartPosition.CenterScreen;
            frage.Show(this);
            frage.Activate();
            Warten(700);
            Foto(Path.Combine(ordner, "V36_Verlegung_Rueckfrage_F.png"));
            var knoepfe = frage.Controls.Find("Knopfleiste", false).SelectMany(p => p.Controls.OfType<Button>()).Select(b => b.Text).ToList();
            if (!knoepfe.Contains("Ja") || !knoepfe.Contains("Nein") || !knoepfe.Contains("Abbrechen")) throw new InvalidOperationException("Rückfrage: Knöpfe " + string.Join("/", knoepfe));
            if ((frage.AcceptButton as Button)?.Text != "Ja") throw new InvalidOperationException("Rückfrage: Ja ist nicht vorgewählt.");
            frage.Controls.Find("Knopfleiste", false).SelectMany(p => p.Controls.OfType<Button>()).First(b => b.Text == "Nein").PerformClick();
            frage.Close();
            if (antwort.Value != 1) throw new InvalidOperationException($"Rückfrage: Antwort {antwort.Value} statt Nein.");
            // dieselbe Antwort über den Ablauf der Vertretungsliste: Nein = Entfall (mit „(Le.) nach“), Verlegung bleibt
            var auswahl = new List<string>();
            var hookVorher = Ui.AuswahlAntwort;
            try
            {
                Ui.AuswahlAntwort = (t, _) => { auswahl.Add(t); return 1; };
                var rest = VerlegungsAbfrage.VorEntfall(new[] { Ursprung() }, Aendern3);
                if (rest is null || rest.Count != 0) throw new InvalidOperationException("Nein: Zeile nicht erledigt.");
                q = Ursprung();
                if (q.Art != VertretungsArt.Entfall || q.NachStunde != ziel) throw new InvalidOperationException($"Nein: Ursprung {q.Art}, nach {q.NachStunde} statt Entfall.");
                if (!AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.Stunde == ziel && v.UnterrichtId == r.Unterricht.Id)) throw new InvalidOperationException("Nein: Verlegung fehlt.");
                if (auswahl.Count != 1 || auswahl[0] != text) throw new InvalidOperationException("Nein: Rückfragetext abweichend: " + string.Join(" | ", auswahl));
                // Entfall aufheben: wieder offener Ursprung; Abbrechen ändert nichts
                AppZustand.Doc.Aendern("Entfall aufgehoben (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.EntfallUmschalten(x, x.Vertretungen.First(v => v.Id == q.Id)));
                if (!Core.Vertretungsplanung.Vertretungen.IstOffenerUrsprung(Ursprung())) throw new InvalidOperationException("Entfall aufgehoben: Ursprung nicht wieder offen.");
                Ui.AuswahlAntwort = (_, _) => null;
                if (VerlegungsAbfrage.VorEntfall(new[] { Ursprung() }, Aendern3) is not null) throw new InvalidOperationException("Abbrechen: nicht abgebrochen.");
                if (!Core.Vertretungsplanung.Vertretungen.IstOffenerUrsprung(Ursprung())) throw new InvalidOperationException("Abbrechen: Ursprung verändert.");
                // Ja über den Stundenplan bzw. Planungsdialog (Position): Verlegung rückgängig, Stunde wieder an ihrem Platz
                Ui.AuswahlAntwort = (_, _) => 0;
                if (!VerlegungsAbfrage.VorEntfall(tag, r.Stunde, r.Unterricht.Id, Aendern3)) throw new InvalidOperationException("Ja: nicht erledigt.");
                if (AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == r.Unterricht.Id)) throw new InvalidOperationException("Ja: Verlegung nicht rückgängig gemacht.");
            }
            finally { Ui.AuswahlAntwort = hookVorher; }
            log.Add($"INFO  V36 Verlegung U{r.Unterricht.Id} {r.Stunde}. → {ziel}. Std.: Ursprung offen (Kalender offen {offenVorher} → {offenNachher}); Rückfrage „{text.Replace("\n", " / ")}“; Nein = Entfall, Abbrechen = unverändert, Ja = rückgängig");
            vf.Focus();
        }, -1);
        Schritt("V37_Kopplung_eine_Zeile", () =>
        {
            // Kopplung wie im Vorbild: eine Zeile mit allen Klassen; Lehrkraft einer Kopplung mit mehreren Zeilen (gleiches Fach, gleicher Raum) fehlt
            AppZustand.DatumSetzen(tag);
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            var kandidat = tp.Regel.Where(r => r.LehrerId is int l && l != krank.Id && !dd.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == r.Unterricht.Id))
                .GroupBy(r => (r.Unterricht.Id, r.Stunde)).Select(g => g.ToList())
                .FirstOrDefault(g => g.Count > 1 && g.Select(r => r.KlassenIds.FirstOrDefault()).Distinct().Count() > 1 && g.Select(r => (r.LehrerId, r.FachId, r.RaumId)).Distinct().Count() < g.Count);
            if (kandidat is null)
            {
                // keine passende Kopplung im Beispiel: eine anlegen (zwei Zeilen derselben Lehrkraft mit gleichem Fach und Raum)
                var r0 = tp.Regel.FirstOrDefault(r => r.LehrerId is int l && l != krank.Id && r.Unterricht.Zeilen.Count == 1 && r.KlassenIds.Count == 1 && r.RaumId.HasValue
                                                     && !dd.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == r.Unterricht.Id)
                                                     && dd.Klassen.Any(k => !r.KlassenIds.Contains(k.Id) && !tp.Stunde(r.Stunde).Any(e => e.KlassenIds.Contains(k.Id))));
                if (r0 is null) { log.Add("INFO  V37: keine Stunde für eine Kopplung gefunden"); return; }
                var k2 = dd.Klassen.First(k => !r0.KlassenIds.Contains(k.Id) && !tp.Stunde(r0.Stunde).Any(e => e.KlassenIds.Contains(k.Id)));
                AppZustand.Doc.Aendern("Kopplung (Selbsttest)", AenderungsArt.Stundenplan, x =>
                {
                    var periode = x.PeriodeAm(tag);
                    var u = (periode.Unterrichte ?? x.Unterrichte).First(y => y.Id == r0.Unterricht.Id);
                    u.Zeilen.Add(new Kopplungszeile { LehrerId = r0.LehrerId, FachId = r0.FachId, KlassenIds = { k2.Id } });
                    foreach (var p in periode.Plan.Where(p => p.UnterrichtId == u.Id)) p.Raeume = Enumerable.Repeat(p.Raeume.FirstOrDefault(), u.Zeilen.Count).ToList();
                });
                kandidat = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag).Regel.Where(r => r.Unterricht.Id == r0.Unterricht.Id && r.Stunde == r0.Stunde).ToList();
            }
            var lehrer = kandidat.GroupBy(r => (r.LehrerId, r.FachId, r.RaumId)).First(g => g.Count() > 1).Key.LehrerId!.Value;
            var abs = new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = lehrer, Von = tag, Bis = tag, StundeVon = kandidat[0].Stunde, StundeBis = kandidat[0].Stunde };
            AppZustand.Doc.Aendern("Absenz (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.AbsenzVerwaltung.Speichern(x, new[] { abs }, Array.Empty<Abwesenheit>()));
            var zeilen = AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.Stunde == kandidat[0].Stunde && v.UnterrichtId == kandidat[0].Unterricht.Id && v.LehrerId == lehrer).ToList();
            if (zeilen.Count < 2) throw new InvalidOperationException($"Kopplung: {zeilen.Count} Vertretungszeile(n) statt mehrerer.");
            if (Core.Vertretungsplanung.Vertretungen.NachKopplung(zeilen).Count != 1) throw new InvalidOperationException("Kopplung: nicht in einer Gruppe.");
            var vf = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            Warten(400);
            log.Add("INFO  V37 " + vf.SelbsttestKopplung());
            Warten(400);
            Foto(Path.Combine(ordner, "V37_Kopplung_eine_Zeile_F.png"));
        }, -1);
        Schritt("V38_Block_verschieben", () =>
        {
            // 4er-Block um zwei Stunden verschieben (z. B. 1–4 nach 3–6): nur die frei gewordenen Stunden bleiben offen („???“, „(Le.) nach“),
            // die überlappenden finden weiter statt; Rückfrage nennt den Bereich, Ja hebt den ganzen Block auf
            AppZustand.DatumSetzen(tag);
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            var n = dd.Zeitraster.StundenProTag;
            bool Frei(int l, int st) => dd.Zeitraster.Verfuegbar(tp.Tag, st) && !tp.Stunde(st).Any(e => e.LehrerIds.Contains(l)) && !Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, l, tag, st);
            var wahl = dd.Lehrer.Where(l => l.Id != krank.Id && !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id && a.Von <= tag && a.Bis >= tag))
                .SelectMany(l => Enumerable.Range(1, Math.Max(0, n - 5)).Where(st => Enumerable.Range(st, 6).All(x => Frei(l.Id, x))).Select(st => (L: l.Id, S: st))).FirstOrDefault();
            if (wahl.L == 0) { log.Add("INFO  V38: keine Lehrkraft mit sechs freien Stunden in Folge"); return; }
            var (lehrer, s0) = wahl;
            var uid = 0;
            AppZustand.Doc.Aendern("4er-Block (Selbsttest)", AenderungsArt.Stundenplan, x =>
            {
                var periode = x.PeriodeAm(tag);
                var u = new Unterricht { Id = x.NeueId(), Wochenstunden = 4 };
                u.Zeilen.Add(new Kopplungszeile { LehrerId = lehrer, FachId = x.Faecher.First().Id });
                (periode.Unterrichte ?? x.Unterrichte).Add(u);
                for (var i = 0; i < 4; i++) periode.Plan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tp.Tag, Stunde = s0 + i, Raeume = new List<int?> { null } });
                uid = u.Id;
            });
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Lehrer, lehrer, false));
            Warten(300);
            var offenVorher = Core.Vertretungsplanung.Kalenderkennzahlen.Tag(AppZustand.D, tag).Offen;
            AppZustand.Doc.Aendern("Block verlegen (4 Stunden)", AenderungsArt.Vertretung, x =>
            {
                var a = Core.Vertretungsplanung.Tagesverlegung.Analysieren(x, tag, s0, uid, null, 4, tag, s0 + 2);
                if (a.Schritte.Count != 4) throw new InvalidOperationException($"Block: {a.Schritte.Count} Stunden statt 4.");
                Core.Vertretungsplanung.Tagesverlegung.Ausfuehren(x, a, Core.Vertretungsplanung.VerlegeModus.Verlegen, AppZustand.Benutzer);
            });
            var zeilen = AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.UnterrichtId == uid).OrderBy(v => v.Stunde).ToList();
            var stunden = string.Join(",", zeilen.Select(v => v.Stunde));
            if (stunden != $"{s0},{s0 + 1},{s0 + 4},{s0 + 5}") throw new InvalidOperationException($"Block: Zeilen in den Stunden {stunden}.");
            if (!zeilen.Take(2).All(Core.Vertretungsplanung.Vertretungen.IstOffenerUrsprung)) throw new InvalidOperationException("Block: frei gewordene Stunden nicht offen.");
            var offenNachher = Core.Vertretungsplanung.Kalenderkennzahlen.Tag(AppZustand.D, tag).Offen;
            if (offenNachher != offenVorher + 2) throw new InvalidOperationException($"Kalender: offen {offenVorher} → {offenNachher} statt +2.");
            var umfang = Core.Vertretungsplanung.Tagesverlegung.Blockumfang(Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag), s0 + 4, 2, uid, null);
            if (umfang != (s0 + 2, 4)) throw new InvalidOperationException($"Block zum Ziehen: {umfang} statt ({s0 + 2}, 4).");
            var text = Core.Vertretungsplanung.Verlegungsaufhebung.RueckfrageText(AppZustand.D, zeilen[0]);
            if (!text.Contains($"/ {s0}-{s0 + 1} -> ") || !text.Contains($"/ {s0 + 4}-{s0 + 5}")) throw new InvalidOperationException("Rückfrage ohne Bereich: " + text.Replace("\n", " / "));
            Warten(500);
            Foto(Path.Combine(ordner, "V38_Block_verschieben_F.png"));
            bool Aendern4(string t, AenderungsArt art, Action<Schuldatei> a) { AppZustand.Doc.Aendern(t, art, a); return true; }
            var hookVorher = Ui.AuswahlAntwort;
            try
            {
                Ui.AuswahlAntwort = (_, _) => 0;
                if (!VerlegungsAbfrage.VorEntfall(tag, s0 + 1, uid, Aendern4)) throw new InvalidOperationException("Ja: nicht erledigt.");
            }
            finally { Ui.AuswahlAntwort = hookVorher; }
            if (AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == uid)) throw new InvalidOperationException("Ja: Block nicht ganz aufgehoben.");
            log.Add($"INFO  V38 Block U{uid} {s0}-{s0 + 3} → {s0 + 2}-{s0 + 5}: offen {offenVorher} → {offenNachher}; Rückfrage „{text.Replace("\n", " / ")}“; Ja = ganzer Block zurück");
            // Beispielunterricht wieder entfernen
            AppZustand.Doc.Aendern("4er-Block entfernen (Selbsttest)", AenderungsArt.Stundenplan, x =>
            {
                var periode = x.PeriodeAm(tag);
                periode.Plan.RemoveAll(p => p.UnterrichtId == uid);
                (periode.Unterrichte ?? x.Unterrichte).RemoveAll(u => u.Id == uid);
            });
            sp.Focus();
        }, -1);
        // Vorbild-Bilder 342–344: parallele Stunden als gleich breite Teilfelder nebeneinander, je mit eigenem Rahmen
        Schritt("V39_Parallele_Bloecke", () =>
        {
            ModusFuerBild(true);
            AppZustand.DatumSetzen(tag);
            var sicherung = Dokument.Klonen(AppZustand.D);
            var dd = Dokument.Klonen(AppZustand.D);
            var per = dd.PeriodeAm(tag);
            var regel = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, tag);
            var n = Math.Min(8, dd.Zeitraster.StundenProTag);
            var tagIdx = Kalender.TagIndex(dd, tag);
            int Anzahl(int k, int s) => regel.Count(r => r.Stunde == s && r.KlassenIds.Contains(k));
            var klasse = dd.Klassen.Select(k => k.Id).FirstOrDefault(k => !dd.Vertretungen.Any(v => v.Datum == tag && v.KlassenIds.Contains(k))
                && Enumerable.Range(1, n).Count(s => Anzahl(k, s) == 1) >= 5
                && Enumerable.Range(1, n - 1).Any(s => Anzahl(k, s) == 1 && Anzahl(k, s + 1) == 1));
            if (klasse == 0) { log.Add("INFO  V39: keine geeignete Klasse"); return; }
            var belegt = Enumerable.Range(1, n).Where(s => Anzahl(klasse, s) == 1).ToList();
            var h2 = belegt.First(s => belegt.Contains(s + 1));
            var h1 = belegt.First(s => s != h2 && s != h2 + 1);
            var h4 = belegt.Last(s => s != h2 && s != h2 + 1 && s != h1);
            bool Frei(int l, params int[] st) => !regel.Any(r => r.LehrerId == l && st.Contains(r.Stunde)) && !Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, l, tag, st[0]);
            var la = dd.Lehrer.First(l => Frei(l.Id, h1, h4)).Id;
            var lb = dd.Lehrer.First(l => l.Id != la && Frei(l.Id, h2, h2 + 1)).Id;
            var lc = dd.Lehrer.First(l => l.Id != la && l.Id != lb && Frei(l.Id, h2)).Id;
            var faecher = dd.Faecher.Where(f => !f.Bereitschaft && f.Kurzname.Length is >= 1 and <= 2).Select(f => f.Id).ToList();
            Unterricht Neu(int lehrer, int fach, params int[] stunden)
            {
                var u = new Unterricht { Id = dd.NeueId(), Wochenstunden = stunden.Length };
                u.Zeilen.Add(new Kopplungszeile { LehrerId = lehrer, FachId = fach, KlassenIds = new() { klasse } });
                (per.Unterrichte ?? dd.Unterrichte).Add(u);
                foreach (var s in stunden) per.Plan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tagIdx, Stunde = s, Raeume = new List<int?> { null } });
                return u;
            }
            var ua = Neu(la, faecher[0], h1, h4);
            var ub = Neu(lb, faecher[Math.Min(1, faecher.Count - 1)], h2, h2 + 1);
            Vertretung V(Unterricht u, int s, int? vertreter) => new()
            {
                Id = dd.NeueId(), Datum = tag, Stunde = s, Art = VertretungsArt.Vertretung, Quelle = VertretungsQuelle.Manuell, UnterrichtId = u.Id, ZeilenIndex = 0,
                LehrerId = u.Zeilen[0].LehrerId, VertreterId = vertreter, FachId = u.Zeilen[0].FachId, KlassenIds = new() { klasse },
            };
            var offen = V(ua, h1, null);
            dd.Vertretungen.Add(offen);
            dd.Vertretungen.Add(V(ub, h2, lc));
            AppZustand.Setzen(new Dokument(dd), false);
            try
            {
                AppZustand.VertretungWaehlen(AppZustand.D.Vertretungen.FirstOrDefault(v => v.Id == offen.Id));
                foreach (var (name, klein, groesse) in new[] { ("V39_Parallel_klein", true, new Size(272, 567)), ("V39b_Parallel_gross", false, new Size(760, 560)) })
                {
                    var f = StundenplanFenster.Neu(ElementTyp.Klasse, klasse, false, klein);
                    f.WindowState = FormWindowState.Normal;
                    f.Bounds = new Rectangle(klein ? 100 : 380, 0, groesse.Width, groesse.Height);
                    Warten(300);
                    f.Plan.MarkierterUnterricht = ua.Id;
                    f.Plan.TagesAuswaehlen(tag, h1, ua.Id, offen.Id);
                    Warten(300);
                    f.Plan.Refresh();
                    Vergleich(name, f, groesse);
                    // Geometrie: gleichzeitige Felder nebeneinander, gleich breit (±1), getrennt durch genau eine Rasterlinie, ohne Überlappung
                    var felder = f.Plan.GezeichneteTagesfelder.Where(x => x.Tag == tagIdx).ToList();
                    var fehler = new List<string>();
                    foreach (var a in felder.Where(x => x.Spuren > 1))
                        foreach (var b in felder.Where(x => x.Spuren > 1 && x.Spur == a.Spur + 1 && x.Start <= a.Start + a.Laenge - 1 && a.Start <= x.Start + x.Laenge - 1))
                        {
                            if (a.Bereich.IntersectsWith(b.Bereich)) fehler.Add($"Felder U{a.UnterrichtId}/U{b.UnterrichtId} überlappen");
                            if (b.Bereich.X - a.Bereich.Right != 1) fehler.Add($"Abstand U{a.UnterrichtId}|U{b.UnterrichtId} {b.Bereich.X - a.Bereich.Right} statt 1 Pixel Linie");
                            if (Math.Abs(a.Bereich.Width - b.Bereich.Width) > 1) fehler.Add($"Breiten {a.Bereich.Width}/{b.Bereich.Width}");
                        }
                    // Bildpunkte: Trennlinie schwarz über die ganze Feldhöhe, Auswahlrahmen innerhalb des linken Teilfelds
                    var sel = felder.FirstOrDefault(x => x.UnterrichtId == ua.Id && x.Start == h1);
                    var r = f.Plan.RectangleToScreen(f.Plan.ClientRectangle);
                    using (var bmp = new Bitmap(r.Width, r.Height))
                    {
                        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                        if (sel.Spuren > 1)
                        {
                            var b = sel.Bereich;
                            var x = sel.Spur == 0 ? b.Right : b.X - 1;
                            var schwarz = Enumerable.Range(b.Y, b.Height).Count(y => y < bmp.Height && x < bmp.Width && bmp.GetPixel(x, y).GetBrightness() < 0.2f);
                            if (schwarz < b.Height - 1) fehler.Add($"Trennlinie nur {schwarz}/{b.Height} Pixel schwarz");
                            var ecke = bmp.GetPixel(b.X + 1, b.Y + 1);
                            log.Add($"MASS  {name}: Teilfeld {b}, Spur {sel.Spur}/{sel.Spuren}, Rahmenpixel {ecke.R},{ecke.G},{ecke.B}");
                        }
                        else fehler.Add($"gewählte Stunde {h1}. ohne parallele Spur ({sel.Spuren})");
                    }
                    log.Add($"MASS  {name}: {string.Join(" | ", felder.Where(x => x.Spuren > 1 || x.Stapelanzahl > 1).Select(x => $"U{x.UnterrichtId} {x.Start}+{x.Laenge} Spur {x.Spur}/{x.Spuren} Stapel {x.Stapel}/{x.Stapelanzahl} {x.Status} {x.Bereich}"))}");
                    if (fehler.Count > 0) log.Add($"FEHLER {name}: {string.Join("; ", fehler.Distinct())}");
                }
                log.Add($"INFO  V39 Klasse {dd.Klassen.First(k => k.Id == klasse).Kurzname}: parallel {h1}. (offen, gewählt) und {h4}., Block {h2}.–{h2 + 1}. (vertreten/regulär)");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.VertretungWaehlen(null);
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        // Mausrad über der geschlossenen Elementauswahl eines Plans: je Rastung genau ein Element weiter (und genau ein Planaufbau)
        Schritt("V40_Mausrad_Elementauswahl", () =>
        {
            ModusFuerBild(true);
            var f = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, true);
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(100, 0, 272, 567);
            Warten(400);
            var cb = f.ElementAuswahl;
            var fehler = new List<string>();
            void Rad(Control c, int delta)
            {
                var p = c.PointToScreen(new Point(c.Width / 2, c.Height / 2));
                SendMessage(c.Handle, 0x020A, (IntPtr)(delta << 16), (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)));
                Warten(150);
            }
            var start = cb.SelectedIndex;
            var l0 = f.Ladungen;
            for (var i = 0; i < 3; i++) Rad(cb, -120);
            if (cb.SelectedIndex != start + 3) fehler.Add($"3 Rastungen nach unten: Index {start} → {cb.SelectedIndex} statt {start + 3}");
            if (f.Ladungen - l0 != 3) fehler.Add($"3 Rastungen: {f.Ladungen - l0} Planaufbauten statt 3");
            Rad(cb, 120);
            if (cb.SelectedIndex != start + 2) fehler.Add($"1 Rastung nach oben: Index {cb.SelectedIndex} statt {start + 2}");
            // feines Rad (halbe Rastungen): erst zwei halbe ergeben einen Schritt
            var l1 = f.Ladungen;
            Rad(cb, 60);
            var nachHalb = cb.SelectedIndex;
            Rad(cb, 60);
            if (nachHalb != start + 2 || cb.SelectedIndex != start + 1 || f.Ladungen - l1 != 1) fehler.Add($"halbe Rastungen: {nachHalb}/{cb.SelectedIndex}, {f.Ladungen - l1} Aufbauten");
            if (cb.DroppedDown) fehler.Add("Liste wurde geöffnet");
            // echtes Mausrad (Eingabe des Systems) über der Auswahl
            var l2 = f.Ladungen;
            var vor = cb.SelectedIndex;
            Cursor.Position = cb.PointToScreen(new Point(cb.Width / 2, cb.Height / 2));
            Warten(100);
            mouse_event(0x0800, 0, 0, -120, UIntPtr.Zero);
            Warten(400);
            log.Add($"INFO  V40 Systemrad: Index {vor} → {cb.SelectedIndex}, Aufbauten {f.Ladungen - l2}");
            if (cb.SelectedIndex != vor + 1 || f.Ladungen - l2 != 1) fehler.Add($"Systemrad: Index {vor} → {cb.SelectedIndex}, {f.Ladungen - l2} Aufbauten");
            // dasselbe Verhalten in jeder Auswahlliste (hier die Formatauswahl): je Rastung ein Eintrag, zurück mit der Gegenrichtung
            var fmt = f.FormatAuswahl;
            var fIndex = fmt.SelectedIndex;
            // (nur Formate, nie Trenner oder Befehle wie „Neues Format…“)
            var formate = fmt.Items.Cast<object>().Select((o, i) => (o, i)).Where(x => x.o is string).Select(x => x.i).ToList();
            var fSchritt = formate.Any(i => i > fIndex) ? 1 : -1;
            Rad(fmt, -120 * fSchritt);
            var fErwartet = formate.Count > 1 ? (fSchritt > 0 ? formate.First(i => i > fIndex) : formate.Last(i => i < fIndex)) : fIndex;
            if (fmt.SelectedIndex != fErwartet) fehler.Add($"Formatauswahl: Mausrad {fIndex} → {fmt.SelectedIndex} statt {fErwartet}");
            if (fmt.SelectedItem is not string) fehler.Add("Formatauswahl: Mausrad wählt einen Befehl");
            Rad(fmt, 120 * fSchritt);
            if (fmt.SelectedIndex != fIndex) fehler.Add($"Formatauswahl: Mausrad zurück {fmt.SelectedIndex} statt {fIndex}");
            log.Add($"INFO  V40 Elementauswahl {start} → {cb.SelectedIndex} ({cb.Text}), Planaufbauten {f.Ladungen - l0}");
            Vergleich("V40_Mausrad_Elementauswahl", f, new Size(272, 120));
            if (fehler.Count > 0) log.Add($"FEHLER V40: {string.Join("; ", fehler)}");
        }, -1);
        // Meldung wie Bild 345 (Information nach der Übertragung): Titel passend zur Art, kein doppelter Schatten, × wie in den Arbeitsfenstern
        Schritt("V41_Meldung_Information", () =>
        {
            ModusFuerBild(true);
            var m = Ui.MeldungsFenster("Die Datenübertragung nach UntPlanWeb war erfolgreich.", "UntPlan - Frage", MeldungsArt.Info, new[] { "OK" }, 0, false, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            m.StartPosition = FormStartPosition.Manual;
            m.Location = new Point(300, 200);
            m.Show(this);
            m.Activate();
            Warten(700);
            m.Refresh();
            if (m.Text != "UntPlan - Hinweis") log.Add($"FEHLER V41: Titel der Information „{m.Text}“");
            var stil = GetClassLongPtr(m.Handle, -26).ToInt64();
            if ((stil & 0x20000) != 0) log.Add("FEHLER V41: Meldung mit zusätzlichem Klassenschatten (doppelter Schatten rechts unten)");
            var r = new Rectangle(m.Left - 16, m.Top - 16, m.Width + 32, m.Height + 32);
            using (var bmp = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, "V41_Meldung_Information_F.png"), System.Drawing.Imaging.ImageFormat.Png);
                // Schatten rechts und unten gleich stark wie links/oben (kein harter Klassenschatten)
                int Hell(int x, int y) { var c = bmp.GetPixel(x, y); return (c.R + c.G + c.B) / 3; }
                log.Add($"MASS  V41: Rand außen links {Hell(12, r.Height / 2)}, rechts {Hell(r.Width - 13, r.Height / 2)}, oben {Hell(r.Width / 2, 12)}, unten {Hell(r.Width / 2, r.Height - 13)}");
            }
            m.Close();
            // dieselbe Frage wie im Vorbild-Bild 326 (Text, Knöpfe), für den Bildpunktvergleich
            var q = Ui.MeldungsFenster("Verlegung rückgängig?\n\nSeiKa\n1.9. / 1 -> 1.9. / 7\n\nJa = Verlegung/Tausch wird rückgängig gemacht\nNein = Stunde wird auf Entfall gesetzt",
                "UntPlan - Frage", MeldungsArt.Frage, new[] { "Ja", "Nein" }, 0, true, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            q.StartPosition = FormStartPosition.Manual;
            q.Location = new Point(300, 200);
            q.Show(this);
            q.Activate();
            Warten(700);
            q.Refresh();
            var rq = new Rectangle(q.Left - 88, q.Top - 40, 496, 361);
            using (var bmp = new Bitmap(rq.Width, rq.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(rq.Location, Point.Empty, rq.Size);
                bmp.Save(Path.Combine(ordner, "V41b_Meldung_Frage_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            log.Add($"MASS  V41b: Größe {q.Width} × {q.Height} (Vorbild 341 × 258)");
            q.Close();
        }, -1);
        // Bereitschaft ausblenden, wenn die Lehrkraft in dieser Stunde nun eine Stunde hat (z. B. als Vertretung eingesetzt)
        Schritt("V42_Bereitschaft_ausgeblendet", () =>
        {
            ModusFuerBild(true);
            AppZustand.DatumSetzen(tag);
            var sicherung = Dokument.Klonen(AppZustand.D);
            var dd = Dokument.Klonen(AppZustand.D);
            var regel = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, tag);
            // Kandidaten: Bereitschaften des Testtags, in deren Stunde eine andere Lehrkraft eine vertretbare Klassenstunde hat. Welche davon im
            // Wochenplan sichtbar ist, hängt vom Wochentag des Laufs ab; geprüft wird die erste sichtbare.
            bool Vertretbar(Core.Vertretungsplanung.RegelStunde x, Core.Vertretungsplanung.RegelStunde r) => x.Stunde == r.Stunde && x.LehrerId.HasValue && x.LehrerId != r.LehrerId
                && x.Unterricht.Zeilen.Count == 1 && x.KlassenIds.Count > 0 && !Core.Vertretungsplanung.Vertretungen.IstBereitschaftsfach(dd, x.FachId);
            var kandidaten = regel.Where(r => r.LehrerId.HasValue && Core.Vertretungsplanung.Vertretungen.IstBereitschaftsfach(dd, r.FachId) && regel.Any(x => Vertretbar(x, r)))
                .OrderBy(r => r.Stunde).ToList();
            if (kandidaten.Count is 0) { log.Add("INFO  V42: keine Bereitschaft gefunden"); return; }
            AppZustand.Setzen(new Dokument(dd), false);
            try
            {
                var tagSpalte = Kalender.TagIndex(dd, tag);
                var ber = kandidaten[0];
                int Bereitschaften(StundenplanFenster f) { f.Plan.Refresh(); return f.Plan.GezeichneteTagesfelder.Count(x => x.Tag == tagSpalte && x.UnterrichtId == ber.Unterricht.Id && x.Start <= ber.Stunde && x.Start + x.Laenge > ber.Stunde); }
                StundenplanFenster f = null!;
                var vorher = 0;
                var geprueft = new List<string>();
                foreach (var k in kandidaten.Take(8))
                {
                    ber = k;
                    f = StundenplanFenster.Neu(ElementTyp.Lehrer, ber.LehrerId!.Value, false, true);
                    f.WindowState = FormWindowState.Normal;
                    f.Bounds = new Rectangle(100, 0, 272, 567);
                    Warten(400);
                    vorher = Bereitschaften(f);
                    geprueft.Add($"{dd.Lehrer.First(l => l.Id == ber.LehrerId).Kurzname} {ber.Stunde}.: {vorher}");
                    if (vorher > 0) break;
                    f.Close();
                }
                if (vorher == 0) { log.Add($"FEHLER V42: keine Bereitschaft im Wochenplan sichtbar (Tag {tagSpalte}; {string.Join(", ", geprueft)})"); return; }
                var andere = regel.First(x => Vertretbar(x, ber));
                AppZustand.Doc.Aendern("Bereitschaft als Vertretung (Selbsttest)", AenderungsArt.Vertretung, x => x.Vertretungen.Add(new Vertretung
                {
                    Id = x.NeueId(), Datum = tag, Stunde = ber.Stunde, Art = VertretungsArt.Vertretung, Quelle = VertretungsQuelle.Manuell, UnterrichtId = andere.Unterricht.Id,
                    ZeilenIndex = 0, LehrerId = andere.LehrerId, VertreterId = ber.LehrerId, FachId = andere.FachId, KlassenIds = andere.KlassenIds.ToList(),
                }));
                Warten(400);
                var nachher = Bereitschaften(f);
                Vergleich("V42_Bereitschaft_ausgeblendet", f, new Size(272, 567));
                log.Add($"INFO  V42 {dd.Lehrer.First(l => l.Id == ber.LehrerId).Kurzname} {ber.Stunde}. Stunde: Bereitschaft vorher {vorher}, nach der Vertretung {nachher}");
                if (vorher == 0 || nachher != 0) log.Add($"FEHLER V42: Bereitschaft vorher {vorher}, nachher {nachher} (erwartet sichtbar, dann ausgeblendet)");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        // stehender Kopf: über dem Tageskopf keine Reste (Spaltenlinien) nach Scrollen und schmalerem Fenster
        Schritt("V43_Kopf_ohne_Reste", () =>
        {
            ModusFuerBild(true);
            var fehler = new List<string>();
            foreach (var klein in new[] { true, false })
            {
                var f = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false, klein);
                f.WindowState = FormWindowState.Normal;
                f.Bounds = new Rectangle(100, 0, klein ? 272 : 700, klein ? 567 : 520);
                Warten(300);
                var rahmen = f.PlanRahmenSteuerelement;
                void Pruefen(string schritt)
                {
                    Warten(250);
                    f.Refresh();
                    var p = f.Plan;
                    var (dx, dy) = p.Fixversatz;
                    if (dy != Math.Max(0, -p.Top) || dx != Math.Max(0, -p.Left)) fehler.Add($"{(klein ? "klein" : "groß")} {schritt}: Kopf bei {dx}/{dy}, Plan bei {p.Left}/{p.Top}");
                    var r = rahmen.RectangleToScreen(rahmen.ClientRectangle);
                    var breite = Math.Min(r.Width, p.Right) - 2;
                    if (breite < 10 || p.Top > 0) return;
                    using var bmp = new Bitmap(breite, 3);
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, bmp.Size);
                    // oberste Zeile: durchgehende schwarze Rahmenlinie des Plans (keine hellen Lücken mit Spaltenlinien darüber)
                    var hell = Enumerable.Range(0, breite).Count(x => bmp.GetPixel(x, 0).GetBrightness() > 0.3f);
                    if (hell > 2) fehler.Add($"{(klein ? "klein" : "groß")} {schritt}: über dem Kopf {hell} helle Bildpunkte statt Rahmenlinie");
                }
                Pruefen("Start");
                f.SelbsttestScrollen(0, 80); Pruefen("senkrecht gescrollt");
                f.SelbsttestScrollen(90, 80); Pruefen("quer gescrollt");
                f.Bounds = new Rectangle(100, 0, klein ? 180 : 260, klein ? 567 : 520); Pruefen("schmaler");
                f.SelbsttestScrollen(200, 0); Pruefen("schmal gescrollt");
                f.Bounds = new Rectangle(100, 0, klein ? 272 : 700, klein ? 300 : 900); Pruefen("niedriger/höher");
                f.SelbsttestScrollen(0, 0); Pruefen("zurück");
                if (!klein) Vergleich("V43_Kopf_ohne_Reste", f, new Size(700, 300));
                f.Close();
            }
            if (fehler.Count > 0) log.Add($"FEHLER V43: {string.Join("; ", fehler)}");
        }, -1);
        // Hochauflösende Darstellung: DPI-Modus des Prozesses protokollieren und gleiche Inhalte auf verschiedenen Zeichenwegen
        // (direkt, doppelt gepuffert, GDI+, Knopf) in echten Bildschirmpunkten aufnehmen – bei 125/150 % zeigt sich, was unscharf wird
        Schritt("V44_Hochaufloesung", () =>
        {
            var monitor = MonitorFromWindow(Handle, 2);
            GetDpiForMonitor(monitor, 0, out var mx, out _);
            var bewusst = GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext());
            log.Add($"INFO  V44 DPI: System {GetDpiForSystem()}, Monitor {mx}, Fenster {GetDpiForWindow(Handle)}, DeviceDpi {DeviceDpi}, Modus {Application.HighDpiMode}, Bewusstsein {bewusst}");
            var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(560, 140), BackColor = Color.White, ShowInTaskbar = false };
            for (var i = 0; i < 4; i++) f.Controls.Add(new DpiProbe(i) { Bounds = new Rectangle(4 + i * 138, 4, 134, 90) });
            var knopf = new Button { Text = "OK", FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(4, 100, 88, 26), Font = Ui.Schrift, BackColor = Ui.StandardKnopfFlaeche };
            Ui.StandardKnopf(knopf);
            f.Controls.Add(knopf);
            f.Controls.Add(new Label { Text = "Beschriftung Stundenplan", Bounds = new Rectangle(100, 104, 200, 18), Font = Ui.Schrift });
            f.Show(this);
            Warten(600);
            f.Refresh();
            var faktor = mx / 96f;
            var logisch = f.Bounds;
            var vorher = SetThreadDpiAwarenessContext((IntPtr)(-4));
            try
            {
                var r = new Rectangle((int)(logisch.X * faktor), (int)(logisch.Y * faktor), (int)Math.Ceiling(logisch.Width * faktor), (int)Math.Ceiling(logisch.Height * faktor));
                using var bmp = new Bitmap(r.Width, r.Height);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, "V44_Hochaufloesung_F.png"), System.Drawing.Imaging.ImageFormat.Png);
                // Schärfe je Feld: Anteil der Zwischentöne an allen nicht weißen Bildpunkten (scharf gezeichnet: wenige Zwischentöne)
                var namen = new[] { "direkt", "doppelt gepuffert", "GDI+", "eigener Puffer" };
                for (var i = 0; i < 4; i++)
                {
                    var feld = new Rectangle((int)((4 + i * 138) * faktor), (int)(4 * faktor), (int)(134 * faktor), (int)(90 * faktor));
                    int dunkel = 0, zwischen = 0;
                    for (var x = feld.Left; x < Math.Min(feld.Right, bmp.Width); x++)
                        for (var y = feld.Top; y < Math.Min(feld.Bottom, bmp.Height); y++)
                        {
                            var h = bmp.GetPixel(x, y).GetBrightness();
                            if (h < 0.25f) dunkel++;
                            else if (h < 0.9f) zwischen++;
                        }
                    log.Add($"MASS  V44 {namen[i]}: dunkel {dunkel}, Zwischentöne {zwischen}, Anteil {(dunkel + zwischen == 0 ? 0 : 100 * zwischen / (dunkel + zwischen))} %");
                }
            }
            finally { SetThreadDpiAwarenessContext(vorher); }
            f.Close();
        }, -1);
        Schritt("V16_Einzelstunden", () =>
        {
            // Vertretungs- und Änderungsstunden sind Einzelstunden: Lehrkraft einer Doppelstunde abwesend → zwei Zeilen mit eigener Stunde,
            // jede einzeln (auch mit verschiedenen Lehrkräften) zu besetzen; im Klassenplan je Stunde ein eigenes Feld, gezogen wird der Block
            AppZustand.DatumSetzen(tag);
            var sicherung = Dokument.Klonen(AppZustand.D);
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            var n = dd.Zeitraster.StundenProTag;
            bool LehrerFrei(int l, int st) => dd.Zeitraster.Verfuegbar(tp.Tag, st) && !tp.Stunde(st).Any(e => e.LehrerIds.Contains(l)) && !Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, l, tag, st);
            bool KlasseFrei(int k, int st) => !tp.Stunde(st).Any(e => e.KlassenIds.Contains(k)) && !Core.Vertretungsplanung.Absenzen.KlasseAbwesend(dd, k, tag, st);
            var ohneAbsenz = dd.Lehrer.Where(l => l.Id != krank.Id && !l.Ignorieren && !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id && a.Von <= tag && a.Bis >= tag)).ToList();
            var wahl = ohneAbsenz.SelectMany(l => Enumerable.Range(1, Math.Max(0, n - 1)).Where(st => LehrerFrei(l.Id, st) && LehrerFrei(l.Id, st + 1))
                    .SelectMany(st => dd.Klassen.Where(k => KlasseFrei(k.Id, st) && KlasseFrei(k.Id, st + 1)).Take(1).Select(k => (L: l.Id, K: k.Id, S: st))))
                .FirstOrDefault();
            if (wahl.L == 0) { log.Add("INFO  V16: keine Lehrkraft und Klasse mit zwei freien Stunden in Folge"); return; }
            var (lehrer, klasse, s0) = wahl;
            try
            {
                var uid = 0;
                AppZustand.Doc.Aendern("Doppelstunde (Selbsttest)", AenderungsArt.Stundenplan, x =>
                {
                    var periode = x.PeriodeAm(tag);
                    var u = new Unterricht { Id = x.NeueId(), Wochenstunden = 2 };
                    u.Zeilen.Add(new Kopplungszeile { LehrerId = lehrer, FachId = x.Faecher.First().Id, KlassenIds = { klasse } });
                    (periode.Unterrichte ?? x.Unterrichte).Add(u);
                    for (var i = 0; i < 2; i++) periode.Plan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tp.Tag, Stunde = s0 + i, Raeume = new List<int?> { null } });
                    uid = u.Id;
                });
                var abs = new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = lehrer, Von = tag, Bis = tag, StundeVon = s0, StundeBis = s0 + 1 };
                AppZustand.Doc.Aendern("Absenz (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.AbsenzVerwaltung.Speichern(x, new[] { abs }, Array.Empty<Abwesenheit>()));
                var zeilen = AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.UnterrichtId == uid).OrderBy(v => v.Stunde).ToList();
                if (zeilen.Count != 2 || zeilen[0].Stunde != s0 || zeilen[1].Stunde != s0 + 1 || !zeilen.All(v => v.Offen))
                    throw new InvalidOperationException($"Absenz über die Doppelstunde: {zeilen.Count} Zeile(n) ({string.Join(",", zeilen.Select(v => $"{v.Stunde}:{v.Art}"))}) statt zwei offener.");
                var vf = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
                Warten(300);
                List<VertretungenFenster.SelbsttestZeile> Liste() => vf.SelbsttestZeilen(tag).Where(z => z.V.UnterrichtId == uid).ToList();
                var offen = Liste();
                if (offen.Count != 2) throw new InvalidOperationException($"Liste: {offen.Count} Zeile(n) für die Doppelstunde statt zwei.");
                if (offen[0].Werte["Std"] == offen[1].Werte["Std"] || offen.Any(z => z.Werte["Std"].Contains('-')))
                    throw new InvalidOperationException($"Liste: Stunden „{offen[0].Werte["Std"]}“ und „{offen[1].Werte["Std"]}“ statt je einer Stunde.");
                // jede Stunde mit einer anderen Lehrkraft besetzen
                var vertreter = ohneAbsenz.Where(l => l.Id != lehrer).Where(l => LehrerFrei(l.Id, s0) && LehrerFrei(l.Id, s0 + 1)).Select(l => l.Id).Take(2).ToList();
                if (vertreter.Count < 2) throw new InvalidOperationException("Keine zwei freien Lehrkräfte für die Vertretung.");
                AppZustand.Doc.Aendern("Vertretung (Selbsttest)", AenderungsArt.Vertretung, x =>
                {
                    var z = x.Vertretungen.Where(v => v.Datum == tag && v.UnterrichtId == uid).OrderBy(v => v.Stunde).ToList();
                    Core.Vertretungsplanung.Vertretungen.VertreterSetzen(x, z[0], vertreter[0]);
                    Core.Vertretungsplanung.Vertretungen.VertreterSetzen(x, z[1], vertreter[1]);
                });
                Warten(300);
                var besetzt = Liste();
                var namen = besetzt.Select(z => z.Werte["Vertreter"]).ToList();
                if (besetzt.Count != 2 || namen.Distinct().Count() != 2 || namen.Any(t => t is "" or "???"))
                    throw new InvalidOperationException($"Liste nach dem Besetzen: {besetzt.Count} Zeile(n), Vertreter {string.Join(",", namen)}.");
                Vergleich("V16_Einzelstunden_Liste", vf, new Size(1100, 420));
                // Klassenplan (tagesaktuell): je Stunde ein eigenes Feld, der Block bleibt zum Ziehen zusammen
                AlleSchliessen();
                var sp = StundenplanFenster.Neu(ElementTyp.Klasse, klasse, false);
                sp.WindowState = FormWindowState.Normal;
                sp.Bounds = new Rectangle(0, 0, 640, 560);
                Warten(500);
                var felder = sp.Plan.SelbsttestTagesfelder().Where(f => f.Tag == Kalender.TagIndex(AppZustand.D, tag) && f.UnterrichtId == uid).ToList();
                if (felder.Count != 2 || felder.Any(f => f.Laenge != 1))
                    throw new InvalidOperationException($"Plan: Felder der Doppelstunde {string.Join(", ", felder.Select(f => $"{f.Start}+{f.Laenge}"))} statt zweier Einzelfelder.");
                if (felder.Any(f => f.Ziehlaenge != 2)) log.Add($"INFO  V16 Ziehblock: {string.Join(",", felder.Select(f => f.Ziehlaenge))}");
                Vergleich("V16_Einzelstunden_Plan", sp, new Size(640, 560));
                log.Add($"INFO  V16 U{uid} Stunden {s0}-{s0 + 1}: Liste Std {string.Join(" / ", besetzt.Select(z => z.Werte["Std"]))}, Vertreter {string.Join(" / ", namen)}; Plan {felder.Count} Einzelfelder, Ziehblock {felder[0].Ziehlaenge}");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        Schritt("V17_Kombisuche", () =>
        {
            // Auswahllisten: tippen zeigt den besten Vorschlag (beginnt mit, dann enthält; Kurz- und Langname), Enter übernimmt genau einmal
            // (Plan lädt erst dann), Esc stellt her – Elementauswahl (Eingabefeld) und selbst gezeichnete Formatauswahl (Tippsuche)
            var klassen = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Klasse).ToList();
            if (klassen.Count < 3) { log.Add("INFO  V17: zu wenige Klassen"); return; }
            var start = klassen[^1];
            var sp = StundenplanFenster.Neu(ElementTyp.Klasse, start.Id, false);
            sp.WindowState = FormWindowState.Normal;
            sp.Bounds = new Rectangle(0, 0, 640, 520);
            Warten(500);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            var cb = sp.SelbsttestAuswahl;
            cb.Focus();
            Warten(60);
            Steuerelemente.Auswahlbreite.Vereinheitlichen(cb);
            Warten(60);
            if (cb.DropDownStyle != ComboBoxStyle.DropDown) throw new InvalidOperationException($"Elementauswahl ohne Eingabefeld ({cb.DropDownStyle}).");
            // Suchtext: „6“, sonst die Ziffer bzw. der Anfang einer anderen Klasse
            var suche = klassen.Any(k => k.Kurzname.Contains('6')) ? "6" : klassen[1].Kurzname[..1];
            const StringComparison ci = StringComparison.CurrentCultureIgnoreCase;
            var erwartet = klassen.FirstOrDefault(k => k.Kurzname.StartsWith(suche, ci)) ?? klassen.First(k => k.Kurzname.Contains(suche, ci));
            var geaendert = 0;
            var bestaetigt = 0;
            // gezählt werden Wertwechsel, die das Fenster sieht (das Neuladen der Liste im Fenster selbst meldet dieselbe Auswahl erneut)
            var letzter = cb.Text;
            void Geaendert(object? s, EventArgs e)
            {
                if (cb.SelectedIndex < 0) return;
                var t = cb.GetItemText(cb.SelectedItem) ?? "";
                if (t != letzter) geaendert++;
                letzter = t;
            }
            void Bestaetigt(object? s, EventArgs e) => bestaetigt++;
            cb.SelectedIndexChanged += Geaendert;
            cb.SelectionChangeCommitted += Bestaetigt;
            try
            {
                var info = new KombiInfo { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<KombiInfo>() };
                var edit = KombiInfoHolen(cb.Handle, ref info) ? info.hwndItem : IntPtr.Zero;
                if (edit == IntPtr.Zero) throw new InvalidOperationException("Elementauswahl: kein Eingabefeld gefunden.");
                // echtes Tippen (Zeichen an das Eingabefeld), Taste für Taste
                foreach (var ch in suche) KombiTippen(edit, ch);
                Warten(200);
                if (!cb.DroppedDown) throw new InvalidOperationException("Tippen öffnet die Liste nicht.");
                if (geaendert != 0 || sp.ElementId != start.Id) throw new InvalidOperationException($"Tippen ändert die Auswahl schon vor Enter ({geaendert} Änderung(en), Element {sp.ElementId}).");
                log.Add($"INFO  V17 nach dem Tippen: Text „{cb.Text}“, Suchtext {Steuerelemente.ListenSuche.HatSuchtext(cb)}, Treffer {Steuerelemente.ListenSuche.Treffer(cb, suche)}");
                // Bild mit offener Vorschlagsliste; danach muss die Liste noch offen und der Suchtext unverändert sein
                Vergleich("V17_Kombisuche", sp, new Size(640, 520));
                log.Add($"INFO  V17 vor Enter: Liste offen {cb.DroppedDown}, Fokus {cb.Focused}, Text „{cb.Text}“, Suchtext {Steuerelemente.ListenSuche.HatSuchtext(cb)}, aktiv {Form.ActiveForm?.Name}/{AppZustand.Haupt.ActiveMdiChild?.Text}");
                var tasten = new List<string>();
                void TasteNieder(object? s, KeyEventArgs e) => tasten.Add($"{(s == sp ? "F" : "K")}:{e.KeyCode}");
                void Vorschau(object? s, PreviewKeyDownEventArgs e) => tasten.Add($"P:{e.KeyCode}");
                void Geschlossen(object? s, EventArgs e) => tasten.Add($"zu:{cb.SelectedIndex}/{cb.Text}");
                cb.KeyDown += TasteNieder;
                cb.PreviewKeyDown += Vorschau;
                cb.DropDownClosed += Geschlossen;
                sp.KeyDown += TasteNieder;
                try
                {
                    KombiTaste(edit, Keys.Enter);
                    Warten(400);
                }
                finally
                {
                    cb.KeyDown -= TasteNieder;
                    cb.PreviewKeyDown -= Vorschau;
                    cb.DropDownClosed -= Geschlossen;
                    sp.KeyDown -= TasteNieder;
                }
                log.Add($"INFO  V17 Enter: Ereignisse {string.Join(" ", tasten)}, {geaendert} Änderung(en), {bestaetigt} Bestätigung(en), Text „{cb.Text}“, Index {cb.SelectedIndex}");
                if (sp.ElementId != erwartet.Id) throw new InvalidOperationException($"Enter wählt „{AppZustand.D.Klassen.FirstOrDefault(k => k.Id == sp.ElementId)?.Kurzname}“ statt „{erwartet.Kurzname}“.");
                if (cb.DroppedDown) throw new InvalidOperationException("Liste bleibt nach Enter offen.");
                if (geaendert != 1 || bestaetigt != 1) log.Add($"FEHLER V17: Enter meldet {geaendert} Änderung(en) und {bestaetigt} Bestätigung(en) statt je einer.");
                Vergleich("V17b_Kombisuche_geladen", sp, new Size(640, 520));
                // Esc stellt den Wert her
                geaendert = bestaetigt = 0;
                var andere = klassen.First(k => k.Id != erwartet.Id).Kurzname;
                KombiTippen(edit, andere[0]);
                Warten(150);
                KombiTaste(edit, Keys.Escape);
                Warten(300);
                if (sp.ElementId != erwartet.Id || cb.Text != erwartet.Kurzname || geaendert != 0) throw new InvalidOperationException($"Esc stellt „{erwartet.Kurzname}“ nicht her („{cb.Text}“, {geaendert} Änderung(en)).");
                log.Add($"INFO  V17 Elementauswahl: „{suche}“ + Enter → {erwartet.Kurzname} (je eine Änderung und Bestätigung), Esc stellt her");
            }
            finally
            {
                cb.SelectedIndexChanged -= Geaendert;
                cb.SelectionChangeCommitted -= Bestaetigt;
                if (cb.DroppedDown) cb.DroppedDown = false;
            }
            // selbst gezeichnete Formatauswahl: Tippsuche ohne Eingabefeld
            var fm = sp.SelbsttestFormat;
            sp.Activate();
            Warten(100);
            Steuerelemente.Auswahlbreite.Vereinheitlichen(fm);
            if (!Steuerelemente.ListenSuche.HatTippsuche(fm)) throw new InvalidOperationException("Formatauswahl ohne Tippsuche.");
            var texte = fm.Items.Cast<object>().Select(o => fm.GetItemText(o) ?? "").ToList();
            var ziel = texte.Select((t, i) => (t, i)).FirstOrDefault(x => x.i != fm.SelectedIndex && fm.Items[x.i] is string && x.t.Length > 1 && Steuerelemente.ListenSuche.Treffer(fm, x.t[..2]) == x.i);
            if (ziel.t is null)
            {
                // nur ein Format: Tippsuche mit Esc prüfen (Suchtext sichtbar, Wert bleibt, keine Meldung)
                var aktuell = fm.SelectedIndex;
                var text = texte[Math.Max(0, aktuell)];
                var meldungen = 0;
                void Gemeldet(object? s, EventArgs e) => meldungen++;
                fm.SelectedIndexChanged += Gemeldet;
                try
                {
                    fm.Focus();
                    Warten(100);
                    var spur = new List<string>();
                    void Zeichen(object? s, KeyPressEventArgs e) => spur.Add($"{(s == sp ? "F" : "K")}:{e.KeyChar}{(e.Handled ? "!" : "")}");
                    void Auf(object? s, EventArgs e) => spur.Add("auf");
                    void Zu(object? s, EventArgs e) => spur.Add($"zu({Steuerelemente.ListenSuche.Tippsuchtext(fm)})");
                    fm.KeyPress += Zeichen; sp.KeyPress += Zeichen; fm.DropDown += Auf; fm.DropDownClosed += Zu;
                    foreach (var ch in text[..Math.Min(2, text.Length)]) { KombiTippen(fm.Handle, ch); spur.Add($"[{Steuerelemente.ListenSuche.Tippsuchtext(fm)}/{fm.DroppedDown}]"); }
                    fm.KeyPress -= Zeichen; sp.KeyPress -= Zeichen; fm.DropDown -= Auf; fm.DropDownClosed -= Zu;
                    log.Add($"INFO  V17 Formatauswahl Spur: {string.Join(" ", spur)}");
                    var such = Steuerelemente.ListenSuche.Tippsuchtext(fm);
                    var offen = fm.DroppedDown;
                    Foto(Path.Combine(ordner, "V17c_Formatsuche_Bildschirm.png"));
                    KombiTaste(fm.Handle, Keys.Escape);
                    Warten(200);
                    if (such != text[..Math.Min(2, text.Length)] || !offen) throw new InvalidOperationException($"Formatauswahl: Suchtext „{such}“, Liste offen {offen}.");
                    if (fm.SelectedIndex != aktuell || meldungen != 0) throw new InvalidOperationException($"Formatauswahl: Esc ändert die Auswahl ({meldungen} Meldung(en)).");
                    log.Add($"INFO  V17 Formatauswahl (ein Format): Suchtext „{such}“ mit offener Liste, Esc behält „{text}“");
                }
                finally
                {
                    fm.SelectedIndexChanged -= Gemeldet;
                    if (fm.DroppedDown) fm.DroppedDown = false;
                }
                return;
            }
            var vorher = fm.SelectedIndex;
            var fGeaendert = 0;
            var fLetzter = fm.SelectedIndex;
            void FormatGeaendert(object? s, EventArgs e)
            {
                if (fm.SelectedIndex >= 0 && fm.SelectedIndex != fLetzter) fGeaendert++;
                if (fm.SelectedIndex >= 0) fLetzter = fm.SelectedIndex;
            }
            fm.SelectedIndexChanged += FormatGeaendert;
            try
            {
                fm.Focus();
                Warten(100);
                var fokus = fm.Focused;
                var spur = new List<string>();
                foreach (var ch in ziel.t[..2]) { KombiTippen(fm.Handle, ch); spur.Add($"{ch}:{Steuerelemente.ListenSuche.Tippsuchtext(fm)}/{fm.DroppedDown}/{fm.Focused}"); }
                log.Add($"INFO  V17 Formatauswahl tippen „{ziel.t[..2]}“ (Ziel „{ziel.t}“, Fokus vorher {fokus}): {string.Join(" ", spur)}");
                Warten(200);
                if (fGeaendert != 0) throw new InvalidOperationException($"Formatauswahl: Tippen meldet schon vor Enter eine Änderung ({fGeaendert}).");
                if (Steuerelemente.ListenSuche.Tippsuchtext(fm) != ziel.t[..2]) throw new InvalidOperationException($"Formatauswahl: Suchtext „{Steuerelemente.ListenSuche.Tippsuchtext(fm)}“.");
                Foto(Path.Combine(ordner, "V17c_Formatsuche_Bildschirm.png"));
                KombiTaste(fm.Handle, Keys.Enter);
                Warten(400);
                if (fm.SelectedIndex != ziel.i) throw new InvalidOperationException($"Formatauswahl: Enter wählt „{fm.Text}“ statt „{ziel.t}“.");
                if (fGeaendert != 1) log.Add($"FEHLER V17: Formatauswahl meldet {fGeaendert} Änderung(en) statt einer.");
                log.Add($"INFO  V17 Formatauswahl: „{ziel.t[..2]}“ + Enter → {ziel.t}");
            }
            finally
            {
                fm.SelectedIndexChanged -= FormatGeaendert;
                if (fm.DroppedDown) fm.DroppedDown = false;
            }
        }, -1);
        Schritt("19d9_Verlegung_Absenz_Abfragen", () =>
        {
            // Z1/Z2: Verlegung bei „Entfall“ rückgängig machen; neue Lehrer-Absenz fragt nach Verlegungen und Sondereinsätzen
            AppZustand.DatumSetzen(tag);
            var dd = AppZustand.D;
            bool Aendern2(string text, AenderungsArt art, Action<Schuldatei> a) { AppZustand.Doc.Aendern(text, art, a); return true; }
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            var r = Core.Vertretungsplanung.Tagesplan.Regulaer(dd, tag).First(x => x.LehrerId is int l && l != krank.Id && tp.Stunde(x.Stunde).Any(e => e.Findetstatt && e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht?.Id == x.Unterricht.Id) && !dd.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == x.Unterricht.Id) && !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l && a.Von <= tag && a.Bis >= tag) && x.Unterricht.Zeilen.Count == 1 && string.IsNullOrEmpty(x.Unterricht.Band) &&
                Enumerable.Range(1, dd.Zeitraster.StundenProTag).Any(s => s != x.Stunde && !tp.Regel.Any(y => y.Unterricht.Id == x.Unterricht.Id && y.Stunde == s) && Core.Vertretungsplanung.Vertretungen.Feldstatus(dd, tp, new[] { l }, x.KlassenIds, s, x.Unterricht.Id, x.RaumId) == Core.Planung.Feldstatus.Frei));
            // Ziel nicht auf eine eigene reguläre Stunde des Unterrichts (Doppelstunde) – dort entstünde bei der Absenz zu Recht eine Vertretung
            var ziel = Enumerable.Range(1, dd.Zeitraster.StundenProTag).First(s => s != r.Stunde && !tp.Regel.Any(y => y.Unterricht.Id == r.Unterricht.Id && y.Stunde == s) && Core.Vertretungsplanung.Vertretungen.Feldstatus(dd, tp, new[] { r.LehrerId!.Value }, r.KlassenIds, s, r.Unterricht.Id, r.RaumId) == Core.Planung.Feldstatus.Frei);
            AppZustand.Doc.Aendern("Verlegen (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Verlegen(x, r.Unterricht.Id, null, tag, r.Stunde, tag, ziel));
            fragen.Clear();
            if (!VerlegungsAbfrage.VorEntfall(tag, ziel, r.Unterricht.Id, Aendern2)) throw new InvalidOperationException("Entfall bei Verlegung: keine Rückfrage bzw. nicht aufgehoben.");
            if (!fragen.Any(f => f.StartsWith(Core.Vertretungsplanung.Verlegungsaufhebung.RueckfrageKopf))) throw new InvalidOperationException("Rückfrage „Verlegung rückgängig?“ fehlt.");
            if (AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == r.Unterricht.Id && (v.Stunde == ziel || v.IstEntfall))) throw new InvalidOperationException("Verlegung wurde nicht aufgehoben.");
            log.Add("INFO  Z2 Rückfrage: " + fragen[0].Replace("\n", " / "));
            // Z1: wieder verlegen, Sondereinsatz eintragen, dann wird die Lehrkraft krank
            AppZustand.Doc.Aendern("Verlegen (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Verlegen(x, r.Unterricht.Id, null, tag, r.Stunde, tag, ziel));
            var tp2 = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag);
            var sonderStunde = Enumerable.Range(1, AppZustand.D.Zeitraster.StundenProTag).FirstOrDefault(s => !tp2.Stunde(s).Any(e => e.Findetstatt && e.LehrerIds.Contains(r.LehrerId!.Value)));
            if (sonderStunde > 0)
                AppZustand.Doc.Aendern("Sondereinsatz (Selbsttest)", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Sondereinsatz(x, tag, sonderStunde, sonderStunde, new[] { r.KlassenIds[0] }, new[] { r.LehrerId!.Value }, r.FachId, null, "Projekt"));
            var a = new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = r.LehrerId!.Value, Von = tag, Bis = tag };
            List<Abwesenheit> gespeichert = new();
            AppZustand.Doc.Aendern("Absenz (Selbsttest)", AenderungsArt.Vertretung, x => gespeichert = Core.Vertretungsplanung.AbsenzVerwaltung.Speichern(x, new[] { a }, Array.Empty<Abwesenheit>()));
            fragen.Clear();
            VerlegungsAbfrage.NachAbsenz(gespeichert, Aendern2);
            if (!fragen.Any(f => f.Contains(VerlegungsAbfrage.FrageVerlegung))) throw new InvalidOperationException("Absenz: Rückfrage zur Verlegung fehlt.");
            if (sonderStunde > 0 && !fragen.Any(f => f.Contains(VerlegungsAbfrage.FrageSondereinsatz))) throw new InvalidOperationException("Absenz: Rückfrage zu Sondereinsätzen fehlt.");
            if (AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.Art == VertretungsArt.Sondereinsatz && v.VertreterId == r.LehrerId)) throw new InvalidOperationException("Sondereinsatz wurde nicht gelöscht.");
            if (AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.Stunde == ziel && v.UnterrichtId == r.Unterricht.Id)) throw new InvalidOperationException("Verlegung wurde nach der Absenz nicht aufgehoben.");
            log.Add($"INFO  Z1 Rückfragen: {fragen.Count} – " + string.Join(" // ", fragen.Select(f => f.Replace("\n", " / "))));
            Max(FensterOeffnen("vertr")!);
        }, -1);
        Schritt("19d10_Dropdowns_alle_Fenster", () =>
        {
            // Sprint 6: alle Auswahllisten in allen Tabellen, Unterfenstern und Werkzeugleisten gleich – breit genug für Kurz- und Langname
            var geprueft = 0;
            var fehler = new List<string>();
            foreach (var schluessel in new[] { "vertr", "abw", "veranst", "klaus", "bereit", "pause", "vorm", "st:Lehrer", "st:Klasse", "st:Raum", "st:Fach", "u:Klasse", "u:Lehrer" })
            {
                AlleSchliessen();
                if (FensterOeffnen(schluessel) is not { } f) continue;
                f.WindowState = FormWindowState.Maximized;
                Warten(300);
                Steuerelemente.Auswahlbreite.AlleErfassen();
                Warten(100);
                foreach (var (ort, problem) in DropdownsPruefen(f)) { geprueft++; if (problem != null) fehler.Add($"{schluessel}/{ort}: {problem}"); }
            }
            AlleSchliessen();
            log.Add($"INFO  Dropdowns geprüft: {geprueft}, zu schmal/ohne Langnamen: {fehler.Count}" + (fehler.Count > 0 ? " – " + string.Join("; ", fehler.Take(12)) : ""));
            if (geprueft < 8) throw new InvalidOperationException($"Zu wenige Auswahllisten gefunden ({geprueft}).");
            if (fehler.Count > 0) throw new InvalidOperationException("Auswahllisten zu schmal bzw. ohne Langnamen: " + string.Join("; ", fehler.Take(12)));
            Max(FensterOeffnen("vertr")!);
        }, -1);
        Schritt("19d11_Entfall_rueckgaengig_Plan", () =>
        {
            // Sprint 25: im tagesaktuellen Stundenplan (Vertretungsmodus) per Kontextmenü entfallen lassen und wieder aufheben –
            // anwesende Lehrkraft: wieder regulärer Unterricht; abwesende Lehrkraft: offene Vertretung („???“)
            AppZustand.DatumSetzen(tag);
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag);
            bool Abwesend(int l) => Core.Vertretungsplanung.Absenzen.LehrerAbwesend(dd, l, tag, 1) || dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l && a.Von <= tag && a.Bis >= tag);
            var e0 = tp.Eintraege.First(x => x.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && x.Vertretung is null && x.Unterricht is { } u && u.Zeilen.Count == 1 && string.IsNullOrEmpty(u.Band)
                && x.Regel?.LehrerId is int l && !Abwesend(l) && x.KlassenIds.Count > 0 && !Core.Vertretungsplanung.Vertretungen.IstBereitschaftsfach(dd, x.FachId)
                && !dd.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == u.Id));
            var uid = e0.Unterricht!.Id;
            var stunde = e0.Stunde;
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Klasse, e0.KlassenIds[0], false));
            Warten(300);
            if (!sp.Plan.Tagesmodus) throw new InvalidOperationException("Stundenplan im Vertretungsmodus ist nicht tagesaktuell.");
            Core.Vertretungsplanung.TagesEintrag Eintrag(StundenplanFenster f, Func<Core.Vertretungsplanung.TagesEintrag, bool> wo) =>
                f.Plan.EintraegeAmDatum(tag, stunde).FirstOrDefault(x => (x.Unterricht?.Id ?? x.Vertretung?.UnterrichtId) == uid && wo(x))
                ?? throw new InvalidOperationException($"Stunde U{uid} ({stunde}.) nicht im Plan: " + string.Join(", ", f.Plan.EintraegeAmDatum(tag, stunde).Select(x => $"U{x.Unterricht?.Id}/{x.Status}")));
            ToolStripItem Punkt(ContextMenuStrip cm, string anfang) => cm.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Text?.StartsWith(anfang) == true && i.Enabled)
                ?? throw new InvalidOperationException($"Kontextmenü ohne „{anfang}“: " + string.Join(" | ", cm.Items.Cast<ToolStripItem>().Select(i => i.Text)));
            using (var cm = sp.SelbsttestTagesMenue(tag, stunde, Eintrag(sp, x => x.Findetstatt)))
            {
                if (cm.Items.Cast<ToolStripItem>().Any(i => i.Text?.StartsWith("Entfall rückgängig") == true)) throw new InvalidOperationException("„Entfall rückgängig“ bei stattfindender Stunde.");
                Punkt(cm, "Stunde entfallen lassen").PerformClick();
            }
            var entfallen = Eintrag(sp, x => x.Status == Core.Vertretungsplanung.TagesStatus.Entfall);
            using (var cm = sp.SelbsttestTagesMenue(tag, stunde, entfallen)) Punkt(cm, "Entfall rückgängig").PerformClick();
            var zurueck = Eintrag(sp, _ => true);
            if (zurueck.Status != Core.Vertretungsplanung.TagesStatus.Regulaer || AppZustand.D.Vertretungen.Any(v => v.Datum == tag && v.UnterrichtId == uid && v.Stunde == stunde))
                throw new InvalidOperationException($"Entfall nicht aufgehoben: {zurueck.Status}, Zeilen: {AppZustand.D.Vertretungen.Count(v => v.Datum == tag && v.UnterrichtId == uid && v.Stunde == stunde)}");
            log.Add($"INFO  25-Entfall: Klasse U{uid} {stunde}. Std. entfallen und per Kontextmenü wieder regulär");
            // abwesende Lehrkraft (Lehrerplan): Entfall aufheben → offene Vertretung
            var tp2 = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag);
            var o = tp2.Eintraege.FirstOrDefault(x => x.Status == Core.Vertretungsplanung.TagesStatus.Offen && x.Regel?.LehrerId == krank.Id && x.Vertretung is { Quelle: VertretungsQuelle.Absenz }
                && x.Unterricht is { } u2 && u2.Zeilen.Count == 1 && string.IsNullOrEmpty(u2.Band));
            if (o is null) { log.Add("INFO  25-Entfall: keine offene Vertretung der abwesenden Lehrkraft gefunden"); return; }
            uid = o.Unterricht!.Id;
            stunde = o.Stunde;
            var lp = Max(StundenplanFenster.Neu(ElementTyp.Lehrer, krank.Id, false));
            Warten(300);
            using (var cm = lp.SelbsttestTagesMenue(tag, stunde, Eintrag(lp, x => x.Findetstatt))) Punkt(cm, "Stunde entfallen lassen").PerformClick();
            using (var cm = lp.SelbsttestTagesMenue(tag, stunde, Eintrag(lp, x => x.Status == Core.Vertretungsplanung.TagesStatus.Entfall)))
            {
                var p = Punkt(cm, "Entfall rückgängig");
                if (p.ToolTipText?.Contains("offenen Vertretung") != true) throw new InvalidOperationException("Hinweis zur offenen Vertretung fehlt: " + p.ToolTipText);
                p.PerformClick();
            }
            var offen = Eintrag(lp, _ => true);
            if (offen.Status != Core.Vertretungsplanung.TagesStatus.Offen) throw new InvalidOperationException($"Abwesende Lehrkraft: nach dem Aufheben {offen.Status} statt offener Vertretung.");
            log.Add($"INFO  25-Entfall: Lehrerplan {krank.Kurzname} U{uid} {stunde}. Std. → offene Vertretung (???)");
        }, -1);
        Schritt("19d12_Fensterlage_klemmen", () =>
        {
            // Sprint 25: Arbeitsfenster rutschen nie unter das Menüband, gespeicherte Anordnungen mit negativen Lagen werden geklemmt
            var sp = StundenplanFenster.Neu(ElementTyp.Klasse, null, false);
            sp.WindowState = FormWindowState.Normal;
            sp.Bounds = new Rectangle(60, -90, 500, 400);
            if (sp.Top < 0) throw new InvalidOperationException($"Arbeitsfenster über dem oberen Rand: {sp.Bounds}");
            // wie im Vorbild darf ein Fenster seitlich und unten hinausragen, seine Titelleiste bleibt aber erreichbar
            sp.Location = new Point(-40, -40);
            if (sp.Top != 0 || sp.Left != -40) throw new InvalidOperationException($"Arbeitsfenster links hinaus nicht wie im Vorbild: {sp.Bounds}");
            var mdi = MdiArbeitsbereich!.ClientSize;
            sp.Location = new Point(mdi.Width - 200, mdi.Height - 150);
            if (sp.Left != mdi.Width - 200 || sp.Top != mdi.Height - 150) throw new InvalidOperationException($"Arbeitsfenster darf nicht rechts/unten hinausragen: {sp.Bounds} bei {mdi}");
            sp.Location = new Point(mdi.Width + 200, mdi.Height + 200);
            if (sp.Left > mdi.Width - 80 || sp.Top > mdi.Height - Steuerelemente.FensterTitel.Hoehe) throw new InvalidOperationException($"Titelleiste nicht mehr erreichbar: {sp.Bounds} bei {mdi}");
            sp.Location = new Point(-2000, 20);
            if (sp.Right < 80) throw new InvalidOperationException($"Titelleiste links nicht mehr erreichbar: {sp.Bounds}");
            AlleSchliessen();
            var schl = $"sp:Klasse:{AppZustand.D.Klassen[0].Id}:0";
            LayoutOeffnen(new List<FensterPosition> { new() { Schluessel = schl, X = 30, Y = -120, B = 4000, H = 3000 } });
            var f = MdiChildren.OfType<StundenplanFenster>().Single();
            if (f.Top < 0 || f.Width > mdi.Width || f.Height > mdi.Height) throw new InvalidOperationException($"Gespeicherte Anordnung nicht geklemmt: {f.Bounds} bei {mdi}");
            // Hauptfenster: Programmkopf bleibt im Arbeitsbereich
            var vorher = Bounds;
            WindowState = FormWindowState.Normal;
            var wa = Screen.FromControl(this).WorkingArea;
            Bounds = new Rectangle(wa.X + 20, wa.Y - 60, Math.Min(1100, wa.Width - 40), Math.Min(700, wa.Height - 40));
            var oben = Top;
            Bounds = vorher;
            if (oben < wa.Top) throw new InvalidOperationException($"Hauptfenster über dem oberen Rand: Y={oben}, Arbeitsbereich {wa}");
            log.Add($"INFO  Fensterlage: Arbeitsfenster {f.Bounds} im Bereich {mdi}, Hauptfenster oben {oben} (Arbeitsbereich {wa.Top})");
        }, -1);
        Schritt("19e_Standardanordnung", VertretungsStandardFenster, -1);
        Schritt("19f_Stundenplanmodus", VertretungsmodusUmschalten, -1, false);
        Schritt("19f1_Pausenaufsichten_Plan", () =>
        {
            AlleSchliessen();
            var f = (PausenaufsichtFenster)FensterOeffnen("pause")!;
            f.WindowState = FormWindowState.Normal;
            f.Bounds = new Rectangle(0, 0, 640, 360);
            if (f.Text.Contains("Vertretung")) throw new InvalidOperationException("Pausenaufsichten im Stundenplanmodus zeigen die Woche.");
            f.SelbsttestUebernahme();
        }, -1);
        var umgeplant = (Id: 0, Stunde: 0);
        Schritt("19g_Umplanung_Stundenplan", () =>
        {
            // Stunde mit bearbeiteter Vertretung im Stundenplan umplanen (gleicher Tag, freie Stunde)
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var tagIdx = Kalender.TagIndex(dd, tag);
            foreach (var v in dd.Vertretungen.Where(v => v.Datum == tag && Core.Vertretungsplanung.Umplanungsabgleich.Uebertragbar(v) && v.UnterrichtId.HasValue).ToList())
            {
                var p = dd.Stundenplan.FirstOrDefault(x => x.UnterrichtId == v.UnterrichtId && x.Tag == tagIdx && x.Stunde == v.Stunde);
                if (p is null || Core.Planung.Planungsdienst.BlockVon(dd, p).Count > 1 || !ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u) || u.Zeilen.Count > 1) continue;
                var frei = Enumerable.Range(1, dd.Zeitraster.StundenProTag).FirstOrDefault(s => s != p.Stunde && dd.Zeitraster.Verfuegbar(tagIdx, s) &&
                    !dd.Stundenplan.Any(x => x.UnterrichtId == u.Id && x.Tag == tagIdx && x.Stunde == s) && Core.Planung.Planungsdienst.Hindernisse(dd, ix, u, tagIdx, s, new[] { p }).Count == 0);
                if (frei == 0) continue;
                var vid = v.Id;
                var idx = dd.Stundenplan.IndexOf(p);
                AppZustand.Doc.Aendern("Selbsttest Vertretung bearbeiten", AenderungsArt.Vertretung, x =>
                {
                    var w = x.Vertretungen.First(y => y.Id == vid);
                    w.Text = "Selbsttest: Aufgaben S. 12";
                    w.Bearbeitet = true;
                });
                AppZustand.Doc.Aendern("Selbsttest umplanen", AenderungsArt.Stundenplan, x => Core.Planung.Planungsdienst.Verschieben(x, x.Stundenplan[idx], tagIdx, frei, false, false));
                umgeplant = (vid, frei);
                Max(StundenplanFenster.Neu(ElementTyp.Klasse, u.KlassenIds.First(), false));
                log.Add($"INFO  19g Vertretung {vid}: U{u.Id} {v.Stunde}. → {frei}. Stunde umgeplant");
                return;
            }
            throw new InvalidOperationException("Keine umplanbare Stunde mit Vertretung gefunden.");
        }, 3);
        Schritt("19h_Umplanung_nacherfasst", () =>
        {
            VertretungsmodusUmschalten();
            var erg = LetzteUmplanung ?? throw new InvalidOperationException("Keine Nacherfassung beim Moduswechsel.");
            var v = AppZustand.D.Vertretungen.FirstOrDefault(x => x.Id == umgeplant.Id) ?? throw new InvalidOperationException("Vertretung ging beim Umplanen verloren.");
            if (v.Stunde != umgeplant.Stunde || v.Text != "Selbsttest: Aufgaben S. 12") throw new InvalidOperationException($"Vertretung nicht übertragen ({v.Stunde}. Std., „{v.Text}“).");
            log.Add($"INFO  19h nacherfasst: {erg.Uebertragen.Count} übertragen, {erg.Vormerkungen.Count} Vormerkungen; Hinweis: {hinweise.LastOrDefault()?.Replace("\n", " / ")}");
            Max(FensterOeffnen("vertr")!);
        }, -1, false);
        Schritt("19i_Stundenplanmodus", VertretungsmodusUmschalten, -1, false);
        Schritt("20_Wertrechnung", () => Max(Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(0))), 6);
        Schritt("21_Unterrichtsmatrix", () => Max(Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(1))), 6);
        Schritt("22_Stundentafel", () => Max(Oeffnen<WertrechnungFenster>("wert", () => new WertrechnungFenster(2))), 6);
        Schritt("23_Kursplanung", () => Max(Oeffnen<KursplanungFenster>("kurs", () => new KursplanungFenster())), 4);
        Schritt("24_Hilfe", () => HilfeFenster.Zeigen("Vertretungsplanung"), 0);
        Schritt("24a_Updateanzeige", () =>
        {
            // Releases wie von GitHub: nur Desktop-Tags „v…“ zählen, Entwürfe/Vorabversionen nicht
            var json = """[{"tag_name":"web-v9.9.9","html_url":"https://example/web"},{"tag_name":"v1.0.999","html_url":"https://example/v999","draft":true},{"tag_name":"v1.0.998","html_url":"https://example/v998"},{"tag_name":"v1.0.5","html_url":"https://example/v5"}]""";
            var (neu, url) = UntPlan.App.Update.Updatepruefung.Auswerten(json, "v");
            if (neu != "1.0.998" || url != "https://example/v998") throw new InvalidOperationException($"Release-Auswertung falsch: {neu} {url}");
            var stand = new UntPlan.App.Update.Updatestand(Updates.Version, true, neu, UntPlan.App.Update.Updatepruefung.Vergleichen(neu!, Updates.Version) > 0, url, Updateanzeige.Standardquelle, DateTime.UtcNow, null);
            Updates.Anwenden(stand);
            Warten(200);
            if (!Updates.Label.Visible || !(Updates.Label.Text ?? "").Contains("1.0.998")) throw new InvalidOperationException("Statusleiste zeigt das Update nicht: " + Updates.Label.Text);
            string? frage = null;
            var alt = Ui.FrageAntwort;
            Ui.FrageAntwort = (t, _) => { frage = t; return false; };
            try { Updates.HinweisZeigen(); } finally { Ui.FrageAntwort = alt; }
            if (frage is null || !frage.Contains("Neue Version: 1.0.998") || !frage.Contains("Installierte Version: " + Updates.Version))
                throw new InvalidOperationException("Update-Hinweis fehlt oder unvollständig: " + frage);
            log.Add($"INFO  Update: installiert {Updates.Version}, Statusleiste „{Updates.Label.Text}“");
        }, 0);
        Schritt("24b_Update_aktuell", () =>
        {
            Updates.Anwenden(new UntPlan.App.Update.Updatestand(Updates.Version, true, Updates.Version, false, null, Updateanzeige.Standardquelle, DateTime.UtcNow, null));
            if (Updates.Label.Visible) throw new InvalidOperationException("Hinweis bleibt trotz aktueller Version sichtbar");
        }, 0);
        Schritt("25_Perioden", () => new PeriodenDialog().Show(this), 2);
        Schritt("25a_Optimierung", () => new OptimierungDialog().Show(this), 2);
        Schritt("25b_Bereitschaftsplanung", () => Max(FensterOeffnen("bereitplan")!), 2);
        Schritt("25c_Unterrichtsgruppen", () => Max(FensterOeffnen("ugruppen")!), 2);
        Schritt("25d_UntPlanWeb", () => new UntPlanWebDialog().Show(this), 0);
        Schritt("25d0_Upload_Fortschritt", () =>
        {
            // kleines Fortschrittsfenster beim Export (wie im Vorbild), danach folgt die Erfolgsmeldung
            var f = new UntPlanWebDialog.UploadFortschritt();
            f.Zeigen(this);
            f.Setzen(64, "Unterrichtsbestandteile werden konvertiert (153 von 238)");
        }, 0);
        Schritt("25d1_UntPlanWeb_Fehler", () =>
        {
            var w = new UntPlanWebDialog();
            w.Show(this);
            w.FehlerAnzeigen("UntPlanWeb-Übertragungsfehler", "Es konnte keine Verbindung zum Server hergestellt werden. Überprüfen Sie Ihre Internetverbindung, die Verbindungseinstellungen und gegebenenfalls den Status des UntPlanWeb-Servers.");
        }, 0);
        Schritt("25d3_Schuelerabwesenheiten", () =>
        {
            var sch = AppZustand.D.Schueler.Take(4).ToList();
            var klasse = sch.FirstOrDefault()?.KlasseId is int k ? AppZustand.D.Klassen.First(x => x.Id == k).Kurzname : "";
            new SchuelerAbwesenheitenDialog(sch.SelectMany((x, i) => Enumerable.Range(1, i == 3 ? 1 : 2).Select(st => new SchuelerAbwesenheit
            {
                WebId = i * 10 + st, SchuelerId = x.Id, Klasse = klasse, Datum = tag, Stunde = st + i, Fach = "M", Lehrer = AppZustand.D.Lehrer[0].Kurzname,
                Verspaetet = i == 3, Minuten = i == 3 ? 10 : 0, Status = i == 0 ? "entschuldigt" : i == 1 ? "unentschuldigt" : "offen", Bemerkung = i == 0 ? "Arzttermin" : "",
            }))).Show(this);
        }, 0);
        Schritt("25d4_Klassenbuch", () =>
        {
            var lehrer = AppZustand.D.Lehrer[0].Kurzname;
            var klasse = AppZustand.D.Klassen[0].Kurzname;
            new KlassenbuchDialog(new[]
            {
                new KlassenbuchEintrag { WebId = 1, Datum = tag, Stunde = 1, Klassen = { klasse }, Fach = "M", Lehrer = lehrer, Lehrstoff = "Bruchrechnung: Erweitern und Kürzen", Hausaufgabe = "S. 12 Nr. 3", Faellig = tag.AddDays(2), AnwesenheitGeprueft = true },
                new KlassenbuchEintrag { WebId = 2, Datum = tag, Stunde = 2, Klassen = { klasse }, Fach = "D", Lehrer = lehrer, Lehrstoff = "Gedichtanalyse", AnwesenheitGeprueft = true },
                new KlassenbuchEintrag { WebId = 3, Datum = tag.AddDays(-1), Stunde = 3, Klassen = { klasse }, Fach = "E", Lehrer = lehrer, Lehrstoff = "Simple past", Hausaufgabe = "Vokabeln Unit 2" },
            }).Show(this);
        }, 0);
        Schritt("25d2_UntPlanWeb_Einstellungen", () => new UntPlanWebEinstellungenDialog().Show(this), 0);
        Schritt("25e_Raumzuordnung", () => RaumZuordnenDialog.Zeigen(this, AppZustand.D.Stundenplan.FirstOrDefault(p => Core.Planung.Planungsdienst.BlockVon(AppZustand.D, p).Count > 1) ?? AppZustand.D.Stundenplan[0], false), 2);
        Schritt("25e1_Raumzuordnung_Raster", () =>
        {
            // Stunde mit belegtem Wunschraum: Häkchen in „Besetzt“ – danach müssen alle Zellen sauber mit Linien gezeichnet sein
            var dd = AppZustand.D;
            var p = dd.Stundenplan.FirstOrDefault(x => dd.Stundenplan.Count(y => y.Tag == x.Tag && y.Stunde == x.Stunde && y.Raeume.Any(r => r.HasValue)) > 3) ?? dd.Stundenplan[0];
            RaumZuordnenDialog.Zeigen(this, p, false);
            Warten(400);
            var dlg = Application.OpenForms.Cast<Form>().Last(f => f.Text == "Raum zuordnen / löschen");
            var fehler = RasterPruefen(dlg);
            if (fehler.Count > 0) throw new InvalidOperationException("Raster „Mögliche Räume“: " + string.Join(", ", fehler));
        }, 2);
        Schritt("26_Kommentare", () => Max(new KommentarUebersicht()).Show(), 1);
        Schritt("27_Monitor", () =>
        {
            var m = new MonitorFenster();
            m.Show(this);
        });
        Schritt("27a_Vertretungsplan_Druck", () =>
        {
            var bilder = Druck.VertretungsplanDruck.Bilder(tag, tag, false);
            bilder[0].Save(Path.Combine(ordner, "27a_Druck_Klassen.png"));
            Druck.VertretungsplanDruck.Bilder(tag, tag, true)[0].Save(Path.Combine(ordner, "27b_Druck_Lehrer.png"));
        }, -1);
        Schritt("27d_Stundenplan_Druck", () =>
        {
            var klassen = AppZustand.D.Klassen.Take(2).Select(k => k.Id).ToList();
            var gross = new StundenplanFormat { Typ = ElementTyp.Klasse, Gross = true, Schriftgroesse = 10 };
            var seiten = StundenplanDruck.Bilder(ElementTyp.Klasse, klassen, gross);
            if (seiten.Count != klassen.Count) throw new InvalidOperationException($"Stundenplandruck: {seiten.Count} Seiten statt {klassen.Count}");
            seiten[0].Save(Path.Combine(ordner, "27d1_Druck_Stundenplan_gross.png"));
            var klein = StundenplanDruck.Bilder(ElementTyp.Klasse, klassen, new StundenplanFormat { Typ = ElementTyp.Klasse, Gross = false, Schriftgroesse = 8 });
            if (klein.Count != 1) throw new InvalidOperationException("Stundenplandruck klein: zwei Pläne gehören auf eine Seite");
            klein[0].Save(Path.Combine(ordner, "27d2_Druck_Stundenplan_klein.png"));
            // Seitenlayout | Einstellungen: mehrere Pläne pro Seite, Lehrer der Klasse, Stundenplan Klassenlehrer
            var mehrere = new StundenplanFormat { Typ = ElementTyp.Klasse, Gross = true, Schriftgroesse = 10 };
            mehrere.Druck.PlaeneNebeneinander = 2;
            mehrere.Druck.ZusatzKlassenLehrer = true;
            var zwei = StundenplanDruck.Bilder(ElementTyp.Klasse, klassen, mehrere);
            if (zwei.Count != 1) throw new InvalidOperationException($"Stundenplandruck 2 nebeneinander: {zwei.Count} Seiten");
            zwei[0].Save(Path.Combine(ordner, "27d3_Druck_Stundenplan_2_je_Seite.png"));
            mehrere.Druck.PlaeneNebeneinander = 1;
            mehrere.Druck.StundenplanKlassenlehrer = true;
            StundenplanDruck.Bilder(ElementTyp.Klasse, klassen.Take(1).ToList(), mehrere)[0].Save(Path.Combine(ordner, "27d4_Druck_Stundenplan_Klassenlehrer.png"));
        }, -1);
        // Sprint 6: Seitenlayout und „Felder der Ansicht“ für den Vertretungsplan (Einstellungen danach wiederherstellen)
        var druckVorher = System.Text.Json.JsonSerializer.Serialize(AppZustand.Einstellungen.Vertretungsdruck);
        void DruckZurueck() => AppZustand.Einstellungen.Vertretungsdruck = System.Text.Json.JsonSerializer.Deserialize<Vertretungsdruck>(druckVorher)!;
        Schritt("27a1_Seitenlayout", () =>
        {
            var e = AppZustand.Einstellungen.Vertretungsdruck;
            e.Felder.Clear();
            var f = Druck.SeitenlayoutFenster.Zeigen(this, tag, tag, false);
            f.WindowState = FormWindowState.Maximized;
            Warten(300);
            if (f.Seitenzahl == 0) throw new InvalidOperationException("Seitenlayout ohne Vorschau");
            var standard = new[] { "Element", "Stunde", "Partner", "Abwesend", "Fach", "Raum", "Bemerkung" };
            if (!f.GedruckteFelder.SequenceEqual(standard)) throw new InvalidOperationException("Standardfelder: " + string.Join(",", f.GedruckteFelder));
            // Feld „Art“ zusätzlich drucken, Raster und Überschrift je Element: wirkt sofort auf die Vorschau
            Druck.VertretungsplanDruck.Felder(e).First(x => x.Schluessel == "Art").Drucken = true;
            e.Raster = true;
            e.UeberschriftJeElement = true;
            e.KombinierteKlassen = true;
            f.Neuzeichnen();
            Warten(200);
            if (!f.GedruckteFelder.Contains("Art")) throw new InvalidOperationException("Zusätzliches Feld wird nicht gedruckt: " + string.Join(",", f.GedruckteFelder));
            var zeilen = Druck.VertretungsplanDruck.ZeilenAm(tag, false);
            if (zeilen.Count == 0) throw new InvalidOperationException("Keine Druckzeilen am Testtag");
            // „Nur neue Vertretungen“ bzw. „Druck nur, wenn geändert nach …“ (Zukunft) filtert alle Zeilen
            e.NurGeaendertNach = DateTime.Now.AddDays(1);
            var gefiltert = Druck.VertretungsplanDruck.ZeilenAm(tag, false).Count;
            e.NurGeaendertNach = null;
            if (gefiltert != 0) throw new InvalidOperationException($"„Druck nur, wenn geändert nach …“ filtert nicht ({gefiltert} Zeilen)");
            log.Add($"INFO  Seitenlayout: {f.Seitenzahl} Seite(n), Felder {string.Join(",", f.GedruckteFelder)}, {zeilen.Count} Zeilen");
        }, -1);
        Schritt("27a2_Felder_der_Ansicht", () =>
        {
            var e = AppZustand.Einstellungen.Vertretungsdruck;
            var lay = Druck.SeitenlayoutFenster.Zeigen(this, tag, tag, false);
            lay.WindowState = FormWindowState.Maximized;
            var uebernommen = 0;
            var d = Druck.FelderDerAnsichtDialog.Anzeigen(lay, Druck.VertretungsplanDruck.Felder(e), k => Druck.VertretungsplanDruck.StandardUeberschrift(k, false), () => { uebernommen++; lay.Neuzeichnen(); }, out var raster);
            Warten(200);
            var feld = raster.Rows.Cast<DataGridViewRow>().First(r => (string)r.Cells[0].Value == "Fach");
            feld.Cells[1].Value = false;
            d.Controls.OfType<Button>().First(b => b.Text == "Übernahme").PerformClick();
            Warten(200);
            if (uebernommen != 1 || lay.GedruckteFelder.Contains("Fach")) throw new InvalidOperationException("„Übernahme“ wirkt nicht: " + string.Join(",", lay.GedruckteFelder));
            if (!d.Visible) throw new InvalidOperationException("„Übernahme“ hat den Dialog geschlossen");
        }, -1);
        Schritt("27a5_Seitenlayout_Ziehen", () =>
        {
            // Seitenrand, Zeilenhöhe und Spaltenbreite mit der Maus ziehen (Handbuch Kap. 13.2.2)
            var e = AppZustand.Einstellungen.Vertretungsdruck;
            var f = Druck.SeitenlayoutFenster.Zeigen(this, tag, tag, false);
            Warten(300);
            var (rand, abstand) = (e.RandLinks, e.ZeilenAbstand);
            var felder = Druck.VertretungsplanDruck.Felder(e).Where(x => x.Drucken).ToList();
            var (a0, a1) = (felder[0].Anteil, felder[1].Anteil);
            f.SelbsttestZiehen("RandLinks", 0, 30, 0);
            f.SelbsttestZiehen("Zeile", 0, 0, 6);
            f.SelbsttestZiehen("Spalte", 1, 25, 0);
            if (e.RandLinks != rand + 30) throw new InvalidOperationException($"Seitenrand nicht gezogen ({rand} → {e.RandLinks})");
            if (e.ZeilenAbstand != abstand + 6) throw new InvalidOperationException($"Zeilenhöhe nicht gezogen ({abstand} → {e.ZeilenAbstand})");
            if (!(felder[0].Anteil > a0 && felder[1].Anteil < a1) || Math.Abs(felder[0].Anteil + felder[1].Anteil - a0 - a1) > 0.001f)
                throw new InvalidOperationException($"Spaltenbreite nicht gezogen ({a0}/{a1} → {felder[0].Anteil}/{felder[1].Anteil})");
            if (f.Seitenzahl == 0) throw new InvalidOperationException("Seitenlayout ohne Vorschau nach dem Ziehen");
        }, -1);
        Schritt("27a6_Druckauswahl_Vertretungsliste", () =>
        {
            // Druckauswahl wie im Handbuch (Kap. 13.6.1): Auswahl, Ausdruck bearbeiten, Druck nur, wenn geändert nach .., PDF, Ok / HTML-Ausg. / Abbrechen
            using var d = Druck.VertretungsDruckauswahl.Erzeugen(this, tag, tag, true);
            d.Show(this);
            Warten(200);
            static IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Alle(x)));
            var texte = Alle(d).Select(c => c.Text).ToList();
            foreach (var t in new[] { "Auswahl", "Ausdruck bearbeiten", "Druck nur, wenn geändert nach ..", "Heute", "PDF", "Ok", "HTML-Ausg.", "Abbrechen" })
                if (!texte.Contains(t)) throw new InvalidOperationException("Druckauswahl ohne „" + t + "“: " + string.Join(",", texte));
            if (!texte.Any(t => t.StartsWith("Lehrer: ", StringComparison.Ordinal))) throw new InvalidOperationException("Druckauswahl ohne Rahmen „Lehrer: n/m“");
            d.Close();
        }, -1);
        Schritt("27a3_Seitenlayout_zurueck", DruckZurueck, -1);
        Schritt("27g_Menueband_1280", () =>
        {
            // Menüband bei 1280 Pixel Fensterbreite: nichts wird abgeschnitten (Gruppen verkleinern bzw. zusammenklappen wie im Vorbild)
            var vorher = (WindowState, Bounds);
            WindowState = FormWindowState.Normal;
            Width = 1280;
            Warten(200);
            var aktiv = _ribbon.AktiveSeite;
            void Pruefen(string modus)
            {
                for (var i = 0; i < _ribbon.Seiten.Count; i++)
                {
                    if (!_ribbon.Seiten[i].IstSichtbar) continue;
                    _ribbon.AktiveSeite = i;
                    var (rechts, klein, zu) = _ribbon.LayoutStand();
                    if (rechts > _ribbon.ClientSize.Width) throw new InvalidOperationException($"Menüband {modus}/{_ribbon.Seiten[i].Text}: {rechts} px > {_ribbon.ClientSize.Width} px");
                    if (klein + zu > 0) log.Add($"INFO  Menüband {modus}/{_ribbon.Seiten[i].Text} bei 1280 px: {klein} Gruppe(n) verkleinert, {zu} zusammengeklappt");
                }
            }
            Pruefen("Stundenplanung");
            VertretungsmodusUmschalten();
            Pruefen("Vertretungsplanung");
            VertretungsmodusUmschalten();
            _ribbon.AktiveSeite = aktiv;
            WindowState = vorher.WindowState;
            if (WindowState == FormWindowState.Normal) Bounds = vorher.Bounds;
        }, -1, false);
        Schritt("27h_Vertretungsformate_Tageslisten", () =>
        {
            // Formate / Vertretung mit Spalte „Tagesliste“; eigenes Format anlegen (Format speichern als…) und löschen
            var fenster = Max(VertretungsformateOeffnen());
            var spalten = fenster.Raster.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToList();
            if (!spalten.SequenceEqual(new[] { "Name", "Langname", "Standard", "Art", "Tagesliste", "Art2", "Geschützt" })) throw new InvalidOperationException("Spalten Formate / Vertretung: " + string.Join(",", spalten));
            var liste = AppZustand.Einstellungen.VertretungsformateListe;
            var vorlage = liste.First(x => x.Langname == "Druck - Lehrer");
            // Sortierkriterien gehören zum Format und werden mit „Format speichern als…“ übernommen
            var einst = AppZustand.Einstellungen;
            var sortVorher = einst.VertretungsSortierung.GetValueOrDefault(vorlage.Langname);
            einst.VertretungsSortierung[vorlage.Langname] = new List<VertretungsSortierkriterium> { new() { Feld = "Std", Absteigend = true } };
            var neu = VertretungenFenster.FormatKopieren(vorlage, "Leli", "Vertretungen Lehrende (Selbsttest)");
            if (sortVorher is null) einst.VertretungsSortierung.Remove(vorlage.Langname); else einst.VertretungsSortierung[vorlage.Langname] = sortVorher;
            if (einst.VertretungsSortierung.GetValueOrDefault(neu.Langname) is not [{ Feld: "Std", Absteigend: true }]) throw new InvalidOperationException("Sortierkriterien nicht mit dem Format kopiert");
            neu.Tagesliste = true;
            fenster.Neuaufbau();
            if (fenster.Raster.Rows.Cast<DataGridViewRow>().All(r => (r.Cells["L"].Value as string) != neu.Langname)) throw new InvalidOperationException("Neues Format fehlt in Formate / Vertretung");
            var vf = (VertretungenFenster)FensterOeffnen("vertr")!;
            vf.AnsichtSetzen(neu.Langname);
            if (vf.AktuellesFormat != neu.Langname) throw new InvalidOperationException("Neues Format lässt sich nicht wählen: " + vf.AktuellesFormat);
            if (!Core.Vertretungsplanung.Vertretungsformate.Tageslisten(liste).Contains(neu)) throw new InvalidOperationException("Tagesliste nicht gesetzt");
            VertretungenFenster.FormatLoeschen(neu);
            if (vf.AktuellesFormat == neu.Langname || liste.Contains(neu)) throw new InvalidOperationException("Format nicht gelöscht");
            if (einst.VertretungsSortierung.ContainsKey(neu.Langname)) throw new InvalidOperationException("Sortierkriterien des gelöschten Formats bleiben stehen");
            // eigene Ansicht im früheren Speicherformat (Schlüssel = Kurzname) wird als Vertretungsformat übernommen
            einst.VertretungsFelder["StAlt"] = new Dictionary<string, string> { ["Nr"] = "a" };
            einst.EigeneVertretungsansichten = new List<EigeneVertretungsansicht> { new() { Name = "StAlt", Langname = "Alte Ansicht (Selbsttest)", Basis = "Lehrer - Standard" } };
            einst.EigeneAnsichtenUebernehmen();
            var alt = AppZustand.Einstellungen.VertretungsformateListe.FirstOrDefault(x => x.Langname == "Alte Ansicht (Selbsttest)");
            if (alt is not { Eigen: true, Art: Core.Vertretungsplanung.VertretungsformatArt.Lehrer } || einst.EigeneVertretungsansichten is not null
                || einst.VertretungsFelder.ContainsKey("StAlt") || !einst.VertretungsFelder.ContainsKey(alt.Langname))
                throw new InvalidOperationException("Eigene Ansicht älterer Einstellungen nicht übernommen");
            VertretungenFenster.FormatLoeschen(alt);
            // Einstellungsbaum der Vertretungsplanung mit Absenzkopf und Vertretungsnachrichten
            var dlg = VertretungsEinstellungenDialog.Anzeigen(this, 3);
            Warten(200);
            var knoten = VertretungsEinstellungenDialog.LetzteKnoten.Select(k => k.Text).ToList();
            dlg.Close();
            if (!knoten.Take(5).SequenceEqual(new[] { "Vtr-Zähler", "Absenzkopf", "Sonstiges", "Farben und Bezeichnungen", "Vertretungsnachrichten" }))
                throw new InvalidOperationException("Einstellungsbaum: " + string.Join(",", knoten));
            VertretungsmodusUmschalten();
        }, -1, false);
        Schritt("27a4_Seitenlayout_Liste", () =>
        {
            var kopf = new[] { "Name", "Langname", "Stunden" };
            var zeilen = AppZustand.D.Lehrer.Select(l => new[] { l.Kurzname, l.Langname, "1" }).ToList();
            var d = ListenDruck.SeitenlayoutAnzeigen(this, "Lehrerliste (Selbsttest)", kopf, new[] { 80, 200, 60 }, zeilen);
            Warten(400);
            var bild = d.Controls.OfType<PictureBox>().First(p => p.Name == "Vorschau").Image;
            if (bild is null) throw new InvalidOperationException("Listen-Seitenlayout ohne Vorschau");
        }, -1);
        Schritt("27e_Meldungsfenster_Design", () =>
        {
            // alle Hinweis-, Frage- und Fehlerfenster im Design der Anwendung (auch Raumfragen) – keine Windows-Meldungsfenster
            var arten = new (MeldungsArt Art, string Titel, string Text, string[] Knoepfe, bool Abbrechen)[]
            {
                (MeldungsArt.Warnung, "UntPlan - Hinweis", "Absenzgrund fehlt.", new[] { "OK" }, false),
                (MeldungsArt.Info, "UntPlan", "Stundenplanänderungen wurden nacherfasst.", new[] { "OK" }, false),
                (MeldungsArt.Frage, Ui.LoeschenTitel, Ui.LoeschenFrageText + "\n\n3 Absenzen\n\nDaraus entstandene Vertretungen werden entfernt.", new[] { "Ja", "Nein" }, false),
                (MeldungsArt.Warnung, "UntPlan - Raum belegt", "Raum R104 ist in der 3. Stunde bereits durch 7a/Ma/MÜL belegt.", new[] { "Verlegen und Raumvertretung für meinen Unterricht", "Kollision erzeugen" }, true),
                (MeldungsArt.Fehler, "UntPlan - Fehler", "Raum oder Raumgruppe \"X99\" ist nicht vorhanden.", new[] { "OK" }, false),
            };
            var x = 30;
            var y = 120;
            foreach (var a in arten)
            {
                var f = Ui.MeldungsFenster(a.Text, a.Titel, a.Art, a.Knoepfe, 0, a.Abbrechen, null, new System.Runtime.CompilerServices.StrongBox<int?>());
                f.StartPosition = FormStartPosition.Manual;
                if (x + f.Width > 1650) { x = 30; y += 260; }
                f.Location = new Point(x, y);
                f.Show(this);
                x += f.Width + 30;
                // wie im Vorbild: ohne Systemrahmen, helle Titelleiste in der Modusfarbe, Fläche in der Listenfarbe, flache Knöpfe ohne Fettdruck
                if (f.FormBorderStyle != FormBorderStyle.None || f.BackColor != Ui.MeldungFlaeche || f.Controls.Find("Knopfleiste", false) is not [Panel leiste] ||
                    leiste.BackColor != Ui.MeldungLeiste || f.AcceptButton is not Button std || std.FlatAppearance.BorderColor != Ui.MeldungKnopfRand || std.Font.Bold || std.BackColor != Ui.StandardKnopfFlaeche)
                    throw new InvalidOperationException($"Meldungsfenster „{a.Titel}“ nicht wie im Vorbild.");
                if (f is not Ui.MeldungsForm { TitelFarbe: var tf } || tf != Ui.MeldungTitel && tf != Ui.MeldungTitelAktiv) throw new InvalidOperationException($"Meldungsfenster „{a.Titel}“ ohne Titelleiste in der Modusfarbe.");
                // Titelleiste wie auf dem Bildschirm (eigene Zeichnung, kein Systemrahmen)
                Warten(150);
                using (var bild = new Bitmap(1, 1))
                {
                    using (var g = Graphics.FromImage(bild)) g.CopyFromScreen(f.PointToScreen(new Point(f.ClientSize.Width - 52, 4)), Point.Empty, new Size(1, 1));
                    var titel = bild.GetPixel(0, 0);
                    // ohne sichtbaren Desktop (CI-Runner) bzw. noch nicht gezeichnet: leere/schwarze Aufnahme – nicht messbar, kein Fehler
                    if (titel.A == 0 || (titel.R == 0 && titel.G == 0 && titel.B == 0))
                        log.Add($"INFO  Meldungsfenster „{a.Titel}“: Titelleiste am Bildschirm nicht messbar ({titel}) – geprüft wird die eingestellte Farbe");
                    else if (new[] { Ui.MeldungTitel, Ui.MeldungTitelAktiv }.All(c => Math.Abs(titel.R - c.R) + Math.Abs(titel.G - c.G) + Math.Abs(titel.B - c.B) > 12))
                        throw new InvalidOperationException($"Titelleiste des Meldungsfensters „{a.Titel}“ hat die Farbe {titel} statt {Ui.MeldungTitel} bzw. {Ui.MeldungTitelAktiv}.");
                }
                if (a.Text == "Absenzgrund fehlt." && (f.Width is < 200 or > 280 || f.Height is < 150 or > 200))
                    throw new InvalidOperationException($"Kurze Meldung nicht klein wie im Vorbild: {f.Width} × {f.Height}.");
                var knoepfe = f.Controls.Find("Knopfleiste", false)[0].Controls.OfType<Button>().Select(b => b.Text).ToList();
                if (knoepfe.Count != a.Knoepfe.Length + (a.Abbrechen ? 1 : 0)) throw new InvalidOperationException($"Meldungsfenster „{a.Titel}“: Knöpfe {string.Join(", ", knoepfe)}.");
            }
            // Raumfrage der Verlegung („Räume mitnehmen oder belassen?“) nutzt dasselbe Fenster
            var raum = Ui.AuswahlFenster("Die Stunde wird in einen anderen Raum verlegt.", "UntPlan - Räume mitnehmen oder belassen?", new[] { "Mitnehmen", "Belassen" }, 0, null, new System.Runtime.CompilerServices.StrongBox<int?>());
            if (raum.Controls.Find("Knopfleiste", false).Length != 1) throw new InvalidOperationException("Raumfrage nicht im Design der Anwendung.");
            raum.Dispose();
            log.Add("INFO  Meldungsfenster: Info, Frage, Warnung (Raum belegt), Fehler und Raumfrage im Design der Anwendung");
        }, -1);
        Schritt("27f_Dropdowns_nicht_fett", () =>
        {
            // Texte in Auswahllisten (auch Kürzel) nie fett – auch in einer fett schreibenden Umgebung
            using var gruppe = new GroupBox { Font = Ui.SchriftFett };
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            gruppe.Controls.Add(cb);
            Ui.ListenSchriftSetzen(cb);
            if (cb.Font.Bold) throw new InvalidOperationException("Auswahlliste in fetter Umgebung schreibt fett.");
            if (Ui.OhneFett(Ui.SchriftFett).Bold || Ui.OhneFett(new Font("Arial", 11f, FontStyle.Bold)).Bold) throw new InvalidOperationException("OhneFett liefert fette Schrift.");
            log.Add("INFO  Auswahllisten: Kurz- und Langnamen ohne Fettdruck");
        }, -1);
        Schritt("27c_Symbole", () =>
        {
            var namen = Symbole.Namen;
            using var bmp = new Bitmap(10 * 110, ((namen.Count + 9) / 10) * 64 + 10);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.White);
            for (var i = 0; i < namen.Count; i++)
            {
                var x = i % 10 * 110 + 10;
                var y = i / 10 * 64 + 6;
                g.DrawImage(Symbole.Get(namen[i], 32), x + 30, y);
                g.DrawImage(Symbole.Get(namen[i], 16), x + 70, y + 8);
                TextRenderer.DrawText(g, namen[i], Ui.SchriftKlein, new Rectangle(x - 5, y + 36, 105, 16), Color.Black, TextFormatFlags.HorizontalCenter);
            }
            bmp.Save(Path.Combine(ordner, "27c_Symbole_Uebersicht.png"));
            // nur FatCow: jede zugeordnete Datei ist in 16 und 32 px eingebettet, kein Name ohne Zuordnung
            var asm = typeof(Symbole).Assembly;
            var ohne = Symbole.Dateien.SelectMany(d => new[] { 16, 32 }.Where(s => asm.GetManifestResourceInfo($"FatCow.{s}.{d}.png") is null).Select(s => $"{s}/{d}")).ToList();
            if (ohne.Count > 0) throw new InvalidOperationException("FatCow-Dateien fehlen: " + string.Join(", ", ohne));
            if (Symbole.Fehlend.Count > 0) throw new InvalidOperationException("Symbole ohne FatCow-Zuordnung: " + string.Join(", ", Symbole.Fehlend));
            // graue Originalvarianten für deaktivierte Zustände (16x16-grey, 32x32-grey) zu jeder Datei vorhanden und über das Knopfbild auffindbar
            if (Symbole.GrauFehlend.Count > 0) throw new InvalidOperationException("Graue FatCow-Varianten fehlen: " + string.Join(", ", Symbole.GrauFehlend));
            if (Symbole.Grau(Symbole.Get("drucken", 16)) is not { Width: 16 } grau16 || Symbole.Grau("drucken", 32) is not { Width: 32 })
                throw new InvalidOperationException("Graue Variante zu „drucken“ nicht gefunden.");
            var bunt = Symbole.Get("drucken", 16);
            var gleich = true;
            for (var yy = 0; yy < 16 && gleich; yy++) for (var xx = 0; xx < 16; xx++) if (bunt.GetPixel(xx, yy) != grau16.GetPixel(xx, yy)) { gleich = false; break; }
            if (gleich) throw new InvalidOperationException("Graue Variante gleicht dem farbigen Symbol.");
            log.Add($"INFO  Symbole: {namen.Count} Programmnamen, {Symbole.Dateien.Count} FatCow-Dateien (16 und 32 px), graue Varianten vorhanden, keine gezeichneten Symbole");
        }, -1);
        Schritt("28_Speichern_Laden", () =>
        {
            var pfad = Path.Combine(ordner, "beispiel" + Dokument.Dateiendung);
            var e = AppZustand.Einstellungen;
            var ansichtVorher = e.Vertretungsansicht;
            var formatVorher = e.Stundenplanformate.GetValueOrDefault("Selbsttest");
            var doc = AppZustand.Doc;
            try
            {
                // exklusiver Zugriff: Sperre anlegen, zweiter Versuch wird erkannt
                var sperre = Dateisperre.Anfordern(pfad);
                if (sperre.Status != SperrStatus.Erhalten) throw new InvalidOperationException("Sperre nicht erhalten: " + sperre.Meldung);
                doc.Sperre = sperre.Sperre;
                var zweiter = Dateisperre.Anfordern(pfad);
                if (zweiter.Status != SperrStatus.Belegt || !zweiter.Meldung.Contains(Environment.MachineName))
                    throw new InvalidOperationException($"Zweiter Sperrversuch nicht erkannt ({zweiter.Status})");
                if (!File.Exists(pfad + Dateisperre.Endung)) throw new InvalidOperationException("Sperrdatei fehlt");

                // Ansichtseinstellung ändern → Dokument gilt als geändert → speichern
                doc.Speichern(pfad);
                e.Vertretungsansicht = "Lehrer - Standard";
                e.Stundenplanformate["Selbsttest"] = "Format aus der Datei";
                e.Speichern();
                if (!doc.IstGeaendert) throw new InvalidOperationException("Geänderte Ansichtseinstellung markiert das Dokument nicht als geändert");
                doc.Speichern(pfad);
                if (doc.IstGeaendert) throw new InvalidOperationException("Nach dem Speichern noch geändert");

                // lokal zurückstellen, laden → wiederhergestellt
                e.Vertretungsansicht = "Raum - Standard";
                e.Stundenplanformate["Selbsttest"] = "lokal";
                var geladen = Dokument.Laden(pfad);
                if (geladen.Daten.Unterrichte.Count != AppZustand.D.Unterrichte.Count) throw new InvalidOperationException("Laden lieferte andere Daten");
                if (geladen.Daten.Ansichtseinstellungen is null) throw new InvalidOperationException("Ansichtseinstellungen fehlen in der Datei");
                e.AnsichtUebernehmen(geladen.Daten.Ansichtseinstellungen);
                if (e.Vertretungsansicht != "Lehrer - Standard" || e.Stundenplanformate.GetValueOrDefault("Selbsttest") != "Format aus der Datei")
                    throw new InvalidOperationException("Ansichtseinstellungen nach dem Laden nicht wiederhergestellt");
                if (!e.Fenstergruppen.ContainsKey(AppZustand.Vertretungsmodus ? GruppeVertretung : GruppeStundenplan))
                    throw new InvalidOperationException("Fensteranordnung des Modus nicht in der Datei");

                // schreibgeschützt: Speichern in dieselbe Datei wird verweigert
                geladen.Schreibgeschuetzt = true;
                try { geladen.Speichern(pfad); throw new InvalidOperationException("Schreibgeschützte Datei wurde gespeichert"); }
                catch (InvalidOperationException ex) when (ex.Message.Contains("schreibgeschützt geöffnet")) { /* erwartet */ }

                // Freigabe: danach ist wieder ein Zugriff möglich
                doc.Sperre = null;
                sperre.Sperre!.Freigeben();
                if (File.Exists(pfad + Dateisperre.Endung)) throw new InvalidOperationException("Sperrdatei nach Freigabe noch vorhanden");
                var neu = Dateisperre.Anfordern(pfad);
                if (neu.Status != SperrStatus.Erhalten) throw new InvalidOperationException("Nach Freigabe keine Sperre möglich");
                neu.Sperre!.Freigeben();
            }
            finally
            {
                doc.Sperre?.Freigeben();
                doc.Sperre = null;
                e.Vertretungsansicht = ansichtVorher;
                if (formatVorher is null) e.Stundenplanformate.Remove("Selbsttest"); else e.Stundenplanformate["Selbsttest"] = formatVorher;
                e.AnsichtStandMerken();
            }
        });
        Schritt("R3A_Auswahllisten_einheitlich", () =>
        {
            // R3-A: jede Auswahlliste jeder Maske nutzt denselben Baustein (Kurz-/Langname, Suche, Mausradschutz, nie fett) und
            // Auswahllisten mit Lehrkräften sind überall gleich sortiert und gleich breit
            List<string> lehrerSortiert = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Lehrer).Select(l => l.Kurzname).ToList();
            List<string> fehler = new();
            var felder = 0;
            var zellen = 0;
            List<(string Ort, int Breite)> lehrerListen = new();
            IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(k => new[] { k }.Concat(Alle(k)));
            void LehrerReihenfolge(string ort, ComboBox cb)
            {
                var namen = cb.Items.Cast<object>().Select(o => cb.GetItemText(o) ?? "").ToList();
                var lehrer = namen.Where(n => lehrerSortiert.Contains(n)).ToList();
                if (lehrer.Count < Math.Max(3, lehrerSortiert.Count * 3 / 4)) return;
                if (!lehrer.SequenceEqual(lehrerSortiert.Where(lehrer.Contains))) fehler.Add($"{ort}: Lehrkräfte anders sortiert ({string.Join(",", lehrer.Take(5))} …)");
                lehrerListen.Add((ort, cb.DropDownWidth));
            }
            void FeldPruefen(string ort, ComboBox cb)
            {
                felder++;
                cb.Focus();
                Warten(40);
                Steuerelemente.Auswahlbreite.Vereinheitlichen(cb);
                if (!Steuerelemente.Auswahlbreite.Einheitlich(cb)) fehler.Add($"{ort}: nicht der gemeinsame Baustein");
                if (cb.Font.Bold) fehler.Add($"{ort}: fett");
                if (cb.Items.Count == 0 || !Steuerelemente.ListenSuche.IstEingerichtet(cb)) return;
                cb.DroppedDown = true;
                Warten(60);
                var noetig = Math.Min(Steuerelemente.ListenSuche.BenoetigteBreite(cb, langname: Steuerelemente.ListenSuche.Langname), 760);
                if (cb.DropDownWidth < Math.Min(noetig, Steuerelemente.ListenSuche.MindestListenbreite)) fehler.Add($"{ort}: Liste {cb.DropDownWidth} px schmaler als {noetig} px");
                if (cb.MaxDropDownItems != Steuerelemente.ListenSuche.SichtbareEintraege) fehler.Add($"{ort}: {cb.MaxDropDownItems} statt {Steuerelemente.ListenSuche.SichtbareEintraege} sichtbare Einträge");
                LehrerReihenfolge(ort, cb);
                cb.DroppedDown = false;
            }
            void ZellePruefen(string ort, DataGridView g, DataGridViewComboBoxColumn spalte)
            {
                var zeile = g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => !r.IsNewRow && r.Visible && !r.Cells[spalte.Index].ReadOnly && r.Cells[spalte.Index] is DataGridViewComboBoxCell);
                if (zeile is null) return;
                try
                {
                    g.CurrentCell = zeile.Cells[spalte.Index];
                    g.BeginEdit(true);
                    Warten(80);
                    if (g.EditingControl is not ComboBox cb) return;
                    zellen++;
                    if (!Steuerelemente.SuchKombi.IstAktiv(g)) fehler.Add($"{ort}: Tabelle ohne Direktsuche");
                    if (!Steuerelemente.ListenSuche.IstEingerichtet(cb)) fehler.Add($"{ort}: Zelle nicht der gemeinsame Baustein");
                    if (!Steuerelemente.ListenSuche.HatMausradSchutz(cb)) fehler.Add($"{ort}: Zelle ohne Mausradschutz");
                    if (cb.Font.Bold) fehler.Add($"{ort}: Zelle fett");
                    if (cb.MaxDropDownItems != Steuerelemente.ListenSuche.SichtbareEintraege) fehler.Add($"{ort}: Zelle {cb.MaxDropDownItems} sichtbare Einträge");
                    cb.DroppedDown = true;
                    Warten(60);
                    LehrerReihenfolge(ort, cb);
                    cb.DroppedDown = false;
                }
                finally { g.CancelEdit(); g.EndEdit(); }
            }
            void FormPruefen(string name, Form f)
            {
                Steuerelemente.Auswahlbreite.AlleErfassen();
                Warten(150);
                foreach (var cb in Alle(f).OfType<ComboBox>().Where(c => c.Visible && c.Enabled && c is not IDataGridViewEditingControl).ToList())
                    FeldPruefen($"{name}/{(cb.Name is { Length: > 0 } n ? n : cb.Parent?.GetType().Name + ":" + cb.Text)}", cb);
                foreach (var ts in Alle(f).OfType<ToolStrip>().ToList())
                    foreach (var tc in ts.Items.OfType<ToolStripComboBox>().Where(x => x.Visible && x.Enabled).ToList())
                        FeldPruefen($"{name}/Leiste:{tc.Text}", tc.ComboBox);
                foreach (var g in Alle(f).OfType<DataGridView>().Where(x => x.Visible && !x.ReadOnly && x.RowCount > 0).ToList())
                    foreach (var spalte in g.Columns.OfType<DataGridViewComboBoxColumn>().Where(c => c.Visible && !c.ReadOnly).ToList())
                        ZellePruefen($"{name}/{g.Name}.{spalte.HeaderText}", g, spalte);
            }
            foreach (var schluessel in new[] { "vertr", "abw", "veranst", "klaus", "bereit", "pause", "vorm", "st:Lehrer", "st:Klasse", "st:Raum", "st:Fach", "u:Klasse", "u:Lehrer" })
            {
                AlleSchliessen();
                if (FensterOeffnen(schluessel) is not { } f) { fehler.Add($"{schluessel}: Fenster fehlt"); continue; }
                f.WindowState = FormWindowState.Maximized;
                Warten(300);
                FormPruefen(schluessel, f);
            }
            AlleSchliessen();
            // ein beliebiges Fenster (keine Ableitung von Dialog): wird programmweit erfasst – Felder und Tabellenzellen gleich
            using (var d = new Form { Text = "R3A", Size = new Size(520, 300), StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = false })
            {
                var lehrer = ElementListe.Combo(ElementTyp.Lehrer, null);
                lehrer.SetBounds(10, 10, 120, 24);
                var kurz = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Items = { "Standard", "links", "rechts" }, SelectedIndex = 0 };
                kurz.SetBounds(140, 10, 100, 24);
                var frei = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Items = { "2025/2026", "2026/2027" }, Text = "frei" };
                frei.SetBounds(250, 10, 100, 24);
                var g = new DataGridView { Left = 10, Top = 50, Width = 480, Height = 180, AllowUserToAddRows = false, Name = "R3A" };
                g.Columns.Add(new DataGridViewComboBoxColumn { Name = "L", HeaderText = "Lehrer", Width = 60, DataSource = new[] { "" }.Concat(lehrerSortiert).ToList() });
                d.Controls.AddRange(new Control[] { lehrer, kurz, frei, g });
                d.Show(this);
                g.Rows.Add("");
                Warten(300);
                FormPruefen("Fenster", d);
                if (!Steuerelemente.ListenSuche.IstFrei(frei)) fehler.Add("freies Feld nicht als frei erkannt");
                if (lehrerListen.Count > 1 && lehrerListen.Select(x => x.Breite).Distinct().Count() > 2)
                    log.Add("INFO  Lehrerlisten-Breiten: " + string.Join(", ", lehrerListen.Select(x => $"{x.Ort}={x.Breite}")));
                // Verhalten: Tippen springt, Enter übernimmt (wie ein Klick), Esc stellt her, ungültig bleibt beim alten Wert, Mausrad blättert
                log.Add("INFO  " + AuswahlVerhaltenPruefen("Dialogfeld Lehrer", lehrer, lehrerSortiert));
                log.Add("INFO  " + AuswahlVerhaltenPruefen("Dialogfeld kurz", kurz, new List<string> { "Standard", "links", "rechts" }));
                d.Close();
            }
            // gleiches Verhalten im Kopfbereich bzw. in einer Tabellenzelle der Vertretungsliste
            if (FensterOeffnen("vertr") is VertretungenFenster vf)
            {
                Max(vf);
                Warten(400);
                var g = Alle(vf).OfType<DataGridView>().FirstOrDefault(x => x.Columns.Contains("Vertreter"));
                var zeile = g?.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible && !r.Cells["Vertreter"].ReadOnly && r.Cells["Vertreter"] is DataGridViewComboBoxCell);
                if (g != null && zeile != null)
                {
                    g.CurrentCell = zeile.Cells["Vertreter"];
                    g.BeginEdit(true);
                    Warten(150);
                    if (g.EditingControl is ComboBox zc)
                    {
                        var vorher = zc.Text;
                        zc.Text = "xq§";
                        Aufrufen(zc, "OnTextUpdate", EventArgs.Empty);
                        Aufrufen(zc, "OnKeyDown", new KeyEventArgs(Keys.Enter));
                        Warten(60);
                        if (zc.Text != vorher) fehler.Add($"Vertreterzelle: ungültige Eingabe übernommen („{zc.Text}“ statt „{vorher}“)");
                        if (Steuerelemente.ListenSuche.LetzterHinweis?.Contains("xq§") != true) fehler.Add("Vertreterzelle: kein Hinweis auf die ungültige Eingabe");
                        // Mausrad über der zugeklappten Zellliste: wie überall ein Eintrag weiter
                        var iVor = zc.SelectedIndex;
                        var rad = new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, -120);
                        Aufrufen(zc, "OnMouseWheel", rad);
                        if (!rad.Handled || zc.SelectedIndex != Math.Min(iVor + 1, zc.Items.Count - 1)) fehler.Add($"Vertreterzelle: Mausrad blättert nicht ({iVor} → {zc.SelectedIndex})");
                    }
                    g.CancelEdit();
                    g.EndEdit();
                }
            }
            log.Add($"INFO  Auswahllisten geprüft: {felder} Felder, {zellen} Tabellenzellen, {lehrerListen.Count} Lehrerlisten");
            if (felder < 6 || zellen < 6) throw new InvalidOperationException($"Zu wenige Auswahllisten gefunden ({felder} Felder, {zellen} Zellen).");
            if (fehler.Count > 0) throw new InvalidOperationException("Auswahllisten uneinheitlich: " + string.Join("; ", fehler.Take(15)));
        }, -1);
        // Tabellen nach dem Bildlauf: Der Bildschirm muss genau so aussehen wie nach vollständigem Neuzeichnen (keine mitgewanderten Rahmenlinien)
        Schritt("V99_Tabellen_Bildlauf", () =>
        {
            var fehler = new List<string>();
            var geprueft = 0;
            void Fenster(string name, Form f)
            {
                f.WindowState = FormWindowState.Normal;
                f.Size = new Size(820, 330);
                f.BringToFront();
                f.Activate();
                Warten(500);
                foreach (var g in AlleTabellen(f).Where(g => g.Visible && g.Height > 60 && g.RowCount > 0 && g.DisplayedRowCount(false) + 3 < g.Rows.GetRowCount(DataGridViewElementStates.Visible)))
                {
                    geprueft++;
                    var abweichend = BildlaufPruefen(g);
                    log.Add($"INFO  Bildlauf {name}/{g.Name}: {(abweichend.Length == 0 ? "sauber" : abweichend)}");
                    if (abweichend.Length > 0) fehler.Add($"{name}/{g.Name}: {abweichend}");
                }
            }
            using (var d = new Form { Text = "Bildlauf", StartPosition = FormStartPosition.CenterScreen })
            {
                var g = new DataGridView { Name = "Probe", Dock = DockStyle.Fill, BorderStyle = BorderStyle.Fixed3D, AllowUserToAddRows = false };
                for (var i = 0; i < 12; i++) g.Columns.Add(new DataGridViewTextBoxColumn { Name = "S" + i, HeaderText = "Spalte " + i, Width = 90 });
                Ui.RasterGestalten(g);
                d.Controls.Add(g);
                d.Show(this);
                for (var i = 0; i < 80; i++) g.Rows.Add(Enumerable.Range(0, 12).Select(x => (object)$"Wert {i}/{x}").ToArray());
                Fenster("Probe", d);
            }
            Fenster("Lehrer", Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer)));
            Fenster("Fächer", Oeffnen<StammdatenFenster>("st:Fach", () => new StammdatenFenster(ElementTyp.Fach)));
            Fenster("Unterricht", Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
            if (FensterOeffnen("vertr") is { } vf) Fenster("Vertretungen", vf);
            if (geprueft < 3) throw new InvalidOperationException($"zu wenige Tabellen geprüft ({geprueft})");
            if (fehler.Count > 0) throw new InvalidOperationException("Reste nach dem Bildlauf: " + string.Join("; ", fehler));
        }, -1);
        Schritt("R3A_Auswahlliste_Bild", () =>
        {
            // Bildschirmfoto einer geöffneten Auswahlliste in einem Formularfeld (Kurzname | Langname, nach unten, nicht fett)
            var d = new Form { Text = "Auswahlliste", Size = new Size(420, 520), StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = false };
            var lehrer = ElementListe.Combo(ElementTyp.Lehrer, AppZustand.D.Lehrer.FirstOrDefault()?.Id);
            lehrer.SetBounds(20, 20, 120, 24);
            d.Controls.Add(lehrer);
            d.Show(this);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            Warten(200);
            lehrer.Focus();
            Steuerelemente.Auswahlbreite.Vereinheitlichen(lehrer);
            Warten(100);
            lehrer.DroppedDown = true;
            Warten(300);
            Foto(Path.Combine(ordner, "R3A_Auswahlliste_offen.png"));
            lehrer.DroppedDown = false;
            d.Close();
        }, -1);
        // ---------------------------------------------------------------- R3B: einheitliches, verlässliches Eingabeverhalten in allen Masken
        // Tasten werden wie vom Benutzer gesendet (Enter/Esc als Fensternachricht an das Eingabefeld, Tastenkombinationen über die
        // gemeinsame Tastenverarbeitung); jede Maske muss gleich reagieren, sonst wird der Schritt rot.
        DataGridView R3BTabelle(Form f) => Ui.Tabellen(f).Where(g => g.Visible && g.Width > 40 && g.Height > 40).OrderByDescending(g => g.Width * g.Height).First();
        string R3BSchl(DataGridViewRow r) => Steuerelemente.Tabellenbedienung.ZeilenSchluessel(r) ?? "#" + r.Index;
        DataGridViewCell? R3BZelle(DataGridView g, string schluessel, int spalte) =>
            g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => R3BSchl(r) == schluessel) is { } r && spalte < g.Columns.Count ? r.Cells[spalte] : null;
        string R3BText(DataGridViewCell? c) => c is null ? "<Zeile fehlt>" : Steuerelemente.NurText.ZellText(c);
        void R3BTaste(Control ziel, Keys taste)
        {
            R3BPostMessage(ziel.Handle, 0x100, (IntPtr)(int)taste, IntPtr.Zero);
            R3BPostMessage(ziel.Handle, 0x101, (IntPtr)(int)taste, (IntPtr)unchecked((int)0xC0000001));
            Warten(150);
        }
        void R3BKombi(DataGridView g, Keys keys) { Steuerelemente.Tabellenbedienung.Senden(g, keys); Warten(350); }
        void R3BWaehlen(DataGridView g, DataGridViewCell? z)
        {
            if (z is null) return;
            g.ClearSelection();
            g.CurrentCell = z;
            if (g.SelectionMode == DataGridViewSelectionMode.FullRowSelect) z.OwningRow.Selected = true; else z.Selected = true;
            Warten(80);
        }
        void R3BMaske(string maske, Form f, string[] spaltenWunsch, bool historie)
        {
            Warten(400);
            // neue Fenster werden sonst erst im Leerlauf erfasst (im Selbsttest läuft kein Leerlauf)
            Steuerelemente.Auswahlbreite.AlleErfassen();
            f.Activate();
            var g = R3BTabelle(f);
            g.Focus();
            var fehler = new List<string>();
            var spalte = spaltenWunsch.Select(n => g.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Name == n || c.HeaderText == n)).FirstOrDefault(c => c != null)
                ?? throw new InvalidOperationException($"{maske}: keine Spalte {string.Join("/", spaltenWunsch)}");
            if (!spalte.Visible) { spalte.Visible = true; Warten(100); }
            var zeile = g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible && r.Tag != null && Steuerelemente.Tabellenbedienung.ZelleAenderbar(r.Cells[spalte.Index]))
                ?? throw new InvalidOperationException($"{maske}: keine änderbare Zeile in Spalte „{spalte.HeaderText}“");
            var key = R3BSchl(zeile);
            var si = spalte.Index;
            var original = R3BText(zeile.Cells[si]);
            var neu = original == "R3B-Eingabe" ? "R3B-Eingabe2" : "R3B-Eingabe";
            void Zurueck()
            {
                if (historie) { R3BKombi(g, Keys.Control | Keys.Z); return; }
                if (R3BZelle(g, key, si) is { } z) { Steuerelemente.Tabellenbedienung.Setzen(g, z, original); Warten(300); }
            }

            // 1. F2 bearbeitet, Esc verwirft die laufende Eingabe
            R3BWaehlen(g, R3BZelle(g, key, si));
            R3BKombi(g, Keys.F2);
            if (!g.IsCurrentCellInEditMode || g.EditingControl is not TextBox tb1) fehler.Add("F2 startet keine Bearbeitung");
            else
            {
                tb1.Text = neu;
                R3BTaste(tb1, Keys.Escape);
                Warten(200);
                if (g.IsCurrentCellInEditMode) fehler.Add("Esc beendet die Bearbeitung nicht");
                if (R3BText(R3BZelle(g, key, si)) != original) fehler.Add($"Esc verwirft die Eingabe nicht („{R3BText(R3BZelle(g, key, si))}“)");
            }

            // 2. Enter prüft und übernimmt die Eingabe und springt zum nächsten Feld
            // ganze Historie vergleichen: bei voller Historie (50 Stufen) bleibt die Anzahl gleich und der letzte Text kann
            // derselbe sein („Klausur geändert“) – dann verschiebt sich trotzdem die Liste um einen Eintrag
            var historieVorher = AppZustand.Doc.Historie;
            R3BWaehlen(g, R3BZelle(g, key, si));
            g.BeginEdit(true);
            Warten(80);
            if (g.EditingControl is TextBox tb2)
            {
                tb2.Text = neu;
                R3BTaste(tb2, Keys.Enter);
                Warten(500);
                if (g.IsCurrentCellInEditMode) fehler.Add("Enter beendet die Bearbeitung nicht");
                if (R3BText(R3BZelle(g, key, si)) != neu) fehler.Add($"Enter übernimmt die Eingabe nicht („{R3BText(R3BZelle(g, key, si))}“)");
                if (g.CurrentCell is { } cc && R3BSchl(cc.OwningRow) == key && cc.ColumnIndex == si) fehler.Add("Enter springt nicht zum nächsten Feld");
                if (historie && AppZustand.Doc.Historie.SequenceEqual(historieVorher)) fehler.Add($"Eingabe steht nicht in der Historie ({historieVorher.Count} Stufen, zuletzt „{historieVorher.FirstOrDefault()}“)");
            }
            else fehler.Add("Bearbeitung lässt sich nicht starten");

            // 3. Strg+Z / Strg+Y wirken in der Maske, mit Hinweis in der Statuszeile; die Zeile bleibt aktuell
            if (historie && R3BText(R3BZelle(g, key, si)) == neu)
            {
                R3BWaehlen(g, R3BZelle(g, key, si));
                R3BKombi(g, Keys.Control | Keys.Z);
                if (R3BText(R3BZelle(g, key, si)) != original) fehler.Add($"Strg+Z stellt den Wert nicht wieder her („{R3BText(R3BZelle(g, key, si))}“)");
                if (!Ui.LetzterHinweis.StartsWith("Rückgängig:", StringComparison.Ordinal)) fehler.Add($"kein Statuszeilen-Hinweis nach Strg+Z („{Ui.LetzterHinweis}“)");
                if (g.CurrentCell is null || R3BSchl(g.CurrentCell.OwningRow) != key) fehler.Add("nach Strg+Z steht der Cursor nicht mehr auf der bearbeiteten Zeile");
                R3BKombi(g, Keys.Control | Keys.Y);
                if (R3BText(R3BZelle(g, key, si)) != neu) fehler.Add("Strg+Y stellt die Änderung nicht wieder her");
                if (!Ui.LetzterHinweis.StartsWith("Wiederhergestellt:", StringComparison.Ordinal)) fehler.Add($"kein Statuszeilen-Hinweis nach Strg+Y („{Ui.LetzterHinweis}“)");
                R3BKombi(g, Keys.Control | Keys.Z);
            }
            else if (!historie) Zurueck();
            if (R3BText(R3BZelle(g, key, si)) != original) fehler.Add("Ausgangswert nicht wiederhergestellt");

            // 4. Strg+V fügt ein (eine Rückgängig-Stufe), Strg+C kopiert die markierten Zellen
            R3BWaehlen(g, R3BZelle(g, key, si));
            var ablage = Steuerelemente.NurText.Kopieren(neu) && Steuerelemente.NurText.Einfuegetext() == neu;
            if (ablage) R3BKombi(g, Keys.Control | Keys.V);
            else { Steuerelemente.Tabellenbedienung.Einfuegen(g, neu); Warten(350); }
            if (R3BText(R3BZelle(g, key, si)) != neu) fehler.Add($"Strg+V fügt nicht ein („{R3BText(R3BZelle(g, key, si))}“)");
            else
            {
                if (ablage)
                {
                    Steuerelemente.NurText.Kopieren("leer");
                    R3BWaehlen(g, R3BZelle(g, key, si));
                    R3BKombi(g, Keys.Control | Keys.C);
                    var kopiert = Steuerelemente.NurText.Einfuegetext() ?? "";
                    // Zeilenmarkierung kopiert die ganze Zeile, Zellmarkierung die Zelle
                    if (g.SelectionMode == DataGridViewSelectionMode.FullRowSelect ? !kopiert.Split('\t').Contains(neu) : kopiert != neu) fehler.Add($"Strg+C kopiert die Zelle nicht („{Steuerelemente.NurText.Einfuegetext()}“)");
                }
                Zurueck();
                if (R3BText(R3BZelle(g, key, si)) != original) fehler.Add("Einfügen nicht als eine Rückgängig-Stufe");
            }

            // 5. Entf leert das Feld (rückgängig mit Strg+Z)
            if (original.Length > 0)
            {
                R3BWaehlen(g, R3BZelle(g, key, si));
                R3BTaste(g, Keys.Delete);
                Warten(350);
                if (R3BText(R3BZelle(g, key, si)) != "" && !Ui.LetzterHinweis.Contains("nicht übernommen")) fehler.Add($"Entf leert das Feld nicht („{R3BText(R3BZelle(g, key, si))}“)");
                if (R3BText(R3BZelle(g, key, si)) == "") Zurueck();
                if (R3BText(R3BZelle(g, key, si)) != original) fehler.Add("Wert nach Entf nicht wiederherstellbar");
            }

            // 6. Strg+E / Strg+F passen die Spaltenbreiten an
            if (g.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible && c.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill && c.HeaderText.Length > 3 && c.Resizable != DataGridViewTriState.False) is { } breit)
            {
                var alt = breit.Width;
                foreach (var (taste, name) in new[] { (Keys.E, "Strg+E"), (Keys.F, "Strg+F") })
                {
                    breit.Width = Math.Max(breit.MinimumWidth, 6);
                    var schmal = breit.Width;
                    R3BKombi(g, Keys.Control | taste);
                    if (breit.Width <= schmal) fehler.Add($"{name} passt die Spaltenbreite nicht an");
                }
                breit.Width = alt;
            }

            // 7. Löschen: überall dieselbe Rückfrage (auch bei Mehrfachauswahl); „Nein“ löscht nichts
            var antwortVorher = Ui.FrageAntwort;
            var infoVorher = Ui.InfoAntwort;
            var gestellt = new List<string>();
            var info = new List<string>();
            var zeilenVorher = g.Rows.Count;
            var stufenVorher = AppZustand.Doc.Historie.Count;
            var rueckText = AppZustand.Doc.RueckgaengigText;
            try
            {
                Ui.FrageAntwort = (t, _) => { gestellt.Add(t); return false; };
                Ui.InfoAntwort = (t, _) => info.Add(t);
                if (Steuerelemente.Tabellenbedienung.LoeschKnopf(g) is null) fehler.Add("kein Knopf „Löschen“ für Strg+Entf");
                R3BWaehlen(g, R3BZelle(g, key, si));
                R3BKombi(g, Keys.Control | Keys.Delete);
                var andere = g.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && r.Tag != null && R3BSchl(r) != key && r.Tag.GetType() == zeile.Tag!.GetType())
                    // Vertretungen aus Absenzen/Veranstaltungen sind nicht löschbar – für die Mehrfachauswahl eine löschbare Zeile wählen
                    .OrderBy(r => r.Tag is Vertretung v && Core.Vertretungsplanung.Vertretungen.IstAbgeleitet(v) ? 1 : 0).FirstOrDefault();
                if (andere != null)
                {
                    R3BWaehlen(g, R3BZelle(g, key, si));
                    if (g.SelectionMode == DataGridViewSelectionMode.FullRowSelect) andere.Selected = true; else andere.Cells[si].Selected = true;
                    R3BKombi(g, Keys.Control | Keys.Delete);
                }
                var einheitlich = gestellt.Where(t => t.StartsWith(Ui.LoeschenFrageText, StringComparison.Ordinal)).ToList();
                if (einheitlich.Count == 0 && info.Count == 0) fehler.Add($"Rückfrage vor dem Löschen fehlt bzw. weicht ab: {string.Join(" / ", gestellt)}");
                if (gestellt.Count > einheitlich.Count) fehler.Add($"Rückfrage mit abweichendem Wortlaut: {string.Join(" / ", gestellt.Except(einheitlich))}");
                if (andere != null && einheitlich.Count >= 2 && !einheitlich[^1].Contains("\n\n2 ")) fehler.Add($"Mehrfachauswahl: Rückfrage nennt nicht 2 Datensätze ({einheitlich[^1].Replace("\n", " ")})");
                if (g.Rows.Count != zeilenVorher || AppZustand.Doc.Historie.Count != stufenVorher || AppZustand.Doc.RueckgaengigText != rueckText) fehler.Add("mit „Nein“ wurde trotzdem gelöscht");
                log.Add($"INFO  R3B {maske}: Rückfrage „{(einheitlich.FirstOrDefault() ?? info.FirstOrDefault() ?? "").Replace("\n", " ")}“");
            }
            finally
            {
                Ui.FrageAntwort = antwortVorher;
                Ui.InfoAntwort = infoVorher;
            }
            if (fehler.Count > 0) throw new InvalidOperationException($"{maske} weicht vom einheitlichen Eingabeverhalten ab: " + string.Join("; ", fehler));
            log.Add($"INFO  R3B {maske}: F2/Esc/Enter/Strg+Z/Strg+Y/Strg+C/Strg+V/Entf/Strg+E/Strg+F/Löschen einheitlich (Spalte „{spalte.HeaderText}“)");
        }
        void R3BVertretungsmodus(bool an)
        {
            if (AppZustand.Vertretungsmodus != an) { VertretungsmodusUmschalten(); Warten(300); }
            if (an) AppZustand.DatumSetzen(tag);
        }
        Schritt("R3B_Stammdaten_Lehrer", () => { R3BVertretungsmodus(false); R3BMaske("Lehrer", Max(Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer))), new[] { "Langname" }, true); }, 1);
        Schritt("R3B_Stammdaten_Faecher", () => { R3BVertretungsmodus(false); R3BMaske("Fächer", Max(Oeffnen<StammdatenFenster>("st:Fach", () => new StammdatenFenster(ElementTyp.Fach))), new[] { "Langname" }, true); }, 1);
        Schritt("R3B_Unterricht", () => { R3BVertretungsmodus(false); R3BMaske("Unterricht", Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse))), new[] { "Text", "Zeilentext" }, true); }, 1);
        Schritt("R3B_Ferien", () => { R3BVertretungsmodus(false); R3BMaske("Ferien", Max(Oeffnen<FerienFenster>("ferien", () => new FerienFenster())), new[] { "L" }, false); }, 0);
        Schritt("R3B_Absenzen", () => { R3BVertretungsmodus(true); R3BMaske("Absenzen", Max(FensterOeffnen("abw")!), new[] { "T" }, true); }, -1);
        Schritt("R3B_Veranstaltungen", () => { R3BVertretungsmodus(true); R3BMaske("Veranstaltungen", Max(FensterOeffnen("veranst")!), new[] { "T" }, true); }, -1);
        Schritt("R3B_Vertretungen", () =>
        {
            R3BVertretungsmodus(true);
            // Einzelzeilen prüfen: eine zusammengefasste Veranstaltungszeile zeigt nach dem Leeren wieder den Namen der Veranstaltung
            // (wie im Vorbild) – sonst hinge der Schritt davon ab, ob am Tag eine Veranstaltung liegt
            var vorher = AppZustand.Einstellungen.VeranstaltungenZusammenfassen;
            AppZustand.Einstellungen.VeranstaltungenZusammenfassen = false;
            try { R3BMaske("Vertretungen", Max(FensterOeffnen("vertr")!), new[] { "Text" }, true); }
            finally { AppZustand.Einstellungen.VeranstaltungenZusammenfassen = vorher; }
        }, -1);
        Schritt("R3B_Klausuren", () =>
        {
            R3BVertretungsmodus(true);
            if (!AppZustand.D.Klausuren.Any(k => k.Datum == tag && !k.Importiert))
                AppZustand.Doc.Aendern("R3B Testklausur", AenderungsArt.Vertretung, d => d.Klausuren.Add(new Klausur
                {
                    Id = d.NeueId(), Name = "R3B", Datum = tag, StundeVon = 1, StundeBis = 1, KlassenIds = new() { d.Klassen[0].Id }, Text = "Probe", Aktiv = true, UnterrichtEntfaellt = false,
                }));
            R3BMaske("Klausuren", Max(FensterOeffnen("klaus")!), new[] { "T" }, true);
        }, -1);
        Schritt("R3B_Vormerkungen", () =>
        {
            R3BVertretungsmodus(true);
            if (AppZustand.D.Vormerkungen.Count == 0)
                AppZustand.Doc.Aendern("R3B Testvormerkung", AenderungsArt.Vertretung, d => d.Vormerkungen.Add(new Vormerkung
                {
                    Id = d.NeueId(), Quelle = VormerkungsQuelle.Konkret, Stunden = 1, FachId = d.Faecher[0].Id, LehrerIds = new() { d.Lehrer[0].Id }, Text = "Probe",
                }));
            R3BMaske("Vormerkungen", Max(FensterOeffnen("vorm")!), new[] { "T" }, true);
        }, -1);
        // ungültige Eingabe: Hinweis in Statuszeile/Tooltip, kein Meldungsfenster, Eingabe bleibt zur Korrektur stehen, Esc verwirft sie
        Schritt("R3B_Ungueltige_Eingabe", () =>
        {
            R3BVertretungsmodus(true);
            var f = Max(FensterOeffnen("veranst")!);
            Warten(400);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            var g = R3BTabelle(f);
            var zeile = g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is Veranstaltung) ?? throw new InvalidOperationException("keine Veranstaltung");
            var key = R3BSchl(zeile);
            var si = g.Columns["SV"]!.Index;
            var original = R3BText(zeile.Cells[si]);
            var infos = new List<string>();
            var infoVorher = Ui.InfoAntwort;
            var hinweis = "";
            var vaId = ((Veranstaltung)zeile.Tag!).Id;
            var stundeVon = AppZustand.D.Veranstaltungen.First(v => v.Id == vaId).StundeVon;
            try
            {
                Ui.InfoAntwort = (t, _) => infos.Add(t);
                R3BWaehlen(g, R3BZelle(g, key, si));
                g.BeginEdit(true);
                Warten(80);
                if (g.EditingControl is not TextBox tb) throw new InvalidOperationException("Stunde-von nicht bearbeitbar");
                tb.Text = "xx";
                R3BTaste(tb, Keys.Enter);
                Warten(600);
                hinweis = Ui.LetzterHinweis;
                if (infos.Count > 0) throw new InvalidOperationException("Ungültige Eingabe öffnet ein Meldungsfenster: " + infos[0]);
                if (!Ui.LetzterHinweis.Contains("ungültig", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"kein Hinweis in der Statuszeile („{Ui.LetzterHinweis}“)");
                if (!g.IsCurrentCellInEditMode || g.EditingControl is not TextBox tb2 || tb2.Text != "xx") throw new InvalidOperationException("ungültige Eingabe steht nicht mehr zur Korrektur in der Zelle");
                if (g.CurrentCell is not { } cc || R3BSchl(cc.OwningRow) != key || cc.ColumnIndex != si) throw new InvalidOperationException("Cursor hat die Zelle der ungültigen Eingabe verlassen");
                R3BTaste(tb2, Keys.Escape);
                Warten(300);
                if (g.IsCurrentCellInEditMode || R3BText(R3BZelle(g, key, si)) != original) throw new InvalidOperationException("Esc verwirft die ungültige Eingabe nicht");
                if (AppZustand.D.Veranstaltungen.First(v => v.Id == vaId).StundeVon != stundeVon) throw new InvalidOperationException("ungültige Eingabe hat die Daten geändert");
                if (Ui.FehlerProtokoll is { Count: > 0 }) throw new InvalidOperationException("Ausnahme bei ungültiger Eingabe");
            }
            finally { Ui.InfoAntwort = infoVorher; }
            log.Add($"INFO  R3B ungültige Eingabe: „{hinweis}“");
        }, -1);
        // Fokus nach Neuaufbau: Änderung aus einem anderen Fenster (bzw. Rückgängig) – Zeile und Spalte bleiben erhalten
        Schritt("R3B_Fokus_nach_Neuaufbau", () =>
        {
            R3BVertretungsmodus(false);
            var f = Max(Oeffnen<StammdatenFenster>("st:Lehrer", () => new StammdatenFenster(ElementTyp.Lehrer)));
            Warten(400);
            Steuerelemente.Auswahlbreite.AlleErfassen();
            var g = R3BTabelle(f);
            var zeilen = g.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && r.Tag != null).ToList();
            if (zeilen.Count < 6) throw new InvalidOperationException("zu wenige Lehrer");
            var spalte = g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Skip(2).First();
            R3BWaehlen(g, zeilen[5].Cells[spalte.Index]);
            var key = R3BSchl(zeilen[5]);
            var erste = g.FirstDisplayedScrollingRowIndex;
            var anderer = AppZustand.D.Lehrer.First(l => R3BSchl(zeilen[5]) != "Lehrer:" + l.Id);
            AppZustand.Doc.Aendern("R3B fremde Änderung", AenderungsArt.Stammdaten, d => d.Lehrer.First(l => l.Id == anderer.Id).Langname += " ");
            Warten(400);
            void Pruefen(string wann)
            {
                if (g.CurrentCell is not { } c || R3BSchl(c.OwningRow) != key || c.ColumnIndex != spalte.Index)
                    throw new InvalidOperationException($"{wann}: Zeile/Spalte nicht erhalten (jetzt {(g.CurrentCell is { } x ? R3BSchl(x.OwningRow) + "/" + x.OwningColumn.HeaderText : "keine")})");
                if (Math.Abs(g.FirstDisplayedScrollingRowIndex - erste) > 1) throw new InvalidOperationException($"{wann}: Bildlauf gesprungen ({erste} → {g.FirstDisplayedScrollingRowIndex})");
            }
            Pruefen("nach Änderung in anderem Fenster");
            Ui.Rueckgaengig();
            Warten(400);
            Pruefen("nach Rückgängig");
        }, 1);
        // ===========================================================================================================
        // R3C: Abläufe der Handbücher Schritt für Schritt (Vertretungsplanung Kurzeinführung Kap. 3, Stundenplan Kap. 3–6)
        // ===========================================================================================================
        var r3cTag = Kalender.NaechsterUnterrichtstag(AppZustand.D, Kalender.Montag(tag).AddDays(14));
        while (r3cTag.DayOfWeek != DayOfWeek.Monday || !Kalender.IstUnterrichtstag(AppZustand.D, r3cTag)) r3cTag = Kalender.NaechsterUnterrichtstag(AppZustand.D, r3cTag.AddDays(1));
        Lehrer R3cHugo()
        {
            var tp0 = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, r3cTag);
            return AppZustand.D.Lehrer.Where(l => l.Id != krank.Id).OrderByDescending(l => tp0.Regel.Count(r => r.LehrerId == l.Id)).First();
        }
        var r3cHugo = R3cHugo();
        void R3cModus(bool vertretung)
        {
            if (AppZustand.Vertretungsmodus != vertretung) VertretungsmodusUmschalten();
            AppZustand.DatumSetzen(r3cTag);
            Warten(200);
        }
        static void R3cPruefen(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); }
        static IEnumerable<Control> R3cAlle(Control c) => c.Controls.Cast<Control>().SelectMany(k => R3cAlle(k).Prepend(k));
        List<VertretungenFenster.SelbsttestZeile> R3cListe() =>
            (FensterOeffnen("vertr") as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt")).SelbsttestZeilen(r3cTag);
        List<Vertretung> R3cOffene() => AppZustand.D.Vertretungen.Where(v => v.Datum == r3cTag && v.LehrerId == r3cHugo.Id && v.Offen && v.Art == VertretungsArt.Vertretung).OrderBy(v => v.Stunde).ToList();

        Schritt("R3C_VP01_Vertretungsmodus", () =>
        {
            // Kap. 3.1: Schaltfläche <Vertretungsplanung> in der Registerkarte „Start“ (oder „Module“) – Oberfläche grün, Reiter „Vertretungsplanung“
            R3cModus(false);
            Steuerelemente.RibbonEintrag? Knopf(string seite) => _ribbon.Seiten.FirstOrDefault(s => s.Text == seite)?.Gruppen.SelectMany(g => g.Eintraege).FirstOrDefault(e => e.Text == "Vertretungsplanung");
            var start = Knopf("Start") ?? throw new InvalidOperationException("Registerkarte „Start“ ohne Schaltfläche „Vertretungsplanung“");
            if (Knopf("Module") is null) log.Add("INFO  R3C_VP01: Abweichung Menüband (nicht in diesem Paket): Registerkarte „Module“ ohne Schaltfläche „Vertretungsplanung“ (Handbuch Kap. 3.1)");
            var vorher = Ui.Titel;
            start.Klick!();
            Warten(300);
            R3cPruefen(AppZustand.Vertretungsmodus, "Vertretungsmodus nicht aktiv");
            R3cPruefen(Ui.Titel.ToArgb() != vorher.ToArgb() && Ui.Titel.G > Ui.Titel.R && Ui.Titel.G > Ui.Titel.B, $"Oberfläche nicht grün: {Ui.Titel}");
            var vp = _ribbon.Seiten.FirstOrDefault(s => s.Text == "Vertretungsplanung") ?? throw new InvalidOperationException("Reiter „Vertretungsplanung“ fehlt");
            R3cPruefen(vp.IstSichtbar && _ribbon.AktiveSeite == _ribbon.Seiten.IndexOf(vp), "Reiter „Vertretungsplanung“ nicht sichtbar/aktiv");
            // andere Reiter bleiben erreichbar (Stammdaten-/Unterrichtsfenster)
            R3cPruefen(_ribbon.Seiten.First(s => s.Text == "Dateneingabe").IstSichtbar, "Reiter „Dateneingabe“ im Vertretungsmodus nicht erreichbar");
            AppZustand.DatumSetzen(r3cTag);
            log.Add($"INFO  R3C_VP01: Vertretungsmodus über Start, Farbe {Ui.Titel.R},{Ui.Titel.G},{Ui.Titel.B}, Reiter „Vertretungsplanung“ aktiv");
        }, -1, false);

        Schritt("R3C_VP02_Absenzeingabe", () =>
        {
            // Kap. 3.2: Absenzfenster, Kalender auf Montag, Lehrer-Kurzname eintippen, Tab/Enter → ganzer Tag absent; Spalte „Grund“; Art „Raum“; <Löschen>
            R3cModus(true);
            var dd = AppZustand.D;
            var tp0 = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag);
            var stunden = tp0.Regel.Where(r => r.LehrerId == r3cHugo.Id).Select(r => r.Stunde).ToList();
            var f = Max(FensterOeffnen("abw")!) as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
            Warten(300);
            f.SelbsttestReiter(0);
            var soll = new[] { "AbsNr.", "Lehrer", "Von TT.MM.", "ab St.", "Bis TT.MM.", "bis St.", "Grund", "Text" };
            var ist = f.SelbsttestSpalten();
            R3cPruefen(ist.Take(soll.Length).SequenceEqual(soll), "Spalten des Absenzfensters: " + string.Join(" | ", ist));
            R3cPruefen(f.SelbsttestKnoepfe().Contains("Löschen"), "Schaltfläche <Löschen> fehlt");
            f.SelbsttestEingeben("E", r3cHugo.Kurzname.ToLowerInvariant());
            Warten(400);
            var a = dd.Abwesenheiten.LastOrDefault(x => x.Art == AbwesenheitsArt.Lehrer && x.ElementId == r3cHugo.Id && x.Von <= r3cTag && x.Bis >= r3cTag)
                    ?? throw new InvalidOperationException("Absenz wurde nicht angelegt");
            R3cPruefen(a.Von == r3cTag && a.Bis == r3cTag && a.StundeVon == 1 && a.StundeBis >= stunden.DefaultIfEmpty(1).Max(), $"Absenz nicht ganztägig: {a.Von}–{a.Bis}, {a.StundeVon}.–{a.StundeBis}. Std.");
            var vtr = dd.Vertretungen.Where(v => v.Datum == r3cTag && v.LehrerId == r3cHugo.Id && v.Art != VertretungsArt.Pausenaufsicht).ToList();
            R3cPruefen(vtr.Count == stunden.Count, $"{vtr.Count} Vertretungszeilen statt {stunden.Count} betroffener Stunden");
            // Raum absent setzen: Reiter „Räume“ – Namensspalte „Raum“, Titel wie in der Vorlage „Absenzen / Raum“
            f.SelbsttestReiter(2);
            Warten(200);
            R3cPruefen(f.SelbsttestNamensspalte == "Raum" && f.Text == "Absenzen / Raum", $"Art „Raum“: Spalte {f.SelbsttestNamensspalte}, Titel {f.Text}");
            var raum = dd.Raeume.First(r => !r.Ignorieren);
            f.SelbsttestEingeben("E", raum.Kurzname);
            Warten(300);
            var ra = dd.Abwesenheiten.LastOrDefault(x => x.Art == AbwesenheitsArt.Raum && x.ElementId == raum.Id && x.Von == r3cTag) ?? throw new InvalidOperationException("Raumabsenz nicht angelegt");
            // <Löschen> entfernt die Absenz wieder
            f.SelbsttestLoeschen(ra.Id);
            Warten(300);
            R3cPruefen(dd.Abwesenheiten.All(x => x.Id != ra.Id), "Absenz wurde mit <Löschen> nicht entfernt");
            f.SelbsttestReiter(0);
            log.Add($"INFO  R3C_VP02: {r3cHugo.Kurzname} am {r3cTag:dd.MM.} ganztägig (1.–{a.StundeBis}. Std.) absent, {vtr.Count} Vertretungszeilen; Raumabsenz {raum.Kurzname} angelegt und gelöscht");
        }, -1);

        Schritt("R3C_VP03_Vertretungen_bearbeiten", () =>
        {
            // Kap. 3.3: je betroffener Stunde eine Zeile, offene Vertretung mit drei roten Fragezeichen
            R3cModus(true);
            var zeilen = R3cListe().Where(z => z.V.LehrerId == r3cHugo.Id && z.V.Art != VertretungsArt.Pausenaufsicht).ToList();
            R3cPruefen(zeilen.Count > 0, "keine Zeilen der abwesenden Lehrkraft");
            foreach (var z in zeilen.Where(z => z.V.Offen))
                R3cPruefen(z.Werte["Vertreter"] == "???" && z.Schrift["Vertreter"].ToArgb() == Color.Red.ToArgb() && z.Werte["Art"] == "Vertretung",
                    $"Offene Vertretung {z.V.Id}: „{z.Werte["Vertreter"]}“ in {z.Schrift["Vertreter"]}, Art {z.Werte["Art"]}");
            StundenplanFenster.Neu(ElementTyp.Lehrer, r3cHugo.Id, false);
            LayoutMdi(MdiLayout.TileVertical);
            log.Add($"INFO  R3C_VP03: {zeilen.Count} Zeilen, davon {zeilen.Count(z => z.V.Offen)} offen (rot „???“): " + string.Join("; ", zeilen.Select(z => $"{z.Werte["Std"]}. {z.Werte["Art"]} {z.Werte["Vertreter"]}")));
        }, -1);

        Schritt("R3C_VP04_Vertretungsvorschlag_Doppelklick", () =>
        {
            // Kap. 3.4: Vertretungsvorschlag mit Merker; Doppelklick setzt die Lehrkraft ein, ihr Stundenplan zeigt die zusätzliche Stunde
            R3cModus(true);
            var v = R3cOffene().FirstOrDefault() ?? throw new InvalidOperationException("keine offene Vertretung");
            var vertr = FensterOeffnen("vertr") as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            var auswahl = vertr.SelbsttestAuswahl("Vertreter");
            R3cPruefen(AppZustand.D.Lehrer.All(l => auswahl.Contains(l.Kurzname)), "Auswahlliste „Vertreter“ enthält nicht alle Lehrkräfte");
            var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
            Warten(400);
            AppZustand.VertretungWaehlen(v);
            Warten(300);
            var spalten = f.SelbsttestSpalten();
            // Reihenfolge wie im Original-Bildschirmfoto: Name, Stundenplan, Merker zur Stunde, Vertr., Entfall, Zähler
            R3cPruefen(spalten.Take(6).SequenceEqual(new[] { "Name", "Stundenplan", "Merker zur Stunde", "Vertr.", "Entfall", "Zähler" }), "Spalten des Vorschlags: " + string.Join(" | ", spalten));
            var k = f.SelbsttestKandidaten();
            R3cPruefen(k.Count > 0, "Vertretungsvorschlag ohne Kandidaten");
            var l = k[0].Lehrer;
            f.SelbsttestDoppelklick(l.Id);
            Warten(300);
            var nach = AppZustand.D.Vertretungen.First(x => x.Id == v.Id);
            R3cPruefen(nach.VertreterId == l.Id, $"Doppelklick hat {l.Kurzname} nicht eingesetzt");
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, r3cTag);
            R3cPruefen(tp.VonLehrer(l.Id).Any(e => e.Stunde == v.Stunde), "Lehrerplan des Vertreters zeigt die Vertretungsstunde nicht");
            var z = vertr.SelbsttestZeilen(r3cTag).First(x => x.V.Id == v.Id);
            R3cPruefen(z.Werte["Vertreter"] == l.Kurzname && z.Schrift["Vertreter"].ToArgb() != Color.Red.ToArgb(), $"Liste zeigt Vertreter „{z.Werte["Vertreter"]}“");
            StundenplanFenster.Neu(ElementTyp.Lehrer, l.Id, false);
            LayoutMdi(MdiLayout.TileVertical);
            log.Add($"INFO  R3C_VP04: {k.Count} Vorschläge (1. {l.Kurzname}, Merker {k[0].Merker}); Doppelklick setzte {l.Kurzname} in die {v.Stunde}. Std. ein");
        }, -1);

        Schritt("R3C_VP05_Vertreter_eintippen", () =>
        {
            // Kap. 3.4: Kurzname des Vertreters eintippen
            R3cModus(true);
            var v = R3cOffene().FirstOrDefault();
            if (v is null) { log.Add("INFO  R3C_VP05: keine weitere offene Vertretung"); return; }
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, r3cTag);
            var frei = Core.Vertretungsplanung.VertretungsVorschlag.Berechnen(AppZustand.D, v).Select(x => x.Lehrer).First(l => Core.Vertretungsplanung.Vertretungen.LehrerBelegt(AppZustand.D, tp, l.Id, v.Stunde, v) is null);
            var vertr = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            vertr.SelbsttestZeilen(r3cTag);
            vertr.SelbsttestEingeben(v.Id, "Vertreter", frei.Kurzname);
            Warten(400);
            R3cPruefen(AppZustand.D.Vertretungen.First(x => x.Id == v.Id).VertreterId == frei.Id, "eingetippter Vertreter nicht übernommen");
            log.Add($"INFO  R3C_VP05: {frei.Kurzname} in die {v.Stunde}. Std. eingetippt");
        }, -1);

        Schritt("R3C_VP06_Vorziehung", () =>
        {
            // Kap. 3.5: unterer Teil des Vorschlags zeigt Vorziehungen; Doppelklick führt sie durch – in der Liste eine Zeile „Verlegung“ mit
            // der abwesenden Lehrkraft in Klammern und „Vertr. von“, die Ursprungsposition als Entfall
            R3cModus(true);
            var dd = AppZustand.D;
            var zeitraster = new Dictionary<int, VertretungsRegel>(dd.Vertretungseinstellungen.Zeitraster);
            try
            {
                // wie im Handbuch (Tipp Vertretungszeitraster): Nachmittagsstunden entfallen – Vorziehungen „gemäß Vertretungszeitraster“
                for (var t = 0; t < dd.Zeitraster.TageProWoche; t++)
                    for (var s = 6; s <= dd.Zeitraster.StundenProTag; s++) dd.Vertretungseinstellungen.Zeitraster[t * 100 + s] = VertretungsRegel.Entfall;
                Core.Vertretungsplanung.Vertretungen.Aktualisieren(dd, r3cTag);
                var v = R3cOffene().FirstOrDefault(x => Core.Vertretungsplanung.VertretungsVorschlag.Vorziehungen(dd, x).Count > 0);
                if (v is null)
                {
                    // weitere Lehrkraft absent setzen, bis eine Vorziehung möglich ist
                    foreach (var l in dd.Lehrer.Where(l => l.Id != r3cHugo.Id && l.Id != krank.Id))
                    {
                        var ab = new Abwesenheit { Id = dd.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = l.Id, Von = r3cTag, Bis = r3cTag, StundeVon = 1, StundeBis = dd.Zeitraster.StundenProTag };
                        dd.Abwesenheiten.Add(ab);
                        Core.Vertretungsplanung.Vertretungen.Aktualisieren(dd, r3cTag);
                        v = dd.Vertretungen.Where(x => x.Datum == r3cTag && x.LehrerId == l.Id && x.Offen && x.Art == VertretungsArt.Vertretung)
                            .FirstOrDefault(x => Core.Vertretungsplanung.VertretungsVorschlag.Vorziehungen(dd, x).Count > 0);
                        if (v != null) break;
                        dd.Abwesenheiten.Remove(ab);
                        Core.Vertretungsplanung.Vertretungen.Aktualisieren(dd, r3cTag);
                    }
                }
                AppZustand.Doc.Aendern("Selbsttest", AenderungsArt.Vertretung, _ => { });
                if (v is null) { log.Add("INFO  R3C_VP06: keine Vorziehung in der Beispielschule möglich"); return; }
                var (vid, abwesend, fach, stunde) = (v.Id, v.LehrerId, v.FachId, v.Stunde);
                var vertr = FensterOeffnen("vertr") as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
                var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
                LayoutMdi(MdiLayout.TileVertical);
                Warten(400);
                AppZustand.VertretungWaehlen(dd.Vertretungen.First(x => x.Id == vid));
                Warten(300);
                var klPlan = StundenplanFenster.Neu(ElementTyp.Klasse, v.KlassenIds.First(), false);
                var lePlan = StundenplanFenster.Neu(ElementTyp.Lehrer, abwesend, false);
                LayoutMdi(MdiLayout.TileVertical);
                Warten(300);
                var vz = f.SelbsttestVorziehen(false) ?? throw new InvalidOperationException("Vorziehungsvorschlag im unteren Teil leer");
                var anzahl = f.SelbsttestVorziehungen().Count;
                Warten(300);
                // Klick auf die Zeile: rote Pfeile in den Stundenplänen
                var mitPfeil = MdiChildren.OfType<StundenplanFenster>().Count(p => p.Plan.VorschauPfeileSichtbar > 0);
                R3cPruefen(mitPfeil > 0, "Klick auf den Vorziehungsvorschlag zeigt keine roten Pfeile in den Stundenplänen");
                Foto(Path.Combine(ordner, "R3C_VP06_Vorziehung_Pfeile.png"));
                f.SelbsttestVorziehen(true);
                R3cPruefen(MdiChildren.OfType<StundenplanFenster>().All(p => p.Plan.VorschauPfeileSichtbar == 0), "Pfeile bleiben nach der Vorziehung stehen");
                Warten(400);
                var zeilen = vertr.SelbsttestZeilen(r3cTag);
                var ix = AppZustand.Doc.Index;
                var verlegung = zeilen.FirstOrDefault(z => z.V.Stunde == stunde && z.Werte["Art"] == "Verlegung" && z.Werte["Lehrer"].TrimStart('*') == ix.KLehrer(abwesend))
                                ?? throw new InvalidOperationException("Vorziehung: keine Zeile „Verlegung“ mit der abwesenden Lehrkraft in Klammern ((Lehrer) " + ix.KLehrer(abwesend) + "): " +
                                                                       string.Join("; ", zeilen.Where(z => z.V.Stunde == stunde).Select(z => $"{z.V.Id} {z.Werte["Art"]} ({z.Werte["Lehrer"]}) {z.Werte["Vertreter"]}")));
                R3cPruefen(verlegung.Werte["Von"].Length > 0, "Vorziehung: Spalte „Vertr. von“ leer");
                R3cPruefen(verlegung.Werte["Fach"] == ix.KFach(fach), $"Vorziehung: (Fach) „{verlegung.Werte["Fach"]}“ statt „{ix.KFach(fach)}“");
                R3cPruefen(zeilen.All(z => z.V.Id != vid), "Vorziehung: die gefüllte offene Stunde steht zusätzlich als eigene Zeile in der Liste");
                var ursprung = zeilen.FirstOrDefault(z => z.V.Art == VertretungsArt.Entfall && z.V.NachDatum == r3cTag && z.V.NachStunde == stunde && z.Werte["Nach"].Length > 0);
                R3cPruefen(ursprung != null || vz.Datum != r3cTag, "Vorziehung: Entfall an der Ursprungsposition mit „(Le.) nach“ fehlt");
                log.Add($"INFO  R3C_VP06: {anzahl} Vorziehung(en); {vz.Beschreibung} → Zeile {verlegung.V.Id} Verlegung ({verlegung.Werte["Lehrer"]}) {verlegung.Werte["Vertreter"]}, " +
                        $"(Fach) {verlegung.Werte["Fach"]} → {verlegung.Werte["NFach"]}, Vertr. von {verlegung.Werte["Von"]}");
            }
            finally
            {
                dd.Vertretungseinstellungen.Zeitraster.Clear();
                foreach (var (k2, w) in zeitraster) dd.Vertretungseinstellungen.Zeitraster[k2] = w;
            }
        }, -1);

        Schritt("R3C_VP07_Betreuung", () =>
        {
            // Kap. 3.6: Karteikarte <Betreuung>, Doppelklick → Frage „Lehrer … hat am … in der … Stunde bereits Unterricht“, Vorgabe Betreuung
            R3cModus(true);
            var v = R3cOffene().Concat(AppZustand.D.Vertretungen.Where(x => x.Datum == r3cTag && x.Offen && x.Art == VertretungsArt.Vertretung).OrderBy(x => x.Stunde))
                .FirstOrDefault(x => Core.Vertretungsplanung.VertretungsVorschlag.Betreuungen(AppZustand.D, x).Count > 0);
            if (v is null)
            {
                // wie im Handbuch: eine weitere Stunde der abwesenden Lehrkraft wieder öffnen
                var gefuellt = AppZustand.D.Vertretungen.Where(x => x.Datum == r3cTag && x.LehrerId == r3cHugo.Id && x.Art == VertretungsArt.Vertretung && x.VertreterId.HasValue).ToList();
                var id0 = gefuellt.Select(x => x.Id).FirstOrDefault(id => { var p = Dokument.Klonen(AppZustand.D); var y = p.Vertretungen.First(z => z.Id == id); y.VertreterId = null; return Core.Vertretungsplanung.VertretungsVorschlag.Betreuungen(p, y).Count > 0; });
                if (id0 == 0) { log.Add("INFO  R3C_VP07: keine offene Vertretung mit Betreuungsvorschlag"); return; }
                AppZustand.Doc.Aendern("Zurücksetzen", AenderungsArt.Vertretung, x => x.Vertretungen.First(y => y.Id == id0).VertreterId = null);
                v = AppZustand.D.Vertretungen.First(x => x.Id == id0);
            }
            string? frage = null;
            IReadOnlyList<string>? optionen = null;
            Ui.AuswahlAntwort = (t, o) => { frage = t; optionen = o; return 1; };
            try
            {
                var f = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
                Warten(400);
                AppZustand.VertretungWaehlen(v);
                Warten(300);
                var l = f.SelbsttestBetreuung() ?? throw new InvalidOperationException("Karteikarte Betreuungen leer");
                Warten(300);
                var erwartet = $"Lehrer {l.Kurzname} hat am {r3cTag.Day}.{r3cTag.Month}. in der {v.Stunde}. Stunde bereits Unterricht";
                R3cPruefen(frage?.StartsWith(erwartet) == true, $"Rückfrage „{frage}“ statt „{erwartet}…“");
                R3cPruefen(optionen is { Count: 3 } && optionen[0] == "Lehrer nicht verplanen" && optionen[1] == "Lehrer hält sowohl Unterricht als auch Vertretung (Betreuung)"
                           && optionen[2] == "Lehrer im regulären Unterricht vertreten lassen (legt Vertretung an)", "Optionen der Rückfrage: " + string.Join(" | ", optionen ?? Array.Empty<string>()));
                var nach = AppZustand.D.Vertretungen.First(x => x.Id == v.Id);
                R3cPruefen(nach.Art == VertretungsArt.Betreuung && nach.VertreterId == l.Id, $"Zeile nicht als Betreuung ausgewiesen ({nach.Art})");
                var z = R3cListe().First(x => x.V.Id == v.Id);
                R3cPruefen(z.Werte["Art"] == "Betreuung", "Liste: Art " + z.Werte["Art"]);
                log.Add($"INFO  R3C_VP07: {frage!.Split('\n')[0]} → „{optionen![1]}“ → {v.Stunde}. Std. Betreuung durch {l.Kurzname}");
            }
            finally { Ui.AuswahlAntwort = null; }
        }, -1);

        Schritt("R3C_VP08_Entfall", () =>
        {
            // Kap. 3.7: Klick auf den Entfallsbutton – offene Vertretung entfällt; erneuter Klick macht wieder eine offene Vertretung daraus
            R3cModus(true);
            var v = R3cOffene().FirstOrDefault();
            if (v is null)
            {
                v = AppZustand.D.Vertretungen.First(x => x.Datum == r3cTag && x.LehrerId == r3cHugo.Id && x.Art is VertretungsArt.Vertretung && x.VertreterId.HasValue);
                AppZustand.Doc.Aendern("Zurücksetzen", AenderungsArt.Vertretung, x => x.Vertretungen.First(y => y.Id == v.Id).VertreterId = null);
            }
            var id = v.Id;
            var vertr = Max(FensterOeffnen("vertr")!) as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
            vertr.SelbsttestZeilen(r3cTag);
            vertr.SelbsttestEntfallKnopf(id);
            Warten(400);
            var z = vertr.SelbsttestZeilen(r3cTag).FirstOrDefault(x => x.V.Id == id) ?? throw new InvalidOperationException("Zeile nach Entfall verschwunden");
            R3cPruefen(z.V.Art == VertretungsArt.Entfall && z.Werte["Art"] == "Entfall" && z.Werte["Vertreter"] == "---", $"nach Entfall: {z.Werte["Art"]} / {z.Werte["Vertreter"]}");
            vertr.SelbsttestEntfallKnopf(id);
            Warten(400);
            z = vertr.SelbsttestZeilen(r3cTag).First(x => x.V.Id == id);
            R3cPruefen(z.V.Offen && z.Werte["Vertreter"] == "???", $"erneuter Klick: {z.Werte["Art"]} / {z.Werte["Vertreter"]}");
            log.Add($"INFO  R3C_VP08: Vertretung {id}: Entfall („---“) und zurück zur offenen Vertretung („???“)");
        }, -1);

        Schritt("R3C_VP09_Sondereinsatz", () =>
        {
            // Kap. 3.8.1: Kontextmenü „Sondereinsatz / Stunde ändern“; der Sondereinsatz steht im Plan und in der Vertretungsansicht
            R3cModus(true);
            var dd = AppZustand.D;
            var klasse = Stammdaten.Sortiert(dd.Klassen).First();
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Klasse, klasse.Id, false));
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag);
            var frei = Enumerable.Range(1, dd.Zeitraster.StundenProTag).First(s => !tp.VonKlasse(klasse.Id).Any(e => e.Stunde == s));
            var menue = sp.SelbsttestTagesMenue(r3cTag, frei, null);
            R3cPruefen(menue.Items.Cast<ToolStripItem>().Any(i => i.Text == "Sondereinsatz / Stunde ändern"), "Kontextmenü ohne „Sondereinsatz / Stunde ändern“");
            var lehrer = dd.Lehrer.First(l => Core.Vertretungsplanung.Vertretungen.LehrerBelegt(dd, tp, l.Id, frei) is null && l.Id != r3cHugo.Id);
            AppZustand.Doc.Aendern("Sondereinsatz", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Sondereinsatz(x, r3cTag, frei, frei, new[] { klasse.Id }, new[] { lehrer.Id }, x.Faecher.First().Id, null, ""));
            var z = R3cListe().FirstOrDefault(x => x.V.Art == VertretungsArt.Sondereinsatz && x.V.Stunde == frei && x.V.VertreterId == lehrer.Id) ?? throw new InvalidOperationException("Sondereinsatz nicht in der Vertretungsansicht");
            R3cPruefen(z.Werte["Art"] == "Sondereinsatz", "Art " + z.Werte["Art"]);
            R3cPruefen(Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag).VonKlasse(klasse.Id).Any(e => e.Stunde == frei), "Sondereinsatz nicht im Stundenplan");
            log.Add($"INFO  R3C_VP09: Sondereinsatz {klasse.Kurzname} {frei}. Std. mit {lehrer.Kurzname} – Zeile {z.V.Id} „{z.Werte["Art"]}“");
        }, -1);

        Schritt("R3C_VP10_Verlegen_Tauschen_Entfallen", () =>
        {
            // Kap. 3.8.2: grüne Felder = kollisionsfrei verlegbar; Verlegung im Vertretungsfenster (magenta, „Vertr. von“); Lupe → Entfall; <Änderungen rückgängig>
            R3cModus(true);
            var dd = AppZustand.D;
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag);
            bool Frei(Core.Vertretungsplanung.TagesEintrag e) => e.Status == Core.Vertretungsplanung.TagesStatus.Regulaer && e.Unterricht is { Zeilen.Count: 1 } && e.KlassenIds.Count == 1 && !e.LehrerIds.Contains(r3cHugo.Id) && !e.LehrerIds.Contains(krank.Id);
            (Core.Vertretungsplanung.TagesEintrag E, int Ziel)? verlegbar = null;
            foreach (var e in tp.Eintraege.Where(Frei))
            {
                foreach (var s in Enumerable.Range(1, dd.Zeitraster.StundenProTag).Where(s => s != e.Stunde))
                    if (Core.Vertretungsplanung.Tagesverlegung.Zielstatus(dd, tp, e.Stunde, e.Unterricht!.Id, null, tp, s) == Core.Planung.Feldstatus.Frei) { verlegbar = (e, s); break; }
                if (verlegbar != null) break;
            }
            if (verlegbar is not { } vb) throw new InvalidOperationException("kein grünes Feld für eine Verlegung");
            AppZustand.Doc.Aendern("Verlegung", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Verlegen(x, vb.E.Unterricht!.Id, null, r3cTag, vb.E.Stunde, r3cTag, vb.Ziel));
            var zeilen = R3cListe();
            var ziel = zeilen.FirstOrDefault(z => z.V.UnterrichtId == vb.E.Unterricht!.Id && z.V.Stunde == vb.Ziel && z.V.Art is VertretungsArt.Verlegung or VertretungsArt.Verlegt)
                       ?? throw new InvalidOperationException("Verlegung nicht im Vertretungsfenster");
            R3cPruefen(ziel.Werte["Von"].Length > 0 && ziel.Hintergrund["Klassen"].ToArgb() == VertretungenFenster.VerlegungsFarbe.ToArgb(), "Verlegung: „Vertr. von“ leer bzw. Felder nicht magenta");
            var spSicht = StundenplanFenster.Neu(ElementTyp.Klasse, vb.E.KlassenIds[0], false);
            var e2 = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag).Eintraege.First(e => Frei(e) && e.Unterricht!.Id != vb.E.Unterricht!.Id);
            AppZustand.Doc.Aendern("Entfall", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.Entfallen(x, e2.Unterricht!.Id, null, r3cTag, e2.Stunde));
            R3cPruefen(dd.Vertretungen.Any(v => v.Datum == r3cTag && v.Stunde == e2.Stunde && v.UnterrichtId == e2.Unterricht!.Id && v.Art == VertretungsArt.Entfall), "Stunde in der Lupe: kein Entfall");
            R3cPruefen(R3cAlle(spSicht).OfType<ToolStrip>().SelectMany(t => t.Items.OfType<ToolStripItem>()).Any(i => i.Text == "Änderungen rückgängig"), "Stundenplan ohne Schaltfläche <Änderungen rückgängig>");
            LayoutMdi(MdiLayout.TileVertical);
            log.Add($"INFO  R3C_VP10: U{vb.E.Unterricht!.Id} {vb.E.Stunde}. → {vb.Ziel}. Std. (grünes Feld) als Verlegung, Vertr. von {ziel.Werte["Von"]}; U{e2.Unterricht!.Id} {e2.Stunde}. Std. per Lupe entfallen");
        }, -1);

        Schritt("R3C_VP11_Raum_zuordnen", () =>
        {
            // Kap. 3.8.3: <Raum zuordnen / löschen> mit Stundenblock und „Zusätzlichen Raum zuordnen“
            R3cModus(true);
            var dd = AppZustand.D;
            var e = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, r3cTag).Eintraege.First(x => x.Findetstatt && x.Unterricht != null && x.RaumIds.Count > 0);
            var dlg = RaumZuordnenVertretungDialog.Anzeigen(this, r3cTag, e.Stunde, e.Unterricht!.Id, e.Regel?.ZeilenIndex ?? 0);
            Warten(500);
            R3cPruefen(dlg.Text == "Raum zuordnen / löschen", "Titel des Dialogs: " + dlg.Text);
            var texte = R3cAlle(dlg).Select(c => c.Text).ToList();
            R3cPruefen(texte.Contains("Zusätzlichen Raum zuordnen") && texte.Contains("Stundenblock"), "Dialog ohne „Stundenblock“ bzw. „Zusätzlichen Raum zuordnen“");
            Foto(Path.Combine(ordner, "R3C_VP11_Raum_zuordnen_Dialog.png"));
            dlg.Close();
            log.Add("INFO  R3C_VP11: Dialog „Raum zuordnen / löschen“ mit Stundenblock und „Zusätzlichen Raum zuordnen“");
        }, -1);

        Schritt("R3C_VP12_Ausgabe_Schueler_Lehrer", () =>
        {
            // Kap. 3.9.1/3.9.2/3.10: <Ausgabe> zeigt die Fenstergruppe mit den Vertretungsansichten für Schüler und Lehrer; HTML-Ausgabe
            R3cModus(true);
            var vorher = AppZustand.Einstellungen.Vertretungsansicht;
            var fenster = AusgabeFenstergruppe();
            Warten(400);
            R3cPruefen(fenster.Count == 2, $"{fenster.Count} Fenster statt zwei Vertretungsansichten");
            R3cPruefen(fenster[0].AktuellesFormat == "Druck - Klasse" && fenster[1].AktuellesFormat == "Druck - Lehrer", $"Ansichten {fenster[0].AktuellesFormat} / {fenster[1].AktuellesFormat}");
            R3cPruefen(AppZustand.Einstellungen.Vertretungsansicht == vorher, "Ausgabe hat die Ansicht des Arbeitsfensters verändert");
            R3cPruefen(fenster.All(f => f is IDruckbar), "Ausgabefenster ohne Seitenansicht/Druck");
            var html = Core.Austausch.Export.VertretungsplanHtml(AppZustand.D, new[] { r3cTag }, false);
            R3cPruefen(html.Length > 0, "HTML-Ausgabe leer");
            log.Add($"INFO  R3C_VP12: Fenstergruppe Ausgabe: „{fenster[0].Text}“ | „{fenster[1].Text}“; HTML-Ausgabe {html.Length} Zeichen");
        }, -1);

        Schritt("R3C_VP13_Absenzgruende_Abrechnung", () =>
        {
            // Kap. 3.12: Absenzgründe „Krankheit“ (keine Häkchen) und „Sonderurlaub“ (Entfall zählen); Vertretungsautomatik; Vertretungsabrechnung
            R3cModus(true);
            var dd = AppZustand.D;
            var st = Max(Oeffnen<StammdatenFenster>("st:Grund", () => new StammdatenFenster(ElementTyp.Abwesenheitsgrund)));
            Warten(300);
            var kopf = R3cAlle(st).OfType<DataGridView>().First().Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).Select(c => c.HeaderText).ToList();
            foreach (var s in new[] { "Entf zählen", "FS n.zählen", "N. in Abs.kopf" }) R3cPruefen(kopf.Contains(s), $"Absenzgründe ohne Spalte „{s}“: {string.Join(" | ", kopf)}");
            var montag2 = Kalender.NaechsterUnterrichtstag(dd, r3cTag.AddDays(7));
            while (montag2.DayOfWeek != DayOfWeek.Monday) montag2 = Kalender.NaechsterUnterrichtstag(dd, montag2.AddDays(1));
            var kr = new Abwesenheitsgrund { Id = dd.NeueId(), Kurzname = "KR3C", Langname = "Krankheit" };
            var so = new Abwesenheitsgrund { Id = dd.NeueId(), Kurzname = "SO3C", Langname = "Sonderurlaub", EntfallZaehlen = true };
            R3cPruefen(!kr.EntfallZaehlen && !kr.FreisetzungNichtZaehlen && !kr.NichtImAbsenzkopf, "neuer Absenzgrund hat Häkchen");
            var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(dd, montag2);
            var lehrer = dd.Lehrer.Where(l => l.Id != krank.Id && l.Id != r3cHugo.Id).OrderByDescending(l => tp.Regel.Count(r => r.LehrerId == l.Id)).Take(2).ToList();
            var (gauss, newton) = (lehrer[0], lehrer[1]);
            var zeitraster = new Dictionary<int, VertretungsRegel>(dd.Vertretungseinstellungen.Zeitraster);
            AppZustand.Doc.Aendern("Absenzgründe", AenderungsArt.Vertretung, x =>
            {
                // wie in der Demo-Datei des Handbuchs: ab der 5. Stunde entfällt der Unterricht (Vertretungszeitraster) – dort entstehen Entfälle
                for (var t = 0; t < x.Zeitraster.TageProWoche; t++)
                    for (var s0 = 5; s0 <= x.Zeitraster.StundenProTag; s0++) x.Vertretungseinstellungen.Zeitraster[t * 100 + s0] = VertretungsRegel.Entfall;
                x.Abwesenheitsgruende.Add(kr);
                x.Abwesenheitsgruende.Add(so);
                x.Abwesenheiten.Add(new Abwesenheit { Id = x.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = gauss.Id, Von = montag2, Bis = montag2, StundeVon = 1, StundeBis = x.Zeitraster.StundenProTag, GrundId = kr.Id });
                x.Abwesenheiten.Add(new Abwesenheit { Id = x.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = newton.Id, Von = montag2, Bis = montag2, StundeVon = 1, StundeBis = x.Zeitraster.StundenProTag, GrundId = so.Id });
                Core.Vertretungsplanung.Vertretungen.Aktualisieren(x, montag2);
                Core.Vertretungsplanung.VertretungsVorschlag.Automatisch(x, montag2);
                x.Vertretungseinstellungen.Zeitraster.Clear();
                foreach (var (k2, w) in zeitraster) x.Vertretungseinstellungen.Zeitraster[k2] = w;
            });
            dd = AppZustand.D;
            var (von, bis) = (new DateOnly(montag2.Year, montag2.Month, 1), new DateOnly(montag2.Year, montag2.Month, 1).AddMonths(1).AddDays(-1));
            var zg = Core.Vertretungsplanung.Zaehlung.Lehrer(dd, gauss, von, bis);
            var zn = Core.Vertretungsplanung.Zaehlung.Lehrer(dd, newton, von, bis);
            var entfG = dd.Vertretungen.Count(v => v.Datum == montag2 && v.LehrerId == gauss.Id && v.IstEntfall && !v.NachDatum.HasValue && v.Art != VertretungsArt.Pausenaufsicht);
            var entfN = dd.Vertretungen.Count(v => v.Datum == montag2 && v.LehrerId == newton.Id && v.IstEntfall && !v.NachDatum.HasValue && v.Art != VertretungsArt.Pausenaufsicht);
            var zgTag = zg.Zeilen.Where(z => z.Datum == montag2 && z.Code == "-E").ToList();
            var znTag = zn.Zeilen.Where(z => z.Datum == montag2 && z.Code == "-E").ToList();
            R3cPruefen(entfG + entfN > 0, "Vertretungsabrechnung: keine Entfälle entstanden");
            R3cPruefen(zg.EntfaelleNichtZuZaehlen == zgTag.Count && zn.Entfaelle == znTag.Count, $"Bilanz: Entfall nicht zu zählen {zg.EntfaelleNichtZuZaehlen} / Entfälle {zn.Entfaelle}");
            R3cPruefen(zgTag.All(z => !z.Zaehlt && z.Wert == 0), $"Krankheit: Entfälle werden gezählt ({string.Join(",", zgTag.Select(z => z.Wert))})");
            R3cPruefen(znTag.All(z => z.Zaehlt && z.Wert < 0), $"Sonderurlaub: Entfälle werden nicht negativ gezählt ({string.Join(",", znTag.Select(z => z.Wert))})");
            var vertreter = dd.Vertretungen.Where(v => v.Datum == montag2 && (v.LehrerId == gauss.Id || v.LehrerId == newton.Id) && v.VertreterId is int && v.Art == VertretungsArt.Vertretung)
                .GroupBy(v => v.VertreterId!.Value).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (vertreter != null)
            {
                var zv = Core.Vertretungsplanung.Zaehlung.Lehrer(dd, dd.Lehrer.First(l => l.Id == vertreter.Key), montag2, montag2);
                R3cPruefen(zv.Zeilen.Count(z => z.Code is "+V" or "B" && z.Datum == montag2) >= vertreter.Count(), "Vertreter: gehaltene Vertretungen nicht positiv gezählt");
                log.Add($"INFO  R3C_VP13: Vertreter {AppZustand.Doc.Index.KLehrer(vertreter.Key)}: {vertreter.Count()} Vertretung(en), Zähler am Tag {zv.Summe:+0.##;-0.##;0}");
            }
            Max(FensterOeffnen("stat")!);
            log.Add($"INFO  R3C_VP13: {gauss.Kurzname} (Krankheit) {entfG} Entfälle, „Entfall nicht zu zählen“ {zg.EntfaelleNichtZuZaehlen}, Monat {zg.Summe:0.##}; " +
                    $"{newton.Kurzname} (Sonderurlaub) {entfN} Entfälle, gezählt {zn.Entfaelle}, Tag {znTag.Sum(z => z.Wert):0.##}");
        }, -1);

        // ---------------------------------------------- Stundenplan-Handbuch ----------------------------------------------
        Schritt("R3C_SP01_Unterricht_eingeben_Kl_Le", () =>
        {
            // Stundenplan Kap. 3.3: Kl,Le leer bei einfachem Unterricht, „4, 1“ bei Klassenkopplung in einer Zeile, „+4, 2“ bei Kopplungszeilen;
            // neuer Unterricht im Fenster der Klasse: aktive Klasse eingetragen, Stammraum der Klasse und Fachraum des Fachs automatisch
            R3cModus(false);
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var einfach = dd.Unterrichte.First(u => u.Zeilen.Count == 1 && u.KlassenIds.Count() == 1 && u.LehrerIds.Count() == 1);
            R3cPruefen(UnterrichtFenster.KlLeText(einfach, false) == "", "Kl,Le bei einfachem Unterricht: " + UnterrichtFenster.KlLeText(einfach, false));
            var k = new Unterricht { Id = 1, Zeilen = { new Kopplungszeile { LehrerId = einfach.LehrerIds.First(), KlassenIds = dd.Klassen.Take(4).Select(x => x.Id).ToList() } } };
            R3cPruefen(UnterrichtFenster.KlLeText(k, false) == "4, 1", "Kl,Le bei Klassenkopplung: " + UnterrichtFenster.KlLeText(k, false));
            k.Zeilen.Add(new Kopplungszeile { LehrerId = dd.Lehrer.First(l => l.Id != einfach.LehrerIds.First()).Id, KlassenIds = k.Zeilen[0].KlassenIds.Take(2).ToList() });
            R3cPruefen(UnterrichtFenster.KlLeText(k, false) == "⊞4, 2" && UnterrichtFenster.KlLeText(k, true) == "⊟4, 2", "Kl,Le bei Kopplungszeilen: " + UnterrichtFenster.KlLeText(k, false));
            var klasse = dd.Klassen.FirstOrDefault(x => x.StammraumId.HasValue) ?? dd.Klassen.First();
            var zweite = dd.Klassen.First(x => x.Id != klasse.Id);
            var fach = dd.Faecher.FirstOrDefault(x => x.FachraumId.HasValue && !x.Bereitschaft) ?? dd.Faecher.First(x => !x.Bereitschaft);
            var lehrer = Stammdaten.Sortiert(dd.Lehrer).First();
            var uf = Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
            uf.ElementSetzen(klasse.Id);
            Warten(300);
            var vorher = dd.Unterrichte.Select(u => u.Id).ToHashSet();
            uf.SelbsttestWaehlen(null, "Wst");
            R3cPruefen(uf.SelbsttestEingabe("4"), "Eingabe „4“ in Wst nicht übernommen: " + uf.HinweisText);
            Warten(300);
            var neu = AppZustand.D.Unterrichte.FirstOrDefault(u => !vorher.Contains(u.Id)) ?? throw new InvalidOperationException("Unterricht wurde nicht angelegt");
            R3cPruefen(neu.Wochenstunden == 4 && neu.KlassenIds.Contains(klasse.Id), $"neuer Unterricht: {neu.Wochenstunden} Wst, Klassen {ix.KKlassen(neu.KlassenIds)} (aktive Klasse nicht eingetragen)");
            uf.SelbsttestWaehlen(neu.Id, "Lehrer"); R3cPruefen(uf.SelbsttestEingabe(lehrer.Kurzname), "Lehrer: " + uf.HinweisText);
            uf.SelbsttestWaehlen(neu.Id, "Fach"); R3cPruefen(uf.SelbsttestEingabe(fach.Kurzname), "Fach: " + uf.HinweisText);
            uf.SelbsttestWaehlen(neu.Id, "Klassen"); R3cPruefen(uf.SelbsttestEingabe($"{klasse.Kurzname},{zweite.Kurzname}"), "Klassen: " + uf.HinweisText);
            Warten(300);
            neu = AppZustand.D.Unterrichte.First(u => u.Id == neu.Id);
            var z0 = neu.Zeilen[0];
            R3cPruefen(z0.KlassenIds.SequenceEqual(new[] { klasse.Id, zweite.Id }), "Klassen nicht „2a,2b“: " + ix.KKlassen(z0.KlassenIds));
            if (klasse.StammraumId.HasValue) R3cPruefen(z0.StammraumId == klasse.StammraumId, "Stammraum der Klasse nicht eingetragen");
            if (fach.FachraumId.HasValue) R3cPruefen(z0.FachraumId == fach.FachraumId, "Fachraum des Fachs nicht eingetragen");
            R3cPruefen(UnterrichtFenster.KlLeText(neu, false) == "2, 1", "Kl,Le nach Eingabe: " + UnterrichtFenster.KlLeText(neu, false));
            uf.SelbsttestWaehlen(neu.Id, "UNr");
            log.Add($"INFO  R3C_SP01: U{neu.Id}: 4 Wst {lehrer.Kurzname} {fach.Kurzname} {ix.KKlassen(z0.KlassenIds)}, Stammraum {ix.KRaum(z0.StammraumId)}, Fachraum {ix.KRaum(z0.FachraumId)}, Kl,Le „{UnterrichtFenster.KlLeText(neu, false)}“");
        }, 1);

        Schritt("R3C_SP02_Koppeln", () =>
        {
            // Kap. 3.3.4: Drag & Drop – Warnung „Wollen Sie folgende Unterrichte koppeln?“ (gezogener, dann Ziel als „U-Nr, Lehrer, Fach“);
            // Schaltfläche <Koppeln>: Dialog mit U-Nr, Dazu, Wegnehmen, Abbrechen, Ok und Tabelle U-Nr | Wst | Lehrer | Klasse | Fach
            R3cModus(false);
            var dd = AppZustand.D;
            var ix = AppZustand.Doc.Index;
            var klasse = Stammdaten.Sortiert(dd.Klassen).First();
            var paar = dd.Unterrichte.Where(u => u.Zeilen.Count == 1 && u.LehrerIds.Count() == 1 && u.KlassenIds.Contains(klasse.Id)).Take(2).ToList();
            var text = UnterrichtFenster.KoppelnWarnText(ix, paar[1], paar[0]);
            var soll = $"Wollen Sie folgende Unterrichte koppeln?\n\n{paar[1].Id}, {ix.KLehrer(paar[1].LehrerIds.First())}, {ix.KFach(paar[1].Zeilen[0].FachId)}\n{paar[0].Id}, {ix.KLehrer(paar[0].LehrerIds.First())}, {ix.KFach(paar[0].Zeilen[0].FachId)}";
            R3cPruefen(text == soll, $"Warnung „{text}“ statt „{soll}“");
            var uf = Max(Oeffnen<UnterrichtFenster>("u:Klasse", () => new UnterrichtFenster(ElementTyp.Klasse)));
            uf.ElementSetzen(klasse.Id);
            Warten(300);
            var dlg = KoppelnDialog.Zeigen(uf, paar[0].Id, () => paar[1].Id, _ => { });
            var knoepfe = R3cAlle(dlg).OfType<Button>().OrderBy(b => b.Top).Select(b => b.Text).ToList();
            R3cPruefen(knoepfe.SequenceEqual(new[] { "Dazu", "Wegnehmen", "Abbrechen", "Ok" }), "Schaltflächen: " + string.Join(" | ", knoepfe));
            R3cAlle(dlg).OfType<Button>().First(b => b.Text == "Dazu").PerformClick();
            var g = R3cAlle(dlg).OfType<DataGridView>().First();
            var kopf = g.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToList();
            R3cPruefen(kopf.SequenceEqual(new[] { "U-Nr", "Wst", "Lehrer", "Klasse", "Fach" }), "Spalten: " + string.Join(" | ", kopf));
            var zeilen = g.Rows.Count;
            R3cPruefen(zeilen == 2 && g.Rows[1].Cells[0].Value?.ToString() == paar[1].Id.ToString(), "<Dazu> hat den aktivierten Unterricht nicht eingetragen");
            Warten(300);
            Foto(Path.Combine(ordner, "R3C_SP02_Koppeln_Dialog.png"));
            dlg.Close();
            log.Add($"INFO  R3C_SP02: Warnung „{text.Replace("\n\n", " / ").Replace("\n", " / ")}“; Dialog Koppeln mit {zeilen} Unterrichten");
        }, 1);

        Schritt("R3C_SP03_Entkoppeln", () =>
        {
            // Kap. 3.3.5: Dialog „Entkoppeln“ (Alter Unterricht | Pfeil | Neue Unterrichte), „Alle Entkoppeln“ löst auch Klassenkopplungen auf
            R3cModus(false);
            var dd = AppZustand.D;
            var u = dd.Unterrichte.FirstOrDefault(x => x.Zeilen.Count >= 2) ?? throw new InvalidOperationException("kein gekoppelter Unterricht in der Beispielschule");
            var dlg = new EntkoppelnDialog(u);
            dlg.Show(this);
            dlg.Markieren(1);
            dlg.Verschieben(true);
            Warten(300);
            R3cPruefen(dlg.Zeilen.SequenceEqual(new[] { 1 }), "Pfeil: neue Unterrichte " + string.Join(",", dlg.Zeilen));
            var texte = R3cAlle(dlg).Select(c => c.Text).ToList();
            R3cPruefen(texte.Contains($"Alter Unterricht  U-Nr. {u.Id}, Wst {u.Wochenstunden}") && texte.Contains("Neue Unterrichte") && texte.Contains("Alle Entkoppeln"), "Beschriftungen: " + string.Join(" | ", texte.Where(t => t.Length > 0)));
            Foto(Path.Combine(ordner, "R3C_SP03_Entkoppeln_Dialog.png"));
            dlg.Close();
            // Ergebnis auf einer Kopie
            var probe = Dokument.Klonen(dd);
            var zeilen = probe.Unterrichte.First(x => x.Id == u.Id).Zeilen.Count;
            var neue = Core.Planung.Unterrichtswerkzeuge.Entkoppeln(probe, u.Id, new[] { 1 });
            R3cPruefen(neue.Count == 1 && probe.Unterrichte.First(x => x.Id == u.Id).Zeilen.Count == zeilen - 1, "Entkoppeln: Zeile nicht als eigener Unterricht");
            var probe2 = Dokument.Klonen(dd);
            var klassen = u.Zeilen.Sum(z => Math.Max(1, z.KlassenIds.Count));
            var alle = Core.Planung.Unterrichtswerkzeuge.AlleEntkoppeln(probe2, u.Id);
            R3cPruefen(alle.Count == klassen - 1, $"Alle Entkoppeln: {alle.Count + 1} Unterrichte statt {klassen}");
            log.Add($"INFO  R3C_SP03: U{u.Id} ({u.Zeilen.Count} Zeilen): Entkoppeln → neu {string.Join(",", neue)}; Alle Entkoppeln → {alle.Count + 1} Unterrichte");
        }, 1);

        Schritt("R3C_SP04_Zeitwuensche_Optimierung_Diagnose", () =>
        {
            // Stundenplan-Handbuch: Zeitwünsche eingeben, Optimierung starten, Diagnose – Fenster und Dialoge öffnen
            R3cModus(false);
            var zw = Max(ZeitwuenscheFenster.Zeigen(ElementTyp.Lehrer, AppZustand.D.Lehrer.First().Id));
            Warten(200);
            var diag = Oeffnen<DiagnoseFenster>("diag", () => new DiagnoseFenster());
            LayoutMdi(MdiLayout.TileVertical);
            var opt = new OptimierungDialog();
            opt.Show(this);
            Warten(300);
            log.Add($"INFO  R3C_SP04: Zeitwünsche „{zw.Text}“, Diagnose „{diag.Text}“, Optimierung „{opt.Text}“ ({R3cAlle(opt).OfType<RadioButton>().Count()} Optionsfelder)");
        }, 2);

        Schritt("R3C_SP05_Stundenplan_verplanen_Druck", () =>
        {
            // Stundenplan ansehen, Stunde wählen (grüne Felder), Druck
            R3cModus(false);
            var dd = AppZustand.D;
            var sp = Max(StundenplanFenster.Neu(ElementTyp.Klasse, Stammdaten.Sortiert(dd.Klassen).First().Id, false));
            Warten(300);
            var p = dd.Stundenplan.First(x => sp.Plan.StundenAm(x.Tag, x.Stunde).Contains(x));
            sp.StundeAnklicken(p);
            Warten(200);
            var u = dd.Unterrichte.First(x => x.Id == p.UnterrichtId);
            var gruen = Enumerable.Range(0, dd.Zeitraster.TageProWoche).SelectMany(t => Enumerable.Range(1, dd.Zeitraster.StundenProTag).Select(s => (t, s)))
                .Count(x => Core.Planung.Planungsdienst.Status(dd, AppZustand.Doc.Index, u, x.t, x.s, 1, new[] { p }) == Core.Planung.Feldstatus.Frei);
            var bilder = StundenplanDruck.Bilder(ElementTyp.Klasse, new List<int> { dd.Klassen[0].Id }, new StundenplanFormat { Typ = ElementTyp.Klasse, Gross = false, Schriftgroesse = 8 });
            R3cPruefen(bilder.Count > 0, "Druck ohne Seite");
            bilder[0].Save(Path.Combine(ordner, "R3C_SP05_Druck.png"));
            log.Add($"INFO  R3C_SP05: Stunde U{p.UnterrichtId} gewählt, {gruen} grüne Felder; Druck {bilder.Count} Seite(n)");
        }, 3);
        // R3D: Robustheit – Fensterrundgang durch alle Menüband-Einträge beider Modi (Beispielschule und leere Datei), Fehleingaben
        // Zeilen sofort in r3d.log (Fortschritt, falls etwas hängt); Befunde zusätzlich ins Selbsttest-Protokoll
        var r3dPfad = Path.Combine(ordner, "r3d.log");
        void R3DMelden(string z)
        {
            File.AppendAllText(r3dPfad, z + Environment.NewLine);
            if (!z.StartsWith("  … ", StringComparison.Ordinal)) log.Add(z);
        }
        void R3DRundgang(bool leer)
        {
            var f = Fensterrundgang(leer, R3DMelden);
            if (f.Count > 0) throw new InvalidOperationException($"{f.Count} Ausnahme(n)/Problem(e) im Fensterrundgang – Einzelheiten in den Zeilen „FEHLER R3D“.");
        }
        Schritt("R3D_Fensterrundgang", () => R3DRundgang(false), -1);
        Schritt("R3D_Fensterrundgang_leer", () => R3DRundgang(true), -1);
        Schritt("R3D_Fehleingaben", () =>
        {
            var f = Fehleingaben(R3DMelden);
            if (f.Count > 0) throw new InvalidOperationException($"{f.Count} Problem(e) bei Fehleingaben – Einzelheiten in den Zeilen „FEHLER R3D“.");
        }, -1);
        // Normale Stundenplanung im laufenden Programm: Verschieben, Tauschen, Entplanen und jeweils Rückgängig
        Schritt("R3D_Stundenplanung", () =>
        {
            var doc = AppZustand.Doc;
            var dd = AppZustand.D;
            if (dd.AktivePeriode.Fixiert || dd.Stundenplan.Count < 2) { log.Add("INFO  R3D Stundenplanung: kein verplanter Unterricht"); return; }
            var ix = doc.Index;
            var vorher = System.Text.Json.JsonSerializer.Serialize(dd.Stundenplan.Select(x => (x.UnterrichtId, x.Tag, x.Stunde)).ToList());
            // 1. Verschieben an eine freie Stelle
            (int Idx, int Tag, int Stunde)? ziel = null;
            for (var i = 0; i < dd.Stundenplan.Count && ziel is null; i++)
            {
                var p = dd.Stundenplan[i];
                if (p.Fixiert || !ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u) || Core.Planung.Planungsdienst.BlockVon(dd, p).Count > 1) continue;
                for (var t = 0; t < dd.Zeitraster.TageProWoche && ziel is null; t++)
                    for (var st = 1; st <= dd.Zeitraster.StundenProTag && ziel is null; st++)
                        if ((t, st) != (p.Tag, p.Stunde) && Core.Planung.Planungsdienst.Status(dd, ix, u, t, st, 1, new[] { p }) == Core.Planung.Feldstatus.Frei
                            && !dd.Stundenplan.Any(x => x.UnterrichtId == u.Id && x.Tag == t))
                            ziel = (i, t, st);
            }
            if (ziel is { } z)
            {
                doc.Aendern("Selbsttest Stunde verschieben", AenderungsArt.Stundenplan, x => Core.Planung.Planungsdienst.Verschieben(x, x.Stundenplan[z.Idx], z.Tag, z.Stunde, false, false));
                var q = AppZustand.D.Stundenplan[z.Idx];
                if ((q.Tag, q.Stunde) != (z.Tag, z.Stunde)) throw new InvalidOperationException("Verschieben hat die Stunde nicht versetzt.");
                var ixn = AppZustand.Doc.Index;
                if (Core.Planung.Planungsdienst.Hindernisse(AppZustand.D, ixn, ixn.Unterrichte[q.UnterrichtId], q.Tag, q.Stunde).Count > 0)
                    throw new InvalidOperationException("Nach dem Verschieben besteht eine Kollision.");
                doc.Rueckgaengig();
            }
            // 2. Tausch zweier Stunden (erster geprüfter Tausch)
            var dd2 = AppZustand.D;
            var ix2 = AppZustand.Doc.Index;
            var tausch = dd2.Stundenplan.Where(p => !p.Fixiert).Take(60)
                .SelectMany(p => dd2.Stundenplan.Where(o => o != p && o.Tag == p.Tag && !o.Fixiert).Take(10)
                    .Select(o => (p, o, t: Core.Planung.Planungsdienst.TauschPruefen(dd2, ix2, new[] { p }, o.Tag, o.Stunde, out _))))
                .FirstOrDefault(x => x.t != null);
            if (tausch.t != null)
            {
                var (pi, oi) = (dd2.Stundenplan.IndexOf(tausch.p), dd2.Stundenplan.IndexOf(tausch.o));
                var (ot, os) = (tausch.o.Tag, tausch.o.Stunde);
                doc.Aendern("Selbsttest Stunden tauschen", AenderungsArt.Stundenplan, x =>
                {
                    var t = Core.Planung.Planungsdienst.TauschPruefen(x, new DatenIndex(x), new[] { x.Stundenplan[pi] }, ot, os, out var g) ?? throw new InvalidOperationException(g);
                    Core.Planung.Planungsdienst.Tauschen(x, t);
                });
                if ((AppZustand.D.Stundenplan[pi].Tag, AppZustand.D.Stundenplan[pi].Stunde) != (ot, os)) throw new InvalidOperationException("Tausch nicht ausgeführt.");
                doc.Rueckgaengig();
            }
            // 3. Entplanen und Rückgängig
            doc.Aendern("Selbsttest Stunde entplanen", AenderungsArt.Stundenplan, x => Core.Planung.Planungsdienst.Entplanen(x, x.Stundenplan[0]));
            doc.Rueckgaengig();
            var nachher = System.Text.Json.JsonSerializer.Serialize(AppZustand.D.Stundenplan.Select(x => (x.UnterrichtId, x.Tag, x.Stunde)).ToList());
            if (nachher != vorher) throw new InvalidOperationException("Nach Rückgängig weicht der Stundenplan vom Ausgangsstand ab.");
            Max(StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false));
            log.Add($"INFO  R3D Stundenplanung: verschoben {(ziel.HasValue ? "ja" : "nein")}, getauscht {(tausch.t != null ? "ja" : "nein")}, entplant ja, alles rückgängig");
        }, -1);
        Schritt("V60_Planungslauf", () =>
        {
            ModusFuerBild(false);
            var f = Planungslauf(400, log.Add);
            if (f.Count > 0) throw new InvalidOperationException($"{f.Count} Fehler im Planungslauf, erster: {f[0]}");
        }, -1);
        // R3E: Planungsfolge bei offenen Fenstern (Vertretungen, Absenzen, Vertretungsvorschlag, Lehrerplan): Absenzen anlegen und löschen,
        // Vertretung zuweisen und entfernen, Entfall, Rückgängig und Wiederholen; jede Aktualisierung der Fenster ohne Ausnahme
        Schritt("R3E_Planungsfolge_offene_Fenster", () =>
        {
            ModusFuerBild(true);
            AppZustand.DatumSetzen(tag);
            var sicherung = Dokument.Klonen(AppZustand.D);
            try
            {
                foreach (var s in new[] { "vertr", "abw", "vorschlag" }) FensterOeffnen(s);
                var r = new Random(7);
                var schritte = 0;
                for (var i = 0; i < 40; i++)
                {
                    var d0 = AppZustand.D;
                    switch (r.Next(6))
                    {
                        case 0:
                            var l = d0.Lehrer[r.Next(d0.Lehrer.Count)].Id;
                            AppZustand.Doc.Aendern("R3E Absenz", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.AbsenzVerwaltung.Speichern(x,
                                new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = l, Von = tag, Bis = tag.AddDays(r.Next(3)) } }, Array.Empty<Abwesenheit>()));
                            break;
                        case 1 when d0.Abwesenheiten.Count > 0:
                            var aid = d0.Abwesenheiten[r.Next(d0.Abwesenheiten.Count)].Id;
                            AppZustand.Doc.Aendern("R3E Absenz löschen", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.AbsenzVerwaltung.Speichern(x, Array.Empty<Abwesenheit>(), new[] { x.Abwesenheiten.First(a => a.Id == aid) }));
                            break;
                        case 2:
                            if (d0.Vertretungen.FirstOrDefault(v => v.Offen && v.Datum == tag) is { } ov && Core.Vertretungsplanung.VertretungsVorschlag.Berechnen(d0, ov).FirstOrDefault() is { } k)
                            {
                                                                AppZustand.VertretungWaehlen(ov);
                                AppZustand.Doc.Aendern("R3E Vertretung", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.VertreterSetzen(x, x.Vertretungen.First(v => v.Id == ov.Id), k.Lehrer.Id));
                            }
                            break;
                        case 3:
                            if (d0.Vertretungen.FirstOrDefault(v => v.Offen && v.Art == VertretungsArt.Vertretung) is { } ev)
                                AppZustand.Doc.Aendern("R3E Entfall", AenderungsArt.Vertretung, x => Core.Vertretungsplanung.Vertretungen.EntfallUmschalten(x, x.Vertretungen.First(v => v.Id == ev.Id)));
                            break;
                        case 4 when AppZustand.Doc.KannRueckgaengig:
                            AppZustand.Doc.Rueckgaengig();
                            break;
                        default:
                            AppZustand.Doc.Wiederholen();
                            break;
                    }
                    schritte++;
                    Warten(120);
                }
                log.Add($"INFO  R3E Planungsfolge: {schritte} Schritte bei offenen Fenstern, {AppZustand.D.Vertretungen.Count(v => v.Datum == tag)} Zeilen am Tag");
            }
            finally
            {
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        // R3E: Hauptszenarien der Vertretungsplanung wie vom Benutzer bedient (echte Tasten, Rechtsklick mit Kontextmenü, Eintippen,
        // Doppelklick im Vorschlag, Strg+Z/Strg+Y) bei offenen Fenstern; danach gelten die Datenregeln (erneuter Abgleich ändert nichts,
        // keine Lehrkraft zweimal in derselben Stunde)
        Schritt("R3E_Bedienung_Klicks_Tasten", () =>
        {
            ModusFuerBild(true);
            AppZustand.DatumSetzen(tag);
            var sicherung = Dokument.Klonen(AppZustand.D);
            var erledigt = new List<string>();
            try
            {
                var abw = Max(FensterOeffnen("abw")!) as AbwesenheitenFenster ?? throw new InvalidOperationException("Absenzfenster fehlt");
                var vertr = FensterOeffnen("vertr") as VertretungenFenster ?? throw new InvalidOperationException("Vertretungsfenster fehlt");
                var vorschlag = FensterOeffnen("vorschlag") as VertretungsvorschlagFenster ?? throw new InvalidOperationException("Vorschlagsfenster fehlt");
                LayoutMdi(MdiLayout.TileVertical);
                Warten(300);
                List<Vertretung> Offene() => AppZustand.D.Vertretungen.Where(v => v.Datum == tag && v.Offen && v.Art == VertretungsArt.Vertretung).OrderBy(v => v.Stunde).ToList();
                // 1. Absenz per Tastatur: Kurzname in die Eingabezeile tippen, Enter
                abw.SelbsttestReiter(0);
                var dd = AppZustand.D;
                var lehrer = dd.Lehrer.Where(l => !dd.Abwesenheiten.Any(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id && tag >= a.Von && tag <= a.Bis))
                    .OrderByDescending(l => Core.Vertretungsplanung.Tagesplan.Berechnen(dd, tag).VonLehrer(l.Id).Count(e => e.Findetstatt)).First();
                Pruefen(abw.SelbsttestTippen("E", lehrer.Kurzname), $"Absenz {lehrer.Kurzname}: Eingabe abgelehnt");
                abw.SelbsttestZeileVerlassen();
                Warten(400);
                var absenz = AppZustand.D.Abwesenheiten.FirstOrDefault(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == lehrer.Id && a.Von == tag)
                             ?? throw new InvalidOperationException($"Absenz {lehrer.Kurzname} nicht angelegt");
                Pruefen(Offene().Count > 0, "Absenz ohne offene Vertretung");
                erledigt.Add($"Absenz {lehrer.Kurzname} getippt ({Offene().Count} offen)");
                // 2. Rechtsklick auf eine offene Zeile › „Vertreter (bester Vorschlag)“ › erster Vorschlag
                Point? zelle;
                ToolStripMenuItem? Eintrag(ContextMenuStrip m, string anfang) =>
                    m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Available && i.Enabled && (i.Text ?? "").StartsWith(anfang, StringComparison.Ordinal));
                bool Kontext(int vid, string eintrag, bool untermenue = false)
                {
                    vertr.Activate();
                    Warten(100);
                    if ((zelle = vertr.SelbsttestZelle(vid, "Nr")) is not Point p) return false;
                    MenuesSchliessen();
                    RechtsKlick(vertr.SelbsttestTabelle, p);
                    var m = OffeneKontextmenues().FirstOrDefault();
                    var i = m is null ? null : Eintrag(m, eintrag);
                    if (i is null) { MenuesSchliessen(); return false; }
                    var ziel = untermenue ? i.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.Enabled) : i;
                    MenuesSchliessen();
                    if (ziel is null) return false;
                    ziel.PerformClick();
                    Warten(300);
                    return true;
                }
                var o1 = Offene()[0];
                Pruefen(Kontext(o1.Id, "Vertreter (bester Vorschlag)", true), "Kontextmenü „Vertreter (bester Vorschlag)“ fehlt bzw. leer");
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o1.Id).VertreterId.HasValue, "Vertreter aus dem Kontextmenü nicht eingesetzt");
                erledigt.Add($"Kontextmenü Vertreter {o1.Stunde}. Std.");
                // 3. Entf auf der Vertreterzelle: wieder offen; Strg+Z setzt den Vertreter wieder ein, Strg+Y nimmt ihn wieder heraus
                Pruefen(vertr.SelbsttestZelle(o1.Id, "Vertreter") != null, "Zeile nach dem Einsetzen nicht mehr in der Liste");
                Steuerelemente.Tabellenbedienung.Senden(vertr.SelbsttestTabelle, Keys.Delete);
                Warten(300);
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o1.Id).Offen, "Entf auf dem Vertreter macht die Stunde nicht wieder offen");
                Steuerelemente.Tabellenbedienung.Senden(vertr.SelbsttestTabelle, Keys.Control | Keys.Z);
                Warten(300);
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o1.Id).VertreterId.HasValue, "Strg+Z stellt den Vertreter nicht wieder her");
                Steuerelemente.Tabellenbedienung.Senden(vertr.SelbsttestTabelle, Keys.Control | Keys.Y);
                Warten(300);
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o1.Id).Offen, "Strg+Y wiederholt das Entfernen nicht");
                erledigt.Add("Entf, Strg+Z, Strg+Y");
                // 4. Rechtsklick › „Entfall“, danach „Entfall rückgängig machen“
                var o2 = Offene()[0];
                Pruefen(Kontext(o2.Id, "Entfall"), "Kontextmenü „Entfall“ fehlt");
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o2.Id).IstEntfall, "Entfall aus dem Kontextmenü nicht gesetzt");
                Pruefen(Kontext(o2.Id, "Entfall rückgängig machen"), "Kontextmenü „Entfall rückgängig machen“ fehlt");
                Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o2.Id).Offen, "Entfall nicht rückgängig gemacht");
                erledigt.Add($"Kontextmenü Entfall {o2.Stunde}. Std. und zurück");
                // 5. F3 springt zur nächsten offenen Vertretung, Doppelklick im Vorschlag setzt die erste Lehrkraft ein
                vertr.SelbsttestZelle(o2.Id, "Nr");
                Steuerelemente.Tabellenbedienung.Senden(vertr.SelbsttestTabelle, Keys.F3);
                Warten(300);
                Pruefen(vertr.SelbsttestTabelle.CurrentRow?.Tag is Vertretung { Offen: true }, "F3 steht nicht auf einer offenen Vertretung");
                if (Offene().FirstOrDefault() is { } o3)
                {
                    AppZustand.VertretungWaehlen(o3);
                    Warten(300);
                    if (vorschlag.SelbsttestKandidaten().FirstOrDefault() is { Lehrer: { } k })
                    {
                        vorschlag.SelbsttestDoppelklick(k.Id);
                        Warten(300);
                        Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o3.Id).VertreterId == k.Id, $"Doppelklick im Vorschlag setzt {k.Kurzname} nicht ein");
                        erledigt.Add($"Vorschlag-Doppelklick {k.Kurzname}");
                    }
                }
                // 6. Vertreter eintippen
                if (Offene().FirstOrDefault() is { } o4)
                {
                    var tp = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag);
                    if (Core.Vertretungsplanung.VertretungsVorschlag.Berechnen(AppZustand.D, o4).Select(x => x.Lehrer)
                            .FirstOrDefault(l => Core.Vertretungsplanung.Vertretungen.LehrerBelegt(AppZustand.D, tp, l.Id, o4.Stunde, o4) is null) is { } frei)
                    {
                        vertr.SelbsttestEingeben(o4.Id, "Vertreter", frei.Kurzname);
                        Warten(300);
                        Pruefen(AppZustand.D.Vertretungen.First(v => v.Id == o4.Id).VertreterId == frei.Id, $"eingetippter Vertreter {frei.Kurzname} nicht übernommen");
                        erledigt.Add($"{frei.Kurzname} eingetippt");
                    }
                }
                // 7. Absenz mit Entf löschen (Rückfrage mit Ja): die Vertretungen verschwinden, Strg+Z bringt sie zurück
                abw.Activate();
                abw.SelbsttestWaehlen("E", absenz.Id);
                abw.SelbsttestTaste(Keys.Delete);
                Warten(400);
                Pruefen(AppZustand.D.Abwesenheiten.All(a => a.Id != absenz.Id), "Entf löscht die Absenz nicht");
                Pruefen(AppZustand.D.Vertretungen.All(v => v.AbwesenheitId != absenz.Id), "Vertretungen der gelöschten Absenz bleiben stehen");
                Ui.Rueckgaengig();
                Warten(400);
                Pruefen(AppZustand.D.Abwesenheiten.Any(a => a.Id == absenz.Id), "Strg+Z stellt die gelöschte Absenz nicht wieder her");
                erledigt.Add("Absenz Entf und Strg+Z");
                // Datenregeln: erneuter Abgleich ändert nichts, keine Lehrkraft zweimal in derselben Stunde
                var stand = Dokument.Klonen(AppZustand.D);
                var vorher = System.Text.Json.JsonSerializer.Serialize(stand.Vertretungen, Dokument.JsonOptionen);
                Core.Vertretungsplanung.Vertretungen.Aktualisieren(stand, tag);
                Pruefen(System.Text.Json.JsonSerializer.Serialize(stand.Vertretungen, Dokument.JsonOptionen) == vorher, "erneuter Abgleich nach der Bedienung ändert die Vertretungen");
                var tpEnde = Core.Vertretungsplanung.Tagesplan.Berechnen(AppZustand.D, tag);
                var doppelt = tpEnde.Eintraege.Where(e => e.Findetstatt && !tpEnde.IstBereitschaft(e) && e.Vertretung?.Mitbetreuung != true
                                  && e.Vertretung?.Art is not (VertretungsArt.Betreuung or VertretungsArt.Klausur or VertretungsArt.Veranstaltung or VertretungsArt.Pausenaufsicht or VertretungsArt.Sondereinsatz))
                    .SelectMany(e => e.LehrerIds.Select(l => (l, e.Stunde, U: e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId ?? -(e.Vertretung?.Id ?? 0))))
                    .GroupBy(x => (x.l, x.Stunde)).Where(g => g.Select(x => x.U).Distinct().Count() > 1).ToList();
                Pruefen(doppelt.Count == 0, "Lehrkraft doppelt: " + string.Join(", ", doppelt.Select(g => $"{AppZustand.Doc.Index.KLehrer(g.Key.l)} {g.Key.Stunde}. Std.")));
                log.Add("INFO  R3E Bedienung: " + string.Join("; ", erledigt));
            }
            finally
            {
                MenuesSchliessen();
                AlleSchliessen();
                AppZustand.Setzen(new Dokument(Dokument.Klonen(sicherung)), false);
            }
        }, -1);
        // V50: Aufklapplisten im Bild (Vergleich vorher/nachher): offene Liste, Tippen mitten im Wort ohne Umlaut, große Liste,
        // Feld am unteren Bildschirmrand, Mehrfachauswahl unter einer Zelle
        Schritt("V50_Aufklapplisten_Bilder", () =>
        {
            var bild = Screen.PrimaryScreen!.WorkingArea;
            void Ausschnitt(string name, Rectangle r)
            {
                Warten(350);
                r = Rectangle.Intersect(Rectangle.Inflate(r, 12, 12), Screen.PrimaryScreen!.Bounds);
                if (r.Width < 8 || r.Height < 8) return;
                using var bmp = new Bitmap(r.Width, r.Height);
                using (var gr = Graphics.FromImage(bmp)) gr.CopyFromScreen(r.Location, Point.Empty, r.Size);
                bmp.Save(Path.Combine(ordner, name + "_F.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            Rectangle Mit(ComboBox cb) => Steuerelemente.ListenSuche.ListenRechteck(cb) is { } l ? Rectangle.Union(cb.RectangleToScreen(cb.ClientRectangle), l) : cb.RectangleToScreen(cb.ClientRectangle);
            using var f = new Form { Text = "Aufklapplisten", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(bild.Left + 40, bild.Top + 40, 760, 520), Font = Ui.Schrift, TopMost = true };
            var lehrer = new ComboBox { Left = 20, Top = 20, Width = 140, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var l in Stammdaten.Sortiert(AppZustand.D, ElementTyp.Lehrer)) lehrer.Items.Add(l.Kurzname);
            var gross = new ComboBox { Left = 400, Top = 20, Width = 140 };
            for (var i = 1; i <= 600; i++) gross.Items.Add($"E{i:000}");
            var g = new DataGridView { Left = 20, Top = 300, Width = 300, Height = 120, AllowUserToAddRows = false, RowHeadersVisible = false };
            g.Columns.Add("L", "Lehrkräfte");
            g.Rows.Add("");
            f.Controls.AddRange(new Control[] { lehrer, gross, g });
            f.Show();
            Steuerelemente.ListenSuche.Einrichten(lehrer);
            Steuerelemente.ListenSuche.Einrichten(gross, langname: k => $"Eintrag Nummer {k[1..]}");
            lehrer.SelectedIndex = 0;
            Warten(300);
            // 1. offene Liste
            lehrer.Focus();
            lehrer.DroppedDown = true;
            Ausschnitt("V50_Liste_offen", Mit(lehrer));
            lehrer.DroppedDown = false;
            // 2. Tippen mitten im Wort ohne Umlaut („uller“ findet „Müller“)
            lehrer.Focus();
            Steuerelemente.ListenSuche.SelbsttestTippen(lehrer, "uller");
            Ausschnitt("V50_Tippen_uller", Mit(lehrer));
            log.Add($"INFO  V50 Tippen „uller“: markiert „{(lehrer.DroppedDown ? Steuerelemente.ListenSuche.Markierter(lehrer) : "(zu)")}“");
            Steuerelemente.ListenSuche.SelbsttestTaste(lehrer, Keys.Escape);
            // 3. große Liste (600 Einträge), Tippen springt
            gross.Focus();
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            Steuerelemente.ListenSuche.SelbsttestTippen(gross, "E45");
            log.Add($"INFO  V50 600 Einträge: Tippen „E45“ in {uhr.ElapsedMilliseconds} ms, markiert „{Steuerelemente.ListenSuche.Markierter(gross)}“");
            Ausschnitt("V50_Gross_600", Mit(gross));
            Steuerelemente.ListenSuche.SelbsttestTaste(gross, Keys.Escape);
            // 4. Feld am unteren Bildschirmrand: die Liste öffnet nach oben
            f.Bounds = new Rectangle(bild.Left + 40, bild.Bottom - 120, 760, 110);
            lehrer.Top = 40;
            Warten(300);
            lehrer.Focus();
            lehrer.DroppedDown = true;
            var lr = Steuerelemente.ListenSuche.ListenRechteck(lehrer);
            log.Add($"INFO  V50 unterer Rand: Feld {lehrer.RectangleToScreen(lehrer.ClientRectangle)}, Liste {lr}, Bildschirm unten {bild.Bottom}");
            Ausschnitt("V50_Unterer_Rand", Mit(lehrer));
            lehrer.DroppedDown = false;
            // 5. Mehrfachauswahl unter einer Zelle
            f.Bounds = new Rectangle(bild.Left + 40, bild.Top + 40, 760, 520);
            lehrer.Top = 20;
            Warten(200);
            g.CurrentCell = g.Rows[0].Cells[0];
            var eintraege = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Lehrer).Select(l => new Steuerelemente.MehrfachAuswahl.Eintrag(l.Kurzname, l is Lehrer le ? le.VollerName : l.Langname, Steuerelemente.MehrfachAuswahl.Symbol(ElementTyp.Lehrer))).ToList();
            Steuerelemente.MehrfachAuswahl.Zeigen(g, 0, 0, eintraege, new[] { eintraege[1].Kurz, eintraege[3].Kurz }, true, _ => { });
            Warten(300);
            var ml = Steuerelemente.MehrfachAuswahl.Offen;
            if (ml != null)
            {
                Control aussen = ml;
                while (aussen.Parent is { } p && p is not ToolStripDropDown) aussen = p;
                Ausschnitt("V50_Mehrfach", Rectangle.Union(g.RectangleToScreen(g.GetCellDisplayRectangle(0, 0, false)), aussen.RectangleToScreen(aussen.ClientRectangle)));
            }
            Steuerelemente.MehrfachAuswahl.SelbsttestSchliessen();
            f.Close();
        }, -1);
        // V51: Bedienung der Aufklapplisten mit echten Tastendrücken: Klick ins Feld öffnet, Tippen mitten im Wort ohne Umlaut, Pfeile,
        // Pos1/Ende, Enter, Tab, Esc, Klick daneben, große Liste, nach oben aufklappen am unteren Rand, Mehrfachauswahl (Leertaste,
        // Strg+A, Suchfeld)
        Schritt("V51_Aufklapplisten_Bedienung", () =>
        {
            var bild = Screen.PrimaryScreen!.WorkingArea;
            var ergebnisse = new List<string>();
            using var f = new Form { Text = "Aufklapplisten", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(bild.Left + 40, bild.Top + 40, 760, 520), Font = Ui.Schrift, TopMost = true };
            var cb = new ComboBox { Left = 20, Top = 20, Width = 140, DropDownStyle = ComboBoxStyle.DropDownList };
            var lehrer = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Lehrer).Select(l => l.Kurzname).ToList();
            foreach (var l in lehrer) cb.Items.Add(l);
            var gross = new ComboBox { Left = 400, Top = 20, Width = 140 };
            for (var i = 1; i <= 600; i++) gross.Items.Add($"E{i:000}");
            var anderes = new TextBox { Left = 20, Top = 80, Width = 140 };
            var g = new DataGridView { Left = 20, Top = 300, Width = 300, Height = 120, AllowUserToAddRows = false, RowHeadersVisible = false };
            g.Columns.Add("L", "Lehrkräfte");
            g.Rows.Add("");
            f.Controls.AddRange(new Control[] { cb, gross, anderes, g });
            f.Show();
            Steuerelemente.ListenSuche.Einrichten(cb);
            Steuerelemente.ListenSuche.Einrichten(gross, langname: k => $"Eintrag Nummer {k[1..]}");
            var start = lehrer.IndexOf("MUE") == 0 ? 1 : 0;
            cb.SelectedIndex = start;
            Warten(300);
            string Wert() => cb.SelectedIndex >= 0 ? lehrer[cb.SelectedIndex] : "";
            var T = Steuerelemente.ListenSuche.SelbsttestTaste;
            // Klick in das Feld öffnet die Liste
            cb.Focus();
            Steuerelemente.ListenSuche.SelbsttestFeldKlick(cb);
            Warten(200);
            Pruefen(cb.DroppedDown, "Klick in das Feld öffnet die Liste nicht");
            T(cb, Keys.Escape);
            Warten(100);
            Pruefen(!cb.DroppedDown && Wert() == lehrer[start], "Esc nach dem Öffnen ändert den Wert bzw. schließt nicht");
            ergebnisse.Add("Klick ins Feld öffnet");
            // Tippen mitten im Wort ohne Umlaut, Enter übernimmt
            Steuerelemente.ListenSuche.SelbsttestTippen(cb, "uller");
            Warten(100);
            Pruefen(cb.DroppedDown && Steuerelemente.ListenSuche.Markierter(cb) == "MUE", $"„uller“ markiert „{Steuerelemente.ListenSuche.Markierter(cb)}“ statt MUE");
            T(cb, Keys.Enter);
            Warten(100);
            Pruefen(!cb.DroppedDown && Wert() == "MUE", $"Enter übernimmt nicht (Wert {Wert()})");
            ergebnisse.Add("„uller“ findet MUE, Enter übernimmt");
            // Esc stellt den alten Wert her, auch nach dem Tippen
            Steuerelemente.ListenSuche.SelbsttestTippen(cb, "sch");
            Warten(80);
            T(cb, Keys.Escape);
            Warten(80);
            Pruefen(!cb.DroppedDown && Wert() == "MUE" && cb.Text == "MUE", $"Esc stellt den alten Wert nicht her ({Wert()}, „{cb.Text}“)");
            ergebnisse.Add("Esc stellt her");
            // Pfeil, Pos1, Ende in der offenen Liste
            cb.DroppedDown = true;
            Warten(150);
            T(cb, Keys.End);
            Warten(80);
            Pruefen(Steuerelemente.ListenSuche.Markierter(cb) == lehrer[^1], $"Ende markiert „{Steuerelemente.ListenSuche.Markierter(cb)}“");
            T(cb, Keys.Home);
            Warten(80);
            Pruefen(Steuerelemente.ListenSuche.Markierter(cb) == lehrer[0], $"Pos1 markiert „{Steuerelemente.ListenSuche.Markierter(cb)}“");
            T(cb, Keys.Enter);
            Warten(80);
            Pruefen(Wert() == lehrer[0], $"Pos1 und Enter wählen nicht den ersten Eintrag ({Wert()})");
            ergebnisse.Add("Pos1/Ende/Enter");
            // Tab übernimmt den Treffer und springt weiter
            var ziel = lehrer.First(l => l.StartsWith("S", StringComparison.OrdinalIgnoreCase) && l != lehrer[0]);
            cb.Focus();
            Steuerelemente.ListenSuche.SelbsttestTippen(cb, ziel.ToLowerInvariant());
            Warten(80);
            var tabEvent = new PreviewKeyDownEventArgs(Keys.Tab);
            Aufrufen(cb, "OnPreviewKeyDown", tabEvent);
            Warten(80);
            Pruefen(Wert() == ziel, $"Tab übernimmt „{ziel}“ nicht ({Wert()})");
            ergebnisse.Add($"Tab übernimmt {ziel}");
            // Klick daneben mit ungültigem Text: alter Wert bleibt
            cb.Focus();
            Steuerelemente.ListenSuche.SelbsttestTippen(cb, "zzq");
            Warten(80);
            anderes.Focus();
            cb.DroppedDown = false;
            Warten(250);
            Pruefen(Wert() == ziel, $"Klick daneben ändert den Wert ({Wert()})");
            ergebnisse.Add("Klick daneben ohne Änderung");
            // 600 Einträge: schnell
            gross.Focus();
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            Steuerelemente.ListenSuche.SelbsttestTippen(gross, "nummer 045");
            uhr.Stop();
            Warten(80);
            Pruefen(Steuerelemente.ListenSuche.Markierter(gross) == "E045", $"„nummer 045“ markiert „{Steuerelemente.ListenSuche.Markierter(gross)}“");
            Pruefen(uhr.ElapsedMilliseconds < 1500, $"Tippen in 600 Einträgen dauert {uhr.ElapsedMilliseconds} ms");
            T(gross, Keys.Escape);
            ergebnisse.Add($"600 Einträge: 10 Tasten in {uhr.ElapsedMilliseconds} ms");
            // unterer Bildschirmrand: nach oben aufklappen
            f.Bounds = new Rectangle(bild.Left + 40, bild.Bottom - 110, 760, 100);
            cb.Top = 30;
            Warten(250);
            cb.Focus();
            cb.DroppedDown = true;
            Warten(200);
            var lr = Steuerelemente.ListenSuche.ListenRechteck(cb);
            var feld = cb.RectangleToScreen(cb.ClientRectangle);
            cb.DroppedDown = false;
            Pruefen(lr is { } r0 && r0.Bottom <= feld.Top + 3 && r0.Height >= 5 * cb.ItemHeight, $"am unteren Rand: Liste {lr}, Feld {feld}");
            ergebnisse.Add($"unterer Rand: Liste nach oben ({lr?.Height} px)");
            // Mehrfachauswahl: Suchfeld filtert, Leertaste schaltet, Strg+A wählt alle sichtbaren, Auswahl bleibt über den Filter erhalten
            f.Bounds = new Rectangle(bild.Left + 40, bild.Top + 40, 760, 520);
            cb.Top = 20;
            Warten(200);
            g.CurrentCell = g.Rows[0].Cells[0];
            var eintraege = Stammdaten.Sortiert(AppZustand.D, ElementTyp.Lehrer).Select(l => new Steuerelemente.MehrfachAuswahl.Eintrag(l.Kurzname, l is Lehrer le ? le.VollerName : l.Langname)).ToList();
            List<string>? res = null;
            Steuerelemente.MehrfachAuswahl.Zeigen(g, 0, 0, eintraege, new[] { eintraege[0].Kurz }, true, x => res = x);
            Warten(250);
            var ml = Steuerelemente.MehrfachAuswahl.Offen ?? throw new InvalidOperationException("Mehrfachauswahl nicht offen");
            void Zeichen(string text) { foreach (var ch in text) Aufrufen(ml, "OnKeyPress", new KeyPressEventArgs(ch)); }
            void Taste(Keys k) => Aufrufen(ml, "OnKeyDown", new KeyEventArgs(k));
            Zeichen("uller");
            Warten(80);
            Pruefen(ml.Items.Count == 1 && ((Steuerelemente.MehrfachAuswahl.Eintrag)ml.Items[0]).Kurz == "MUE", $"Suchfeld „uller“ zeigt {ml.Items.Count} Einträge");
            Taste(Keys.Control | Keys.A);
            Warten(80);
            Zeichen("\b\b\b\b\b");
            Warten(80);
            Pruefen(ml.Items.Count == eintraege.Count, "Rücktaste leert das Suchfeld nicht");
            var zweiter = Enumerable.Range(1, ml.Items.Count - 1).First(i => ((Steuerelemente.MehrfachAuswahl.Eintrag)ml.Items[i]).Kurz != "MUE");
            ml.Focus();
            Aufklappliste_Fokus(ml, zweiter);
            Taste(Keys.Space);
            Warten(80);
            Taste(Keys.Enter);
            Warten(150);
            Pruefen(res != null && res.Contains(eintraege[0].Kurz) && res.Contains("MUE") && res.Contains(eintraege[zweiter].Kurz),
                $"Mehrfachauswahl übernimmt {string.Join(",", res ?? new())} (erwartet {eintraege[0].Kurz}, MUE, {eintraege[zweiter].Kurz})");
            ergebnisse.Add($"Mehrfachauswahl: Suche, Strg+A, Rücktaste, Leertaste ergibt {string.Join(",", res!)}");
            f.Close();
            log.Add("INFO  V51 Aufklapplisten: " + string.Join("; ", ergebnisse));

            static void Aufklappliste_Fokus(ListBox l, int i)
            {
                // Tastaturfokus auf einen Eintrag setzen, ohne die Auswahl zu ändern (wie Strg+Pfeil)
                if (l.IsHandleCreated) SendMessageInt(l.Handle, 0x019E /* LB_SETCARETINDEX */, i, 0);
            }
        }, -1);
        // Planen per Tastatur: Pfeil wählt die Nachbarstunde, Strg+Pfeil verschiebt in ein freies Feld, Rückgängig stellt her
        Schritt("R3D_Tastaturplanung", () =>
        {
            // Planen per Tastatur gilt im Stundenplanmodus (im Vertretungsmodus zeigt der Plan den Tag)
            var warVertretung = AppZustand.Vertretungsmodus;
            if (warVertretung) VertretungsmodusUmschalten();
            try { TastaturplanungPruefen(); }
            finally { if (warVertretung && !AppZustand.Vertretungsmodus) VertretungsmodusUmschalten(); }
        }, -1);
        void TastaturplanungPruefen()
        {
            var dd = AppZustand.D;
            if (dd.AktivePeriode.Fixiert || dd.Stundenplan.Count == 0) { log.Add("INFO  R3D Tastatur: kein verplanter Unterricht"); return; }
            var ix = AppZustand.Doc.Index;
            foreach (var k in dd.Klassen)
            {
                var stunden = dd.Stundenplan.Where(p => ix.Unterrichte.TryGetValue(p.UnterrichtId, out var u) && u.KlassenIds.Contains(k.Id) && !p.Fixiert
                                                        && Core.Planung.Planungsdienst.BlockVon(dd, p).Count == 1).ToList();
                foreach (var p in stunden)
                {
                    var u = ix.Unterrichte[p.UnterrichtId];
                    var s = p.Stunde + 1;
                    if (s > dd.Zeitraster.StundenProTag || Core.Planung.Planungsdienst.Status(dd, ix, u, p.Tag, s, 1, new[] { p }) != Core.Planung.Feldstatus.Frei) continue;
                    if (dd.Stundenplan.Any(x => x.UnterrichtId == u.Id && x.Tag == p.Tag && x != p)) continue;
                    var f = StundenplanFenster.Neu(ElementTyp.Klasse, k.Id, false);
                    Max(f);
                    var idx = dd.Stundenplan.IndexOf(p);
                    f.StundeWaehlen(p);
                    if (!f.TasteSimulieren(Keys.Control | Keys.Down)) throw new InvalidOperationException($"Strg+Pfeil wurde nicht ausgewertet ({f.TastaturZustand}).");
                    var q = AppZustand.D.Stundenplan[idx];
                    if ((q.Tag, q.Stunde) != (p.Tag, s)) throw new InvalidOperationException($"Strg+Pfeil hat die Stunde nicht verschoben ({q.Tag}/{q.Stunde} statt {p.Tag}/{s}).");
                    AppZustand.Doc.Rueckgaengig();
                    // Pfeil ohne Strg wählt eine andere Stunde der Klasse
                    var f2 = StundenplanFenster.Neu(ElementTyp.Klasse, k.Id, false);
                    var erste = AppZustand.D.Stundenplan.First(x => ix.Unterrichte.TryGetValue(x.UnterrichtId, out var uu) && uu.KlassenIds.Contains(k.Id));
                    f2.StundeWaehlen(erste);
                    f2.TasteSimulieren(Keys.Right);
                    f2.TasteSimulieren(Keys.Down);
                    log.Add($"INFO  R3D Tastatur: {k.Kurzname} U{u.Id} mit Strg+Pfeil verschoben und zurückgenommen, Auswahl per Pfeil: U{f2.GewaehlteStunde?.UnterrichtId}");
                    AlleSchliessen();
                    return;
                }
            }
            log.Add("INFO  R3D Tastatur: keine frei verschiebbare Stunde gefunden");
        }
        Schritt("R3D_Einstellungen_Rundreise", () =>
        {
            // Benutzereinstellungen (einstellungen.json, gleiche Optionen wie Speichern/Laden): jedes Feld mit Nicht-Standardwert übersteht die Rundreise
            var abweichungen = new List<string>();
            var optionen = new System.Text.Json.JsonSerializerOptions();
            foreach (var t in Rundreise.Modelltypen(typeof(Benutzereinstellungen)))
            {
                var o = Activator.CreateInstance(t)!;
                new Rundreise.Fueller().Fuellen(o, 0);
                var geladen = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(o, t, optionen), t, optionen)!;
                Rundreise.Vergleichen(o, geladen, t.Name, abweichungen);
            }
            // Ansichtseinstellungen in der Schuldatei: Herauslösen → Schuldatei speichern/laden → Übernehmen
            var e1 = new Benutzereinstellungen();
            new Rundreise.Fueller().Fuellen(e1, 0);
            var datei = new Schuldatei { Ansichtseinstellungen = e1.AnsichtAlsJson() };
            var e2 = new Benutzereinstellungen();
            var n = e2.AnsichtUebernehmen(Dokument.Klonen(datei).Ansichtseinstellungen);
            foreach (var feld in Benutzereinstellungen.AnsichtsFelder)
            {
                var p = typeof(Benutzereinstellungen).GetProperty(feld)!;
                Rundreise.Vergleichen(p.GetValue(e1), p.GetValue(e2), "Ansicht." + feld, abweichungen);
            }
            if (abweichungen.Count > 0) throw new InvalidOperationException("Einstellungen verlieren Werte beim Speichern/Laden:\n" + string.Join("\n", abweichungen.Take(40)));
            log.Add($"INFO  R3D Einstellungen: {Rundreise.Modelltypen(typeof(Benutzereinstellungen)).Count} Typen, {n} Ansichtsfelder über die Schuldatei übernommen");
        }, -1);
        Schritt("ZZ_Symbole_nur_FatCow", () =>
        {
            // nach allen Schritten: kein Fenster, Menü oder Dialog hat ein Symbol ohne FatCow-Zuordnung angefordert
            if (Symbole.Fehlend.Count > 0) throw new InvalidOperationException("Symbole ohne FatCow-Zuordnung angefordert: " + string.Join(", ", Symbole.Fehlend));
            log.Add("INFO  Symbole: alle angeforderten Symbole stammen aus dem FatCow-Satz");
        }, -1);
        File.WriteAllLines(logPfad, log.Append("ENDE"));
        Application.Exit();
    }

    /// <summary>Alle Tabellen in einem Steuerelement (auch verschachtelt).</summary>
    private static IEnumerable<DataGridView> AlleTabellen(Control c) =>
        c.Controls.Cast<Control>().SelectMany(k => k is DataGridView g ? new[] { g } : AlleTabellen(k));

    /// <summary>
    /// Tabelle mit Mausrad, Sprung und waagerecht rollen und das Bild auf dem Bildschirm jeweils mit dem vollständig neu gezeichneten vergleichen.
    /// Leer = gleich, sonst die erste Abweichung.
    /// </summary>
    private string BildlaufPruefen(DataGridView g)
    {
        Bitmap Bild()
        {
            var b = new Bitmap(g.ClientSize.Width, g.ClientSize.Height);
            using var gr = Graphics.FromImage(b);
            gr.CopyFromScreen(g.PointToScreen(Point.Empty), Point.Empty, b.Size);
            return b;
        }
        string Vergleich(string wann)
        {
            Warten(150);
            using var ist = Bild();
            g.Invalidate(true);
            Warten(150);
            using var soll = Bild();
            var zeilen = new List<int>();
            for (var y = 0; y < ist.Height; y++)
            {
                var n = 0;
                for (var x = 0; x < ist.Width; x += 3) if (ist.GetPixel(x, y) != soll.GetPixel(x, y)) n++;
                if (n > 4) zeilen.Add(y);
            }
            return zeilen.Count == 0 ? "" : $"{wann}: {zeilen.Count} Bildzeilen abweichend (y = {string.Join(",", zeilen.Take(8))})";
        }
        void Rad(int richtung) { SendMessage(g.Handle, 0x020A, (IntPtr)(richtung * 120 << 16), IntPtr.Zero); Warten(40); }
        g.Focus();
        // Maus ruht in der Tabelle wie beim Rollen mit dem Mausrad: auch die hervorgehobene Zelle muss danach stimmen
        Cursor.Position = g.PointToScreen(new Point(g.ClientSize.Width / 2, g.ClientSize.Height / 2));
        Warten(100);
        g.FirstDisplayedScrollingRowIndex = g.Rows.GetFirstRow(DataGridViewElementStates.Visible);
        Warten(150);
        for (var i = 0; i < 4; i++) Rad(-1);
        if (Vergleich("Mausrad abwärts") is { Length: > 0 } a) return a;
        for (var i = 0; i < 2; i++) Rad(1);
        if (Vergleich("Mausrad aufwärts") is { Length: > 0 } b) return b;
        var naechste = g.Rows.GetNextRow(g.FirstDisplayedScrollingRowIndex, DataGridViewElementStates.Visible);
        if (naechste >= 0) { g.FirstDisplayedScrollingRowIndex = naechste; if (Vergleich("Sprung") is { Length: > 0 } c) return c; }
        if (g.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) > g.ClientSize.Width + 40)
        {
            g.HorizontalScrollingOffset = 30;
            if (Vergleich("waagerecht") is { Length: > 0 } w) return w;
            g.HorizontalScrollingOffset = 0;
        }
        return "";
    }

    /// <summary>Geschützte Ereignismethode eines Steuerelements aufrufen (Selbsttest: Tippen, Tasten, Mausrad nachstellen).</summary>
    private static void Aufrufen(Control c, string methode, object argument)
    {
        for (var t = c.GetType(); t != null; t = t.BaseType)
        {
            var m = t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.Name == methode && x.GetParameters() is { Length: 1 } p && p[0].ParameterType.IsInstanceOfType(argument));
            if (m is null) continue;
            m.Invoke(c, new[] { argument });
            return;
        }
        throw new InvalidOperationException($"{methode} nicht gefunden");
    }

    /// <summary>
    /// R3-A: Bedienung einer Auswahlliste prüfen – Tippen springt zum Treffer, Enter übernimmt (wie ein Mausklick), Esc stellt den
    /// alten Wert her, ungültige Eingabe bleibt beim alten Wert (mit Hinweis), Tab übernimmt, das Mausrad blättert die zugeklappte Liste.
    /// </summary>
    private static string AuswahlVerhaltenPruefen(string ort, ComboBox cb, List<string> werte)
    {
        string Wert() => cb.SelectedIndex >= 0 ? cb.GetItemText(cb.SelectedItem) ?? "" : "";
        void Tippen(string text)
        {
            // wie echtes Tippen: erst ein Zeichen (öffnet die Liste), dann der Rest – ohne dass das Setzen des Texts vorab auswählt
            cb.Text = text[..1];
            Aufrufen(cb, "OnTextUpdate", EventArgs.Empty);
            cb.Text = text;
            Aufrufen(cb, "OnTextUpdate", EventArgs.Empty);
            Warten(40);
        }
        var bestaetigt = 0;
        void Zaehlen(object? s, EventArgs e) => bestaetigt++;
        cb.Focus();
        Warten(40);
        cb.SelectionChangeCommitted += Zaehlen;
        try
        {
            var kandidaten = werte.Where(w => w.Length > 0 && w != Wert()).Take(2).ToList();
            if (kandidaten.Count < 2) return $"{ort}: zu wenige Einträge";
            // 1) Tippen + Enter
            Tippen(kandidaten[0]);
            if (!cb.DroppedDown) throw new InvalidOperationException($"{ort}: Tippen öffnet die Liste nicht");
            Aufrufen(cb, "OnKeyDown", new KeyEventArgs(Keys.Enter));
            Warten(40);
            if (Wert() != kandidaten[0]) throw new InvalidOperationException($"{ort}: Enter übernimmt „{Wert()}“ statt „{kandidaten[0]}“");
            if (bestaetigt == 0) throw new InvalidOperationException($"{ort}: Enter meldet die Auswahl nicht wie ein Mausklick");
            if (cb.DroppedDown) throw new InvalidOperationException($"{ort}: Liste bleibt nach Enter offen");
            // 2) Esc stellt her
            var vorher = Wert();
            Tippen(kandidaten[1][..1]);
            Aufrufen(cb, "OnKeyDown", new KeyEventArgs(Keys.Escape));
            Warten(40);
            if (Wert() != vorher || cb.Text != vorher) throw new InvalidOperationException($"{ort}: Esc stellt „{vorher}“ nicht her („{cb.Text}“)");
            // 3) ungültige Eingabe
            Tippen("xq§");
            Aufrufen(cb, "OnKeyDown", new KeyEventArgs(Keys.Enter));
            Warten(40);
            if (Wert() != vorher || cb.Text != vorher) throw new InvalidOperationException($"{ort}: ungültige Eingabe übernommen („{cb.Text}“)");
            if (Steuerelemente.ListenSuche.LetzterHinweis?.Contains("xq§") != true) throw new InvalidOperationException($"{ort}: kein Hinweis auf ungültige Eingabe");
            // 4) Tab übernimmt
            Tippen(kandidaten[1]);
            Aufrufen(cb, "OnPreviewKeyDown", new PreviewKeyDownEventArgs(Keys.Tab));
            Warten(40);
            if (Wert() != kandidaten[1]) throw new InvalidOperationException($"{ort}: Tab übernimmt „{Wert()}“ statt „{kandidaten[1]}“");
            // 5) Mausrad über der zugeklappten Liste: eine Rastung nach unten = nächster Eintrag (wie ein Klick), nach oben zurück
            var indexVorRad = cb.SelectedIndex;
            var bestaetigtVorRad = bestaetigt;
            // am Listenende zuerst nach oben (dann zurück nach unten)
            var schritt = indexVorRad < cb.Items.Count - 1 ? 1 : -1;
            var rad = new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, -120 * schritt);
            Aufrufen(cb, "OnMouseWheel", rad);
            var erwartet = Math.Clamp(indexVorRad + schritt, 0, cb.Items.Count - 1);
            if (!rad.Handled || cb.SelectedIndex != erwartet) throw new InvalidOperationException($"{ort}: Mausrad blättert nicht ({indexVorRad} → {cb.SelectedIndex} statt {erwartet})");
            if (erwartet != indexVorRad && bestaetigt == bestaetigtVorRad) throw new InvalidOperationException($"{ort}: Mausrad meldet die Auswahl nicht wie ein Klick");
            if (cb.DroppedDown) throw new InvalidOperationException($"{ort}: Mausrad öffnet die Liste");
            Aufrufen(cb, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, 120 * schritt));
            if (cb.SelectedIndex != indexVorRad) throw new InvalidOperationException($"{ort}: Mausrad in Gegenrichtung führt nicht zurück ({cb.SelectedIndex} statt {indexVorRad})");
            // außerhalb der Liste (nur Fokus): die Liste bleibt, wie sie ist
            Aufrufen(cb, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, -40, -40, -120));
            if (cb.SelectedIndex != indexVorRad) throw new InvalidOperationException($"{ort}: Mausrad neben der Liste ändert den Wert");
            return $"{ort}: Tippen/Enter, Esc, ungültig, Tab und Mausrad wie überall";
        }
        finally
        {
            cb.SelectionChangeCommitted -= Zaehlen;
            if (cb.DroppedDown) cb.DroppedDown = false;
        }
    }

    /// <summary>Simuliert das Überfahren jeder sichtbaren Zelle einer nicht aktuellen Zeile und meldet Zellen, die dabei nicht hervorgehoben werden.</summary>
    internal static List<string> HoverPruefen(Control wurzel)
    {
        var res = new List<string>();
        var bewegen = typeof(Control).GetMethod("OnMouseMove", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var verlassen = typeof(Control).GetMethod("OnMouseLeave", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(k => Alle(k).Prepend(k));
        foreach (var g in Alle(wurzel).OfType<DataGridView>().Where(g => g.Visible && g.Width > 20 && g.Height > 20).ToList())
        {
            if (g.IsCurrentCellInEditMode) continue;
            var zeile = Math.Max(0, g.FirstDisplayedScrollingRowIndex);
            if (g.Rows.Count > 1 && g.CurrentCell?.RowIndex == zeile) zeile++;
            Bitmap Ausschnitt(Rectangle r)
            {
                using var b = new Bitmap(g.Width, g.Height);
                g.DrawToBitmap(b, new Rectangle(0, 0, g.Width, g.Height));
                return b.Clone(r, b.PixelFormat);
            }
            static bool Gleich(Bitmap a, Bitmap b)
            {
                for (var x = 0; x < a.Width; x++)
                    for (var y = 0; y < a.Height; y++)
                        if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
                return true;
            }
            if (g.Rows.Count == 0 || zeile >= g.Rows.Count) continue;
            foreach (var z in new[] { zeile })
                foreach (var c in g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible))
                {
                    var r = g.GetCellDisplayRectangle(c.Index, z, true);
                    if (r.Width < 6 || r.Height < 6) continue;
                    try
                    {
                        verlassen.Invoke(g, new object[] { EventArgs.Empty });
                        g.Update();
                        using var vorher = Ausschnitt(r);
                        bewegen.Invoke(g, new object[] { new MouseEventArgs(MouseButtons.None, 0, r.X + r.Width / 2, r.Y + r.Height / 2, 0) });
                        g.Update();
                        using var waehrend = Ausschnitt(r);
                        if (Gleich(vorher, waehrend)) res.Add($"{wurzel.GetType().Name}/{g.Name}/{c.Name}");
                    }
                    finally { verlassen.Invoke(g, new object[] { EventArgs.Empty }); }
                }
        }
        return res;
    }

    /// <summary>
    /// Prüft die Rasterlinien aller sichtbaren Tabellen (UP5, Raster-Bug „Mögliche Räume“): jede sichtbare Zelle muss unten und rechts
    /// eine Linie in der Rasterfarbe haben – eine stehen gelassene Kantenglättung eigener Zellzeichner zeichnet sie verschwommen.
    /// </summary>
    internal static List<string> RasterPruefen(Control wurzel)
    {
        var res = new List<string>();
        IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(k => Alle(k).Prepend(k));
        foreach (var g in Alle(wurzel).OfType<DataGridView>().Where(g => g.Visible && g.Width > 20 && g.Height > 20 && g.CellBorderStyle == DataGridViewCellBorderStyle.Single && g.Rows.Count > 0).ToList())
        {
            if (g.IsCurrentCellInEditMode) continue;
            using var b = new Bitmap(g.Width, g.Height);
            g.DrawToBitmap(b, new Rectangle(0, 0, g.Width, g.Height));
            var soll = g.GridColor.ToArgb();
            // sichtbare Höhe ohne waagerechten Rollbalken (teilweise verdeckte Zeilen nicht prüfen)
            var sichtbar = g.ClientSize.Height - (g.Controls.OfType<HScrollBar>().FirstOrDefault(x => x.Visible)?.Height ?? 0);
            var falsch = 0;
            var geprueft = 0;
            var beispiele = new List<string>();
            var ende = Math.Min(g.Rows.Count, Math.Max(0, g.FirstDisplayedScrollingRowIndex) + 12);
            for (var z = Math.Max(0, g.FirstDisplayedScrollingRowIndex); z < ende; z++)
                foreach (var c in g.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible))
                {
                    var r = g.GetCellDisplayRectangle(c.Index, z, false);
                    if (r.Width < 8 || r.Height < 8 || r.Bottom > sichtbar || r.Right > g.Width) continue;
                    geprueft++;
                    var px = b.GetPixel(r.X + r.Width / 2, r.Bottom - 1);
                    if (px.ToArgb() != soll && b.GetPixel(r.X + 2, r.Bottom - 1).ToArgb() != soll)
                    {
                        falsch++;
                        if (beispiele.Count < 4) beispiele.Add($"{c.Name}/{z}:{px.R},{px.G},{px.B}");
                    }
                }
            if (falsch > 0) res.Add($"{wurzel.GetType().Name}/{g.Name}: {falsch} von {geprueft} Zellen (Raster {g.GridColor.R},{g.GridColor.G},{g.GridColor.B}; {string.Join(" ", beispiele)})");
        }
        return res;
    }

    /// <summary>
    /// Alle Auswahllisten eines Fensters prüfen: einzelne Felder (Dialoge, Werkzeugleisten) werden geöffnet, Auswahlzellen jeder Tabelle
    /// bearbeitet; die geöffnete Liste muss so breit sein wie für Kurz- und Langname nötig und Langnamen anzeigen (eigene Darstellung).
    /// </summary>
    private static List<(string Ort, string? Problem)> DropdownsPruefen(Form f)
    {
        var erg = new List<(string, string?)>();
        string? Bewerten(ComboBox cb)
        {
            var noetig = Math.Min(Steuerelemente.ListenSuche.BenoetigteBreite(cb, langname: Steuerelemente.ListenSuche.Langname), 760);
            if (cb.DropDownWidth < noetig) return $"Liste {cb.DropDownWidth} px statt mind. {noetig} px";
            if (Steuerelemente.Auswahlbreite.MitLangnamen(cb) && cb.DrawMode == DrawMode.Normal) return "zeigt keine Langnamen";
            return null;
        }
        IEnumerable<Control> Alle(Control c) => c.Controls.Cast<Control>().SelectMany(k => new[] { k }.Concat(Alle(k)));
        foreach (var cb in Alle(f).OfType<ComboBox>().Where(c => c.Visible && c.Enabled && c.Items.Count > 0 && c.Parent is not DataGridView).ToList())
        {
            cb.Focus();
            Warten(30);
            cb.DroppedDown = true;
            Warten(60);
            var p = Bewerten(cb);
            cb.DroppedDown = false;
            erg.Add((cb.Name is { Length: > 0 } n ? n : "Feld " + cb.Text, p));
        }
        foreach (var g in Alle(f).OfType<DataGridView>().Where(x => x.Visible && !x.ReadOnly && x.RowCount > 0).ToList())
            foreach (var spalte in g.Columns.OfType<DataGridViewComboBoxColumn>().Where(c => c.Visible && !c.ReadOnly).ToList())
            {
                var zeile = g.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => !r.IsNewRow && r.Visible && !r.Cells[spalte.Index].ReadOnly && r.Cells[spalte.Index] is DataGridViewComboBoxCell);
                if (zeile is null) continue;
                try
                {
                    g.CurrentCell = zeile.Cells[spalte.Index];
                    g.BeginEdit(true);
                    Warten(80);
                    if (g.EditingControl is ComboBox cb && cb.Items.Count > 0)
                    {
                        cb.DroppedDown = true;
                        Warten(60);
                        erg.Add(($"{g.Name}.{spalte.HeaderText}", Bewerten(cb)));
                        cb.DroppedDown = false;
                    }
                }
                finally { g.CancelEdit(); g.EndEdit(); }
            }
        return erg;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int FensterExStilRoh(IntPtr hWnd, int index);
    private static int FensterExStil(IntPtr hWnd) => FensterExStilRoh(hWnd, -20);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool R3BPostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetScrollRange")]
    private static extern bool R3DRollbereich(IntPtr hwnd, int bar, out int min, out int max);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct KombiInfo
    {
        public int cbSize;
        public Rectangle rcItem, rcButton;
        public int stateButton;
        public IntPtr hwndCombo, hwndItem, hwndList;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetComboBoxInfo")]
    private static extern bool KombiInfoHolen(IntPtr hwnd, ref KombiInfo info);

    /// <summary>Zeichen wie getippt: über die Nachrichtenschleife (mit Vorverarbeitung) an das Eingabefeld bzw. die Liste.</summary>
    private static void KombiTippen(IntPtr hwnd, char zeichen)
    {
        R3BPostMessage(hwnd, 0x0102, (IntPtr)zeichen, (IntPtr)1);
        Warten(80);
    }

    /// <summary>Taste (Enter, Esc) wie gedrückt: Taste nieder und los über die Nachrichtenschleife.</summary>
    private static void KombiTaste(IntPtr hwnd, Keys taste)
    {
        R3BPostMessage(hwnd, 0x0100, (IntPtr)(int)taste, (IntPtr)1);
        R3BPostMessage(hwnd, 0x0101, (IntPtr)(int)taste, (IntPtr)unchecked((int)0xC0000001));
        Warten(150);
    }

    private static void Warten(int ms)
    {
        var ende = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < ende)
        {
            Application.DoEvents();
            Thread.Sleep(20);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessageInt(IntPtr hwnd, int msg, int w, int l);

    private static void Foto(string pfad)
    {
        var b = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1600, 900);
        using var bmp = new Bitmap(b.Width, b.Height);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
        bmp.Save(pfad, System.Drawing.Imaging.ImageFormat.Png);
    }
}
