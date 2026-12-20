using System.Net;
using System.Text.Json.Nodes;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Sprint 29: Pausenaufsicht offen (noch ungeplant: Abwesenheit bzw. Veranstaltung ohne eingetragene Vertretung, mit Grund) bzw. entfallen
/// (nur ausdrücklich: Vertretung „---“),
/// Aufsichtsvertretung im Web mit normalem Label und Hover hinter dem Ort, Zusatzstunden mit allen Lehrkräften als „+“-Label.
/// </summary>
public class AufsichtZusatzTests
{
    private static JsonObject Vertretung(int id, string datum, int stunde, string art, string lehrer, string vertreter, string raum = "", bool nurLehrer = false,
        string fach = "", params string[] klassen) => new()
    {
        ["id"] = id, ["datum"] = datum, ["stunde"] = stunde, ["art"] = art, ["klassen"] = new JsonArray(klassen.Select(k => (JsonNode)JsonValue.Create(k)!).ToArray()),
        ["lehrer"] = lehrer, ["vertreter"] = vertreter, ["fach"] = fach, ["neuesFach"] = fach, ["raum"] = raum, ["neuerRaum"] = raum,
        ["vertrVon"] = "", ["nach"] = "", ["text"] = "", ["nurLehrer"] = nurLehrer,
    };

    private static JsonObject Aufsicht(int tag, int nach, string gang = "Hof") => new()
    {
        ["gang"] = gang, ["tag"] = tag, ["nachStunde"] = nach, ["lehrer"] = "KLE", ["wochen"] = "",
    };

    private static async Task<JsonNode> PlanAsync(JsonObject paket, string typ, string element, string datum)
    {
        await using var s = await Testserver.StartenAsync(false);
        Assert.Equal(HttpStatusCode.OK, (await s.PaketSendenAsync(paket)).StatusCode);
        var c = await s.AlsAsync("admin");
        return await Testserver.HolenAsync(c, $"/api/app/plan?typ={typ}&element={element}&datum={datum}");
    }

    private static string S(JsonNode? n) => n?.GetValue<string>() ?? "";

