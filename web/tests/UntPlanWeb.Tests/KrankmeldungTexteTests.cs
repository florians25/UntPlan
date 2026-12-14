using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Aufgabenhinweise in Krankmeldungen: am Berufskolleg überwiegend Teams, Moodle bzw. LOGINEO, oft gar kein Hinweis, Projekte und Lernsituationen
/// in IT- und Fachunterricht, Buchseiten nur sehr selten und nie in Lernfeld-Fächern; Zeitangaben passend zum Sendezeitpunkt.
/// </summary>
public class KrankmeldungTexteTests
{
    /// <summary>Berufskolleg aus der Demo: IT-Fachklassen FI524 und INF13 (statt 7a, 7b), Physik als IT-Systeme, Chemie als Anwendungsentwicklung.</summary>
    public static JsonObject BerufskollegPaket()
    {
        var text = Testserver.Beispielpaket().ToJsonString();
        foreach (var (alt, neu) in new[] { ("\"7a\"", "\"FI524\""), ("\"7b\"", "\"INF13\""), ("\"6a\"", "\"FI528\""), ("\"PH\"", "\"ITS\""), ("\"CH\"", "\"AE\""), ("\"Physik\"", "\"IT-Systeme\""), ("\"Chemie\"", "\"Anwendungsentwicklung\"") })
            text = text.Replace(alt, neu);
        var p = JsonNode.Parse(text)!.AsObject();
        foreach (var k in p["elemente"]!["klassen"]!.AsArray()) if (k!["kurz"]!.GetValue<string>() is "FI524" or "INF13" or "FI528") k["jahrgang"] = "";
        p["revision"] = 2;
        return p;
    }

