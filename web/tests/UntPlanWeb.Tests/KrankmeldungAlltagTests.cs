using System.Text.RegularExpressions;
using UntPlanWeb.Dienste;
using Xunit;
using Xunit.Abstractions;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen wie im Schulalltag aus Sicht der Vertretungsplanung: meist genau eine kurze Meldung je Ausfall, keine Nachrichten nur über die
/// Bescheinigung, eine Rückmeldung zur Rückkehr nur selten (früher zurück als angekündigt bzw. nach einer Meldung ohne Ende), keine gleichlautenden
/// Texte verschiedener Lehrkräfte innerhalb einer Woche. Gibt die Kennzahlen eines vierwöchigen Laufs mit festem Startwert aus.
/// </summary>
public class KrankmeldungAlltagTests(ITestOutputHelper aus)
{
    private static readonly DateTime Von = new(2026, 9, 1, 7, 0, 0), Bis = new(2027, 6, 30, 23, 0, 0);

    private static string Art(string schluessel) => schluessel.Split('|')[3];

    private static readonly Regex NurBescheinigung = new(@"\bAU\b|Bescheinigung (kommt|liegt|habe)|liegt (jetzt )?im Sekretariat|per Post|eingescannt");

    [Fact]
    public async Task Eine_kurze_Meldung_je_Ausfall_ohne_Bescheinigungsnachricht_und_selten_Gesundmeldung()
    {
        await using var s = await Testserver.StartenAsync();
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        int ausfaelle = 0, meldungen = 0, gesund = 0;
        var laengen = new List<int>();
        foreach (var seed in new long[] { 4711, 11 })
        {
            var e = sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" };
            var w = sim.Welt(st, e, Von, Bis);
            var m = sim.KrankmeldungenJeAusfall(st, e, Von, Bis).Where(x => x.Ausfall.Bis <= new DateOnly(2027, 6, 20)).ToList();
            // keine Meldung nur über die Bescheinigung bzw. einen Zwischenstand
            Assert.DoesNotContain(m, x => Art(x.Schluessel) is not ("start" or "verl" or "fort" or "gesund"));
            Assert.DoesNotContain(m, x => NurBescheinigung.IsMatch(x.Text) || NurBescheinigung.IsMatch(x.Betreff));
            var je = m.GroupBy(x => x.Ausfall).ToList();
            ausfaelle += je.Count;
            meldungen += m.Count;
            laengen.AddRange(m.Select(x => x.Text.Length));
            foreach (var g in je)
            {
                var ank = Schulsimulation.Ankuendigung(w, g.Key);
                var hatGesund = g.Any(x => Art(x.Schluessel) == "gesund");
                if (hatGesund) gesund++;
                // Gesundmeldung nur bei früherer Rückkehr (dann immer) bzw. nach einer Meldung ohne Ende; nie bei Rückkehr wie angekündigt
                Assert.True(!hatGesund || ank is "frueh" or "offen", $"{g.Key.Lehrer} {g.Key.Von} {ank}");
                if (ank == "frueh" && g.Any(x => Art(x.Schluessel) == "start")) Assert.True(hatGesund, $"{g.Key.Lehrer} {g.Key.Von}");
                // höchstens eine Meldung je Tag und Ausfall
                Assert.All(g.GroupBy(x => x.Zeit.Date), t => Assert.Single(t));
            }
            // keine gleichlautenden Texte verschiedener Lehrkräfte innerhalb einer Woche
            var sortiert = m.OrderBy(x => x.Zeit).ToList();
            for (var i = 0; i < sortiert.Count; i++)
                for (var j = i + 1; j < sortiert.Count && sortiert[j].Zeit <= sortiert[i].Zeit.AddDays(7); j++)
                    Assert.False(sortiert[i].Ausfall.Lehrer != sortiert[j].Ausfall.Lehrer && sortiert[i].Text == sortiert[j].Text, sortiert[i].Text);
        }
        aus.WriteLine($"Schuljahr, zwei Startwerte: {ausfaelle} Ausfälle, {meldungen / (double)ausfaelle:F2} Meldungen je Ausfall, Gesundmeldung bei {100.0 * gesund / ausfaelle:F1} %");
        // rund ein neuer Ausfall je Schultag (unabhängig von der Größe des Kollegiums), zwei Schuljahre
        Assert.True(ausfaelle > 300, $"{ausfaelle}");
        // im Mittel kaum mehr als eine Meldung je Ausfall, Gesundmeldungen bei weniger als jedem zehnten (aber es gibt sie)
        Assert.True(meldungen / (double)ausfaelle <= 1.15, $"{meldungen / (double)ausfaelle:F2} Meldungen je Ausfall");
        Assert.InRange(gesund / (double)ausfaelle, 0.005, 0.1);
        // kurz: Median der ganzen Mitteilung (mit Anrede, Gruß und Signatur) unter 230 Zeichen
        laengen.Sort();
        Assert.True(laengen[laengen.Count / 2] < 230, $"Median {laengen[laengen.Count / 2]}");
    }

    [Fact]
    public async Task Kennzahlen_vier_Wochen()
    {
        await using var s = await Testserver.StartenAsync();
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var von = new DateTime(2026, 11, 2, 0, 0, 0);
        var bis = new DateTime(2026, 11, 29, 23, 59, 0);
        var m = sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Seed = 4711, Start = "2026-10-01 07:00" }, von, bis);
        var ausfaelle = m.Select(x => x.Ausfall).Distinct().Count();
        var laengen = m.Select(x => x.Text.Length).Order().ToList();
        aus.WriteLine($"{st.Lehrer.Count} Lehrkräfte, {m.Count} Meldungen zu {ausfaelle} Ausfällen in vier Wochen");
        aus.WriteLine($"Meldungen je Schultag {m.Count / 20.0:F2}, je Ausfall {m.Count / (double)ausfaelle:F2}, Median Textlänge {laengen[laengen.Count / 2]}");
        foreach (var g in m.GroupBy(x => Art(x.Schluessel)).OrderByDescending(g => g.Count())) aus.WriteLine($"  {g.Key}: {g.Count()} ({100.0 * g.Count() / m.Count:F1} %)");
        foreach (var x in m.OrderBy(x => x.Zeit).Take(25)) aus.WriteLine($"---- {x.Zeit:ddd dd.MM. HH:mm} {x.Ausfall.Lehrer} [{Art(x.Schluessel)}] {x.Betreff}\n{x.Text}");
        Assert.True(m.Count / 20.0 <= 6, $"{m.Count} Meldungen");
        Assert.True(m.Count / (double)ausfaelle <= 1.2);
    }
}
