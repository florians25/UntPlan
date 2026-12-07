using System.Net.Http.Json;
using System.Text.Json.Nodes;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Anwesenheitskontrolle und Lehrstoff auch in Stunden ohne Unterricht aus UntPlan:
/// <list type="bullet">
/// <item>zusätzliche Unterrichtsstunde vom Desktop (Sondereinsatz mit Klasse und Lehrkraft),</item>
/// <item>zusätzlicher Unterricht und Aktivität aus dem Buchungsmodul (mit Klassen und Lehrkraft),</item>
/// <item>Veranstaltung mit Klassen und betreuender Lehrkraft (z. B. Exkursion) – ohne Klassen bzw. ohne Lehrkraft nicht.</item>
/// </list>
/// Die Einträge liegen unter einem negativen Klassenbuch-Schlüssel und mischen sich nie mit regulärem Unterricht derselben Stunde.
/// Feste Uhr: Mittwoch, 14.10.2026, 10:00.
/// </summary>
public class ZusatzKlassenbuchTests
{
    private const string Datum = "2026-10-14";

    /// <summary>
    /// Beispielpaket mit, am 14.10.:
    /// 9. Stunde – regulärer Unterricht 9001 (IF, 5a, MUE) und ein Sondereinsatz D in der 5b bei RIC (ohne Unterricht);
    /// 9.–10. Stunde – Veranstaltung „Exkursion Museum“ der 6a mit KOC; 9. Stunde – „Sportfest“ der 6b ohne Lehrkraft.
    /// </summary>
    private static async Task<Testserver> StartenAsync()
    {
        var s = await Testserver.StartenAsync(mitPaket: false);
        var paket = Testserver.Beispielpaket();
        var periode = paket["perioden"]![0]!["unterricht"]!.AsArray();
        periode.Add(new JsonObject
        {
            ["id"] = 9001, ["wochenstunden"] = 1, ["wochen"] = "", ["kurs"] = "", ["text"] = "",
            ["zeilen"] = new JsonArray(new JsonObject { ["fach"] = "IF", ["lehrer"] = "MUE", ["klassen"] = new JsonArray("5a"), ["gruppe"] = "" }),
        });
        var tag = paket["tage"]!.AsArray().Single(t => t!["datum"]!.GetValue<string>() == Datum)!["stunden"]!.AsArray();
        tag.Add(new JsonObject
        {
            ["stunde"] = 9, ["unterricht"] = 9001, ["fach"] = "IF", ["klassen"] = new JsonArray("5a"), ["lehrer"] = new JsonArray("MUE"),
            ["raeume"] = new JsonArray("EDV1"), ["status"] = "regulaer", ["text"] = "",
        });
        // Sondereinsatz ohne Unterricht (zusätzliche Unterrichtsstunde)
        tag.Add(new JsonObject
        {
            ["stunde"] = 9, ["fach"] = "D", ["klassen"] = new JsonArray("5b"), ["lehrer"] = new JsonArray("RIC"),
            ["raeume"] = new JsonArray("R108"), ["status"] = "zusaetzlich", ["vertretung"] = 9901, ["text"] = "",
        });
        var vertretungen = paket["vertretungen"]!.AsArray();
        vertretungen.Add(new JsonObject
        {
            ["id"] = 9901, ["datum"] = Datum, ["stunde"] = 9, ["art"] = "Sondereinsatz", ["klassen"] = new JsonArray("5b"), ["lehrer"] = "", ["vertreter"] = "RIC",
            ["fach"] = "D", ["neuesFach"] = "", ["raum"] = "", ["neuerRaum"] = "R108", ["vertrVon"] = "", ["nach"] = "", ["text"] = "", ["nurLehrer"] = false,
        });
        // Veranstaltung mit Klasse und betreuender Lehrkraft
        paket["termine"]!.AsArray().Add(new JsonObject
        {
            ["art"] = "veranstaltung", ["titel"] = "Exkursion Museum", ["von"] = Datum, ["bis"] = Datum, ["stundeVon"] = 9, ["stundeBis"] = 10,
            ["klassen"] = new JsonArray("6a"), ["lehrer"] = new JsonArray("KOC"), ["raeume"] = new JsonArray(), ["id"] = 7001,
        });
        foreach (var (nr, vid) in new[] { (9, 9902), (10, 9903) })
        {
            tag.Add(new JsonObject
            {
                ["stunde"] = nr, ["fach"] = "", ["klassen"] = new JsonArray("6a"), ["lehrer"] = new JsonArray("KOC"), ["raeume"] = new JsonArray(),
                ["status"] = "zusaetzlich", ["vertretung"] = vid, ["text"] = "Exkursion Museum", ["veranstaltung"] = 7001,
            });
            vertretungen.Add(new JsonObject
            {
                ["id"] = vid, ["datum"] = Datum, ["stunde"] = nr, ["art"] = "Veranst.", ["klassen"] = new JsonArray("6a"), ["lehrer"] = "", ["vertreter"] = "KOC",
                ["fach"] = "", ["neuesFach"] = "", ["raum"] = "", ["neuerRaum"] = "", ["vertrVon"] = "", ["nach"] = "", ["text"] = "Exkursion Museum",
                ["nurLehrer"] = false, ["veranstaltung"] = 7001,
            });
        }
        // Veranstaltung nur mit Klasse, ohne Lehrkraft (Sportfest der 6b in der 9. Stunde)
        paket["termine"]!.AsArray().Add(new JsonObject
        {
            ["art"] = "veranstaltung", ["titel"] = "Sportfest", ["von"] = Datum, ["bis"] = Datum, ["stundeVon"] = 9, ["stundeBis"] = 9,
            ["klassen"] = new JsonArray("6b"), ["lehrer"] = new JsonArray(), ["raeume"] = new JsonArray(), ["id"] = 7002,
        });
        tag.Add(new JsonObject
        {
            ["stunde"] = 9, ["fach"] = "", ["klassen"] = new JsonArray("6b"), ["lehrer"] = new JsonArray(), ["raeume"] = new JsonArray(),
            ["status"] = "zusaetzlich", ["text"] = "Sportfest", ["veranstaltung"] = 7002,
        });
        var r = await s.PaketSendenAsync(paket);
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return s;
    }

