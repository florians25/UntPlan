namespace UntPlan.App.Steuerelemente;

/// <summary>
/// Gemeinsame Regeln aller Aufklapplisten der Desktop-Anwendung. Jede Liste des Programms folgt genau diesen Regeln, egal ob sie ein
/// Formularfeld, ein Kopfbereich, eine Werkzeugleiste, ein Dialog, eine Tabellenzelle oder die Mehrfachauswahl unter einer Zelle ist:
/// <list type="bullet">
/// <item>Tippen öffnet die Liste und markiert sofort den besten Treffer (<see cref="Treffer"/>), Enter und Tab übernehmen ihn wie
/// ein Mausklick, Esc stellt den bisherigen Wert her; ungültige Eingaben bleiben beim alten Wert (mit kurzem Hinweis)</item>
/// <item>Alt+↓ bzw. F4 öffnet, Alt+↑ übernimmt und schließt, ↑/↓ blättern, Bild auf/ab springen seitenweise</item>
/// <item>das Mausrad über der zugeklappten Liste blättert genau einen Eintrag je Rastung (<see cref="Rad"/>), in der offenen Liste
/// rollt es die Liste; steht der Mauszeiger nicht über der Liste, rollt die Umgebung</item>
/// <item>Kurzname und Langname in zwei Spalten, nie fett, höchstens <see cref="SichtbareEintraege"/> Einträge, öffnet nach unten,
/// abgeschnittene Einträge vollständig im Tooltip</item>
/// <item>Markierung in einer gemeinsamen Farbe (<see cref="AuswahlHintergrund"/>), in inaktiven Fenstern ohne blaue Markierung</item>
/// </list>
/// Umgesetzt wird das für Windows-Auswahlfelder in <see cref="ListenSuche"/> (programmweit über <see cref="Auswahlbreite"/>
/// angemeldet, auch für Tabellenzellen über <see cref="SuchKombi"/>) und für die Listen unter Tabellenzellen in
/// <see cref="MehrfachAuswahl"/>; beide verwenden die Funktionen dieser Klasse.
/// </summary>
public static class Aufklappliste
{
    /// <summary>Zahl der Einträge, die eine geöffnete Liste höchstens zeigt (überall gleich, danach Rollbalken).</summary>
    public const int SichtbareEintraege = 20;

    /// <summary>Pause, nach der eine Tippsuche wieder von vorn beginnt (wie die Schnellsuche von Windows).</summary>
    public static readonly TimeSpan TippPause = TimeSpan.FromSeconds(1.2);

    /// <summary>
    /// Index des besten Treffers für den getippten Text: exakter Kurzname, Kurzname beginnt, Langname beginnt, ein Wort des
    /// Langnamens beginnt, Kurzname enthält, Langname enthält; -1 ohne Treffer. Groß- und Kleinschreibung zählen nicht, Umlaute
    /// dürfen ohne Punkte bzw. umschrieben getippt werden („muller“ und „mueller“ finden „Müller“).
    /// </summary>
    public static int Treffer(IReadOnlyList<string> kurz, IReadOnlyList<string> lang, string text)
    {
        text = text.Trim();
        if (text.Length == 0) return -1;
        string L(int i) => i < lang.Count ? lang[i] ?? "" : "";
        int Suche(Func<int, bool> passt) { for (var i = 0; i < kurz.Count; i++) if (passt(i)) return i; return -1; }
        var r = Suche(i => Gleich(kurz[i], text));
        if (r < 0) r = Suche(i => Beginnt(kurz[i], text));
        if (r < 0) r = Suche(i => Beginnt(L(i), text));
        if (r < 0) r = Suche(i => L(i).Split(' ', ',', '-').Any(w => Beginnt(w, text)));
        if (r < 0) r = Suche(i => Stelle(kurz[i], text).Laenge > 0);
        if (r < 0) r = Suche(i => Stelle(L(i), text).Laenge > 0);
        return r;
    }

