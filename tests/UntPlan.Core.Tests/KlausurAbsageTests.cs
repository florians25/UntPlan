using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Prüfung geplant, die Aufsicht wird krank: Die Aufsicht erscheint als offene Vertretung „Klausuraufsicht: …“. Setzt die Planung sie auf
/// Entfall, wird die Prüfung abgesagt: Prüfung gelöscht, der Unterricht der Prüfungszeit entfällt für alle Zeilen der Kopplung, Rückgängig
/// stellt alles wieder her, UntPlanWeb erhält keine Prüfung mehr, sondern Entfall. Wird die Aufsicht vorher gesund, führt sie die Aufsicht wieder.
/// </summary>
public class KlausurAbsageTests
{
    private sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Absage", "BK");
        public readonly Lehrer A;
        public readonly Klasse K1, K2;
        public readonly Unterricht Kopplung;
        public readonly DateOnly Tag;
        public readonly Klausur Pruefung;

        public Schule()
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Faecher.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            A = new Lehrer { Id = D.NeueId(), Kurzname = "AN", Wochensoll = 25 };
            K1 = new Klasse { Id = D.NeueId(), Kurzname = "ET13" };
            K2 = new Klasse { Id = D.NeueId(), Kurzname = "INF13" };
            var ww = new Fach { Id = D.NeueId(), Kurzname = "WW" };
            var r = Enumerable.Range(0, 3).Select(i => new Raum { Id = D.NeueId(), Kurzname = "R" + i }).ToList();
            D.Lehrer.Add(A); D.Klassen.AddRange(new[] { K1, K2 }); D.Faecher.Add(ww); D.Raeume.AddRange(r);
            Kopplung = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            foreach (var k in new[] { K1, K2 }) Kopplung.Zeilen.Add(new Kopplungszeile { LehrerId = A.Id, FachId = ww.Id, KlassenIds = { k.Id } });
            D.Unterrichte.Add(Kopplung);
            D.Stundenplan.Add(new Planstunde { UnterrichtId = Kopplung.Id, Tag = 0, Stunde = 5, Raeume = new List<int?> { r[0].Id, r[1].Id } });
            Tag = Kalender.Montag(Kalender.NaechsterUnterrichtstag(D, D.Einstellungen.SchuljahrVon.AddDays(21)));
            while (!Kalender.IstUnterrichtstag(D, Tag)) Tag = Tag.AddDays(7);
            Pruefung = new Klausur { Id = D.NeueId(), Name = "Arbeit", Datum = Tag, StundeVon = 5, StundeBis = 5, KlassenIds = { K1.Id }, LehrerIds = { A.Id }, RaumIds = { r[2].Id } };
            D.Klausuren.Add(Pruefung);
            Vertretungen.Aktualisieren(D, Tag);
            D.Abwesenheiten.Add(new Abwesenheit { Id = D.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = A.Id, Von = Tag, Bis = Tag });
            Vertretungen.Aktualisieren(D, Tag);
        }

        public List<Vertretung> Zeilen() => D.Vertretungen.Where(v => v.Datum == Tag && v.Stunde == 5).ToList();
    }

    [Fact]
    public void Offene_Aufsicht_ist_als_Klausuraufsicht_gekennzeichnet()
    {
        var s = new Schule();
        var z = Assert.Single(s.Zeilen(), Klausurabsage.IstOffeneAufsicht);
        Assert.Equal("Klausuraufsicht: Arbeit", z.Text);
        Assert.True(z.Offen);
        Assert.Same(s.Pruefung, Klausurabsage.OffeneAufsicht(s.D, s.Tag, 5, s.Kopplung.Id));
        Assert.Contains("ET13, INF13", Klausurabsage.Rueckfrage(s.D, s.Pruefung));
        Assert.DoesNotContain("–", Klausurabsage.Rueckfrage(s.D, s.Pruefung));
    }

    [Fact]
    public void Entfall_sagt_die_Klausur_ab_alle_Zeilen_der_Kopplung_entfallen_Rueckgaengig_stellt_wieder_her()
    {
        var s = new Schule();
        var doc = new Dokument(s.D);
        var vorher = s.Zeilen().Select(v => (v.Art, v.Text, v.UnterrichtId, v.ZeilenIndex)).OrderBy(x => x.ZeilenIndex).ToList();
        doc.Aendern("Klausur abgesagt", AenderungsArt.Vertretung, d => Klausurabsage.Absagen(d, d.Klausuren.Single(k => k.Id == s.Pruefung.Id)));
        var d = doc.Daten;
        Assert.Empty(d.Klausuren);
        var zeilen = d.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == 5).ToList();
        Assert.DoesNotContain(zeilen, v => v.KlausurId.HasValue);
        // beide Zeilen der Kopplung entfallen regulär
        Assert.Equal(new[] { 0, 1 }, zeilen.Where(v => v.UnterrichtId == s.Kopplung.Id && v.Art == VertretungsArt.Entfall).Select(v => v.ZeilenIndex).OrderBy(x => x));
        var tp = Tagesplan.Berechnen(d, s.Tag);
        Assert.All(tp.Stunde(5).Where(e => e.Unterricht?.Id == s.Kopplung.Id), e => Assert.Equal(TagesStatus.Entfall, e.Status));
        Assert.DoesNotContain(tp.Stunde(5), e => e.Findetstatt);
        // UntPlanWeb: keine Prüfung mehr, die Stunden beider Klassen entfallen
        var p = UntPlanWebExport.PaketErstellen(d, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        Assert.DoesNotContain(p.Termine, t => t.Art == "klausur");
        var tag = p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd"));
        foreach (var kl in new[] { "ET13", "INF13" })
        {
            var st = tag.Stunden.Where(x => x.Stunde == 5 && x.Klassen.Contains(kl)).ToList();
            Assert.NotEmpty(st);
            Assert.All(st, x => { Assert.Equal("entfall", x.Status); Assert.Null(x.Klausur); });
        }
        // eine Rückgängig-Stufe stellt Prüfung und offene Aufsicht wieder her
        doc.Rueckgaengig();
        d = doc.Daten;
        Assert.Single(d.Klausuren);
        Assert.Equal(vorher, d.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == 5).Select(v => (v.Art, v.Text, v.UnterrichtId, v.ZeilenIndex)).OrderBy(x => x.ZeilenIndex).ToList());
        Assert.Contains(d.Vertretungen, Klausurabsage.IstOffeneAufsicht);
    }

    [Fact]
    public void Vertretung_eintragen_und_wieder_entfernen_bleibt_Klausuraufsicht()
    {
        var s = new Schule();
        var z = Assert.Single(s.Zeilen(), Klausurabsage.IstOffeneAufsicht);
        var b = new Lehrer { Id = s.D.NeueId(), Kurzname = "BE", Wochensoll = 25 };
        s.D.Lehrer.Add(b);
        Vertretungen.VertreterSetzen(s.D, z, b.Id);
        Assert.Equal(VertretungsArt.Klausur, z.Art);
        Assert.False(z.Offen);
        Vertretungen.VertreterSetzen(s.D, z, null);
        Assert.Equal(VertretungsArt.Klausur, z.Art);
        Assert.True(Klausurabsage.IstOffeneAufsicht(z));
    }

    [Fact]
    public void Wieder_gesund_vor_dem_Entfall_fuehrt_die_Lehrkraft_die_Aufsicht()
    {
        var s = new Schule();
        s.D.Abwesenheiten.Clear();
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.DoesNotContain(s.Zeilen(), Klausurabsage.IstOffeneAufsicht);
        var z = Assert.Single(s.Zeilen(), v => v.Art == VertretungsArt.Klausur);
        Assert.Equal(s.A.Id, z.VertreterId);
        Assert.Equal("Arbeit", z.Text);
        Assert.Single(s.D.Klausuren);
    }
}
