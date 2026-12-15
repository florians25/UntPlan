using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Prüfung eingetragen (am Desktop übernommen bzw. nur in UntPlanWeb vorgemerkt), danach wird für die Aufsicht nachträglich eine Veranstaltung
/// eingetragen (die Lehrkraft nimmt teil): Die Prüfung findet statt, die Aufsicht ist offen bzw. vertreten – wie bei einer kranken Aufsicht.
/// Klassen-, Lehrer- und Raumplan zeigen genau eine Prüfungskarte mit der Aufsicht durchgestrichen im grünen Label, keine zusätzliche Karte
/// „Lehrkraft abwesend“ für dieselbe Stunde; im Plan der Lehrkraft steht daneben die Veranstaltung (echter Export- und Importcode des Desktops).
/// </summary>
public class KlausurVeranstaltungTests
{
    private static List<Karte> Stunde3(Func<string, string, List<Karte>> karten, string typ, string kurz) => karten(typ, kurz).Where(k => k.Von <= 3 && k.Bis >= 3).ToList();

    private static void Veranstaltung(KlausurDesktopWebTests.Schule x, bool krank)
    {
        if (krank) x.D.Abwesenheiten.Add(new Abwesenheit { Id = x.D.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = x.CK.Id, Von = x.Tag, Bis = x.Tag });
        else x.D.Veranstaltungen.Add(new Veranstaltung { Id = x.D.NeueId(), Text = "Projekttag", Von = x.Tag, Bis = x.Tag, StundeVon = 1, StundeBis = 6, LehrerIds = { x.CK.Id }, RaumIds = { x.C007.Id } });
        Vertretungen.Aktualisieren(x.D, x.Tag);
    }

