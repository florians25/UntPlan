using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlanWeb.Dienste;
using static UntPlanWeb.Tests.KlausurDesktopWebTests;

namespace UntPlanWeb.Tests;

/// <summary>
/// Prüfung der Lehrkraft in ihrer eigenen Stunde, die im Plan schon als Entfall steht: genau eine Prüfungskarte (Fach und bisheriger Raum der
/// Stunde), kein Entfall daneben (fehlt die ganze Klasse, ein einziger Entfall) – vorgemerkt (noch nicht übernommen) wie übernommen, im Lehrer- und im Klassenplan.
/// </summary>
public class KlausurEntfallTests
{
    [Theory]
    [InlineData("entfallen", true)]
    [InlineData("entfallen", false)]
    [InlineData("Klasse abwesend", true)]
    [InlineData("Klasse abwesend", false)]
    [InlineData("Raum geändert", true)]
    [InlineData("Dauer geändert", true)]
    public async Task Eine_Pruefungskarte_statt_Pruefung_und_Entfall(string fall, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        var u = x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        x.D.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = x.TagIndex, Stunde = 4, Raeume = new List<int?> { x.B063.Id } });
        if (fall == "entfallen")
            foreach (var h in new[] { 3, 4 })
                x.D.Vertretungen.Add(new Vertretung { Id = x.D.NeueId(), Datum = x.Tag, Stunde = h, Art = VertretungsArt.Entfall, Quelle = VertretungsQuelle.Manuell,
                    UnterrichtId = u.Id, ZeilenIndex = 0, LehrerId = x.CK.Id, FachId = x.Mik.Id, KlassenIds = { x.Ing.Id }, RaumId = x.B063.Id });
        if (fall == "Klasse abwesend")
            x.D.Abwesenheiten.Add(new Abwesenheit { Id = x.D.NeueId(), Art = AbwesenheitsArt.Klasse, ElementId = x.Ing.Id, Von = x.Tag, Bis = x.Tag });
        Vertretungen.Aktualisieren(x.D, x.Tag);
        if (fall is "Raum geändert" or "Dauer geändert") x.Uebernehmen(x.Pruefung("p0", 3, fall == "Raum geändert" ? 4 : 3, x.CK, new[] { x.Ing }, new[] { x.B063 }));
        Func<string, string, List<Karte>> karten;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Holen(bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK").Id)!;
            var r = s.Dienst<Rueckmeldungsdienst>();
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            if (fall is "Raum geändert" or "Dauer geändert")
                r.KlausurVerlegen(stand, b, x.Tag, 3, fall == "Raum geändert" ? 4 : 3, new[] { "ING12" }, "Klausur MIK", x.Tag, 3, 4, new[] { "ING12" }, new[] { "C007" }, new[] { "CK" }, "Klausur MIK", "");
            else r.Klausur(stand, b, x.Tag, 3, 4, new[] { "ING12" }, new[] { "C007" }, new[] { "CK" }, "Klausur MIK", "");
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, r.Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 4, x.CK, new[] { x.Ing }, new[] { x.C007 }));
            karten = await x.UebertragenAsync(s);
        }
        var plaene = new[] { (Elementtyp.Lehrer, "CK"), (Elementtyp.Klasse, "ING12"), (Elementtyp.Raum, "C007") };
        var alle = string.Join("\n", plaene.Append((Elementtyp.Raum, "B063")).Select(p => $"{p.Item2}: {Text(karten(p.Item1, p.Item2))}"));
        foreach (var (typ, kurz) in plaene)
        {
            var liste = karten(typ, kurz);
            Assert.True(liste.Count == 1 && liste[0].Status == (fall == "Klasse abwesend" ? "entfall" : "klausur") && liste[0].Von == 3 && liste[0].Bis == 4 && liste[0].Fach == "MIK", alle);
            if (typ != Elementtyp.Raum) Assert.True(W(Assert.Single(liste[0].Raeume)) == "B063>C007", alle);
        }
        if (fall == "entfallen")
        {
            // Klassenbuch der Prüfungsstunde: die Aufsicht kann Details öffnen und eintragen
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.NachLogin("ck") ?? bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            var kb = s.Dienst<Klassenbuchdienst>();
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            Assert.NotNull(kb.StundeKarte(b, stand, x.Tag, 3, u.Id));
            Assert.True(System.Text.Json.JsonSerializer.SerializeToElement(kb.Anwesenheit(b, stand, x.Tag, 3, u.Id)).GetProperty("darf").GetBoolean());
            var fremd = bd.Anlegen("zz", "test-passwort-1", Rollen.Lehrer, "ZZ", "ZZ");
            Assert.False(kb.DarfSchreiben(fremd, stand, x.Tag, 3, u.Id));
        }
        // Raumplan des bisherigen Raums: die Prüfung findet woanders statt
        Assert.True(karten(Elementtyp.Raum, "B063").All(k => k.Status != "klausur"), alle);
    }
}
