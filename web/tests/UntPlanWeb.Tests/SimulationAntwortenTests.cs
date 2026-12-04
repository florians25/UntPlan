using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Simulierte Lehrkräfte antworten auf Mitteilungen echter Benutzer nach einer realistischen Verzögerung kurz (Betreff „AW: …“, als Antwort
/// verknüpft), genau einmal; ohne Antwortmöglichkeit oder bei ausgeschaltetem Bereich nicht.
/// </summary>
public class SimulationAntwortenTests
{
    [Fact]
    public async Task Lehrkraft_antwortet_nach_Verzoegerung_genau_einmal()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        var mit = s.Dienst<Mitteilungsdienst>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        uhr.Fest = new DateTime(2026, 11, 16, 7, 0, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false, Anfragen = false, Krankmeldungen = false });
        sim.Lauf();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var konten = st.Lehrer.Keys.Order().Take(12).Select(l => (Id: sim.LehrerKonto(st, l).Id, Lehrer: l)).ToList();
        uhr.Fest = new DateTime(2026, 11, 16, 9, 40, 0);
        var ids = konten.Select((k, i) => mit.Simulationszustellung(admin, new[] { k.Id }, i % 2 == 0 ? "Rückfrage Vertretung" : "Aufgaben für morgen",
            i % 2 == 0 ? "Könnten Sie morgen die 3. Stunde übernehmen?" : "Gibt es Aufgaben für Ihre Klassen?", "")).ToList();
        // ohne Antwortmöglichkeit: nie
        var ohne = mit.Simulationszustellung(admin, new[] { konten[0].Id }, "Info", "Nur zur Kenntnis.", "");
        db.Ausfuehren("UPDATE mitteilungen SET keine_antwort = 1 WHERE id = @m", Db.P("@m", ohne));
        sim.Lauf();
        Assert.Empty(Antworten(db, ids));
        for (var t = uhr.Fest!.Value; t < new DateTime(2026, 11, 18, 18, 0, 0); t = t.AddMinutes(37)) { uhr.Fest = t; sim.Lauf(); }
        var aw = Antworten(db, ids);
        Assert.InRange(aw.Count, ids.Count * 6 / 10, ids.Count);
        Assert.All(aw, a =>
        {
            Assert.StartsWith("AW: ", a.Betreff);
            Assert.True(a.Erstellt >= new DateTime(2026, 11, 16, 9, 50, 0), $"{a.Erstellt}");
            Assert.True(a.Erstellt.TimeOfDay is { TotalHours: >= 6.5 and <= 21.5 }, $"{a.Erstellt}");
            Assert.DoesNotContain(" – ", a.Text);
        });
        Assert.Equal(aw.Count, aw.Select(a => a.Auf).Distinct().Count());
        Assert.Empty(Antworten(db, new[] { ohne }));
        // Vertretungsfrage bekommt passende Antwort
        Assert.Contains(aw, a => a.Betreff.Contains("Vertretung") && (a.Text.Contains("übernehm") || a.Text.Contains("einspringen") || a.Text.Contains("Raum")));
        Assert.Contains(aw, a => a.Betreff.Contains("Aufgaben") && (a.Text.Contains("Teams") || a.Text.Contains("Fach")));
        // erneuter Lauf: keine doppelten Antworten
        uhr.Fest = new DateTime(2026, 11, 19, 12, 0, 0);
        sim.Lauf();
        Assert.Equal(aw.Count, Antworten(db, ids).Count);
    }

    [Fact]
    public async Task Ohne_Bereich_keine_Antworten()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        uhr.Fest = new DateTime(2026, 11, 16, 7, 0, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false, Anfragen = false, Krankmeldungen = false, Antworten = false });
        sim.Lauf();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var konto = sim.LehrerKonto(st, st.Lehrer.Keys.Order().First()).Id;
        var id = s.Dienst<Mitteilungsdienst>().Simulationszustellung(admin, new[] { konto }, "Frage", "Wann sind Sie wieder da?", "");
        uhr.Fest = new DateTime(2026, 11, 18, 12, 0, 0);
        sim.Lauf();
        Assert.Empty(Antworten(db, new[] { id }));
    }

    private static List<(int Auf, string Betreff, string Text, DateTime Erstellt)> Antworten(Db db, IEnumerable<int> ids) =>
        db.Liste($"SELECT antwort_auf, betreff, text, erstellt FROM mitteilungen WHERE antwort_auf IN ({string.Join(",", ids.DefaultIfEmpty(0))})",
            r => (r.Zahl("antwort_auf"), r.Text("betreff"), r.Text("text"), DateTime.Parse(r.Text("erstellt"))));
}