    /// <param name="fall">übernommen: Prüfung am Desktop übernommen, dann Veranstaltung; übernommen danach: Veranstaltung eingetragen, dann die
    /// Prüfung übernommen; vorgemerkt: Prüfung nur in UntPlanWeb vorgemerkt, dann Veranstaltung am Desktop.</param>
    /// <param name="vertretung">Vertretung für die Aufsicht (bzw. die Stunde der Aufsicht) am Desktop eingetragen.</param>
    /// <param name="krank">Gegenprobe: Aufsicht krank statt auf der Veranstaltung.</param>
    [Theory]
    [InlineData("übernommen", false, false)]
    [InlineData("übernommen", true, false)]
    [InlineData("übernommen danach", false, false)]
    [InlineData("vorgemerkt", false, false)]
    [InlineData("vorgemerkt", true, false)]
    [InlineData("vorgemerkt", false, true)]
    public async Task Nachtraegliche_Veranstaltung_der_Aufsicht_eine_Pruefungskarte_mit_offener_Aufsicht(string fall, bool vertretung, bool krank)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new KlausurDesktopWebTests.Schule();
        var xy = new Lehrer { Id = x.D.NeueId(), Kurzname = "XY", Wochensoll = 25 };
        x.D.Lehrer.Add(xy);
        x.Unterricht("d", 3, new[] { (x.CK, x.De, x.Ing) }, x.B063);
        x.Unterricht("z", 3, new[] { (x.ZZ, x.Mik, x.Et) }, x.R2);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        if (fall == "vorgemerkt")
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { "ING12" }, new[] { "B063" }, new[] { "CK" }, "Klausur D", "");
            Veranstaltung(x, krank);
        }
        else if (fall == "übernommen")
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, new[] { x.B063 }));
            Veranstaltung(x, krank);
        }
        else
        {
            Veranstaltung(x, krank);
            x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, new[] { x.B063 }));
        }
        // Desktop: keine eigene Entfall- bzw. Vertretungszeile neben der Prüfung; die Aufsicht der Prüfung ist offen
        var zeilen = x.D.Vertretungen.Where(v => v.Datum == x.Tag && v.Stunde == 3 && v.UnterrichtId == x.U["d"].Id).ToList();
        if (fall == "vorgemerkt") Assert.Single(zeilen);
        else
        {
            var z = Assert.Single(zeilen);
            Assert.Equal(VertretungsArt.Klausur, z.Art);
            Assert.Null(z.VertreterId);
            Assert.Equal(x.CK.Id, z.LehrerId);
        }
        if (vertretung)
        {
            var z = zeilen.Single();
            z.VertreterId = xy.Id;
            z.Bearbeitet = true;
            Vertretungen.Aktualisieren(x.D, x.Tag);
        }
        await x.UebertragenAsync(s);
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        Func<string, string, List<Karte>> karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        void EinePruefung(string typ, string kurz)
        {
            var liste = Stunde3(karten, typ, kurz).Where(k => k.Status != "veranstaltung").ToList();
            var k = Assert.Single(liste);
            Assert.True(k.Status == "klausur" && k.Fach == "D", $"{kurz}: {KlausurDesktopWebTests.Text(liste)}");
            Assert.False(k.LehrerAbwesend);
            // CK durchgestrichen im grünen Label (offen) bzw. die Vertretung XY statt CK
            Assert.True(k.Lehrer.Count == 1 && k.Lehrer[0] is { Alt: "CK", Neu: true } w && w.K == (vertretung ? "XY" : ""), $"{kurz}: {KlausurDesktopWebTests.Text(liste)}");
            Assert.Contains("pruefung", k.Marker);
            Assert.Contains("aenderung", k.Marker);
        }
        EinePruefung(Elementtyp.Klasse, "ING12");
        EinePruefung(Elementtyp.Lehrer, "CK");
        EinePruefung(Elementtyp.Raum, "B063");
        if (vertretung) EinePruefung(Elementtyp.Lehrer, "XY");
        // im Plan der Lehrkraft daneben die Veranstaltung (nicht bei Krankheit)
        Assert.Equal(krank ? 0 : 1, Stunde3(karten, Elementtyp.Lehrer, "CK").Count(k => k.Status == "veranstaltung"));
        // der übrige Unterricht der Stunde bleibt unberührt
        Assert.Equal("regulaer", Assert.Single(Stunde3(karten, Elementtyp.Klasse, "ET12")).Status);
    }

    /// <summary>
    /// Aufsicht ohne eigenen Unterricht in der Klasse (der Unterricht von ZZ entfällt wegen der Prüfung), danach Veranstaltung der Aufsicht:
    /// eine Prüfungskarte mit offener Aufsicht in Klassen-, Raum- und Lehrerplan der Aufsicht – die Aufsicht fehlt nicht einfach.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Aufsicht_ohne_eigenen_Unterricht_auf_Veranstaltung_bleibt_durchgestrichen(bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new KlausurDesktopWebTests.Schule();
        var xy = new Lehrer { Id = x.D.NeueId(), Kurzname = "XY", Wochensoll = 25 };
        x.D.Lehrer.Add(xy);
        x.Unterricht("z", 3, new[] { (x.ZZ, x.Mik, x.Et) }, x.R2);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("xy", "test-passwort-1", Rollen.Lehrer, "XY", "XY");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { "ET12" }, new[] { "B124" }, new[] { "XY" }, "Klausur MIK", "");
        }
        else x.Uebernehmen(x.Pruefung("p1", 3, 3, xy, new[] { x.Et }, new[] { x.B124 }));
        x.D.Veranstaltungen.Add(new Veranstaltung { Id = x.D.NeueId(), Text = "Projekttag", Von = x.Tag, Bis = x.Tag, StundeVon = 1, StundeBis = 6, LehrerIds = { xy.Id }, RaumIds = { x.C007.Id } });
        Vertretungen.Aktualisieren(x.D, x.Tag);
        await x.UebertragenAsync(s);
        var stand = s.Dienst<Paketdienst>().Aktuell!;
        Func<string, string, List<Karte>> karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "ET12"), (Elementtyp.Raum, "B124"), (Elementtyp.Lehrer, "XY") })
        {
            var liste = Stunde3(karten, typ, kurz).Where(k => k.Status != "veranstaltung").ToList();
            var k = Assert.Single(liste);
            Assert.True(k.Status == "klausur" && k.Lehrer.Count == 1 && k.Lehrer[0] is { K: "", Alt: "XY", Neu: true }, $"{kurz}: {KlausurDesktopWebTests.Text(liste)}");
        }
        Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "XY"), k => k.Status == "veranstaltung");
    }
}
