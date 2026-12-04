using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Grenzfälle der Vertretungsplanung ohne Ausnahmen: leere Schule, Lehrkraft ohne Unterricht, Feiertag und Ferien, Tage außerhalb des
/// Schuljahres, Absenz über Wochenende und Schuljahreswechsel; jeweils Abgleich, Tagesplan, Vorschlag, Vertretungsliste, Zählung und Export.
/// </summary>
public class RobustheitTests
{
    private static void AllesAusfuehren(Schuldatei d, DateOnly von, DateOnly bis)
    {
        for (var t = von; t <= bis; t = t.AddDays(1))
        {
            Vertretungen.Aktualisieren(d, t);
            var tp = Tagesplan.Berechnen(d, t);
            Vertretungsplan.Zeilen(d, t);
            foreach (var v in d.Vertretungen.Where(v => v.Datum == t && v.Offen).Take(3)) VertretungsVorschlag.Berechnen(d, v);
            Assert.NotNull(tp);
        }
        foreach (var l in d.Lehrer.Take(5)) Zaehlung.Lehrer(d, l, von, bis);
        UntPlanWebExport.PaketErstellen(d, von, new WebExportOptionen { TageZurueck = 0, TageVoraus = (bis.DayNumber - von.DayNumber) + 1 });
    }

    [Fact]
    public void Leere_Schule()
    {
        var d = Demo.NeueDatei("Leer", "GY");
        var tag = d.Einstellungen.SchuljahrVon;
        AllesAusfuehren(d, tag, tag.AddDays(14));
        Assert.Empty(d.Vertretungen);
    }

    [Fact]
    public void Lehrkraft_ohne_Unterricht_und_Feiertag_und_Ferien()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var ohne = new Lehrer { Id = d.NeueId(), Kurzname = "OHN" };
        d.Lehrer.Add(ohne);
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = ohne.Id, Von = tag, Bis = tag.AddDays(10) });
        // Feiertag mitten in einer Absenz einer Lehrkraft mit Unterricht
        var l = Tagesplan.Regulaer(d, tag).First(r => r.LehrerId.HasValue).LehrerId!.Value;
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = l, Von = tag, Bis = tag.AddDays(10) });
        var feiertag = Kalender.NaechsterUnterrichtstag(d, tag.AddDays(2));
        d.Kalender.Add(new Kalendertag { Datum = feiertag, Feiertag = true });
        Kalender.CacheLeeren();
        AllesAusfuehren(d, tag.AddDays(-3), tag.AddDays(12));
        Assert.DoesNotContain(d.Vertretungen, v => v.Datum == feiertag);
        Assert.DoesNotContain(d.Vertretungen, v => v.LehrerId == ohne.Id);
        Assert.Contains(d.Vertretungen, v => v.LehrerId == l);
    }

    [Fact]
    public void Absenz_ueber_Wochenende_und_Schuljahresende()
    {
        var d = Testdaten.Verplant();
        var ende = d.Einstellungen.SchuljahrBis;
        var l = d.Lehrer[0];
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = l.Id, Von = ende.AddDays(-10), Bis = ende.AddDays(20) });
        AllesAusfuehren(d, ende.AddDays(-12), ende.AddDays(14));
        Assert.DoesNotContain(d.Vertretungen, v => v.Datum > ende);
        Assert.DoesNotContain(d.Vertretungen, v => v.Datum.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
    }

    [Fact]
    public void Absenz_mit_vertauschten_Grenzen_und_Stunden_ausserhalb_des_Rasters()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var a = AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = d.Lehrer[1].Id, Von = tag.AddDays(2), Bis = tag, StundeVon = 0, StundeBis = 500 } },
            Array.Empty<Abwesenheit>()).Single();
        Assert.True(a.Von <= a.Bis);
        Assert.InRange(a.StundeVon, 1, d.Zeitraster.StundenProTag);
        AllesAusfuehren(d, tag, tag.AddDays(3));
    }
}
