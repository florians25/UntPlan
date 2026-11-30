using UntPlanWeb.Daten;
using System.Text.Json.Nodes;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Prüfung eingetragen, danach wird die Lehrkraft (Aufsicht) krank: Die Prüfung findet weiter statt. Die Karte bleibt Prüfungskarte, die
/// fehlende Aufsicht steht offen bzw. mit der eingetragenen Vertretung da, die abwesende Lehrkraft durchgestrichen.
/// </summary>
public class KlausurAbwesenheitTests
{
    private static readonly DateOnly Tag = new(2026, 10, 15);

    /// <summary>6b, M bei WEB in der 9. Stunde, Prüfung mit Aufsicht WEB; WEB krank, Aufsicht offen (vertreter null) bzw. vertreten durch FIS (wie vom Desktop exportiert).</summary>
    private static JsonObject Paket(string? vertretung)
    {
        var p = Testserver.Beispielpaket();
        p["perioden"]![0]!["unterricht"]!.AsArray().Add(JsonNode.Parse("""{"id": 910, "wochenstunden": 1, "zeilen": [{"fach": "M", "lehrer": "WEB", "klassen": ["6b"], "gruppe": ""}], "wochen": "", "kurs": "", "text": ""}"""));
        p["absenzen"]!.AsArray().Add(JsonNode.Parse("""{"art": "lehrer", "element": "WEB", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 1, "stundeBis": 10}"""));
        var stunden = p["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray();
        var vt = vertretung is null ? "???" : vertretung;
        p["vertretungen"]!.AsArray().Add(JsonNode.Parse($$"""{"id": 9201, "datum": "2026-10-15", "stunde": 9, "art": "Klausur", "klassen": ["6b"], "lehrer": "WEB", "vertreter": "{{vt}}", "fach": "", "neuesFach": "", "raum": "", "neuerRaum": "R104", "vertrVon": "", "nach": "", "text": "Klassenarbeit M", "nurLehrer": false}"""));
        stunden.Add(JsonNode.Parse("""{"stunde": 9, "unterricht": 910, "fach": "M", "klassen": ["6b"], "lehrer": ["WEB"], "raeume": ["R104"], "status": "entfall", "text": "Klausur Klassenarbeit M", "klausur": 78}"""));
        var lehrer = vertretung is null ? "" : $"\"{vertretung}\"";
        stunden.Add(JsonNode.Parse($$"""{"stunde": 9, "fach": "", "klassen": ["6b"], "lehrer": [{{lehrer}}], "lehrerAlt": ["WEB"], "raeume": ["R104"], "status": "zusaetzlich", "vertretung": 9201, "text": "Klassenarbeit M", "klausur": 78}"""));
        p["termine"]!.AsArray().Add(JsonNode.Parse("""{"art": "klausur", "titel": "Klassenarbeit M", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 9, "stundeBis": 9, "klassen": ["6b"], "lehrer": ["WEB"], "raeume": ["R104"]}"""));
        p["revision"] = 2;
        return p;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("FIS")]
    public async Task Pruefung_findet_trotz_kranker_Aufsicht_statt(string? vertretung)
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(Paket(vertretung))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        List<Karte> Karten(string typ, string kurz) => plan.Karten(st, Tag, typ, kurz).Where(k => k.Von <= 9 && k.Bis >= 9).ToList();
        // Klassenplan und Raumplan: Prüfungskarte (kein Entfall), Aufsicht offen bzw. Vertretung, WEB durchgestrichen
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "6b"), (Elementtyp.Raum, "R104") })
        {
            var k = Assert.Single(Karten(typ, kurz));
            Assert.Equal("klausur", k.Status);
            Assert.Contains(k.Lehrer, w => w.Alt == "WEB" && w.K != "WEB");
            if (vertretung is not null) Assert.Contains(k.Lehrer, w => w.K == vertretung);
        }
        // die Vertretung hat die Prüfung als Aufsicht in ihrem Plan
        if (vertretung is not null) Assert.Equal("klausur", Assert.Single(Karten(Elementtyp.Lehrer, vertretung)).Status);
        // im Plan der kranken Lehrkraft: keine Prüfung, die sie führt (abwesend)
        Assert.DoesNotContain(Karten(Elementtyp.Lehrer, "WEB"), k => k.Status == "klausur" && k.Lehrer.Any(w => w.K == "WEB"));
    }

    [Fact]
    public async Task Simulation_Vertretung_traegt_Klausuraufsicht_ein()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(Paket("FIS"))).IsSuccessStatusCode);
        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true, Ausgenommen = new() { "MUE" } });
        uhr.Fest = new DateTime(2026, 10, 15, 23, 0, 0);
        sim.Lauf();
        var db = s.Dienst<UntPlanWeb.Daten.Db>();
        var themen = db.Liste("SELECT lehrer, thema FROM klassenbuch WHERE datum = '2026-10-15' AND unterricht = 910", r => (L: r.Text("lehrer"), T: r.Text("thema")));
        // die Prüfung bleibt; die Vertretung (nicht die kranke Lehrkraft) trägt die Klausuraufsicht ein
        Assert.DoesNotContain(themen, x => x.L == "WEB");
        Assert.Contains(themen, x => x.L == "FIS" && x.T.StartsWith("Klausuraufsicht"));
    }
}
