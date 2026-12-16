using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen der Lehrkräfte über ein Halbjahr: regelmäßig, aber natürlich schwankend. Im Mittel rund ein neuer Ausfall je Schultag, nie mehr
/// als zwei, unabhängig von der Größe des Kollegiums (früher skalierte die Zahl mit dem Kollegium: bei 130 Lehrkräften drei bis fünf je Tag);
/// manche Tage ohne neue Meldung, aber keine langen Pausen; Montag und Winter mehr als Wochenmitte und Spätsommer.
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
            Assert.InRange(neu.Average(), 0.6, 1.3);
            Assert.True(neu.Count(x => x == 0) <= neu.Count * 0.35, $"{neu.Count(x => x == 0)} Tage ohne neue Meldung");
            Assert.True(LaengsteNull(neu) <= 2, $"seed {seed}: {LaengsteNull(neu)}");
            Assert.True(neu.Max() <= Schulsimulation.NeueAusfaelleMax);
            Assert.True(neu.Distinct().Count() >= 3, "natürliche Schwankung");
            // Eingang je Schultag (erste Meldungen nach Uhrzeit; Folgemeldungen zählen nicht): selten ein Tag ganz ohne Eingang
            var schultage = tage.Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
            var eingang = schultage.Select(d => meldungen.Count(m => m.Erste && DateOnly.FromDateTime(m.Zeit) == d)).ToList();
            Assert.True(eingang.Count(x => x == 0) <= schultage.Count * 0.5, $"{eingang.Count(x => x == 0)} Schultage ohne Eingang");
            // längstens fünf Schultage am Stück ohne Eingang (Termine kommen Tage vorher, Meldungen meist am Vortag)
            Assert.True(LaengsteNull(eingang) <= 5, $"seed {seed}: {LaengsteNull(eingang)}");
            // Wochenende bleibt möglich
            Assert.Contains(meldungen, m => m.Erste && m.Zeit.DayOfWeek == DayOfWeek.Sunday);
        }
    }

    [Fact]
    public async Task Grosse_Schule_nicht_mehr_Meldungen_Wochentag_und_Jahreszeit()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var (neu, tage, _, _) = Halbjahr(sim, st, 4711);
        // rund 130 Lehrkräfte: kaum mehr als im kleinen Kollegium, nie mehr als zwei je Tag
        Assert.InRange(neu.Average(), 0.8, 1.3);
        Assert.True(neu.Count(x => x == 0) <= neu.Count * 0.15, $"{neu.Count(x => x == 0)} Tage ohne neue Meldung");
        Assert.True(neu.Max() <= Schulsimulation.NeueAusfaelleMax);
        double Mittel(Func<DateOnly, bool> f) => tage.Select((d, i) => (d, n: neu[i])).Where(x => f(x.d)).Average(x => x.n);
        Assert.True(Mittel(d => d.DayOfWeek == DayOfWeek.Monday) > Mittel(d => d.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Wednesday or DayOfWeek.Thursday));
        Assert.True(Mittel(d => d.Month is 11 or 12 or 1) > Mittel(d => d.Month == 9));
        // Intensität: halb so viele bzw. keine (dann auch keine längeren Ausfälle)
        var halb = Halbjahr(sim, st, 4711, new Simulationsintensitaet { Lehrerausfaelle = 50 }).Neu.Average();
        Assert.InRange(halb / neu.Average(), 0.4, 0.75);
        Assert.Equal(0, Halbjahr(sim, st, 4711, new Simulationsintensitaet { Lehrerausfaelle = 0, LangeAusfaelle = 0 }).Neu.Sum());
    }
}
