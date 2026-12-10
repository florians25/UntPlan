using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using UntPlan.Web.Contracts;
using UntPlanWeb.Api;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Sprechtag im Zusammenspiel mit UntPlanWeb: Abwesenheiten aus der Planung sagen Termine ab und sperren Zeiten (einmalig, robust),
/// Zuordnung bei anderer Schreibweise bzw. neuem Konto, Abwesenheiten löschen und nach dem Abschluss sperren, Räume (Unterricht laut
/// Stundenplan, nicht buchbare Räume, Groß- und Kleinschreibung, Anzahl weiterer Lehrkräfte), Ausdrucke mit Erziehungsberechtigten und
/// Druckansicht, verständliche Fehlermeldungen, Schutz gegen Doppelklicks, Namen „Nachname Vorname“ und Oberfläche (Kopf, Fehlerseite,
/// Offline-Hinweis).
/// </summary>
public partial class SprechtagTests
{
    private static string NameVon(Testserver s, int id) => SprechtagApi.NameVorname(s.Dienst<Paketdienst>().Aktuell!.Schueler.First(x => x.Id == id));

    private static int Anzahl(string text, string teil) => (text.Length - text.Replace(teil, "").Length) / teil.Length;

    [Fact]
    public async Task Krankmeldung_sagt_Termine_ab_sperrt_Zeiten_und_laeuft_nur_einmal()
    {
        await using var s = await Testserver.StartenAsync();
        var uhr = s.Dienst<Uhr>();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kinder = (await Testserver.HolenAsync(lan, Url("/schueler"))).AsArray().Select(x => x!["id"]!.GetValue<int>()).ToList();
        uhr.Fest = new DateTime(2026, 10, 22, 10, 0, 0);
        var (eltern, _) = await ElternAsync(s, admin, "eltern-a", kinder[0]);
        await Testserver.JsonAsync(await eltern.PostAsJsonAsync(Url("/buchen"), new { lehrer = "LAN", abschnitt = 0, beginn = "15:10", schuelerId = kinder[0] }));
        await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 1, beginn = "16:20", ende = "16:30", schuelerId = kinder[0] }));
        var d = s.Dienst<Sprechtagdienst>();
        var stand = s.Dienst<Paketdienst>().Aktuell;
        var rm = s.Dienst<Rueckmeldungsdienst>();
        var plan = s.Dienst<Plandienst>();
        var lanKonto = s.Dienst<Benutzerdienst>().NachLogin("lan")!;

        // Abwesenheit nur vormittags (1. bis 3. Stunde): der Sprechtag am Nachmittag bleibt unberührt
        rm.Abwesenheit(lanKonto, new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), 1, 3, "Fortbildung", "");
        Assert.Equal(0, d.PlanAbwesenheitenUebernehmen(stand));
        Assert.Contains("15:00", (await Testserver.HolenAsync(lan, Url("/frei?abschnitt=0"))).AsArray().Select(x => x!["von"]!.GetValue<string>()));

        // Krankmeldung für den ganzen Tag, dazu fehlerhafte Einträge: Termine werden abgesagt, die Familie benachrichtigt
        rm.Abwesenheit(lanKonto, new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 30), null, null, "Krankheit", "");
        plan.WebAbsenzen = new[]
        {
            new WebAbsenz { Art = "lehrer", Element = "LAN", Von = "kaputt", Bis = "" },
            new WebAbsenz { Art = "lehrer", Element = "LAN", Von = "2026-10-30", Bis = "nie", StundeVon = 99, StundeBis = -4 },
        }.Concat(plan.WebAbsenzen).ToList();
        Assert.Equal(2, d.PlanAbwesenheitenUebernehmen(stand));
        // erneut: nichts mehr abzusagen, keine zweite Benachrichtigung (auch nicht über die regelmäßigen Aufgaben)
        Assert.Equal(0, d.PlanAbwesenheitenUebernehmen(stand));
        d.Aufgaben(stand);
        Assert.Empty((await Testserver.HolenAsync(eltern, Url()))["termine"]!.AsArray());
        // je abgesagtem Termin genau eine Mitteilung
        Assert.Equal(2, Anzahl(await PostAsync(eltern), "Sprechtag: Termin abgesagt"));
        Assert.All(d.Termine(id).Where(x => x.HatZeit), x => Assert.Equal("Die Lehrkraft ist zu dieser Zeit abwesend.", x.Grund));

        // gesperrt: keine freien Zeiten, verständliche Meldung beim Anlegen; die Abwesenheit erscheint in der Ansicht der Lehrkraft
        Assert.Empty((await Testserver.HolenAsync(lan, Url("/frei?abschnitt=0"))).AsArray());
        var text = await FehlerAsync(await admin.PostAsJsonAsync(Url("/termin"), new { lehrer = "LAN", abschnitt = 0, beginn = "15:40", ende = "15:50", schuelerId = kinder[1] }));
        Assert.Contains("Abwesenheit der Lehrkraft laut Planung", text);
        var lk = (await Testserver.HolenAsync(lan, Url()))["lehrkraefte"]![0]!;
        Assert.Equal(2, lk["planAbwesenheiten"]!.AsArray().Count);
        Assert.Equal("15:00", lk["planAbwesenheiten"]![0]!["beginn"]!.GetValue<string>());
    }

    [Fact]
    public async Task Abwesenheit_aus_dem_Desktop_Paket_gilt_auch_bei_anderer_Schreibweise()
    {
        await using var s = await Testserver.StartenAsync();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kinder = (await Testserver.HolenAsync(lan, Url("/schueler"))).AsArray().Select(x => x!["id"]!.GetValue<int>()).ToList();
        await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 0, beginn = "15:00", ende = "15:10", schuelerId = kinder[0] }));
        await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 1, beginn = "16:10", ende = "16:20", schuelerId = kinder[1] }));
        // im Desktop eingetragen: Kürzel klein geschrieben, ab der 10. Stunde (15:55) bis zum Ende des Tages
        var paket = Testserver.Beispielpaket();
        paket["revision"] = paket["revision"]!.GetValue<int>() + 1;
        paket["absenzen"]!.AsArray().Add(new JsonObject { ["art"] = "lehrer", ["element"] = "lan", ["von"] = "2026-10-30", ["bis"] = "2026-10-30", ["stundeVon"] = 10, ["stundeBis"] = 10 });
        Assert.Equal(HttpStatusCode.OK, (await s.PaketSendenAsync(paket)).StatusCode);
        var d = s.Dienst<Sprechtagdienst>();
        // 15:00 liegt vor der Abwesenheit und bleibt, 16:10 wird abgesagt; ab 15:50 ist alles gesperrt
        Assert.Equal(1, d.PlanAbwesenheitenUebernehmen(s.Dienst<Paketdienst>().Aktuell));
        Assert.Equal(new[] { "angefragt", "abgesagt" }, d.Termine(id).OrderBy(x => x.Abschnitt).Select(x => x.Status));
        Assert.Equal(new[] { "15:10", "15:20", "15:30", "15:40" }, (await Testserver.HolenAsync(lan, Url("/frei?abschnitt=0"))).AsArray().Select(x => x!["von"]!.GetValue<string>()));
        Assert.Empty((await Testserver.HolenAsync(lan, Url("/frei?abschnitt=1"))).AsArray());
    }

    [Fact]
    public async Task Kontowechsel_und_Schreibweise_aendern_nichts_an_der_Zuordnung()
    {
        await using var s = await Testserver.StartenAsync();
        var admin = await s.AlsAsync("admin");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kind = Sprechtagdienst.SchuelerDerLehrkraft(s.Dienst<Paketdienst>().Aktuell, "LAN")[0].Id;
        await Testserver.JsonAsync(await admin.PostAsJsonAsync(Url("/termin"), new { lehrer = "LAN", abschnitt = 0, beginn = "15:00", ende = "15:10", schuelerId = kind }));
        await Testserver.JsonAsync(await admin.PostAsJsonAsync(Url("/abwesenheit"), new { lehrer = "lan", abschnitt = 0, beginn = "15:30", ende = "15:40" }));
        await Testserver.JsonAsync(await admin.PutAsJsonAsync(Url("/raum"), new { lehrer = "lan", abschnitt = 0, raum = "R101" }));
        await Testserver.JsonAsync(await admin.PutAsJsonAsync(Url("/raum"), new { lehrer = "LAN", abschnitt = 0, raum = "R102" }));

        // neues Konto derselben Lehrkraft, Kürzel klein geschrieben und anderer Anzeigename
        s.Dienst<Benutzerdienst>().Anlegen("lan-neu", "test-passwort", "lehrer", "lan", "Lehrkraft mit neuem Namen");
        var neu = s.Client();
        Assert.Equal(HttpStatusCode.OK, (await neu.PostAsJsonAsync("/api/app/anmelden", new { login = "lan-neu", passwort = "test-passwort" })).StatusCode);
        var lk = (await Testserver.HolenAsync(neu, Url()))["lehrkraefte"]!.AsArray().Single()!;
        Assert.Equal("LAN", lk["kurz"]!.GetValue<string>());
        Assert.Single(lk["termine"]!.AsArray());
        Assert.Single(lk["abwesenheiten"]!.AsArray());
        Assert.Equal("R102", lk["raeume"]![0]!.GetValue<string>());
        // nur eine Raumzeile, auch nach Eingaben in verschiedener Schreibweise
        var zuordnung = (await Testserver.HolenAsync(admin, Url()))["raumBelegung"]![0]!["zuordnung"]!.AsArray();
        Assert.Equal("R102", Assert.Single(zuordnung)!["raum"]!.GetValue<string>());
        // das neue Konto bearbeitet die bestehenden Einträge
        Assert.Equal(HttpStatusCode.OK, (await neu.DeleteAsync(Url($"/abwesenheit/{lk["abwesenheiten"]![0]!["id"]}"))).StatusCode);
        Assert.Contains(lk["termine"]![0]!["id"]!.GetValue<int>(), (await Testserver.HolenAsync(admin, Url()))["lehrkraefte"]!.AsArray()
            .Single(x => x!["kurz"]!.GetValue<string>() == "LAN")!["termine"]!.AsArray().Select(x => x!["id"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Abwesenheiten_loeschen_und_nach_dem_Abschluss_gesperrt()
    {
        await using var s = await Testserver.StartenAsync();
        var uhr = s.Dienst<Uhr>();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var meldungen = s.Dienst<Rueckmeldungsdienst>().Alle().Count;
        var a = await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/abwesenheit"), new { abschnitt = 0, beginn = "15:00", ende = "15:20" }));
        var b = await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/abwesenheit"), new { abschnitt = 1, beginn = "16:10", ende = "16:20" }));
        // Abwesenheiten des Sprechtags werden nicht in die allgemeinen Abwesenheiten übernommen: dort entsteht und verschwindet nichts
        Assert.Equal(meldungen, s.Dienst<Rueckmeldungsdienst>().Alle().Count);
        Assert.Equal(HttpStatusCode.OK, (await lan.DeleteAsync(Url($"/abwesenheit/{a["id"]}"))).StatusCode);
        Assert.Single((await Testserver.HolenAsync(lan, Url()))["lehrkraefte"]![0]!["abwesenheiten"]!.AsArray());
        Assert.Equal(meldungen, s.Dienst<Rueckmeldungsdienst>().Alle().Count);
        Assert.Contains("bereits gelöscht", await FehlerAsync(await lan.DeleteAsync(Url($"/abwesenheit/{a["id"]}"))));

        // abgeschlossen: weder ändern noch löschen (auch nicht die Administration); die Oberfläche blendet die Knöpfe aus
        uhr.Fest = new DateTime(2026, 10, 31, 10, 0, 0);
        Assert.Contains("abgeschlossen", await FehlerAsync(await lan.DeleteAsync(Url($"/abwesenheit/{b["id"]}"))));
        Assert.Contains("abgeschlossen", await FehlerAsync(await admin.DeleteAsync(Url($"/abwesenheit/{b["id"]}"))));
        Assert.Contains("abgeschlossen", await FehlerAsync(await admin.PostAsJsonAsync(Url("/abwesenheit"), new { id = b["id"]!.GetValue<int>(), lehrer = "LAN", abschnitt = 1, beginn = "16:20", ende = "16:30" })));
        Assert.Contains("abgeschlossen", await FehlerAsync(await lan.PostAsJsonAsync(Url("/abwesenheit"), new { abschnitt = 0, beginn = "15:00", ende = "15:10" })));
        Assert.Single((await Testserver.HolenAsync(lan, Url()))["lehrkraefte"]![0]!["abwesenheiten"]!.AsArray());
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ansichten", "sprechtag.js"));
        Assert.Contains("d.rechte.abwesenheiten && laufend ? `<button type=\"button\" class=\"st-symbol\" data-abw=", js);
        Assert.Contains("data-abw-weg=", js);
        var swift = File.ReadAllText(Path.Combine(Wurzel(), "..", "ios", "UntPlanMobile", "Ansichten", "SprechtagView.swift"));
        Assert.Contains("let darf = a.rechte.abwesenheiten && t.laufend", swift);
        Assert.Contains("Abwesenheit löschen?", swift);
    }

    [Fact]
    public async Task Raeume_Unterricht_nicht_buchbar_Schreibweise_und_Anzahl()
    {
        await using var s = await Testserver.StartenAsync();
        // nur R101 ist in der Raumbuchung buchbar; für den Sprechtag stehen trotzdem alle Räume zur Wahl
        var paket = Testserver.Beispielpaket();
        paket["revision"] = paket["revision"]!.GetValue<int>() + 1;
        paket["elemente"]!["raeume"]![0]!["buchbar"] = true;
        Assert.Equal(HttpStatusCode.OK, (await s.PaketSendenAsync(paket)).StatusCode);
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var fis = await s.AlsAsync("fis", "lehrer", "FIS");
        // Mittwoch, 04.11.2026, 08:00 bis 09:00 (1. und 2. Stunde) und nachmittags
        var konfig = new
        {
            name = "Sprechtag Vormittag", dauer = 10, online = false,
            abschnitte = new[] { new { name = "Vormittag", datum = "2026-11-04", von = "08:00", bis = "09:00" }, new { name = "Abend", datum = "2026-11-04", von = "18:00", bis = "19:00" } },
            phase1Von = "2026-10-15T08:00", phase1Bis = "2026-10-20T18:00", phase2Von = "2026-10-21T08:00", phase2Bis = "2026-10-28T18:00",
            rechte = new { raeumeWaehlen = true, abwesenheitenEintragen = true, termineBearbeiten = true, termineBuchen = true }, regeln = new { },
        };
        var id = await VeroeffentlichtAsync(admin, konfig);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        var belegung = s.Dienst<Buchungsdienst>().RaumBelegung(stand, new DateOnly(2026, 11, 4)).Where(x => x.Art == "unterricht" && x.Stunde is 1 or 2).ToList();
        var besetzt = belegung.Select(x => x.Raum).First();
        var frei = stand.Paket.Elemente.Raeume.Select(r => r.Kurz).First(r => !belegung.Any(x => string.Equals(x.Raum, r, StringComparison.OrdinalIgnoreCase)) && r != "R101");

        var sicht = await Testserver.HolenAsync(lan, Url());
        Assert.Equal(stand.Paket.Elemente.Raeume.Count, sicht["raumListe"]!.AsArray().Count);
        Assert.Contains(sicht["raumListe"]!.AsArray(), r => r!["kurz"]!.GetValue<string>() == frei && !r["buchbar"]!.GetValue<bool>());
        Assert.Contains(sicht["raumBelegung"]![0]!["unterricht"]!.AsArray(), x => x!["raum"]!.GetValue<string>() == besetzt);
        Assert.Empty(sicht["raumBelegung"]![1]!["unterricht"]!.AsArray());

        // durch Unterricht belegt: abgelehnt mit verständlicher Meldung (auch klein geschrieben); abends frei
        Assert.Contains("durch Unterricht belegt", await FehlerAsync(await lan.PutAsJsonAsync(Url("/raum"), new { abschnitt = 0, raum = besetzt.ToLowerInvariant() })));
        await Testserver.JsonAsync(await lan.PutAsJsonAsync(Url("/raum"), new { abschnitt = 1, raum = besetzt }));
        // nicht buchbarer Raum, klein geschrieben: gespeichert in der Schreibweise des Plans
        await Testserver.JsonAsync(await lan.PutAsJsonAsync(Url("/raum"), new { abschnitt = 0, raum = frei.ToLowerInvariant() }));
        await Testserver.JsonAsync(await fis.PutAsJsonAsync(Url("/raum"), new { abschnitt = 0, raum = frei }));
        sicht = await Testserver.HolenAsync(lan, Url());
        Assert.Equal(frei, sicht["lehrkraefte"]![0]!["raeume"]![0]!.GetValue<string>());
        // Anzahl der Lehrkräfte je Raum (die Oberfläche zeigt „1 weitere Lehrkraft“)
        var z = sicht["raumBelegung"]![0]!["zuordnung"]!.AsArray().Single(x => x!["raum"]!.GetValue<string>() == frei.ToUpperInvariant())!;
        Assert.Equal(new[] { "FIS", "LAN" }, z["lehrer"]!.AsArray().Select(x => x!.GetValue<string>()).Order());
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ansichten", "sprechtag.js"));
        Assert.Contains("'weitere Lehrkraft' : 'weitere Lehrkräfte'", js);
        Assert.Contains("${unterricht && !gewaehlt ? 'disabled' : ''}", js);
        var swift = File.ReadAllText(Path.Combine(Wurzel(), "..", "ios", "UntPlanMobile", "Ansichten", "SprechtagView.swift"));
        Assert.Contains(".disabled(unterricht != nil)", swift);
    }

    [Fact]
    public async Task Ausdrucke_mit_Erziehungsberechtigten_und_Druckansicht()
    {
        await using var s = await Testserver.StartenAsync();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kinder = (await Testserver.HolenAsync(lan, Url("/schueler"))).AsArray().Select(x => x!["id"]!.GetValue<int>()).ToList();
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 22, 10, 0, 0);
        var r = await Testserver.JsonAsync(await admin.PostAsJsonAsync("/api/app/admin/benutzer", new { login = "eltern-x", passwort = "eltern-passwort", rolle = "eltern", anzeigename = "Familie Brunnhuber", gesperrt = false, schuelerIds = new[] { kinder[0] } }));
        var eltern = s.Client();
        Assert.Equal(HttpStatusCode.OK, (await eltern.PostAsJsonAsync("/api/app/anmelden", new { login = "eltern-x", passwort = "eltern-passwort" })).StatusCode);
        await Testserver.JsonAsync(await eltern.PostAsJsonAsync(Url("/buchen"), new { lehrer = "LAN", abschnitt = 0, beginn = "15:10", schuelerId = kinder[0] }));
        _ = r;

        // gebuchte Blöcke: Schüler*in (Nachname Vorname) und Erziehungsberechtigte, für Lehrkraft und Administration
        foreach (var c in new[] { lan, admin })
        {
            var antwort = await c.GetAsync(Url("/plan.html?leer=true"));
            Assert.Equal("text/html", antwort.Content.Headers.ContentType!.MediaType);
            var html = await antwort.Content.ReadAsStringAsync();
            Assert.Contains("Familie Brunnhuber", html);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(NameVon(s, kinder[0])), html);
            Assert.Contains("<th>Erziehungsberechtigte</th>", html);
            Assert.Contains("/js/druckansicht.js", html);
        }
        // Erziehungsberechtigte sehen nur ihre eigene Liste
        await FehlerAsync(await eltern.GetAsync(Url("/plan.html")), HttpStatusCode.Forbidden);
        Assert.Contains("Meine Termine am Sprechtag", await eltern.GetStringAsync(Url("/elternplan.html")));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString((await lan.GetByteArrayAsync(Url("/plan.pdf"))).Take(4).ToArray()));

        // zu große Liste: kein Fehler, sondern der Hinweis auf die Druckansicht
        var vorher = SprechtagApi.PdfHoechstzeilen;
        try
        {
            SprechtagApi.PdfHoechstzeilen = 1;
            var gross = await admin.GetAsync(Url("/plan.pdf?leer=true"));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, gross.StatusCode);
            var j = JsonNode.Parse(await gross.Content.ReadAsStringAsync())!;
            Assert.Contains("Druckansicht", j["fehler"]!.GetValue<string>());
            var adresse = j["druckansicht"]!.GetValue<string>();
            Assert.Equal($"/api/app/sprechtag/{id}/plan.html?leer=true", adresse);
            Assert.Contains("<table>", await admin.GetStringAsync(adresse));
        }
        finally { SprechtagApi.PdfHoechstzeilen = vorher; }
        Assert.True(File.Exists(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "druckansicht.js")));
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ansichten", "sprechtag.js"));
        Assert.Contains("j?.druckansicht", js);
        Assert.Contains("Druckansicht öffnen", js);
    }

    [Fact]
    public async Task Verstaendliche_Fehlermeldungen_und_Schutz_gegen_Doppelklicks()
    {
        await using var s = await Testserver.StartenAsync();
        var uhr = s.Dienst<Uhr>();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kinder = (await Testserver.HolenAsync(lan, Url("/schueler"))).AsArray().Select(x => x!["id"]!.GetValue<int>()).ToList();
        var d = s.Dienst<Sprechtagdienst>();

        // zweimal gleichzeitig „Speichern“: je ein Termin, eine Abwesenheit, eine Einladung
        async Task<List<HttpResponseMessage>> Doppelt(Func<Task<HttpResponseMessage>> f) => (await Task.WhenAll(f(), f())).ToList();
        var termin = await Doppelt(() => lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 0, beginn = "15:30", ende = "15:40", schuelerId = kinder[1] }));
        Assert.All(termin, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        var abw = await Doppelt(() => lan.PostAsJsonAsync(Url("/abwesenheit"), new { abschnitt = 0, beginn = "15:00", ende = "15:20", anmerkung = "Konferenz" }));
        Assert.All(abw, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        var einl = await Doppelt(() => lan.PostAsJsonAsync(Url("/einladung"), new { schuelerIds = new[] { kinder[2] } }));
        Assert.Equal(1, (await Task.WhenAll(einl.Select(Testserver.JsonAsync))).Sum(x => x["anzahl"]!.GetValue<int>()));
        Assert.Single(d.Abwesenheiten(id));
        Assert.Single(d.Termine(id), x => x.Status == "angefragt");
        Assert.Single(d.Termine(id), x => x.Status == "einladung");
        // Übersicht: mit Terminen nicht mehr bearbeitbar (Anzahl in einer Abfrage)
        Assert.False((await Testserver.HolenAsync(admin, "/api/app/sprechtag"))["sprechtage"]![0]!["bearbeitbar"]!.GetValue<bool>());

        // Überschneidungen: was überschneidet sich, und wie lässt es sich lösen
        var t1 = await FehlerAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 0, beginn = "15:30", ende = "15:40", schuelerId = kinder[0] }));
        Assert.Contains($"überschneidet sich mit dem Termin 15:30–15:40 Uhr mit {NameVon(s, kinder[1])}", t1);
        Assert.Contains("sagen Sie den bestehenden Termin zuerst ab", t1);
        var t2 = await FehlerAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 0, beginn = "15:10", ende = "15:20", schuelerId = kinder[0] }));
        Assert.Contains("der Abwesenheit 15:00–15:20 Uhr (Konferenz)", t2);
        Assert.Contains("ändern Sie zuerst die Abwesenheit", t2);
        var t3 = await FehlerAsync(await lan.PostAsJsonAsync(Url("/abwesenheit"), new { abschnitt = 0, beginn = "15:10", ende = "15:30" }));
        Assert.Contains("bereits eingetragenen Abwesenheit 15:00–15:20 Uhr", t3);

        // Buchung der Eltern doppelt: ein Termin
        uhr.Fest = new DateTime(2026, 10, 22, 10, 0, 0);
        var (eltern, _) = await ElternAsync(s, admin, "eltern-a", kinder[0]);
        var buchung = await Doppelt(() => eltern.PostAsJsonAsync(Url("/buchen"), new { lehrer = "LAN", abschnitt = 1, beginn = "16:10", schuelerId = kinder[0] }));
        Assert.All(buchung, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        Assert.Single(d.Termine(id), x => x.Status == "bestaetigt");

        // technische Fehler: deutscher Hinweis statt Fehlercode
        var tid = d.Termine(id).Single(x => x.Status == "bestaetigt").Id;
        var t4 = await FehlerAsync(await eltern.PutAsJsonAsync(Url($"/termin/{tid}"), new { abschnitt = 1, beginn = "x" }));
        Assert.Contains(SprechtagApi.TechnischerFehlerText[..40], t4);
        Assert.DoesNotContain("range", t4, StringComparison.OrdinalIgnoreCase);

        // Oberfläche: Knöpfe während des Speicherns gesperrt; Fehlertexte ohne Fehlercode
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ansichten", "sprechtag.js"));
        Assert.True(Anzahl(js, "einmal(async") >= 10);
        Assert.Contains("const fehler = err => fehlerZeigen(new Error(fehlerText(err)));", js);
        var swift = File.ReadAllText(Path.Combine(Wurzel(), "..", "ios", "UntPlanMobile", "Ansichten", "SprechtagView.swift"));
        Assert.Contains(".disabled(!gueltig || speichert)", swift);
    }

    [Fact]
    public async Task Namen_als_Nachname_Vorname_auch_im_Kalender()
    {
        await using var s = await Testserver.StartenAsync();
        var admin = await s.AlsAsync("admin");
        var lan = await s.AlsAsync("lan", "lehrer", "LAN");
        var id = await VeroeffentlichtAsync(admin);
        string Url(string pfad = "") => $"/api/app/sprechtag/{id}{pfad}";
        var kinder = (await Testserver.HolenAsync(lan, Url("/schueler"))).AsArray().Select(x => x!["id"]!.GetValue<int>()).ToList();
        await Testserver.JsonAsync(await lan.PostAsJsonAsync(Url("/termin"), new { abschnitt = 0, beginn = "15:00", ende = "15:10", schuelerId = kinder[0] }));
        var name = NameVon(s, kinder[0]);
        var k = (await Testserver.HolenAsync(lan, "/api/app/sprechtag/start")).AsArray().Single()!;
        Assert.Equal(name, k["eintraege"]![0]!["schueler"]!.GetValue<string>());
        var ical = new Uri((await Testserver.HolenAsync(lan, "/api/app/profil"))["ical"]!.GetValue<string>()).PathAndQuery;
        var kalender = await lan.GetStringAsync(ical);
        Assert.Contains($"SUMMARY:Sprechtag: {name}", kalender);
        Assert.Contains($"UID:sprechtag-{id}-", kalender);
    }

    [Fact]
    public void Oberflaeche_Kopf_Fehlerseite_und_Offline_Hinweis()
    {
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "ansichten", "sprechtag.js"));
        var css = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "css", "sprechtag.css"));
        var swift = File.ReadAllText(Path.Combine(Wurzel(), "..", "ios", "UntPlanMobile", "Ansichten", "SprechtagView.swift"));
        // Kopf: Datum und Status (Phase) in allen Ansichten, auch bei Erziehungsberechtigten
        Assert.Contains("unter: `<div class=\"st-kopf-unter\">${e(t.datumText)} ${pille(t.phase, t.phaseText)}</div>`", js);
        Assert.Equal(3, Anzahl(js, "${e(t.datumText)} ${pille(t.phase, t.phaseText)}"));
        Assert.Contains("let phase = modell.sprechtag?.phaseText ?? karte?.phaseText ?? \"\"", swift);
        // Fehlerseite mit „Erneut versuchen“ und „Zurück zur Übersicht“ (Web und App)
        foreach (var text in new[] { "Erneut versuchen", "Zurück zur Übersicht" })
        {
            Assert.Contains(text, js);
            Assert.Contains(text, swift);
        }
        Assert.Contains(".st-fehlerseite {", css);
        // ohne Internetverbindung: Hinweis (Web: Ereignis „offline“, App: Hinweis nach gescheiterter Verbindung)
        Assert.Contains("window.addEventListener('offline', zeigen);", js);
        Assert.Contains("Keine Internetverbindung.", js);
        Assert.Contains("Keine Internetverbindung.", swift);
        Assert.Contains(".st-offline {", css);
        Assert.DoesNotMatch(@"font-weight:\s*[6-9]00", css);
        // keine Fehlercodes in den Texten
        Assert.DoesNotContain("'Fehler ' +", js);
    }
}
