using System.Text.RegularExpressions;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Textbaukasten der Simulation: viele stimmige Varianten (Kennzahlen), keine Gedankenstriche bzw. Mittelpunkte, Folgemeldungen an allen
/// Wochentagen einschließlich Freitag.
/// </summary>
public class TextbaukastenTests
{
    [Fact]
    public void Varianten_und_Schreibweise()
    {
        var tb = Textbaukasten.Standard;
        var vermerke = tb.Vermerke.Sum(v => v.Vorlagen.Sum(x => tb.Varianten(x)));
        Assert.True(vermerke >= 1000, $"{vermerke} Vermerkvarianten");
        var entschuldigungen = tb.Entschuldigungen.Values.Sum(l => l.Sum(x => x.Contains("{krankheit}") ? tb.Krankheiten.Count : 1));
        Assert.True(entschuldigungen >= 60, $"{entschuldigungen}");
        Assert.True(tb.Hausaufgaben.Values.Sum(l => l.Count) >= 40);
        foreach (var t in tb.Slots.Values.SelectMany(x => x).Concat(tb.Vermerke.SelectMany(v => v.Vorlagen)).Concat(tb.Entschuldigungen.Values.SelectMany(x => x))
                     .Concat(tb.Hausaufgaben.Values.SelectMany(x => x)).Concat(tb.Notizen).Concat(tb.Krankmeldungen.Values.SelectMany(x => x.Values.SelectMany(y => y))))
        {
            Assert.DoesNotContain(" – ", t);
            Assert.DoesNotContain("·", t);
            Assert.DoesNotContain(" - ", t);
        }
        // zusätzliche Formulierungen der Krankmeldungen sind in den Ausfallarten
        Assert.Contains(Schulsimulation.Ausfallarten.First(a => a.Id == "erkaeltung").Saetze, x => x.Contains("Schnupfen"));
        // gefüllte Vorlagen: keine offenen Platzhalter außer Zahlen
        var z = new Zufall(7);
        for (var i = 0; i < 500; i++)
        {
            var v = z.Wahl(tb.Vermerke);
            var t = tb.Fuellen(z.Wahl(v.Vorlagen), z, new Dictionary<string, string> { ["n"] = "Mia" });
            Assert.DoesNotMatch(@"\{[a-zäöü]+\}", Regex.Replace(t, @"\{[sab]\}", ""));
            Assert.DoesNotContain("  ", t);
            Assert.DoesNotContain(" .", t);
        }
    }

    [Fact]
    public async Task Folgemeldungen_auch_freitags()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var sim = s.Dienst<Schulsimulation>();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        // Folgemeldungen sind selten (rund ein neuer Ausfall je Schultag, meist nur eine Meldung je Ausfall): mehrere Startwerte
        var folge = new long[] { 4711, 11, 12, 13, 14, 15 }.SelectMany(seed => sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Seed = seed, Start = "2026-09-01 07:00" },
            new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0))).Where(x => !x.Schluessel.EndsWith("|start")).ToList();
        Assert.True(folge.Count > 60, $"{folge.Count} Folgemeldungen");
        foreach (var tag in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            Assert.Contains(folge, x => x.Zeit.DayOfWeek == tag);
        var freitag = folge.Count(x => x.Zeit.DayOfWeek == DayOfWeek.Friday) / (double)folge.Count;
        Assert.InRange(freitag, 0.12, 0.4);
        // typisch freitags: Verlängerung bzw. Gesundmeldung zum Montag
        Assert.Contains(folge, x => x.Zeit.DayOfWeek == DayOfWeek.Friday && x.Schluessel.Contains("|verl|"));
        Assert.Contains(folge, x => x.Zeit.DayOfWeek == DayOfWeek.Friday && x.Schluessel.EndsWith("|gesund") && x.Text.Contains("Montag"));
    }
}
