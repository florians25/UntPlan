using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Prüfungen aus UntPlanWeb, in UntPlan übernommen und erneut übertragen (echter Export- und Importcode des Desktops): Lehrer-, Klassen-
/// und Raumplan zeigen dieselbe Prüfung – auch in Kopplungen, nach einer Raumänderung am Desktop und bei gesperrtem Klausurraum.
/// </summary>
public class KlausurDesktopWebTests
{
    internal sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Test", "BK");
        public readonly Lehrer CK, ZZ;
        public readonly Klasse Ing, Et;
        public readonly Fach Mik, De;
        public readonly Raum B063, C007, B124, R1, R2;
        public readonly DateOnly Tag = new(2026, 10, 15);
        public readonly Dictionary<string, Unterricht> U = new();

        public Schule()
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            CK = new Lehrer { Id = D.NeueId(), Kurzname = "CK", Wochensoll = 25 };
            ZZ = new Lehrer { Id = D.NeueId(), Kurzname = "ZZ", Wochensoll = 25 };
            Ing = new Klasse { Id = D.NeueId(), Kurzname = "ING12" };
            Et = new Klasse { Id = D.NeueId(), Kurzname = "ET12" };
            Mik = new Fach { Id = D.NeueId(), Kurzname = "MIK" };
            De = D.Faecher.First(f => f.Kurzname == "D");
            D.Faecher.Add(Mik);
            B063 = new Raum { Id = D.NeueId(), Kurzname = "B063" };
            C007 = new Raum { Id = D.NeueId(), Kurzname = "C007" };
            B124 = new Raum { Id = D.NeueId(), Kurzname = "B124" };
            R1 = new Raum { Id = D.NeueId(), Kurzname = "R1" };
            R2 = new Raum { Id = D.NeueId(), Kurzname = "R2" };
            D.Lehrer.AddRange(new[] { CK, ZZ }); D.Klassen.AddRange(new[] { Ing, Et }); D.Raeume.AddRange(new[] { B063, C007, B124, R1, R2 });
            Assert.True(Kalender.IstUnterrichtstag(D, Tag));
        }

        public int TagIndex => Kalender.TagIndex(D, Tag);

        public Unterricht Unterricht(string name, int stunde, IEnumerable<(Lehrer L, Fach F, Klasse K)> zeilen, params Raum?[] raeume)
        {
            var u = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            foreach (var (l, f, k) in zeilen) u.Zeilen.Add(new Kopplungszeile { LehrerId = l.Id, FachId = f.Id, KlassenIds = { k.Id } });
            D.Unterrichte.Add(u);
            D.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = TagIndex, Stunde = stunde, Raeume = raeume.Select(r => r?.Id).ToList() });
            U[name] = u;
            return u;
        }

        public WebRueckmeldung Pruefung(string id, int von, int bis, Lehrer aufsicht, IEnumerable<Klasse> klassen, IEnumerable<Raum> raeume, params Lehrer[] weitere) => new()
        {
            Id = id, Typ = WebRueckmeldungsTypen.Klausur, Lehrer = aufsicht.Kurzname, WeitereLehrer = weitere.Select(l => l.Kurzname).ToList(), Von = Tag.ToString("yyyy-MM-dd"),
            StundeVon = von, StundeBis = bis, Klassen = klassen.Select(k => k.Kurzname).ToList(), Raeume = raeume.Select(r => r.Kurzname).ToList(), Titel = "Klausur MIK",
            Text = "Mikrocontroller", Absender = "Lehrkraft CK", Erstellt = new DateTime(2026, 10, 14, 9, 0, 0),
        };

        public void Uebernehmen(params WebRueckmeldung[] m)
        {
            var (ok, nein) = StundenplanAenderungen.Uebernehmen(D, StundenplanAenderungen.Analysieren(D, m, Tag.AddDays(-1), Tag.AddDays(1), false), "test");
            Assert.Empty(nein);
        }

        public async Task<Func<string, string, List<Karte>>> UebertragenAsync(Testserver s, params string[] teile)
        {
            var p = new PortalEinstellungen { Adresse = s.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
            var paket = UntPlanWebExport.PaketErstellen(D, Tag.AddDays(-3), new WebExportOptionen { TageZurueck = 0, TageVoraus = 7, Teile = teile.ToHashSet() });
            Assert.True((await UntPlanWebExport.HochladenAsync(p, paket with { Revision = ++_revision })).Ok);
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            var plan = s.Dienst<Plandienst>();
            return (typ, kurz) => plan.Karten(stand, Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(Tag, stand));
        }

        private int _revision;
    }

    internal static string Text(IEnumerable<Karte> karten) => string.Join(" | ", karten.Select(k =>
        $"{k.Von}-{k.Bis} {k.Status} {k.Fach} K[{string.Join(",", k.Klassen.Select(W))}] L[{string.Join(",", k.Lehrer.Select(W))}] R[{string.Join(",", k.Raeume.Select(W))}]"));

    internal static string W(Wert w) => (w.Alt is { Length: > 0 } a ? a + ">" : "") + (w.Plus ? "+" : "") + w.K;

    private static List<Karte> Stunde3(Func<string, string, List<Karte>> karten, string typ, string kurz) => karten(typ, kurz).Where(k => k.Von <= 3 && k.Bis >= 3).ToList();

    /// <summary>
    /// Kopplung (ein Unterricht, je Klasse eine Zeile) mit einer Prüfung, deren Aufsicht ZZ die andere Zeile unterrichtet: Die Zeile von CK gehört
    /// nicht zur Prüfung – sie bleibt in Klassen- und Lehrerplan ein regulärer Block (bei Teamteaching in derselben Klasse neben der Prüfung),
    /// die Prüfungskarte nennt nur die Aufsicht ZZ.
    /// </summary>
    [Theory]
    [InlineData("ein Raum")]
    [InlineData("eigene Räume")]
    [InlineData("Teamteaching")]
    [InlineData("vorgemerkt")]
    public async Task Lehrkraft_der_gekoppelten_Zeile_behaelt_ihren_Block(string fall)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        if (fall == "Teamteaching") x.Unterricht("k", 3, new[] { (x.ZZ, x.Mik, x.Ing), (x.CK, x.Mik, x.Ing) }, x.B063);
        else if (fall == "eigene Räume") x.Unterricht("k", 3, new[] { (x.ZZ, x.Mik, x.Et), (x.CK, x.Mik, x.Ing) }, x.C007, x.B063);
        else x.Unterricht("k", 3, new[] { (x.ZZ, x.Mik, x.Et), (x.CK, x.Mik, x.Ing) }, x.B063);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var klasse = fall == "Teamteaching" ? "ING12" : "ET12";
        Func<string, string, List<Karte>> karten;
        if (fall == "vorgemerkt")
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("zz", "test-passwort-1", Rollen.Lehrer, "ZZ", "ZZ");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { klasse }, new[] { "B063" }, new[] { "ZZ" }, "Klausur MIK", "");
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 3, x.ZZ, new[] { fall == "Teamteaching" ? x.Ing : x.Et }, new[] { x.B063 }));
            karten = await x.UebertragenAsync(s);
        }
        static bool Nur(Karte k, string l) => k.Lehrer.Where(w => w.K.Length > 0).Select(w => w.K).SequenceEqual(new[] { l });
        var ing = Stunde3(karten, Elementtyp.Klasse, "ING12");
        Assert.Single(ing, k => k.Status == "regulaer" && Nur(k, "CK"));
        Assert.Equal(fall == "Teamteaching" ? 1 : 0, ing.Count(k => k.Status == "klausur" && Nur(k, "ZZ")));
        Assert.True(ing.Count == (fall == "Teamteaching" ? 2 : 1), Text(ing));
        var ck = Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "CK"));
        Assert.True(ck.Status == "regulaer" && Nur(ck, "CK"), Text(new[] { ck }));
        var zz = Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "ZZ"));
        Assert.True(zz.Status == "klausur" && Nur(zz, "ZZ"), Text(new[] { zz }));
        if (fall != "Teamteaching")
        {
            var et = Assert.Single(Stunde3(karten, Elementtyp.Klasse, "ET12"));
            Assert.True(et.Status == "klausur" && Nur(et, "ZZ"), Text(new[] { et }));
        }
    }

    /// <summary>
    /// Raumänderung am Desktop an einer Prüfung mit zwei Aufsichten (an einer der beiden Prüfungszeilen): Der neue Raum ersetzt den Raum aus
    /// UntPlanWeb überall – kein zweiter Raum, im Kopf der Stundendetails „B063 → B124“ (bisheriger Raum als Alt), der alte Raum ist frei.
    /// </summary>
    [Fact]
    public async Task Raumaenderung_am_Desktop_ersetzt_den_Raum_aus_dem_Web()
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        x.Unterricht("zz", 3, new[] { (x.ZZ, x.De, x.Et) }, x.R2);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, new[] { x.B063 }, x.ZZ));
        foreach (var zeile in new[] { true, false })
        {
            // erst an der Zeile der zweiten Aufsicht, dann an der Zeile im eigenen Unterricht
            var z = x.D.Vertretungen.First(v => v.Art == VertretungsArt.Klausur && v.UnterrichtId.HasValue != zeile);
            Raumvertretungen.Zuordnen(x.D, z, zeile ? x.B124.Id : x.C007.Id, false, RaumKollisionsLoesung.MitKollision, "test");
            var neu = zeile ? "B124" : "C007";
            var karten = await x.UebertragenAsync(s);
            foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "ING12"), (Elementtyp.Lehrer, "CK"), (Elementtyp.Lehrer, "ZZ") })
            {
                var k = Assert.Single(Stunde3(karten, typ, kurz), k => k.Status == "klausur");
                var r = Assert.Single(k.Raeume);
                Assert.Equal(neu, r.K);
                if (typ == Elementtyp.Klasse || kurz == "CK") Assert.Equal("B063", r.Alt);
            }
            Assert.Empty(Stunde3(karten, Elementtyp.Raum, "B063"));
            if (!zeile) Assert.Empty(Stunde3(karten, Elementtyp.Raum, "B124"));
            Assert.Single(Stunde3(karten, Elementtyp.Raum, neu), k => k.Status == "klausur");
        }
    }

    /// <summary>
    /// Prüfung in zwei Räumen: Der bisherige Raum wird einmal ersetzt, der weitere Raum ist hinzugekommen („B063 → B124 | C007“, nicht zweimal
    /// „B063 → …“). Bleibt der bisherige Raum dabei, ist nur der andere hinzugekommen.
    /// </summary>
    [Theory]
    [InlineData("eine Zeile", "B124,C007", "B063>B124,+C007", false)]
    [InlineData("eine Zeile", "B124,C007", "B063>B124,+C007", true)]
    [InlineData("eine Zeile", "C007,B063", "+C007,B063", false)]
    [InlineData("eine Zeile", "C007,B063", "+C007,B063", true)]
    [InlineData("Kopplung", "B124,C007", "B063>B124,+C007", false)]
    [InlineData("Kopplung", "B124,C007", "B063>B124,+C007", true)]
    public async Task Pruefung_in_zwei_Raeumen_ersetzt_den_bisherigen_Raum_nur_einmal(string fall, string raeume, string erwartet, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        if (fall == "Kopplung") x.Unterricht("k", 3, new[] { (x.CK, x.Mik, x.Ing), (x.CK, x.Mik, x.Et) }, x.B063, x.B063);
        else x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var liste = raeume.Split(',');
        Func<string, string, List<Karte>> karten;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { "ING12" }, liste, new[] { "CK" }, "Klausur MIK", "");
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, liste.Select(r => x.D.Raeume.First(y => y.Kurzname == r))));
            karten = await x.UebertragenAsync(s);
        }
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "ING12"), (Elementtyp.Lehrer, "CK") })
        {
            var pruefung = Assert.Single(Stunde3(karten, typ, kurz), k => k.Status == "klausur");
            Assert.Equal(erwartet, string.Join(",", pruefung.Raeume.Select(W)));
        }
    }

    /// <summary>Zwei Zeilen derselben Stunde mit je eigenem neuen Raum: ein Raum ersetzt, der andere hinzugekommen; ein Tausch bleibt ein Tausch.</summary>
    [Fact]
    public void Derselbe_Raum_wird_auf_einer_Karte_nur_einmal_ersetzt()
    {
        string Nach(params Wert[] raeume) => string.Join(",", Plandienst.RaumEinmalErsetzt(new Karte("2026-10-15", 3, 3, "", "", "geaendert", "MIK", null, "", "", new(), new(), raeume.ToList(), "", "", null, 1, "")).Raeume.Select(W));
        Assert.Equal("R1>R2,+R3", Nach(new Wert("R2", "R1", true), new Wert("R3", "R1", true)));
        Assert.Equal("R1,+R3", Nach(new Wert("R1"), new Wert("R3", "R1", true)));
        Assert.Equal("R1>R2,R2>R1", Nach(new Wert("R2", "R1", true), new Wert("R1", "R2", true)));
        Assert.Equal("R1>R3,R2>R4", Nach(new Wert("R3", "R1", true), new Wert("R4", "R2", true)));
    }

    /// <summary>
    /// Kopplungsklassen und Prüfungen: Findet die Prüfung im Raum der Kopplung statt (auch wenn eine Zeile keinen eigenen Raum hat bzw. in einem
    /// anderen Raum der Kopplung unterrichtet wird), ist der Raum keine Änderung – auf keiner Karte ein „+“-Label oder „alt → neu“.
    /// </summary>
    [Theory]
    [InlineData("Zeile ohne Raum", false)]
    [InlineData("Zeile ohne Raum", true)]
    [InlineData("Raum der anderen Zeile", false)]
    [InlineData("Raum der anderen Zeile", true)]
    public async Task Pruefungsraum_der_Kopplung_ist_keine_Raumaenderung(string fall, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        if (fall == "Zeile ohne Raum") x.Unterricht("k", 3, new[] { (x.CK, x.Mik, x.Ing), (x.CK, x.Mik, x.Et), (x.ZZ, x.De, x.Et) }, x.B063, null);
        // Kopplung derselben Lehrkraft, die Zeilen in verschiedenen Räumen (Zeilen anderer Lehrkräfte gehören nicht zur Prüfung, siehe
        // Lehrkraft_der_gekoppelten_Zeile_behaelt_ihren_Block)
        else x.Unterricht("k", 3, new[] { (x.CK, x.Mik, x.Et), (x.CK, x.Mik, x.Ing) }, x.C007, x.B063);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var raum = fall == "Zeile ohne Raum" ? "B063" : "C007";
        Func<string, string, List<Karte>> karten;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { "ING12" }, new[] { raum }, new[] { "CK" }, "Klausur MIK", "");
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, new[] { fall == "Zeile ohne Raum" ? x.B063 : x.C007 }));
            karten = await x.UebertragenAsync(s);
        }
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "ING12"), (Elementtyp.Klasse, "ET12"), (Elementtyp.Lehrer, "CK") })
        {
            var liste = Stunde3(karten, typ, kurz);
            // ET12 hat bei „Zeile ohne Raum“ daneben den regulären Block von ZZ (D), der nicht zur Prüfung gehört
            var pruefung = Assert.Single(liste, k => k.Status == "klausur");
            Assert.True(liste.All(k => k.Status == "klausur" || (kurz == "ET12" && fall == "Zeile ohne Raum" && k.Status == "regulaer" && k.Fach == "D")), $"{kurz}: {Text(liste)}");
            Assert.All(pruefung.Raeume, w => Assert.True(!w.Neu && string.IsNullOrEmpty(w.Alt) && w.K == raum, $"{kurz}: {Text(liste)}"));
        }
        if (fall == "Zeile ohne Raum") Assert.Equal("regulaer", Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "ZZ")).Status);
    }

    /// <summary>Klausurraum gesperrt (Raumabsenz): Die Prüfung findet statt, ihr Raum ist offen – im Raumplan des gesperrten Raums steht sie nicht.</summary>
    [Fact]
    public async Task Gesperrter_Klausurraum_ist_offen()
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new Schule();
        x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        x.Uebernehmen(x.Pruefung("p1", 3, 3, x.CK, new[] { x.Ing }, new[] { x.B063 }));
        x.D.Abwesenheiten.Add(new Abwesenheit { Id = x.D.NeueId(), Art = AbwesenheitsArt.Raum, ElementId = x.B063.Id, Von = x.Tag, Bis = x.Tag });
        Vertretungen.Aktualisieren(x.D, x.Tag);
        Assert.True(x.D.Vertretungen.Single(v => v.Art == VertretungsArt.Klausur).RaumOffen);
        var karten = await x.UebertragenAsync(s);
        var k = Assert.Single(Stunde3(karten, Elementtyp.Klasse, "ING12"));
        Assert.Equal("klausur", k.Status);
        Assert.Contains(k.Raeume, w => w.K.Length == 0 && w.Neu);
        Assert.DoesNotContain(k.Raeume, w => w.K == "B063");
        Assert.DoesNotContain(Stunde3(karten, Elementtyp.Raum, "B063"), c => c.Status == "klausur");
    }
}
