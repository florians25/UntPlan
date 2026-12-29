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
}
