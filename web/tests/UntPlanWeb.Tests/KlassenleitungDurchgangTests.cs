using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Klassenleitungen bearbeiten offene Abwesenheiten regelmäßig in ihrem Rhythmus (täglich, mehrmals je Woche, freitags; morgens, in der Pause
/// oder nachmittags): ältere Abwesenheiten sind kaum noch offen, frische schon, ein Teil wird vor Unterrichtsbeginn bearbeitet, Einträge anderer
/// Benutzer bleiben unverändert.
/// </summary>
public class KlassenleitungDurchgangTests
{
    [Fact]
    public async Task Offene_Abwesenheiten_nach_Alter_und_Bearbeitung_vor_Unterrichtsbeginn()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var start = new DateTime(2026, 9, 21, 6, 0, 0);
        uhr.Fest = start;
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Krankmeldungen = false, Pruefungen = false, Sprechtag = false, Lehreraktionen = false, Anfragen = false });
        var t = start;
        void Bis(DateTime ende) { for (; t < ende; t = t.AddMinutes(41)) { uhr.Fest = t; sim.Lauf(); } }
        Bis(new DateTime(2026, 9, 29, 12, 0, 0));
        // Eintrag eines Benutzers (nicht simuliert): bleibt offen
        var schueler = db.Liste("SELECT schueler_id, klasse FROM fehlzeiten WHERE datum = '2026-09-28' LIMIT 1", r => (Id: r.Zahl("schueler_id"), K: r.Text("klasse"))).First();
        db.Ausfuehren("INSERT INTO fehlzeiten (datum, stunde, unterricht, schueler_id, klasse, art, status, erstellt, benutzer_id) VALUES ('2026-09-28', 12, 0, @s, @k, 'fehlt', 'offen', '2026-09-28 13:00', @b)",
            Db.P("@s", schueler.Id), Db.P("@k", schueler.K), Db.P("@b", admin.Id));
        Bis(new DateTime(2026, 10, 15, 18, 0, 0));
        var heute = new DateOnly(2026, 10, 15);
        var w = sim.Welt(s.Dienst<Paketdienst>().Aktuell!, sim.Laden(), start, uhr.Jetzt);
        // Schultage zurück: Index in der Tagesliste
        var alt = w.Tagesliste.Where(d => d <= heute).OrderByDescending(d => d).Skip(3).First();
        // Klassen mit Klassenleitung (ohne eingetragene Klassenleitung darf niemand die ganze Abwesenheit entschuldigen)
        // ohne Klassen, deren einzige Klassenleitung im Zeitraum länger ausfällt (Operation, Reha …): dort bleibt bis zur Rückkehr offen
        bool LangKrank(string l) => w.Ausfaelle.Any(a => a.Lehrer == l && a.Tage.Count >= 6 && a.Von <= heute && a.Bis >= DateOnly.FromDateTime(start));
        var mitLeitung = s.Dienst<Paketdienst>().Aktuell!.Klassen.Values.Where(k => k.Klassenleitung.Count > 0 && !(k.Klassenleitung.Count == 1 && LangKrank(k.Klassenleitung[0])))
            .Select(k => k.Kurz).ToHashSet();
        var fz = db.Liste("SELECT datum, status, klasse FROM fehlzeiten WHERE benutzer_id IN (SELECT id FROM benutzer WHERE login LIKE 'sim~%')",
            r => (D: DateOnly.Parse(r.Text("datum")), S: r.Text("status"), K: r.Text("klasse"))).Where(x => mitLeitung.Contains(x.K)).ToList();
        var aelter = fz.Where(x => x.D <= alt).ToList();
        var frisch = fz.Where(x => x.D == heute).ToList();
        Assert.True(aelter.Count > 80, $"{aelter.Count}");
        var offenAlt = aelter.Count(x => x.S == "offen") / (double)aelter.Count;
        string Je() => string.Join(" ", Enumerable.Range(0, 8).Select(k => { var d = w.Tagesliste.Where(x => x <= heute).OrderByDescending(x => x).Skip(k).First(); var l = fz.Where(x => x.D == d).ToList(); return $"{k}: {l.Count(x => x.S == "offen")}/{l.Count}"; }));
        Assert.True(offenAlt <= 0.15, $"älter als 3 Schultage offen: {offenAlt:P0}; {Je()}");
        // auch je Tag: drei bis fünf Schultage alte Abwesenheiten sind überwiegend bearbeitet
        foreach (var k in new[] { 3, 4, 5 })
        {
            var d = w.Tagesliste.Where(x => x <= heute).OrderByDescending(x => x).Skip(k).First();
            var l = fz.Where(x => x.D == d).ToList();
            if (l.Count >= 5) Assert.True(l.Count(x => x.S == "offen") <= l.Count * 0.35, $"{k} Schultage alt: {Je()}");
        }
        Assert.NotEmpty(frisch);
        Assert.Contains(frisch, x => x.S == "offen");
        Assert.Contains(aelter, x => x.S == "unentschuldigt");
        // Bearbeitungen der Klassenleitungen: ein Teil vor Unterrichtsbeginn, an verschiedenen Tagen
        var zeiten = db.Liste("SELECT erstellt FROM fehlzeit_entschuldigungen WHERE rolle = 'klassenleitung'", r => DateTime.Parse(r.Text("erstellt")));
        Assert.Contains(zeiten, z => z.TimeOfDay < new TimeSpan(7, 56, 0));
        Assert.True(zeiten.Select(z => z.Date).Distinct().Count() >= 8);
        // Eintrag des Benutzers unverändert
        Assert.Equal("offen", db.Wert("SELECT status FROM fehlzeiten WHERE datum = '2026-09-28' AND stunde = 12 AND schueler_id = @s", Db.P("@s", schueler.Id))?.ToString());
    }

    [Fact]
    public void Rhythmus_je_Klassenleitung_fest_und_gemischt()
    {
        var r = Enumerable.Range(0, 300).Select(i => Schulsimulation.RhythmusDer(4711, $"L{i}")).ToList();
        var a = Schulsimulation.RhythmusDer(4711, "L1");
        var b = Schulsimulation.RhythmusDer(4711, "L1");
        Assert.True(a.Art == b.Art && a.Minute == b.Minute && a.Wochentage.SequenceEqual(b.Wochentage));
        Assert.InRange(r.Count(x => x.Art == "taeglich"), 140, 210);
        Assert.InRange(r.Count(x => x.Art == "freitag"), 15, 60);
        Assert.Contains(r, x => x.Minute < 8 * 60);
    }
}
