using UntPlan.Core.Model;
using UntPlan.Core.Planung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Stundenplanung: keine Stunde doppelt am selben Platz, Räume bleiben beim Tauschen, Fehler eines Fensters halten andere nicht auf.</summary>
public class PlanungStabilTests
{
    [Fact]
    public void Platz_mit_einer_Stunde_desselben_Unterrichts_ist_kein_Ziel()
    {
        var d = Testdaten.Verplant();
        var ix = new DatenIndex(d);
        var (a, b) = d.Stundenplan.GroupBy(p => p.UnterrichtId).Where(g => g.Select(p => p.Tag).Distinct().Count() > 1)
            .Select(g => (g.First(), g.First(p => p.Tag != g.First().Tag))).First();
        Assert.Equal(Feldstatus.Kollision, Planungsdienst.Zielstatus(d, ix, new[] { a }, b.Tag, b.Stunde));
        Assert.Equal(Feldstatus.Kollision, Planungsdienst.Status(d, ix, ix.Unterrichte[a.UnterrichtId], b.Tag, b.Stunde));
        Assert.True(Planungsdienst.EigeneAmZiel(d, a.UnterrichtId, b.Tag, b.Stunde, 1, new[] { a }));
        Assert.False(Planungsdienst.EigeneAmZiel(d, a.UnterrichtId, b.Tag, b.Stunde, 1, new[] { a, b }));
    }

    [Fact]
    public void Tauschvorschlag_behaelt_von_Hand_gewaehlte_Raeume()
    {
        var d = Testdaten.Verplant();
        var ix = new DatenIndex(d);
        // ein Raum, den die automatische Suche nie wählen würde
        var hand = new Raum { Id = d.NeueId(), Kurzname = "HAND1" };
        d.Raeume.Add(hand);
        var p = d.Stundenplan.First(x => x.Raeume.Count == 1 && ix.Unterrichte[x.UnterrichtId].Zeilen.Count == 1);
        p.Raeume[0] = hand.Id;
        var (tag, stunde) = ((p.Tag + 1) % d.Zeitraster.TageProWoche, p.Stunde);
        Tauschvorschlaege.Ausfuehren(d, new[] { new TauschZug(d.Stundenplan.IndexOf(p), tag, stunde) });
        Assert.Equal((tag, stunde), (p.Tag, p.Stunde));
        Assert.Equal(hand.Id, p.Raeume[0]);
    }

    [Fact]
    public void Fehler_eines_Fensters_haelt_die_uebrigen_nicht_auf()
    {
        var doc = new Dokument(Testdaten.Verplant());
        var benachrichtigt = 0;
        doc.Geaendert += _ => throw new InvalidOperationException("Fenster 1");
        doc.Geaendert += _ => benachrichtigt++;
        Assert.Throws<InvalidOperationException>(() => doc.Aendern("Test", AenderungsArt.Einstellungen, d => d.Einstellungen.Schulname = "Neu"));
        Assert.Equal(1, benachrichtigt);
        Assert.Equal("Neu", doc.Daten.Einstellungen.Schulname);
    }

    [Fact]
    public void Fehlgeschlagene_Aenderung_meldet_den_zurueckgesetzten_Stand()
    {
        var doc = new Dokument(Testdaten.Verplant());
        var (anzahl, gemeldet) = (doc.Daten.Stundenplan.Count, 0);
        doc.Zurueckgesetzt += () => { gemeldet++; Assert.Equal(anzahl, doc.Daten.Stundenplan.Count); };
        Assert.Throws<FormatException>(() => doc.Aendern("Test", AenderungsArt.Stundenplan, d => { d.Stundenplan.Clear(); throw new FormatException(); }));
        Assert.Equal(1, gemeldet);
        Assert.False(doc.KannRueckgaengig);
    }

    [Fact]
    public void Bandpartner_rueckt_nicht_auf_eine_Stunde_desselben_Unterrichts()
    {
        var d = Testdaten.Verplant();
        var ids = d.Stundenplan.GroupBy(p => p.UnterrichtId).Where(g => g.Count() > 1).Take(2).Select(g => g.Key).ToList();
        foreach (var u in d.Unterrichte) u.Band = ids.Contains(u.Id) ? "B1" : "";
        var q = d.Stundenplan.First(p => p.UnterrichtId == ids[0]);
        var partner = d.Stundenplan.Where(p => p.UnterrichtId == ids[1]).Take(2).ToList();
        d.Stundenplan.Clear();
        d.Stundenplan.AddRange(new[] { q }.Concat(partner));
        (q.Tag, q.Stunde, q.Fixiert) = (0, 2, false);
        (partner[0].Tag, partner[0].Stunde, partner[0].Fixiert) = (0, 2, false);
        (partner[1].Tag, partner[1].Stunde, partner[1].Fixiert) = (1, 3, false);
        var band = Planungsdienst.Bandpartner(d, new DatenIndex(d), new[] { q });
        Assert.Same(partner[0], Assert.Single(band));
        var nicht = Planungsdienst.BandMitverschieben(d, band, 1, 1, new[] { q });
        Assert.Same(partner[0], Assert.Single(nicht));
        Assert.Equal((0, 2), (partner[0].Tag, partner[0].Stunde));

        // zwei Stunden des Partners rücken um eine Stunde; die hintere ist fixiert, also bleibt auch die vordere stehen
        (partner[1].Tag, partner[1].Stunde, partner[1].Fixiert) = (0, 3, true);
        Assert.Equal(2, Planungsdienst.BandMitverschieben(d, partner.ToList(), 0, 1, new[] { q }).Count);
        Assert.Equal(new[] { 2, 3 }, partner.Select(p => p.Stunde));
    }
}
