using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;
using Xunit.Abstractions;

namespace UntPlanWeb.Tests;

/// <summary>
/// Vielfalt und Stimmigkeit der simulierten Texte über mehrere Wochen mit allen Bereichen: kaum Wiederholungen desselben Textes bei derselben
/// Lehrkraft innerhalb von vier Wochen, hoher Anteil verschiedener Texte je Kategorie, keine offenen Platzhalter, keine Gedankenstriche.
/// Gibt zusätzlich eine Stichprobe von 100 Ereignissen aus (zum Lesen).
/// </summary>
public class SimulationVielfaltTests(ITestOutputHelper aus)
{
    [Fact]
    public async Task Texte_vielfaeltig_ohne_Wiederholungen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        uhr.Fest = new DateTime(2026, 9, 7, 6, 0, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Sprechtag = false });
        for (var t = uhr.Fest!.Value; t < new DateTime(2026, 10, 9, 20, 0, 0); t = t.AddHours(4)) { uhr.Fest = t; sim.Lauf(); }

        var proben = new List<(string Kategorie, string Wer, DateOnly Tag, string Text)>();
        proben.AddRange(db.Liste("SELECT art, lehrer, datum, text FROM vermerke", r => ($"Vermerk/{r.Text("art")}", r.Text("lehrer"), DateOnly.Parse(r.Text("datum")), r.Text("text"))));
        proben.AddRange(db.Liste("SELECT lehrer, MIN(datum) AS datum, text FROM fehlzeit_entschuldigungen WHERE text <> '' GROUP BY schueler_id, lehrer, text, entschuldigt_am", r => ("Entschuldigung", r.Text("lehrer"), DateOnly.Parse(r.Text("datum")), r.Text("text"))));
        proben.AddRange(db.Liste("SELECT b.element, m.erstellt, m.betreff, m.text FROM mitteilungen m JOIN benutzer b ON b.id = m.absender_id WHERE b.login LIKE 'sim~l.%'",
            r => ("Mitteilung", r.Text("element"), DateOnly.FromDateTime(DateTime.Parse(r.Text("erstellt"))), $"{r.Text("betreff")}: {r.Text("text")}")));
        proben.AddRange(db.Liste("SELECT lehrer, datum, hausaufgabe FROM klassenbuch WHERE hausaufgabe <> ''", r => ("Hausaufgabe", r.Text("lehrer"), DateOnly.Parse(r.Text("datum")), r.Text("hausaufgabe"))));
        proben.AddRange(db.Liste("SELECT lehrer, datum, notiz FROM klassenbuch WHERE notiz <> ''", r => ("Notiz", r.Text("lehrer"), DateOnly.Parse(r.Text("datum")), r.Text("notiz"))));
        proben.AddRange(db.Liste("SELECT DISTINCT lehrer, datum, thema FROM klassenbuch WHERE thema LIKE 'Exkursion%' OR thema LIKE 'Unterrichtsgang%' OR thema LIKE 'Wandertag%' OR thema LIKE 'Klassenfahrt%'",
            r => ("Klassentermin", r.Text("lehrer"), DateOnly.Parse(r.Text("datum")), r.Text("thema"))));

        foreach (var g in proben.GroupBy(p => p.Kategorie).OrderBy(g => g.Key))
        {
            var texte = g.Select(p => p.Text).ToList();
            aus.WriteLine($"{g.Key}: {texte.Count} Texte, davon verschieden {texte.Distinct().Count()} ({texte.Distinct().Count() / (double)texte.Count:P0})");
        }
        // Stichprobe zum Lesen
        var z = new Random(7);
        foreach (var p in proben.OrderBy(_ => z.Next()).Take(100).OrderBy(p => p.Kategorie))
            aus.WriteLine($"[{p.Kategorie}] {p.Tag:dd.MM.} {p.Wer}: {p.Text.Replace("\n", " / ")}");
        foreach (var g in proben.Where(p => p.Kategorie == "Entschuldigung").GroupBy(p => p.Text).OrderByDescending(g => g.Count()).Take(12)) aus.WriteLine($"  {g.Count()}x {g.Key}");
        Assert.All(proben, p =>
        {
            Assert.DoesNotContain(" – ", p.Text);
            Assert.DoesNotMatch(@"\{[a-zäöü]+\}", p.Text);
        });
        // derselbe Vermerk- bzw. Krankmeldungstext derselben Lehrkraft innerhalb von vier Wochen: selten
        var pruefen = proben.Where(p => p.Kategorie.StartsWith("Vermerk") || p.Kategorie == "Mitteilung").ToList();
        var wiederholt = pruefen.GroupBy(p => (p.Wer, p.Text)).Count(g => g.OrderBy(x => x.Tag).Zip(g.OrderBy(x => x.Tag).Skip(1)).Any(x => x.Second.Tag.DayNumber - x.First.Tag.DayNumber <= 28));
        aus.WriteLine($"Wiederholungen derselben Lehrkraft binnen 4 Wochen: {wiederholt} von {pruefen.Count} ({wiederholt / (double)Math.Max(1, pruefen.Count):P1})");
        Assert.True(wiederholt <= pruefen.Count * 0.03, $"{wiederholt} von {pruefen.Count}");
        var vermerke = proben.Where(p => p.Kategorie.StartsWith("Vermerk")).Select(p => p.Text).ToList();
        Assert.True(vermerke.Count > 15, $"{vermerke.Count}");
        Assert.True(vermerke.Distinct().Count() >= vermerke.Count * 0.8, $"{vermerke.Distinct().Count()} von {vermerke.Count}");

    }
}
