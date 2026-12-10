using System.Text.Json.Nodes;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Krankmeldungen der Schulsimulation nennen nur Stunden, für die eine Vertretung gebraucht wird: Ist die Klasse einer Stunde unterwegs
/// (Veranstaltung bzw. Klassenabsenz aus UntPlan), gehört die Stunde nicht in die Betroffen-Liste. Die übrigen Stunden bleiben.
/// </summary>
public class KrankmeldungKlasseUnterwegsTests
{
    private static readonly DateOnly Montag = new(2026, 10, 12);

    [Fact]
    public async Task Stunde_einer_Klasse_in_Veranstaltung_ist_nicht_betroffen()
    {
        var s = await Testserver.StartenAsync();
        await using var _s = s;
        var sim = s.Dienst<Schulsimulation>();
        var plan = s.Dienst<Plandienst>();
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var a = new Schulsimulation.Ausfall("HOF", Schulsimulation.Ausfallarten.First(x => !x.Teil), new List<DateOnly> { Montag }, 1, 99);
        var vorher = sim.BetroffeneStunden(st, a, Montag);
        Assert.True(vorher.Count >= 2, "HOF braucht am Montag mindestens zwei betroffene Stunden");
        var ziel = vorher.First(b => !b.Klassen.Contains('/'));
        var klasse = ziel.Klassen;

        var p = Testserver.Beispielpaket();
        p["revision"] = 2;
        p["termine"]!.AsArray().Add(new JsonObject
        {
            ["art"] = "veranstaltung", ["titel"] = "Museumsbesuch", ["von"] = "2026-10-12", ["bis"] = "2026-10-12", ["stundeVon"] = ziel.Von, ["stundeBis"] = ziel.Bis,
            ["klassen"] = new JsonArray(klasse), ["lehrer"] = new JsonArray(), ["raeume"] = new JsonArray(),
        });
        Assert.True((await s.PaketSendenAsync(p)).IsSuccessStatusCode);
        st = s.Dienst<Paketdienst>().Aktuell!;

        // im Plan der Lehrkraft entfällt die Stunde (keine offene Vertretung)
        Assert.DoesNotContain(plan.Karten(st, Montag, Elementtyp.Lehrer, "HOF"), k => k.Von <= ziel.Von && k.Bis >= ziel.Von && k.Status == "offen"
            && k.Klassen.Any(w => w.K == klasse));
        // die Krankmeldung nennt sie nicht mehr, die übrigen Stunden bleiben
        var nachher = sim.BetroffeneStunden(st, a, Montag);
        Assert.DoesNotContain(nachher, b => b.Von == ziel.Von && b.Klassen == klasse);
        Assert.Equal(vorher.Count - 1, nachher.Count);
        Assert.All(nachher, b => Assert.Contains(b, vorher));
    }
}
