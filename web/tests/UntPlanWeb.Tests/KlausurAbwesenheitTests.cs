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

    /// <summary>
    /// 6b, M bei WEB in der 9. Stunde, Prüfung mit Aufsicht WEB; WEB krank, Aufsicht offen (vertreter null) bzw. vertreten durch FIS (wie vom Desktop
    /// exportiert: Text der Prüfungszeile bei abwesender Aufsicht „Klausuraufsicht: …“).
    /// </summary>
    internal static JsonObject Paket(string? vertretung)
    {
        var p = Testserver.Beispielpaket();
        p["perioden"]![0]!["unterricht"]!.AsArray().Add(JsonNode.Parse("""{"id": 910, "wochenstunden": 1, "zeilen": [{"fach": "M", "lehrer": "WEB", "klassen": ["6b"], "gruppe": ""}], "wochen": "", "kurs": "", "text": ""}"""));
        p["absenzen"]!.AsArray().Add(JsonNode.Parse("""{"art": "lehrer", "element": "WEB", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 1, "stundeBis": 10}"""));
        var stunden = p["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray();
        var vt = vertretung is null ? "???" : vertretung;
        p["vertretungen"]!.AsArray().Add(JsonNode.Parse($$"""{"id": 9201, "datum": "2026-10-15", "stunde": 9, "art": "Klausur", "klassen": ["6b"], "lehrer": "WEB", "vertreter": "{{vt}}", "fach": "", "neuesFach": "", "raum": "", "neuerRaum": "R104", "vertrVon": "", "nach": "", "text": "Klausuraufsicht: Klassenarbeit M", "nurLehrer": false}"""));
        stunden.Add(JsonNode.Parse("""{"stunde": 9, "unterricht": 910, "fach": "M", "klassen": ["6b"], "lehrer": ["WEB"], "raeume": ["R104"], "status": "entfall", "text": "Klausur Klassenarbeit M", "klausur": 78}"""));
        var lehrer = vertretung is null ? "" : $"\"{vertretung}\"";
        stunden.Add(JsonNode.Parse($$"""{"stunde": 9, "fach": "", "klassen": ["6b"], "lehrer": [{{lehrer}}], "lehrerAlt": ["WEB"], "raeume": ["R104"], "status": "zusaetzlich", "vertretung": 9201, "text": "Klausuraufsicht: Klassenarbeit M", "klausur": 78}"""));
        p["termine"]!.AsArray().Add(JsonNode.Parse("""{"art": "klausur", "titel": "Klassenarbeit M", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 9, "stundeBis": 9, "klassen": ["6b"], "lehrer": ["WEB"], "raeume": ["R104"]}"""));
        p["revision"] = 2;
        return p;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("FIS")]
    public async Task Pruefung_mit_kranker_Aufsicht_bleibt_gelb_mit_Lehrerlabels(string? vertretung)
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(Paket(vertretung))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        List<Karte> Karten(string typ, string kurz) => plan.Karten(st, Tag, typ, kurz).Where(k => k.Von <= 9 && k.Bis >= 9).ToList();
        // Klassen- und Raumplan: gelbe Prüfungskarte (kein Entfall); Lehrerlabels wie bei Vertretungen: ohne Vertretung die kranke Lehrkraft
        // durchgestrichen im Label, mit Vertretung die Vertretungslehrkraft als Label (statt der kranken)
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "6b"), (Elementtyp.Raum, "R104") })
        {
            var k = Assert.Single(Karten(typ, kurz));
            Assert.Equal("klausur", k.Status);
            Assert.Equal("Klassenarbeit M", k.Pruefung);
            Assert.Equal(new[] { "pruefung", "aenderung" }, k.Marker);
            Assert.Contains(k.Lehrer, w => w.Alt == "WEB" && w.Neu && w.K == (vertretung ?? ""));
            Assert.DoesNotContain(k.Lehrer, w => w.K == "WEB");
        }
        // die Vertretung hat die Prüfung (gelb) als Aufsicht in ihrem Plan
        if (vertretung is not null) Assert.Equal("klausur", Assert.Single(Karten(Elementtyp.Lehrer, vertretung)).Status);
        // im Plan der kranken Lehrkraft: Lehrkraft abwesend (keine Prüfung, die sie führt)
        Assert.DoesNotContain(Karten(Elementtyp.Lehrer, "WEB"), k => k.Status == "klausur" && k.Lehrer.Any(w => w.K == "WEB"));
    }

    [Fact]
    public async Task Pruefung_bei_gesunder_Aufsicht_bleibt_Pruefungskarte_und_Entfall_ohne_Pruefung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        // gesund: Prüfung mit Aufsicht WEB, keine Absenz
        var p = Paket("WEB");
        p["absenzen"]!.AsArray().RemoveAt(p["absenzen"]!.AsArray().Count - 1);
        var zeile = p["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray().Last()!;
        zeile["lehrerAlt"] = new JsonArray();
        p["vertretungen"]!.AsArray().Last()!["lehrer"] = "";
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        var k = Assert.Single(plan.Karten(st, Tag, Elementtyp.Klasse, "6b").Where(k => k.Von <= 9 && k.Bis >= 9));
        Assert.Equal("klausur", k.Status);
        Assert.DoesNotContain(k.Lehrer, w => !string.IsNullOrEmpty(w.Alt));
        // Entfall (Prüfung vom Desktop gelöscht, Stunde entfällt): normale Entfallkarte ohne Prüfung
        var e = Testserver.Beispielpaket();
        e["perioden"]![0]!["unterricht"]!.AsArray().Add(JsonNode.Parse("""{"id": 910, "wochenstunden": 1, "zeilen": [{"fach": "M", "lehrer": "WEB", "klassen": ["6b"], "gruppe": ""}], "wochen": "", "kurs": "", "text": ""}"""));
        e["absenzen"]!.AsArray().Add(JsonNode.Parse("""{"art": "lehrer", "element": "WEB", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 1, "stundeBis": 10}"""));
        e["vertretungen"]!.AsArray().Add(JsonNode.Parse("""{"id": 9301, "datum": "2026-10-15", "stunde": 9, "art": "Entfall", "klassen": ["6b"], "lehrer": "WEB", "vertreter": "---", "fach": "M", "neuesFach": "", "raum": "R104", "neuerRaum": "", "vertrVon": "", "nach": "", "text": "", "nurLehrer": false}"""));
        e["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray()
            .Add(JsonNode.Parse("""{"stunde": 9, "unterricht": 910, "fach": "M", "klassen": ["6b"], "lehrer": ["WEB"], "raeume": ["R104"], "status": "entfall", "vertretung": 9301, "text": ""}"""));
        e["revision"] = 3;
        Assert.True((await s.PaketSendenAsync(e)).IsSuccessStatusCode);
        st = s.Dienst<Paketdienst>().Aktuell!;
        var x = Assert.Single(plan.Karten(st, Tag, Elementtyp.Klasse, "6b").Where(k => k.Von <= 9 && k.Bis >= 9));
        Assert.Equal("entfall", x.Status);
        Assert.Equal("", x.Pruefung);
    }

    [Fact]
    public async Task Kopplung_mit_kranker_Aufsicht_eine_gelbe_Karte_mit_offener_Aufsicht()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var p = KlausurKopplungTests.Paket(true);
        p["absenzen"]!.AsArray().Add(JsonNode.Parse("""{"art": "lehrer", "element": "WEB", "von": "2026-10-15", "bis": "2026-10-15", "stundeVon": 1, "stundeBis": 10}"""));
        var v = p["vertretungen"]!.AsArray().First(x => x!["id"]!.GetValue<int>() == 9001)!;
        v["lehrer"] = "WEB";
        v["vertreter"] = "???";
        var zeile = p["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray().First(x => x!["vertretung"]?.GetValue<int>() == 9001)!;
        zeile["lehrer"] = new JsonArray();
        zeile["lehrerAlt"] = new JsonArray("WEB");
        // wie vom Desktop exportiert: Prüfungszeile und wegen der Prüfung entfallene Zeile mit der Prüfungsnummer
        zeile["klausur"] = 79;
        foreach (var z in p["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-15")!["stunden"]!.AsArray()
                     .Where(x => x!["unterricht"]?.GetValue<int>() == 900 && x["status"]!.GetValue<string>() == "entfall"))
            z!["klausur"] = 79;
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        foreach (var kl in new[] { "6a", "6b", "7b" })
        {
            var k = Assert.Single(plan.Karten(st, Tag, Elementtyp.Klasse, kl).Where(k => k.Von <= 9 && k.Bis >= 9));
            Assert.Equal("klausur", k.Status);
            Assert.True(k.Lehrer.Any(w => w.Alt == "WEB" && w.K == ""), $"{kl}: {string.Join(",", k.Lehrer.Select(w => $"{w.K}:{w.Alt}:{w.Neu}"))} {k.Text}");
            Assert.DoesNotContain(k.Lehrer, w => w.K == "WEB");
        }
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
        // Hinweis des Desktops („Klausuraufsicht: …“) nicht doppelt
        Assert.False(themen.Any(x => x.T.Contains("Klausuraufsicht: Klausuraufsicht")), string.Join(" | ", themen));
    }
}
