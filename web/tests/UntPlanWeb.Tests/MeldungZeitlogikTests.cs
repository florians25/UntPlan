using System.Globalization;
using System.Text.RegularExpressions;
using UntPlanWeb.Dienste;
using Xunit;
using Xunit.Abstractions;

namespace UntPlanWeb.Tests;

/// <summary>
/// Zeitlogik aller Meldungen eines Schuljahres (drei Startwerte): „heute“, „morgen“, „übermorgen“ und Wochentage beziehen sich auf den
/// Sendezeitpunkt, Datumsangaben haben den passenden Wochentag, mehrtägige Ausfälle nennen einen Zeitraum statt „morgen“ mit späterer Rückkehr,
/// die genannte Rückkehr ist ein Unterrichtstag der Lehrkraft (bei der Gesundmeldung der erste nach dem Ausfall).
/// </summary>
public class MeldungZeitlogikTests(ITestOutputHelper aus)
{
    private static readonly string[] Wochentage = { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };
    private static readonly Regex DatumMitTag = new(@"(Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag|Sonntag), (\d\d)\.(\d\d)\.", RegexOptions.Compiled);
    // „morgen“ als Zeitwort (nicht „heute Morgen“, „am Morgen“, „Guten Morgen“)
    private static readonly Regex Morgen = new(@"(?<!heute |Heute |am |Am |Guten |guten |über)\b[Mm]orgen\b", RegexOptions.Compiled);
    private static readonly Regex Rueckkehr = new(@"\b[Aa][bm] (?:(?:Montag|Dienstag|Mittwoch|Donnerstag|Freitag), )?(\d\d)\.(\d\d)\.(?: bin ich)?(?: voraussichtlich)? wieder", RegexOptions.Compiled);

    private static DateOnly Datum(int tag, int monat, DateTime bezug)
    {
        var d = new DateOnly(bezug.Year, monat, tag);
        if (d.DayNumber - DateOnly.FromDateTime(bezug).DayNumber > 200) d = d.AddYears(-1);
        if (DateOnly.FromDateTime(bezug).DayNumber - d.DayNumber > 200) d = d.AddYears(1);
        return d;
    }

    private static string Wt(DateOnly d) => Wochentage[((int)d.DayOfWeek + 6) % 7];

