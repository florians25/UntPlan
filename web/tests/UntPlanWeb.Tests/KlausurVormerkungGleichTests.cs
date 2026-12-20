using System.Text.Json.Nodes;
using UntPlan.Core.Vertretungsplanung;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Eine in UntPlanWeb eingetragene, noch nicht übernommene Prüfung sieht in jedem Plan genau so aus wie dieselbe Prüfung nach der Übernahme
/// in UntPlan (echter Export- und Importcode des Desktops): Raum-, Klassen- und Lehrerplan liefern dieselben Karten (Status, Art, Fach,
/// Klassen, Lehrkräfte, Räume samt Änderungen, Symbole, Name und Beschreibung der Prüfung) – auch im Raumplan des Prüfungsraums, in dem
/// die Stunde der Klasse sonst nicht steht, und im Raumplan des bisherigen Raums, aus dem die Stunde verschwindet.
/// </summary>
public class KlausurVormerkungGleichTests
{
    [Theory]
    [InlineData("anderer Raum")]
    [InlineData("gleicher Raum")]
    [InlineData("zwei Stunden")]
    [InlineData("zwei Räume")]
    [InlineData("ohne Unterricht")]
    [InlineData("fremde Aufsicht")]
    public async Task Vorgemerkte_Pruefung_gleicht_der_uebernommenen(string fall)
    {
        var uebernommen = await KartenAsync(fall, false);
        var vorgemerkt = await KartenAsync(fall, true);
        Assert.Equal(uebernommen.Keys.Order(), vorgemerkt.Keys.Order());
        foreach (var plan in uebernommen.Keys)
            Assert.True(uebernommen[plan] == vorgemerkt[plan], $"{fall} – {plan}\nübernommen: {uebernommen[plan]}\nvorgemerkt: {vorgemerkt[plan]}");
        // der Fall aus dem Raumplan: Prüfung in einem anderen Raum als die Stunde – dort wie jede Prüfung mit Klasse, Lehrkraft und Fach
        if (fall == "anderer Raum")
        {
            var k = JsonNode.Parse(vorgemerkt["raum C007"])!.AsArray().Single()!;
            Assert.Equal("klausur", k["status"]!.GetValue<string>());
            Assert.Equal("MIK", k["fach"]!.GetValue<string>());
            Assert.Equal("Klausur MIK", k["pruefung"]!.GetValue<string>());
            Assert.Equal("[]", vorgemerkt["raum B063"]);
        }
    }

    /// <summary>Karten der 3. Stunde je Plan (als JSON; ohne die Nummer der Vertretung, die nur eine übernommene Prüfung hat).</summary>
    private static async Task<Dictionary<string, string>> KartenAsync(string fall, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new KlausurDesktopWebTests.Schule();
        if (fall != "ohne Unterricht") x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        if (fall == "zwei Stunden") x.Unterricht("mik4", 4, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        x.Unterricht("de", 3, new[] { (x.ZZ, x.De, x.Et) }, x.R2);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var raeume = fall switch { "gleicher Raum" => new[] { x.B063 }, "zwei Räume" => new[] { x.C007, x.R1 }, _ => new[] { x.C007 } };
        var aufsicht = fall == "fremde Aufsicht" ? x.ZZ : x.CK;
        var bis = fall == "zwei Stunden" ? 4 : 3;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, bis, new[] { "ING12" },
                raeume.Select(r => r.Kurzname), new[] { aufsicht.Kurzname }, "Klausur MIK", "Mikrocontroller");
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, bis, aufsicht, new[] { x.Ing }, raeume));
            await x.UebertragenAsync(s);
        }
        var c = await s.AlsAsync("admin");
        var plaene = new List<(string Typ, string Kurz)> { ("raum", "B063"), ("klasse", "ING12"), ("lehrer", "CK") };
        plaene.AddRange(raeume.Where(r => r != x.B063).Select(r => ("raum", r.Kurzname)));
        if (aufsicht != x.CK) plaene.Add(("lehrer", aufsicht.Kurzname));
        var ergebnis = new Dictionary<string, string>();
        foreach (var (typ, kurz) in plaene)
        {
            var p = await Testserver.HolenAsync(c, $"/api/app/plan?typ={typ}&element={kurz}&datum={x.Tag:yyyy-MM-dd}");
            var karten = p["karten"]!.AsArray().Where(k => k!["datum"]!.GetValue<string>() == $"{x.Tag:yyyy-MM-dd}" && k["von"]!.GetValue<int>() <= 3 && k["bis"]!.GetValue<int>() >= 3)
                // fremde Aufsicht: ihr eigener Unterricht wird erst in UntPlan zur offenen Vertretung – verglichen wird die Prüfung
                .Where(k => fall != "fremde Aufsicht" || typ != "lehrer" || kurz == "CK" || k!["status"]!.GetValue<string>() == "klausur")
                // fremde Aufsicht: erst die übernommene Prüfung gehört im Lehrerplan zum ersetzten Unterricht (Klassenbuch der Aufsicht)
                .Select(k => { var o = k!.DeepClone().AsObject(); o.Remove("vertretung"); if (fall == "fremde Aufsicht" && typ == "lehrer" && kurz != "CK") o.Remove("unterricht"); return (JsonNode)o; }).ToArray();
            ergebnis[$"{typ} {kurz}"] = new JsonArray(karten).ToJsonString();
        }
        return ergebnis;
    }
}
