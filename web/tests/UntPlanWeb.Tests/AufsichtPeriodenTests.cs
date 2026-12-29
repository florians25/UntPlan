using UntPlan.Core.Model;
using UntPlan.Core.Module;
using UntPlanWeb.Dienste;
using static UntPlanWeb.Tests.KlausurDesktopWebTests;

namespace UntPlanWeb.Tests;

/// <summary>Pausenaufsichten im Web: an jedem Tag gelten die der gültigen Periode, auch wenn am Desktop eine andere Periode bearbeitet wird.</summary>
public class AufsichtPeriodenTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Jeder_Tag_zeigt_die_Aufsichten_seiner_Periode(bool ersteAktiv)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        var hof = new Gang { Id = x.D.NeueId(), Kurzname = "HOF1", Langname = "Hof" };
        x.D.Gaenge.Add(hof);
        x.Unterricht("a", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        x.Unterricht("b", 3, new[] { (x.ZZ, x.De, x.Et) }, x.R1);
        var p1 = x.D.AktivePeriode;
        p1.Pausenaufsichten = new() { new Pausenaufsicht { GangId = hof.Id, Tag = x.TagIndex, NachStunde = 2, LehrerId = x.CK.Id } };
        var p2 = Perioden.Neu(x.D, p1, "Periode 2", x.Tag.AddDays(4), null);
        p2.Pausenaufsichten![0].LehrerId = x.ZZ.Id;
        x.D.AktivePeriodeId = ersteAktiv ? p1.Id : p2.Id;
        await x.UebertragenAsync(s);
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        // vier Wochen später: nach den Herbstferien
        foreach (var (tag, mit, ohne) in new[] { (x.Tag, "CK", "ZZ"), (x.Tag.AddDays(28), "ZZ", "CK") })
        {
            Assert.Equal(mit, Assert.Single(plan.Aufsichten(stand, tag, mit)).Lehrer);
            Assert.Empty(plan.Aufsichten(stand, tag, ohne));
            Assert.Equal(mit, Assert.Single(plan.AufsichtenAmOrt(stand, tag, "HOF1")).Lehrer);
        }
        Assert.Contains(Plandienst.Aufsichtsorte(stand), g => g.Kurz == "HOF1");
    }
}