    private static IEnumerable<JsonNode> Karten(JsonNode plan, int stunde) =>
        plan["karten"]!.AsArray().Select(k => k!).Where(k => k["datum"]!.GetValue<string>() == Datum && k["von"]!.GetValue<int>() <= stunde && k["bis"]!.GetValue<int>() >= stunde);

    private static int? Schluessel(JsonNode k) => k["klassenbuchSchluessel"]?.GetValue<int?>();

    private static async Task<JsonNode> Anwesenheit(HttpClient c, int stunde, int unterricht) =>
        await Testserver.HolenAsync(c, $"/api/app/klassenbuch/anwesenheit?datum={Datum}&stunde={stunde}&unterricht={unterricht}");

    private static async Task<JsonNode> Stunde(HttpClient c, int stunde, int unterricht) =>
        await Testserver.HolenAsync(c, $"/api/app/klassenbuch/stunde?datum={Datum}&stunde={stunde}&unterricht={unterricht}");

    private static async Task LehrstoffSpeichern(HttpClient c, int stunde, int unterricht, string thema) =>
        await Testserver.JsonAsync(await c.PutAsJsonAsync("/api/app/klassenbuch/stunde", new { datum = Datum, stunde, unterricht, thema }));

    private static async Task Kontrollieren(HttpClient c, int stunde, int unterricht, params int[] fehlend) =>
        await Testserver.JsonAsync(await c.PutAsJsonAsync("/api/app/klassenbuch/anwesenheit",
            new { datum = Datum, stunde, unterricht, eintraege = fehlend.Select(id => new { schuelerId = id, art = "fehlt", minuten = 0 }).ToArray() }));