    [Fact]
    public async Task Zeitwoerter_passen_zu_Sendezeit_und_Ausfalltagen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var fehler = new List<string>();
        var alle = new List<string>();
        int anzahl = 0, freitags = 0;
        foreach (var seed in new long[] { 4711, 11, 12 })
        {
            var von = new DateTime(2026, 8, 20, 7, 0, 0);
            var bis = new DateTime(2027, 7, 10, 23, 0, 0);
            var e = sim.Laden() with { Seed = seed, Start = $"{von:yyyy-MM-dd HH:mm}" };
            var w = sim.Welt(st, e, von, bis);
            foreach (var (a, schluessel, zeit, betreff, text) in sim.KrankmeldungenJeAusfall(st, e, von, bis))
            {
                anzahl++;
                var art = schluessel.Split('|')[3];
                var sendetag = DateOnly.FromDateTime(zeit);
                var ganz = $"{betreff}: {text}";
                void F(string grund) => fehler.Add($"[{seed}] {grund} | {a.Lehrer} {a.Art.Id} {a.Von:ddd dd.MM.}-{a.Bis:ddd dd.MM.} gesendet {zeit:ddd dd.MM. HH:mm} | {ganz.Replace("\n", " / ")}");
                alle.Add($"{zeit:ddd dd.MM. HH:mm} {a.Lehrer} [{art}] Ausfall {a.Von:ddd dd.MM.}-{a.Bis:ddd dd.MM.}: {ganz.Replace("\n", " / ")}");
                if (zeit.DayOfWeek == DayOfWeek.Friday && art != "start") freitags++;
                // Datumsangaben mit passendem Wochentag
                foreach (Match m in DatumMitTag.Matches(ganz))
                {
                    var d = Datum(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), zeit);
                    if (Wt(d) != m.Groups[1].Value) F($"Wochentag {m.Value} passt nicht zu {d:dddd}");
                }
                var morgen = Morgen.IsMatch(ganz);
                if (art == "start")
                {
                    var teil = a.Art.Modus is "termin" or "spaeter" or "frueher";
                    var zeitraum = Regex.IsMatch(ganz, @"\b[Aa]b (morgen|heute|Montag|Dienstag|Mittwoch|Donnerstag|Freitag)\b|[Mm]orgen und übermorgen|[Hh]eute und morgen|vom \w+, \d\d\.\d\d\. bis");
                    var heuteUndMorgen = Regex.IsMatch(ganz, "[Hh]eute und morgen");
                    // „morgen“ nur für den Kalendertag nach dem Sendetag (bzw. „heute und morgen“)
                    if (morgen && a.Von != sendetag.AddDays(1) && !(heuteUndMorgen && a.Von == sendetag)) F("„morgen“ passt nicht zum Beginn");
                    if (!teil && a.Von == sendetag.AddDays(1) && !morgen) F("Beginn am Folgetag ohne „morgen“");
                    if (Regex.IsMatch(ganz, @"\b(bin heute|[Hh]eute krank|[Hh]eute nicht|heute erst|[Aa]b heute|[Hh]eute und morgen|heute leider)\b") && a.Von != sendetag) F("„heute“ passt nicht zum Beginn");
                    // genannte spätere Tage (Ende, Rückkehr) ohne Zeitraum in der Einleitung: unerklärte Lücke
                    var spaeter = DatumMitTag.Matches(ganz).Select(m => Datum(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), zeit)).Where(d => d > a.Von).ToList();
                    var rueck = Rueckkehr.Matches(ganz).Select(m => Datum(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), zeit)).ToList();
                    var eintaegig = spaeter.All(d => rueck.Contains(d) && d == w.NaechsterEinsatz(a.Lehrer, a.Von));
                    if (!teil && !(a.Art.Id is "op" or "reha") && !eintaegig && !zeitraum) F("mehrtägig ohne Zeitraum in der Einleitung");
                    if (!teil && zeitraum && spaeter.Count == 0 && !ganz.Contains("übermorgen") && !heuteUndMorgen && a.Tage.Count == 1) F("Zeitraum bei einem Tag");
                }
                if (art == "gesund")
                {
                    var naechster = w.NaechsterEinsatz(a.Lehrer, a.Bis);
                    if (morgen && naechster != sendetag.AddDays(1)) F($"Gesundmeldung: „morgen“ passt nicht zur Rückkehr {naechster:ddd dd.MM.}");
                    foreach (var r in Rueckkehr.Matches(ganz).Select(m => Datum(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), zeit)))
                        if (r != naechster) F($"Gesundmeldung: Rückkehr {r:dd.MM.} statt {naechster:dd.MM.}");
                    if (sendetag > naechster) F("Gesundmeldung nach der Rückkehr");
                }
                // jede genannte Rückkehr ist ein Unterrichtstag der Lehrkraft nach dem Sendetag
                foreach (var r in Rueckkehr.Matches(ganz).Select(m => Datum(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), zeit)))
                    if (r <= sendetag || w.NaechsterEinsatz(a.Lehrer, r.AddDays(-1)) != r) F($"Rückkehr {r:ddd dd.MM.} ist kein Unterrichtstag nach dem Sendetag");
            }
            // Anfragen: Wochentage und „morgen“
            var ea = e with { Start = $"{von:yyyy-MM-dd HH:mm}" };
            foreach (var (an, betreff, text) in sim.Anliegenvorschau(st, ea, von, bis))
            {
                var ganz = $"{betreff}: {text}";
                foreach (Match m in DatumMitTag.Matches(ganz))
                {
                    var d = Datum(int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), an.Zeit);
                    if (Wt(d) != m.Groups[1].Value) fehler.Add($"[{seed}] Anfrage: Wochentag {m.Value} | {ganz}");
                }
                if (Morgen.IsMatch(ganz) && an.Tage[0] != DateOnly.FromDateTime(an.Zeit).AddDays(1)) fehler.Add($"[{seed}] Anfrage: „morgen“ falsch | {an.Zeit:ddd dd.MM.} {ganz}");
            }
        }
        var z = new Random(3);
        foreach (var x in alle.OrderBy(_ => z.Next()).Take(50)) aus.WriteLine(x);
        foreach (var f in fehler.Take(40)) aus.WriteLine("FEHLER " + f);
        aus.WriteLine($"{anzahl} Meldungen, {fehler.Count} Fehler, Folgemeldungen freitags {freitags}");
        Assert.True(anzahl > 300, $"{anzahl}");
        Assert.Empty(fehler);
    }
}
