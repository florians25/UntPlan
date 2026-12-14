using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// „Krankmeldungen nur am Vorabend“ (Standard): Alle Meldungen der Lehrkräfte, die eine Vertretungsplanung erfordern (Mitteilungen an die
/// Verteilerliste und „Abwesenheit melden“), kommen an Schultagen zwischen 16:00 und 22:30 Uhr bzw. an freien Tagen, und immer vor dem Abend vor
/// dem ersten neu gemeldeten Tag. Ohne die Einstellung gibt es weiter Meldungen am Morgen. Dazu die leicht gesenkte Zahl der Krankmeldungen.
/// </summary>
public class KrankmeldungNurAbendsTests
{
    private static readonly DateTime Von = new(2026, 9, 1, 7, 0, 0), Bis = new(2026, 12, 18, 23, 0, 0);
    private static readonly long[] Seeds = { 4711, 11 };

    private static Simulationseinstellungen Einstellungen(Schulsimulation sim, long seed, bool nurAbends, Simulationsintensitaet? i = null) =>
        sim.Laden() with { Seed = seed, Start = $"{Von:yyyy-MM-dd HH:mm}", KrankmeldungenNurAbends = nurAbends, Intensitaet = i };

    /// <summary>Im Fenster: an Schultagen 16:00 bis 22:30 Uhr, an freien Tagen 9:00 bis 22:30 Uhr.</summary>
    private static bool ImFenster(Schulsimulation.Weltstand w, DateTime t) =>
        t.TimeOfDay <= new TimeSpan(22, 30, 0) && t.TimeOfDay >= (w.Schultag(DateOnly.FromDateTime(t)) ? new TimeSpan(16, 0, 0) : new TimeSpan(9, 0, 0));

    [Fact]
    public void Standard_ist_nur_am_Vorabend() => Assert.True(new Simulationseinstellungen().KrankmeldungenNurAbends);

    [Fact]
    public async Task Mit_Einstellung_alle_Meldungen_am_Vorabend_ohne_die_Einstellung_auch_morgens()
    {
        await using var s = await Testserver.StartenAsync();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var ab = Von.AddDays(1);
        int meldungen = 0, abwesenheiten = 0;
        foreach (var seed in Seeds)
        {
            var e = Einstellungen(sim, seed, true);
            var w = sim.Welt(st, e, Von, Bis);
            var simuliert = w.Ausfaelle.Where(a => !a.Eingetragen).ToList();
            // nichts, was erst im Lauf des Schultags entsteht (früher gehen, danach weiter krank)
            Assert.DoesNotContain(simuliert, a => a.Art.Modus == "frueher" || a.Bezug == "heimgegangen");
            Assert.Contains(simuliert, a => a.Art.Modus == "spaeter");

            // Mitteilungen an die Verteilerliste
            foreach (var (a, schluessel, zeit, betreff, text) in sim.KrankmeldungenJeAusfall(st, e, ab, Bis))
            {
                meldungen++;
                var info = $"[{seed}] {schluessel} {a.Art.Id} {a.Von:ddd dd.MM.} gesendet {zeit:ddd dd.MM. HH:mm}: {betreff}";
                Assert.True(ImFenster(w, zeit), info);
                if (a.Eingetragen) continue;
                var art = schluessel.Split('|')[3];
                // die Erstmeldung kommt spätestens am Abend vor dem ersten Tag, „später kommen“ nennt den Tag („morgen“ statt „heute“)
                if (art == "start")
                {
                    Assert.True(DateOnly.FromDateTime(zeit) < a.Von, info);
                    if (a.Art.Modus == "spaeter") Assert.DoesNotContain("heute", $"{betreff} {text}".ToLowerInvariant().Replace("heute nachmittag", ""));
                }
            }

            // „Abwesenheit melden“: jeder neu gemeldete Unterrichtstag erst nach dem Abend der Meldung
            foreach (var g in sim.Abwesenheitsmeldungsplan(st, e, ab, Bis).Where(m => !m.Ausfall.Eingetragen).GroupBy(m => m.Ausfall))
            {
                var bekannt = new HashSet<DateOnly>();
                foreach (var m in g.OrderBy(m => m.Zeit))
                {
                    abwesenheiten++;
                    var info = $"[{seed}] {m.Schluessel} {m.Variante} {m.Von}-{m.Bis} gesendet {m.Zeit:ddd dd.MM. HH:mm}";
                    Assert.True(ImFenster(w, m.Zeit), info);
                    Assert.NotEqual("nachtraeglich", m.Variante);
                    if (m.Art != "melden") { Assert.True(DateOnly.FromDateTime(m.Zeit) < m.Von, info); continue; }
                    for (var d = m.Von; d <= m.Bis; d = d.AddDays(1))
                        if (w.Schultag(d) && bekannt.Add(d)) Assert.True(DateOnly.FromDateTime(m.Zeit) < d, info);
                }
            }
        }
        Assert.True(meldungen > 100 && abwesenheiten > 50, $"{meldungen} Mitteilungen, {abwesenheiten} Abwesenheitsmeldungen");

        // ohne die Einstellung wie bisher: Erstmeldungen auch früh morgens, Heimgehen im Lauf des Tages
        var aus = Einstellungen(sim, 4711, false);
        var morgens = sim.KrankmeldungenJeAusfall(st, aus, ab, Bis).Where(x => x.Schluessel.EndsWith("|start") && x.Zeit.Hour is >= 5 and < 8).ToList();
        Assert.NotEmpty(morgens);
        Assert.Contains(morgens, x => DateOnly.FromDateTime(x.Zeit) == x.Ausfall.Von);
        Assert.Contains(sim.Welt(st, aus, Von, Bis).Ausfaelle, a => a.Art.Modus == "frueher");
        Assert.Contains(sim.Abwesenheitsmeldungsplan(st, aus, ab, Bis), m => m.Zeit.Hour < 8 && DateOnly.FromDateTime(m.Zeit) == m.Von);
    }

    [Fact]
    public async Task Krankmeldungen_leicht_seltener_und_weiter_einstellbar()
    {
        await using var s = await Testserver.StartenAsync();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        // Basis um 12 % gesenkt
        Assert.Equal(0.88 * (1.0 + 0.022 * 60), Schulsimulation.Krankmeldungsbasis(60), 6);
        // gleicher Lauf: Standard gegenüber dem früheren Niveau (Regler 114 % entspricht der alten Basis)
        int Anzahl(Simulationsintensitaet? i) => Seeds.Sum(seed =>
            sim.Welt(st, Einstellungen(sim, seed, false, i), Von, Bis).Ausfaelle.Count(a => !a.Eingetragen && a.Von > DateOnly.FromDateTime(Von)));
        var jetzt = Anzahl(null);
        var frueher = Anzahl(new Simulationsintensitaet { Lehrerausfaelle = 114 });
        Assert.InRange(jetzt / (double)frueher, 0.8, 0.95);
        // weiter über die Intensität einstellbar
        Assert.True(Anzahl(new Simulationsintensitaet { Lehrerausfaelle = 200 }) > 1.6 * jetzt);
    }
}
