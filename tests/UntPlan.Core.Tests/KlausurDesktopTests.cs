using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Prüfungen aus UntPlanWeb in der Vertretungsplanung: gekoppelte Zeilen anderer Lehrkräfte bleiben regulär, Raumabsenzen und Veranstaltungen im
/// Klausurraum ergeben eine offene Raumvertretung, abwesende Aufsichten bzw. Vertretungen machen die Aufsicht wieder offen, und eine
/// Raumänderung am Desktop ersetzt den Raum aus UntPlanWeb für die ganze Prüfung.
/// </summary>
public class KlausurDesktopTests
{
    private sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Test", "BK");
        public readonly Lehrer A, B, C;
        public readonly Klasse K1, K2;
        public readonly Fach F;
        public readonly Raum R1, R2, R3;
        public readonly DateOnly Tag;
        public readonly Unterricht U;

        /// <param name="kopplung">Unterricht als Kopplung: Zeile 1 (B, K2) und Zeile 2 (A, K1) in einem gemeinsamen Raum.</param>
        public Schule(bool kopplung = false)
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            A = new Lehrer { Id = D.NeueId(), Kurzname = "AA", Wochensoll = 25 };
            B = new Lehrer { Id = D.NeueId(), Kurzname = "BB", Wochensoll = 25 };
            C = new Lehrer { Id = D.NeueId(), Kurzname = "CC", Wochensoll = 25 };
            K1 = new Klasse { Id = D.NeueId(), Kurzname = "ING12" };
            K2 = new Klasse { Id = D.NeueId(), Kurzname = "ET12" };
            F = new Fach { Id = D.NeueId(), Kurzname = "MIK" };
            R1 = new Raum { Id = D.NeueId(), Kurzname = "R1" };
            R2 = new Raum { Id = D.NeueId(), Kurzname = "R2" };
            R3 = new Raum { Id = D.NeueId(), Kurzname = "R3" };
            D.Lehrer.AddRange(new[] { A, B, C }); D.Klassen.AddRange(new[] { K1, K2 }); D.Faecher.Add(F); D.Raeume.AddRange(new[] { R1, R2, R3 });
            U = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            if (kopplung) U.Zeilen.Add(new Kopplungszeile { LehrerId = B.Id, FachId = F.Id, KlassenIds = { K2.Id } });
            U.Zeilen.Add(new Kopplungszeile { LehrerId = A.Id, FachId = F.Id, KlassenIds = { K1.Id } });
            D.Unterrichte.Add(U);
            Tag = Kalender.Montag(Kalender.NaechsterUnterrichtstag(D, D.Einstellungen.SchuljahrVon.AddDays(21)));
            while (!Kalender.IstUnterrichtstag(D, Tag)) Tag = Tag.AddDays(7);
            D.Stundenplan.Add(new Planstunde { UnterrichtId = U.Id, Tag = Kalender.TagIndex(D, Tag), Stunde = 3, Raeume = new List<int?> { R1.Id } });
            Vertretungen.Aktualisieren(D, Tag);
        }

        /// <summary>Prüfung aus UntPlanWeb übernehmen (Dialog „Stundenplanänderungen“).</summary>
        public Klausur Pruefung(Lehrer aufsicht, Klasse klasse, Raum raum, params Lehrer[] weitere)
        {
            var m = new WebRueckmeldung
            {
                Id = "p1", Typ = WebRueckmeldungsTypen.Klausur, Lehrer = aufsicht.Kurzname, WeitereLehrer = weitere.Select(l => l.Kurzname).ToList(), Von = Tag.ToString("yyyy-MM-dd"),
                StundeVon = 3, StundeBis = 3, Klassen = { klasse.Kurzname }, Raeume = { raum.Kurzname }, Titel = "Klausur MIK", Absender = "Lehrkraft",
            };
            var (_, nein) = StundenplanAenderungen.Uebernehmen(D, StundenplanAenderungen.Analysieren(D, new[] { m }, Tag.AddDays(-1), Tag.AddDays(1), false), "test");
            Assert.Empty(nein);
            return Assert.Single(D.Klausuren);
        }

        public List<Vertretung> Zeilen(Klausur k) => D.Vertretungen.Where(v => v.Datum == Tag && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur).ToList();

        public void Abwesend(Lehrer l)
        {
            D.Abwesenheiten.Add(new Abwesenheit { Id = D.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = l.Id, Von = Tag, Bis = Tag });
            Vertretungen.Aktualisieren(D, Tag);
        }

        public void Gesund(Lehrer l)
        {
            D.Abwesenheiten.RemoveAll(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == l.Id);
            Vertretungen.Aktualisieren(D, Tag);
        }
    }

    [Fact]
    public void Zeile_einer_anderen_Lehrkraft_in_der_Kopplung_bleibt_regulaer()
    {
        var s = new Schule(kopplung: true);
        var k = s.Pruefung(s.B, s.K2, s.R1);
        // die Prüfung gilt nur für den Teil der Aufsicht: die Klasse der anderen Zeile kommt nicht hinzu
        Assert.Equal(new[] { s.K2.Id }, k.KlassenIds);
        var zeilen = s.Zeilen(k);
        Assert.Contains(zeilen, v => v.VertreterId == s.B.Id);
        // die Zeile der anderen Lehrkraft findet regulär statt (eigener Block neben der Prüfung): weder zweite Aufsicht noch Entfall
        Assert.DoesNotContain(zeilen, v => v.VertreterId == s.A.Id || v.LehrerId == s.A.Id);
        Assert.DoesNotContain(s.D.Vertretungen, v => v.Datum == s.Tag && v.UnterrichtId == s.U.Id && v.IstEntfall);
        var p = UntPlanWebExport.PaketErstellen(s.D, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        var tag = p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd"));
        Assert.DoesNotContain(tag.Stunden, x => x.Stunde == 3 && x.Klausur == k.Id && x.Lehrer.Contains("AA"));
        // abwesend: die Zeile der anderen Lehrkraft wird wie jeder Unterricht vertreten (offen), die Prüfung bleibt bei der Aufsicht
        s.Abwesend(s.A);
        Assert.DoesNotContain(s.Zeilen(k), v => v.LehrerId == s.A.Id);
        Assert.Contains(s.D.Vertretungen, v => v.Datum == s.Tag && v.UnterrichtId == s.U.Id && v.LehrerId == s.A.Id && v.KlausurId is null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Gesperrter_Klausurraum_ergibt_offene_Raumvertretung(bool veranstaltung)
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R2);
        if (veranstaltung)
            s.D.Veranstaltungen.Add(new Veranstaltung { Id = s.D.NeueId(), Text = "Infotag", Von = s.Tag, Bis = s.Tag, StundeVon = 3, StundeBis = 3, RaumIds = { s.R2.Id } });
        else
            s.D.Abwesenheiten.Add(new Abwesenheit { Id = s.D.NeueId(), Art = AbwesenheitsArt.Raum, ElementId = s.R2.Id, Von = s.Tag, Bis = s.Tag });
        Vertretungen.Aktualisieren(s.D, s.Tag);
        var z = Assert.Single(s.Zeilen(k));
        Assert.True(z.RaumGesperrt);
        Assert.Null(z.VertretungsraumId);
        Assert.True(z.RaumOffen);
        Assert.Contains(Vertretungsplan.Zeilen(s.D, s.Tag), x => x.Id == z.Id);
        Assert.DoesNotContain(Tagesplan.Berechnen(s.D, s.Tag).Stunde(3), e => e.Vertretung?.KlausurId == k.Id && e.RaumIds.Contains(s.R2.Id));
        // Ersatzraum am Desktop: gilt für die Prüfung, die Raumvertretung ist erledigt
        Raumvertretungen.Zuordnen(s.D, z, s.R3.Id, false, RaumKollisionsLoesung.MitKollision, "test");
        Vertretungen.Aktualisieren(s.D, s.Tag);
        z = Assert.Single(s.Zeilen(k));
        Assert.Equal(new[] { s.R3.Id }, k.RaumIds);
        Assert.Equal(s.R3.Id, z.VertretungsraumId);
        Assert.False(z.RaumOffen);
    }

    [Fact]
    public void Freigegebener_Klausurraum_kehrt_zurueck()
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R2);
        s.D.Abwesenheiten.Add(new Abwesenheit { Id = s.D.NeueId(), Art = AbwesenheitsArt.Raum, ElementId = s.R2.Id, Von = s.Tag, Bis = s.Tag });
        Vertretungen.Aktualisieren(s.D, s.Tag);
        // bearbeitet (z. B. Text), dann Raumabsenz gelöscht: wieder der Raum der Prüfung
        var z = Assert.Single(s.Zeilen(k));
        z.Bearbeitet = true;
        s.D.Abwesenheiten.Clear();
        Vertretungen.Aktualisieren(s.D, s.Tag);
        z = Assert.Single(s.Zeilen(k));
        Assert.False(z.RaumGesperrt);
        Assert.Equal(s.R2.Id, z.VertretungsraumId);
    }

    [Fact]
    public void Kranke_Aufsicht_ohne_eigenen_Unterricht_wird_offen_und_Vertretung_bleibt()
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R1, s.B);
        Assert.Contains(s.Zeilen(k), v => v.VertreterId == s.B.Id && v.UnterrichtId is null);
        s.Abwesend(s.B);
        var z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Assert.True(z.KlausuraufsichtOffen);
        Assert.Equal(s.B.Id, z.LehrerId);
        // Vertretung eintragen: bleibt beim nächsten Abgleich dieselbe Zeile
        Vertretungen.VertreterSetzen(s.D, z, s.C.Id, false, "test");
        Vertretungen.Aktualisieren(s.D, s.Tag);
        z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Assert.Equal(s.C.Id, z.VertreterId);
        // die Vertretung wird krank: die Aufsicht ist wieder offen
        s.Abwesend(s.C);
        z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Assert.Null(z.VertreterId);
        Assert.True(z.KlausuraufsichtOffen);
        Assert.Contains(Vertretungsplan.Zeilen(s.D, s.Tag), x => x.Id == z.Id);
    }

    [Fact]
    public void Aufsicht_direkt_ersetzt_bleibt_beim_Abgleich_und_wird_bei_Krankheit_offen()
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R1, s.B);
        var z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Vertretungen.VertreterSetzen(s.D, z, s.C.Id, false, "test");
        Vertretungen.Aktualisieren(s.D, s.Tag);
        z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Assert.Equal((s.C.Id, s.B.Id), (z.VertreterId!.Value, z.LehrerId!.Value));
        s.Abwesend(s.C);
        z = Assert.Single(s.Zeilen(k), v => v.UnterrichtId is null);
        Assert.True(z.KlausuraufsichtOffen);
    }

    [Fact]
    public void Kranke_Vertretung_in_der_eigenen_Stunde_und_bearbeitete_Zeile_werden_offen()
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R1);
        var z = Assert.Single(s.Zeilen(k));
        Assert.Equal(s.U.Id, z.UnterrichtId);
        // Raumänderung am Desktop macht die Zeile bearbeitet – trotzdem wird sie bei Krankheit der Aufsicht offen
        Raumvertretungen.Zuordnen(s.D, z, s.R3.Id, false, RaumKollisionsLoesung.MitKollision, "test");
        s.Abwesend(s.A);
        z = Assert.Single(s.Zeilen(k));
        Assert.True(z.KlausuraufsichtOffen);
        Assert.Equal(s.R3.Id, z.VertretungsraumId);
        // wieder gesund: die Aufsicht führt sie wieder selbst
        s.Gesund(s.A);
        z = Assert.Single(s.Zeilen(k));
        Assert.Equal(s.A.Id, z.VertreterId);
        // Vertretung eingetragen, die dann krank wird: wieder offen
        s.Abwesend(s.A);
        Vertretungen.VertreterSetzen(s.D, Assert.Single(s.Zeilen(k)), s.C.Id, false, "test");
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.Equal(s.C.Id, Assert.Single(s.Zeilen(k)).VertreterId);
        s.Abwesend(s.C);
        Assert.True(Assert.Single(s.Zeilen(k)).KlausuraufsichtOffen);
    }

    [Fact]
    public void Raumaenderung_am_Desktop_ersetzt_den_Raum_aus_dem_Web()
    {
        var s = new Schule();
        var k = s.Pruefung(s.A, s.K1, s.R2, s.B);
        Assert.Equal(2, s.Zeilen(k).Count);
        // Raum an einer der beiden Prüfungszeilen ersetzt: gilt für die ganze Prüfung
        Raumvertretungen.Zuordnen(s.D, s.Zeilen(k).First(v => v.UnterrichtId is null), s.R3.Id, false, RaumKollisionsLoesung.MitKollision, "test");
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.Equal(new[] { s.R3.Id }, k.RaumIds);
        Assert.All(s.Zeilen(k), v => Assert.Equal((int?)s.R3.Id, v.VertretungsraumId));
        Assert.All(s.Zeilen(k), v => Assert.Empty(v.ZusatzraumIds));
        // im Paket nirgends mehr der Raum aus UntPlanWeb
        var p = UntPlanWebExport.PaketErstellen(s.D, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        var stunden = p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd")).Stunden.Where(x => x.Klausur == k.Id && x.Status != "entfall").ToList();
        Assert.NotEmpty(stunden);
        Assert.All(stunden, x => Assert.Equal(new[] { "R3" }, x.Raeume));
        Assert.Equal(new[] { "R3" }, Assert.Single(p.Termine, t => t.Art == "klausur").Raeume);
        // derselbe Import noch einmal ändert nichts; eine in UntPlanWeb geänderte Prüfung bringt ihre neuen Räume mit
        var m = s.D.Einstellungen.Portal.StplAenderungen.Single().Meldung;
        StundenplanAenderungen.Uebernehmen(s.D, StundenplanAenderungen.Analysieren(s.D, new[] { m }, s.Tag.AddDays(-1), s.Tag.AddDays(1), false), "test");
        Assert.Equal(new[] { s.R3.Id }, k.RaumIds);
        var neu = m with { Raeume = new List<string> { "R1" } };
        StundenplanAenderungen.Uebernehmen(s.D, StundenplanAenderungen.Analysieren(s.D, new[] { neu }, s.Tag.AddDays(-1), s.Tag.AddDays(1), false), "test");
        Assert.Equal(new[] { s.R1.Id }, k.RaumIds);
        Assert.All(s.Zeilen(k), v => Assert.Equal((int?)s.R1.Id, v.VertretungsraumId));
    }
}