    private static readonly System.Globalization.CompareInfo Vergleich = System.Globalization.CultureInfo.GetCultureInfo("de-DE").CompareInfo;
    private const System.Globalization.CompareOptions Locker = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace
                                                               | System.Globalization.CompareOptions.IgnoreKanaType | System.Globalization.CompareOptions.IgnoreWidth;

    /// <summary>Getippte Umschreibung „ae/oe/ue/ss“ als Umlaut bzw. ß lesen (nur für den Vergleich).</summary>
    private static string Umlaute(string text) =>
        text.Replace("ae", "ä", StringComparison.OrdinalIgnoreCase).Replace("oe", "ö", StringComparison.OrdinalIgnoreCase)
            .Replace("ue", "ü", StringComparison.OrdinalIgnoreCase).Replace("ss", "ß", StringComparison.OrdinalIgnoreCase);

    private static bool Gleich(string eintrag, string text) =>
        Vergleich.Compare(eintrag, text, Locker) == 0 || Vergleich.Compare(eintrag, Umlaute(text), Locker) == 0;

    private static bool Beginnt(string eintrag, string text) =>
        Vergleich.IsPrefix(eintrag, text, Locker) || (Umlaute(text) is var u && u != text && Vergleich.IsPrefix(eintrag, u, Locker));

    /// <summary>
    /// Fundstelle des getippten Texts im Eintrag (Anfang und Länge, Länge 0 ohne Treffer), mitten im Wort, ohne Rücksicht auf Groß- und
    /// Kleinschreibung und Umlaute – für die Suche und das Hervorheben des Treffers in der Liste.
    /// </summary>
    public static (int Anfang, int Laenge) Stelle(string eintrag, string text)
    {
        text = text.Trim();
        if (text.Length == 0 || string.IsNullOrEmpty(eintrag)) return (0, 0);
        foreach (var t in Umlaute(text) is var u && u != text ? new[] { text, u } : new[] { text })
        {
            var i = Vergleich.IndexOf(eintrag, t, Locker, out var laenge);
            if (i >= 0 && laenge > 0) return (i, laenge);
        }
        return (0, 0);
    }

    /// <summary>Nächster Index beim Blättern (Mausrad, Pfeiltasten): ohne Auswahl beginnt es am Anfang bzw. Ende, an den Enden bleibt es stehen.</summary>
    public static int Blaettern(int index, int anzahl, int richtung)
    {
        if (anzahl <= 0) return -1;
        if (index < 0) return richtung > 0 ? 0 : anzahl - 1;
        return Math.Clamp(index + richtung, 0, anzahl - 1);
    }

    /// <summary>Mausrad einer Liste: sammelt feine Räder bis zu einer vollen Rastung (120) und liefert die Schritte (+1 = nächster Eintrag).</summary>
    public sealed class Rad
    {
        private int _rest;

        public IEnumerable<int> Schritte(int delta)
        {
            _rest += delta;
            while (Math.Abs(_rest) >= 120)
            {
                var r = _rest > 0 ? -1 : 1;
                _rest += r * 120;
                yield return r;
            }
        }
    }

    /// <summary>Liegt der Punkt (Steuerelementkoordinaten) über der Liste? Nur dann blättert das Rad, sonst rollt die Umgebung.</summary>
    public static bool UeberDerListe(Control c, Point p) => p.X >= 0 && p.Y >= 0 && p.X < c.Width && p.Y < c.Height;

    /// <summary>Markierter Eintrag: im Vertretungsmodus in der hellen Auswahlfarbe des Vorbilds, sonst in der Systemfarbe.</summary>
    public static Color AuswahlHintergrund => Ui.Vertretungsmodus ? Ui.AuswahlVertretung : SystemColors.Highlight;