    [Fact]
    public async Task Zusaetzliche_Unterrichtsstunde_vom_Desktop_hat_Anwesenheitskontrolle_und_Lehrstoff_getrennt_vom_regulaeren_Unterricht()
    {
        await using var s = await StartenAsync();
        var ric = await s.AlsAsync("ric", "lehrer", "RIC");
        var mue = await s.AlsAsync("mue", "lehrer", "MUE");
        var stand = s.Dienst<Paketdienst>().Aktuell!;

        // Lehrer- und Klassenplan: dieselbe Zusatzstunde ohne Unterricht, derselbe negative Schlüssel
        var lk = Karten(await Testserver.HolenAsync(ric, $"/api/app/plan?typ=lehrer&element=RIC&datum={Datum}"), 9).Single();
        Assert.Equal("geaendert", lk["status"]!.GetValue<string>());
        Assert.Null(lk["unterricht"]?.GetValue<int?>());
        var key = Schluessel(lk);
        Assert.NotNull(key);
        Assert.True(key < 0);
        var kk = Karten(await Testserver.HolenAsync(ric, $"/api/app/plan?typ=klasse&element=5b&datum={Datum}"), 9).Single();
        Assert.Equal(key, Schluessel(kk));
        // regulärer Unterricht derselben Stunde: eigener Unterricht, kein Schlüssel
        var reg = Karten(await Testserver.HolenAsync(mue, $"/api/app/plan?typ=lehrer&element=MUE&datum={Datum}"), 9).Single();
        Assert.Equal(9001, reg["unterricht"]!.GetValue<int>());
        Assert.Null(Schluessel(reg));

        // Schülerliste: nur die 5b; RIC darf eintragen, MUE nicht
        var anw = await Anwesenheit(ric, 9, key!.Value);
        var erwartet = stand.Schueler.Where(x => x.Klasse == "5b").Select(x => x.Id).Order().ToList();
        Assert.NotEmpty(erwartet);
        Assert.Equal(erwartet, anw["schueler"]!.AsArray().Select(x => x!["id"]!.GetValue<int>()).Order().ToList());
        Assert.Null(anw["geprueft"]?.GetValue<string?>());
        Assert.True((await Stunde(ric, 9, key.Value))["darf"]!.GetValue<bool>());
        Assert.False((await Stunde(mue, 9, key.Value))["darf"]!.GetValue<bool>());

        // „Abwesenheiten kontrolliert“ und Lehrstoff
        await Kontrollieren(ric, 9, key.Value, erwartet[0]);
        await LehrstoffSpeichern(ric, 9, key.Value, "Gedichtanalyse");
        anw = await Anwesenheit(ric, 9, key.Value);
        Assert.NotNull(anw["geprueft"]?.GetValue<string?>());
        Assert.Equal(erwartet[0], anw["fehlzeiten"]!.AsArray().Single()!["schuelerId"]!.GetValue<int>());
        Assert.Equal("Gedichtanalyse", (await Stunde(ric, 9, key.Value))["eintrag"]!["thema"]!.GetValue<string>());

        // gespeichert unter dem Schlüssel – der reguläre Unterricht derselben Stunde bleibt unberührt (und umgekehrt)
        var kb = s.Dienst<Klassenbuchdienst>();
        var eintraege = kb.Zeitraum(DateOnly.Parse(Datum), DateOnly.Parse(Datum)).Where(e => e.Stunde == 9).ToList();
        Assert.Contains(eintraege, e => e.Unterricht == key && e.Lehrer == "RIC" && e.Thema == "Gedichtanalyse" && e.Anwesenheit != null);
        Assert.DoesNotContain(eintraege, e => e.Unterricht == 9001);
        Assert.Null((await Stunde(mue, 9, 9001))["eintrag"]?.AsObject());
        Assert.Null((await Anwesenheit(mue, 9, 9001))["geprueft"]?.GetValue<string?>());
        await LehrstoffSpeichern(mue, 9, 9001, "Schleifen");
        Assert.Equal("Gedichtanalyse", (await Stunde(ric, 9, key.Value))["eintrag"]!["thema"]!.GetValue<string>());

        // offene Stunden: die Zusatzstunde erscheint mit Kontrolle und Lehrstoff
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 14, 18, 0, 0);
        var ricNeu = await s.AlsAsync("ric", "lehrer", "RIC");
        var zeilen = (await Testserver.HolenAsync(ricNeu, "/api/app/klassenbuch/offene-stunden?bereich=heute&art=alle"))["zeilen"]!.AsArray();
        var z = zeilen.Single(x => x!["von"]!.GetValue<int>() == 9)!;
        Assert.Equal(key, z["unterricht"]!.GetValue<int>());
        Assert.True(z["geprueft"]!.GetValue<bool>());
        Assert.True(z["lehrstoff"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Offene_Stunden_fuehren_die_Zusatzstunde_ohne_Lehrstoff()
    {
        await using var s = await StartenAsync();
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 14, 18, 0, 0);
        var ric = await s.AlsAsync("ric", "lehrer", "RIC");
        var offen = (await Testserver.HolenAsync(ric, "/api/app/klassenbuch/offen?tage=1")).AsArray();
        var z = offen.Single(x => x!["von"]!.GetValue<int>() == 9)!;
        Assert.True(z["unterricht"]!.GetValue<int>() < 0);
    }

    [Fact]
    public async Task Veranstaltung_mit_Klasse_und_Lehrkraft_hat_Klassenbuch_ohne_Klassen_bzw_Lehrkraft_nicht()
    {
        await using var s = await StartenAsync();
        var koc = await s.AlsAsync("koc", "lehrer", "KOC");
        var stand = s.Dienst<Paketdienst>().Aktuell!;

        var karte = Karten(await Testserver.HolenAsync(koc, $"/api/app/plan?typ=lehrer&element=KOC&datum={Datum}"), 9).Single();
        Assert.Equal("veranstaltung", karte["status"]!.GetValue<string>());
        Assert.Equal(10, karte["bis"]!.GetValue<int>());
        var key = Schluessel(karte);
        Assert.NotNull(key);
        var klasse = Karten(await Testserver.HolenAsync(koc, $"/api/app/plan?typ=klasse&element=6a&datum={Datum}"), 9)
            .Single(k => k["status"]!.GetValue<string>() == "veranstaltung");
        Assert.Equal(key, Schluessel(klasse));

        var anw = await Anwesenheit(koc, 9, key!.Value);
        Assert.Equal(stand.Schueler.Where(x => x.Klasse == "6a").Select(x => x.Id).Order(), anw["schueler"]!.AsArray().Select(x => x!["id"]!.GetValue<int>()).Order());
        Assert.True((await Stunde(koc, 9, key.Value))["darf"]!.GetValue<bool>());
        await Kontrollieren(koc, 9, key.Value);
        await LehrstoffSpeichern(koc, 9, key.Value, "Museumsführung Antike");
        Assert.NotNull((await Anwesenheit(koc, 9, key.Value))["geprueft"]?.GetValue<string?>());
        Assert.Equal("Museumsführung Antike", (await Stunde(koc, 9, key.Value))["eintrag"]!["thema"]!.GetValue<string>());

        // Lehrerkonferenz (nur Lehrkräfte) und Sportfest ohne Lehrkraft (nur Klasse): kein Klassenbuch
        var mue = await s.AlsAsync("mue", "lehrer", "MUE");
        var konferenz = Karten(await Testserver.HolenAsync(mue, $"/api/app/plan?typ=lehrer&element=MUE&datum={Datum}"), 7).Single();
        Assert.Equal("veranstaltung", konferenz["status"]!.GetValue<string>());
        Assert.Null(Schluessel(konferenz));
        var sportfest = Karten(await Testserver.HolenAsync(mue, $"/api/app/plan?typ=klasse&element=6b&datum={Datum}"), 9)
            .Single(k => k["status"]!.GetValue<string>() == "veranstaltung");
        Assert.Null(Schluessel(sportfest));
    }

    [Fact]
    public async Task Aktivitaet_und_zusaetzlicher_Unterricht_aus_dem_Buchungsmodul_haben_Klassenbuch()
    {
        await using var s = await StartenAsync();
        var admin = await s.AlsAsync("admin");
        var sne = await s.AlsAsync("sne", "lehrer", "SNE");
        var mue = await s.AlsAsync("mue", "lehrer", "MUE");
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        object Termin(int st) => new[] { new { datum = Datum, stundeVon = st, stundeBis = st, raum = (string?)null } };
        // Aktivität mit Klasse und Lehrkraft
        await Testserver.JsonAsync(await admin.PostAsJsonAsync("/api/app/buchen",
            new { art = "aktivitaet", termine = Termin(10), lehrer = "SNE", klassen = new[] { "5b" }, fach = "D", titel = "Förderunterricht" }));
        // Aktivität ohne Klasse: kein Klassenbuch
        await Testserver.JsonAsync(await admin.PostAsJsonAsync("/api/app/buchen",
            new { art = "aktivitaet", termine = Termin(3), lehrer = "SNE", titel = "Teamsitzung" }));
        // zusätzliche Stunde des Unterrichts 9001 (IF, 5a, MUE)
        await Testserver.JsonAsync(await admin.PostAsJsonAsync("/api/app/buchen", new { art = "unterricht", termine = Termin(10), planUnterricht = 9001 }));

        var foerder = Karten(await Testserver.HolenAsync(sne, $"/api/app/plan?typ=lehrer&element=SNE&datum={Datum}"), 10)
            .Single(k => k["text"]!.GetValue<string>() == "Förderunterricht");
        Assert.Equal("veranstaltung", foerder["status"]!.GetValue<string>());
        var key = Schluessel(foerder);
        Assert.NotNull(key);
        var team = Karten(await Testserver.HolenAsync(sne, $"/api/app/plan?typ=lehrer&element=SNE&datum={Datum}"), 3)
            .Single(k => k["text"]!.GetValue<string>() == "Teamsitzung");
        Assert.Null(Schluessel(team));

        var anw = await Anwesenheit(sne, 10, key!.Value);
        Assert.Equal(stand.Schueler.Where(x => x.Klasse == "5b").Select(x => x.Id).Order(), anw["schueler"]!.AsArray().Select(x => x!["id"]!.GetValue<int>()).Order());
        await Kontrollieren(sne, 10, key.Value);
        await LehrstoffSpeichern(sne, 10, key.Value, "Lesetraining");
        Assert.NotNull((await Anwesenheit(sne, 10, key.Value))["geprueft"]?.GetValue<string?>());
        Assert.Equal("Lesetraining", (await Stunde(sne, 10, key.Value))["eintrag"]!["thema"]!.GetValue<string>());

        // zusätzlicher Unterricht: Status „buchung“, eigener Schlüssel (nicht der Unterricht 9001), Schüler*innen der 5a
        var zusatz = Karten(await Testserver.HolenAsync(mue, $"/api/app/plan?typ=lehrer&element=MUE&datum={Datum}"), 10).Single();
        Assert.Equal("buchung", zusatz["status"]!.GetValue<string>());
        var zkey = Schluessel(zusatz);
        Assert.NotNull(zkey);
        Assert.NotEqual(key, zkey);
        var zanw = await Anwesenheit(mue, 10, zkey!.Value);
        Assert.Equal(stand.Schueler.Where(x => x.Klasse == "5a").Select(x => x.Id).Order(), zanw["schueler"]!.AsArray().Select(x => x!["id"]!.GetValue<int>()).Order());
        await LehrstoffSpeichern(mue, 10, zkey.Value, "Algorithmen");
        Assert.Equal("Algorithmen", (await Stunde(mue, 10, zkey.Value))["eintrag"]!["thema"]!.GetValue<string>());
        // SNE hält diese Stunde nicht
        Assert.False((await Stunde(sne, 10, zkey.Value))["darf"]!.GetValue<bool>());

        // Klassenbuch-Übersicht der Klasse führt die Aktivität mit Lehrstoff und Kontrolle
        var ueb = await Testserver.HolenAsync(admin, $"/api/app/klassenbuch/uebersicht?von={Datum}&bis={Datum}&klasse=5b");
        var st = ueb["tage"]!.AsArray().Single()!["stunden"]!.AsArray().Single(x => x!["von"]!.GetValue<int>() == 10)!;
        Assert.Equal(key, st["unterricht"]!.GetValue<int>());
        Assert.Equal("Lesetraining", st["lehrstoff"]!.GetValue<string>());
        Assert.True(st["geprueft"]!.GetValue<bool>());
    }

    [Fact]
    public void Schluessel_ist_negativ_und_haengt_nur_an_Fach_und_Klassen()
    {
        var a = Plandienst.KlassenbuchSchluesselVon("D", new[] { "5b", "5a" });
        Assert.True(a < 0);
        Assert.Equal(a, Plandienst.KlassenbuchSchluesselVon("d", new[] { "5A", "5B" }));
        Assert.NotEqual(a, Plandienst.KlassenbuchSchluesselVon("D", new[] { "5a" }));
        Assert.NotEqual(a, Plandienst.KlassenbuchSchluesselVon("M", new[] { "5a", "5b" }));
    }
}
