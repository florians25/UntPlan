namespace UntPlanWeb.Tests;

/// <summary>
/// Stundenplan am Wochenende: samstags und sonntags öffnet der Plan bereits die folgende Woche als aktuelle Woche, und der Knopf
/// „Heute“ führt ebenfalls dorthin (ui.js planHeuteIso, verwendet in plan.js).
/// </summary>
public class PlanWochenendeTests
{
    [Fact]
    public void Plan_nutzt_den_Wochenendbezugstag()
    {
        var plan = Datei("js", "ansichten", "plan.js");
        Assert.Contains("planHeuteIso", plan);
        Assert.DoesNotContain("heuteIso()", plan);
        Assert.Contains("export function planHeuteIso", Datei("js", "ui.js"));
    }

    [Fact]
    public void Samstag_und_Sonntag_ergeben_den_folgenden_Montag()
    {
        var node = Node();
        if (node is null) return;
        var pfad = new Uri(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ui.js")).AbsoluteUri;
        var skript = Path.Combine(Path.GetTempPath(), "untplan-wochenende-" + Guid.NewGuid().ToString("N") + ".mjs");
        File.WriteAllText(skript, """
            const stub = () => new Proxy(function () {}, { get: (t, p) => p === Symbol.toPrimitive ? () => '' : p === 'then' ? undefined : stub(), apply: () => stub(), construct: () => stub() });
            globalThis.document = stub(); globalThis.window = globalThis; globalThis.matchMedia = () => stub();
            globalThis.localStorage = { getItem() { return null; }, setItem() {}, removeItem() {} };
            const ui = await import(process.argv[2]);
            let fehler = 0;
            const faelle = [['2026-12-04', '2026-12-04'], ['2026-12-05', '2026-12-07'], ['2026-12-06', '2026-12-07'], ['2026-12-07', '2026-12-07'],
              ['2026-12-09', '2026-12-09'], ['2027-01-02', '2027-01-04'], ['2027-01-03', '2027-01-04']];
            for (const [tag, soll] of faelle) {
              const [j, m, t] = tag.split('-').map(Number);
              for (const stunde of [0, 12, 23]) {
                const ist = ui.planHeuteIso(new Date(j, m - 1, t, stunde, 30));
                if (ist !== soll) { console.error(`${tag} ${stunde} Uhr: ${ist} statt ${soll}`); fehler++; }
              }
            }
            console.log(fehler ? 'fehler' : 'ok');
            process.exit(fehler ? 1 : 0);
            """);
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node, $"\"{skript}\" \"{pfad}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
            var aus = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(20000);
            Assert.True(p.ExitCode == 0, aus);
        }
        finally { File.Delete(skript); }
    }

    private static string? Node()
    {
        foreach (var kandidat in new[] { "node", "/opt/node22/bin/node", "/usr/bin/node", "/usr/local/bin/node" })
        {
            try
            {
                using var v = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(kandidat, "--version") { RedirectStandardOutput = true, UseShellExecute = false });
                v!.WaitForExit(5000);
                if (v.ExitCode == 0) return kandidat;
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return null;
    }

    private static string Wurzel()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "UntPlanWeb", "UntPlanWeb.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Datei(params string[] teile) =>
        File.ReadAllText(Path.Combine(new[] { Wurzel(), "src", "UntPlanWeb", "wwwroot" }.Concat(teile).ToArray()));
}