    private static List<(string Lehrer, DateTime Zeit, string Betreff, string Text, bool Erste)> Meldungen(Testserver s, long seed)
    {
        var sim = s.Dienst<Schulsimulation>();
        var e = sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed };
        return sim.Krankmeldungsvorschau(s.Dienst<Paketdienst>().Aktuell!, e, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0)).Where(x => x.Erste).ToList();
    }

    private static readonly Regex Hinweis = new("Teams|Moodle|LOGINEO|Buch S\\.|Arbeitsblatt|Kopien|Projekt|Lernsituation");
    private static readonly Regex Digital = new("Teams|Moodle|LOGINEO");

    [Fact]
    public async Task Berufskolleg_ueberwiegend_Teams_Buch_selten_und_nie_im_Fachunterricht()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(BerufskollegPaket())).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        // Erstmeldungen zu Ausfällen mit betroffenen BK-Klassen (die Klassen stehen meist nicht im Text)
        var bk = new long[] { 4711, 11, 12 }.SelectMany(seed => sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed },
                new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0)))
            .Where(x => x.Schluessel.EndsWith("|start") && sim.BetroffeneStunden(st, x.Ausfall, x.Ausfall.Bis).Any(b => Regex.IsMatch(b.Klassen, @"FI524|INF13|FI528")))
            .Select(x => (x.Ausfall.Lehrer, x.Text)).ToList();
        Assert.True(bk.Count > 50, $"{bk.Count}");
        var mitHinweis = bk.Where(x => Hinweis.IsMatch(x.Text)).ToList();
        Assert.True(mitHinweis.Count(x => Digital.IsMatch(x.Text)) >= mitHinweis.Count * 0.7, $"{mitHinweis.Count(x => Digital.IsMatch(x.Text))} von {mitHinweis.Count}");
        Assert.True(bk.Count(x => !Hinweis.IsMatch(x.Text)) >= bk.Count * 0.2, "oft gar kein Hinweis");
        // Buchseiten höchstens selten
        Assert.True(bk.Count(x => x.Text.Contains("Buch S.")) <= Math.Max(2, bk.Count * 0.04));
        Assert.Contains(bk, x => x.Text.Contains("Projekt") || x.Text.Contains("Lernsituation"));
    }

    [Fact]
    public async Task Allgemeinbildende_Schule_darf_Buch_und_Arbeitsblatt_nennen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var m = new long[] { 4711, 11 }.SelectMany(seed => Meldungen(s, seed)).ToList();
        Assert.Contains(m, x => x.Text.Contains("Buch S.") || x.Text.Contains("Arbeitsblatt") || x.Text.Contains("Kopien"));
        Assert.Contains(m, x => x.Text.Contains("Teams"));
        Assert.DoesNotContain(m, x => x.Text.Contains("Moodle") || x.Text.Contains("Lernsituation"));
    }

    [Fact]
    public async Task Zeitangaben_passen_zum_Sendezeitpunkt()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        foreach (var x in Meldungen(s, 4711))
        {
            var tag = DateOnly.FromDateTime(x.Zeit);
            // „morgen“ nur, wenn der Sendetag nicht schon der Ausfalltag ist; „heute“ nur am Ausfalltag (beides relativ zum Sendezeitpunkt)
            foreach (Match d in Regex.Matches(x.Text, @"(Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag|Sonntag), (\d\d)\.(\d\d)\."))
            {
                var monat = int.Parse(d.Groups[3].Value);
                var datum = new DateOnly(monat >= 8 ? 2026 : 2027, monat, int.Parse(d.Groups[2].Value));
                Assert.Equal(d.Groups[1].Value, datum.ToString("dddd", de));
                Assert.True(datum >= tag.AddDays(-14), $"{x.Zeit}: {d.Value} liegt weit zurück");
            }
        }
    }

    [Fact]
    public async Task Krankheitsverlauf_je_Lehrkraft_konsistent()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(GrossesPaket.Erzeugen(3))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        int alle = 0, kurzDanach = 0, andererGrund = 0;
        foreach (var seed in new long[] { 4711, 11, 12 })
        {
            var e = sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed };
            var w = sim.Welt(st, e, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0));
            var index = w.Tagesliste.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
            var meldungen = sim.Krankmeldungsvorschau(st, e, new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0)).Where(x => x.Erste).ToList();
            foreach (var g in w.Ausfaelle.GroupBy(a => a.Lehrer))
            {
                var l = g.OrderBy(a => a.Von).ToList();
                alle += l.Count;
                for (var i = 1; i < l.Count; i++)
                {
                    var abstand = index[l[i].Von] - index[l[i - 1].Bis];
                    // eingetragene Abwesenheiten (aus der Vertretungsplanung) folgen keinem simulierten Verlauf
                    // nach den Ferien ist ein neuer Ausfall kein Rückfall (auch in Kalendertagen kurz danach)
                    var kalender = l[i].Von.DayNumber - l[i - 1].Bis.DayNumber;
                    if (abstand > 5 || kalender > (l[i - 1].Tage.Count >= 6 ? 21 : 8) || l[i].Eingetragen || l[i - 1].Eingetragen) continue;
                    kurzDanach++;
                    // kurz nach einem Ausfall: immer mit Bezug (Rückfall mit gleichem Grund, Kontrolltermin, selten ein anderer Grund)
                    Assert.NotEqual("", l[i].Bezug);
                    if (l[i].Bezug == "rueckfall") Assert.Equal(l[i - 1].Art.Id, l[i].Art.Id);
                    if (l[i].Art.Id != l[i - 1].Art.Id && l[i].Bezug == "erneut")
                    {
                        andererGrund++;
                        // erste Meldung dieses Ausfalls: die letzte vor bzw. am ersten Ausfalltag
                        var m = meldungen.Where(x => x.Lehrer == g.Key && DateOnly.FromDateTime(x.Zeit) <= l[i].Von && DateOnly.FromDateTime(x.Zeit) > l[i - 1].Von)
                            .OrderBy(x => x.Zeit).LastOrDefault();
                        // ohne Anrede beginnt der Text groß („Kaum wieder da …“)
                        if (m.Text is { } t) Assert.Matches("(?i)kaum wieder da|letzten Abwesenheit|gerade erst wieder da", t);
                    }
                }
            }
        }
        Assert.True(alle > 300, $"{alle}");
        Assert.True(kurzDanach > 0);
        // ein anderer Grund kurz nach einem Ausfall: höchstens wenige Prozent aller Ausfälle
        Assert.True(andererGrund <= alle * 0.05, $"{andererGrund} von {alle}");
    }
}
