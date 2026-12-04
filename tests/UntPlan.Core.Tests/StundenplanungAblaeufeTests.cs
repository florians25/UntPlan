using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Planung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Normale Stundenplanung: Setzen, Verschieben, Tauschen, Räume (Ende zu Ende auf einer kleinen Schule).</summary>
public class StundenplanungAblaeufeTests
{
    private static (Schuldatei D, Unterricht A, Unterricht B, Raum R1, Raum R2) Kleine()
    {
        var d = Demo.NeueDatei("Testschule", "GY");
        var l1 = (Lehrer)Stammdaten.Neu(d, ElementTyp.Lehrer, "AAA");
        var l2 = (Lehrer)Stammdaten.Neu(d, ElementTyp.Lehrer, "BBB");
        var k = (Klasse)Stammdaten.Neu(d, ElementTyp.Klasse, "5a");
        var r1 = (Raum)Stammdaten.Neu(d, ElementTyp.Raum, "R1");
        var r2 = (Raum)Stammdaten.Neu(d, ElementTyp.Raum, "R2");
        k.StammraumId = r1.Id;
        var f = d.Faecher.First(x => !x.Bereitschaft);
        var a = new Unterricht { Id = d.NeueId(), Wochenstunden = 2, Zeilen = { new Kopplungszeile { LehrerId = l1.Id, FachId = f.Id, KlassenIds = { k.Id }, StammraumId = r1.Id } } };
        var b = new Unterricht { Id = d.NeueId(), Wochenstunden = 2, Zeilen = { new Kopplungszeile { LehrerId = l2.Id, FachId = f.Id, KlassenIds = { k.Id } } } };
        d.Unterrichte.Add(a);
        d.Unterrichte.Add(b);
        return (d, a, b, r1, r2);
    }

    [Fact]
    public void Verschieben_behaelt_den_von_Hand_zugeordneten_Raum()
    {
        var (d, a, _, r1, r2) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        Assert.Equal(r1.Id, p.Raeume[0]);
        Planungsdienst.RaumZuordnen(d, p, 0, r2.Id, Planungsdienst.RaumKonfliktLoesung.Verdraengen);
        Planungsdienst.Verschieben(d, p, 1, 3, false, false);
        Assert.Equal((1, 3), (p.Tag, p.Stunde));
        Assert.Equal(r2.Id, p.Raeume[0]);
    }

    [Fact]
    public void Verschieben_nimmt_einen_anderen_Raum_wenn_der_bisherige_belegt_ist()
    {
        var (d, a, b, r1, r2) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        Planungsdienst.RaumZuordnen(d, p, 0, r2.Id, Planungsdienst.RaumKonfliktLoesung.Verdraengen);
        // B belegt R2 am Ziel (anderer Lehrer, andere Klasse wäre nötig: hier nur Raum, daher B ohne Klasse)
        b.Zeilen[0].KlassenIds.Clear();
        var q = Planungsdienst.Verplanen(d, b, 1, 3, false);
        Planungsdienst.RaumZuordnen(d, q, 0, r2.Id, Planungsdienst.RaumKonfliktLoesung.Verdraengen);
        Planungsdienst.Verschieben(d, p, 1, 3, false, false);
        Assert.NotEqual(r2.Id, p.Raeume[0]);
        Assert.Equal(r1.Id, p.Raeume[0]);
    }

