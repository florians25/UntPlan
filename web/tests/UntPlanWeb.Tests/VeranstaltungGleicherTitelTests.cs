using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Zwei verschiedene Veranstaltungen mit gleichem Titel am selben Tag (z. B. je eine Betriebsbesichtigung für zwei Klassen): Lehrkraft B
/// begleitet Klasse X, Lehrkraft A begleitet Klasse Y. Jede Karte nennt nur die Lehrkräfte und Klassen ihrer eigenen Veranstaltung –
/// im Plan von A steht nie B (und umgekehrt), auch wenn A und B am Tag gemeinsamen Unterricht hätten.
/// </summary>
public class VeranstaltungGleicherTitelTests
{
    private static readonly DateOnly Do = new(2026, 10, 15);
    private const string Titel = "Betriebsbesichtigung";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Jede_Karte_nennt_nur_ihre_eigene_Veranstaltung(int form)
    {
        var d = Demo.NeueDatei("Testschule", "BK");
        var fach = d.Faecher.First();
        var x = new Klasse { Id = d.NeueId(), Kurzname = "QX1" };
        var y = new Klasse { Id = d.NeueId(), Kurzname = "QY2" };
        var a = new Lehrer { Id = d.NeueId(), Kurzname = "QLA" };
        var b = new Lehrer { Id = d.NeueId(), Kurzname = "QLB" };
        var r = new Raum { Id = d.NeueId(), Kurzname = "QR1" };
        d.Klassen.AddRange(new[] { x, y });
        d.Lehrer.AddRange(new[] { a, b });
        d.Raeume.Add(r);
        var tag = (int)Do.DayOfWeek - 1;
        void Neu(int stunde, params Kopplungszeile[] zeilen)
        {
            foreach (var z in zeilen) z.FachraumId = r.Id;
            var u = new Unterricht { Id = d.NeueId(), Wochenstunden = 1, Zeilen = zeilen.ToList() };
            d.Unterrichte.Add(u);
            d.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tag, Stunde = stunde, Raeume = zeilen.Select(_ => (int?)r.Id).ToList() });
        }
        Kopplungszeile Z(Lehrer l, params Klasse[] k) => new() { LehrerId = l.Id, FachId = fach.Id, KlassenIds = k.Select(c => c.Id).ToList() };
        Neu(1, Z(b, x));
        Neu(2, Z(a, y));
        // gemeinsamer Unterricht von A und B (Teamteaching) in Y bzw. X
        if (form == 1) Neu(3, Z(a, y), Z(b, y));
        if (form == 2) Neu(3, Z(a, x), Z(b, x));
        d.Veranstaltungen.Add(new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 1, StundeBis = 99, KlassenIds = { x.Id }, LehrerIds = { b.Id }, Text = Titel });
        d.Veranstaltungen.Add(new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 1, StundeBis = 99, KlassenIds = { y.Id }, LehrerIds = { a.Id }, Text = Titel });
        Vertretungen.Aktualisieren(d, Do);
        var s = new Stand(UntPlanWebExport.PaketErstellen(d, Do.AddDays(-3), new WebExportOptionen { TageVoraus = 7 }), "");
        var plan = new Plandienst();
        foreach (var (typ, el, klasse, lehrer) in new[]
                 {
                     (Elementtyp.Lehrer, "QLA", "QY2", "QLA"), (Elementtyp.Lehrer, "QLB", "QX1", "QLB"),
                     (Elementtyp.Klasse, "QY2", "QY2", "QLA"), (Elementtyp.Klasse, "QX1", "QX1", "QLB"),
                 })
        {
            var va = Assert.Single(plan.Karten(s, Do, typ, el), k => k.Status == "veranstaltung");
            Assert.Equal(Titel, va.Text);
            Assert.Equal(new[] { klasse }, va.Klassen.Select(w => w.K));
            Assert.Equal(new[] { lehrer }, va.Lehrer.Select(w => w.K));
        }
    }
}
