using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Prüfung eingetragen, danach wird die Lehrkraft der Stunde bzw. die Aufsicht krank: Die Prüfung findet weiter statt (die Klasse schreibt),
/// sie entfällt nicht. Die Aufsicht ist offen (abwesende Lehrkraft als bisherige Lehrkraft der Zeile), eine eingetragene Vertretung führt die
/// Aufsicht und bleibt beim nächsten Abgleich erhalten; UntPlanWeb erhält die Prüfung mit offener bzw. vertretener Aufsicht.
/// </summary>
public class KlausurAbwesenheitTests
{
    private sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Abwesenheit", "BK");
        public readonly Lehrer A, B;
        public readonly Klasse K1, K2;
        public readonly Unterricht Einzeln, Kopplung;
        public readonly DateOnly Tag;

        public Schule()
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Faecher.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            A = new Lehrer { Id = D.NeueId(), Kurzname = "AN", Wochensoll = 25 };
            B = new Lehrer { Id = D.NeueId(), Kurzname = "BE", Wochensoll = 25 };
            K1 = new Klasse { Id = D.NeueId(), Kurzname = "ET13" };
            K2 = new Klasse { Id = D.NeueId(), Kurzname = "INF13" };
            var m = new Fach { Id = D.NeueId(), Kurzname = "M" };
            var ww = new Fach { Id = D.NeueId(), Kurzname = "WW" };
            var r = Enumerable.Range(0, 3).Select(i => new Raum { Id = D.NeueId(), Kurzname = "R" + i }).ToList();
            D.Lehrer.AddRange(new[] { A, B }); D.Klassen.AddRange(new[] { K1, K2 }); D.Faecher.AddRange(new[] { m, ww }); D.Raeume.AddRange(r);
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

        public Klausur Pruefung(int stunde, params Klasse[] klassen)
        {
            var k = new Klausur { Id = D.NeueId(), Name = "Arbeit", Datum = Tag, StundeVon = stunde, StundeBis = stunde, KlassenIds = klassen.Select(x => x.Id).ToList(), LehrerIds = { A.Id } };
            D.Klausuren.Add(k);
            Vertretungen.Aktualisieren(D, Tag);
            return k;
        }

        public void Krank()
        {
            D.Abwesenheiten.Add(new Abwesenheit { Id = D.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = A.Id, Von = Tag, Bis = Tag });
            Vertretungen.Aktualisieren(D, Tag);
        }

        /// <summary>Die Prüfung findet in der Stunde für alle ihre Klassen statt (Prüfungszeile im tagesaktuellen Plan), nichts entfällt ohne Prüfung.</summary>
        public void PruefungFindetStatt(Klausur k, int stunde, int? aufsicht)
        {
            var zeilen = D.Vertretungen.Where(v => v.Datum == Tag && v.Stunde == stunde && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur).ToList();
            Assert.NotEmpty(zeilen);
            Assert.All(zeilen, v => Assert.Equal(aufsicht, v.VertreterId));
            Assert.All(zeilen, v => Assert.Equal(A.Id, v.LehrerId));
            var tp = Tagesplan.Berechnen(D, Tag);
            foreach (var kl in k.KlassenIds)
                Assert.Contains(tp.Stunde(stunde), e => e.Vertretung is { Art: VertretungsArt.Klausur } && e.KlassenIds.Contains(kl));
            Assert.DoesNotContain(D.Vertretungen, v => v.Datum == Tag && v.Stunde == stunde && v.Text == "Klausuraufsicht");
        }
    }

    [Fact]
    public void Pruefung_bleibt_bei_kranker_Lehrkraft_Aufsicht_offen_dann_vertreten()
    {
        var s = new Schule();
        var k = s.Pruefung(3, s.K1);
        s.Krank();
        s.PruefungFindetStatt(k, 3, null);
        // Vertretung eintragen: führt die Aufsicht, bleibt beim nächsten Abgleich
        var z = s.D.Vertretungen.Single(v => v.Datum == s.Tag && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur);
        z.VertreterId = s.B.Id;
        z.Bearbeitet = true;
        Vertretungen.Aktualisieren(s.D, s.Tag);
        s.PruefungFindetStatt(k, 3, s.B.Id);
        // UntPlanWeb: Prüfungszeile mit der Vertretung, bisherige Aufsicht als durchgestrichene Lehrkraft
        var p = UntPlanWebExport.PaketErstellen(s.D, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        var tag = p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd"));
        var pz = Assert.Single(tag.Stunden, x => x.Stunde == 3 && x.Unterricht is null && x.Klausur == k.Id);
        Assert.Equal(new[] { "BE" }, pz.Lehrer);
        Assert.Equal(new[] { "AN" }, pz.LehrerAlt);
        var wv = Assert.Single(p.Vertretungen, v => v.Id == pz.Vertretung);
        Assert.Equal("AN", wv.Lehrer);
        Assert.Equal("BE", wv.Vertreter);
        // wieder gesund (Absenz gelöscht): die Vertretung bleibt eingetragen, solange sie bearbeitet ist
        s.D.Abwesenheiten.Clear();
        Vertretungen.Aktualisieren(s.D, s.Tag);
        Assert.Contains(s.D.Vertretungen, v => v.Datum == s.Tag && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur);
    }

    [Fact]
    public void Pruefung_in_Kopplung_bleibt_bei_kranker_Lehrkraft()
    {
        var s = new Schule();
        var k = s.Pruefung(5, s.K1, s.K2);
        s.Krank();
        s.PruefungFindetStatt(k, 5, null);
        // Export: Prüfungszeile mit offener Aufsicht (AN durchgestrichen), jede Klasse der Kopplung hat die Prüfung
        var p = UntPlanWebExport.PaketErstellen(s.D, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        var tag = p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd"));
        foreach (var kl in new[] { "ET13", "INF13" })
            Assert.All(tag.Stunden.Where(x => x.Stunde == 5 && x.Klassen.Contains(kl)), x => Assert.NotNull(x.Klausur));
        Assert.Contains(tag.Stunden, x => x.Stunde == 5 && x.Unterricht is null && x.Klausur == k.Id && x.Lehrer.Count == 0 && x.LehrerAlt.SequenceEqual(new[] { "AN" }));
    }

    [Fact]
    public void Ohne_Abwesenheit_unveraendert()
    {
        var s = new Schule();
        var k = s.Pruefung(3, s.K1);
        s.PruefungFindetStatt(k, 3, s.A.Id);
        var p = UntPlanWebExport.PaketErstellen(s.D, s.Tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        var pz = Assert.Single(p.Tage.Single(t => t.Datum == s.Tag.ToString("yyyy-MM-dd")).Stunden, x => x.Stunde == 3 && x.Unterricht is null && x.Klausur == k.Id);
        Assert.Empty(pz.LehrerAlt);
    }
}