    [Fact]
    public void Verschieben_mit_Tausch_tauscht_keine_fixierte_Stunde()
    {
        var (d, a, b, _, _) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 2, false, fixieren: true);
        Planungsdienst.Verschieben(d, p, 0, 2, true, false);
        Assert.Equal((0, 2), (q.Tag, q.Stunde));
    }

    [Fact]
    public void Verschieben_mit_Tausch_tauscht_zwei_freie_Stunden()
    {
        var (d, a, b, _, _) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 2, false);
        Planungsdienst.Verschieben(d, p, 0, 2, true, false);
        Assert.Equal((0, 2), (p.Tag, p.Stunde));
        Assert.Equal((0, 1), (q.Tag, q.Stunde));
    }

    [Fact]
    public void Kollisionen_werden_erkannt_und_Entplanen_gibt_die_Stunde_frei()
    {
        var (d, a, b, _, _) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 2, 4, false);
        var ix = new DatenIndex(d);
        Assert.NotEmpty(Planungsdienst.Hindernisse(d, ix, b, 2, 4)); // gleiche Klasse
        Assert.NotEqual(Feldstatus.Frei, Planungsdienst.Status(d, ix, b, 2, 4));
        Planungsdienst.Entplanen(d, p);
        ix = new DatenIndex(d);
        Assert.Empty(Planungsdienst.Hindernisse(d, ix, b, 2, 4));
    }

    [Fact]
    public void Band_wandert_beim_Verschieben_mit()
    {
        var (d, a, b, _, _) = Kleine();
        // a und b bilden ein Band (paralleler Unterricht, z. B. Kurse) mit verschiedenen Klassen
        var k2 = (Klasse)Stammdaten.Neu(d, ElementTyp.Klasse, "5b");
        b.Zeilen[0].KlassenIds.Clear();
        b.Zeilen[0].KlassenIds.Add(k2.Id);
        a.Band = "K1";
        b.Band = "K1";
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 1, false);
        var ix = new DatenIndex(d);
        var band = Planungsdienst.Bandpartner(d, ix, new[] { p });
        Assert.Equal(new[] { q }, band);
        Planungsdienst.Verschieben(d, p, 2, 3, false, false);
        var nicht = Planungsdienst.BandMitverschieben(d, band, 2, 2, new[] { p });
        Assert.Empty(nicht);
        Assert.Equal((2, 3), (q.Tag, q.Stunde));
    }

    [Fact]
    public void Fixierter_Bandpartner_bleibt_stehen()
    {
        var (d, a, b, _, _) = Kleine();
        var k2 = (Klasse)Stammdaten.Neu(d, ElementTyp.Klasse, "5b");
        b.Zeilen[0].KlassenIds.Clear();
        b.Zeilen[0].KlassenIds.Add(k2.Id);
        a.Band = b.Band = "K1";
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 1, false, fixieren: true);
        var band = Planungsdienst.Bandpartner(d, new DatenIndex(d), new[] { p });
        Planungsdienst.Verschieben(d, p, 2, 3, false, false);
        Assert.Equal(new[] { q }, Planungsdienst.BandMitverschieben(d, band, 2, 2, new[] { p }));
        Assert.Equal((0, 1), (q.Tag, q.Stunde));
    }

    [Fact]
    public void Tausch_behaelt_freie_Raeume_beider_Stunden()
    {
        var (d, a, b, r1, r2) = Kleine();
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 2, false);
        Planungsdienst.RaumZuordnen(d, p, 0, r2.Id, Planungsdienst.RaumKonfliktLoesung.Verdraengen);
        var t = Planungsdienst.TauschPruefen(d, new DatenIndex(d), new[] { p }, 0, 2, out var grund);
        Assert.True(t != null, grund);
        Planungsdienst.Tauschen(d, t!);
        Assert.Equal((0, 2), (p.Tag, p.Stunde));
        Assert.Equal(r2.Id, p.Raeume[0]);
    }

    [Fact]
    public void Bandhindernisse_nennen_Grund_fuer_Partner_die_nicht_mitkoennen()
    {
        var (d, a, b, _, _) = Kleine();
        var k2 = (Klasse)Stammdaten.Neu(d, ElementTyp.Klasse, "5b");
        b.Zeilen[0].KlassenIds.Clear();
        b.Zeilen[0].KlassenIds.Add(k2.Id);
        a.Band = b.Band = "K1";
        var p = Planungsdienst.Verplanen(d, a, 0, 1, false);
        var q = Planungsdienst.Verplanen(d, b, 0, 1, false);
        // am Ziel hat Lehrkraft von b schon Unterricht (dritter Unterricht mit Lehrkraft BBB)
        var l2 = b.Zeilen[0].LehrerId;
        var c = new Unterricht { Id = d.NeueId(), Wochenstunden = 1, Zeilen = { new Kopplungszeile { LehrerId = l2, FachId = b.Zeilen[0].FachId } } };
        d.Unterrichte.Add(c);
        Planungsdienst.Verplanen(d, c, 2, 3, false);
        var ix = new DatenIndex(d);
        var band = Planungsdienst.Bandpartner(d, ix, new[] { p });
        var h = Planungsdienst.BandHindernisse(d, ix, band, 2, 2, new[] { p });
        Assert.Single(h);
        Assert.Same(q, h[0].Stunde);
        Assert.Contains("Kollision", h[0].Grund);
        Assert.Empty(Planungsdienst.BandHindernisse(d, ix, band, 3, 2, new[] { p }));
    }

    [Fact]
    public void Doppelstunde_ueber_Sternpause_gilt_als_Vorgabeverletzung()
    {
        var (d, a, _, _, _) = Kleine();
        d.Zeitraster.Pausen.Add(new Pause { NachStunde = 2, Stern = true, DauerMinuten = 20 });
        var ix = new DatenIndex(d);
        Assert.Equal(Feldstatus.VorgabeVerletzt, Planungsdienst.Status(d, ix, a, 0, 2, 2));
        Assert.NotEqual(Feldstatus.VorgabeVerletzt, Planungsdienst.Status(d, ix, a, 0, 3, 2));
        a.DoppelstundeUeberPause = true;
        Assert.NotEqual(Feldstatus.VorgabeVerletzt, Planungsdienst.Status(d, ix, a, 0, 2, 2));
    }
}
