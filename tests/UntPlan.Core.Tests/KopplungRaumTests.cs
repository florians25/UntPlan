using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Gekoppelter Unterricht (mehrere Kopplungszeilen): ein gemeinsamer Raum gilt für alle Zeilen (Pläne, Raumsperre, Raumänderung,
/// Export); Raumänderungen aus UntPlanWeb gelten für den ganzen Unterricht; Veranstaltung mit nur einem offenen Platz bleibt in der Liste.
/// </summary>
public class KopplungRaumTests
{
    /// <summary>Unterricht mit zwei Kopplungszeilen (zwei Lehrkräfte, zwei Klassen) an einem für alle freien Termin.</summary>
    private static (Schuldatei d, DateOnly tag, Unterricht u, Planstunde p, int stunde) Kopplung(params int?[] raeume)
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var wt = Kalender.TagIndex(d, tag);
        var ix = new DatenIndex(d);
        bool Frei(int s, Func<Unterricht, bool> belegt) => !d.Stundenplan.Any(p => p.Tag == wt && p.Stunde == s && ix.Unterrichte.TryGetValue(p.UnterrichtId, out var o) && belegt(o));
        foreach (var s in Enumerable.Range(1, d.Zeitraster.StundenProTag).Where(s => d.Zeitraster.Verfuegbar(wt, s)))
        {
            var lehrer = d.Lehrer.Where(l => Frei(s, o => o.LehrerIds.Contains(l.Id))).Take(2).ToList();
            var klassen = d.Klassen.Where(k => Frei(s, o => o.KlassenIds.Contains(k.Id))).Take(2).ToList();
            var freieRaeume = d.Raeume.Where(r => !d.Stundenplan.Any(p => p.Tag == wt && p.Stunde == s && p.Raeume.Contains(r.Id))).ToList();
            if (lehrer.Count < 2 || klassen.Count < 2 || freieRaeume.Count < 4) continue;
            var fach = d.Faecher.First(f => !f.Bereitschaft && !f.KeineVertretung).Id;
            var u = new Unterricht
            {
                Id = d.NeueId(), Wochenstunden = 1,
                Zeilen = { new Kopplungszeile { LehrerId = lehrer[0].Id, FachId = fach, KlassenIds = { klassen[0].Id } }, new Kopplungszeile { LehrerId = lehrer[1].Id, FachId = fach, KlassenIds = { klassen[1].Id } } },
            };
            d.Unterrichte.Add(u);
            var p = new Planstunde { UnterrichtId = u.Id, Tag = wt, Stunde = s, Raeume = raeume.Select((r, i) => r ?? freieRaeume[i].Id).Cast<int?>().ToList() };
            d.Stundenplan.Add(p);
            return (d, tag, u, p, s);
        }
        throw new InvalidOperationException("Kein freier Termin für die Kopplung.");
    }

    private static List<TagesEintrag> Zeilen(Schuldatei d, DateOnly tag, Unterricht u, int stunde) =>
        Tagesplan.Berechnen(d, tag).Stunde(stunde).Where(e => e.Unterricht?.Id == u.Id).OrderBy(e => e.Regel!.ZeilenIndex).ToList();

    [Fact]
    public void GemeinsamerRaumGiltFuerAlleZeilen()
    {
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        Assert.Single(p.Raeume);
        Assert.Equal(r, p.RaumFuerZeile(1));
        var zeilen = Zeilen(d, tag, u, s);
        Assert.Equal(2, zeilen.Count);
        Assert.All(zeilen, e => Assert.Contains(r, e.RaumIds));
        // Laden: Raumliste wird mit dem gemeinsamen Raum aufgefüllt
        p.RaeumeErweitern(2);
        Assert.Equal(new int?[] { r, r }, p.Raeume);
        // Export: Raum für beide Zeilen (Pläne der Klassen bzw. Lehrkräfte)
        var paket = UntPlanWebExport.PaketErstellen(d, tag);
        var raum = d.Raeume.First(x => x.Id == r).Kurzname;
        var web = paket.Tage.Single(t => t.Datum == tag.ToString("yyyy-MM-dd")).Stunden.Where(x => x.Unterricht == u.Id).ToList();
        Assert.Equal(2, web.Count);
        Assert.All(web, x => Assert.Contains(raum, x.Raeume));
    }

    [Fact]
    public void RaumsperreTrifftAlleZeilen()
    {
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Raum, ElementId = r, Von = tag, Bis = tag });
        Vertretungen.Aktualisieren(d, tag);
        var vs = d.Vertretungen.Where(v => v.Datum == tag && v.UnterrichtId == u.Id && v.Stunde == s).ToList();
        Assert.Equal(new[] { 0, 1 }, vs.Select(v => v.ZeilenIndex).OrderBy(x => x));
        Assert.All(vs, v => Assert.Equal(VertretungsArt.Raumvertretung, v.Art));
    }

    [Fact]
    public void RaumaenderungJeZeileUndFuerAlleZeilen()
    {
        // gemeinsamer Raum: wie im Vorbild zieht die ganze Kopplung mit um – jede Zeile bekommt dieselbe Raumvertretung (die
        // Vertretungsliste fasst sie zu einer Zeile mit allen Klassen zusammen)
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var tp = Tagesplan.Berechnen(d, tag);
        var neu = d.Raeume.First(x => x.Id != r && !tp.Stunde(s).Any(e => e.RaumIds.Contains(x.Id))).Id;
        var vs = Raumvertretungen.Zuordnen(d, u.Id, 0, tag, new[] { s }, neu, false, RaumKollisionsLoesung.MitKollision);
        Assert.Equal(new[] { 0, 1 }, vs.Select(v => v.ZeilenIndex).OrderBy(x => x));
        Assert.All(vs, v => Assert.Equal((VertretungsArt.Raumvertretung, (int?)neu), (v.Art, v.VertretungsraumId)));
        var z = Zeilen(d, tag, u, s);
        Assert.Equal(new[] { neu }, z[0].RaumIds);
        Assert.Equal(new[] { neu }, z[1].RaumIds);
        Raumvertretungen.Zuordnen(d, u.Id, 1, tag, new[] { s }, neu, false, RaumKollisionsLoesung.MitKollision);
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Equal(new[] { neu }, e.RaumIds));
        // getrennte Räume: nur die geänderte Zeile zieht um
        var (d2, tag2, u2, p2, s2) = Kopplung(null, null);
        var tp2 = Tagesplan.Berechnen(d2, tag2);
        var neu2 = d2.Raeume.First(x => !tp2.Stunde(s2).Any(e => e.RaumIds.Contains(x.Id))).Id;
        Raumvertretungen.Zuordnen(d2, u2.Id, 0, tag2, new[] { s2 }, neu2, false, RaumKollisionsLoesung.MitKollision);
        var z2 = Zeilen(d2, tag2, u2, s2);
        Assert.Equal(new[] { neu2 }, z2[0].RaumIds);
        Assert.Equal(new[] { p2.Raeume[1]!.Value }, z2[1].RaumIds);
    }

    [Fact]
    public void GeloeschterRaumGiltFuerDieGanzeKopplung()
    {
        // Raum einer Kopplungszeile gelöscht („???“): alle Zeilen im gemeinsamen Raum verlieren ihn – auch in älteren Dateien,
        // in denen nur eine Zeile die Raumvertretung hat
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var vs = Raumvertretungen.Zuordnen(d, u.Id, 0, tag, new[] { s }, null, false, RaumKollisionsLoesung.MitKollision);
        Assert.Equal(2, vs.Count);
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Empty(e.RaumIds));
        d.Vertretungen.RemoveAll(v => v.UnterrichtId == u.Id && v.ZeilenIndex == 1);
        Assert.Equal(new[] { r }, Zeilen(d, tag, u, s)[1].RaumIds);
        Vertretungen.Aktualisieren(d, tag);
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Empty(e.RaumIds));
    }

    [Fact]
    public void ParalleleUnterrichteDerselbenLehrkraftZiehenGemeinsamUm()
    {
        // ET13 und INF13/ING13 als zwei Unterrichte derselben Lehrkraft im selben Fach und Raum (eine Karte im Web): eine
        // Raumänderung des einen nimmt den anderen mit; auch ältere Dateien mit nur einer Raumvertretung gleichen sich an
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var zweite = u.Zeilen[1];
        u.Zeilen.RemoveAt(1);
        zweite.LehrerId = u.Zeilen[0].LehrerId;
        var u2 = new Unterricht { Id = d.NeueId(), Wochenstunden = 1, Zeilen = { zweite } };
        d.Unterrichte.Add(u2);
        d.Stundenplan.Add(new Planstunde { UnterrichtId = u2.Id, Tag = p.Tag, Stunde = s, Raeume = new List<int?> { r } });
        var tp = Tagesplan.Berechnen(d, tag);
        var neu = d.Raeume.First(x => x.Id != r && !tp.Stunde(s).Any(e => e.RaumIds.Contains(x.Id))).Id;
        var vs = Raumvertretungen.Zuordnen(d, u.Id, 0, tag, new[] { s }, neu, false, RaumKollisionsLoesung.MitKollision);
        Assert.Equal(new[] { u.Id, u2.Id }.Order(), vs.Select(v => v.UnterrichtId!.Value).Order());
        Assert.All(Tagesplan.Berechnen(d, tag).Stunde(s).Where(e => e.Unterricht?.Id == u.Id || e.Unterricht?.Id == u2.Id), e => Assert.Equal(new[] { neu }, e.RaumIds));
        // ältere Datei: nur die Raumvertretung des ersten Unterrichts – der Abgleich nimmt den zweiten mit
        d.Vertretungen.RemoveAll(v => v.UnterrichtId == u2.Id);
        Vertretungen.Aktualisieren(d, tag);
        Assert.Contains(d.Vertretungen, v => v.UnterrichtId == u2.Id && v.Stunde == s && v.VertretungsraumId == neu);
    }

    [Fact]
    public void AlteRaumvertretungEinerZeileZiehtBeimAbgleichDieKopplungNach()
    {
        // ältere Datei: nur die erste Kopplungszeile hat eine Raumvertretung, die zweite sitzt noch im gemeinsamen Raum
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var tp = Tagesplan.Berechnen(d, tag);
        var neu = d.Raeume.First(x => x.Id != r && !tp.Stunde(s).Any(e => e.RaumIds.Contains(x.Id))).Id;
        var z0 = u.Zeilen[0];
        d.Vertretungen.Add(new Vertretung
        {
            Id = d.NeueId(), Datum = tag, Stunde = s, UnterrichtId = u.Id, ZeilenIndex = 0, LehrerId = z0.LehrerId, VertreterId = z0.LehrerId, FachId = z0.FachId,
            KlassenIds = z0.KlassenIds.ToList(), RaumId = r, VertretungsraumId = neu, Art = VertretungsArt.Raumvertretung, Quelle = VertretungsQuelle.Manuell, Bearbeitet = true,
        });
        Assert.Equal(new[] { r }, Zeilen(d, tag, u, s)[1].RaumIds);
        Vertretungen.Aktualisieren(d, tag);
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Equal(new[] { neu }, e.RaumIds));
        Assert.Equal(2, d.Vertretungen.Count(v => v.Datum == tag && v.UnterrichtId == u.Id && v.Stunde == s && v.Art == VertretungsArt.Raumvertretung));
        // erneuter Abgleich legt nichts doppelt an
        Vertretungen.Aktualisieren(d, tag);
        Assert.Equal(2, d.Vertretungen.Count(v => v.Datum == tag && v.UnterrichtId == u.Id && v.Stunde == s));
    }

    private static WebRueckmeldung Meldung(Schuldatei d, DateOnly tag, int stunde, Unterricht u, IEnumerable<int> klassen, IEnumerable<int> raeume, bool mitNummer) => new()
    {
        Id = "rb-" + Guid.NewGuid().ToString("N")[..6], Typ = WebRueckmeldungsTypen.Raumbuchung, Absender = "Web", Lehrer = d.Lehrer.First(l => l.Id == u.Zeilen[0].LehrerId).Kurzname,
        Von = tag.ToString("yyyy-MM-dd"), StundeVon = stunde, StundeBis = stunde, UnterrichtNr = mitNummer ? u.Id : null,
        Klassen = klassen.Select(k => d.Klassen.First(x => x.Id == k).Kurzname).ToList(), Raeume = raeume.Select(r => d.Raeume.First(x => x.Id == r).Kurzname).ToList(),
    };

    [Fact]
    public void RaumaenderungAusDemWebGiltFuerDenGanzenUnterricht()
    {
        var (d, tag, u, p, s) = Kopplung(null, null);
        var (r0, r1) = (p.Raeume[0]!.Value, p.Raeume[1]!.Value);
        var tp = Tagesplan.Berechnen(d, tag);
        var neu = d.Raeume.First(x => !tp.Stunde(s).Any(e => e.RaumIds.Contains(x.Id))).Id;
        // Web: Klassen einer Zeile, vollständige Raumliste (Raum der Zeile 2 gestrichen, neuer Raum dazu)
        var m = Meldung(d, tag, s, u, u.Zeilen[0].KlassenIds, new[] { r0, neu }, true);
        var analyse = StundenplanAenderungen.Analysieren(d, new[] { m }, tag, tag, false);
        Assert.Equal(StplAenderungsArt.Unterricht, Assert.Single(analyse).Art);
        var (ok, nein) = StundenplanAenderungen.Uebernehmen(d, analyse, "test");
        Assert.Empty(nein);
        var z = Zeilen(d, tag, u, s);
        Assert.Equal(new[] { r0 }, z[0].RaumIds);
        Assert.Equal(new[] { neu }, z[1].RaumIds);
    }

    [Fact]
    public void KlassenUeberMehrereZeilenFindenDenUnterricht()
    {
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var tp = Tagesplan.Berechnen(d, tag);
        var neu = d.Raeume.First(x => x.Id != r && !tp.Stunde(s).Any(e => e.RaumIds.Contains(x.Id))).Id;
        // Klassen beider Zeilen, ohne Unterrichtsnummer: keine Aktivität (Sondereinsatz), sondern Raumänderung des Unterrichts
        var m = Meldung(d, tag, s, u, u.KlassenIds, new[] { neu }, false);
        var a = Assert.Single(StundenplanAenderungen.Analysieren(d, new[] { m }, tag, tag, false));
        Assert.Equal(StplAenderungsArt.Unterricht, a.Art);
        Assert.Equal(u.Id, a.UnterrichtId);
        StundenplanAenderungen.Uebernehmen(d, new[] { a }, "test");
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Equal(new[] { neu }, e.RaumIds));
        Assert.DoesNotContain(d.Vertretungen, v => v.Art == VertretungsArt.Sondereinsatz && v.WebId == m.Id);
    }

    [Fact]
    public void VeranstaltungNurMitOffenemPlatzBleibtInDerListe()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var lehrer = d.Lehrer[0].Id;
        var va = new Veranstaltung { Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = 1, StundeBis = 2, KlassenIds = { d.Klassen[0].Id }, LehrerIds = { lehrer }, Text = "Wandertag" };
        d.Veranstaltungen.Add(va);
        Vertretungen.Aktualisieren(d, tag);
        // einzige Lehrkraft fällt aus, kein Ersatz
        var abw = AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = lehrer, Von = tag, Bis = tag } }, Array.Empty<Abwesenheit>()).Single();
        VeranstaltungsLogik.LehrerEntfernen(d, va.Id, lehrer, new[] { tag }, abw.Id);
        Assert.Empty(va.LehrerAm(tag));
        var ids = d.Vertretungen.Where(v => v.Datum == tag && v.VeranstaltungId == va.Id && v.Art == VertretungsArt.Veranstaltung).Select(v => v.Id).ToHashSet();
        Assert.NotEmpty(ids);
        var zeilen = Vertretungsplan.Zeilen(d, tag).Where(z => ids.Contains(z.Id) || z.VeranstaltungId == va.Id && z.Art == Vertretungsplan.ArtText(d, VertretungsArt.Veranstaltung)).ToList();
        Assert.NotEmpty(zeilen);
        Assert.All(zeilen, z => Assert.Equal("", z.Vertreter));
    }

    /// <summary>Doppelstunde: eine Stunde ohne Raum bzw. mit anderem Raum ist nicht derselbe Block; ein gemeinsamer Raum gilt für alle Zeilen.</summary>
    [Fact]
    public void RaumKennungTrenntStundenOhneRaum()
    {
        var mit = new Planstunde { UnterrichtId = 1, Stunde = 1, Raeume = new() { 5 } };
        var ohne = new Planstunde { UnterrichtId = 1, Stunde = 2, Raeume = new() { null } };
        var leer = new Planstunde { UnterrichtId = 1, Stunde = 2 };
        var anderer = new Planstunde { UnterrichtId = 1, Stunde = 2, Raeume = new() { 6 } };
        Assert.NotEqual(mit.RaumKennung(1), ohne.RaumKennung(1));
        Assert.Equal(ohne.RaumKennung(1), leer.RaumKennung(1));
        Assert.NotEqual(mit.RaumKennung(1), anderer.RaumKennung(1));
        // gemeinsamer Raum einer Kopplung entspricht demselben Raum in jeder Zeile
        Assert.Equal(new Planstunde { Raeume = new() { 5 } }.RaumKennung(2), new Planstunde { Raeume = new() { 5, 5 } }.RaumKennung(2));
    }

    /// <summary>Freier Raum zur Stunde (weder Raum der Kopplung noch belegt).</summary>
    private static int FreierRaum(Schuldatei d, DateOnly tag, int stunde, params int[] ausser)
    {
        var tp = Tagesplan.Berechnen(d, tag);
        return d.Raeume.First(x => !ausser.Contains(x.Id) && !tp.Stunde(stunde).Any(e => e.RaumIds.Contains(x.Id))).Id;
    }

    /// <summary>Raumvertretungen der Kopplung zur Stunde.</summary>
    private static List<Vertretung> Raumaenderungen(Schuldatei d, DateOnly tag, Unterricht u, int stunde) =>
        d.Vertretungen.Where(v => v.Datum == tag && v.UnterrichtId == u.Id && v.Stunde == stunde && v.Art == VertretungsArt.Raumvertretung).ToList();

    [Fact]
    public void RaumaenderungNurFuerEinenTeilDerKopplung()
    {
        // gemeinsamer Raum, nur die zweite Zeile (z. B. die E-Gruppe neben MPT) zieht um: die erste bleibt im bisherigen Raum – auch
        // nach dem Abgleich, nach Speichern und Laden (Angleichen älterer Dateien) und im Export für UntPlanWeb
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var neu = FreierRaum(d, tag, s, r);
        var vs = Raumvertretungen.Zuordnen(d, u.Id, 1, tag, new[] { s }, neu, false, RaumKollisionsLoesung.MitKollision, nurZeile: true);
        var v = Assert.Single(vs);
        Assert.Equal((1, (int?)neu, true), (v.ZeilenIndex, v.VertretungsraumId, v.RaumNurZeile));
        void Pruefen(Schuldatei x)
        {
            var z = Zeilen(x, tag, u, s);
            Assert.Equal(new[] { r }, z[0].RaumIds);
            Assert.Equal(new[] { neu }, z[1].RaumIds);
            Assert.Equal(1, Assert.Single(Raumaenderungen(x, tag, u, s)).ZeilenIndex);
        }
        Pruefen(d);
        Vertretungen.Aktualisieren(d, tag);
        Raumvertretungen.KopplungAngleichen(d, tag);
        Pruefen(d);
        // Speichern und Laden: das Kennzeichen bleibt, das Angleichen älterer Dateien zieht die übrige Kopplung nicht nach
        var geladen = System.Text.Json.JsonSerializer.Deserialize<Schuldatei>(System.Text.Json.JsonSerializer.Serialize(d, Dokument.JsonOptionen), Dokument.JsonOptionen)!;
        Assert.True(Assert.Single(Raumaenderungen(geladen, tag, u, s)).RaumNurZeile);
        Raumvertretungen.KopplungAngleichen(geladen, tag);
        Pruefen(geladen);
        // eigene Zeile in der Vertretungsliste (keine Zusammenfassung mit der übrigen Kopplung)
        Assert.Null(Vertretungen.KopplungsSchluessel(v));
        // erneute Raumänderung dieser Zeile (z. B. in der Vertretungsliste) bleibt beim Teil
        var neu2 = FreierRaum(d, tag, s, r, neu);
        Raumvertretungen.Zuordnen(d, v, neu2, false, RaumKollisionsLoesung.MitKollision);
        Assert.Equal(new[] { r }, Zeilen(d, tag, u, s)[0].RaumIds);
        Assert.Equal(new[] { neu2 }, Zeilen(d, tag, u, s)[1].RaumIds);
        // Export: Raumänderung nur dieser Zeile gekennzeichnet, die übrige Zeile im bisherigen Raum
        var paket = UntPlanWebExport.PaketErstellen(d, tag);
        var webTag = paket.Tage.Single(t => t.Datum == tag.ToString("yyyy-MM-dd"));
        var wv = Assert.Single(paket.Vertretungen, x => x.Id == v.Id);
        Assert.True(wv.NurZeile);
        var raum = d.Raeume.First(x => x.Id == r).Kurzname;
        Assert.Contains(webTag.Stunden, x => x.Unterricht == u.Id && x.Vertretung is null && x.Raeume.Contains(raum));
        // ausdrücklich für die ganze Kopplung: die übrige Zeile zieht wieder mit um
        Raumvertretungen.Zuordnen(d, u.Id, 1, tag, new[] { s }, neu2, false, RaumKollisionsLoesung.MitKollision, nurZeile: false);
        Assert.All(Zeilen(d, tag, u, s), e => Assert.Equal(new[] { neu2 }, e.RaumIds));
        Assert.All(Raumaenderungen(d, tag, u, s), x => Assert.False(x.RaumNurZeile));
    }

    [Fact]
    public void RaumaenderungDerPruefungszeileZiehtDieKopplungNichtMit()
    {
        // Prüfung nur der zweiten Zeile (Aufsicht = deren Lehrkraft, z. B. E neben MPT) im gemeinsamen Raum: Wird der Raum der Prüfung am
        // Desktop geändert, bleibt die erste Zeile (keine Aufsicht, eigener Block neben der Prüfung) im bisherigen Raum
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        u.Zeilen[1].FachId = d.Faecher.First(f => !f.Bereitschaft && !f.KeineVertretung && f.Id != u.Zeilen[0].FachId).Id;
        d.Klausuren.Add(new Klausur
        {
            Id = d.NeueId(), Name = "Klausur", Datum = tag, StundeVon = s, StundeBis = s, KlassenIds = u.Zeilen[1].KlassenIds.ToList(),
            LehrerIds = { u.Zeilen[1].LehrerId!.Value }, RaumIds = { r },
        });
        Vertretungen.Aktualisieren(d, tag);
        var pruefung = Assert.Single(d.Vertretungen, v => v.Datum == tag && v.Art == VertretungsArt.Klausur);
        var neu = FreierRaum(d, tag, s, r);
        Raumvertretungen.Zuordnen(d, pruefung, neu, false, RaumKollisionsLoesung.MitKollision);
        Vertretungen.Aktualisieren(d, tag);
        Assert.Empty(Raumaenderungen(d, tag, u, s));
        var mpt = Tagesplan.Berechnen(d, tag).Stunde(s).Single(e => e.Unterricht?.Id == u.Id && e.Regel?.ZeilenIndex == 0 && e.Vertretung is null);
        Assert.Equal(new[] { r }, mpt.RaumIds);
        Assert.Equal(new[] { neu }, d.Klausuren.Single().RaumIds);
    }

    [Fact]
    public void RaumaenderungAusDemWebNurFuerDenTeilEinesFachs()
    {
        // Kopplung verschiedener Fächer im gemeinsamen Raum (je Fach eine Karte im Web): Raumänderung an der Karte der zweiten Zeile mit
        // deren Fach – nur diese Zeile zieht um, die erste bleibt
        var (d, tag, u, p, s) = Kopplung((int?)null);
        var r = p.Raeume[0]!.Value;
        var fach = d.Faecher.First(f => !f.Bereitschaft && !f.KeineVertretung && f.Id != u.Zeilen[0].FachId);
        u.Zeilen[1].FachId = fach.Id;
        var neu = FreierRaum(d, tag, s, r);
        var m = Meldung(d, tag, s, u, u.Zeilen[1].KlassenIds, new[] { neu }, true) with { Fach = fach.Kurzname };
        var (ok, nein) = StundenplanAenderungen.Uebernehmen(d, StundenplanAenderungen.Analysieren(d, new[] { m }, tag, tag, false), "test");
        Assert.Empty(nein);
        var z = Zeilen(d, tag, u, s);
        Assert.Equal(new[] { r }, z[0].RaumIds);
        Assert.Equal(new[] { neu }, z[1].RaumIds);
        Assert.True(Assert.Single(Raumaenderungen(d, tag, u, s)).RaumNurZeile);
        Vertretungen.Aktualisieren(d, tag);
        Assert.Equal(new[] { r }, Zeilen(d, tag, u, s)[0].RaumIds);
        // ohne Fach (ältere Server): die Raumliste gilt wie bisher für den ganzen Unterricht
        var (d2, tag2, u2, p2, s2) = Kopplung((int?)null);
        u2.Zeilen[1].FachId = fach.Id;
        var neu2 = FreierRaum(d2, tag2, s2, p2.Raeume[0]!.Value);
        var m2 = Meldung(d2, tag2, s2, u2, u2.Zeilen[1].KlassenIds, new[] { neu2 }, true);
        Assert.Empty(StundenplanAenderungen.Uebernehmen(d2, StundenplanAenderungen.Analysieren(d2, new[] { m2 }, tag2, tag2, false), "test").Abgelehnt);
        Assert.All(Zeilen(d2, tag2, u2, s2), e => Assert.Equal(new[] { neu2 }, e.RaumIds));
    }
}
