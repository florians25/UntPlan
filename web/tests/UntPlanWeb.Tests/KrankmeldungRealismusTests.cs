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
/// Krankmeldungen der Lehrkräfte wie im echten Schulalltag: schiefe Krankheitsneigung mit festen Ausreißern, Dauer meist kurz und selten lang,
/// Ansteckung unter engen Kontakten, Heimgehen im Lauf des Tages, Rückfälle; dazu Abwesenheitsmeldungen über UntPlanWeb, teils unsauber
/// (doppelt, überlappend, über freie Tage, nachträglich, früher zurück), die UntPlan sauber zu je einer Absenz zusammenführt.
/// </summary>
public class KrankmeldungRealismusTests
{
    private static readonly DateTime Von = new(2026, 9, 1, 7, 0, 0), Bis = new(2027, 6, 30, 23, 0, 0);
    private static readonly long[] Seeds = { 4711, 11, 12 };
    private static bool Ci(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static Schulsimulation.Weltstand Welt(Schulsimulation sim, Stand st, long seed, Simulationsintensitaet? i = null, bool nurAbends = true) =>
        sim.Welt(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00", Intensitaet = i, KrankmeldungenNurAbends = nurAbends }, Von, Bis);

    private static List<Schulsimulation.Ausfall> Simuliert(Schulsimulation.Weltstand w) => w.Ausfaelle.Where(a => !a.Eingetragen && a.Bis <= new DateOnly(2027, 6, 20)).ToList();

    [Fact]
    public async Task Krankheitsneigung_schief_mit_festen_Ausreissern_und_realistischer_Dauer()
    {
        await using var s = await Testserver.StartenAsync();
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var ganz = new List<Schulsimulation.Ausfall>();
        var ausreisserJeSeed = new List<HashSet<string>>();
        foreach (var seed in Seeds)
        {
            var w = Welt(sim, st, seed);
            var lehrer = w.KlassenDerLehrkraft.Keys.Where(k => !w.Ausgenommen.Contains(k) && k is not ("---" or "???" or "+++")).Order(StringComparer.Ordinal).ToList();
            var neigung = Schulsimulation.Krankheitsneigung(seed, lehrer, new Simulationsintensitaet());
            // fest je Startwert, Anteil laut Regler (5 %)
            Assert.Equal(neigung.Where(x => x.Value.Ausreisser).Select(x => x.Key).Order(), Schulsimulation.Krankheitsneigung(seed, lehrer).Where(x => x.Value.Ausreisser).Select(x => x.Key).Order());
            var ausreisser = neigung.Where(x => x.Value.Ausreisser).Select(x => x.Key).ToHashSet();
            Assert.Equal((int)Math.Round(lehrer.Count * 0.05), ausreisser.Count);
            ausreisserJeSeed.Add(ausreisser);
            var aus = Simuliert(w);
            ganz.AddRange(aus.Where(a => !a.Art.Teil));
            // Krankheitstage je Lehrkraft: Ausreißer ein Vielfaches des Medians, viele Lehrkräfte nur wenige Ausfälle
            int Tage(string l) => aus.Where(a => a.Lehrer == l).Sum(a => a.Tage.Count);
            var andere = lehrer.Where(l => !ausreisser.Contains(l)).Select(Tage).Order().ToList();
            var median = andere[andere.Count / 2];
            Assert.True(ausreisser.Average(Tage) >= 3 * median, $"Ausreißer {ausreisser.Average(Tage):F1} Tage, Median {median}");
            var anzahl = lehrer.Select(l => aus.Count(a => a.Lehrer == l)).OrderByDescending(x => x).ToList();
            Assert.True(anzahl.Take(lehrer.Count / 10).Sum() >= 0.22 * anzahl.Sum(), "die oberen 10 % haben einen großen Teil der Ausfälle");
            Assert.True(anzahl.Count(x => x <= 3) >= 0.2 * lehrer.Count, "viele Lehrkräfte sind selten krank");
            // Ausreißer fallen auch länger aus: je Lehrkraft deutlich mehr Ausfälle ab sechs Tagen
            double Lang(Func<string, bool> f) => lehrer.Where(f).Average(l => aus.Count(a => a.Lehrer == l && a.Tage.Count >= 6));
            Assert.True(Lang(ausreisser.Contains) > 2 * Lang(l => !ausreisser.Contains(l)), $"{Lang(ausreisser.Contains):F2} / {Lang(l => !ausreisser.Contains(l)):F2}");
        }
        // zufällig gewählt: je Startwert andere Ausreißer
        Assert.NotEqual(ausreisserJeSeed[0].Order(), ausreisserJeSeed[1].Order());
        // Dauer: meist ein bis drei Tage, einige rund eine Woche, selten mehrere Wochen
        double Anteil(Func<Schulsimulation.Ausfall, bool> f) => ganz.Count(f) / (double)ganz.Count;
        Assert.InRange(Anteil(a => a.Tage.Count <= 3), 0.7, 0.92);
        Assert.InRange(Anteil(a => a.Tage.Count is >= 4 and <= 7), 0.07, 0.3);
        Assert.InRange(Anteil(a => a.Tage.Count >= 10), 0.003, 0.06);
        // Regler 0: keine Ausreißer; kleines Kollegium: mindestens eine
        Assert.DoesNotContain(Schulsimulation.Krankheitsneigung(1, Enumerable.Range(0, 40).Select(i => $"L{i}").ToList(), new Simulationsintensitaet { Ausreisser = 0 }), x => x.Value.Ausreisser);
        Assert.Single(Schulsimulation.Krankheitsneigung(1, Enumerable.Range(0, 12).Select(i => $"L{i}").ToList()), x => x.Value.Ausreisser);
    }

    [Fact]
    public async Task Ansteckung_Heimgehen_Rueckfaelle_und_Haeufung_an_Montag_und_Freitag()
    {
        await using var s = await Testserver.StartenAsync();
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(6))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        // Ansteckung: Folgefälle bei engen Kontakten deutlich häufiger als bei anderen (Verhältnis der Paarquoten), mit Regler 0 kaum
        double Verhaeltnis(int ansteckung)
        {
            int nah = 0, fern = 0, nahPaare = 0, alle = 0;
            foreach (var seed in Seeds)
            {
                var w = Welt(sim, st, seed, new Simulationsintensitaet { Ansteckung = ansteckung });
                var lehrer = w.KlassenDerLehrkraft.Keys.Where(k => !w.Ausgenommen.Contains(k)).ToList();
                var kontakte = Schulsimulation.EngeKontakte(st, lehrer, w.KlassenDerLehrkraft);
                nahPaare += kontakte.Sum(x => x.Value.Count);
                alle += lehrer.Count * (lehrer.Count - 1);
                var ansteckend = Simuliert(w).Where(a => a.Art.Id is "erkaeltung" or "fieber" or "infekt" or "magen" or "corona").ToList();
                int I(DateOnly d) => w.Tagesliste.BinarySearch(d);
                foreach (var a in ansteckend)
                    foreach (var b in ansteckend)
                        if (a.Lehrer != b.Lehrer && I(a.Von) - I(b.Von) is >= 1 and <= 6)
                        {
                            if (kontakte.TryGetValue(b.Lehrer, out var k) && k.Contains(a.Lehrer)) nah++;
                            else fern++;
                        }
            }
            return nah / (double)nahPaare / (fern / (double)(alle - nahPaare));
        }
        var ohne = Verhaeltnis(0);
        var mit = Verhaeltnis(100);
        Assert.True(mit > 1.5 && mit > ohne * 1.3, $"ohne {ohne:F2}, mit {mit:F2}");

        // Heimgehen im Lauf des Tages gibt es nur ohne „Krankmeldungen nur am Vorabend“
        // (alle Startwerte: rund ein neuer Ausfall je Schultag, Heimgehen ist darunter selten)
        var aus = Seeds.SelectMany(seed => Simuliert(Welt(sim, st, seed, nurAbends: false))).ToList();
        // im Lauf des Tages erkrankt (ab der 3. bis 6. Stunde nach Hause), oft am nächsten Unterrichtstag weiter krank
        var heim = aus.Where(a => a.Art.Id == "unwohl").ToList();
        Assert.NotEmpty(heim);
        Assert.All(heim, a => Assert.True(a.Tage.Count == 1 && a.StundeBis == 99));
        // meist ab der 3. Stunde oder später (früher nur, wenn die Lehrkraft danach keinen Unterricht mehr hat)
        Assert.True(heim.Count(a => a.StundeVon >= 3) >= 0.5 * heim.Count && heim.Count(a => a.StundeVon >= 2) >= 0.85 * heim.Count, string.Join(", ", heim.Select(a => a.StundeVon)));
        Assert.Contains(aus, a => a.Bezug == "heimgegangen" && heim.Any(h => h.Lehrer == a.Lehrer && h.Von < a.Von && a.Von.DayNumber - h.Von.DayNumber <= 4));
        Assert.Contains(aus, a => a.Bezug == "rueckfall");
        // Häufung: Montag und Freitag mehr neue Ausfälle als Dienstag bis Donnerstag
        var neu = Seeds.SelectMany(x => Simuliert(Welt(sim, st, x))).GroupBy(a => a.Von.DayOfWeek).ToDictionary(g => g.Key, g => g.Count() / (double)g.Select(a => a.Von).Distinct().Count());
        var mitte = new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday }.Average(d => neu[d]);
        Assert.True(neu[DayOfWeek.Monday] > mitte && neu[DayOfWeek.Friday] > mitte, string.Join(", ", neu.Select(x => $"{x.Key}: {x.Value:F2}")));
        // Meldungstexte zum Heimgehen und zur Fortsetzung
        var m = sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Seed = 4711, Start = "2026-09-01 07:00", KrankmeldungenNurAbends = false }, Von, Bis);
        Assert.Contains(m, x => x.Ausfall.Bezug == "heimgegangen" && x.Schluessel.EndsWith("|start") && (x.Text.Contains("Heimgehen") || x.Text.Contains("nach Hause")));
    }

    [Fact]
    public async Task Abwesenheitsmeldungen_mit_Anteil_unsauberer_Meldungen()
    {
        await using var s = await Testserver.StartenAsync();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var varianten = new HashSet<string>();
        int ausfaelle = 0, gemeldet = 0, unsauber = 0;
        foreach (var seed in Seeds)
        {
            // alle Varianten (auch „nachträglich“) nur ohne „Krankmeldungen nur am Vorabend“
            var e = sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00", KrankmeldungenNurAbends = false };
            var w = sim.Welt(st, e, Von, Bis);
            var plan = sim.Abwesenheitsmeldungsplan(st, e, Von, Bis);
            var aus = Simuliert(w).Where(a => a.Von > new DateOnly(2026, 9, 2)).ToList();
            ausfaelle += aus.Count;
            var je = plan.GroupBy(m => m.Ausfall).ToDictionary(g => g.Key, g => g.ToList());
            gemeldet += aus.Count(je.ContainsKey);
            unsauber += aus.Count(a => je.TryGetValue(a, out var l) && l[0].Variante != "sauber");
            foreach (var (a, l) in je.Where(x => x.Key.Bis <= new DateOnly(2027, 6, 10)))
            {
                varianten.Add(l[0].Variante);
                Assert.All(l, m => Assert.True(m.Bis >= m.Von));
                Assert.Single(l.Select(m => m.Variante).Distinct());
                var melden = l.Where(m => m.Art == "melden").ToList();
                Assert.NotEmpty(melden);
                if (a.Art.Teil) { Assert.All(melden, m => Assert.Equal((a.Von, a.Von, a.StundeVon), (m.Von, m.Bis, m.StundeVon!.Value))); continue; }
                // jede gemeldete Spanne liegt im Ausfall bzw. erweitert ihn nur um Tage ohne Unterricht der Lehrkraft (außer „früher zurück“, auch wenn
                // die Lehrkraft in der Mitteilung schon ein späteres Ende angekündigt hat und dann früher zurückkommt)
                bool Frei(DateOnly d) => !w.Schultag(d) || !w.ImEinsatz(a.Lehrer, d);
                var frueh = Schulsimulation.Ankuendigung(w, a) == "frueh";
                foreach (var m in melden)
                    for (var d = m.Von; d <= m.Bis; d = d.AddDays(1))
                        if (d < a.Von || d > a.Bis) Assert.True(Frei(d) || l[0].Variante == "frueher" || frueh && d > a.Bis, $"{l[0].Variante} {a.Lehrer} {a.Von}-{a.Bis}: {m.Von}-{m.Bis}");
                // angekündigt länger, früher zurück: „wieder anwesend“ zum Tag der Rückkehr
                if (frueh && melden.Max(m => m.Bis) > a.Bis) Assert.Contains(l, m => m.Art == "anwesend" && m.Von == w.NaechsterEinsatz(a.Lehrer, a.Bis));
                // gemeldet wird der ganze Ausfall (Zusammenführung der Meldungen ohne Lücke an Unterrichtstagen)
                Assert.All(a.Tage, t => Assert.True(melden.Any(m => m.Von <= t && m.Bis >= t), $"{l[0].Variante} {a.Lehrer} {a.Art.Id} {string.Join(",", a.Tage)}: {string.Join("; ", melden.Select(m => $"{m.Von}-{m.Bis}"))}"));
                switch (l[0].Variante)
                {
                    case "doppelt": Assert.Equal(2, melden.Count(m => m.Von == melden[0].Von && m.Bis == melden[0].Bis)); break;
                    case "frei": Assert.True(melden[0].Von < a.Von); break;
                    case "nachtraeglich": Assert.True(melden[0].Zeit > a.Von.ToDateTime(new TimeOnly(7, 30))); break;
                    case "korrektur": Assert.True(melden.Count >= 2); break;
                    case "frueher":
                        Assert.True(melden[0].Bis > a.Bis);
                        if (l.FirstOrDefault(m => m.Art == "anwesend") is { } an)
                        {
                            Assert.Equal(w.NaechsterEinsatz(a.Lehrer, a.Bis), an.Von);
                            Assert.True(an.Zeit > melden.Max(m => m.Zeit) && an.Zeit < an.Von.ToDateTime(TimeOnly.MinValue));
                        }
                        break;
                }
            }
        }
        Assert.InRange(gemeldet / (double)ausfaelle, 0.45, 0.75);
        Assert.InRange(unsauber / (double)gemeldet, 0.2, 0.5);
        // „gesamt“ gibt es nur bei langen Ausfällen mit Verlängerung, und die sind selten: weitere Startwerte mit mehr längeren Ausfällen
        for (var seed = 20L; seed < 30 && !varianten.Contains("gesamt"); seed++)
            foreach (var m in sim.Abwesenheitsmeldungsplan(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00", KrankmeldungenNurAbends = false,
                         Intensitaet = new Simulationsintensitaet { LangeAusfaelle = 300, UnsaubereMeldungen = 100 } }, Von, Bis))
                varianten.Add(m.Variante);
        Assert.True(Schulsimulation.Meldungsvarianten.Length == varianten.Count(v => v is not ("sauber" or "eingetragen")), string.Join(", ", varianten));
        // Regler: ohne Abwesenheitsmeldungen keine, ohne Unsauberkeiten nur saubere
        var aus0 = sim.Laden() with { Seed = 4711, Start = "2026-09-01 07:00", Intensitaet = new Simulationsintensitaet { Abwesenheitsmeldungen = 0 } };
        Assert.Empty(sim.Abwesenheitsmeldungsplan(st, aus0, Von, Bis));
        var sauber = sim.Laden() with { Seed = 4711, Start = "2026-09-01 07:00", Intensitaet = new Simulationsintensitaet { UnsaubereMeldungen = 0 } };
        Assert.All(sim.Abwesenheitsmeldungsplan(st, sauber, Von, Bis), m => Assert.True(m.Variante is "sauber" or "eingetragen"));
    }

    /// <summary>
    /// Ende zu Ende: Die Simulation läuft drei Wochen nur mit Krankmeldungen (alle auch über „Abwesenheit melden“, alle unsauber); UntPlan holt
    /// zweimal täglich die Rückmeldungen ab, übernimmt sie und lädt die Planung wieder hoch. Ergebnis: je Lehrkraft und Zeitraum eine Absenz,
    /// keine doppelten Vertretungen, offene Vertretungen nur für tatsächliche Stunden, jeder gemeldete Krankheitstag ist abgedeckt und „früher
    /// wieder da“ gibt den Tag der Rückkehr frei.
    /// </summary>
    [Fact]
    public async Task Krankmeldungen_kommen_als_zusammengefuehrte_Absenzen_in_UntPlan_an()
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var d = Demo.Beispielschule();
        d.AktivePeriode.Plan = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Seed = 3 })[0].Plan;
        var p = new PortalEinstellungen { Adresse = s.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
        var start = new DateTime(2026, 11, 9, 6, 0, 0);
        var rev = 0;
        async Task Hochladen(DateOnly ab) =>
            Assert.True((await UntPlanWebExport.HochladenAsync(p, UntPlanWebExport.PaketErstellen(d, ab, new WebExportOptionen { TageVoraus = 28, LehrerAbsenzen = true }) with { Revision = ++rev })).Ok);
        await Hochladen(DateOnly.FromDateTime(start));

        var uhr = s.Dienst<Uhr>();
        var sim = s.Dienst<Schulsimulation>();
        uhr.Fest = start;
        s.Dienst<UntPlanWeb.Dienste.Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        sim.Speichern(admin, new Simulationseinstellungen
        {
            Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false, Sprechtag = false, Antworten = false,
            Klassentermine = false, Anfragen = false, Lehreraktionen = false,
            Intensitaet = new Simulationsintensitaet { Lehrerausfaelle = 250, Abwesenheitsmeldungen = 100, UnsaubereMeldungen = 100 },
        });
        var ende = start.AddDays(19);
        var typen = new[] { WebRueckmeldungsTypen.Absenz, WebRueckmeldungsTypen.Anwesend, WebRueckmeldungsTypen.Nachricht };
        var uebernommen = new List<WebRueckmeldung>();
        for (var t = start.AddHours(1); t <= ende; t = t.AddHours(t.Hour < 12 ? 13 : 11))
        {
            uhr.Fest = t;
            sim.Lauf();
            // Vertretungsplanung: Absenzen* abholen, übernehmen, quittieren, Planung hochladen
            var liste = (await UntPlanWebExport.RueckmeldungenAsync(p)).Where(m => typen.Contains(m.Typ)).ToList();
            if (liste.Count == 0) continue;
            var (ok, nein) = UntPlanWebExport.Uebernehmen(d, liste, new List<string>());
            Assert.Empty(nein);
            uebernommen.AddRange(liste);
            await UntPlanWebExport.QuittierenAsync(p, ok);
            await Hochladen(DateOnly.FromDateTime(t));
        }

        var e = sim.Laden();
        var plan = sim.Abwesenheitsmeldungsplan(s.Dienst<Paketdienst>().Aktuell!, e, start, ende);
        Assert.True(uebernommen.Count(m => m.Typ == WebRueckmeldungsTypen.Absenz) >= 8, $"{uebernommen.Count} Meldungen");
        Assert.True(plan.Select(m => m.Variante).Distinct().Count() >= 4, string.Join(", ", plan.Select(m => m.Variante).Distinct()));
        // überlappende bzw. doppelte Meldungen derselben Lehrkraft: zusammengeführt (keine zwei Absenzen mit gemeinsamen Tagen und gleichem Grund)
        var absenzen = d.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer).ToList();
        Assert.True(absenzen.Count < uebernommen.Count(m => m.Typ == WebRueckmeldungsTypen.Absenz), "mehrere Meldungen wurden zu einer Absenz");
        foreach (var g in absenzen.GroupBy(a => (a.ElementId, a.GrundId)))
        {
            var l = g.OrderBy(a => a.Von).ToList();
            for (var i = 1; i < l.Count; i++) Assert.True(l[i].Von > l[i - 1].Bis, $"Absenzen überlappen: {l[i - 1].Von}-{l[i - 1].Bis} und {l[i].Von}-{l[i].Bis}");
        }
        // keine doppelten Vertretungen; offene Vertretungen nur für Stunden, die die Lehrkraft laut Plan hat (nie an ihren freien Tagen)
        Assert.DoesNotContain(d.Vertretungen.Where(v => v.UnterrichtId.HasValue && v.LehrerId.HasValue).GroupBy(v => (v.Datum, v.Stunde, v.UnterrichtId, v.ZeilenIndex, v.LehrerId)), x => x.Count() > 1);
        foreach (var v in d.Vertretungen.Where(v => v.Offen && v.UnterrichtId.HasValue && v.LehrerId.HasValue && absenzen.Any(a => a.ElementId == v.LehrerId)))
            Assert.Contains(Tagesplan.Regulaer(d, v.Datum), r => r.LehrerId == v.LehrerId && r.Stunde == v.Stunde);
        // jeder gemeldete Krankheitstag (ganztägig, gemeldet bis zum vorletzten Abruf) ist in UntPlan abgedeckt
        var lehrerId = d.Lehrer.ToDictionary(l => l.Kurzname, l => l.Id, StringComparer.OrdinalIgnoreCase);
        var abgerufen = ende.AddHours(-24);
        var gepruefte = 0;
        foreach (var g in plan.Where(m => !m.Ausfall.Art.Teil).GroupBy(m => m.Ausfall))
        {
            if (g.Any(m => m.Zeit > abgerufen)) continue;
            foreach (var tag in g.Key.Tage.Where(x => x <= DateOnly.FromDateTime(abgerufen)))
            {
                Assert.Contains(absenzen, a => a.ElementId == lehrerId[g.Key.Lehrer] && a.Deckt(tag, 1));
                gepruefte++;
            }
            // früher wieder da: Tag der Rückkehr ist frei
            // (sofern keine spätere Meldung den Tag wieder abdeckt, etwa ein Rückfall am Tag der Rückkehr)
            if (g.FirstOrDefault(m => m.Art == "anwesend") is { } an && !uebernommen.Any(m => m.Typ == WebRueckmeldungsTypen.Absenz && Ci(m.Lehrer, g.Key.Lehrer)
                    && m.Erstellt > an.Zeit && string.CompareOrdinal(m.Von, an.Von.ToString("yyyy-MM-dd")) <= 0 && string.CompareOrdinal(m.Bis ?? m.Von, an.Von.ToString("yyyy-MM-dd")) >= 0))
                Assert.False(absenzen.Any(a => a.ElementId == lehrerId[g.Key.Lehrer] && a.Deckt(an.Von, 1)),
                    $"{g.Key.Lehrer} {g.Key.Von}-{g.Key.Bis} zurück {an.Von} ({an.Zeit}): " + string.Join("; ", absenzen.Where(a => a.ElementId == lehrerId[g.Key.Lehrer]).Select(a => $"{a.Von}-{a.Bis}"))
                    + " | " + string.Join("; ", uebernommen.Where(m => Ci(m.Lehrer, g.Key.Lehrer)).Select(m => $"{m.Typ} {m.Von}-{m.Bis} {m.Erstellt}"))
                    + " | " + string.Join("; ", s.Dienst<Db>().Liste("SELECT schluessel, ergebnis FROM simulation_ereignisse WHERE schluessel LIKE 'kw|' || @l || '|%'", r => r.Text("schluessel") + "=" + r.Text("ergebnis"), Db.P("@l", g.Key.Lehrer))));
        }
        Assert.True(gepruefte >= 5, $"{gepruefte}");
    }
}
