using System.Net.Http.Json;
using System.Text.Json.Nodes;
using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Schulsimulation (Administration → Schulbetrieb simulieren): Klassenbuch, Abwesenheiten, Verspätungen nur in der 1. bis 3. Stunde, Entschuldigungen
/// der Klassenleitung, Krankmeldungen an die Verteilerliste „Vertretung“ (jeden Schultag, meist nachmittags/abends), Prüfungen (eine je Fach und
/// Halbjahr, nicht in Sport), keine Einträge kranker bzw. ausgenommener Lehrkräfte, Nachholen ohne Doppelungen, Entfernen.
/// </summary>
public class SchulsimulationTests
{
    /// <summary>Montag der Beispielwoche, 06:30: Simulation einschalten (Schulleitung „MUE“ ausgenommen), dann bis Freitagabend laufen lassen.</summary>
    private static async Task<(Testserver S, Schulsimulation Sim, Benutzer Admin)> StartenAsync(DateTime bis, Action<Simulationseinstellungen>? pruefen = null)
    {
        var s = await Testserver.StartenAsync();
        var uhr = s.Dienst<Uhr>();
        var bd = s.Dienst<Benutzerdienst>();
        bd.Anlegen("schulleitung", "test-passwort-1", Rollen.Leitung, "MUE", "Anna Müller");
        var admin = bd.NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        // fester Startwert, damit der Test immer denselben Ablauf sieht (sonst je Installation zufällig)
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var e = sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true });
        pruefen?.Invoke(e);
        uhr.Fest = bis;
        sim.Lauf();
        return (s, sim, admin);
    }

    private static List<T> Liste<T>(Testserver s, string sql, Func<System.Data.Common.DbDataReader, T> f) => s.Dienst<Db>().Liste(sql, f);
    private const string Konten = "(SELECT id FROM benutzer WHERE login LIKE 'sim~%')";

    [Fact]
    public async Task Simulierte_Woche_wie_im_Schulbetrieb()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0), e => Assert.Contains("MUE", e.Ausgenommen ?? new()));
        await using var _ = s;
        var db = s.Dienst<Db>();

        // Klassenbuch: Lehrstoff und Abwesenheitskontrolle zu den meisten gehaltenen Stunden, nie von der ausgenommenen Schulleitung
        var kb = Liste(s, $"SELECT datum, stunde, lehrer, thema, geaendert, anwesenheit FROM klassenbuch WHERE benutzer_id IN {Konten}",
            r => (Datum: r.Text("datum"), Stunde: r.Zahl("stunde"), Lehrer: r.Text("lehrer"), Thema: r.Text("thema"), Geaendert: r.Text("geaendert"), Anwesenheit: r.TextOderNull("anwesenheit")));
        Assert.True(kb.Count(k => k.Thema.Length > 0) > 100, $"Lehrstoff: {kb.Count(k => k.Thema.Length > 0)}");
        Assert.DoesNotContain(kb, k => k.Lehrer == "MUE");
        // frühestens zwei Tage vorher (im Voraus), sonst zu Beginn bzw. nach der Stunde
        Assert.All(kb.Where(k => k.Thema.Length > 0), k => Assert.True(string.CompareOrdinal(k.Geaendert, DateOnly.Parse(k.Datum).AddDays(-2).ToString("yyyy-MM-dd")) >= 0));
        // Einträge mit der Uhrzeit der Simulation (nach Stundenbeginn, nicht alle zur selben Zeit)
        Assert.True(kb.Select(k => k.Geaendert).Distinct().Count() > 50);

        // Abwesenheiten: Verspätungen nur in der 1. bis 3. Stunde; Fehlen über mehrere Stunden eines Tages (keine zufälligen Einzelstunden)
        var fz = Liste(s, $"SELECT schueler_id, datum, stunde, art, status, minuten FROM fehlzeiten WHERE benutzer_id IN {Konten}",
            r => (Id: r.Zahl("schueler_id"), Datum: r.Text("datum"), Stunde: r.Zahl("stunde"), Art: r.Text("art"), Status: r.Text("status")));
        Assert.NotEmpty(fz);
        Assert.All(fz.Where(f => f.Art == "verspaetet"), f => Assert.InRange(f.Stunde, 1, 3));
        var tageJeSchueler = fz.Where(f => f.Art == "fehlt").GroupBy(f => (f.Id, f.Datum)).ToList();
        Assert.True(tageJeSchueler.Average(g => g.Count()) >= 2, "Krankheit gilt für den ganzen Tag");
        // Anteil fehlender Schüler*innen realistisch klein (184 Schüler*innen, 5 Tage)
        Assert.InRange(tageJeSchueler.Count, 5, 184 * 5 / 8);

        // Krankmeldungen an die Verteilerliste „Vertretung“: jeden Schultag mindestens eine, meist nachmittags oder abends
        var liste = Liste(s, "SELECT besitzer_id, name FROM mitteilung_listen", r => r.Text("name"));
        Assert.Contains("Vertretung", liste);
        var meldungen = Liste(s, $"SELECT betreff, text, erstellt, empfaenger_text FROM mitteilungen WHERE absender_id IN {Konten}",
            r => (Betreff: r.Text("betreff"), Text: r.Text("text"), Erstellt: r.Text("erstellt"), An: r.Text("empfaenger_text")));
        Assert.NotEmpty(meldungen);
        Assert.All(meldungen, m => Assert.Equal("Liste: Vertretung", m.An));
        Assert.All(meldungen, m => Assert.DoesNotContain(" – ", m.Text));
        // die Schulleitung (Mitglied der Liste) erhält die Meldungen
        var sl = s.Dienst<Benutzerdienst>().NachLogin("schulleitung")!;
        Assert.Equal(meldungen.Count, s.Dienst<Mitteilungsdienst>().Posteingang(sl.Id).Count);

        // Klassenbucheinträge nur in Klassen, die die Lehrkraft unterrichtet bzw. vertritt
        var vermerke = Liste(s, $"SELECT klasse, lehrer FROM vermerke WHERE benutzer_id IN {Konten}", r => (Klasse: r.Text("klasse"), Lehrer: r.Text("lehrer")));
        Assert.NotEmpty(vermerke);
        // Status der Seite: Zahlen und Ausnahmen
        var status = System.Text.Json.JsonSerializer.SerializeToNode(sim.Status(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.True(status["zahlen"]!["lehrstoff"]!.GetValue<int>() > 100);
    }

    [Fact]
    public async Task Fast_jeden_Schultag_eine_Krankmeldung_mit_Schwerpunkt_am_Abend()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var sim = s.Dienst<Schulsimulation>();
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        // Verteilung der Uhrzeiten ohne „Krankmeldungen nur am Vorabend“ (mit der Einstellung siehe KrankmeldungNurAbendsTests)
        var e = new Simulationseinstellungen { Aktiv = true, Seed = 4711, Start = "2026-10-12 06:00", Ausgenommen = new() { "MUE" }, KrankmeldungenNurAbends = false };
        var start = new DateTime(2026, 10, 12, 6, 0, 0);
        var w = sim.Welt(paket, e, start, new DateTime(2027, 1, 20));
        var tage = w.Tagesliste.Where(d => d > new DateOnly(2026, 10, 12) && d < new DateOnly(2027, 1, 15)).ToList();
        // an den meisten Schultagen beginnt ein Ausfall (im Mittel rund einer, höchstens zwei), nie drei Schultage hintereinander keiner
        var neu = tage.Select(d => w.Ausfaelle.Count(a => !a.Eingetragen && a.Von == d)).ToList();
        Assert.True(neu.Count(n => n > 0) >= tage.Count * 0.65, $"{neu.Count(n => n > 0)} von {tage.Count}");
        Assert.True(neu.Max() <= Schulsimulation.NeueAusfaelleMax);
        Assert.DoesNotContain(Enumerable.Range(0, neu.Count - 2), i => neu[i] + neu[i + 1] + neu[i + 2] == 0);
        Assert.DoesNotContain(w.Ausfaelle, a => a.Lehrer == "MUE");
        // nie zwei Ausfälle derselben Lehrkraft gleichzeitig
        foreach (var g in w.Ausfaelle.GroupBy(a => a.Lehrer))
        {
            var l = g.OrderBy(a => a.Von).ToList();
            for (var i = 1; i < l.Count; i++) Assert.True(l[i].Von > l[i - 1].Bis);
        }
        // Uhrzeiten der ersten Meldungen: überwiegend am Vortag zwischen 11:00 und 20:30, früh morgens nur selten, nachts sehr selten
        var ereignisse = sim.Ereignisse(paket, e, start, start, new DateTime(2027, 1, 15)).Where(x => x.Schluessel.StartsWith("km|") && x.Schluessel.EndsWith("|start")).ToList();
        Assert.True(ereignisse.Count >= tage.Count * 0.65, $"{ereignisse.Count} Erstmeldungen an {tage.Count} Schultagen");
        double Anteil(Func<int, bool> f) => ereignisse.Count(x => f(x.Zeit.Hour)) / (double)ereignisse.Count;
        Assert.True(Anteil(h => h >= 11 && h < 21) > 0.7, $"tagsüber {Anteil(h => h >= 11 && h < 21):P0}");
        Assert.True(Anteil(h => h < 5 || h >= 23) < 0.06, $"nachts {Anteil(h => h < 5 || h >= 23):P1} von {ereignisse.Count}");
        Assert.True(Anteil(h => h >= 5 && h < 8) is > 0.01 and <= 0.12, $"früh morgens {Anteil(h => h >= 5 && h < 8):P0}");
        // gleicher Startwert, gleiche Abläufe (Neustart ohne Doppelungen)
        var w2 = new Schulsimulation(s.Dienst<Db>(), s.Dienst<Uhr>(), s.Dienst<Einstellungen>(), s.Dienst<Paketdienst>(), s.Dienst<Plandienst>(), s.Dienst<Klassenbuchdienst>(),
            s.Dienst<Entschuldigungsdienst>(), s.Dienst<Mitteilungsdienst>(), s.Dienst<Benutzerdienst>(), s.Dienst<Rueckmeldungsdienst>(), s.Dienst<Listendienst>(),
            s.Dienst<Verwaltungsdienst>(), s.Dienst<Sprechtagdienst>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<Schulsimulation>.Instance).Welt(paket, e, start, new DateTime(2027, 1, 20));
        Assert.Equal(w.Ausfaelle.Select(a => $"{a.Lehrer}{a.Von}{a.Bis}"), w2.Ausfaelle.Select(a => $"{a.Lehrer}{a.Von}{a.Bis}"));
        Assert.Equal(w.Schuelerausfaelle.Count, w2.Schuelerausfaelle.Count);
    }

    [Fact]
    public async Task Kranke_und_ausgenommene_Lehrkraefte_tragen_nichts_ein_Pruefungen_je_Fach_und_Halbjahr()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var start = DateTime.Parse(e.Start);
        var w = sim.Welt(paket, e, start, new DateTime(2026, 10, 16, 23, 30, 0));
        var kb = Liste(s, $"SELECT datum, stunde, lehrer FROM klassenbuch WHERE benutzer_id IN {Konten}", r => (Datum: DateOnly.Parse(r.Text("datum")), Stunde: Math.Abs(r.Zahl("stunde")), Lehrer: r.Text("lehrer")));
        var krank = w.Ausfaelle.Where(a => a.Von <= new DateOnly(2026, 10, 16)).ToList();
        Assert.NotEmpty(krank);
        Assert.All(kb, k => Assert.False(w.Krank(k.Lehrer, k.Datum, k.Stunde), $"{k.Lehrer} ist am {k.Datum} krank"));
        Assert.DoesNotContain(kb, k => k.Lehrer == "MUE");
        Assert.DoesNotContain(Liste(s, $"SELECT absender_id FROM mitteilungen m JOIN benutzer b ON b.id = m.absender_id WHERE b.element = 'MUE' AND b.login LIKE 'sim~%'", r => r.Zahl("absender_id")), _ => true);

        // Prüfungen: höchstens eine je Klasse und Fach im Halbjahr, keine in Sport/Religion/Kunst/Musik, höchstens eine je Tag und zwei je Woche
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        var plan = sim.Pruefungsplanung(paket, e, w, hv, hb, start);
        Assert.NotEmpty(plan);
        // Tests (eine Stunde, kurz angekündigt) zählen nicht als Klassenarbeit bzw. Klausur des Fachs
        Assert.All(plan.Where(p => !p.Test).GroupBy(p => (p.Klasse, p.Fach)), g => Assert.Single(g));
        Assert.Contains(plan, p => p.Test);
        Assert.All(plan.Where(p => p.Test), p => { Assert.Equal(p.Von, p.Bis); Assert.True(p.Datum.ToDateTime(TimeOnly.MinValue) - p.Eintragen <= TimeSpan.FromDays(7) || p.Eintragen.Date == start.Date); });
        Assert.DoesNotContain(plan, p => Schulsimulation.StandardOhnePruefung.Contains(p.Fach));
        Assert.DoesNotContain(plan, p => p.Lehrer == "MUE");
        Assert.All(plan.GroupBy(p => (p.Klasse, p.Datum)), g => Assert.Single(g));
        Assert.All(plan.Where(p => !p.Test).GroupBy(p => (p.Klasse, Plandienst.Montag(p.Datum))), g => Assert.True(g.Count() <= 2));
        // gehäuft vor Ferien bzw. dem Halbjahresende: mehr als die Hälfte in den letzten fünf Wochen davor
        var klausuren = plan.Where(p => !p.Test).ToList();
        var tage = s.Dienst<Plandienst>();
        bool VorFerien(DateOnly d) => Enumerable.Range(0, 36).Select(i => d.AddDays(i)).Any(x => x > hb.AddDays(-15) || (Enumerable.Range(0, 5).All(j => tage.Frei(paket, x.AddDays(j)).Frei)));
        Assert.True(klausuren.Count(p => VorFerien(p.Datum)) > klausuren.Count / 2, $"{klausuren.Count(p => VorFerien(p.Datum))} von {klausuren.Count}");
        Assert.All(plan, p => Assert.True(p.Datum >= DateOnly.FromDateTime(start).AddDays(7) && p.Datum <= hb.AddDays(-14)));
        Assert.All(plan, p => Assert.True(p.Eintragen < p.Datum.ToDateTime(TimeOnly.MinValue)));
        var eingetragen = Liste(s, $"SELECT titel, klassen FROM rueckmeldungen WHERE typ = 'klausur' AND benutzer_id IN {Konten}", r => r.Text("titel") + r.Text("klassen"));
        Assert.Equal(eingetragen.Count, eingetragen.Distinct().Count());
        // bis jetzt fällige Einträge sind eingetragen (Klausur in der Oberstufe, Klassenarbeit bzw. Test sonst)
        var jetzt = s.Dienst<Uhr>().Jetzt;
        var faellig = plan.Where(p => p.Eintragen <= jetzt).ToList();
        if (faellig.Count > 0) Assert.NotEmpty(eingetragen);
        if (faellig.Any(p => p.Klasse == "EF" && !p.Test)) Assert.Contains(eingetragen, t => t.StartsWith("Klausur ") && t.Contains("EF"));
        if (faellig.Any(p => p.Klasse != "EF" && !p.Test)) Assert.Contains(eingetragen, t => t.StartsWith("Klassenarbeit "));
        if (faellig.Any(p => p.Test)) Assert.Contains(eingetragen, t => t.StartsWith("Test "));
    }

    [Fact]
    public async Task Nachholen_ohne_Doppelungen_und_Entfernen()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 13, 12, 0, 0));
        await using var _ = s;
        var db = s.Dienst<Db>();
        int Zahl(string sql) => Convert.ToInt32(db.Wert(sql));
        var vorher = (Zahl("SELECT COUNT(*) FROM klassenbuch"), Zahl("SELECT COUNT(*) FROM fehlzeiten"), Zahl("SELECT COUNT(*) FROM mitteilungen"), Zahl("SELECT COUNT(*) FROM rueckmeldungen"));
        Assert.True(vorher.Item1 > 0);
        // erneuter Lauf (wie nach einem Neustart: neue Instanz, Stand zurückgesetzt) trägt nichts doppelt ein
        s.Dienst<Einstellungen>().Schreiben("simulation.stand", sim.Laden().Start);
        var zweite = new Schulsimulation(db, s.Dienst<Uhr>(), s.Dienst<Einstellungen>(), s.Dienst<Paketdienst>(), s.Dienst<Plandienst>(), s.Dienst<Klassenbuchdienst>(),
            s.Dienst<Entschuldigungsdienst>(), s.Dienst<Mitteilungsdienst>(), s.Dienst<Benutzerdienst>(), s.Dienst<Rueckmeldungsdienst>(), s.Dienst<Listendienst>(),
            s.Dienst<Verwaltungsdienst>(), s.Dienst<Sprechtagdienst>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<Schulsimulation>.Instance);
        Assert.Equal(0, zweite.Lauf().Ausgefuehrt);
        Assert.Equal(vorher, (Zahl("SELECT COUNT(*) FROM klassenbuch"), Zahl("SELECT COUNT(*) FROM fehlzeiten"), Zahl("SELECT COUNT(*) FROM mitteilungen"), Zahl("SELECT COUNT(*) FROM rueckmeldungen")));
        // Fortsetzung: nur neue Ereignisse
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 13, 18, 0, 0);
        Assert.True(sim.Lauf().Ausgefuehrt > 0);

        // simulierte Konten erscheinen in keiner Benutzerliste; die Schulleitung kann auf eine Krankmeldung antworten
        Assert.DoesNotContain(s.Dienst<Benutzerdienst>().Alle(), b => b.Login.StartsWith("sim~"));
        var sl = s.Dienst<Benutzerdienst>().NachLogin("schulleitung")!;
        var meldung = s.Dienst<Mitteilungsdienst>().Posteingang(sl.Id).First();
        var absender = Convert.ToInt32(db.Wert("SELECT absender_id FROM mitteilungen WHERE id = @m", Db.P("@m", meldung.Id)));
        s.Dienst<Mitteilungsdienst>().Senden(sl, s.Dienst<Paketdienst>().Aktuell, new[] { $"benutzer:{absender}" }, "AW: " + meldung.Betreff, "Gute Besserung!", false, antwortAuf: meldung.Id);

        // eigene Einträge der Schulleitung bleiben beim Entfernen erhalten
        var eigen = s.Dienst<Klassenbuchdienst>().VermerkAnlegen(admin, s.Dienst<Paketdienst>().Aktuell!, new DateOnly(2026, 10, 13), "5a", null, "Vermerk", "Eigener Eintrag");
        var api = await s.AlsAsync("admin");
        var status = await Testserver.HolenAsync(api, "/api/app/admin/simulation");
        Assert.True(status["zahlen"]!["lehrstoff"]!.GetValue<int>() > 0);
        var r = await Testserver.JsonAsync(await api.PostAsJsonAsync("/api/app/admin/simulation/entfernen", new { }));
        Assert.True(r["entfernt"]!.GetValue<int>() > 0);
        Assert.Equal(0, Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE benutzer_id IN {Konten}"));
        Assert.Equal(0, Zahl("SELECT COUNT(*) FROM benutzer WHERE login LIKE 'sim~%'"));
        Assert.Equal(0, Zahl("SELECT COUNT(*) FROM fehlzeiten"));
        Assert.Equal(0, Zahl("SELECT COUNT(*) FROM rueckmeldungen WHERE typ = 'klausur'"));
        Assert.Equal(1, Zahl($"SELECT COUNT(*) FROM vermerke WHERE id = {eigen.Id}"));
        Assert.False(sim.Laden().Aktiv);
        Assert.Equal(0, sim.Lauf().Ausgefuehrt);
    }

    [Fact]
    public async Task Nur_die_Administration_schaltet_die_Simulation()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var lehrer = await s.AlsAsync("lk", "lehrer", "SCH");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await lehrer.GetAsync("/api/app/admin/simulation")).StatusCode);
        var admin = await s.AlsAsync("admin");
        var d = await Testserver.HolenAsync(admin, "/api/app/admin/simulation");
        Assert.False(d["einstellungen"]!["aktiv"]!.GetValue<bool>());
        Assert.Contains(d["einstellungen"]!["ohnePruefung"]!.AsArray(), x => x!.GetValue<string>() == "SP");
        var neu = await Testserver.JsonAsync(await admin.PutAsJsonAsync("/api/app/admin/simulation", new { aktiv = true, ausgenommen = new[] { "SCH" }, ohnePruefung = new[] { "SP", "KU" }, verteiler = "Vertretung",
            klassenbuch = true, abwesenheiten = true, entschuldigungen = true, krankmeldungen = true, pruefungen = false, sprechtag = false }));
        Assert.True(neu["einstellungen"]!["aktiv"]!.GetValue<bool>());
        Assert.Equal("SCH", neu["einstellungen"]!["ausgenommen"]![0]!.GetValue<string>());
        Assert.True(neu["verteilerVorhanden"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Sprechtag_Einladungen_und_Buchungen_der_Eltern()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var admin = await s.AlsAsync("admin");
        var uhr = s.Dienst<Uhr>();
        uhr.Fest = new DateTime(2026, 10, 12, 6, 0, 0);
        var sj = (await Testserver.HolenAsync(admin, "/api/app/sprechtag"))["schuljahre"]!.AsArray()[0]!["name"]!.GetValue<string>();
        var id = (await Testserver.JsonAsync(await admin.PostAsJsonAsync("/api/app/sprechtag", new { schuljahr = sj })))["id"]!.GetValue<int>();
        await Testserver.JsonAsync(await admin.PutAsJsonAsync($"/api/app/sprechtag/{id}", new
        {
            name = "Elternsprechtag Herbst", dauer = 10, online = false,
            abschnitte = new[] { new { name = "Nachmittag", datum = "2026-10-22", von = "15:00", bis = "19:00" } },
            phase1Von = "2026-10-13T08:00", phase1Bis = "2026-10-14T18:00", phase2Von = "2026-10-15T08:00", phase2Bis = "2026-10-20T18:00",
        }));
        await Testserver.JsonAsync(await admin.PostAsJsonAsync($"/api/app/sprechtag/{id}/veroeffentlichen", new { }));
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Pruefungen = false, Krankmeldungen = false });
        uhr.Fest = new DateTime(2026, 10, 20, 19, 0, 0);
        sim.Lauf();
        var termine = s.Dienst<Sprechtagdienst>().Termine(id);
        Assert.Contains(termine, t => t.ErstelltVon.StartsWith("sim~l.") && t.Art == "einladung");
        Assert.Contains(termine, t => t.Status == "bestaetigt" && t.ErstelltVon.StartsWith("sim~l."));
        Assert.Contains(termine, t => t.Status == "bestaetigt" && t.ErstelltVon.StartsWith("sim~e."));
        // gelegentlich sagen Eltern ab (mit Grund), teils buchen sie danach neu
        var abgesagt = termine.Where(t => t.Status == "abgesagt").ToList();
        Assert.NotEmpty(abgesagt);
        Assert.All(abgesagt, t => Assert.False(string.IsNullOrWhiteSpace(t.Grund)));
        Assert.True(abgesagt.Count <= Math.Max(2, termine.Count(t => t.Status == "bestaetigt") / 4), $"{abgesagt.Count}");
        Assert.Contains(abgesagt, a => termine.Any(t => t.Aktiv && t.SchuelerId == a.SchuelerId && t.Lehrer == a.Lehrer && t.Id > a.Id));
        // je Lehrkraft und Zeit höchstens ein Termin
        Assert.All(termine.Where(t => t.Aktiv).GroupBy(t => (t.Lehrer, t.Abschnitt, t.Beginn)), g => Assert.Single(g));
    }

    [Fact]
    public async Task Pruefungsfaecher_getrennt_nach_Sek_I_und_Oberstufe_mit_Uebernahme_der_alten_Einstellung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var (sekI, sekII) = Schulsimulation.Pruefungsfaecher(paket, new Simulationseinstellungen());
        Assert.Equal(new[] { "D", "E", "F", "L", "M", "S" }, sekI.Order());
        Assert.Contains("BI", sekII);
        Assert.Contains("D", sekII);
        Assert.DoesNotContain("SP", sekII);
        Assert.DoesNotContain("KR", sekII);
        Assert.DoesNotContain("BER", sekII);
        // alte Einstellung „Fächer ohne Prüfungen“ (gespeichert vor den Prüfungsfächern) wird übernommen
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"aktiv":false,"ohnePruefung":["SP","F","CH"]}""");
        var sim = s.Dienst<Schulsimulation>();
        var (altI, altII) = Schulsimulation.Pruefungsfaecher(paket, sim.Laden());
        Assert.DoesNotContain("F", altI);
        Assert.DoesNotContain("CH", altII);
        Assert.DoesNotContain("KR", altII);
        Assert.Contains("M", altI);
        // festgelegte Listen gelten; Planung nur in diesen Fächern, Sek I nur Klassenarbeiten, Oberstufe nur Klausuren
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        var e = sim.Speichern(admin, sim.Laden() with { Aktiv = true, PruefungSekI = new() { "M", "D" }, PruefungSekII = new() { "E", "BI" } });
        var start = DateTime.Parse(e.Start);
        var w = sim.Welt(paket, e, start, start.AddDays(5));
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        var plan = sim.Pruefungsplanung(paket, e, w, hv, hb, start);
        Assert.NotEmpty(plan);
        Assert.All(plan.Where(p => p.Klasse is "EF" or "Q1" or "Q2"), p => Assert.Contains(p.Fach, new[] { "E", "BI" }));
        Assert.All(plan.Where(p => p.Klasse is not ("EF" or "Q1" or "Q2")), p => Assert.Contains(p.Fach, new[] { "M", "D" }));
        var status = System.Text.Json.JsonSerializer.SerializeToNode(sim.Status(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal(new[] { "D", "M" }, status["einstellungen"]!["pruefungSekI"]!.AsArray().Select(x => x!.GetValue<string>()));
    }

    [Fact]
    public async Task Lehrkraefte_aendern_gelegentlich_Raeume_nur_frei_und_im_Voraus()
    {
        var alt = Schulsimulation.Raumaenderungsanteil;
        Schulsimulation.Raumaenderungsanteil = 0.25;
        try
        {
            var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0));
            await using var _ = s;
            var paket = s.Dienst<Paketdienst>().Aktuell!;
            var rm = Liste(s, $"SELECT von, stunde_von, stunde_bis, raeume, unterricht, erstellt, absender FROM rueckmeldungen WHERE typ = 'raumbuchung' AND benutzer_id IN {Konten}",
                r => (Datum: r.Text("von"), Von: r.Zahl("stunde_von"), Bis: r.Zahl("stunde_bis"), Raeume: System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.Text("raeume"))!,
                    Unterricht: r.Zahl("unterricht"), Erstellt: r.Text("erstellt"), Absender: r.Text("absender")));
            Assert.True(rm.Count >= 3, $"Raumänderungen: {rm.Count}");
            var zeiten = paket.Paket.Zeitraster.Stunden.ToDictionary(z => z.Nr, z => z.Beginn);
            // vor Stundenbeginn eingetragen; kein Raum doppelt belegt
            Assert.All(rm, x => Assert.True(string.CompareOrdinal(x.Erstellt.Replace('T', ' ')[..16], $"{x.Datum} {zeiten[x.Von]}") < 0, $"{x.Erstellt} {x.Datum} {x.Von}"));
            foreach (var g in rm.GroupBy(x => x.Datum))
                foreach (var raum in g.SelectMany(x => x.Raeume).Distinct())
                {
                    var belegt = g.Where(x => x.Raeume.Contains(raum)).ToList();
                    for (var i = 0; i < belegt.Count; i++)
                        for (var j = i + 1; j < belegt.Count; j++)
                            Assert.False(belegt[i].Von <= belegt[j].Bis && belegt[j].Von <= belegt[i].Bis && belegt[i].Unterricht != belegt[j].Unterricht, $"{raum} doppelt am {g.Key}");
                }
            Assert.All(rm, x => Assert.NotEqual("MUE", x.Absender));
            // Hinweise an die Klasse (Lehrstoff im Voraus prüft der Test der Zeitpunkte)
            Assert.True(Convert.ToInt32(s.Dienst<Db>().Wert($"SELECT COUNT(*) FROM klassenbuch WHERE notiz_schueler <> '' AND benutzer_id IN {Konten}")) > 0);
            // Entfernen macht die Raumänderungen rückgängig
            sim.Entfernen(admin);
            Assert.Equal(0, Convert.ToInt32(s.Dienst<Db>().Wert("SELECT COUNT(*) FROM rueckmeldungen WHERE typ = 'raumbuchung'")));
        }
        finally { Schulsimulation.Raumaenderungsanteil = alt; }
    }

    [Fact]
    public async Task Pruefungsraum_bei_einem_Teil_der_Klausuren_nur_frei_und_passend()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 12, 6, 30, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var rm = s.Dienst<Rueckmeldungsdienst>();
        var e = sim.Laden();
        Assert.Equal(30, e.Klausurraumanteil);
        var start = DateTime.Parse(e.Start);
        var w = sim.Welt(paket, e, start, start.AddDays(5));
        var plan = Schulsimulation.Halbjahre(paket).SelectMany(h => sim.Pruefungsplanung(paket, e, w, h.Von, h.Bis, start)).ToList();
        var ef = plan.Where(p => p.Klasse == "EF").ToList();
        Assert.NotEmpty(ef);
        // 0 %: immer der Raum der Stunde; 100 %: in der Oberstufe ein eigener freier Klassenraum mindestens gleicher Größe
        Assert.All(ef, p => Assert.Equal(p.Raeume, sim.Pruefungsraeume(paket, e with { Klausurraumanteil = 0 }, p, new Zufall(1))));
        var mit = ef.Select(p => (P: p, R: sim.Pruefungsraeume(paket, e with { Klausurraumanteil = 100 }, p, new Zufall((ulong)p.Datum.DayNumber)))).ToList();
        Assert.Contains(mit, x => !x.R.SequenceEqual(x.P.Raeume));
        foreach (var (p, r) in mit.Where(x => !x.R.SequenceEqual(x.P.Raeume)))
            Assert.All(r, raum =>
            {
                Assert.DoesNotContain(raum, p.Raeume);
                Assert.Equal("Klassenraum", paket.Raeume[raum].Raumart);
                Assert.True(rm.RaumFrei(paket, p.Datum, raum, p.Von, p.Bis));
            });
        // Anteil realistisch: bei 30 % hat nur ein Teil der Oberstufenklausuren einen eigenen Raum
        var beispiel = mit.First(x => !x.R.SequenceEqual(x.P.Raeume)).P;
        var anteil = Enumerable.Range(0, 400).Count(i => !sim.Pruefungsraeume(paket, e, beispiel, new Zufall((ulong)i * 7919 + 3)).SequenceEqual(beispiel.Raeume)) / 400.0;
        Assert.InRange(anteil, 0.15, 0.45);
        // über die Administration einstellbar
        var api = await s.AlsAsync("admin");
        var neu = await Testserver.JsonAsync(await api.PutAsJsonAsync("/api/app/admin/simulation", new { aktiv = true, klausurraumanteil = 150, klassenbuch = true, abwesenheiten = true,
            entschuldigungen = true, krankmeldungen = true, pruefungen = true, sprechtag = true, lehreraktionen = true, verteiler = "Vertretung" }));
        Assert.Equal(100, neu["einstellungen"]!["klausurraumanteil"]!.GetValue<int>());
    }

    /// <summary>Fächer einer echten Schule (technisches Berufskolleg): Kürzel und Langname, wie sie aus dem Desktop-Programm kommen.</summary>
    private static readonly (string Kurz, string Name)[] Unterrichtsfaecher =
    {
        ("D", "Deutsch"), ("M", "Mathematik"), ("E", "Englisch"), ("F", "Fotografie"), ("L", "Latein"), ("S", "Spanisch"), ("BI", "Biologie"), ("CH", "Chemie"),
        ("PH", "Physik"), ("IF", "Informatik"), ("EK", "Erdkunde"), ("GE", "Geschichte"), ("PK", "Politik"), ("WI", "Wirtschaft-Politik"), ("SW", "Sozialwissenschaften"),
        ("PPL", "Praktische Philosophie"), ("KR", "Kath. Religion"), ("ER", "Evang. Religion"), ("KU", "Kunsterziehung"), ("MU", "Musik"), ("SP", "Sport"),
        ("NW", "Naturwissenschaften"), ("GL", "Gesellschaftslehre"), ("SU", "Sachunterricht"), ("FÖ", "Förderunterricht"), ("AERO", "Aerobic"),
        ("AOR", "Arbeitsorganisation und Selbstmanagement"), ("AWE", "Anwendungsentwicklung"), ("BAU", "Bautechnik"), ("BEB", "Bewegungsbildung"),
        ("BS/NW", "Betriebssysteme/Netzwerke"), ("DB", "Datenbanken"), ("DEU", "Deutsch"), ("DM", "Didaktik/Methodik"), ("EO", "Elektronik"), ("EOT", "Elektronik THEORIE"),
        ("ESO", "Erziehung und Soziales"), ("ET", "Elektrotechnik"), ("EW", "Erziehungswissenschaften"), ("ErSo", "Erziehung und Soziales"),
        ("EvP", "Entwicklung vernetzter Prozesse"), ("FEN", "Fachliches Englisch"), ("FPEH", "Fachpraxis Ernährung und Hauswirtschaft"), ("FPEHT", "Fachpraxis Ernährung THEORIE"),
        ("FPH", "Fachpraxis Holz"), ("FPHT", "Fachpraxis Holz THEORIE"), ("FPTX", "Fachpraxis Textil"), ("FU0", "Fachunterricht 0 (IT-Berufe)"), ("FU1", "Fachunterricht 1 (IT-Berufe)"),
        ("GAM", "Gaming"), ("GF", "Gesundheitsförderung"), ("GID", "Gestaltung von IT-Diensten"), ("GS", "Gesundheitswissenschaften"), ("GT", "Gestaltung"),
        ("ING", "Ingenieurtechnik"), ("IT", "Informationstechnik"), ("ITG", "IT-Grundschutz"), ("KB", "Körperbildung"), ("LIT", "Literatur"), ("MB", "Medienbildung"),
        ("MED", "Med. Grundlagen"), ("MIK", "Mikroprozessortechnik"), ("MP", "Mess- und Prozesstechnik"), ("NH-ET", "Nachhilfe Elektrotechnik"), ("NH-M", "Nachhilfe Mathematik"),
        ("PD", "Produktdesign"), ("PE", "Philosophie/Ethik"), ("PHY", "Physik"), ("PK/WW", "Politik/Wirtschaft"), ("POL", "Politik"), ("PRÜ", "Prüfungsvorbereitung"),
        ("PS", "Psychologie/Psychatrie"), ("PSM", "Psychomotorik"), ("PeAr", "Personal- und Arbeitsorganisation"), ("PfGe", "Pflege und Gesundheit"), ("REL", "Religion"),
        ("SEH", "SW-Pkt. Ernähr. u. Hauswirtschaft"), ("SELM", "Selbstmanagement"), ("SOFT", "Software"), ("SOZ", "Soziologie"), ("SPA", "Spanisch"),
        ("SPK", "Sprache/Kommunikation"), ("SPO", "Sport"), ("SPP", "Sozialpäd. Praxis"), ("SPT", "Sozialpäd. Theorie"), ("SOP", "Sozialpädagogik"), ("SuD", "Software und Daten"),
        ("TI", "Technische Informatik"), ("TL", "Trainingslehre"), ("TPH", "HEP Theorie u. Praxis"), ("WW", "Wirtschaftslehre"), ("D-FÖ", "Deutsch - Förderung"),
        ("MDQ", "Mathe (Doppelqualifikation)"), ("DDQ", "Deutsch (Doppelqualifikation)"), ("BZO", "Berufliche Zukunftsorientierung"), ("PL", "Klassenleitungsstunde"),
        ("KL", "Klassenleitungsstunde"), ("KL-ST", "Klassenleiter-Stunde"), ("SOL", "Selbst organisiertes Lernen"), ("VT", "Vertiefungsbereich"),
    };

    private static readonly (string Kurz, string Name)[] KeinUnterricht =
    {
        ("BER", "Bereitschaft"), ("BEREI", "Vertretungsbereitschaft"), ("SPRE", "SPRECHSTUNDE"), ("STDPL", "STUNDENPLANUNG"), ("V-PLA", "VERTRETUNGSPLANUNG"),
        ("VERAN", "Veranstaltung"), ("SL", "Besprechnug"), ("ZBesp", "Besprechnug"), ("ZUSA", "Besprechnug"), ("ZfsL", "Seminar"), ("Beratung", "Beratung"),
        ("HS", "Homeschooling"), ("MPT", "Multiprofessionelles Team"), ("MPTIK", "MPT-Inklusion"), ("MPTIN", "MPT Integration"), ("ZF_BT", "Betreuung"),
        ("ONLIN", "Online/Distanzunterricht"), ("Onl.", "Online"), ("Onl.1", "Online"), ("Onl.2", "Online"),
    };

    [Fact]
    public void Jedes_Unterrichtsfach_hat_Lehrstoff_kein_Lehrstoff_fuer_Nicht_Unterricht()
    {
        foreach (var (k, n) in Unterrichtsfaecher)
        {
            var g = Schulsimulation.Zuordnung(k, n);
            Assert.True(g is not null, $"{k} {n}");
            Assert.True(g!.Id != "allgemein", $"{k} {n} hat keine eigene Fachgruppe");
            Assert.Contains(g.Stufen.Values, l => l.Count > 0);
        }
        foreach (var (k, n) in KeinUnterricht) Assert.Null(Schulsimulation.Zuordnung(k, n));
        // gleiche Kürzel, andere Fächer: der Langname entscheidet
        Assert.Equal("fotografie", Schulsimulation.Zuordnung("F", "Fotografie")!.Id);
        Assert.Equal("franzoesisch", Schulsimulation.Zuordnung("F", "Französisch")!.Id);
        Assert.Equal("klassenleitung", Schulsimulation.Zuordnung("PL", "Klassenleitungsstunde")!.Id);
        Assert.Equal("philosophie", Schulsimulation.Zuordnung("PL", "Philosophie")!.Id);
        Assert.Equal("elektrotechnik", Schulsimulation.Zuordnung("TI", "Technische Informatik")!.Id);
        Assert.Equal("allgemein", Schulsimulation.Zuordnung("XYZ", "Werkstoffprüfung")!.Id);
    }

    [Fact]
    public async Task Lehrstoffreihe_laeuft_fortlaufend_durchs_Schuljahr_passend_zur_Stufe()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 12, 6, 30, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var w = sim.Welt(paket, e, DateTime.Parse(e.Start), DateTime.Parse(e.Start));
        var geprueft = 0;
        foreach (var u in paket.Unterricht.Values.Where(u => u.Zeilen.Count > 0 && u.Zeilen[0].Klassen.Count > 0))
        {
            var z = u.Zeilen[0];
            if (Schulsimulation.Zuordnung(z.Fach, paket.Faecher.TryGetValue(z.Fach, out var f) ? f.Name : null) is not { } g) continue;
            var bloecke = sim.Bloecke(paket, u.Id);
            if (bloecke.Count < 20) continue;
            var texte = bloecke.Select(b => sim.Lehrstoff(paket, w, e, z.Fach, z.Klassen[0], u.Id, b.Tag, b.Von)!).ToList();
            Assert.All(texte, t => Assert.False(string.IsNullOrWhiteSpace(t)));
            Assert.StartsWith(g.Zyklisch ? "Organisatorisches" : "Einstieg ins Schuljahr", texte[0]);
            if (!g.Zyklisch)
                // nach einer vertretenen bzw. entfallenen Stunde geht es mit derselben Stunde weiter (die Reihe rückt nicht weiter)
                for (var i = 1; i < texte.Count; i++)
                    Assert.True(texte[i] != texte[i - 1] || sim.Ausgefallen(paket, u.Id).Contains(bloecke[i - 1]), $"{z.Fach} {z.Klassen[0]}: gleiche Stunde {texte[i]}");
            Assert.DoesNotContain(texte, t => t.Contains('{'));
            // Stufe: Klasse 5 und 6 nie mit Oberstufenthemen
            if (z.Fach == "M" && z.Klassen[0].StartsWith("5")) Assert.DoesNotContain(texte, t => t.Contains("Integralrechnung") || t.Contains("Ableitung"));
            if (z.Fach == "M" && z.Klassen[0] == "EF") Assert.DoesNotContain(texte, t => t.Contains("Brüche"));
            geprueft++;
        }
        Assert.True(geprueft > 10);
        // Prüfungstermine: Wiederholung davor, Prüfung am Termin, Rückgabe danach
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        var p = sim.Pruefungsplanung(paket, e, w, hv, hb, DateTime.Parse(e.Start)).First(x => x.Unterricht > 0);
        var bl = sim.Bloecke(paket, p.Unterricht);
        var pi = bl.IndexOf((p.Datum, p.Von));
        Assert.True(pi > 0);
        var klasse = paket.Unterricht[p.Unterricht].Zeilen[0].Klassen[0];
        var termin = new[] { (p.Datum, p.Von, "Klassenarbeit") };
        string Am(int i) => sim.Lehrstoff(paket, w, e, p.Fach, klasse, p.Unterricht, bl[i].Tag, bl[i].Von, termin)!;
        Assert.StartsWith("Klassenarbeit: ", Am(pi));
        Assert.Contains("Wiederholung zur Klassenarbeit", Am(pi - 1));
        Assert.Contains(Enumerable.Range(pi + 1, 6).Where(i => i < bl.Count), i => Am(i).StartsWith("Rückgabe"));
    }

    [Fact]
    public async Task Krankmeldung_nennt_nur_betroffene_Klassen()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var w = sim.Welt(paket, e, DateTime.Parse(e.Start), new DateTime(2026, 10, 16, 23, 30, 0));
        var meldungen = Liste(s, $"SELECT b.element, m.betreff, m.text, m.erstellt FROM mitteilungen m JOIN benutzer b ON b.id = m.absender_id WHERE b.login LIKE 'sim~l.%'",
            r => (Lehrer: r.Text("element"), Betreff: r.Text("betreff"), Text: r.Text("text"), Erstellt: DateTime.Parse(r.Text("erstellt"))));
        Assert.NotEmpty(meldungen);
        var klassen = paket.Paket.Elemente.Klassen.Select(k => k.Kurz).ToList();
        var geprueft = 0;
        foreach (var m in meldungen.Where(m => !new[] { "gesund", "wieder", "verlänger", "folge", "nachtrag", "update", "au " }.Any(x => (m.Betreff + " ").Contains(x, StringComparison.OrdinalIgnoreCase))))
        {
            // erste Meldung: vor dem ersten Ausfalltag bzw. früh morgens an ihm
            var aa = w.Ausfaelle.Where(x => x.Lehrer == m.Lehrer && (DateOnly.FromDateTime(m.Erstellt) < x.Von || (DateOnly.FromDateTime(m.Erstellt) == x.Von && m.Erstellt.Hour < 8)))
                .OrderBy(x => x.Von).FirstOrDefault();
            // Anfragen an die Vertretungsplanung (Fortbildung, Exkursion …) gehören zu keinem Ausfall
            if (aa is null) continue;
            var a = aa;
            var betroffen = sim.BetroffeneStunden(paket, a, a.Tage[Math.Min(a.Tage.Count - 1, 4)]).SelectMany(b => b.Klassen.Split('/')).ToHashSet();
            var genannt = klassen.Where(k => System.Text.RegularExpressions.Regex.IsMatch(m.Text, $@"(?<![\w]){System.Text.RegularExpressions.Regex.Escape(k)}(?![\w])")).ToList();
            Assert.All(genannt, k => Assert.True(betroffen.Contains(k), $"{m.Lehrer}: {k} ist nicht betroffen ({string.Join(",", betroffen)}; {a.Art.Id} {a.Von}..{a.Bis})\n{m.Text.Replace("\n", " | ")}"));
            geprueft++;
        }
        Assert.True(geprueft > 0);
    }

    [Fact]
    public async Task Vergangenheit_nachpflegen_idempotent_mit_Ausnahmen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var bd = s.Dienst<Benutzerdienst>();
        var sl = bd.Anlegen("schulleitung", "test-passwort-1", Rollen.Leitung, "MUE", "Anna Müller");
        var admin = bd.NachLogin("admin")!;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        uhr.Fest = new DateTime(2026, 10, 14, 10, 0, 0);
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true });
        // eigener Eintrag der Schulleitung (für eine andere Lehrkraft) vorab
        var plan = s.Dienst<Plandienst>();
        var tag = new DateOnly(2026, 10, 8);
        var karte = plan.Karten(paket, tag, Elementtyp.Lehrer, "SCH").First(k => k.Unterricht.HasValue && k.Status == "regulaer");
        s.Dienst<Klassenbuchdienst>().Speichern(sl, paket, tag, karte.Von, karte.Unterricht!.Value, "Eigener Eintrag der Schulleitung", "", null, "", lehrerHinweis: "SCH");
        var db = s.Dienst<Db>();
        int Zahl(string sql) => Convert.ToInt32(db.Wert(sql));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var st = sim.Nachpflegen(paket, sim.Laden(), new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 13));
        Assert.False(st.Laeuft);
        Assert.Equal(st.Tage, st.Fertig);
        Assert.True(st.Eintraege > 200, $"{st.Eintraege} Einträge in {sw.ElapsedMilliseconds} ms");
        var lehrstoff = Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE thema <> '' AND datum < '2026-10-14' AND benutzer_id IN {Konten}");
        Assert.True(lehrstoff > 150);
        // Ausnahmen und eigene Einträge
        Assert.Equal(0, Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE lehrer = 'MUE' AND benutzer_id IN {Konten}"));
        Assert.Equal("Eigener Eintrag der Schulleitung", db.Wert("SELECT thema FROM klassenbuch WHERE datum = '2026-10-08' AND unterricht = @u AND benutzer_id = @b", Db.P("@u", karte.Unterricht), Db.P("@b", sl.Id)));
        Assert.Equal(0, Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM klassenbuch WHERE datum = '2026-10-08' AND unterricht = @u AND thema <> '' AND benutzer_id IN {Konten}", Db.P("@u", karte.Unterricht))));
        // gesammelt nachgetragen, nie in der Zukunft
        var zeiten = Liste(s, $"SELECT datum, geaendert FROM klassenbuch WHERE benutzer_id IN {Konten} AND datum < '2026-10-14'", r => (D: r.Text("datum"), G: r.Text("geaendert")));
        // frühestens am Vorabend (vorausplanende Lehrkräfte), nie in der Zukunft
        Assert.All(zeiten, x => Assert.True(string.CompareOrdinal(x.G, "2026-10-14 10:00") < 0 && string.CompareOrdinal(x.G, DateOnly.Parse(x.D).AddDays(-2).ToString("yyyy-MM-dd")) >= 0));
        Assert.Contains(zeiten, x => DateTime.Parse(x.G).DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday && DateTime.Parse(x.G).Date > DateTime.Parse(x.D));
        // Entschuldigungen nachgepflegt
        Assert.True(Zahl($"SELECT COUNT(*) FROM fehlzeiten WHERE status <> 'offen' AND benutzer_id IN {Konten}") > 0);
        // idempotent: zweiter Lauf trägt nichts ein
        var vorher = (Zahl("SELECT COUNT(*) FROM klassenbuch"), Zahl("SELECT COUNT(*) FROM fehlzeiten"), Zahl("SELECT COUNT(*) FROM vermerke"));
        var zweiter = sim.Nachpflegen(paket, sim.Laden(), new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 13));
        Assert.Equal(0, zweiter.Eintraege + zweiter.Uebersprungen);
        Assert.Equal(vorher, (Zahl("SELECT COUNT(*) FROM klassenbuch"), Zahl("SELECT COUNT(*) FROM fehlzeiten"), Zahl("SELECT COUNT(*) FROM vermerke")));
        // über die Oberfläche als Hintergrundauftrag mit Fortschritt; Entfernen räumt alles weg
        var api = await s.AlsAsync("admin");
        var gestartet = await Testserver.JsonAsync(await api.PostAsJsonAsync("/api/app/admin/simulation/nachpflegen", new { von = "2026-10-01", bis = "2026-10-02" }));
        Assert.True(gestartet["laeuft"]!.GetValue<bool>());
        for (var i = 0; i < 100 && sim.Nachpflegestatus.Laeuft; i++) await Task.Delay(100);
        Assert.False(sim.Nachpflegestatus.Laeuft);
        sim.Entfernen(admin);
        Assert.Equal(0, Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE benutzer_id IN {Konten}"));
        Assert.Equal(1, Zahl("SELECT COUNT(*) FROM klassenbuch WHERE thema = 'Eigener Eintrag der Schulleitung'"));
    }

    [Fact]
    public async Task Berufskolleg_nutzt_die_Liste_Sek_II_mit_den_Faechern_der_Schule()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var paket = Testserver.Beispielpaket();
        var faecher = paket["elemente"]!["faecher"]!.AsArray();
        var id = 9000;
        foreach (var (k, n) in new[] { ("DEU", "Deutsch"), ("POL", "Politik"), ("SPA", "Spanisch"), ("FEN", "Fachliches Englisch"), ("PHY", "Physik"), ("AWE", "Anwendungsentwicklung"),
                     ("ET", "Elektrotechnik"), ("SPO", "Sport"), ("REL", "Religion"), ("BEREI", "Vertretungsbereitschaft"), ("SPRE", "SPRECHSTUNDE"), ("KL-ST", "Klassenleiter-Stunde") })
            faecher.Add(new System.Text.Json.Nodes.JsonObject { ["id"] = id++, ["kurz"] = k, ["name"] = n, ["farbe"] = "" });
        paket["elemente"]!["klassen"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["id"] = id++, ["kurz"] = "ITA21", ["name"] = "IT-Assistenten", ["jahrgang"] = "", ["klassenleitung"] = new System.Text.Json.Nodes.JsonArray(), ["stammraum"] = "", ["farbe"] = "" });
        paket["revision"] = 2;
        Assert.True((await s.PaketSendenAsync(paket)).IsSuccessStatusCode);
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        Assert.Equal("bk", Schulsimulation.Stufe(stand, "ITA21"));
        Assert.Equal("sek1o", Schulsimulation.Stufe(stand, "7a"));
        var (sekI, sekII) = Schulsimulation.Pruefungsfaecher(stand, new Simulationseinstellungen());
        Assert.All(new[] { "DEU", "POL", "SPA", "FEN", "PHY", "AWE", "ET", "D", "M" }, f => Assert.Contains(f, sekII));
        Assert.All(new[] { "SPO", "REL", "BEREI", "SPRE", "KL-ST", "SP", "KR", "BER" }, f => Assert.DoesNotContain(f, sekII));
        Assert.DoesNotContain("AWE", sekI);
        // gespeicherte Listen bleiben gültig
        var (eI, eII) = Schulsimulation.Pruefungsfaecher(stand, new Simulationseinstellungen { PruefungSekII = new() { "DEU" }, PruefungSekI = new() { "M" } });
        Assert.Equal(new[] { "DEU" }, eII);
        Assert.Equal(new[] { "M" }, eI);
    }

    [Fact]
    public async Task Klassenbucheintraege_nur_in_eigenen_bzw_vertretenen_Klassen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        // BRA unterrichtet 7a, aber nicht 6a
        Assert.True(Klassenbuchdienst.UnterrichtetKlasse(stand, "BRA", "7a"));
        Assert.False(Klassenbuchdienst.UnterrichtetKlasse(stand, "BRA", "6a"));
        var bra = await s.AlsAsync("bra", "lehrer", "BRA");
        Assert.True((await bra.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = "2026-10-14", klasse = "7a", art = "Vermerk", text = "Eigene Klasse" })).IsSuccessStatusCode);
        var fremd = await bra.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = "2026-10-14", klasse = "6a", art = "Vermerk", text = "Fremde Klasse" });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, fremd.StatusCode);
        // Schulleitung und Administration: alle Klassen
        var sl = await s.AlsAsync("sl", "leitung", "");
        Assert.True((await sl.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = "2026-10-14", klasse = "6a", art = "Vermerk", text = "Schulleitung" })).IsSuccessStatusCode);
        var admin = await s.AlsAsync("admin");
        Assert.True((await admin.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = "2026-10-14", klasse = "6a", art = "Vermerk", text = "Administration" })).IsSuccessStatusCode);
        // Klassenleitung der 6a
        var leitung = stand.Klassen["6a"].Klassenleitung[0];
        var kl = await s.AlsAsync("kl6a", "lehrer", leitung);
        Assert.True((await kl.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = "2026-10-14", klasse = "6a", art = "Vermerk", text = "Klassenleitung" })).IsSuccessStatusCode);
        // Vertretung: am Tag der vertretenen Stunde auch in einer fremden Klasse
        var plan = s.Dienst<Plandienst>();
        var vertretung = Enumerable.Range(0, 14).Select(i => new DateOnly(2026, 10, 12).AddDays(i))
            .SelectMany(d => stand.Paket.Elemente.Lehrer.SelectMany(l => plan.Karten(stand, d, Elementtyp.Lehrer, l.Kurz)
                .SelectMany(k => k.Klassen.Where(x => x.K.Length > 0 && !Klassenbuchdienst.UnterrichtetKlasse(stand, l.Kurz, x.K)).Select(x => (Tag: d, Lehrer: l.Kurz, Klasse: x.K)))))
            .FirstOrDefault();
        if (vertretung.Lehrer is not null)
        {
            var v = await s.AlsAsync("vertretung", "lehrer", vertretung.Lehrer);
            Assert.True((await v.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = Plandienst.Iso(vertretung.Tag), klasse = vertretung.Klasse, art = "Vermerk", text = "Vertretung" })).IsSuccessStatusCode);
            var anderer = vertretung.Tag.AddDays(vertretung.Tag.DayOfWeek == DayOfWeek.Friday ? 3 : 1);
            if (!plan.Karten(stand, anderer, Elementtyp.Lehrer, vertretung.Lehrer).Any(k => k.Klassen.Any(x => x.K == vertretung.Klasse)))
                Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await v.PostAsJsonAsync("/api/app/klassenbuch/vermerke", new { datum = Plandienst.Iso(anderer), klasse = vertretung.Klasse, art = "Vermerk", text = "x" })).StatusCode);
        }
    }

    /// <summary>Abwesende laut Datenbank (Teilnehmer*innen der Stunde) = Schülerkarten der Stundendetails = Zahlen der Klassenbuchübersicht.</summary>
    private static async Task<List<string>> KartenPruefenAsync(Testserver s, HttpClient c, DateOnly d)
    {
        var plan = s.Dienst<Plandienst>(); var st = s.Dienst<Paketdienst>().Aktuell!; var kb = s.Dienst<Klassenbuchdienst>();
        var fehler = new List<string>();
        foreach (var kl in st.Paket.Elemente.Klassen)
        {
            var ue = await Testserver.HolenAsync(c, $"/api/app/klassenbuch/uebersicht?von={Plandienst.Iso(d)}&bis={Plandienst.Iso(d)}&klasse={kl.Kurz}");
            foreach (var k in plan.Karten(st, d, Elementtyp.Klasse, kl.Kurz).Where(k => k.Unterricht.HasValue && k.Status is "regulaer" or "geaendert"))
            {
                var teil = kb.SchuelerDerStunde(st, k, d).Select(x => x.Id).ToHashSet();
                var db = kb.FehlzeitenZeitraum(d, d).Where(f => f.Stunde >= k.Von && f.Stunde <= k.Bis && teil.Contains(f.SchuelerId)).Select(f => f.SchuelerId).ToHashSet();
                var a = await Testserver.HolenAsync(c, $"/api/app/klassenbuch/anwesenheit?datum={Plandienst.Iso(d)}&stunde={k.Von}&unterricht={k.Unterricht}");
                var karten = a["fehlzeiten"]!.AsArray().Select(x => x!["schuelerId"]!.GetValue<int>()).ToHashSet();
                var std = ue["tage"]!.AsArray().SelectMany(t => t!["stunden"]!.AsArray()).FirstOrDefault(x => x!["unterricht"]!.GetValue<int>() == k.Unterricht && x["von"]!.GetValue<int>() == k.Von);
                var zahl = std is null ? db.Count : std["abwesend"]!.GetValue<int>() + std["verspaetet"]!.GetValue<int>();
                if (!karten.SetEquals(db) || zahl != db.Count) fehler.Add($"{kl.Kurz} {k.Fach} {k.Von}: DB [{string.Join(",", db)}], Karten [{string.Join(",", karten)}], Übersicht {zahl}");
            }
        }
        return fehler;
    }

    [Fact]
    public async Task Abwesenheiten_erscheinen_auf_den_Schuelerkarten_und_in_der_Uebersicht()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 14, 23, 0, 0));
        await using var _ = s;
        var api = await s.AlsAsync("admin");
        // simulierte Abwesenheiten (auch Kurse der Oberstufe: gespeichert unter dem Unterricht der Schülerin bzw. des Schülers)
        foreach (var d in new[] { new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 13), new DateOnly(2026, 10, 14) })
            Assert.Empty(await KartenPruefenAsync(s, api, d));
        // echte Einträge: ganztägige Abwesenheit einer Schülerin der EF über den Abwesenheitsdialog und eine Verspätung in der Stunde
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        var tag = new DateOnly(2026, 10, 15);
        var ef = stand.Schueler.Where(x => x.Klasse == "EF").Select(x => x.Id).ToList();
        await Testserver.JsonAsync(await api.PostAsJsonAsync("/api/app/klassenbuch/abwesenheit", new { schuelerIds = new[] { ef[0] }, von = "2026-10-15T00:00", bis = "2026-10-15T23:59", ganztaegig = true, grund = "K" }));
        var karte = stand.Paket.Elemente.Klassen.Where(k => k.Kurz != "EF").SelectMany(kl => s.Dienst<Plandienst>().Karten(stand, tag, Elementtyp.Klasse, kl.Kurz))
            .Where(k => k.Unterricht.HasValue && k.Status is "regulaer" or "geaendert").OrderBy(k => k.Von).First();
        var fuenf = s.Dienst<Klassenbuchdienst>().SchuelerDerStunde(stand, karte, tag)[0].Id;
        s.Dienst<Uhr>().Fest = Um(tag, karte.Beginn).AddMinutes(10);
        await Testserver.JsonAsync(await api.PutAsJsonAsync("/api/app/klassenbuch/anwesenheit", new { datum = Plandienst.Iso(tag), stunde = karte.Von, unterricht = karte.Unterricht,
            eintraege = new[] { new { schuelerId = fuenf, art = "verspaetet", minuten = 10 } } }));
        var fehler = await KartenPruefenAsync(s, api, tag);
        Assert.Empty(fehler);
        var ue = await Testserver.HolenAsync(api, $"/api/app/klassenbuch/uebersicht?von=2026-10-15&bis=2026-10-15&klasse=EF");
        Assert.All(ue["tage"]![0]!["stunden"]!.AsArray(), x => Assert.True(x!["abwesend"]!.GetValue<int>() >= 1, $"{x["fach"]} {x["von"]}"));
    }

    private static DateTime Um(DateOnly d, string hhmm) => d.ToDateTime(TimeOnly.Parse(hhmm));

    [Fact]
    public async Task Zeitpunkte_Hausaufgaben_ohne_Unterrichtsform_und_Vertretungsstunden()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0));
        await using var _ = s;
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        var beginn = stand.Paket.Zeitraster.Stunden.ToDictionary(z => z.Nr, z => z.Beginn);
        var ereignisse = Liste(s, "SELECT schluessel, zeit, ergebnis FROM simulation_ereignisse WHERE ergebnis = 'ok' AND (schluessel LIKE 'an|%' OR schluessel LIKE 'kb|%')",
            r => (Art: r.Text("schluessel")[..2], Teile: r.Text("schluessel").Split('|'), Zeit: DateTime.Parse(r.Text("zeit"))));
        double Anteil(string art, Func<DateTime, DateTime, bool> f)
        {
            var l = ereignisse.Where(x => x.Art == art).Select(x => (Zeit: x.Zeit, Beginn: Um(DateOnly.Parse(x.Teile[1]), beginn[int.Parse(x.Teile[3])]))).ToList();
            return l.Count(x => f(x.Zeit, x.Beginn)) / (double)l.Count;
        }
        // Abwesenheitskontrolle zu 80 % zu Beginn der Stunde; Lehrstoff zu 70 % zu Beginn, zu 5 % im Voraus
        Assert.InRange(Anteil("an", (z, b) => z >= b && z <= b.AddMinutes(5)), 0.72, 0.9);
        Assert.InRange(Anteil("kb", (z, b) => z >= b && z <= b.AddMinutes(10)), 0.6, 0.82);
        Assert.InRange(Anteil("kb", (z, b) => z < b), 0.0, 0.12);
        // wenige Hausaufgaben, keine Unterrichtsform
        var kb = Liste(s, $"SELECT thema, hausaufgabe, lehrform FROM klassenbuch WHERE thema <> '' AND benutzer_id IN {Konten}", r => (Thema: r.Text("thema"), Ha: r.Text("hausaufgabe"), Lf: r.Text("lehrform")));
        Assert.InRange(kb.Count(x => x.Ha.Length > 0) / (double)kb.Count, 0.0, 0.1);
        Assert.All(kb, x => Assert.Equal("", x.Lf));
        Assert.DoesNotContain(kb, x => x.Thema.Contains("Gruppenarbeit") || x.Thema.Contains("Partnerarbeit") || x.Thema.Contains("Einzelarbeit"));
        Assert.DoesNotContain("Lehrform: ", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "UntPlanWeb", "wwwroot", "js", "stundendetails.js")));
        // Vertretungsstunden: Vertretungsstoff statt der Reihe, die Reihe der Lerngruppe rückt nicht weiter
        var plan = s.Dienst<Plandienst>();
        var vertretungen = Enumerable.Range(0, 5).Select(i => new DateOnly(2026, 10, 12).AddDays(i)).SelectMany(d => stand.Paket.Elemente.Lehrer
            .SelectMany(l => plan.Karten(stand, d, Elementtyp.Lehrer, l.Kurz).Where(k => k.Unterricht.HasValue && k.Status is "regulaer" or "geaendert"
                && Schulsimulation.Vertretungslehrkraft(stand, k, l.Kurz) is not null).Select(k => (Tag: d, Lehrer: l.Kurz, Karte: k)))).ToList();
        Assert.NotEmpty(vertretungen);
        var texte = vertretungen.Select(v => s.Dienst<Db>().Wert("SELECT thema FROM klassenbuch WHERE datum = @d AND unterricht = @u AND lehrer = @l AND thema <> ''",
            Db.P("@d", v.Tag), Db.P("@u", v.Karte.Unterricht), Db.P("@l", v.Lehrer)) as string).Where(t => t is not null).ToList();
        Assert.NotEmpty(texte);
        Assert.All(texte, t => Assert.Matches("Vertretung|Stillarbeit|Arbeitsblatt der Fachlehrkraft", t!));
        var e = sim.Laden();
        var w = sim.Welt(stand, e, DateTime.Parse(e.Start), new DateTime(2026, 10, 16, 23, 30, 0));
        var vt = stand.Paket.Tage.SelectMany(t => t.Stunden.Where(x => x.Status == "vertreten" && x.Unterricht.HasValue).Select(x => (Tag: DateOnly.Parse(t.Datum), x.Stunde, U: x.Unterricht!.Value, x.Fach, Klasse: x.Klassen.FirstOrDefault() ?? "")))
            .First(x => x.Klasse.Length > 0 && sim.Bloecke(stand, x.U).Contains((x.Tag, x.Stunde)));
        var bl = sim.Bloecke(stand, vt.U);
        var j = bl.IndexOf((vt.Tag, vt.Stunde));
        if (j + 1 < bl.Count && bl[j + 1].Tag.DayNumber - bl[j].Tag.DayNumber <= 10)
            Assert.Equal(sim.Lehrstoff(stand, w, e, vt.Fach, vt.Klasse, vt.U, bl[j].Tag, bl[j].Von), sim.Lehrstoff(stand, w, e, vt.Fach, vt.Klasse, vt.U, bl[j + 1].Tag, bl[j + 1].Von));
    }

    [Fact]
    public async Task Verspaetung_beim_Eintreffen_und_Krankmeldungen_ueber_die_Klassenleitung()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 12, 6, 30, 0));
        await using var _ = s;
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var start = DateTime.Parse(e.Start);
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        // Verspätung: zu Stundenbeginn fehlend, beim Eintreffen (Ereigniszeit = Ankunft) als Verspätung
        var alle = sim.Ereignisse(stand, e, start, start, new DateTime(2026, 10, 16, 23, 0, 0));
        var sp = alle.Where(x => x.Schluessel.StartsWith("sp|")).Select(x =>
        {
            var t = x.Schluessel.Split('|');
            var an = alle.FirstOrDefault(y => y.Schluessel.StartsWith($"an|{t[1]}|{t[2]}|{t[3]}|"));
            return (Ereignis: x, Tag: DateOnly.Parse(t[1]), Stunde: int.Parse(t[3]), Schueler: int.Parse(t[4]), Kontrolle: an?.Zeit);
        }).First(x => x.Kontrolle is DateTime k && k < x.Ereignis.Zeit);
        Assert.InRange(sp.Stunde, 1, 3);
        uhr.Fest = sp.Ereignis.Zeit.AddMinutes(-1);
        sim.Lauf();
        Assert.Equal("fehlt", db.Wert("SELECT art FROM fehlzeiten WHERE schueler_id = @s AND datum = @d AND stunde = @n", Db.P("@s", sp.Schueler), Db.P("@d", sp.Tag), Db.P("@n", sp.Stunde)));
        uhr.Fest = sp.Ereignis.Zeit.AddMinutes(1);
        sim.Lauf();
        var zeile = db.Liste("SELECT art, minuten, erstellt FROM fehlzeiten WHERE schueler_id = @s AND datum = @d AND stunde = @n", r => (Art: r.Text("art"), Min: r.Zahl("minuten"), Erstellt: r.Text("erstellt")),
            Db.P("@s", sp.Schueler), Db.P("@d", sp.Tag), Db.P("@n", sp.Stunde)).Single();
        Assert.Equal("verspaetet", zeile.Art);
        Assert.InRange(zeile.Min, 5, 30);
        Assert.Equal(sp.Ereignis.Zeit.ToString("yyyy-MM-dd HH:mm"), zeile.Erstellt);

        // Krankmeldungen: Zeitraum durch die Klassenleitung, sofort entschuldigt, Kontrolle übernimmt die Meldung (keine Doppelerfassung)
        uhr.Fest = new DateTime(2026, 10, 16, 23, 0, 0);
        sim.Lauf();
        var gemeldet = Liste(s, $"SELECT schueler_id, datum, stunde, status, grund, bemerkung FROM fehlzeiten WHERE benutzer_id IN {Konten} AND (bemerkung LIKE '%Krankmeldung%' OR bemerkung LIKE '%Sekretariat%' OR bemerkung LIKE '%Ausbildungsbetrieb%')",
            r => (Id: r.Zahl("schueler_id"), Datum: r.Text("datum"), Status: r.Text("status"), Grund: r.Text("grund"), Bem: r.Text("bemerkung")));
        Assert.NotEmpty(gemeldet);
        Assert.All(gemeldet, g => { Assert.Equal("entschuldigt", g.Status); Assert.Equal("K", g.Grund); });
        // am gemeldeten Tag tragen alle Stunden dieselbe Meldung (die Lehrkräfte übernehmen sie in der Kontrolle)
        foreach (var g in gemeldet.GroupBy(g => (g.Id, g.Datum)))
        {
            var tag = db.Liste("SELECT bemerkung, status FROM fehlzeiten WHERE schueler_id = @s AND datum = @d", r => (Bem: r.Text("bemerkung"), Status: r.Text("status")), Db.P("@s", g.Key.Id), Db.P("@d", g.Key.Datum));
            Assert.All(tag, t => { Assert.Equal(g.First().Bem, t.Bem); Assert.Equal("entschuldigt", t.Status); });
        }
        // der übrige Teil der Krankheiten läuft weiter über die Kontrolle (fehlt, später entschuldigt)
        Assert.True(Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM fehlzeiten WHERE art = 'fehlt' AND status = 'offen' AND benutzer_id IN {Konten}")) > 0);
        Assert.Contains(Schulsimulation.Meldungstext("bs", true, new Zufall(3)).Text, new[] { "Mitteilung vom Ausbildungsbetrieb", "Krankmeldung über den Ausbildungsbetrieb", "Eigene Krankmeldung per E-Mail", "Selbst telefonisch im Sekretariat gemeldet", "Eigene Krankmeldung per Mitteilung" });
        sim.Entfernen(admin);
        Assert.Equal(0, Convert.ToInt32(db.Wert("SELECT COUNT(*) FROM fehlzeiten")));
    }

    [Fact]
    public async Task Erlaubte_Pruefungsraeume_und_ausgeschlossene_Raeume()
    {
        var alt = Schulsimulation.Raumaenderungsanteil;
        Schulsimulation.Raumaenderungsanteil = 0.25;
        try
        {
            var s = await Testserver.StartenAsync();
            await using var _ = s;
            var uhr = s.Dienst<Uhr>();
            var bd = s.Dienst<Benutzerdienst>();
            bd.Anlegen("schulleitung", "test-passwort-1", Rollen.Leitung, "MUE", "Anna Müller");
            var admin = bd.NachLogin("admin")!;
            var sim = s.Dienst<Schulsimulation>();
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            // ausgeschlossen: Computerräume, Turnhalle 2 und alle Fachräume; Prüfungsräume nur R108, R109 und (ausgeschlossen) PH1
            var aus = stand.Paket.Elemente.Raeume.Where(r => r.Raumart is "EDV" or "Fachraum" || r.Kurz == "TH2").Select(r => r.Kurz).ToList();
            uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
            s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
            var e = sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klausurraumanteil = 100, Klausurraeume = new() { "R108", "R109", "PH1" }, RaeumeAusgeschlossen = aus });
            Assert.Equal(new[] { "R108", "R109", "PH1" }, e.Klausurraeume);
            uhr.Fest = new DateTime(2026, 10, 16, 23, 30, 0);
            sim.Lauf();
            // Raumänderungen der Simulation nie in ausgeschlossene Räume
            var rm = Liste(s, $"SELECT raeume FROM rueckmeldungen WHERE typ = 'raumbuchung' AND benutzer_id IN {Konten}", r => System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.Text("raeume"))!);
            Assert.NotEmpty(rm);
            Assert.DoesNotContain(rm.SelectMany(x => x), r => aus.Contains(r));
            // Prüfungsräume nur aus der Liste, ausgeschlossene nie
            e = sim.Laden();
            var start = DateTime.Parse(e.Start);
            var w = sim.Welt(stand, e, start, start);
            var plan = Schulsimulation.Halbjahre(stand).SelectMany(h => sim.Pruefungsplanung(stand, e, w, h.Von, h.Bis, start)).Where(p => p.Klasse == "EF").ToList();
            var gewaehlt = plan.Select(p => (P: p, R: sim.Pruefungsraeume(stand, e, p, new Zufall((ulong)p.Datum.DayNumber)))).Where(x => !x.R.SequenceEqual(x.P.Raeume)).ToList();
            Assert.NotEmpty(gewaehlt);
            Assert.All(gewaehlt.SelectMany(x => x.R), r => Assert.Contains(r, new[] { "R108", "R109" }));
            // ohne Liste: Automatik, aber nie ausgeschlossene Räume
            var auto = plan.SelectMany(p => sim.Pruefungsraeume(stand, e with { Klausurraeume = new(), RaeumeAusgeschlossen = new() { "R108" } }, p, new Zufall((ulong)p.Datum.DayNumber + 1)).Except(p.Raeume)).ToList();
            Assert.DoesNotContain("R108", auto);
            // Admin-Seite liefert die Räume mit Gruppe
            var api = await s.AlsAsync("admin");
            var st = await Testserver.HolenAsync(api, "/api/app/admin/simulation");
            Assert.Contains(st["raeume"]!.AsArray(), x => x!["kurz"]!.GetValue<string>() == "R108");
            Assert.Equal(aus.Count, st["einstellungen"]!["raeumeAusgeschlossen"]!.AsArray().Count);
        }
        finally { Schulsimulation.Raumaenderungsanteil = alt; }
    }

    [Fact]
    public async Task Karten_zeigen_Abwesenheiten_aller_Speicherwege_auch_ohne_Zeile_der_Stunde()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 0, 0));
        await using var _ = s;
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        // Nachpflegen der Vorwoche dazu, dann jede Stunde der beiden Wochen in allen Ansichten (Klassen, Lehrkräfte, Räume) gegen die Karten-API
        sim.Nachpflegen(stand, sim.Laden(), new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 9));
        var api = await s.AlsAsync("admin");
        var fehler = new List<string>();
        foreach (var d in Enumerable.Range(0, 12).Select(i => new DateOnly(2026, 10, 5).AddDays(i)).Where(d => !s.Dienst<Plandienst>().Frei(stand, d).Frei))
            fehler.AddRange(await AlleAnsichtenPruefenAsync(s, api, d));
        Assert.Empty(fehler);
        // Zeitraum-Abwesenheit über mehrere Tage, eine Stunde ohne gespeicherte Zeile (Stunde später in den Plan gekommen bzw. verlegt): die Karte zeigt sie trotzdem
        var db = s.Dienst<Db>();
        var sid = stand.Schueler.First(x => x.Klasse == "6a").Id;
        await Testserver.JsonAsync(await api.PostAsJsonAsync("/api/app/klassenbuch/abwesenheit", new { schuelerIds = new[] { sid }, von = "2026-11-02T00:00", bis = "2026-11-04T23:59", ganztaegig = true, grund = "K" }));
        var mitte = db.Liste("SELECT id, stunde, unterricht FROM fehlzeiten WHERE schueler_id = @s AND datum = '2026-11-03' ORDER BY stunde", r => (Id: r.Zahl("id"), Stunde: r.Zahl("stunde"), U: r.Zahl("unterricht")), Db.P("@s", sid))[1];
        db.Ausfuehren("DELETE FROM fehlzeiten WHERE id = @i", Db.P("@i", mitte.Id));
        var karte = s.Dienst<Plandienst>().Karten(stand, new DateOnly(2026, 11, 3), Elementtyp.Klasse, "6a").First(k => k.Unterricht.HasValue && k.Von <= mitte.Stunde && k.Bis >= mitte.Stunde);
        var a = await Testserver.HolenAsync(api, $"/api/app/klassenbuch/anwesenheit?datum=2026-11-03&stunde={karte.Von}&unterricht={karte.Unterricht}");
        Assert.Contains(a["fehlzeiten"]!.AsArray(), f => f!["schuelerId"]!.GetValue<int>() == sid);
        // eine kontrollierte Stunde bleibt wie gespeichert (z. B. trotz Krankmeldung anwesend)
        var spaeter = s.Dienst<Plandienst>().Karten(stand, new DateOnly(2026, 11, 4), Elementtyp.Klasse, "6a").Where(k => k.Unterricht.HasValue && k.Status == "regulaer").OrderBy(k => k.Von).Last();
        s.Dienst<Uhr>().Fest = new DateTime(2026, 11, 4, 7, 0, 0).Add(TimeSpan.Parse(spaeter.Beginn) - TimeSpan.FromHours(7)).AddMinutes(5);
        await Testserver.JsonAsync(await api.PutAsJsonAsync("/api/app/klassenbuch/anwesenheit", new { datum = "2026-11-04", stunde = spaeter.Von, unterricht = spaeter.Unterricht, eintraege = Array.Empty<object>() }));
        var b = await Testserver.HolenAsync(api, $"/api/app/klassenbuch/anwesenheit?datum=2026-11-04&stunde={spaeter.Von}&unterricht={spaeter.Unterricht}");
        Assert.DoesNotContain(b["fehlzeiten"]!.AsArray(), f => f!["schuelerId"]!.GetValue<int>() == sid);
    }

    /// <summary>Für jede Stunde des Tages in allen Plänen (Klassen, Lehrkräfte, Räume): Abwesende laut Datenbank = Schülerkarten der Stundendetails.</summary>
    private static async Task<List<string>> AlleAnsichtenPruefenAsync(Testserver s, HttpClient c, DateOnly d)
    {
        var plan = s.Dienst<Plandienst>(); var st = s.Dienst<Paketdienst>().Aktuell!; var kb = s.Dienst<Klassenbuchdienst>();
        var fehler = new List<string>();
        var ansichten = st.Paket.Elemente.Klassen.Select(k => (Elementtyp.Klasse, k.Kurz)).Concat(st.Paket.Elemente.Lehrer.Select(l => (Elementtyp.Lehrer, l.Kurz))).Concat(st.Paket.Elemente.Raeume.Select(r => (Elementtyp.Raum, r.Kurz)));
        foreach (var (typ, kurz) in ansichten)
            foreach (var k in plan.Karten(st, d, typ, kurz).Where(k => k.Unterricht.HasValue && k.Klassen.Count > 0 && k.Status is not ("entfall" or "veranstaltung")))
            {
                var teil = kb.SchuelerDerStunde(st, k, d).Select(x => x.Id).ToHashSet();
                var r = await c.GetAsync($"/api/app/klassenbuch/anwesenheit?datum={Plandienst.Iso(d)}&stunde={k.Von}&unterricht={k.Unterricht}");
                if (!r.IsSuccessStatusCode) continue;
                var a = System.Text.Json.Nodes.JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
                var db = kb.FehlzeitenZeitraum(d, d).Where(f => f.Stunde >= k.Von && f.Stunde <= k.Bis && teil.Contains(f.SchuelerId)).Select(f => f.SchuelerId).ToHashSet();
                var karten = a["fehlzeiten"]!.AsArray().Select(x => x!["schuelerId"]!.GetValue<int>()).ToHashSet();
                if (!karten.SetEquals(db)) fehler.Add($"{typ} {kurz} {d} {k.Fach} {k.Von}: DB [{string.Join(",", db)}], Karten [{string.Join(",", karten)}]");
            }
        return fehler;
    }

    [Fact]
    public async Task Fehlquote_je_Tag_realistisch_mit_Winter()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        var tage = Enumerable.Range(0, 320).Select(i => new DateOnly(2026, 9, 2).AddDays(i)).Where(d => !plan.Frei(st, d).Frei).ToList();
        var aus = Schulsimulation.SchuelerausfaelleBerechnen(st, 4711, tage[0], tage[^1], tage);
        double Quote(Func<DateOnly, bool> f)
        {
            var t = tage.Where(f).ToList();
            var tageMitAusfall = aus.Where(a => a.Art is "krank" or "arzt").SelectMany(a => a.Tage).Count(t.Contains);
            return tageMitAusfall / (double)(t.Count * st.Schueler.Count);
        }
        var herbst = Quote(d => d.Month is 9 or 10);
        var winter = Quote(d => d.Month is 12 or 1 or 2);
        Assert.InRange(herbst, 0.04, 0.08);
        Assert.InRange(winter, 0.06, 0.11);
        Assert.True(winter > herbst);
        // mehrtägige Krankheiten überwiegen
        var krank = aus.Where(a => a.Art == "krank").ToList();
        Assert.True(krank.Count(a => a.Tage.Count >= 2) > krank.Count / 2);
        // Bildungsgänge: Vollzeit deutlich höher, Teilzeit-Berufsschule niedriger
        Assert.InRange(0.06 * Fehlquoten.Bildungsgang("bfs"), 0.10, 0.15);
        Assert.InRange(0.06 * Fehlquoten.Bildungsgang("av"), 0.10, 0.15);
        Assert.True(Fehlquoten.Bildungsgang("bs") < 1);
    }

    [Fact]
    public async Task Vertretung_mit_Fachwechsel_aus_dem_Vertretungsplan()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        // Vertretung aus dem Desktop-Programm: am 14.10. vertritt KRU in der 6a (1. Stunde) mit eigenem Fach Mathematik
        var paket = Testserver.Beispielpaket();
        foreach (var t in paket["tage"]!.AsArray().Where(t => t!["datum"]!.GetValue<string>() == "2026-10-14"))
            foreach (var x in t!["stunden"]!.AsArray().Where(x => x!["status"]!.GetValue<string>() == "vertreten" && x["unterricht"]?.GetValue<int>() == 129 && x["stunde"]!.GetValue<int>() == 1))
                x!["fach"] = "M";
        paket["revision"] = 2;
        Assert.True((await s.PaketSendenAsync(paket)).IsSuccessStatusCode);
        var bd = s.Dienst<Benutzerdienst>();
        var sim = s.Dienst<Schulsimulation>();
        var uhr = s.Dienst<Uhr>();
        uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        sim.Speichern(bd.NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true });
        uhr.Fest = new DateTime(2026, 10, 14, 23, 0, 0);
        sim.Lauf();
        var db = s.Dienst<Db>();
        string? Thema(string d, int u, string l, int stunde) => db.Wert("SELECT thema FROM klassenbuch WHERE datum = @d AND unterricht = @u AND lehrer = @l AND stunde <= @s ORDER BY stunde DESC LIMIT 1",
            Db.P("@d", d), Db.P("@u", u), Db.P("@l", l), Db.P("@s", stunde)) as string;
        var fachwechsel = Thema("2026-10-14", 129, "KRU", 1);
        if (fachwechsel is not null) Assert.StartsWith("Vertretung im Fach Mathematik", fachwechsel);
        // übrige Vertretungen des Plans: Vertretungsstoff, die Reihe der Lerngruppe rückt nicht weiter
        foreach (var (d, u, l, st) in new[] { ("2026-10-12", 123, "HAR", 1), ("2026-10-12", 112, "BEC", 3), ("2026-10-14", 160, "SNE", 3) })
            if (Thema(d, u, l, st) is { } t) Assert.Matches("^(Vertretung|Stillarbeit|Arbeitsblatt der Fachlehrkraft)", t);
        Assert.True(new[] { ("2026-10-12", 123, "HAR", 1), ("2026-10-12", 112, "BEC", 3), ("2026-10-14", 160, "SNE", 3), ("2026-10-14", 129, "KRU", 1) }.Count(x => Thema(x.Item1, x.Item2, x.Item3, x.Item4) is not null) >= 2);
    }

    [Fact]
    public async Task Simulationsdaten_nachbessern_an_neue_Einstellungen()
    {
        var alt = Schulsimulation.Raumaenderungsanteil;
        Schulsimulation.Raumaenderungsanteil = 0.25;
        try
        {
            var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 16, 23, 30, 0));
            await using var _ = s;
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            var db = s.Dienst<Db>();
            int Zahl(string sql) => Convert.ToInt32(db.Wert(sql));
            // eigener Eintrag der Administration bleibt; Unterrichtsform-Rest in einem simulierten Eintrag
            var eigen = s.Dienst<Klassenbuchdienst>().VermerkAnlegen(admin, stand, new DateOnly(2026, 10, 13), "5a", null, "Vermerk", "Eigener Eintrag");
            db.Ausfuehren($"UPDATE klassenbuch SET lehrform = 'Gruppenarbeit' WHERE id = (SELECT MIN(id) FROM klassenbuch WHERE benutzer_id IN {Konten})");
            var genutzt = Liste(s, $"SELECT raeume FROM rueckmeldungen WHERE typ = 'raumbuchung' AND status = 'offen' AND benutzer_id IN {Konten}",
                r => System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.Text("raeume"))!).SelectMany(x => x).Distinct().ToList();
            Assert.NotEmpty(genutzt);
            Assert.True(Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE lehrer = 'SCH' AND benutzer_id IN {Konten}") > 0);
            // neue Einstellungen: SCH ausgenommen, die genutzten Räume ausgeschlossen
            var e = sim.Speichern(admin, sim.Laden() with { Ausgenommen = new() { "MUE", "SCH" }, RaeumeAusgeschlossen = genutzt });
            var st = sim.Nachbessern(stand, e, new DateOnly(2026, 9, 2), new DateOnly(2027, 7, 16));
            Assert.True(st.Entfernt + st.Korrigiert > 0);
            Assert.NotEmpty(st.Zusammenfassung);
            Assert.Equal(0, Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE lehrer = 'SCH' AND benutzer_id IN {Konten}"));
            Assert.Equal(0, Zahl($"SELECT COUNT(*) FROM klassenbuch WHERE lehrform <> '' AND benutzer_id IN {Konten}"));
            var rest = Liste(s, $"SELECT raeume FROM rueckmeldungen WHERE typ = 'raumbuchung' AND status = 'offen' AND benutzer_id IN {Konten}",
                r => System.Text.Json.JsonSerializer.Deserialize<List<string>>(r.Text("raeume"))!);
            Assert.DoesNotContain(rest.SelectMany(x => x), genutzt.Contains);
            Assert.Equal(1, Zahl($"SELECT COUNT(*) FROM vermerke WHERE id = {eigen.Id}"));
            // idempotent
            var zweiter = sim.Nachbessern(stand, sim.Laden(), new DateOnly(2026, 9, 2), new DateOnly(2027, 7, 16));
            Assert.True(zweiter.Entfernt + zweiter.Korrigiert == 0, string.Join("; ", zweiter.Zusammenfassung));
            // über die Oberfläche als Hintergrundauftrag
            var api = await s.AlsAsync("admin");
            var gestartet = await Testserver.JsonAsync(await api.PostAsJsonAsync("/api/app/admin/simulation/nachbessern", new { }));
            for (var i = 0; i < 100 && sim.Nachbesserungsstatus.Laeuft; i++) await Task.Delay(100);
            Assert.False(sim.Nachbesserungsstatus.Laeuft);
            Assert.Equal("", sim.Nachbesserungsstatus.Fehler);
        }
        finally { Schulsimulation.Raumaenderungsanteil = alt; }
    }

    /// <summary>Doppelstunde 6b Englisch (WOL, 14.10., 1. und 2. Stunde); in der 2. Stunde ein anderer Raum: zwei getrennte Karten.</summary>
    private static System.Text.Json.Nodes.JsonObject GetrenntesPaket()
    {
        var paket = Testserver.Beispielpaket();
        foreach (var t in paket["tage"]!.AsArray().Where(t => t!["datum"]!.GetValue<string>() == "2026-10-14"))
            foreach (var x in t!["stunden"]!.AsArray().Where(x => x!["unterricht"]?.GetValue<int>() == 139 && x["stunde"]!.GetValue<int>() == 2))
                x!["raeume"] = new System.Text.Json.Nodes.JsonArray("R105");
        paket["revision"] = 2;
        return paket;
    }

    private static List<(int Stunde, string Thema, bool Kontrolliert)> Eintraege139(Testserver s) =>
        s.Dienst<Db>().Liste("SELECT stunde, thema, anwesenheit FROM klassenbuch WHERE datum = '2026-10-14' AND unterricht = 139 AND lehrer = 'WOL' ORDER BY stunde",
            r => (r.Zahl("stunde"), r.Text("thema"), r.TextOderNull("anwesenheit") is not null));

    [Fact]
    public async Task Getrennt_dargestellte_Stunden_eines_Blocks_je_Karte_eintragen()
    {
        // laufender Betrieb: die Karten sind schon getrennt, jede erhält eigene Kontrolle und eigenen Lehrstoff
        {
            var s = await Testserver.StartenAsync();
            await using var _ = s;
            Assert.True((await s.PaketSendenAsync(GetrenntesPaket())).IsSuccessStatusCode);
            var st = s.Dienst<Paketdienst>().Aktuell!;
            var karten = s.Dienst<Plandienst>().Karten(st, new DateOnly(2026, 10, 14), Elementtyp.Lehrer, "WOL").Where(k => k.Unterricht == 139).ToList();
            Assert.Equal(new[] { (1, 1), (2, 2) }, karten.Select(k => (k.Von, k.Bis)));
            var uhr = s.Dienst<Uhr>();
            var sim = s.Dienst<Schulsimulation>();
            uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
            s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
            sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true });
            uhr.Fest = new DateTime(2026, 10, 14, 23, 0, 0);
            sim.Lauf();
            var e = Eintraege139(s);
            Assert.Equal(new[] { 1, 2 }, e.Select(x => x.Stunde));
            Assert.All(e, x => { Assert.True(x.Kontrolliert); Assert.NotEqual("", x.Thema); });
        }
        // erst nachträglich getrennt (Änderung nach der Stunde): das Nachbessern ergänzt die zweite Stunde, ein zweiter Lauf ändert nichts
        {
            var s = await Testserver.StartenAsync();
            await using var _ = s;
            var uhr = s.Dienst<Uhr>();
            var sim = s.Dienst<Schulsimulation>();
            uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
            s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
            sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true });
            uhr.Fest = new DateTime(2026, 10, 14, 23, 0, 0);
            sim.Lauf();
            Assert.Equal(new[] { 1 }, Eintraege139(s).Select(x => x.Stunde));
            Assert.True((await s.PaketSendenAsync(GetrenntesPaket())).IsSuccessStatusCode);
            uhr.Fest = new DateTime(2026, 10, 15, 6, 0, 0);
            var st = s.Dienst<Paketdienst>().Aktuell!;
            var nb = sim.Nachbessern(st, sim.Laden(), new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16));
            Assert.Contains(nb.Zusammenfassung, x => x.StartsWith("Kontrolle bzw. Lehrstoff getrennter Einzelstunden ergänzt"));
            var e = Eintraege139(s);
            Assert.Equal(new[] { 1, 2 }, e.Select(x => x.Stunde));
            Assert.True(e[1].Kontrolliert);
            Assert.NotEqual("", e[1].Thema);
            var zweiter = sim.Nachbessern(st, sim.Laden(), new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16));
            Assert.Equal(0, zweiter.Korrigiert + zweiter.Entfernt);
        }
    }

    [Fact]
    public async Task Krankmeldungen_vielfaeltig_mit_festem_Stil_je_Lehrkraft()
    {
        var (s, sim, _) = await StartenAsync(new DateTime(2026, 10, 12, 7, 0, 0));
        await using var __ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden() with { Start = "2026-09-01 07:00" };
        var m = sim.Krankmeldungsvorschau(paket, e, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 1, 31, 23, 0, 0));
        // rund eine neue Krankmeldung je Schultag (gut 100 Schultage)
        Assert.True(m.Count > 70, $"{m.Count} Meldungen");
        // keine erkennbaren Wiederholungen: fast alle Texte verschieden, viele verschiedene Betreffzeilen und Einstiege
        Assert.True(m.Select(x => x.Text).Distinct().Count() >= m.Count * 0.97, $"{m.Select(x => x.Text).Distinct().Count()} von {m.Count}");
        Assert.True(m.Select(x => x.Betreff).Distinct().Count() >= 40);
        string Einstieg(string t) => t.Split("\n\n").Skip(t.Split("\n\n")[0].EndsWith(',') ? 1 : 0).First();
        Assert.True(m.Select(x => Einstieg(x.Text)).Distinct().Count() >= m.Count * 0.6);
        // verschiedene Gründe und Teilausfälle, Folgemeldungen
        // über mehrere Schuljahre (andere Startwerte) kommen alle Gründe vor
        var mehr = m.Concat(new long[] { 11, 12, 13 }.SelectMany(seed => sim.Krankmeldungsvorschau(paket, e with { Seed = seed }, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0)))).ToList();
        // längere Ausfälle sind selten (im kleinen Kollegium ein bis zwei je Schuljahr): irgendeiner der Gründe
        foreach (var w in new[] { "Fieber", "Migräne", "Magen-Darm", "Rücken", "Corona", "Kind", "operi/Reha/Bandscheib/gebrochen/längerfristig/längere Zeit", "Unfall", "Facharzt", "Pflege", "Zahn" })
            Assert.True(mehr.Any(x => w.Split('/').Any(t => x.Text.Contains(t, StringComparison.OrdinalIgnoreCase) || x.Betreff.Contains(t, StringComparison.OrdinalIgnoreCase))), $"{w} fehlt in {mehr.Count} Meldungen");
        // keine Meldungen nur über die Bescheinigung (die geht an das Sekretariat); ein nachgereichtes Ende nach einer Meldung ohne Ende kommt vor
        Assert.DoesNotContain(mehr, x => x.Betreff.StartsWith("AU") || x.Betreff.Contains("Bescheinigung") || x.Betreff.StartsWith("Update"));
        Assert.Contains(mehr, x => x.Betreff.StartsWith("Nachtrag") || x.Betreff.StartsWith("Krank bis"));
        Assert.Contains(mehr, x => x.Text.Contains("erst zur") || x.Text.Contains("erst ab der"));
        Assert.Contains(mehr, x => x.Betreff.StartsWith("Verlängerung") || x.Betreff.StartsWith("Folge"));
        Assert.Contains(m, x => x.Betreff.Contains("wieder", StringComparison.OrdinalIgnoreCase) || x.Betreff.StartsWith("Gesund"));
        // fester Stil je Lehrkraft: gleiche Signatur in allen Meldungen
        foreach (var g in m.GroupBy(x => x.Lehrer))
            Assert.Single(g.Select(x => x.Text.Split("\n\n")[^1].Split('\n')[1..]).Select(x => string.Join("|", x)).Distinct());
        Assert.True(m.Select(x => Schulsimulation.StilDer(4711, x.Lehrer).Ton).Distinct().Count() >= 4);
        Assert.DoesNotContain(m, x => x.Text.Contains(" – ") || x.Text.Contains('·') || x.Text.Contains("  "));
    }

    [Fact]
    public async Task Lehrstoff_vielfaeltig_mit_festem_Stil_je_Lehrkraft()
    {
        var (s, sim, _) = await StartenAsync(new DateTime(2026, 10, 12, 7, 0, 0));
        await using var __ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var w = sim.Welt(paket, e, DateTime.Parse(e.Start), new DateTime(2026, 10, 12, 7, 0, 0));
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        var eintraege = new List<(string Lehrer, int U, string Text)>();
        foreach (var (u, un) in paket.Unterricht)
        {
            var z = un.Zeilen.FirstOrDefault(x => x.Lehrer.Length > 0 && x.Klassen.Count > 0);
            if (z is null || Schulsimulation.Zuordnung(z.Fach, paket.Faecher.TryGetValue(z.Fach, out var f) ? f.Name : null) is null) continue;
            foreach (var (tag, von) in sim.Bloecke(paket, u).Where(b => b.Tag >= hv && b.Tag <= hb))
                if (sim.Lehrstoff(paket, w, e, z.Fach, z.Klassen[0], u, tag, von) is { } roh)
                    eintraege.Add((z.Lehrer, u, sim.Stilisieren(w.Seed, z.Lehrer, z.Fach, paket.Faecher.TryGetValue(z.Fach, out var fn) ? fn.Name : null, u, tag, von, roh)));
        }
        Assert.True(eintraege.Count > 1000);
        // Vielfalt: über ein Halbjahr je Lerngruppe überwiegend verschiedene Einträge
        var anteil = eintraege.GroupBy(x => x.U).Average(g => (double)g.Select(x => x.Text).Distinct().Count() / g.Count());
        Assert.True(anteil >= 0.75, $"Anteil eindeutiger Einträge je Lerngruppe {anteil:P0}");
        // Stil je Lehrkraft konstant: Länge, Seitenangaben, Abkürzungen
        static bool Fest(string t) => System.Text.RegularExpressions.Regex.IsMatch(t, "^(Klassenarbeit|Klausur|Test|Abschlussprüfung|Rückgabe|Einstieg ins Schuljahr|Organisatorisches)") || t.Contains("Wiederholung zur ");
        var frei = eintraege.Where(x => !Fest(x.Text)).ToList();
        double Mittel(int laenge) => frei.Where(x => Schulsimulation.LehrstoffstilDer(w.Seed, x.Lehrer).Laenge == laenge).Select(x => (double)x.Text.Length).DefaultIfEmpty(0).Average();
        Assert.True(Mittel(0) > 0 && Mittel(3) > 0);
        Assert.True(Mittel(0) < Mittel(2) && Mittel(2) < Mittel(3), $"Stichwort {Mittel(0):F0}, normal {Mittel(2):F0}, ausführlich {Mittel(3):F0}");
        foreach (var x in frei)
        {
            var st = Schulsimulation.LehrstoffstilDer(w.Seed, x.Lehrer);
            if (!st.Seiten) Assert.DoesNotMatch(@"S\. \d", x.Text);
            if (st.Abkuerzungen) Assert.DoesNotContain("Arbeitsblatt", x.Text);
            else Assert.DoesNotContain("Wdh.", x.Text);
            Assert.DoesNotContain("in Gruppenarbeit", x.Text);
            Assert.DoesNotContain("in Partnerarbeit", x.Text);
        }
        Assert.Contains(frei, x => x.Text.StartsWith("Exkurs") || x.Text.StartsWith("Film") || x.Text.StartsWith("Vorbereitung"));
        Assert.Contains(frei, x => x.Text.Contains("Material: "));
        Assert.Contains(frei, x => x.Text.Contains("HA-Kontrolle") || x.Text.Contains("Hausaufgabenkontrolle"));
        Assert.True(eintraege.Select(x => Schulsimulation.LehrstoffstilDer(w.Seed, x.Lehrer).Laenge).Distinct().Count() == 4);
    }

    [Fact]
    public async Task Pruefungen_im_Lehrstoff_nur_mit_Pruefung_im_Pruefungsmodul()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 11, 20, 23, 30, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var e = sim.Laden();
        var w = sim.Welt(paket, e, DateTime.Parse(e.Start), new DateTime(2026, 11, 20, 23, 30, 0));
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        var plan = sim.Pruefungsplanung(paket, e, w, hv, hb, DateTime.Parse(e.Start));
        int mitPruefung = 0, ohneEintrag = 0;
        foreach (var (u, un) in paket.Unterricht)
        {
            var z = un.Zeilen.FirstOrDefault(x => x.Klassen.Count > 0);
            if (z is null || Schulsimulation.Zuordnung(z.Fach, paket.Faecher.TryGetValue(z.Fach, out var f) ? f.Name : null) is null) continue;
            var modul = sim.PruefungenImModul(paket, z.Klassen[0], z.Fach);
            var bloecke = sim.Bloecke(paket, u).Where(b => b.Tag >= hv && b.Tag <= hb).ToList();
            var texte = bloecke.Select(b => (b.Tag, Text: sim.Lehrstoff(paket, w, e, z.Fach, z.Klassen[0], u, b.Tag, b.Von) ?? "")).ToList();
            // jede Stunde mit Prüfungs-Lehrstoff hat eine Prüfung im Prüfungsmodul (am Tag bzw. kurz davor bei der Rückgabe, kurz danach bei der Wiederholung)
            foreach (var (tag, text) in texte.Where(x => Schulsimulation.Pruefungstext(x.Text)))
            {
                if (text.StartsWith("Rückgabe")) Assert.Contains(modul, m => m.Datum < tag && m.Datum >= tag.AddDays(-42));
                else if (text.Contains(": Wiederholung zur ")) Assert.Contains(modul, m => m.Datum > tag && m.Datum <= tag.AddDays(14));
                else { Assert.Contains(modul, m => m.Datum == tag && text.StartsWith(m.Art + ": ")); mitPruefung++; }
            }
            // jede Prüfung im Modul mit Unterricht der Lerngruppe am Tag hat den passenden Lehrstoff
            foreach (var m in modul.Where(m => m.Datum >= hv && m.Datum <= hb && bloecke.Any(b => b.Tag == m.Datum)))
                Assert.Contains(texte, x => x.Tag == m.Datum && x.Text.StartsWith(m.Art + ": "));
            // geplant, aber (noch) nicht im Prüfungsmodul: kein Prüfungseintrag
            foreach (var p in plan.Where(p => p.Unterricht == u && !modul.Any(m => m.Datum == p.Datum)))
            {
                Assert.DoesNotContain(texte, x => x.Tag == p.Datum && Schulsimulation.Pruefungstext(x.Text) && !x.Text.StartsWith("Rückgabe") && !x.Text.Contains("Wiederholung zur"));
                ohneEintrag++;
            }
        }
        Assert.True(mitPruefung > 0, "keine Prüfung im Modul");
        Assert.True(ohneEintrag > 0, "keine geplante Prüfung außerhalb des Moduls");
        // Nachbessern: Prüfungseintrag ohne Prüfung wird normaler Stoff der Reihe
        var db = s.Dienst<Db>();
        var id = Convert.ToInt32(db.Wert($"SELECT MIN(id) FROM klassenbuch WHERE thema <> '' AND thema NOT LIKE 'Vertretung%' AND thema NOT LIKE 'Einstieg%' AND benutzer_id IN {Konten}"));
        db.Ausfuehren("UPDATE klassenbuch SET thema = 'Klassenarbeit: Erfundene Reihe' WHERE id = @i", Db.P("@i", id));
        var nb = sim.Nachbessern(paket, sim.Laden(), hv, hb);
        Assert.Contains(nb.Zusammenfassung, x => x.StartsWith("Prüfungseinträge im Lehrstoff"));
        Assert.False(Schulsimulation.Pruefungstext((string)db.Wert("SELECT thema FROM klassenbuch WHERE id = @i", Db.P("@i", id))!));
        Assert.Equal(0, sim.Nachbessern(paket, sim.Laden(), hv, hb).Korrigiert);
    }

    [Fact]
    public async Task Krankmeldungen_auch_am_Wochenende_und_am_letzten_Ferientag()
    {
        var (s, sim, _) = await StartenAsync(new DateTime(2026, 10, 12, 7, 0, 0));
        await using var __ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var plan = s.Dienst<Plandienst>();
        var m = new long[] { 4711, 11, 12, 13, 14 }.SelectMany(seed => sim.Krankmeldungsvorschau(paket, sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed },
            new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0))).ToList();
        var sonntag = m.Where(x => x.Zeit.DayOfWeek == DayOfWeek.Sunday).ToList();
        var samstag = m.Where(x => x.Zeit.DayOfWeek == DayOfWeek.Saturday).ToList();
        Assert.True(sonntag.Count > samstag.Count && samstag.Count > 0, $"So {sonntag.Count}, Sa {samstag.Count}");
        // Sonntag: vor allem nachmittags und abends
        Assert.True(sonntag.Count(x => x.Zeit.Hour >= 13) >= sonntag.Count * 0.7);
        // Folgemeldungen und Gesundmeldungen auch am Wochenende
        Assert.Contains(m, x => x.Zeit.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday && new[] { "Verlängerung", "Folge", "Nachtrag", "Krank bis" }.Any(x.Betreff.StartsWith));
        Assert.Contains(m, x => x.Zeit.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday && (x.Betreff.Contains("wieder", StringComparison.OrdinalIgnoreCase) || x.Betreff.StartsWith("Gesund")));
        // in den Ferien (Werktag ohne Unterricht), z. B. am letzten Ferientag für den ersten Schultag
        Assert.Contains(m, x => x.Zeit.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && plan.Frei(paket, DateOnly.FromDateTime(x.Zeit)).Frei);
        // werktags bleibt der Schwerpunkt
        Assert.True(m.Count(x => x.Zeit.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) < m.Count * 0.3);
    }

    [Fact]
    public async Task Intensitaet_Faktor_null_nichts_Faktor_zwei_doppelt_Standard_wie_bisher()
    {
        var (s, sim, admin) = await StartenAsync(new DateTime(2026, 10, 12, 7, 0, 0));
        await using var _ = s;
        var paket = s.Dienst<Paketdienst>().Aktuell!;
        var basis = sim.Laden() with { Start = "2026-09-01 07:00" };
        var von = new DateTime(2026, 9, 1, 7, 0, 0);
        var bis = new DateTime(2027, 1, 31, 23, 0, 0);
        Schulsimulation.Weltstand W(Simulationsintensitaet? i) => sim.Welt(paket, basis with { Intensitaet = i }, von, bis);
        // Standardwerte = bisheriges Verhalten
        var ohne = W(null);
        var standard = W(new Simulationsintensitaet());
        Assert.Equal(ohne.Ausfaelle.Select(a => (a.Lehrer, a.Von, a.Bis, a.Art.Id)), standard.Ausfaelle.Select(a => (a.Lehrer, a.Von, a.Bis, a.Art.Id)));
        Assert.Equal(ohne.Schuelerausfaelle.Select(a => (a.SchuelerId, a.Von, a.Art)), standard.Schuelerausfaelle.Select(a => (a.SchuelerId, a.Von, a.Art)));
        int Krank(Schulsimulation.Weltstand w) => w.Schuelerausfaelle.Count(a => a.Art == "krank");
        int Spaet(Schulsimulation.Weltstand w) => w.Schuelerausfaelle.Count(a => a.Art == "verspaetet");
        // Faktor 0: nichts dieser Art
        var null0 = W(new Simulationsintensitaet { Fehlquote = 0, Verspaetungen = 0, Lehrerausfaelle = 0, LangeAusfaelle = 0 });
        Assert.Equal(0, Krank(null0));
        Assert.Equal(0, Spaet(null0));
        // eingetragene Abwesenheiten aus der Vertretungsplanung bleiben (sie sind nicht simuliert)
        Assert.DoesNotContain(null0.Ausfaelle, a => !a.Eingetragen);
        // Faktor 2: ungefähr doppelt so viel
        var doppelt = W(new Simulationsintensitaet { Fehlquote = 200, Verspaetungen = 200, Lehrerausfaelle = 200 });
        double V(int a, int b) => (double)a / Math.Max(1, b);
        Assert.InRange(V(Krank(doppelt), Krank(ohne)), 1.6, 2.3);
        Assert.InRange(V(Spaet(doppelt), Spaet(ohne)), 1.5, 2.7);  // wenige Verspätungen in den Demodaten: größere Streuung
        // Ausfälle der Lehrkräfte: deutlich mehr, aber nie mehr als zwei neue je Tag und nur wenige gleichzeitig (daher weniger als doppelt)
        Assert.InRange(V(doppelt.Ausfaelle.Count, ohne.Ausfaelle.Count), 1.3, 2.4);
        // Tests: 0 keine, 200 etwa doppelt so viele
        var (hv, hb) = Schulsimulation.Halbjahre(paket)[0];
        int Tests(int t) { var e = basis with { Intensitaet = new() { Tests = t } }; return sim.Pruefungsplanung(paket, e, sim.Welt(paket, e, von, bis), hv, hb, von).Count(p => p.Test); }
        Assert.Equal(0, Tests(0));
        Assert.InRange(V(Tests(200), Tests(100)), 1.4, 2.6);
        // Ausführlichkeit: mehr ausführliche Einträge, bei 0 keine
        var lehrer = paket.Lehrer.Keys.ToList();
        Assert.DoesNotContain(lehrer, l => Schulsimulation.LehrstoffstilDer(basis.Seed, l, 0).Laenge == 3);
        Assert.True(lehrer.Count(l => Schulsimulation.LehrstoffstilDer(basis.Seed, l, 300).Laenge == 3) > lehrer.Count(l => Schulsimulation.LehrstoffstilDer(basis.Seed, l).Laenge == 3));
        // gespeichert und begrenzt, über die Schnittstelle mit Reglern
        var gespeichert = sim.Speichern(admin, sim.Laden() with { Intensitaet = new() { Fehlquote = 500, KontrolleZuBeginn = 120, Hausaufgaben = 0, Grippewellen = false } });
        Assert.Equal(300, gespeichert.I.Fehlquote);
        Assert.Equal(100, gespeichert.I.KontrolleZuBeginn);
        Assert.False(sim.Laden().I.Grippewellen);
        Assert.Equal(0, sim.Laden().I.Hausaufgaben);
        // ohne Angabe bleibt die gespeicherte Intensität
        Assert.Equal(300, sim.Speichern(admin, sim.Laden() with { Intensitaet = null }).I.Fehlquote);
        var api = await s.AlsAsync("admin");
        var status = await Testserver.JsonAsync(await api.GetAsync("/api/app/admin/simulation"));
        Assert.Equal(300, status["einstellungen"]!["intensitaet"]!["fehlquote"]!.GetValue<int>());
        Assert.Contains(status["intensitaetRegler"]!.AsArray(), r => r!["schluessel"]!.GetValue<string>() == "kontrolleZuBeginn" && r["standard"]!.GetValue<int>() == 80);
    }

    [Fact]
    public async Task Intensitaet_null_fuer_Hausaufgaben_und_Klassenbucheintraege()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen
            { Aktiv = true, Intensitaet = new() { Hausaufgaben = 0, Klassenbucheintraege = 0, Raumaenderungen = 0, KontrolleZuBeginn = 100, FehlendeEintraege = 0 } });
        uhr.Fest = new DateTime(2026, 10, 16, 23, 30, 0);
        sim.Lauf();
        var db = s.Dienst<Db>();
        Assert.True(Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM klassenbuch WHERE thema <> '' AND benutzer_id IN {Konten}")) > 50);
        Assert.Equal(0, Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM klassenbuch WHERE hausaufgabe <> '' AND benutzer_id IN {Konten}")));
        Assert.Equal(0, Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM vermerke WHERE benutzer_id IN {Konten}")));
        Assert.Equal(0, Convert.ToInt32(db.Wert($"SELECT COUNT(*) FROM simulation_ereignisse WHERE schluessel LIKE 'ra|%'")));
        // Kontrolle immer zu Stundenbeginn: kein Ereignis später am Tag
        Assert.Equal(0, Convert.ToInt32(db.Wert("SELECT COUNT(*) FROM simulation_ereignisse WHERE schluessel LIKE 'an|%' AND substr(zeit, 12, 2) >= '16'")));
    }
}
