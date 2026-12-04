using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;
using Xunit.Abstractions;

namespace UntPlanWeb.Tests;

/// <summary>
/// Klassentermine (Exkursion, Klassen- und Studienfahrt, Praktikum, Wandertag, Sportfest, Projekttage) liegen auf Schultagen, überschneiden sich je
/// Klasse nicht und kommen im Schuljahr vor; an diesen Tagen stehen Lehrstoff und Anwesenheit passend im Klassenbuch, es gibt keine Prüfung und keine
/// Vermerke zur abwesenden Klasse. Ohne den Bereich gibt es keine.
/// </summary>
public class KlassentermineTests(ITestOutputHelper aus)
{
    [Fact]
    public async Task Termine_im_Schuljahr_ohne_Ueberschneidung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var e = sim.Laden();
        var w = sim.Welt(st, e, new DateTime(2026, 8, 20), new DateTime(2026, 8, 25));
        var alle = st.Klassen.Keys.SelectMany(k => sim.KlassentermineDer(st, w.Seed, k).Select(t => (Klasse: k, T: t))).ToList();
        foreach (var g in alle.GroupBy(x => x.T.Art)) aus.WriteLine($"{g.Key}: {g.Count()} z. B. {g.First().Klasse} {g.First().T.Von:dd.MM.yyyy} {g.First().T.Text}");
        foreach (var art in new[] { "Exkursion", "Klassenfahrt", "Wandertag", "Sportfest", "Projekttage" }) Assert.Contains(alle, x => x.T.Art == art);
        var frei = st.Klassen.Keys.ToDictionary(k => k, _ => 0);
        foreach (var g in alle.GroupBy(x => x.Klasse))
        {
            var l = g.Select(x => x.T).OrderBy(t => t.Von).ToList();
            for (var i = 1; i < l.Count; i++) Assert.True(l[i].Von > l[i - 1].Bis, $"{g.Key}: {l[i - 1].Art} / {l[i].Art}");
            Assert.All(l, t => Assert.True(t.Von.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)));
            Assert.All(l, t => Assert.DoesNotContain(" – ", t.Text));
        }
        // Berufsschule: keine Exkursionen, keine Fahrten
        Assert.DoesNotContain(alle, x => Schulsimulation.Bildungsgang(st, x.Klasse) == "bs");
        // schulweite Tage: für alle Klassen gleich
        Assert.Single(alle.Where(x => x.T.Art == "Sportfest").Select(x => x.T.Von).Distinct());
        Assert.Single(alle.Where(x => x.T.Art == "Wandertag").Select(x => x.T.Von).Distinct());
    }

    [Fact]
    public async Task Fahrten_und_Praktika_je_Jahrgang()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var text = Testserver.Beispielpaket().ToJsonString();
        foreach (var (alt, neu) in new[] { ("\"7a\"", "\"8a\""), ("\"7b\"", "\"9b\""), ("\"EF\"", "\"Q1\""), ("\"6b\"", "\"BFS1\"") }) text = text.Replace(alt, neu);
        var p = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        foreach (var k in p["elemente"]!["klassen"]!.AsArray())
            k!["jahrgang"] = k["kurz"]!.GetValue<string>() switch { "8a" => "8", "9b" => "9", "Q1" => "Q1", "BFS1" => "", var x => k["jahrgang"]!.GetValue<string>() };
        p["revision"] = 2;
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var w = sim.Welt(st, new Simulationseinstellungen { Seed = 4711 }, new DateTime(2026, 8, 20), new DateTime(2026, 8, 25));
        List<Schulsimulation.Klassentermin> Von(string k) => sim.KlassentermineDer(st, w.Seed, k);
        foreach (var k in st.Klassen.Keys) foreach (var t in Von(k)) aus.WriteLine($"{k} {t.Art} {t.Von:dd.MM.} bis {t.Bis:dd.MM.} {t.Text} [{t.Grund}]");
        var fahrt8 = Assert.Single(Von("8a"), t => t.Art == "Klassenfahrt");
        Assert.Equal(DayOfWeek.Monday, fahrt8.Von.DayOfWeek);
        Assert.Equal(DayOfWeek.Friday, fahrt8.Bis.DayOfWeek);
        Assert.Single(Von("6a"), t => t.Art == "Klassenfahrt");
        Assert.Single(Von("Q1"), t => t.Art == "Studienfahrt");
        var praktikum = Assert.Single(Von("9b"), t => t.Art == "Praktikum");
        Assert.Equal("P", praktikum.Grund);
        Assert.True(praktikum.Bis.DayNumber - praktikum.Von.DayNumber >= 18);
        Assert.Single(Von("BFS1"), t => t.Art == "Praktikum");
        Assert.DoesNotContain(Von("BFS1"), t => t.Art is "Sportfest" or "Projekttage" or "Wandertag");
    }

    [Fact]
    public async Task Klassenbuch_an_Termintagen_stimmig()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var w0 = sim.Welt(st, sim.Laden(), new DateTime(2026, 8, 20), new DateTime(2026, 8, 25));
        // Wandertag (schulweit, Sek I) im Herbst
        var (klasse, termin) = st.Klassen.Keys.Order().SelectMany(k => sim.KlassentermineDer(st, w0.Seed, k).Select(t => (k, t))).First(x => x.t.Art == "Wandertag");
        uhr.Fest = termin.Von.AddDays(-3).ToDateTime(new TimeOnly(7, 0));
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Entschuldigungen = false, Pruefungen = false, Sprechtag = false, Lehreraktionen = false, Anfragen = false,
            Krankmeldungen = false, Antworten = false });
        for (var t = uhr.Fest!.Value; t < termin.Bis.AddDays(1).ToDateTime(new TimeOnly(20, 0)); t = t.AddHours(3)) { uhr.Fest = t; sim.Lauf(); }
        var tag = termin.Von.ToString("yyyy-MM-dd");
        var themen = db.Liste("SELECT thema FROM klassenbuch WHERE datum = @d AND thema <> ''", r => r.Text("thema"), Db.P("@d", tag));
        Assert.Contains(themen, x => x == termin.Text);
        var ids = st.Schueler.Where(x => string.Equals(x.Klasse, klasse, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id).ToList();
        var fz = db.Liste($"SELECT schueler_id, grund FROM fehlzeiten WHERE datum = @d AND schueler_id IN ({string.Join(",", ids.DefaultIfEmpty(0))})", r => r.Text("grund"), Db.P("@d", tag));
        Assert.NotEmpty(fz);
        Assert.True(fz.Count(g => g == "S") >= fz.Count * 0.8, string.Join(",", fz));
        // keine Vermerke zu Schüler*innen der Klasse an dem Tag
        Assert.Equal(0L, Convert.ToInt64(db.Wert("SELECT COUNT(*) FROM vermerke WHERE datum = @d AND klasse = @k", Db.P("@d", tag), Db.P("@k", klasse))));
    }

    [Fact]
    public async Task Ohne_Bereich_keine_Termine()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var w = sim.Welt(st, new Simulationseinstellungen { Klassentermine = false }, new DateTime(2026, 9, 1), new DateTime(2026, 9, 2));
        var d = Enumerable.Range(0, 300).Select(i => new DateOnly(2026, 9, 1).AddDays(i));
        Assert.DoesNotContain(st.Klassen.Keys, k => d.Any(x => sim.KlassenterminAm(st, w, k, x) is not null));
    }
}
