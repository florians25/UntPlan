using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen der Lehrkräfte über ein Halbjahr: regelmäßig, aber natürlich schwankend. Neue Ausfälle je Schultag skalieren mit dem Kollegium,
/// kaum Tage ohne neue Meldung, keine langen Pausen, keine extremen Ausreißer; Montag und Winter mehr als Freitag und Spätsommer.
/// </summary>
public class KrankmeldungsverteilungTests
{
    private static (List<int> Neu, List<DateOnly> Tage, List<(string Lehrer, DateTime Zeit, string Betreff, string Text, bool Erste)> Meldungen, Schulsimulation.Weltstand W)
        Halbjahr(Schulsimulation sim, Stand st, long seed, Simulationsintensitaet? i = null)
    {
        var e = sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed, Intensitaet = i };
        var von = new DateTime(2026, 9, 1, 7, 0, 0);
        var bis = new DateTime(2027, 1, 31, 23, 0, 0);
        var w = sim.Welt(st, e, von, bis);
        var tage = w.Tagesliste.Where(d => d > new DateOnly(2026, 9, 1) && d <= new DateOnly(2027, 1, 31)).ToList();
        return (tage.Select(d => w.Ausfaelle.Count(a => a.Von == d && !a.Eingetragen)).ToList(), tage, sim.Krankmeldungsvorschau(st, e, von, bis), w);
    }

    private static int LaengsteNull(IEnumerable<int> n) { int m = 0, a = 0; foreach (var x in n) { a = x == 0 ? a + 1 : 0; m = Math.Max(m, a); } return m; }

    [Fact]
    public async Task Demo_gleichmaessig_mit_natuerlicher_Schwankung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        foreach (var seed in new long[] { 4711, 11, 12 })
        {
            var (neu, tage, meldungen, w) = Halbjahr(sim, st, seed);
            Assert.InRange(neu.Average(), 1.2, 2.2);
            Assert.True(neu.Count(x => x == 0) <= neu.Count * 0.08, $"{neu.Count(x => x == 0)} Tage ohne neue Meldung");
            Assert.True(LaengsteNull(neu) <= 1);
            Assert.True(neu.Max() <= 4);
            Assert.True(neu.Distinct().Count() >= 3, "natürliche Schwankung");
            // Eingang je Schultag (erste Meldungen nach Uhrzeit; Folgemeldungen zählen nicht): selten ein Tag ganz ohne Eingang
            var schultage = tage.Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
            var eingang = schultage.Select(d => meldungen.Count(m => m.Erste && DateOnly.FromDateTime(m.Zeit) == d)).ToList();
            Assert.True(eingang.Count(x => x == 0) <= schultage.Count * 0.3, $"{eingang.Count(x => x == 0)} Schultage ohne Eingang");
            // längstens vier Schultage am Stück ohne Eingang (Termine kommen Tage vorher, Meldungen meist am Vortag)
            Assert.True(LaengsteNull(eingang) <= 4, $"seed {seed}: {LaengsteNull(eingang)}");
            // Wochenende bleibt möglich
            Assert.Contains(meldungen, m => m.Erste && m.Zeit.DayOfWeek == DayOfWeek.Sunday);
        }
    }

    [Fact]
    public async Task Grosse_Schule_mehr_Meldungen_Wochentag_und_Jahreszeit()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var (neu, tage, _, _) = Halbjahr(sim, st, 4711);
        Assert.InRange(neu.Average(), 3.0, 5.5);
        Assert.True(neu.Count(x => x == 0) <= 2);
        Assert.True(neu.Max() <= 9);
        double Mittel(Func<DateOnly, bool> f) => tage.Select((d, i) => (d, n: neu[i])).Where(x => f(x.d)).Average(x => x.n);
        Assert.True(Mittel(d => d.DayOfWeek == DayOfWeek.Monday) > Mittel(d => d.DayOfWeek == DayOfWeek.Friday));
        Assert.True(Mittel(d => d.Month is 11 or 12 or 1) > Mittel(d => d.Month == 9));
        // Intensität: halbe bzw. doppelte Zahl, 0 = keine
        var halb = Halbjahr(sim, st, 4711, new Simulationsintensitaet { Lehrerausfaelle = 50 }).Neu.Average();
        Assert.InRange(halb / neu.Average(), 0.4, 0.62);
        Assert.Equal(0, Halbjahr(sim, st, 4711, new Simulationsintensitaet { Lehrerausfaelle = 0 }).Neu.Sum());
    }
}
