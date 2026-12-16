using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Eingetragene Abwesenheiten (Absenzen aus UntPlan) erhalten passende Meldungen der Lehrkraft: genau eine Erstmeldung vor Beginn, Betroffen-Liste
/// nach dem aktuellen Plan (einschließlich vertretener bzw. entfallender Stunden), Verlängerung bei längerem Eintrag, nichts mehr nach dem Löschen,
/// keine Doppelung mit simulierten Ausfällen. Dazu: Enddatum im Text = letzter Ausfalltag, Uhrzeiten überwiegend zwischen 11:00 und 20:30.
/// </summary>
public class EingetrageneAbwesenheitTests
{
    // Beispielpaket: HOF ist am 12. und 13.10. ganztägig abwesend (mit Vertretungen und Entfällen), WAG am 14.10. in der 1. bis 3. Stunde
    private static readonly DateOnly Montag = new(2026, 10, 12);

    private static async Task<(Testserver S, Schulsimulation Sim, Benutzer Admin)> StartenAsync()
    {
        var s = await Testserver.StartenAsync();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 5, 8, 0, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false });
        return (s, sim, admin);
    }

    private static void Laufen(Testserver s, Schulsimulation sim, DateTime bis)
    {
        var uhr = s.Dienst<Uhr>();
        for (var t = uhr.Jetzt.AddMinutes(53); t <= bis; t = t.AddMinutes(53)) { uhr.Fest = t; sim.Lauf(); }
    }

    private static List<(string S, DateTime Z, string E)> Ereignisse(Testserver s, string praefix) =>
        s.Dienst<Db>().Liste("SELECT schluessel, zeit, ergebnis FROM simulation_ereignisse WHERE schluessel LIKE @p ORDER BY zeit", r => (r.Text("schluessel"),
            DateTime.ParseExact(r.Text("zeit"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), r.Text("ergebnis")), Db.P("@p", praefix + "%"));

    private static List<(string Betreff, string Text)> MeldungenVon(Testserver s, Schulsimulation sim, string lehrer)
    {
        var konto = sim.LehrerKonto(s.Dienst<Paketdienst>().Aktuell!, lehrer).Id;
        return s.Dienst<Db>().Liste("SELECT betreff, text FROM mitteilungen WHERE absender_id = @a ORDER BY erstellt", r => (r.Text("betreff"), r.Text("text")), Db.P("@a", konto));
    }

    /// <summary>Beispielpaket mit geänderter Absenz von HOF (null: entfernt), als neue Revision.</summary>
    private static JsonObject PaketMitHof(string? bis, int revision)
    {
        var p = Testserver.Beispielpaket();
        var abs = p["absenzen"]!.AsArray();
        var hof = abs.First(a => a!["element"]!.GetValue<string>() == "HOF" && a["art"]!.GetValue<string>() == "lehrer")!;
        if (bis is null) abs.Remove(hof); else hof["bis"] = bis;
        p["revision"] = revision;
        return p;
    }

    [Fact]
    public async Task Eingetragene_Abwesenheit_genau_eine_Erstmeldung_mit_echten_Stunden()
    {
        var (s, sim, _) = await StartenAsync();
        await using var _s = s;
        Laufen(s, sim, new DateTime(2026, 10, 16, 21, 0, 0));
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var w = sim.Welt(st, sim.Laden(), new DateTime(2026, 10, 5, 8, 0, 0), new DateTime(2026, 10, 16, 21, 0, 0));
        // ein (eingetragener) Ausfall für HOF, kein zweiter simulierter daneben
        var hof = w.Ausfaelle.Where(a => a.Lehrer == "HOF" && a.Tage.Any(t => t == Montag || t == Montag.AddDays(1))).ToList();
        var a = Assert.Single(hof);
        Assert.True(a.Eingetragen);
        Assert.Equal(new[] { Montag, Montag.AddDays(1) }, a.Tage);
        // genau eine Erstmeldung zum eingetragenen Zeitraum (Ausfälle, die am 12. oder 13.10. beginnen)
        var start = Assert.Single(Ereignisse(s, "km|HOF|2026-10-1").Where(x => x.S.EndsWith("|start") && (x.S.Contains("2026-10-12") || x.S.Contains("2026-10-13"))));
        Assert.Equal("ok", start.E);
        Assert.True(start.Z < new DateTime(2026, 10, 12, 7, 30, 0) && start.Z > new DateTime(2026, 10, 5, 8, 0, 0), $"{start.Z}");
        // Betroffen: alle Stunden, die HOF laut aktuellem Plan hätte, auch die vertretenen bzw. entfallenden
        var plan = s.Dienst<Plandienst>();
        var erwartet = new[] { Montag, Montag.AddDays(1) }.SelectMany(d => plan.Karten(st, d, Elementtyp.Lehrer, "HOF")
                .Where(k => k.Unterricht.HasValue && k.Klassen.Count > 0 && k.Status != "veranstaltung" && k.Lehrer.Any(l => l.K == "HOF" || l.Alt == "HOF"))
                .Select(k => (d, k.Von))).Distinct().ToList();
        Assert.NotEmpty(erwartet);
        Assert.Contains(erwartet, x => plan.Karten(st, x.d, Elementtyp.Lehrer, "HOF").Any(k => k.Von == x.Von && k.LehrerAbwesend));
        var betroffen = sim.BetroffeneStunden(st, a, a.Bis);
        Assert.Equal(erwartet.Order(), betroffen.SelectMany(b => Enumerable.Range(b.Von, b.Bis - b.Von + 1).Select(v => (b.Tag, v)))
            .Where(x => erwartet.Contains(x)).Distinct().Order());
        Assert.All(betroffen, b => Assert.Contains((b.Tag, b.Von), erwartet));
        var meldung = MeldungenVon(s, sim, "HOF");
        Assert.NotEmpty(meldung);
        var erst = meldung.First(m => m.Betreff.Contains("12.10.") || m.Text.Contains("13.10."));
        // Klassen werden in der Regel nicht aufgezählt; genannte Klassen sind betroffen
        foreach (var k in st.Paket.Elemente.Klassen.Select(k => k.Kurz).Where(k => Regex.IsMatch(erst.Text, $@"(?<![\w]){Regex.Escape(k)}(?![\w])")))
            Assert.Contains(betroffen, b => b.Klassen.Split('/').Contains(k));
        // Teilabwesenheit WAG (1. bis 3. Stunde): Termin, vorher angekündigt
        var wag = Assert.Single(Ereignisse(s, "km|WAG|2026-10-14|start"));
        Assert.True(wag.Z < new DateTime(2026, 10, 14, 7, 30, 0));
    }

    [Fact]
    public async Task Verlaengerung_und_Loeschen()
    {
        // verlängert: Verlängerungsmeldung mit dem neuen Ende
        var (s, sim, _) = await StartenAsync();
        await using (s)
        {
            Assert.True((await s.PaketSendenAsync(PaketMitHof("2026-10-13", 2))).IsSuccessStatusCode);
            Laufen(s, sim, new DateTime(2026, 10, 12, 10, 0, 0));
            Assert.True((await s.PaketSendenAsync(PaketMitHof("2026-10-16", 3))).IsSuccessStatusCode);
            Laufen(s, sim, new DateTime(2026, 10, 16, 21, 0, 0));
            var ev = Ereignisse(s, "km|HOF|2026-10-12");
            Assert.Contains(ev, x => x.S.EndsWith("|start") && x.E == "ok");
            var verl = Assert.Single(ev, x => x.S == "km|HOF|2026-10-12|verl|2026-10-16");
            Assert.Equal("ok", verl.E);
            Assert.True(verl.Z < new DateTime(2026, 10, 14, 7, 30, 0), $"{verl.Z}");
            Assert.Contains(MeldungenVon(s, sim, "HOF"), m => m.Text.Contains("16.10."));
        }
        // gelöscht: nach dem Löschen keine Folgemeldungen mehr
        var (s2, sim2, _) = await StartenAsync();
        await using (s2)
        {
            Assert.True((await s2.PaketSendenAsync(PaketMitHof("2026-10-16", 2))).IsSuccessStatusCode);
            Laufen(s2, sim2, new DateTime(2026, 10, 12, 10, 0, 0));
            Assert.Contains(Ereignisse(s2, "km|HOF|2026-10-12"), x => x.S.EndsWith("|start") && x.E == "ok");
            Assert.True((await s2.PaketSendenAsync(PaketMitHof(null, 3))).IsSuccessStatusCode);
            Laufen(s2, sim2, new DateTime(2026, 10, 23, 21, 0, 0));
            Assert.DoesNotContain(Ereignisse(s2, "km|HOF|2026-10-12"), x => !x.S.EndsWith("|start"));
        }
    }

    [Fact]
    public async Task Fortbildung_als_Anfrage_Urlaub_ohne_Meldung()
    {
        var (s, sim, _) = await StartenAsync();
        await using var _s = s;
        var p = PaketMitHof("2026-10-13", 2);
        foreach (var a in p["absenzen"]!.AsArray().Where(a => a!["art"]!.GetValue<string>() == "lehrer"))
            a!["grund"] = a["element"]!.GetValue<string>() == "HOF" ? "Fortbildung" : "Sonderurlaub";
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        Laufen(s, sim, new DateTime(2026, 10, 16, 21, 0, 0));
        var vp = Assert.Single(Ereignisse(s, "vp|abs|HOF|2026-10-12"));
        Assert.Equal("ok", vp.E);
        Assert.True(vp.Z < new DateTime(2026, 10, 11, 20, 31, 0), $"{vp.Z}");
        Assert.DoesNotContain(Ereignisse(s, "km|HOF|2026-10-12"), x => x.E == "ok");
        Assert.Contains(MeldungenVon(s, sim, "HOF"), m => m.Text.Contains("Fortbildung") && m.Text.Contains("13.10."));
        Assert.DoesNotContain(Ereignisse(s, "km|WAG|2026-10-14"), x => x.E == "ok");
        Assert.Empty(Ereignisse(s, "vp|abs|WAG"));
    }

    [Fact]
    public async Task Erst_nach_Beginn_bekannt_keine_rueckdatierte_Meldung()
    {
        var s = await Testserver.StartenAsync();
        await using var _s = s;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        // Simulation startet erst am Montag um 9 Uhr: HOF ist dann schon abwesend
        s.Dienst<Uhr>().Fest = new DateTime(2026, 10, 12, 9, 0, 0);
        sim.Speichern(s.Dienst<Benutzerdienst>().NachLogin("admin")!, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false,
            Entschuldigungen = false, Pruefungen = false, Sprechtag = false, Lehreraktionen = false });
        Laufen(s, sim, new DateTime(2026, 10, 16, 21, 0, 0));
        Assert.Empty(Ereignisse(s, "km|HOF|2026-10-12").Where(x => x.E == "ok"));
    }

    [Fact]
    public async Task Ein_Ausfall_je_Lehrkraft_und_Tag()
    {
        var (s, sim, _) = await StartenAsync();
        await using var _s = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        foreach (var seed in new long[] { 4711, 11, 12, 13 })
        {
            var w = sim.Welt(st, sim.Laden() with { Seed = seed }, new DateTime(2026, 9, 1), new DateTime(2027, 6, 30));
            foreach (var g in w.Ausfaelle.GroupBy(a => a.Lehrer))
            {
                var tage = g.SelectMany(a => a.Tage).ToList();
                Assert.Equal(tage.Count, tage.Distinct().Count());
            }
            Assert.Contains(w.Ausfaelle, a => a.Lehrer == "HOF" && a.Tage.Contains(Montag));
        }
    }

    [Fact]
    public async Task Enddatum_im_Text_ist_letzter_Ausfalltag_und_Uhrzeiten_tagsueber()
    {
        var (s, sim, _) = await StartenAsync();
        await using var _s = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var alle = new long[] { 4711, 11 }.SelectMany(seed =>
            sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" }, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0))).ToList();
        Assert.True(alle.Count > 300, $"{alle.Count}");
        var datum = new Regex(@"bis (einschließlich )?(Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag|Sonntag), (\d\d)\.(\d\d)\.");
        var ab = new Regex(@"[Aa]b (Montag|Dienstag|Mittwoch|Donnerstag|Freitag), (\d\d)\.(\d\d)\. bin ich voraussichtlich wieder da");
        static DateOnly Tag(Match m, int g) { var mo = int.Parse(m.Groups[g + 1].Value); return new DateOnly(mo >= 8 ? 2026 : 2027, mo, int.Parse(m.Groups[g].Value)); }
        var geprueft = 0;
        var welten = new long[] { 4711, 11 }.Select(seed => sim.Welt(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" }, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0))).ToList();
        string Ankuendigung(Schulsimulation.Ausfall a) => Schulsimulation.Ankuendigung(welten.First(w => w.Ausfaelle.Contains(a)), a);
        foreach (var x in alle.Where(x => x.Ausfall.Bis <= new DateOnly(2027, 6, 20)))
        {
            var genannt = datum.Matches(x.Text).Select(m => Tag(m, 3)).ToList();
            // länger krankgeschrieben als nötig: das angekündigte Ende liegt nach dem Ausfall, die Rückmeldung „früher zurück“ folgt
            if (Ankuendigung(x.Ausfall) == "frueh")
            {
                Assert.All(genannt, d => Assert.True(d > x.Ausfall.Bis, x.Text));
                Assert.Contains(alle, y => y.Ausfall == x.Ausfall && y.Schluessel.EndsWith("|gesund"));
                continue;
            }
            // genanntes Ende: ein Ausfalltag; in der Erstmeldung eines kurzen Ausfalls bzw. in der letzten Verlängerung der letzte
            Assert.All(genannt, d => Assert.Contains(d, x.Ausfall.Tage));
            var letzteVerl = alle.Where(y => y.Ausfall == x.Ausfall && y.Schluessel.Contains("|verl|")).Select(y => y.Schluessel).LastOrDefault();
            if (genannt.Count > 0 && ((x.Schluessel.EndsWith("|start") && !alle.Any(y => y.Ausfall == x.Ausfall && y.Schluessel.Contains("|verl|"))) || x.Schluessel == letzteVerl))
            {
                Assert.Equal(x.Ausfall.Bis, genannt[^1]);
                geprueft++;
            }
            foreach (Match m in ab.Matches(x.Text))
                Assert.True(Tag(m, 2) > x.Ausfall.Von && (genannt.Count == 0 || (Tag(m, 2) > genannt.Max() && !x.Ausfall.Tage.Any(t => t > genannt.Max() && t < Tag(m, 2)))), x.Text);
        }
        Assert.True(geprueft > 30, $"{geprueft}");
        // überwiegend „bis einschließlich“
        var formen = alle.SelectMany(x => datum.Matches(x.Text)).ToList();
        Assert.True(formen.Count(m => m.Groups[1].Success) >= formen.Count * 0.6, $"{formen.Count(m => m.Groups[1].Success)} von {formen.Count}");
        // Uhrzeiten: mindestens 75 % zwischen 11:00 und 20:30, früh morgens (vor 7:30) höchstens 10 %, nachts (0 bis 5 Uhr) sehr selten
        static int Minute(DateTime t) => t.Hour * 60 + t.Minute;
        var tagsueber = alle.Count(x => Minute(x.Zeit) is >= 11 * 60 and <= 20 * 60 + 30);
        Assert.True(tagsueber >= alle.Count * 0.75, $"{tagsueber} von {alle.Count}");
        Assert.True(alle.Count(x => Minute(x.Zeit) < 7 * 60 + 30) <= alle.Count * 0.10, $"{alle.Count(x => Minute(x.Zeit) < 7 * 60 + 30)} von {alle.Count}");
        Assert.True(alle.Count(x => x.Zeit.Hour < 5) <= alle.Count * 0.02);
    }
}
