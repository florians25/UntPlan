using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Prüfung eingetragen, danach wird für die Aufsicht nachträglich eine Veranstaltung eingetragen (die Lehrkraft nimmt teil): wie bei einer kranken
/// Aufsicht findet die Prüfung statt (die Klasse schreibt), die Aufsicht ist offen bzw. vertreten. Für den Unterricht der Prüfungsstunde entsteht
/// keine eigene Entfall- bzw. Vertretungszeile neben der Prüfung; UntPlanWeb erhält genau eine Prüfungszeile mit offener Aufsicht.
/// </summary>
public class KlausurVeranstaltungTests
{
    private sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Veranstaltung", "BK");
        public readonly Lehrer A, B, C;
        public readonly Klasse K1, K2;
        public readonly Unterricht Einzeln, Kopplung;
        public readonly Raum Ort;
        public readonly DateOnly Tag;

        public Schule()
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Faecher.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            A = new Lehrer { Id = D.NeueId(), Kurzname = "AN", Wochensoll = 25 };
            B = new Lehrer { Id = D.NeueId(), Kurzname = "BE", Wochensoll = 25 };
            C = new Lehrer { Id = D.NeueId(), Kurzname = "CE", Wochensoll = 25 };
            K1 = new Klasse { Id = D.NeueId(), Kurzname = "ET13" };
            K2 = new Klasse { Id = D.NeueId(), Kurzname = "INF13" };
            var m = new Fach { Id = D.NeueId(), Kurzname = "M" };
            var ww = new Fach { Id = D.NeueId(), Kurzname = "WW" };
            var r = Enumerable.Range(0, 3).Select(i => new Raum { Id = D.NeueId(), Kurzname = "R" + i }).ToList();
            Ort = new Raum { Id = D.NeueId(), Kurzname = "R9" };
            D.Lehrer.AddRange(new[] { A, B, C }); D.Klassen.AddRange(new[] { K1, K2 }); D.Faecher.AddRange(new[] { m, ww }); D.Raeume.AddRange(r); D.Raeume.Add(Ort);
            Einzeln = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            Einzeln.Zeilen.Add(new Kopplungszeile { LehrerId = A.Id, FachId = m.Id, KlassenIds = { K1.Id } });
            Kopplung = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            foreach (var k in new[] { K1, K2 }) Kopplung.Zeilen.Add(new Kopplungszeile { LehrerId = A.Id, FachId = ww.Id, KlassenIds = { k.Id } });
            D.Unterrichte.AddRange(new[] { Einzeln, Kopplung });
            D.Stundenplan.Add(new Planstunde { UnterrichtId = Einzeln.Id, Tag = 0, Stunde = 3, Raeume = new List<int?> { r[0].Id } });
            D.Stundenplan.Add(new Planstunde { UnterrichtId = Kopplung.Id, Tag = 0, Stunde = 5, Raeume = new List<int?> { r[1].Id, r[2].Id } });
            Tag = Kalender.Montag(Kalender.NaechsterUnterrichtstag(D, D.Einstellungen.SchuljahrVon.AddDays(21)));
            while (!Kalender.IstUnterrichtstag(D, Tag)) Tag = Tag.AddDays(7);
        }

        public Klausur Pruefung(int von, int bis, Lehrer aufsicht, params Klasse[] klassen)
        {
            var k = new Klausur { Id = D.NeueId(), Name = "Arbeit", Datum = Tag, StundeVon = von, StundeBis = bis, KlassenIds = klassen.Select(x => x.Id).ToList(), LehrerIds = { aufsicht.Id } };
            D.Klausuren.Add(k);
            Vertretungen.Aktualisieren(D, Tag);
            return k;
        }

        public Veranstaltung Veranstaltung(Lehrer l, int von = 1, int bis = 6)
        {
            var va = new Veranstaltung { Id = D.NeueId(), Text = "Projekttag", Von = Tag, Bis = Tag, StundeVon = von, StundeBis = bis, LehrerIds = { l.Id }, RaumIds = { Ort.Id } };
            D.Veranstaltungen.Add(va);
            Vertretungen.Aktualisieren(D, Tag);
            return va;
        }

        public UntPlan.Web.Contracts.WebTag Export() =>
            UntPlanWebExport.PaketErstellen(D, Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 }).Tage.Single(t => t.Datum == Tag.ToString("yyyy-MM-dd"));
    }

    /// <summary>Prüfung in der eigenen Stunde der Aufsicht (einzeln bzw. Kopplung), danach Veranstaltung der Aufsicht über die Prüfungsstunde.</summary>
    [Theory]
    [InlineData(3, false)]
    [InlineData(5, true)]
    public void Pruefung_bleibt_Aufsicht_offen_ohne_zweite_Zeile(int stunde, bool kopplung)
    {
        var s = new Schule();
        var k = kopplung ? s.Pruefung(stunde, stunde, s.A, s.K1, s.K2) : s.Pruefung(stunde, stunde, s.A, s.K1);
        var unterricht = kopplung ? s.Kopplung.Id : s.Einzeln.Id;
        var vorher = s.D.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == stunde).Select(v => (v.Art, v.UnterrichtId, v.KlausurId)).ToList();
        var va = s.Veranstaltung(s.A);
        // Prüfungszeilen wie zuvor, nur die Aufsicht ist offen; keine Entfall- bzw. Vertretungszeile wegen der Veranstaltung für diesen Unterricht
        var zeilen = s.D.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == stunde && v.VeranstaltungId is null).ToList();
        Assert.Equal(vorher, zeilen.Select(v => (v.Art, v.UnterrichtId, v.KlausurId)).ToList());
        Assert.All(zeilen, v => Assert.Equal(k.Id, v.KlausurId));
        zeilen = zeilen.Where(v => v.Art == VertretungsArt.Klausur).ToList();
        Assert.NotEmpty(zeilen);
        Assert.All(zeilen, v => { Assert.Null(v.VertreterId); Assert.Equal(s.A.Id, v.LehrerId); });
        Assert.DoesNotContain(s.D.Vertretungen, v => v.Datum == s.Tag && v.Stunde == stunde && v.UnterrichtId == unterricht && v.KlausurId != k.Id);
        // Tagesplan: die Klassen schreiben die Prüfung; die Lehrkraft ist auf der Veranstaltung
        var tp = Tagesplan.Berechnen(s.D, s.Tag);
        foreach (var kl in k.KlassenIds)
            Assert.Contains(tp.Stunde(stunde), e => e.Vertretung is { Art: VertretungsArt.Klausur } && e.KlassenIds.Contains(kl));
        Assert.Contains(s.D.Vertretungen, v => v.Datum == s.Tag && v.Stunde == stunde && v.VeranstaltungId == va.Id && v.Art == VertretungsArt.Veranstaltung && v.LehrerId == s.A.Id);
        // UntPlanWeb: eine Prüfungszeile mit offener Aufsicht (AN als bisherige Lehrkraft), der Unterricht nur als wegen der Prüfung entfallen
        var tag = s.Export();
        var pz = Assert.Single(tag.Stunden, x => x.Stunde == stunde && x.Unterricht is null && x.Klausur == k.Id);
        Assert.Empty(pz.Lehrer);
        Assert.Equal(new[] { "AN" }, pz.LehrerAlt);
        Assert.All(tag.Stunden.Where(x => x.Stunde == stunde && x.Unterricht == unterricht), x => { Assert.Equal("entfall", x.Status); Assert.Equal(k.Id, x.Klausur); });
        // Vertretung für die Aufsicht eintragen: bleibt beim nächsten Abgleich, die Veranstaltung bleibt
        foreach (var z in zeilen) { z.VertreterId = s.C.Id; z.Bearbeitet = true; }
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.All(s.D.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == stunde && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur), v => Assert.Equal(s.C.Id, v.VertreterId));
        Assert.Contains(s.D.Vertretungen, v => v.Datum == s.Tag && v.Stunde == stunde && v.VeranstaltungId == va.Id);
        pz = Assert.Single(s.Export().Stunden, x => x.Stunde == stunde && x.Unterricht is null && x.Klausur == k.Id);
        Assert.Equal(new[] { "CE" }, pz.Lehrer);
        Assert.Equal(new[] { "AN" }, pz.LehrerAlt);
    }

    /// <summary>Aufsicht ohne eigenen Unterricht in der Klasse (Unterricht einer anderen Lehrkraft entfällt wegen der Prüfung), dann Veranstaltung der Aufsicht.</summary>
    [Fact]
    public void Aufsicht_einer_anderen_Lehrkraft_bleibt_offen()
    {
        var s = new Schule();
        var k = s.Pruefung(3, 3, s.B, s.K1);
        s.Veranstaltung(s.B, 2, 4);
        var zeilen = s.D.Vertretungen.Where(v => v.Datum == s.Tag && v.Stunde == 3 && v.VeranstaltungId is null).ToList();
        var pz = Assert.Single(zeilen, v => v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur && v.LehrerId == s.B.Id);
        Assert.Null(pz.VertreterId);
        // der Unterricht von AN entfällt wegen der Prüfung (wie ohne Veranstaltung), keine offene Vertretung daneben
        Assert.All(zeilen.Where(v => v.UnterrichtId == s.Einzeln.Id), v => Assert.Equal(k.Id, v.KlausurId));
        var tag = s.Export();
        var w = Assert.Single(tag.Stunden, x => x.Stunde == 3 && x.Unterricht is null && x.Klausur == k.Id);
        Assert.Empty(w.Lehrer);
        Assert.Equal(new[] { "BE" }, w.LehrerAlt);
        Assert.DoesNotContain(tag.Stunden, x => x.Stunde == 3 && x.Unterricht == s.Einzeln.Id && x.Status != "entfall");
    }

    /// <summary>Veranstaltung außerhalb der Prüfungsstunde: die Aufsicht bleibt eingeteilt.</summary>
    [Fact]
    public void Veranstaltung_ausserhalb_der_Pruefung_aendert_nichts()
    {
        var s = new Schule();
        var k = s.Pruefung(3, 3, s.A, s.K1);
        s.Veranstaltung(s.A, 5, 6);
        var pz = Assert.Single(s.D.Vertretungen, v => v.Datum == s.Tag && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur);
        Assert.Equal(s.A.Id, pz.VertreterId);
    }

    private static Veranstaltung Klassentag(Schule s, int von, int bis, params int[] klassen) =>
        new() { Id = s.D.NeueId(), Text = "Projekttag", Von = s.Tag, Bis = s.Tag, StundeVon = von, StundeBis = bis, KlassenIds = klassen.ToList() };

    [Fact]
    public void Entscheidung_nur_fuer_neu_betroffene_Pruefungen()
    {
        var s = new Schule();
        var k = s.Pruefung(3, 4, s.A, s.K1);
        // Klasse, Kl-Teil oder Aufsicht nimmt teil, auch wenn nur eine Stunde der Prüfung überdeckt ist
        Assert.Equal(new[] { k }, Pruefungskollision.NeuBetroffen(s.D, Klassentag(s, 4, 6, s.K1.Id), null));
        var teil = Klassentag(s, 1, 99);
        teil.KlassenteilIds.Add(s.K1.Id);
        Assert.Single(Pruefungskollision.NeuBetroffen(s.D, teil, null));
        var aufsicht = Klassentag(s, 1, 99);
        aufsicht.LehrerIds.Add(s.A.Id);
        Assert.Single(Pruefungskollision.NeuBetroffen(s.D, aufsicht, null));
        // andere Stunden, andere Klasse, inaktive Prüfung: keine Frage
        Assert.Empty(Pruefungskollision.NeuBetroffen(s.D, Klassentag(s, 5, 6, s.K1.Id), null));
        Assert.Empty(Pruefungskollision.NeuBetroffen(s.D, Klassentag(s, 1, 99, s.K2.Id), null));
        // schon entschieden: nur der Text ändert sich bzw. die Aufsicht kommt hinzu
        var alt = Klassentag(s, 1, 99, s.K1.Id);
        var neu = Klassentag(s, 1, 99, s.K1.Id);
        neu.Text = "Wandertag";
        Assert.Empty(Pruefungskollision.NeuBetroffen(s.D, neu, alt));
        neu.LehrerIds.Add(s.A.Id);
        Assert.Single(Pruefungskollision.NeuBetroffen(s.D, neu, alt));
        Assert.Contains("3. bis 4. Stunde: Arbeit (Klasse ET13, Aufsicht AN)", Pruefungskollision.Beschreibung(s.D, k, neu));
        k.Aktiv = false;
        Assert.Empty(Pruefungskollision.Betroffen(s.D, neu));
    }

    [Fact]
    public void Absagen_laesst_den_Unterricht_durch_die_Veranstaltung_entfallen()
    {
        var s = new Schule();
        var k = s.Pruefung(3, 3, s.A, s.K1);
        var va = Klassentag(s, 1, 99, s.K1.Id);
        s.D.Veranstaltungen.Add(va);
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Pruefungskollision.Absagen(s.D, new[] { k.Id });
        Assert.Empty(s.D.Klausuren);
        Assert.DoesNotContain(s.D.Vertretungen, v => v.KlausurId == k.Id);
        var v = Assert.Single(s.D.Vertretungen, v => v.UnterrichtId == s.Einzeln.Id && v.Datum == s.Tag);
        Assert.Equal(va.Id, v.VeranstaltungId);
        Assert.True(v.IstEntfall);
        // Veranstaltung gelöscht: der Unterricht findet wieder statt
        s.D.Veranstaltungen.Remove(va);
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.DoesNotContain(s.D.Vertretungen, v => v.UnterrichtId == s.Einzeln.Id && v.Datum == s.Tag);
    }
}
