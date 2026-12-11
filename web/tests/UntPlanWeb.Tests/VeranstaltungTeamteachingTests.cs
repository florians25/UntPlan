using System.Text.Json.Nodes;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Lehrkraft B begleitet Klasse X ganztägig zu einer Veranstaltung (Betriebsbesichtigung) und unterrichtet am selben Tag Klasse Y
/// gemeinsam mit Lehrkraft A (Teamteaching bzw. gemeinsamer Unterricht). Ende zu Ende (Desktop → Export → UntPlanWeb → Pläne und App-API):
/// Im Plan von Y und von A steht die Stunde als Unterricht mit A (B fehlt nur, offene Vertretung), nie als Veranstaltung; die Veranstaltung
/// steht nur im Plan von X und von B. Auch „Alle aus den Stunden übernehmen“ zieht weder Y noch A in die Veranstaltung.
/// </summary>
public class VeranstaltungTeamteachingTests
{
    private static readonly DateOnly Do = new(2026, 10, 15);
    private const string Titel = "Betriebsbesichtigung";

    public enum Form { BeideMitKlasse, ZweiteOhneKlasse, GemeinsamMitEventklasse }

    /// <summary>1. Stunde B mit X, 3. Stunde Unterricht von Y mit A und B (je nach Form); Veranstaltung X + B ganztägig.</summary>
    private static Schuldatei Schule(Form form, bool ausStunden)
    {
        var d = Demo.NeueDatei("Testschule", "BK");
        var fach = d.Faecher.First();
        var x = new Klasse { Id = d.NeueId(), Kurzname = "QX1" };
        var y = new Klasse { Id = d.NeueId(), Kurzname = "QY2" };
        var a = new Lehrer { Id = d.NeueId(), Kurzname = "QLA" };
        var b = new Lehrer { Id = d.NeueId(), Kurzname = "QLB" };
        var r = new Raum { Id = d.NeueId(), Kurzname = "QR1" };
        var r2 = new Raum { Id = d.NeueId(), Kurzname = "QR2" };
        d.Klassen.AddRange(new[] { x, y });
        d.Lehrer.AddRange(new[] { a, b });
        d.Raeume.AddRange(new[] { r, r2 });
        var tag = (int)Do.DayOfWeek - 1;
        // Unterricht von X (1. Stunde) im Raum QR1, gemeinsamer Unterricht (3. Stunde) im Raum QR2
        void Neu(int stunde, params Kopplungszeile[] zeilen)
        {
            var raum = stunde == 3 ? r2 : r;
            foreach (var z in zeilen) z.FachraumId = raum.Id;
            var u = new Unterricht { Id = d.NeueId(), Wochenstunden = 1, Zeilen = zeilen.ToList() };
            d.Unterrichte.Add(u);
            d.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tag, Stunde = stunde, Raeume = zeilen.Select(_ => (int?)raum.Id).ToList() });
        }
        Kopplungszeile Z(Lehrer l, params Klasse[] k) => new() { LehrerId = l.Id, FachId = fach.Id, KlassenIds = k.Select(c => c.Id).ToList() };
        Neu(1, Z(b, x));
        switch (form)
        {
            case Form.BeideMitKlasse: Neu(3, Z(a, y), Z(b, y)); break;
            case Form.ZweiteOhneKlasse: Neu(3, Z(a, y), Z(b)); break;
            default: Neu(3, Z(a, y), Z(b, x, y)); break;
        }
        var va = new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 1, StundeBis = 99, KlassenIds = { x.Id }, LehrerIds = { b.Id }, Text = Titel };
        d.Veranstaltungen.Add(va);
        // wie im Desktop „Alle aus den Stunden der Veranstaltung übernehmen“
        if (ausStunden) VeranstaltungsAuswahl.AllesUebernehmen(va, VeranstaltungsAuswahl.AusStunden(d, va));
        Vertretungen.Aktualisieren(d, Do);
        return d;
    }

    private static WebPaket Paket(Schuldatei d) => UntPlanWebExport.PaketErstellen(d, Do.AddDays(-3), new WebExportOptionen { TageVoraus = 7 });

    [Theory]
    [InlineData(Form.BeideMitKlasse, false)]
    [InlineData(Form.ZweiteOhneKlasse, false)]
    [InlineData(Form.GemeinsamMitEventklasse, false)]
    [InlineData(Form.BeideMitKlasse, true)]
    [InlineData(Form.ZweiteOhneKlasse, true)]
    [InlineData(Form.GemeinsamMitEventklasse, true)]
    public void Nur_Klasse_X_und_Lehrkraft_B_zeigen_die_Veranstaltung(Form form, bool ausStunden)
    {
        var d = Schule(form, ausStunden);
        var s = new Stand(Paket(d), "");
        var plan = new Plandienst();
        // Termin der Veranstaltung: nur X und B
        var t = Assert.Single(s.Paket.Termine, x => x.Art == "veranstaltung");
        Assert.Equal(new[] { "QX1" }, t.Klassen);
        Assert.Equal(new[] { "QLB" }, t.Lehrer);
        foreach (var (typ, el) in new[] { (Elementtyp.Klasse, "QY2"), (Elementtyp.Lehrer, "QLA") })
        {
            var karten = plan.Karten(s, Do, typ, el);
            Assert.DoesNotContain(karten, k => k.Status == "veranstaltung" || k.Text == Titel || k.Art.StartsWith("Veranst", StringComparison.OrdinalIgnoreCase));
            Assert.Empty(plan.Ereignisse(s, Do, typ, el));
            // die gemeinsame Stunde: Unterricht mit A (A nicht gestrichen), B fehlt (bisherige Lehrkraft gestrichen, keine Vertretung eingetragen)
            var k3 = Assert.Single(karten, k => k.Von <= 3 && k.Bis >= 3 && k.Unterricht.HasValue && k.Status != "entfall");
            Assert.Contains(k3.Lehrer, w => w.K == "QLA" && string.IsNullOrEmpty(w.Alt));
            Assert.Contains(k3.Lehrer, w => w.K.Length == 0 && w.Alt == "QLB");
            Assert.Contains(k3.Klassen, w => w.K == "QY2");
            Assert.False(k3.WegenVeranstaltung);
            Assert.False(k3.KlasseAbwesend);
            // keine entfallene Stunde von Y wegen der Veranstaltung
            if (typ == Elementtyp.Klasse) Assert.DoesNotContain(karten, k => k.Status == "entfall");
        }
        // Plan von X und B: die Veranstaltung (nur mit X und B)
        foreach (var (typ, el) in new[] { (Elementtyp.Klasse, "QX1"), (Elementtyp.Lehrer, "QLB") })
        {
            var va = Assert.Single(plan.Karten(s, Do, typ, el), k => k.Status == "veranstaltung");
            Assert.Equal(Titel, va.Text);
            Assert.Equal(new[] { "QX1" }, va.Klassen.Select(w => w.K));
            Assert.Equal(new[] { "QLB" }, va.Lehrer.Select(w => w.K));
        }
        // im Plan von B: die gemeinsame Stunde in Y als abgegeben (B abwesend), keine zweite Veranstaltung
        var bk = Assert.Single(plan.Karten(s, Do, Elementtyp.Lehrer, "QLB"), k => k.Von == 3 && k.Unterricht.HasValue);
        Assert.Equal("abwesend", bk.Status);
        Assert.True(bk.LehrerAbwesend);
        // Vertretungsliste: die Zeile von B in Y ist eine offene Vertretung, keine Veranstaltung
        var zeile = Assert.Single(s.Paket.Vertretungen, v => v.Stunde == 3 && v.Klassen.Contains("QY2"));
        Assert.Null(zeile.Veranstaltung);
        Assert.Equal("???", zeile.Vertreter);
        Assert.Equal("QLB", zeile.Lehrer);
    }

    [Fact]
    public async Task App_API_zeigt_der_Klasse_Y_und_Lehrkraft_A_keine_Veranstaltung()
    {
        await using var server = await Testserver.StartenAsync(mitPaket: false);
        var d = Schule(Form.BeideMitKlasse, true);
        var p = new PortalEinstellungen { Adresse = server.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
        Assert.True((await UntPlanWebExport.HochladenAsync(p, Paket(d) with { Revision = 1 })).Ok);
        var c = await server.AlsAsync("admin");
        var iso = Do.ToString("yyyy-MM-dd");
        async Task<(List<JsonNode> Karten, JsonArray Ereignisse)> Plan(string typ, string el)
        {
            var w = await Testserver.HolenAsync(c, $"/api/app/plan?typ={typ}&element={el}&datum={iso}");
            var karten = w["karten"]!.AsArray().Select(k => k!).Where(k => k["datum"]!.GetValue<string>() == iso).ToList();
            var tag = w["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == iso)!;
            return (karten, tag["ereignisse"]!.AsArray());
        }
        foreach (var (typ, el) in new[] { ("klasse", "QY2"), ("lehrer", "QLA") })
        {
            var (karten, ereignisse) = await Plan(typ, el);
            Assert.DoesNotContain(karten, k => k["status"]!.GetValue<string>() == "veranstaltung" || k["text"]?.GetValue<string>() == Titel);
            Assert.Empty(ereignisse);
            var k3 = Assert.Single(karten, k => k["von"]!.GetValue<int>() == 3 && k["unterricht"] is not null);
            Assert.Equal("offen", k3["status"]!.GetValue<string>());
        }
        foreach (var (typ, el) in new[] { ("klasse", "QX1"), ("lehrer", "QLB") })
        {
            var (karten, _) = await Plan(typ, el);
            var va = Assert.Single(karten, k => k["status"]!.GetValue<string>() == "veranstaltung");
            Assert.Equal(new[] { "QX1" }, va["klassen"]!.AsArray().Select(w => w!["k"]!.GetValue<string>()));
            Assert.Equal(new[] { "QLB" }, va["lehrer"]!.AsArray().Select(w => w!["k"]!.GetValue<string>()));
        }
    }
}
