using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Anfragen der Lehrkräfte an die Vertretungsplanung (Exkursion, Fortbildung, Stundentausch, Raumanfrage …): realistische Mengen, nur echte Stunden in
/// der Betroffen-Liste, Vorlauf von Tagen bis Wochen, Regler 0 schaltet sie ab, Kammer und Praktikumsbesuche nur am Berufskolleg.
/// </summary>
public class AnfragenTests
{
    private static List<(Schulsimulation.Anliegen Anliegen, string Betreff, string Text)> Anliegen(Testserver s, long seed, DateTime von, DateTime bis, int intensitaet = 100)
    {
        var sim = s.Dienst<Schulsimulation>();
        var e = sim.Laden() with { Start = $"{von:yyyy-MM-dd HH:mm}", Seed = seed };
        e = e with { Intensitaet = e.I with { Anfragen = intensitaet } };
        return sim.Anliegenvorschau(s.Dienst<Paketdienst>().Aktuell!, e, von, bis);
    }

    private static readonly DateTime Von = new(2026, 9, 1, 7, 0, 0), Bis = new(2027, 6, 30, 23, 0, 0);

    [Fact]
    public async Task Demo_einige_Anfragen_je_Woche_mit_Vorlauf_und_echten_Stunden()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        var a = new long[] { 4711, 11 }.SelectMany(seed => Anliegen(s, seed, Von, Bis)).ToList();
        // etwa 36 Schulwochen je Durchlauf, kleines Kollegium: 1 bis 3 Anliegen je Woche
        var jeWoche = a.Count / 2.0 / 36;
        Assert.InRange(jeWoche, 0.8, 3.2);
        Assert.True(a.Select(x => x.Anliegen.Art.Id).Distinct().Count() >= 7, string.Join(",", a.Select(x => x.Anliegen.Art.Id).Distinct()));
        Assert.DoesNotContain(a, x => x.Anliegen.Art.NurBk);
        foreach (var (x, betreff, text) in a)
        {
            var vorlauf = x.Tage[0].DayNumber - DateOnly.FromDateTime(x.Zeit).DayNumber;
            Assert.True(vorlauf >= x.Art.VorlaufMin, $"{x.Art.Id}: {vorlauf} Tage");
            Assert.False(string.IsNullOrWhiteSpace(betreff));
            foreach (var b in x.Betroffen)
            {
                // nur Stunden, die die Lehrkraft an dem Tag tatsächlich hat
                var karten = plan.Karten(st, b.Tag, Elementtyp.Lehrer, x.Lehrer);
                Assert.Contains(karten, k => k.Von == b.Von && k.Lehrer.Any(l => l.K == x.Lehrer) && k.Klassen.Any(c => b.Klassen.Split('/').Contains(c.K)));
                Assert.Contains(x.Art.Id is "tausch" or "raum" or "aufsicht" ? b.Klassen.Split('/')[0] : b.Klassen, text);
            }
            if (x.Art.Id == "tausch")
            {
                Assert.NotEqual(x.Lehrer, x.Kollege);
                Assert.Contains(plan.Karten(st, x.Tage[0], Elementtyp.Lehrer, x.Kollege), k => k.Klassen.Any(c => c.K == x.Klasse));
                Assert.Contains($"({x.Kollege})", text);
            }
        }
    }

    [Fact]
    public async Task Regler_null_keine_Anfragen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.Empty(Anliegen(s, 4711, Von, Bis, 0));
        Assert.True(Anliegen(s, 4711, Von, Bis, 300).Count > Anliegen(s, 4711, Von, Bis).Count * 2);
    }

    [Fact]
    public async Task Berufskolleg_mit_Kammer_und_Praktikumsbesuchen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(KrankmeldungTexteTests.BerufskollegPaket())).IsSuccessStatusCode);
        var a = new long[] { 4711, 11, 12 }.SelectMany(seed => Anliegen(s, seed, Von, Bis)).ToList();
        Assert.Contains(a, x => x.Anliegen.Art.Id == "kammer");
        Assert.Contains(a, x => x.Anliegen.Art.Id == "praktikum");
        // Kammerprüfungen überwiegend im Frühjahr
        var kammer = a.Where(x => x.Anliegen.Art.Id == "kammer").ToList();
        Assert.True(kammer.Count(x => x.Anliegen.Tage[0].Month is >= 2 and <= 6) >= kammer.Count / 2, $"{kammer.Count}");
    }

    [Fact]
    public async Task Grosse_Schule_mehr_Anfragen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var a = Anliegen(s, 4711, new DateTime(2026, 9, 14, 7, 0, 0), new DateTime(2026, 10, 9, 23, 0, 0));
        // 4 Schulwochen, rund 130 Lehrkräfte: etwa 5 bis 6 je Woche
        Assert.InRange(a.Count / 4.0, 3, 9);
    }
}
