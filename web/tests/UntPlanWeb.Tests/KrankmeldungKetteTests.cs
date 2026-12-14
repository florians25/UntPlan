using System.Globalization;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Optimierung;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Eine Meldungskette je Lehrkraft: Wer schon krank ist (eingetragene Abwesenheit bis Freitag, simulierter Ausfall ab Montag), meldet sich nicht
/// neu krank, sondern verlängert; keine Erstmeldung für schon gemeldete Tage, keine Verlängerung ohne späteres Ende, keine zweite Meldung für
/// denselben Zeitraum, Verlängerung am letzten Krankheitstag bzw. an den freien Tagen davor (nicht Stunden nach der Erstmeldung), und die
/// Planung erhält eine durchgehende Absenz statt einer zweiten.
/// </summary>
public class KrankmeldungKetteTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static Schulsimulation.Ausfallart Art(string id) => Schulsimulation.Ausfallarten.First(a => a.Id == id);

    [Fact]
    public void Verketten_fasst_nur_Ausfaelle_ohne_Diensttag_dazwischen_zusammen()
    {
        // Do 10.12. bis Fr 11.12. eingetragen, Mo 14.12. bis Do 17.12. simuliert: dazwischen nur das Wochenende
        var schultage = new[] { 7, 8, 9, 10, 11, 14, 15, 16, 17, 18, 21, 22 }.Select(t => new DateOnly(2026, 12, t)).ToHashSet();
        List<DateOnly> Tage(params int[] t) => t.Select(x => new DateOnly(2026, 12, x)).ToList();
        var e = new Schulsimulation.Ausfall("ABC", Art("infekt"), Tage(10, 11), 0, 0) { Eingetragen = true };
        var x = new Schulsimulation.Ausfall("ABC", Art("erkaeltung"), Tage(14, 15, 16, 17), 0, 0);
        var anderer = new Schulsimulation.Ausfall("XYZ", Art("fieber"), Tage(14), 0, 0);
        var k = Schulsimulation.Verketten(new() { e, anderer, x }, (_, _) => true, schultage);
        Assert.Equal(2, k.Count);
        var kette = Assert.Single(k, a => a.Lehrer == "ABC");
        Assert.True(kette.Eingetragen);
        Assert.Equal(Tage(10, 11, 14, 15, 16, 17), kette.Tage);
        Assert.Equal(Tage(10, 11), kette.EigeneTage);
        var f = Assert.Single(kette.Folge);
        Assert.Equal((new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 17), false), (f.Von, f.Bis, f.Eingetragen));

        // Teilzeit: am Montag kein Unterricht, Ausfall ab Dienstag schließt trotzdem an
        var y = new Schulsimulation.Ausfall("ABC", Art("erkaeltung"), Tage(15, 16), 0, 0);
        Assert.Single(Schulsimulation.Verketten(new() { e, y }, (_, d) => d.Day != 14, schultage));
        // dazwischen ein Tag mit Unterricht: zwei eigene Ausfälle (Rückfall nach der Rückkehr)
        Assert.Equal(2, Schulsimulation.Verketten(new() { e, y }, (_, _) => true, schultage).Count);
        // Teilausfall (Arzttermin) bleibt eigener Ausfall
        var termin = new Schulsimulation.Ausfall("ABC", Art("arzt"), Tage(14), 2, 3);
        Assert.Equal(2, Schulsimulation.Verketten(new() { e, termin }, (_, _) => true, schultage).Count);
    }

    /// <summary>
    /// Ende zu Ende mit der Planung: vor simulierten Ausfällen ab Montag bzw. ab dem nächsten Unterrichtstag trägt die Vertretungsplanung eine
    /// Krankheit bis zum letzten Unterrichtstag davor ein (wie im gemeldeten Fall: krank bis Freitag, simuliert erneut krank ab Montag). Die
    /// Simulation läuft vier Wochen mit festem Startwert, UntPlan übernimmt die Abwesenheitsmeldungen zweimal täglich.
    /// </summary>
    [Fact]
    public async Task Bereits_krank_ergibt_nur_eine_Verlaengerung_und_eine_durchgehende_Absenz()
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var d = Demo.Beispielschule();
        d.AktivePeriode.Plan = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Seed = 3 })[0].Plan;
        var p = new PortalEinstellungen { Adresse = s.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
        var start = new DateTime(2026, 11, 9, 6, 0, 0);
        var rev = 0;
        async Task Hochladen(DateOnly ab) =>
            Assert.True((await UntPlanWebExport.HochladenAsync(p, UntPlanWebExport.PaketErstellen(d, ab, new WebExportOptionen { TageVoraus = 35, LehrerAbsenzen = true }) with { Revision = ++rev })).Ok);
        await Hochladen(DateOnly.FromDateTime(start));

        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        var db = s.Dienst<Db>();
        uhr.Fest = start;
        s.Dienst<UntPlanWeb.Dienste.Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        sim.Speichern(admin, new Simulationseinstellungen
        {
            Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false, Sprechtag = false, Antworten = false,
            Klassentermine = false, Anfragen = false, Lehreraktionen = false,
            Intensitaet = new Simulationsintensitaet { Lehrerausfaelle = 250, Abwesenheitsmeldungen = 100, UnsaubereMeldungen = 0 },
        });
        var ende = start.AddDays(26);
        var heute = DateOnly.FromDateTime(start);

        // Fall nachstellen: simulierte Ausfälle (ganztägig) ab dem 3. Tag; davor die letzten ein bis zwei Unterrichtstage als Krankheit eintragen
        var st0 = s.Dienst<Paketdienst>().Aktuell!;
        var w0 = sim.Welt(st0, sim.Laden(), start, ende);
        var lehrerId = d.Lehrer.ToDictionary(l => l.Kurzname, l => l.Id, StringComparer.OrdinalIgnoreCase);
        var krankheit = d.Abwesenheitsgruende.First(g => g.Langname == "Krankheit").Id;
        var eingetragen = new List<(string Lehrer, DateOnly Von, DateOnly Bis)>();
        // ein Fall mit schon vor dem Start laufender Abwesenheit (ohne eigene Erstmeldung), dann bevorzugt Ausfälle ab Montag (krank bis Freitag)
        var morgen = w0.Tagesliste.First(t => t > heute);
        foreach (var x in w0.Ausfaelle.Where(a => !a.Eingetragen && !a.Art.Teil && a.Bezug.Length == 0 && a.Von >= morgen && a.Von <= heute.AddDays(16))
                     .OrderBy(a => a.Von == morgen ? 0 : a.Von.DayOfWeek == DayOfWeek.Monday ? 1 : 2).ThenBy(a => a.Von).ThenBy(a => a.Lehrer, StringComparer.Ordinal))
        {
            if (eingetragen.Count >= 8 || eingetragen.Any(e => e.Lehrer == x.Lehrer) || !lehrerId.ContainsKey(x.Lehrer)) continue;
            if (x.Von == morgen && eingetragen.Count > 0) continue;
            // letzter Unterrichtstag davor und (wenn möglich) der Unterrichtstag davor
            var tage = w0.Tagesliste.Where(t => t < x.Von && (x.Von == morgen || t > heute) && w0.ImEinsatz(x.Lehrer, t)).TakeLast(2).ToList();
            if (tage.Count == 0 || w0.Ausfaelle.Any(a => a.Lehrer == x.Lehrer && a != x && a.Bis >= tage[0].AddDays(-7) && a.Von <= x.Bis)) continue;
            d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = lehrerId[x.Lehrer], Von = tage[0], Bis = tage[^1], GrundId = krankheit });
            eingetragen.Add((x.Lehrer, tage[0], tage[^1]));
        }
        Assert.NotEmpty(eingetragen);
        await Hochladen(heute);
        var st1 = s.Dienst<Paketdienst>().Aktuell!;
        var w1 = sim.Welt(st1, sim.Laden(), start, ende);
        // Ketten: eingetragene Abwesenheit mit simuliertem Abschnitt danach
        var ketten = w1.Ausfaelle.Where(a => a.Eingetragen && a.Folge.Any(f => !f.Eingetragen) && eingetragen.Any(e => e.Lehrer == a.Lehrer && e.Von == a.Von)).ToList();
        Assert.True(ketten.Count >= 3, string.Join("; ", eingetragen));
        Assert.Contains(ketten, k => k.Folge[0].Von.DayOfWeek == DayOfWeek.Monday);
        // niemand ist zugleich in zwei Ausfällen bzw. in zwei Ausfällen ohne Diensttag dazwischen
        foreach (var g in w1.Ausfaelle.Where(a => !a.Art.Teil).GroupBy(a => a.Lehrer))
        {
            var l = g.OrderBy(a => a.Von).ToList();
            for (var i = 1; i < l.Count; i++)
                Assert.True(w1.Tagesliste.Any(t => t > l[i - 1].Bis && t < l[i].Von && w1.ImEinsatz(g.Key, t)), $"{g.Key}: {l[i - 1].Von}-{l[i - 1].Bis} und {l[i].Von}-{l[i].Bis}");
        }

        var typen = new[] { WebRueckmeldungsTypen.Absenz, WebRueckmeldungsTypen.Anwesend, WebRueckmeldungsTypen.Nachricht };
        for (var t = start.AddHours(1); t <= ende; t = t.AddHours(t.Hour < 12 ? 13 : 11))
        {
            uhr.Fest = t;
            sim.Lauf();
            var liste = (await UntPlanWebExport.RueckmeldungenAsync(p)).Where(m => typen.Contains(m.Typ)).ToList();
            if (liste.Count == 0) continue;
            var (ok, nein) = UntPlanWebExport.Uebernehmen(d, liste, new List<string>());
            Assert.Empty(nein);
            await UntPlanWebExport.QuittierenAsync(p, ok);
            await Hochladen(DateOnly.FromDateTime(t));
        }

        // gesendete Krankmeldungen je Lehrkraft (Schlüssel km|Lehrkraft|Beginn|Art[|Ende])
        var gesendet = db.Liste("SELECT schluessel, zeit FROM simulation_ereignisse WHERE schluessel LIKE 'km|%' AND ergebnis = 'ok'",
                r => (K: r.Text("schluessel").Split('|'), Z: DateTime.ParseExact(r.Text("zeit"), "yyyy-MM-dd HH:mm", Inv)))
            .Select(x => (Lehrer: x.K[1], Von: DateOnly.ParseExact(x.K[2], "yyyy-MM-dd", Inv), Art: x.K[3],
                Bis: x.K.Length > 4 && DateOnly.TryParseExact(x.K[4], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var b) ? b : (DateOnly?)null, x.Z)).ToList();
        Assert.Contains(gesendet, x => x.Art == "start");
        var verlaengerungen = gesendet.Where(x => x.Art is "verl" or "fort" && x.Bis is not null).ToList();
        foreach (var g in gesendet.GroupBy(x => x.Lehrer))
        {
            var info = $"{g.Key}: " + string.Join("; ", g.OrderBy(x => x.Z).Select(x => $"{x.Z:dd.MM. HH:mm} {x.Von:dd.MM.} {x.Art} {x.Bis:dd.MM.}"));
            foreach (var v in g.Where(x => x.Art is "verl" or "fort" && x.Bis is not null))
            {
                // keine Erstmeldung für Tage, die eine Verlängerung schon abdeckt, und keine Verlängerung über Tage mit eigener Erstmeldung
                Assert.DoesNotContain(g, x => x.Art == "start" && x.Von > v.Von && x.Von <= v.Bis);
                // jede Verlängerung nennt ein späteres Ende als die vorherigen derselben Kette
                Assert.DoesNotContain(g, x => x.Art is "verl" or "fort" && x.Von == v.Von && x.Z < v.Z && x.Bis >= v.Bis);
                // nicht am selben Abend wie die Erstmeldung
                if (g.FirstOrDefault(x => x.Art == "start" && x.Von == v.Von) is { Lehrer: not null } st)
                    Assert.True(v.Z >= st.Z.AddHours(12), info);
            }
        }

        // die nachgestellten Fälle: keine Erstmeldung ab dem nächsten Unterrichtstag, stattdessen genau eine Verlängerung zum Ende des simulierten
        // Abschnitts, am letzten Krankheitstag bzw. an den freien Tagen bis zum Abend vor der Rückkehr
        foreach (var k in ketten.Where(k => k.Bis < DateOnly.FromDateTime(ende).AddDays(-2)))
        {
            var meine = gesendet.Where(x => x.Lehrer == k.Lehrer).ToList();
            var info = $"{k.Lehrer} {string.Join(",", k.Tage.Select(t => t.ToString("dd.MM.")))}: " + string.Join("; ", meine.OrderBy(x => x.Z).Select(x => $"{x.Z:dd.MM. HH:mm} {x.Von:dd.MM.} {x.Art} {x.Bis:dd.MM.}"));
            foreach (var f in k.Folge)
            {
                Assert.False(meine.Any(x => x.Art == "start" && x.Von >= f.Von && x.Von <= f.Bis), info);
                var passend = meine.Where(x => x.Art is "verl" or "fort" && x.Von == k.Von && x.Bis == f.Bis).ToList();
                Assert.True(passend.Count == 1, info);
                var v = passend[0];
                var vorher = k.Tage.Last(t => t < f.Von);
                Assert.True(v.Z >= vorher.ToDateTime(new TimeOnly(11, 0)) && v.Z < f.Von.ToDateTime(TimeOnly.MinValue), info);
            }
            // höchstens eine Meldung je Tag (die Erstmeldung der eingetragenen Abwesenheit ausgenommen, die mit dem Bekanntwerden kommt)
            Assert.All(meine.Where(x => x.Art != "start").GroupBy(x => x.Z.Date), x => Assert.Single(x));
            // Planung: eine durchgehende Absenz über alle Unterrichtstage der Kette, keine zweite daneben
            var abs = d.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == lehrerId[k.Lehrer] && a.Bis >= k.Von && a.Von <= k.Bis).ToList();
            var eine = Assert.Single(abs);
            Assert.True(eine.Von <= k.Von && eine.Bis >= k.Bis, $"{info} | Absenz {eine.Von}-{eine.Bis}");
        }
        Assert.NotEmpty(verlaengerungen);
        // schon vor dem Start krank: die Verlängerung trägt die Kette („fort“), ohne nachgeholte Erstmeldung
        if (ketten.FirstOrDefault(k => k.Von <= heute) is { } frueh)
        {
            Assert.DoesNotContain(gesendet, x => x.Lehrer == frueh.Lehrer && x.Von == frueh.Von && x.Art == "start");
            Assert.Contains(gesendet, x => x.Lehrer == frueh.Lehrer && x.Von == frueh.Von && x.Art == "fort");
        }
    }
}