    /// <summary>Textfarbe des markierten Eintrags (passend zu <see cref="AuswahlHintergrund"/>).</summary>
    public static Color AuswahlText => Ui.Vertretungsmodus ? Color.Black : SystemColors.HighlightText;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    /// <summary>Eintrag mit dem Tastaturfokus einer Liste (in der Mehrfachauswahl nicht unbedingt gewählt), -1 ohne.</summary>
    public static int AktuellerIndex(ListBox liste)
    {
        if (!liste.IsHandleCreated) return liste.SelectedIndex;
        try { return (int)SendMessage(liste.Handle, 0x019F /* LB_GETCARETINDEX */, IntPtr.Zero, IntPtr.Zero); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return liste.SelectedIndex; }
    }

    private static readonly System.Reflection.MethodInfo? TasteAusloesen =
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>Taste aus einem vorgeschalteten Feld (Suchfeld) an die Liste weitergeben.</summary>
    public static void Taste(ListBox liste, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            if (liste.Items.Count == 0) return;
            var i = Blaettern(AktuellerIndex(liste), liste.Items.Count, e.KeyCode == Keys.Down ? 1 : -1);
            // Einfachauswahl: der Eintrag wird gewählt; Mehrfachauswahl: nur der Tastaturfokus wandert (die Auswahl bleibt)
            if (liste.SelectionMode == SelectionMode.One) liste.SelectedIndex = i;
            else if (liste.IsHandleCreated)
            {
                SendMessage(liste.Handle, 0x019E /* LB_SETCARETINDEX */, i, IntPtr.Zero);
                if (i < liste.TopIndex || i >= liste.TopIndex + Math.Max(1, liste.ClientSize.Height / Math.Max(1, liste.ItemHeight))) liste.TopIndex = Math.Max(0, i - 3);
            }
            return;
        }
        TasteAusloesen?.Invoke(liste, new object[] { new KeyEventArgs(e.KeyData) });
    }

    /// <summary>Hinterlegung der Fundstelle beim Tippen (helles Gelb, auf der Markierung etwas kräftiger).</summary>
    public static readonly Color TrefferFarbe = Color.FromArgb(255, 228, 120);

    /// <summary>
    /// Fundstelle des getippten Texts im Eintrag hinterlegen (vor dem Zeichnen des Texts, linksbündig ab <paramref name="r"/>.X): so
    /// sieht man beim Tippen sofort, warum ein Eintrag passt, auch mitten im Wort.
    /// </summary>
    public static void TrefferHinterlegen(Graphics g, string eintrag, string such, Font schrift, Rectangle r, bool markiert)
    {
        if (string.IsNullOrWhiteSpace(such) || string.IsNullOrEmpty(eintrag)) return;
        var (anfang, laenge) = Stelle(eintrag, such);
        if (laenge <= 0) return;
        const TextFormatFlags ff = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var x0 = anfang == 0 ? 0 : TextRenderer.MeasureText(g, eintrag[..anfang], schrift, new Size(int.MaxValue, r.Height), ff).Width;
        var w = TextRenderer.MeasureText(g, eintrag.Substring(anfang, laenge), schrift, new Size(int.MaxValue, r.Height), ff).Width;
        var flaeche = Rectangle.Intersect(new Rectangle(r.X + x0, r.Y + 2, w + 1, r.Height - 4), r);
        if (flaeche.Width <= 0) return;
        // auf der Markierung kräftiger, damit die Fundstelle auch dort deutlich zu sehen ist
        using var b = new SolidBrush(markiert ? Color.FromArgb(255, 214, 90) : TrefferFarbe);
        g.FillRectangle(b, flaeche);
    }

    /// <summary>Text für den Tooltip eines abgeschnittenen Eintrags (leer, wenn alles sichtbar ist).</summary>
    public static string Tooltip(string kurz, string lang, Font schrift, int platzLang) =>
        lang.Length > 0 && TextRenderer.MeasureText(lang, schrift).Width > platzLang ? $"{kurz}  {lang}" : "";
}
