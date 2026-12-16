using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Simulierte Ausfälle nur an Tagen mit Unterricht bzw. Aufsicht der Lehrkraft (Teilzeitkräfte haben freie Tage): Beginn und Ende an solchen Tagen,
/// jede Erstmeldung mit mindestens einer betroffenen Stunde, die Gesundmeldung nennt den nächsten Tag mit Unterricht.
/// </summary>
public class AusfallUnterrichtstageTests
{
    [Fact]
    public async Task Ausfaelle_nur_an_Unterrichtstagen_und_Gesundmeldung_zum_naechsten_Unterrichtstag()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var sim = s.Dienst<Schulsimulation>();
        var plan = s.Dienst<Plandienst>();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var von = new DateTime(2026, 9, 1, 7, 0, 0);
        var bis = new DateTime(2027, 6, 30, 23, 0, 0);
        // im Beispiel haben Lehrkräfte freie Tage (sonst prüft der Test nichts)
        var montag = new DateOnly(2026, 11, 2);
        var woche = Enumerable.Range(0, 5).Select(i => plan.LehrerImEinsatz(st, montag.AddDays(i))).ToList();
        Assert.Contains(st.Lehrer.Keys, l => woche.Any(t => t.Contains(l)) && woche.Any(t => !t.Contains(l)));
        int ausfaelle = 0, gesund = 0;
        foreach (var seed in new long[] { 4711, 11, 12 })
        {
            var e = sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" };
            var w = sim.Welt(st, e, von, bis);
            foreach (var a in w.Ausfaelle.Where(a => !a.Eingetragen && a.Bis <= new DateOnly(2027, 6, 20)))
            {
                Assert.True(plan.LehrerImEinsatz(st, a.Von).Contains(a.Lehrer), $"{a.Lehrer} beginnt am {a.Von} ohne Unterricht");
                Assert.True(plan.LehrerImEinsatz(st, a.Bis).Contains(a.Lehrer), $"{a.Lehrer} endet am {a.Bis} ohne Unterricht");
                ausfaelle++;
            }
            foreach (var x in sim.KrankmeldungenJeAusfall(st, e, von, bis).Where(x => x.Ausfall.Bis <= new DateOnly(2027, 6, 20)))
            {
                if (x.Schluessel.EndsWith("|start"))
                    Assert.NotEmpty(sim.BetroffeneStunden(st, x.Ausfall, x.Ausfall.Bis));
                if (!x.Schluessel.EndsWith("|gesund")) continue;
                // nächster Tag mit Unterricht der Lehrkraft nach dem Ausfall
                var naechster = DateOnly.FromDateTime(x.Ausfall.Bis.ToDateTime(TimeOnly.MinValue));
                do naechster = w.Schultag(naechster.AddDays(1), 0); while (!plan.LehrerImEinsatz(st, naechster).Contains(x.Ausfall.Lehrer));
                var morgen = naechster == DateOnly.FromDateTime(x.Zeit).AddDays(1);
                Assert.True((x.Text + x.Betreff).Contains(naechster.ToString("dd.MM.")) || morgen && (x.Text + x.Betreff).Contains("morgen", StringComparison.OrdinalIgnoreCase),
                    $"{x.Ausfall.Lehrer} bis {x.Ausfall.Bis}, erwartet {naechster}, gesendet {x.Zeit}: {x.Betreff} | {x.Text.Replace("\n", " ")}");
                gesund++;
            }
        }
        Assert.True(ausfaelle > 200, $"{ausfaelle}");
        // Gesundmeldungen sind selten (nur bei früherer Rückkehr bzw. nach einer Meldung ohne Ende), dazu rund eine neue Krankmeldung je Schultag
        Assert.True(gesund >= 10, $"{gesund}");
    }
}
