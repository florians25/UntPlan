using System.Net.Http.Json;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;
using Xunit.Abstractions;

namespace UntPlanWeb.Tests;

/// <summary>
/// Raumänderung nur für einen Teil einer Kopplung (Ende zu Ende, echter Export und Import des Desktops): Kopplung zweier Lehrkräfte im
/// gemeinsamen Raum R1 – CK mit MPT und ZZ mit E in ING12. Zieht nur der E-Teil um (Raumänderung am Desktop nur für diese Zeile, Raumänderung
/// der E-Prüfung bzw. Raumänderung in UntPlanWeb an der Karte des Teils), trägt nur er den neuen Raum mit Label; MPT bleibt regulär in R1 –
/// in Klassen-, Lehrer- und Raumplänen (bisheriger Raum: nur MPT, neuer Raum: nur E).
/// </summary>
public class KopplungTeilraumTests
{
    private readonly ITestOutputHelper _aus;
    public KopplungTeilraumTests(ITestOutputHelper aus) => _aus = aus;

    private sealed class Aufbau
    {
        public readonly KlausurDesktopWebTests.Schule X = new();
        public readonly Fach Mpt;
        public readonly Fach E;
        public readonly Unterricht U;

        /// <param name="gleichesFach">Beide Teile im selben Fach (je Lehrkraft eine eigene Klasse) statt MPT und E in einer Klasse.</param>
        public Aufbau(bool gleichesFach = false)
        {
            Mpt = new Fach { Id = X.D.NeueId(), Kurzname = "MPT" };
            X.D.Faecher.Add(Mpt);
            E = X.D.Faecher.First(f => f.Kurzname == "E");
            X.B124.Buchbar = true;
            U = gleichesFach
                ? X.Unterricht("k", 3, new[] { (X.CK, Mpt, X.Ing), (X.ZZ, Mpt, X.Et) }, X.R1)
                : X.Unterricht("k", 3, new[] { (X.CK, Mpt, X.Ing), (X.ZZ, E, X.Ing) }, X.R1);
            Vertretungen.Aktualisieren(X.D, X.Tag);
        }

        /// <summary>Prüfung im E-Teil (Aufsicht ZZ) im gemeinsamen Raum R1.</summary>
        public void PruefungImETeil() => X.Uebernehmen(X.Pruefung("p1", 3, 3, X.ZZ, new[] { X.Ing }, new[] { X.R1 }) with { Titel = "Klausur E" });
    }

    private List<Karte> Stunde3(Func<string, string, List<Karte>> karten, string typ, string kurz)
    {
        var res = karten(typ, kurz).Where(k => k.Von <= 3 && k.Bis >= 3 && k.Status != "abwesend").ToList();
        _aus.WriteLine($"{typ} {kurz}: {KlausurDesktopWebTests.Text(res)}");
        return res;
    }

    private static string Raeume(Karte k) => string.Join(",", k.Raeume.Select(KlausurDesktopWebTests.W));

