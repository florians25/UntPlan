using System.Text.RegularExpressions;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen aus Grund-spezifischen Vorlagen: Über viele Seeds (alle Gründe, Töne, Dauern und Zeitpunkte) keine unpassenden Kombinationen
/// (krankes Kind mit eigener Genesung bzw. Krankschreibung, Termin mit Krankschreibung, Operation bzw. Reha mit „morgen wieder da“), Klassen nur
/// selten und dann betroffen, meist kurze Meldungen.
/// </summary>
public class KrankmeldungKohaerenzTests
{
    [Fact]
    public async Task Grund_Ton_Dauer_Zeitpunkt_ohne_unpassende_Kombinationen()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(KrankmeldungTexteTests.BerufskollegPaket())).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var sim = s.Dienst<Schulsimulation>();
        var klassen = st.Paket.Elemente.Klassen.Select(k => k.Kurz).ToList();
        var alle = new long[] { 4711, 11, 12, 13, 14, 15 }.SelectMany(seed => sim.KrankmeldungenJeAusfall(st, sim.Laden() with { Start = "2026-09-01 07:00", Seed = seed },
            new DateTime(2026, 9, 1, 7, 0, 0), new DateTime(2027, 6, 30, 23, 0, 0))).ToList();
        // alle Gründe und Töne kommen vor
        Assert.True(alle.Select(x => x.Ausfall.Art.Id).Distinct().Count() >= 14, string.Join(",", alle.Select(x => x.Ausfall.Art.Id).Distinct()));
        foreach (var x in alle)
        {
            var t = x.Text;
            var art = x.Ausfall.Art.Id;
            string Info() => $"{art} {x.Schluessel}: {t.Replace("\n", " | ")}";
            // krankes Kind bzw. Pflegefall: keine eigene Krankheit, Genesung oder Krankschreibung
            if (art is "kind" or "kita" or "pflege")
                Assert.False(Regex.IsMatch(t, @"wieder fit|krankgeschrieben|Arbeitsunfähigkeit|dienstunfähig|ich bin wieder gesund|mir geht es besser|ich melde mich .* krank|Folgebescheinigung"), Info());
            // Termin: keine Krankschreibung und keine Genesung
            if (x.Ausfall.Art.Modus == "termin")
                Assert.False(Regex.IsMatch(t, @"krankgeschrieben|Arbeitsunfähigkeit|wieder fit|gute Besserung|wieder gesund"), Info());
            // Operation bzw. Reha: kein „bei einem Tag“ bzw. „morgen wieder da“ in der Erstmeldung
            if (art is "op" or "reha" && x.Schluessel.EndsWith("|start"))
                Assert.False(Regex.IsMatch(t, @"bei einem Tag bleibt|morgen wieder|übermorgen|wieder fit"), Info());
            // nie „für am Montag“, nie zwei Sätze mit „krank“ hintereinander ohne Inhalt
            Assert.DoesNotContain("für am ", t);
            Assert.False(Regex.Matches(t, "krankgeschrieben").Count > 1, Info());
        }
        var erste = alle.Where(x => x.Schluessel.EndsWith("|start")).ToList();
        Assert.True(erste.Count > 300);
        // Klassen nur selten genannt (Zweck: Aufgaben für eine Klasse, Prüfungsaufsicht, früher in den Betrieb), und dann betroffen
        var mitKlasse = erste.Where(x => klassen.Any(k => Regex.IsMatch(x.Text, $@"(?<![\w]){Regex.Escape(k)}(?![\w])"))).ToList();
        Assert.True(mitKlasse.Count <= erste.Count * 0.12, $"{mitKlasse.Count} von {erste.Count}");
        foreach (var x in mitKlasse)
        {
            var betroffen = sim.BetroffeneStunden(st, x.Ausfall, x.Ausfall.Bis).SelectMany(b => b.Klassen.Split('/')).ToHashSet();
            Assert.All(klassen.Where(k => Regex.IsMatch(x.Text, $@"(?<![\w]){Regex.Escape(k)}(?![\w])")), k => Assert.Contains(k, betroffen));
        }
        Assert.DoesNotContain(erste, x => x.Text.Contains("Betroffen sind die Klassen") || x.Text.Contains("Betroffen:"));
        // meist kurz: der Inhalt zwischen Anrede und Gruß hat bei den meisten Meldungen höchstens drei Sätze
        static int Saetze(string text)
        {
            // Inhalt: Absätze ohne Anrede (endet mit Komma), Gruß mit Namen (mehrzeilig) und Gerätesignatur
            var inhalt = string.Join(" ", text.Split("\n\n").Where(p => !p.EndsWith(',') && !p.Contains('\n') && !p.StartsWith("Von meinem")));
            // Datumsangaben und Ordnungszahlen sind kein Satzende („Freitag, 09.10. bin ich“, „3. Stunde“)
            inhalt = Regex.Replace(inhalt, @"\d\d\.\d\d\.(?=\s+[a-zäöü(])", "D");
            inhalt = Regex.Replace(inhalt, @"\d\d\.\d\d\.", "D.");
            inhalt = Regex.Replace(inhalt, @"\b(\d+|S|Nr)\.(?=\s)", "$1");
            return Regex.Matches(inhalt, @"[.!?](\s|$)").Count;
        }
        var kurz = erste.Count(x => Saetze(x.Text) <= 3);
        Assert.True(kurz >= erste.Count * 0.6, $"{kurz} von {erste.Count} kurz");
    }
}
