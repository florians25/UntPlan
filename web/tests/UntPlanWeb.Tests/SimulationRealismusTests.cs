using System.Text.Json.Nodes;
using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Realismus der Simulation über mehrere Wochen (Berufskolleg mit Ferien und Prüfungen): keine abgeschnittenen Lehrstoffe, keine Krankheiten über die
/// Ferien, kein Rückfall nach den Ferien, Vermerke passend zu Fach und Bildungsgang, Entschuldigungen Volljähriger ohne Eltern, Prüfungen nach dem
/// Start verteilt eingetragen, keine zwei Anliegen einer Lehrkraft für denselben Tag, „komme später“ nur bei frühem Unterricht.
/// </summary>
public class SimulationRealismusTests
{
    private static async Task<Testserver> BerufskollegAsync()
    {
        var s = await Testserver.StartenAsync();
        var text = Testserver.Beispielpaket().ToJsonString();
        foreach (var (alt, neu) in new[] { ("7a", "ITA25"), ("7b", "ELG24"), ("6a", "FOS12A"), ("6b", "BFS1"), ("5b", "FSP2") })
            text = text.Replace($"\"{alt}\"", $"\"{neu}\"");
        var paket = JsonNode.Parse(text)!.AsObject();
        foreach (var k in paket["elemente"]!["klassen"]!.AsArray()) if (k!["kurz"]!.GetValue<string>() is "ITA25" or "ELG24" or "FOS12A" or "BFS1" or "FSP2") k["jahrgang"] = "";
        paket["revision"] = 2;
        Assert.True((await s.PaketSendenAsync(paket)).IsSuccessStatusCode);
        return s;
    }