    [Fact]
    public async Task Aufsicht_offen_bei_Abwesenheit_und_Veranstaltung_Entfall_nur_ausdruecklich()
    {
        var paket = Testserver.Beispielpaket();
        paket["revision"] = 290;
        paket["pausenaufsichten"] = new JsonArray(
            Aufsicht(0, 2),                 // Mo: KLE abwesend, keine Vertretung eingetragen → offen (Abwesenheit)
            Aufsicht(1, 2),                 // Di: Vertretung „---“ → entfall
            Aufsicht(2, 2), Aufsicht(2, 5), // Mi: Exkursion 2.–4. Stunde → Pause nach 2 offen, nach 5 regulär
            Aufsicht(3, 2),                 // Do: Vertretung durch RIC → vertreten
            Aufsicht(4, 1));                // Fr: abwesend, Vertretung offen („???“) → vertreten (nicht entfall)
        var absenzen = paket["absenzen"]!.AsArray();
        foreach (var x in absenzen.Where(x => S(x!["element"]) == "KLE").ToList()) absenzen.Remove(x);
        absenzen.Add(new JsonObject { ["art"] = "lehrer", ["element"] = "KLE", ["von"] = "2026-10-12", ["bis"] = "2026-10-12", ["stundeVon"] = 1, ["stundeBis"] = 10, ["grund"] = "Krank" });
        absenzen.Add(new JsonObject { ["art"] = "lehrer", ["element"] = "KLE", ["von"] = "2026-10-16", ["bis"] = "2026-10-16", ["stundeVon"] = 1, ["stundeBis"] = 10 });
        paket["termine"]!.AsArray().Add(new JsonObject
        {
            ["art"] = "veranstaltung", ["titel"] = "Exkursion Bonn", ["von"] = "2026-10-14", ["bis"] = "2026-10-14", ["stundeVon"] = 2, ["stundeBis"] = 4,
            ["klassen"] = new JsonArray(), ["lehrer"] = new JsonArray("KLE"), ["raeume"] = new JsonArray(),
        });
        var vertretungen = paket["vertretungen"]!.AsArray();
        foreach (var v in vertretungen.Where(v => S(v!["art"]) == "Pausenaufsicht" && (S(v["lehrer"]) == "KLE" || S(v["vertreter"]) == "KLE")).ToList()) vertretungen.Remove(v);
        vertretungen.Add(Vertretung(9701, "2026-10-13", 2, "Pausenaufsicht", "KLE", "---", "Hof", true));
        vertretungen.Add(Vertretung(9702, "2026-10-15", 2, "Pausenaufsicht", "KLE", "RIC", "Hof", true));
        vertretungen.Add(Vertretung(9703, "2026-10-16", 1, "Pausenaufsicht", "KLE", "???", "Hof", true));

        var plan = await PlanAsync(paket, "lehrer", "KLE", "2026-10-12");
        var liste = plan["aufsichten"]!.AsArray().Select(x => x!).ToList();
        JsonNode Eine(string datum, int nach) => liste.Single(x => S(x["datum"]) == datum && x["nachStunde"]!.GetValue<int>() == nach);

        var mo = Eine("2026-10-12", 2);
        Assert.Equal("offen", S(mo["status"]));
        Assert.Equal("???", S(mo["lehrer"]));
        Assert.Equal("KLE", S(mo["alt"]));
        Assert.Equal("Abwesenheit", S(mo["grund"]));     // der (vertrauliche) Absenzgrund erscheint nicht
        var di = Eine("2026-10-13", 2);
        Assert.Equal("entfall", S(di["status"]));
        Assert.Equal("KLE", S(di["lehrer"]));
        Assert.Null(di["grund"]);
        var mi = Eine("2026-10-14", 2);
        Assert.Equal("offen", S(mi["status"]));
        Assert.Equal("Exkursion Bonn", S(mi["grund"]));
        Assert.Equal("regulaer", S(Eine("2026-10-14", 5)["status"]));
        var don = Eine("2026-10-15", 2);
        Assert.Equal("vertreten", S(don["status"]));
        Assert.Equal("RIC", S(don["lehrer"]));
        Assert.Equal("KLE", S(don["alt"]));
        var fr = Eine("2026-10-16", 1);
        Assert.Equal("vertreten", S(fr["status"]));
        Assert.Equal("???", S(fr["lehrer"]));
    }

    [Fact]
    public async Task Aufsicht_liefert_Vertretungstext_fuer_die_Details()
    {
        var paket = Testserver.Beispielpaket();
        paket["revision"] = 292;
        paket["pausenaufsichten"] = new JsonArray(Aufsicht(3, 2), Aufsicht(3, 5));
        var vertretungen = paket["vertretungen"]!.AsArray();
        foreach (var v in vertretungen.Where(v => S(v!["art"]) == "Pausenaufsicht").ToList()) vertretungen.Remove(v);
        var mitText = Vertretung(9720, "2026-10-15", 2, "Pausenaufsicht", "KLE", "RIC", "Hof", true);
        mitText["text"] = "  Bitte auch den Eingang im Blick behalten ";
        vertretungen.Add(mitText);

        var kle = (await PlanAsync(paket, "lehrer", "KLE", "2026-10-12"))["aufsichten"]!.AsArray().Select(x => x!).ToList();
        var vertreten = kle.Single(x => S(x["datum"]) == "2026-10-15" && x["nachStunde"]!.GetValue<int>() == 2);
        Assert.Equal("vertreten", S(vertreten["status"]));
        Assert.Equal("Bitte auch den Eingang im Blick behalten", S(vertreten["text"]));
        // reguläre Aufsicht ohne Vertretung: kein Text
        Assert.Null(kle.Single(x => S(x["datum"]) == "2026-10-15" && x["nachStunde"]!.GetValue<int>() == 5)["text"]);

        var ric = (await PlanAsync(paket, "lehrer", "RIC", "2026-10-12"))["aufsichten"]!.AsArray().Select(x => x!).ToList();
        var vertretung = ric.Single(x => S(x["status"]) == "vertretung" && S(x["datum"]) == "2026-10-15");
        Assert.Equal("KLE", S(vertretung["alt"]));
        Assert.Equal("Bitte auch den Eingang im Blick behalten", S(vertretung["text"]));
    }

