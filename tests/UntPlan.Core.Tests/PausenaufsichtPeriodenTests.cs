using System.Text.Json;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Module;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Pausenaufsichten gehören zur Periode: Einteilung und Bedarf je Periode getrennt; alles mit Datum rechnet mit der an diesem Tag gültigen
/// Periode, gleich welche Periode gerade bearbeitet wird.
/// </summary>
public class PausenaufsichtPeriodenTests
{
    private static (Schuldatei d, Periode p1, Periode p2, DateOnly tag1, DateOnly tag2, Pausenaufsicht a) Daten()
    {
        var d = Testdaten.Verplant();
        Pausenaufsichten.Optimieren(d);
        var tag1 = Testdaten.Unterrichtstag(d);
        var von = Kalender.Montag(tag1).AddDays(28);
        var p1 = d.AktivePeriode;
        var p2 = Perioden.Neu(d, p1, "Periode 2", von, null);
        var tag2 = von.AddDays(Kalender.TagIndex(d, tag1));
        while (!Kalender.IstUnterrichtstag(d, tag2)) tag2 = tag2.AddDays(7);
        return (d, p1, p2, tag1, tag2, p1.Pausenaufsichten!.First(x => x.Tag == Kalender.TagIndex(d, tag1)));
    }

    [Fact]
    public void Bedarf_einer_Periode_laesst_die_anderen_Perioden_unveraendert()
    {
        var (d, p1, p2, tag1, tag2, a) = Daten();
        d.AktivePeriodeId = p2.Id;
        var bedarf = Pausenaufsichten.Teile(d, a.GangId, a.Tag, a.NachStunde, p1);
        Pausenaufsichten.TeileSetzen(d, a.GangId, a.Tag, a.NachStunde, 0);
        Assert.Equal(0, Pausenaufsichten.Teile(d, a.GangId, a.Tag, a.NachStunde));
        Assert.Equal(bedarf, Pausenaufsichten.Teile(d, a.GangId, a.Tag, a.NachStunde, p1));
        Assert.Contains(p1.Pausenaufsichten!, x => x == a);
        // je Datum gilt der Bedarf der Periode dieses Tages, auch wenn die andere gerade bearbeitet wird
        Assert.Equal(bedarf, Pausenaufsichten.AmDatum(d, tag1, a.GangId, a.NachStunde).Count);
        d.AktivePeriodeId = p1.Id;
        Assert.Empty(Pausenaufsichten.AmDatum(d, tag2, a.GangId, a.NachStunde));
        // eine Tochterperiode übernimmt den Bedarf als eigene Kopie
        var p3 = Perioden.Neu(d, p2, "Periode 3", p2.Von.AddDays(14), null);
        Assert.Equal(0, Pausenaufsichten.Teile(d, a.GangId, a.Tag, a.NachStunde, p3));
        Assert.DoesNotContain(p3.Aufsichtsbedarf!, b => p2.Aufsichtsbedarf!.Contains(b));
    }

    [Fact]
    public void Vorschlag_an_einem_Datum_rechnet_mit_der_Periode_des_Tages()
    {
        var (d, p1, p2, tag1, tag2, a) = Daten();
        // in Periode 2 hat eine Lehrkraft an diesem Wochentag keinen Unterricht mehr
        var kandidat = Pausenaufsichten.LehrervorschlagAmDatum(d, tag1, new TagesAufsicht(a.GangId, a.NachStunde, 1, a.LehrerId, null)).First().Lehrer.Id;
        var ihre = p2.Unterrichte!.Where(u => u.Zeilen.Any(z => z.LehrerId == kandidat)).Select(u => u.Id).ToHashSet();
        p2.Plan.RemoveAll(s => s.Tag == a.Tag && ihre.Contains(s.UnterrichtId));
        p2.Pausenaufsichten!.RemoveAll(x => x.LehrerId == kandidat);
        foreach (var aktiv in new[] { p1, p2 })
        {
            d.AktivePeriodeId = aktiv.Id;
            Assert.Contains(Pausenaufsichten.Kandidaten(d, tag1, a), l => l.Id == kandidat);
            Assert.DoesNotContain(Pausenaufsichten.Kandidaten(d, tag2, a), l => l.Id == kandidat);
            using (DatenIndex.Gemeinsam(d)) Assert.DoesNotContain(Pausenaufsichten.Kandidaten(d, tag2, a), l => l.Id == kandidat);
        }
        Assert.Equal(p1.Pausenaufsichten!.Count(x => x.LehrerId == a.LehrerId), Pausenaufsichten.Anzahl(d, a.LehrerId, p1));
        Assert.Equal(0, Pausenaufsichten.IstMinuten(d, kandidat, p2));
    }

