using System.Globalization;
using System.Text.RegularExpressions;
using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen in realistischer Menge: je Schultag im Mittel rund ein neuer Ausfall, nie mehr als zwei (auch im großen Kollegium), nur wenige
/// Lehrkräfte gleichzeitig abwesend, gelegentlich ein längerer Ausfall über mehrere Wochen (Unfall, Operation, Bandscheibe, längere Erkrankung,
/// Reha) mit seltenen Verlängerungen. Eingetragene Absenzen lassen keine anderen Lehrkräfte zusätzlich erkranken, und nach einer Pause des
/// Servers kommen keine Meldungen zu Ausfällen, die schon vorbei sind.
/// </summary>
public class KrankmeldungObergrenzeTests
{
    private static readonly DateTime Von = new(2026, 9, 1, 7, 0, 0), Bis = new(2027, 7, 10, 23, 0, 0);
    private static readonly long[] Seeds = { 4711, 11, 12 };
    private static readonly string[] Langzeitgruende = { "op", "reha", "fraktur", "bandscheibe", "langzeit" };
    private static readonly Regex Diagnose = new("burn|depress|erschöpf|psych|diagnose|therapie|klinik|panik|angst|seel", RegexOptions.IgnoreCase);

    private static bool ImFenster(Schulsimulation.Weltstand w, DateTime t) =>
        t.TimeOfDay <= new TimeSpan(22, 30, 0) && t.TimeOfDay >= (w.Schultag(DateOnly.FromDateTime(t)) ? new TimeSpan(16, 0, 0) : new TimeSpan(9, 0, 0));

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public async Task Hoechstens_zwei_neue_Ausfaelle_je_Tag_wenige_gleichzeitig_und_gelegentlich_ein_langer(int faktor)
    {
        await using var s = await Testserver.StartenAsync();
        if (faktor > 1) Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(faktor))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var gruende = new HashSet<string>();
        foreach (var seed in Seeds)
        {
            var e = sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" };
            Assert.True(e.KrankmeldungenNurAbends);
            var w = sim.Welt(st, e, Von, Bis);
            var lehrer = w.KlassenDerLehrkraft.Keys.Count(k => !w.Ausgenommen.Contains(k) && k is not ("---" or "???" or "+++"));
            var simuliert = w.Ausfaelle.Where(a => !a.Eingetragen).ToList();
            var tage = w.Tagesliste.Where(d => d > DateOnly.FromDateTime(Von) && d <= DateOnly.FromDateTime(Bis)).ToList();
            var info = $"{lehrer} Lehrkräfte, Startwert {seed}";

            // neue Ausfälle je Schultag (alle Arten, längere an ihrem ersten Tag): höchstens zwei, im Mittel rund einer, manche Tage keiner
            var neu = tage.Select(d => simuliert.Count(a => a.Von == d)).ToList();
            Assert.True(neu.Max() <= 2, $"{info}: {neu.Max()} an einem Tag");
            Assert.InRange(neu.Average(), 0.6, 1.3);
            Assert.Contains(0, neu);

            // gleichzeitig ganztägig abwesend: höchstens GleichzeitigMax (22 Lehrkräfte 3, 130 Lehrkräfte 6), meist deutlich weniger
            var gleichzeitig = tage.Select(d => simuliert.Where(a => !a.Art.Teil && a.Tage.Contains(d)).Select(a => a.Lehrer).Distinct().Count()).ToList();
            Assert.True(gleichzeitig.Max() <= Math.Min(6, Schulsimulation.GleichzeitigMax(lehrer)), $"{info}: {gleichzeitig.Max()} gleichzeitig");
            Assert.True(gleichzeitig.Average() <= (faktor > 1 ? 3.5 : 2.5), $"{info}: im Mittel {gleichzeitig.Average():F2} gleichzeitig");
            Assert.True(gleichzeitig.Count(x => x <= 3) >= gleichzeitig.Count * 0.55, $"{info}: {gleichzeitig.Count(x => x <= 3)} Tage mit höchstens drei");

            // längere Ausfälle: zwei bis acht Wochen, nur die vorgesehenen Gründe; im großen Kollegium mindestens einer je Halbjahr, im kleinen je Schuljahr
            var lang = simuliert.Where(a => a.Tage.Count >= 10).ToList();
            Assert.All(lang, a => Assert.Contains(a.Art.Id, Langzeitgruende));
            Assert.All(lang, a => Assert.InRange(a.Tage.Count, 10, 40));
            Assert.All(simuliert.Where(a => Schulsimulation.Langzeitart(a.Art)), a => Assert.True(a.Tage.Count >= 10, $"{a.Art.Id} {a.Tage.Count}"));
            gruende.UnionWith(lang.Select(a => a.Art.Id));
            var halbjahr = new DateOnly(2027, 2, 1);
            if (faktor > 1)
            {
                Assert.True(lang.Count(a => a.Von < halbjahr) >= 1 && lang.Count(a => a.Von >= halbjahr) >= 1, $"{info}: {lang.Count} längere Ausfälle");
                Assert.True(lang.Count <= 12, $"{info}: {lang.Count} längere Ausfälle");
            }
            else Assert.InRange(lang.Count, 1, 4);

            // Meldungen zu längeren Ausfällen: am Vorabend, Verlängerungen nur alle zwei bis vier Wochen, Rückmeldung nur nach offenem Ende,
            // bei einer längeren Erkrankung keine Einzelheiten
            var meldungen = sim.KrankmeldungenJeAusfall(st, e, Von, Bis).Where(x => lang.Contains(x.Ausfall)).ToList();
            foreach (var a in lang.Where(a => a.Bis < new DateOnly(2027, 7, 1)))
            {
                var m = meldungen.Where(x => x.Ausfall == a).OrderBy(x => x.Zeit).ToList();
                var art = Schulsimulation.Langzeitankuendigung(seed, a);
                var text = $"{info}: {a.Lehrer} {a.Art.Id} {a.Von}-{a.Bis} {art}: " + string.Join(" | ", m.Select(x => $"{x.Schluessel} {x.Zeit:dd.MM. HH:mm}"));
                var start = Assert.Single(m, x => x.Schluessel.EndsWith("|start"));
                Assert.All(m, x => Assert.True(ImFenster(w, x.Zeit), text));
                var verl = m.Where(x => x.Schluessel.Contains("|verl|")).Select(x => x.Zeit).ToList();
                var zeiten = new[] { start.Zeit }.Concat(verl).ToList();
                for (var i = 1; i < zeiten.Count; i++) Assert.True((zeiten[i] - zeiten[i - 1]).TotalDays >= 10, text);
                Assert.True(verl.Count <= 3, text);
                var gesund = m.Any(x => x.Schluessel.EndsWith("|gesund"));
                Assert.Equal(art == "offen", gesund);
                if (art == "offen") Assert.Matches("mehrere(n)? Wochen", start.Text);
                if (a.Art.Id == "langzeit") Assert.All(m, x => Assert.DoesNotMatch(Diagnose, x.Betreff + " " + x.Text));
            }
        }
        if (faktor > 1) Assert.True(gruende.Count >= 4, string.Join(", ", gruende));
    }

    /// <summary>
    /// Früher durfte eine Lehrkraft während einer eingetragenen Absenz (und drei Schultage davor) nicht simuliert erkranken: Trug die
    /// Vertretungsplanung eine Absenz zu einer Krankmeldung ein, entfiel der simulierte Ausfall, und am selben Tag erkrankte eine andere Lehrkraft.
    /// Jetzt bleibt die Berechnung unverändert, die eingetragene Absenz gehört zum simulierten Ausfall.
    /// </summary>
    [Fact]
    public async Task Eingetragene_Absenz_zu_einer_Krankmeldung_laesst_niemanden_zusaetzlich_erkranken()
    {
        await using var s = await Testserver.StartenAsync();
        var sim = s.Dienst<Schulsimulation>();
        var e = sim.Laden() with { Seed = 4711, Start = "2026-09-01 07:00" };
        static string Kennung(Schulsimulation.Ausfall a) => $"{a.Lehrer} {a.Von} {a.Bis} {a.Art.Id}";
        var vorher = sim.Welt(s.Dienst<Paketdienst>().Aktuell!, e, Von, Bis).Ausfaelle.Where(a => !a.Eingetragen).ToList();
        // die Vertretungsplanung trägt zu einigen Krankmeldungen die Absenz ein, teils länger als gemeldet
        var eingetragen = vorher.Where(a => !a.Art.Teil && a.Von > new DateOnly(2026, 10, 20)).Take(6).ToList();
        Assert.Equal(6, eingetragen.Count);
        var p = Testserver.Beispielpaket();
        var abs = p["absenzen"]!.AsArray();
        foreach (var (a, i) in eingetragen.Select((a, i) => (a, i)))
            abs.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["art"] = "lehrer", ["element"] = a.Lehrer, ["von"] = a.Von.ToString("yyyy-MM-dd"),
                ["bis"] = (i % 2 == 0 ? a.Bis : a.Bis.AddDays(2)).ToString("yyyy-MM-dd"), ["stundeVon"] = 1, ["stundeBis"] = 10, ["grund"] = "Krankheit",
            });
        p["revision"] = 2;
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        var nachher = sim.Welt(s.Dienst<Paketdienst>().Aktuell!, e, Von, Bis).Ausfaelle.Where(a => !a.Eingetragen).ToList();
        Assert.Equal(vorher.Select(Kennung), nachher.Select(Kennung));
    }

    /// <summary>Server drei Wochen aus: Beim Nachholen entfallen Krankmeldungen zu Ausfällen, die schon vorbei sind (sonst kämen viele auf einmal).</summary>
    [Fact]
    public async Task Nach_einer_Pause_keine_Meldungen_zu_vergangenen_Ausfaellen()
    {
        await using var s = await Testserver.StartenAsync();
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var sim = s.Dienst<Schulsimulation>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        uhr.Fest = new DateTime(2026, 11, 2, 6, 0, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false, Anfragen = false, Antworten = false });
        for (var t = uhr.Jetzt.AddHours(6); t <= new DateTime(2026, 11, 9, 6, 0, 0); t = t.AddHours(6)) { uhr.Fest = t; sim.Lauf(); }
        var jetzt = new DateTime(2026, 11, 30, 18, 0, 0);
        uhr.Fest = jetzt;
        sim.Lauf();
        var nachgeholt = db.Liste("SELECT schluessel, zeit, ergebnis FROM simulation_ereignisse WHERE ausgefuehrt = @a AND (schluessel LIKE 'km|%' OR schluessel LIKE 'kw|%')",
            r => (S: r.Text("schluessel"), Z: DateTime.ParseExact(r.Text("zeit"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), E: r.Text("ergebnis")),
            Db.P("@a", jetzt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        var alt = nachgeholt.Where(x => x.Z < jetzt.AddDays(-1)).ToList();
        Assert.Contains(alt, x => x.E.Contains("vorbei"));
        // gesendet wird nur, was noch eine laufende bzw. künftige Abwesenheit betrifft (wenige, etwa ein längerer Ausfall)
        Assert.True(alt.Count(x => x.E == "ok" && x.S.EndsWith("|start")) <= 3, string.Join("\n", alt.Select(x => $"{x.S} {x.Z} {x.E}")));
    }
}
