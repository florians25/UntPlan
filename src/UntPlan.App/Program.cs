using System.Globalization;

namespace UntPlan.App;

internal static class Program
{
    /// <summary>Befehlszeile (z. B. MultiUser-Anmeldung "DB~Schule~2024-2025~1 /user=… /pw=…").</summary>
    public static string[] Argumente { get; private set; } = Array.Empty<string>();

    [STAThread]
    private static void Main(string[] args)
    {
        Argumente = args;
        var de = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentCulture = de;
        CultureInfo.DefaultThreadCurrentUICulture = de;
        Thread.CurrentThread.CurrentCulture = de;
        Thread.CurrentThread.CurrentUICulture = de;
        // alle Masken mit festen Maßen wie bei 100 %; Windows skaliert das ganze Fenster (Text per GDI-Skalierung scharf)
        Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled);
        Application.EnableVisualStyles();
        Steuerelemente.Auswahlbreite.Einschalten();
        Steuerelemente.Erscheinungsbild.Einschalten();
        Steuerelemente.Tabellenbedienung.Einschalten();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        // erwartete Fehler (Meldungstexte) wie bisher; echte Programmfehler zusätzlich mit Absturzbericht und Wiederherstellungskopie
        Application.ThreadException += (_, e) =>
        {
            if (e.Exception is InvalidOperationException or FormatException or InvalidDataException) Ui.Fehler(e.Exception);
            else Ui.Fehler(e.Exception + Absturzschutz.Fehler(e.Exception));
        };
        // Anzeigefehler eines Fensters nach einer Änderung: melden, die übrigen Fenster sind trotzdem auf dem neuen Stand
        if (!args.Any(a => a.StartsWith("--selbsttest=", StringComparison.OrdinalIgnoreCase)))
            Core.Dokument.AnzeigeFehler = ex => { if (ex is InvalidOperationException or FormatException or InvalidDataException) Ui.Fehler(ex); else Ui.Fehler(ex + Absturzschutz.Fehler(ex)); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Ui.Fehler(ex + Absturzschutz.Fehler(ex)); };
        var datei = args.FirstOrDefault(a => (a.EndsWith(Core.Dokument.Dateiendung, StringComparison.OrdinalIgnoreCase) || a.EndsWith(Core.Dokument.DateiendungAlt, StringComparison.OrdinalIgnoreCase)) && File.Exists(a));
        var test = args.FirstOrDefault(a => a.StartsWith("--selbsttest=", StringComparison.OrdinalIgnoreCase))?["--selbsttest=".Length..];
        if (test != null || args.Any(a => a.StartsWith("--druckprobe=", StringComparison.OrdinalIgnoreCase) || a.StartsWith("--leistung=", StringComparison.OrdinalIgnoreCase))) { AppZustand.Einstellungen.BegruessungZeigen = false; AppZustand.Einstellungen.LetzteDateiLaden = false; }
        var haupt = new HauptFenster(test is null ? datei : null);
        var probe = args.FirstOrDefault(a => a.StartsWith("--druckprobe=", StringComparison.OrdinalIgnoreCase))?["--druckprobe=".Length..];
        var leistung = args.FirstOrDefault(a => a.StartsWith("--leistung=", StringComparison.OrdinalIgnoreCase))?["--leistung=".Length..];
        if (leistung != null) haupt.Shown += (_, _) => haupt.BeginInvoke(() => haupt.Leistungslauf(Path.GetFullPath(leistung)));
        else if (probe != null) haupt.Shown += (_, _) => haupt.BeginInvoke(() => haupt.Druckprobe(Path.GetFullPath(probe)));
        else if (test != null) haupt.Shown += (_, _) => haupt.BeginInvoke(() => haupt.SelbstTest(Path.GetFullPath(test)));
        else haupt.Shown += (_, _) => haupt.Updates.Starten(TimeSpan.FromSeconds(4));
        Application.Run(haupt);
    }
}