    [Fact]
    public async Task Zusatzstunde_zeigt_alle_Lehrkraefte_schlicht_ohne_alt_neu()
    {
        var paket = Testserver.Beispielpaket();
        paket["revision"] = 291;
        paket["tage"]!.AsArray().First(t => S(t!["datum"]) == "2026-10-15")!["stunden"]!.AsArray().Add(new JsonObject
        {
            ["stunde"] = 9, ["fach"] = "M", ["klassen"] = new JsonArray("7a"), ["lehrer"] = new JsonArray("KLE", "LAN"), ["raeume"] = new JsonArray("R101"),
            ["status"] = "zusaetzlich", ["vertretung"] = 9710, ["text"] = "",
        });
        paket["vertretungen"]!.AsArray().Add(Vertretung(9710, "2026-10-15", 9, "Zusatzunterricht", "BEC", "KLE", "R101", false, "M", "7a"));
        var plan = await PlanAsync(paket, "klasse", "7a", "2026-10-12");
        var k = plan["karten"]!.AsArray().Single(x => S(x!["datum"]) == "2026-10-15" && x!["von"]!.GetValue<int>() == 9)!;
        Assert.True(k["zusaetzlich"]!.GetValue<bool>());
        var lehrer = k["lehrer"]!.AsArray().Select(w => w!).ToList();
        // vorher „KLE (statt BEC), LAN“ – jetzt jede beteiligte Lehrkraft genau einmal (die ersetzte gleich hinter ihrer Vertretung)
        Assert.Equal(new[] { "KLE", "BEC", "LAN" }, lehrer.Select(w => S(w["k"])));
        // wie in der Vorlage schlicht (ohne Plakette, ohne „+“ – das „+“ trägt die Karte oben rechts)
        Assert.All(lehrer, w => { Assert.Null(w["alt"]); Assert.False(w["neu"]!.GetValue<bool>()); Assert.False(w["plus"]!.GetValue<bool>()); });
        // die Lehrkräfte einer Zusatzstunde sind keine Änderung eines Werts – der Raum ist aber hinzugekommen („+R101“ wie in Vorlage 265),
        // daher unter dem „+“ das Änderungssymbol
        Assert.True(Assert.Single(k["raeume"]!.AsArray())!["plus"]!.GetValue<bool>());
        Assert.Equal(new[] { "plus", "aenderung" }, k["marker"]!.AsArray().Select(x => S(x)));
    }

    [Fact]
    public void ZusatzLehrer_ohne_Platzhalter_und_ohne_Doppelte()
    {
        // CS nimmt teil UND vertritt SN: CS schlicht und als Vertretung (SN ist keine Teilnehmerin)
        var l = Plandienst.ZusatzLehrer(new[] { new Wert("CS"), new Wert("GA"), new Wert("CS", "SN", true), new Wert("---") });
        Assert.Equal(new[] { ("CS", (string?)null), ("GA", null), ("CS", "SN") }, l.Select(w => (w.K, w.Alt)));
        // Teilnehmende schlicht (ohne „+“), die Vertretung bleibt Label
        Assert.Equal(new[] { false, false, true }, l.Select(w => w.Neu));
        // Vertretung durch eine sonst nicht beteiligte Lehrkraft: alle Beteiligten schlicht
        var m = Plandienst.ZusatzLehrer(new[] { new Wert("GA"), new Wert("KLE", "BEC", true) });
        Assert.Equal(new[] { "GA", "KLE", "BEC" }, m.Select(w => w.K));
        Assert.All(m, w => { Assert.False(w.Plus); Assert.False(w.Neu); Assert.Null(w.Alt); });
        Assert.Equal(new[] { Plandienst.OhneLehrkraftZusatz }, Plandienst.ZusatzLehrer(new[] { new Wert("---") }).Select(w => w.K));
    }