    [Fact]
    public void Abwesenheit_betrifft_nur_die_Aufsichten_der_Periode_des_Tages()
    {
        var (d, _, p2, tag1, tag2, a) = Daten();
        p2.Pausenaufsichten!.RemoveAll(x => x.LehrerId == a.LehrerId);
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = a.LehrerId, Von = tag1, Bis = tag2 });
        foreach (var t in new[] { tag1, tag2 }) Vertretungen.Aktualisieren(d, t);
        Assert.Contains(d.Vertretungen, v => v.Datum == tag1 && v.Art == VertretungsArt.Pausenaufsicht && v.LehrerId == a.LehrerId);
        Assert.DoesNotContain(d.Vertretungen, v => v.Datum == tag2 && v.Art == VertretungsArt.Pausenaufsicht && v.LehrerId == a.LehrerId);
    }

    [Fact]
    public void Gemeinsamer_Bedarf_aelterer_Dateien_wird_in_jede_Periode_uebernommen()
    {
        var (d, p1, p2, _, _, a) = Daten();
        d.AufsichtsbedarfAlt = new() { new Aufsichtsbedarf { GangId = a.GangId, Tag = a.Tag, NachStunde = a.NachStunde, Teile = 3 } };
        p1.Aufsichtsbedarf = p2.Aufsichtsbedarf = null;
        var json = JsonSerializer.Serialize(d, Dokument.JsonOptionen);
        var neu = JsonSerializer.Deserialize<Schuldatei>(json, Dokument.JsonOptionen)!;
        Dokument.Normalisieren(neu);
        Assert.Null(neu.AufsichtsbedarfAlt);
        Assert.All(neu.Perioden, p => Assert.Equal(3, Assert.Single(p.Aufsichtsbedarf!).Teile));
        Assert.NotSame(neu.Perioden[0].Aufsichtsbedarf![0], neu.Perioden[1].Aufsichtsbedarf![0]);
        // erneut gespeichert und geladen: der Bedarf der Perioden bleibt
        neu.Perioden[0].Aufsichtsbedarf![0].Teile = 1;
        var wieder = JsonSerializer.Deserialize<Schuldatei>(JsonSerializer.Serialize(neu, Dokument.JsonOptionen), Dokument.JsonOptionen)!;
        Dokument.Normalisieren(wieder);
        Assert.Equal(new[] { 1, 3 }, wieder.Perioden.Select(p => p.Aufsichtsbedarf!.Single().Teile));
    }

    [Fact]
    public void Paket_enthaelt_die_Aufsichten_je_Periode_unabhaengig_von_der_bearbeiteten()
    {
        var (d, p1, p2, tag1, _, a) = Daten();
        p2.Pausenaufsichten!.Clear();
        foreach (var aktiv in new[] { p1, p2 })
        {
            d.AktivePeriodeId = aktiv.Id;
            var paket = UntPlanWebExport.PaketErstellen(d, tag1);
            Assert.Equal(p1.Pausenaufsichten!.Count, paket.Perioden.Single(p => p.Id == p1.Id).Pausenaufsichten!.Count);
            Assert.Empty(paket.Perioden.Single(p => p.Id == p2.Id).Pausenaufsichten!);
        }
        Assert.Contains(p1.Pausenaufsichten!, x => x == a);
    }

    [Fact]
    public void Geloeschter_Gang_hinterlaesst_in_keiner_Periode_Bedarf()
    {
        var (d, _, p2, _, _, a) = Daten();
        Pausenaufsichten.TeileSetzen(d, a.GangId, a.Tag, a.NachStunde, 2);
        d.AktivePeriodeId = p2.Id;
        Pausenaufsichten.TeileSetzen(d, a.GangId, a.Tag, a.NachStunde, 2);
        Stammdaten.Loeschen(d, d.Gaenge.First(g => g.Id == a.GangId));
        Assert.All(d.Perioden, p => Assert.DoesNotContain(p.Aufsichtsbedarf ?? new(), b => b.GangId == a.GangId));
    }
}