    /// <summary>
    /// Erwartung in allen Plänen: der E-Teil (ZZ) mit R1 → B124, MPT (CK) regulär in R1 ohne Label; Raum R1 nur MPT, Raum B124 nur E.
    /// </summary>
    private void Pruefen(Func<string, string, List<Karte>> karten, string eStatus, string klasseE = "ING12")
    {
        bool IstE(Karte k) => k.Lehrer.Any(w => w.K == "ZZ");
        bool IstMpt(Karte k) => k.Lehrer.Any(w => w.K == "CK");
        void E(Karte k)
        {
            Assert.True(IstE(k) && !IstMpt(k), KlausurDesktopWebTests.Text(new[] { k }));
            Assert.Equal(eStatus, k.Status);
            Assert.Equal("R1>B124", Raeume(k));
        }
        void Mpt(Karte k)
        {
            Assert.True(IstMpt(k) && !IstE(k), KlausurDesktopWebTests.Text(new[] { k }));
            Assert.Equal("regulaer", k.Status);
            Assert.Equal("R1", Raeume(k));
        }
        var ing = Stunde3(karten, Elementtyp.Klasse, "ING12");
        if (klasseE == "ING12")
        {
            Assert.Equal(2, ing.Count);
            E(Assert.Single(ing, IstE));
            Mpt(Assert.Single(ing, IstMpt));
        }
        else
        {
            Mpt(Assert.Single(ing));
            E(Assert.Single(Stunde3(karten, Elementtyp.Klasse, klasseE)));
        }
        Mpt(Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "CK")));
        E(Assert.Single(Stunde3(karten, Elementtyp.Lehrer, "ZZ")));
        Mpt(Assert.Single(Stunde3(karten, Elementtyp.Raum, "R1")));
        var b124 = Assert.Single(Stunde3(karten, Elementtyp.Raum, "B124"));
        Assert.True(IstE(b124) && !IstMpt(b124) && b124.Status == eStatus, KlausurDesktopWebTests.Text(new[] { b124 }));
        Assert.Equal("B124", b124.Raeume.Single(w => w.K.Length > 0).K);
    }

    public enum Desktopfall { NurZeile, NurZeileGleichesFach, Pruefungsraum }

    [Theory]
    [InlineData(Desktopfall.NurZeile, false)]
    [InlineData(Desktopfall.NurZeile, true)]
    [InlineData(Desktopfall.NurZeileGleichesFach, false)]
    [InlineData(Desktopfall.Pruefungsraum, false)]
    [InlineData(Desktopfall.Pruefungsraum, true)]
    public async Task Raumaenderung_am_Desktop_nur_fuer_einen_Teil(Desktopfall fall, bool nurVertretungen)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var a = new Aufbau(fall == Desktopfall.NurZeileGleichesFach);
        var x = a.X;
        if (fall == Desktopfall.Pruefungsraum)
        {
            // Prüfung im E-Teil, ihr Raum am Desktop auf B124 geändert: MPT gehört nicht zur Prüfung und bleibt in R1
            a.PruefungImETeil();
            var z = x.D.Vertretungen.First(v => v.Art == VertretungsArt.Klausur && v.Datum == x.Tag);
            Raumvertretungen.Zuordnen(x.D, z, x.B124.Id, false, RaumKollisionsLoesung.MitKollision, "test");
            Vertretungen.Aktualisieren(x.D, x.Tag);
        }
        else Raumvertretungen.Zuordnen(x.D, a.U.Id, 1, x.Tag, new[] { 3 }, x.B124.Id, false, RaumKollisionsLoesung.MitKollision, "test", nurZeile: true);
        Assert.DoesNotContain(x.D.Vertretungen, v => v.Datum == x.Tag && v.UnterrichtId == a.U.Id && v.ZeilenIndex == 0);
        if (nurVertretungen) await x.UebertragenAsync(s);
        var karten = nurVertretungen ? await x.UebertragenAsync(s, WebTeile.Vertretungen) : await x.UebertragenAsync(s);
        Pruefen(karten, fall == Desktopfall.Pruefungsraum ? "klausur" : "geaendert", fall == Desktopfall.NurZeileGleichesFach ? "ET12" : "ING12");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Raumaenderung_in_UntPlanWeb_an_der_Karte_eines_Teils(bool nebenPruefung)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var a = new Aufbau();
        var x = a.X;
        // Variante: MPT zieht um, der E-Teil ist eine Prüfung in R1 (bleibt dort)
        if (nebenPruefung) a.PruefungImETeil();
        var karten = await x.UebertragenAsync(s);
        var (wer, fach) = nebenPruefung ? ("CK", "MPT") : ("ZZ", "E");
        var c = await s.AlsAsync(wer.ToLowerInvariant(), "lehrer", wer);
        var karte = Assert.Single(Stunde3(karten, Elementtyp.Lehrer, wer));
        Assert.Equal(fach, karte.Fach);
        await Testserver.JsonAsync(await c.PostAsJsonAsync("/api/app/meldungen/raumaenderung",
            new { datum = x.Tag.ToString("yyyy-MM-dd"), stundeVon = 3, stundeBis = 3, unterricht = a.U.Id, raeume = new[] { "B124" }, bisher = new[] { "R1" }, fach }));
        var portal = new PortalEinstellungen { Adresse = s.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
        var meldung = Assert.Single(await UntPlanWebExport.RueckmeldungenAsync(portal), m => m.Typ == WebRueckmeldungsTypen.Raumbuchung);
        Assert.Equal(fach, meldung.Fach);
        Assert.Equal(new[] { "B124" }, meldung.Raeume);
        void Erwartung(Func<string, string, List<Karte>> k)
        {
            if (!nebenPruefung) { Pruefen(k, "geaendert"); return; }
            // MPT mit R1 → B124, die Prüfung bleibt in R1 (kein Label)
            var ck = Assert.Single(Stunde3(k, Elementtyp.Lehrer, "CK"));
            Assert.Equal(("geaendert", "R1>B124"), (ck.Status, Raeume(ck)));
            var zz = Assert.Single(Stunde3(k, Elementtyp.Lehrer, "ZZ"));
            Assert.Equal(("klausur", "R1"), (zz.Status, Raeume(zz)));
            var ing = Stunde3(k, Elementtyp.Klasse, "ING12");
            Assert.Equal(2, ing.Count);
            Assert.Equal("R1>B124", Raeume(Assert.Single(ing, y => y.Lehrer.Any(w => w.K == "CK"))));
            Assert.Equal("R1", Raeume(Assert.Single(ing, y => y.Lehrer.Any(w => w.K == "ZZ"))));
            Assert.Equal("klausur", Assert.Single(Stunde3(k, Elementtyp.Raum, "R1")).Status);
            Assert.Contains(Assert.Single(Stunde3(k, Elementtyp.Raum, "B124")).Lehrer, w => w.K == "CK");
        }
        // vorgemerkt (noch nicht in UntPlan übernommen)
        Erwartung(karten);
        // in UntPlan übernommen: nur die Zeile des Teils zieht um, erneut übertragen sieht der Plan gleich aus
        var (ok, nein) = StundenplanAenderungen.Uebernehmen(x.D, StundenplanAenderungen.Analysieren(x.D, new[] { meldung }, x.Tag.AddDays(-1), x.Tag.AddDays(1), false), "test");
        Assert.Empty(nein);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var zeile = nebenPruefung ? 0 : 1;
        var raum = Assert.Single(x.D.Vertretungen, v => v.Datum == x.Tag && v.UnterrichtId == a.U.Id && v.Art == VertretungsArt.Raumvertretung);
        Assert.Equal((zeile, (int?)x.B124.Id, true), (raum.ZeilenIndex, raum.VertretungsraumId, raum.RaumNurZeile));
        if (nebenPruefung) Assert.Equal(new[] { x.R1.Id }, x.D.Klausuren.Single().RaumIds);
        Erwartung(await x.UebertragenAsync(s));
    }
}
