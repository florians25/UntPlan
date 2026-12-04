using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Regeln, die im Code als Verhalten nach Handbuch bzw. Vorbild beschrieben sind, gegen das tatsächliche Verhalten geprüft
/// (je Regel ein Szenario mit der Beispielschule).
/// </summary>
public class HandbuchregelnTests
{
    private static (Schuldatei D, DateOnly Tag) Schule()
    {
        var d = Testdaten.Verplant();
        return (d, Testdaten.Unterrichtstag(d));
    }

    private static Vertretung OffeneVertretung(Schuldatei d, DateOnly tag)
    {
        var l = d.Lehrer.OrderByDescending(x => Tagesplan.Berechnen(d, tag).VonLehrer(x.Id).Count(e => e.Findetstatt)).First();
        AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = l.Id, Von = tag, Bis = tag } }, Array.Empty<Abwesenheit>());
        return d.Vertretungen.First(v => v.Datum == tag && v.Offen && v.Art == VertretungsArt.Vertretung);
    }

    [Fact]
    public void Zeitwunsch_minus3_steht_im_Vorschlag_am_Ende()
    {
        // Vertretungsvorschlag: Zeitwunsch −3 (gesperrt) wie im Vorbild ans Ende der Liste
        var (d, tag) = Schule();
        var v = OffeneVertretung(d, tag);
        var vorher = VertretungsVorschlag.Berechnen(d, v);
        Assert.True(vorher.Count >= 3);
        var gesperrt = vorher[0].Lehrer;
        gesperrt.Zeitwuensche.Set(Kalender.TagIndex(d, tag), v.Stunde, -3);
        var nachher = VertretungsVorschlag.Berechnen(d, v);
        var pos = nachher.FindIndex(k => k.Lehrer.Id == gesperrt.Id);
        Assert.True(pos < 0 || nachher.Skip(pos + 1).All(k => k.Lehrer.Zeitwuensche.Get(Kalender.TagIndex(d, tag), v.Stunde) <= -3),
            $"gesperrte Lehrkraft an Stelle {pos + 1} von {nachher.Count}");
    }

    [Fact]
    public void Entfallene_Stunde_laesst_sich_verlegen_ohne_zweite_Zeile()
    {
        // Entfallene Unterrichtsstunde (Entfall ohne Verlegung) lässt sich wie im Vorbild verlegen: ihr Entfall wird zum Ursprung
        var (d, tag) = Schule();
        var tp = Tagesplan.Berechnen(d, tag);
        foreach (var e in tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null).OrderBy(x => x.Stunde))
        {
            var probe = Dokument.Klonen(d);
            Vertretungen.Entfallen(probe, e.Regel!.Unterricht.Id, e.Regel.ZeilenIndex, tag, e.Stunde);
            var entfall = probe.Vertretungen.Single(v => v.Datum == tag && v.Stunde == e.Stunde && v.UnterrichtId == e.Regel.Unterricht.Id && v.ZeilenIndex == e.Regel.ZeilenIndex);
            for (var zs = 1; zs <= probe.Zeitraster.StundenProTag; zs++)
            {
                if (zs == e.Stunde) continue;
                var a = Tagesverlegung.Analysieren(probe, tag, e.Stunde, e.Regel.Unterricht.Id, e.Regel.ZeilenIndex, 1, tag, zs);
                if (a.Kollision || a.LehrerAbwesend || a.Schritte.Count == 0) continue;
                Tagesverlegung.Ausfuehren(probe, a, VerlegeModus.Verlegen);
                var amUrsprung = probe.Vertretungen.Where(v => v.Datum == tag && v.Stunde == e.Stunde && v.UnterrichtId == e.Regel.Unterricht.Id && v.ZeilenIndex == e.Regel.ZeilenIndex).ToList();
                var u = Assert.Single(amUrsprung);
                Assert.Equal(entfall.Id, u.Id);
                Assert.Equal(tag, u.NachDatum);
                Assert.Equal(zs, u.NachStunde);
                Assert.Single(probe.Vertretungen, v => v.Datum == tag && v.Stunde == zs && v.UnterrichtId == e.Regel.Unterricht.Id && v.VonDatum == tag);
                return;
            }
        }
        Assert.Fail("keine verlegbare Stunde in der Beispielschule");
    }

    [Fact]
    public void Verlegte_Stunde_fuellt_die_Luecke_einer_kranken_Lehrkraft()
    {
        // Lücke durch eine kranke Lehrkraft behindert eine Verlegung nicht: die Klasse bekommt die verlegte Stunde statt einer Vertretung
        var (d, tag) = Schule();
        var v = OffeneVertretung(d, tag);
        var klassen = v.KlassenIds.ToHashSet();
        var tp = Tagesplan.Berechnen(d, tag);
        foreach (var e in tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null && x.Stunde != v.Stunde
                     && x.KlassenIds.Count > 0 && x.KlassenIds.All(klassen.Contains) && klassen.All(x.KlassenIds.Contains)))
        {
            var a = Tagesverlegung.Analysieren(d, tag, e.Stunde, e.Regel!.Unterricht.Id, e.Regel.ZeilenIndex, 1, tag, v.Stunde);
            if (a.Kollision || a.LehrerAbwesend) continue;
            Tagesverlegung.Ausfuehren(d, a, VerlegeModus.Verlegen);
            var luecke = d.Vertretungen.First(x => x.Id == v.Id);
            Assert.False(luecke.Offen, "Lücke bleibt offen, obwohl die Klasse die verlegte Stunde bekommt");
            Assert.True(luecke.IstEntfall);
            // erneuter Abgleich ändert nichts
            var json = System.Text.Json.JsonSerializer.Serialize(d.Vertretungen, Dokument.JsonOptionen);
            Vertretungen.Aktualisieren(d, tag);
            Assert.Equal(json, System.Text.Json.JsonSerializer.Serialize(d.Vertretungen, Dokument.JsonOptionen));
            return;
        }
    }

    [Fact]
    public void Tausch_mit_abwesender_Lehrkraft_am_neuen_Platz_ist_offen()
    {
        // getauschte Stunde, deren Lehrkraft am neuen Platz abwesend ist: „???“ im Plan und offen wie eine verlegte Stunde ohne Lehrkraft
        var (d, tag) = Schule();
        var tp = Tagesplan.Berechnen(d, tag);
        var ziel = Kalender.NaechsterUnterrichtstag(d, tag.AddDays(7));
        var tpZiel = Tagesplan.Berechnen(d, ziel);
        foreach (var e in tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null && x.LehrerIds.Count == 1))
            for (var zs = 1; zs <= d.Zeitraster.StundenProTag; zs++)
            {
                var a = Tagesverlegung.Analysieren(d, tag, e.Stunde, e.Regel!.Unterricht.Id, e.Regel.ZeilenIndex, 1, ziel, zs);
                if (!a.TauschMoeglich || tpZiel.Stunde(zs).Any(x => x.LehrerIds.Contains(e.LehrerIds[0]))) continue;
                Tagesverlegung.Ausfuehren(d, a, VerlegeModus.Tauschen);
                AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = e.LehrerIds[0], Von = ziel, Bis = ziel } }, Array.Empty<Abwesenheit>());
                var t = d.Vertretungen.Single(v => v.Datum == ziel && v.Stunde == zs && v.Art == VertretungsArt.Tausch && v.UnterrichtId == e.Regel.Unterricht.Id);
                Assert.Null(t.VertreterId);
                Assert.True(t.Offen);
                Assert.Equal("???", Vertretungsplan.Zeilen(d, ziel, true).Single(z => z.Id == t.Id).Vertreter);
                Assert.Contains(Kalenderkennzahlen.Listenzeilen(d, ziel), x => x.Id == t.Id && x.Offen);
                return;
            }
        Assert.Fail("kein Tausch in der Beispielschule möglich");
    }
}