    [Fact]
    public async Task Acht_Wochen_Berufskolleg_mit_Ferien()
    {
        var s = await BerufskollegAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var start = new DateTime(2026, 9, 21, 6, 0, 0);
        uhr.Fest = start;
        sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true });
        for (var t = start; t < new DateTime(2026, 11, 13, 22, 0, 0); t = t.AddMinutes(97)) { uhr.Fest = t; sim.Lauf(); }
        var db = s.Dienst<Db>();
        // Lehrstoff nie abgeschnitten
        var themen = db.Liste("SELECT thema FROM klassenbuch WHERE thema <> ''", r => r.Text("thema"));
        Assert.True(themen.Count > 300);
        Assert.DoesNotContain(themen, t => t.Contains(": ,") || t.TrimEnd().EndsWith(':') || t.TrimEnd().EndsWith(','));
        // erste Stunde nach den Ferien nicht überall „Wiederholung nach den Ferien“
        var nachFerien = db.Liste("SELECT thema FROM klassenbuch WHERE datum BETWEEN '2026-11-02' AND '2026-11-04' AND thema <> ''", r => r.Text("thema"));
        Assert.True(nachFerien.Count(t => t.Contains("Wiederholung nach den Ferien")) < nachFerien.Count * 0.4, $"{nachFerien.Count(t => t.Contains("Wiederholung nach den Ferien"))} von {nachFerien.Count}");
        // Vermerke passend zu Fach und Bildungsgang
        var vermerke = db.Liste("SELECT v.klasse, v.art, v.text, v.datum, v.lehrer FROM vermerke v", r => (K: r.Text("klasse"), A: r.Text("art"), T: r.Text("text"), D: r.Text("datum"), L: r.Text("lehrer")));
        Assert.DoesNotContain(vermerke, v => v.A == "Hausaufgabe fehlt" && v.K is "ITA25" or "ELG24");
        Assert.DoesNotContain(vermerke, v => v.T.StartsWith("Telefonat mit den Eltern") && v.K is "ITA25" or "ELG24" or "FSP2");
        foreach (var v in vermerke.Where(v => v.T == "Sportzeug vergessen."))
            Assert.Contains("SP", db.Liste("SELECT fach FROM klassenbuch WHERE datum = @d AND lehrer = @l", r => r.Text("fach"), Db.P("@d", v.D), Db.P("@l", v.L)));
        // Prüfungen, die vor dem Start hätten eingetragen werden müssen: verteilt auf die ersten Tage, nachmittags bzw. abends
        var klausuren = db.Liste("SELECT erstellt FROM rueckmeldungen WHERE typ = 'klausur'", r => DateTime.Parse(r.Text("erstellt")));
        var amStart = klausuren.Where(k => k < start.AddDays(5)).ToList();
        Assert.NotEmpty(amStart);
        Assert.True(amStart.Select(k => k.Date).Distinct().Count() >= 2, string.Join(", ", amStart));
        Assert.DoesNotContain(amStart, k => k.Hour < 12);
        // Entschuldigungen Volljähriger bzw. Auszubildender ohne Eltern
        var ent = db.Liste("SELECT e.text, f.klasse FROM fehlzeit_entschuldigungen e JOIN fehlzeiten f ON f.schueler_id = e.schueler_id AND f.datum = e.datum AND f.stunde = e.stunde",
            r => (T: r.Text("text"), K: r.Text("klasse")));
        Assert.DoesNotContain(ent, e => e.K is "ITA25" or "ELG24" && (e.T.Contains("Eltern") || e.T.Contains("Mutter") || e.T.Contains("Vater")));
    }

    [Fact]
    public async Task Ausfaelle_nicht_ueber_Ferien_und_kein_Rueckfall_nach_den_Ferien()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var sim = s.Dienst<Schulsimulation>();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        foreach (var seed in new long[] { 4711, 11, 12 })
        {
            var w = sim.Welt(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" }, new DateTime(2026, 9, 1), new DateTime(2027, 6, 30));
            static bool UeberFerien(IReadOnlyList<DateOnly> t) => t.Zip(t.Skip(1)).Any(x => x.Second.DayNumber - x.First.DayNumber > 4);
            Assert.DoesNotContain(w.Ausfaelle, a => !a.Eingetragen && !Schulsimulation.Langzeitart(a.Art) && UeberFerien(a.Tage));
            Assert.DoesNotContain(w.Schuelerausfaelle, a => a.Art == "krank" && UeberFerien(a.Tage));
            // Bezug (Rückfall, Kontrolltermin, erneut) nur kurz nach dem letzten Ausfall, nicht über die Ferien hinweg
            foreach (var g in w.Ausfaelle.Where(a => !a.Eingetragen).GroupBy(a => a.Lehrer))
            {
                var l = g.OrderBy(a => a.Von).ToList();
                for (var i = 1; i < l.Count; i++)
                    if (l[i].Bezug.Length > 0)
                        Assert.True(l[i].Von.DayNumber - l[i - 1].Bis.DayNumber <= (l[i - 1].Tage.Count >= 6 ? 21 : 8), $"{g.Key} {l[i - 1].Bis} -> {l[i].Von} {l[i].Bezug}");
            }
            // „komme später“ nur bis zur 3. Stunde
            Assert.DoesNotContain(w.Ausfaelle, a => a.Art.Modus == "spaeter" && a.StundeBis > 3);
            // Anliegen: höchstens eines je Lehrkraft und Tag
            var an = sim.Anliegenvorschau(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" }, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0));
            Assert.DoesNotContain(an.GroupBy(x => x.Anliegen.Lehrer), g => g.SelectMany(x => x.Anliegen.Tage).GroupBy(t => t).Any(t => t.Count() > 1));
        }
        // Operation bzw. Reha: nie „krank (Reha)“ bzw. „kurz und schmerzlos“
        var m = sim.Krankmeldungsvorschau(st, sim.Laden() with { Seed = 4711, Start = "2026-09-01 07:00" }, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0));
        Assert.DoesNotContain(m, x => x.Text.Contains("krank (Reha") || x.Text.Contains("krank (Rehabilitation") || x.Text.Contains("krank (OP") || x.Text.Contains("operiert und falle danach"));
    }
}