    /// <summary>
    /// Web (plangitter.js): Zusatzstunde mit „+“-Labels (nichts durchgestrichen, kein „alt → neu“), vertretene Aufsicht mit normalem
    /// Label und Hover direkt hinter dem Ort, entfallene Aufsicht im Entfall-Stil ohne Label mit Anlass im Tooltip.
    /// </summary>
    [Fact]
    public void Web_Zusatzstunde_und_Aufsichten()
    {
        string? node = null;
        foreach (var kandidat in new[] { "node", "/opt/node22/bin/node", "/usr/bin/node", "/usr/local/bin/node" })
        {
            try
            {
                using var v = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(kandidat, "--version") { RedirectStandardOutput = true, UseShellExecute = false });
                v!.WaitForExit(5000);
                if (v.ExitCode == 0) { node = kandidat; break; }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        var css = Datei("css", "karten.css");
        Assert.Contains(".aufsicht.entfall .auf-text { text-decoration: line-through;", css);
        if (node is null) return;
        var js = new Uri(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "plangitter.js")).AbsoluteUri;
        var skript = Path.Combine(Path.GetTempPath(), "untplan-s29-" + Guid.NewGuid().ToString("N") + ".mjs");
        File.WriteAllText(skript, """
            const stub = () => new Proxy(function () {}, { get: (t, p) => p === Symbol.toPrimitive ? () => '' : p === 'then' ? undefined : stub(), apply: () => stub(), construct: () => stub() });
            globalThis.document = stub(); globalThis.window = globalThis; globalThis.matchMedia = () => stub();
            globalThis.localStorage = { getItem() { return null; }, setItem() {}, removeItem() {} };
            const pg = await import(process.argv[2]);
            let fehler = 0;
            const soll = (html, teil, ja = true) => { if (html.includes(teil) !== ja) { console.error((ja ? 'fehlt: ' : 'unerwartet: ') + teil + ' in ' + html); fehler++; } };
            const plus = k => ({ k, neu: true, plus: true });
            const zusatz = { status: 'geaendert', zusaetzlich: true, fach: 'ZKonf', fachName: 'ZKonf', klassen: [], lehrer: [plus('CS'), plus('GA'), plus('SN')], raeume: [], marker: [], art: 'Zusatzunterricht', text: '' };
            for (const typ of ['klasse', 'lehrer', 'raum']) {
              const html = pg.karteInhalt(zusatz, typ, false);
              for (const t of ['CS', 'GA', 'SN']) soll(html, `<span class="lbl lbl-plus">+${t}</span>`);
              soll(html, 'lbl weg', false);
              soll(html, 'data-hover-alt', false);
              soll(html, 'mk-quadrat', false);
            }
            // reine Fachänderung: kein Label auf der Karte (wie in den Apps)
            const fachNeu = { status: 'geaendert', fach: 'ZBesp', fachAlt: 'ZKonf', fachName: 'ZBesp', klassen: [{ k: '5a' }], lehrer: [{ k: 'WEB' }], raeume: [{ k: 'R101' }], marker: [], art: 'Vertretung', text: '' };
            for (const typ of ['klasse', 'lehrer', 'raum']) {
              const html = pg.karteInhalt(fachNeu, typ, false);
              soll(html, 'ZBesp');
              soll(html, 'class="lbl"', false);
            }
            // Sondereinsatz ohne Fach: die Fachzeile bleibt leer (nie „Sondereinsatz“ auf der Karte)
            const sonder = { status: 'geaendert', zusaetzlich: true, fach: '', fachName: '', klassen: [{ k: '5a' }], lehrer: [plus('WEB')], raeume: [{ k: 'R101' }], marker: [], art: 'Sondereinsatz', text: '' };
            for (const typ of ['klasse', 'lehrer', 'raum']) soll(pg.karteInhalt(sonder, typ, false), 'Sondereins', false);
            // fehlende Lehrkraft: vorerst kein „---“ auf der Karte
            const ohneLk = { status: 'geaendert', zusaetzlich: true, fach: 'ZKonf', fachName: 'ZKonf', klassen: [{ k: '5a' }], lehrer: [{ k: '---' }], raeume: [{ k: 'R101' }], marker: [], art: 'Zusatzunterricht', text: '' };
            for (const typ of ['klasse', 'raum']) { const html = pg.karteInhalt(ohneLk, typ, false); soll(html, '---', false); soll(html, 'ZKonf'); }
            if (pg.ohneLehrkraftPlatzhalter(ohneLk).lehrer.length !== 0) { console.error('Platzhalter nicht entfernt'); fehler++; }
            if (pg.ohneLehrkraftPlatzhalter({ lehrer: [{ k: '---', alt: 'QLA' }] }).lehrer[0].alt !== 'QLA') { console.error('ersetzte Lehrkraft fehlt'); fehler++; }
            const a = (status, lehrer, alt, grund) => ({ datum: '2026-10-12', nachStunde: 2, beginn: '09:30', ende: '09:50', gang: 'Hof', gangName: 'Hof', status, lehrer, alt, grund });
            const liste = pg.tagesListe([], [a('vertreten', 'AD', 'KE'), a('vertretung', 'AD', 'KE'), a('entfall', 'KE', null, 'Abwesenheit')], 'lehrer');
            // Vertretung: normales Label hinter dem Ort, Hover „KE → AD“ – nichts durchgestrichen
            soll(liste, 'Hof <span class="lbl lbl-auf" data-hover="KE → AD" data-hover-alt="KE">AD</span>');
            // offen (noch ungeplant): eingeteilte Lehrkraft durchgestrichen im grünen Label, Hover „Vertretung offen – Anlass“, gestrichelt
            const offen = pg.tagesListe([], [a('offen', '???', 'KE', 'Abwesenheit')], 'lehrer');
            soll(offen, '<div class="aufsicht vertreten offen" ><span class="auf-text">Hof <span class="lbl lbl-auf weg" data-hover="Vertretung offen: Abwesenheit" data-hover-art="dunkel">KE</span>');
            soll(liste, 'lbl-auf weg', false);
            // Entfall: eigene Klasse, kein Label, Anlass im Tooltip
            soll(liste, '<div class="aufsicht entfall" title="Pausenaufsicht Hof 09:30–09:50 (entfällt: Abwesenheit)"><span class="auf-text">Hof</span>');
            if (pg.aufsichtTitel(a('entfall', 'KE')) !== 'Pausenaufsicht Hof 09:30–09:50 (entfällt)') { console.error('Titel ohne Grund'); fehler++; }
            console.log(fehler ? 'fehler' : 'ok');
            process.exit(fehler ? 1 : 0);
            """);
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node, $"\"{skript}\" \"{js}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
            var aus = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(20000);
            Assert.True(p.ExitCode == 0, aus);
        }
        finally { File.Delete(skript); }
    }

    private static string Wurzel()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "UntPlanWeb", "UntPlanWeb.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Datei(params string[] teile) =>
        File.ReadAllText(Path.Combine(new[] { Wurzel(), "src", "UntPlanWeb", "wwwroot" }.Concat(teile).ToArray()));
}
