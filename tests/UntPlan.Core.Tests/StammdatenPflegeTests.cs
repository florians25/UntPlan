using UntPlan.Core;
using UntPlan.Core.Model;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Stammdaten: Anlegen mit Prüfung, Umbenennen, Suchen/Weitersuchen, Abhängigkeiten im Löschhinweis.</summary>
public class StammdatenPflegeTests
{
    [Fact]
    public void Anlegen_prueft_leeren_und_doppelten_Kurznamen()
    {
        var d = Demo.NeueDatei("T", "GY");
        Stammdaten.Neu(d, ElementTyp.Raum, " R1 ");
        Assert.Equal("R1", d.Raeume.Last().Kurzname);
        Assert.Throws<InvalidOperationException>(() => Stammdaten.Neu(d, ElementTyp.Raum, "r1"));
        Assert.Throws<InvalidOperationException>(() => Stammdaten.Neu(d, ElementTyp.Raum, "   "));
        var r2 = Stammdaten.Neu(d, ElementTyp.Raum, "R2");
        Assert.Throws<InvalidOperationException>(() => Stammdaten.Umbenennen(d, r2, "R1"));
        Stammdaten.Umbenennen(d, r2, "r2");
        Assert.Equal("r2", r2.Kurzname);
    }

    [Fact]
    public void Suchen_findet_zyklisch_den_naechsten_Treffer()
    {
        var d = Demo.NeueDatei("T", "GY");
        var a = Stammdaten.Neu(d, ElementTyp.Raum, "PH1");
        Stammdaten.Neu(d, ElementTyp.Raum, "CH1");
        var c = Stammdaten.Neu(d, ElementTyp.Raum, "PH2");
        c.Langname = "Physik 2";
        Assert.Same(a, Stammdaten.Suchen(d, ElementTyp.Raum, "ph"));
        Assert.Same(c, Stammdaten.Suchen(d, ElementTyp.Raum, "ph", a.Id));
        Assert.Same(a, Stammdaten.Suchen(d, ElementTyp.Raum, "ph", c.Id));
        Assert.Same(c, Stammdaten.Suchen(d, ElementTyp.Raum, "physik"));
        Assert.Null(Stammdaten.Suchen(d, ElementTyp.Raum, "xyz"));
    }

    [Fact]
    public void Abhaengigkeiten_nennen_Unterricht_Absenzen_und_Plan()
    {
        var d = StundenplanungVerweiseTests.Verplant();
        var l = d.Lehrer.First(x => Stammdaten.Verwendung(d, x) > 0);
        Assert.Contains(Stammdaten.Abhaengigkeiten(d, l), x => x.Contains("Unterricht"));
        var r = d.Raeume.First(x => d.Stundenplan.Any(p => p.Raeume.Contains(x.Id)));
        Assert.Contains(Stammdaten.Abhaengigkeiten(d, r), x => x.Contains("verplante Stunde"));
        var neu = Stammdaten.Neu(Dokument.Klonen(d), ElementTyp.Lehrer, "QQ9");
        Assert.Empty(Stammdaten.Abhaengigkeiten(d, neu));
    }

    [Fact]
    public void Unterricht_loeschen_laesst_abweichenden_Unterricht_der_Tochterperiode_samt_Plan_stehen()
    {
        var doc = new Dokument(Dokument.Klonen(StundenplanungVerweiseTests.Verplant())) { PlanaenderungenAbgleichen = false };
        var d = doc.Daten;
        var mutterId = d.AktivePeriodeId;
        var u = d.Stundenplan.First().UnterrichtId;
        Periode? t = null;
        doc.Aendern("neu", AenderungsArt.Alles, x => t = Module.Perioden.Neu(x, x.AktivePeriode, "P2", x.Einstellungen.SchuljahrVon.AddDays(60), null));
        // in der Tochter abweichend (Text geändert)
        doc.Aendern("aktiv", AenderungsArt.Alles, x => x.AktivePeriodeId = t!.Id);
        doc.Aendern("abw", AenderungsArt.Unterricht, x => x.Unterrichte.First(y => y.Id == u).Text = "eigener Text");
        var planTochter = doc.Daten.Perioden.First(p => p.Id == t!.Id).Plan.Count(p => p.UnterrichtId == u);
        Assert.True(planTochter > 0);
        // in der Mutter löschen
        doc.Aendern("aktiv", AenderungsArt.Alles, x => x.AktivePeriodeId = mutterId);
        doc.Aendern("löschen", AenderungsArt.Unterricht, x => Stammdaten.UnterrichtLoeschen(x, u));
        var tochter = doc.Daten.Perioden.First(p => p.Id == t!.Id);
        Assert.Contains(tochter.Unterrichte!, y => y.Id == u);
        Assert.Equal(planTochter, tochter.Plan.Count(p => p.UnterrichtId == u));
        Assert.DoesNotContain(doc.Daten.AktivePeriode.Plan, p => p.UnterrichtId == u);
    }
}
