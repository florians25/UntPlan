using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Lehrkraft B begleitet Klasse X ganztägig zu einer Veranstaltung und unterrichtet am selben Tag Klasse Y gemeinsam mit Lehrkraft A
/// (Teamteaching bzw. gemeinsamer Unterricht). Nur X und B nehmen teil: Der Unterricht von Y findet mit A regulär statt, B fehlt dort
/// nur (offene Vertretung wie bei jeder Abwesenheit) – Y und A werden weder zur Veranstaltung noch dorthin übernommen.
/// </summary>
public class VeranstaltungTeamteachingTests
{
    private static readonly DateOnly Do = new(2026, 10, 15);

    public enum Form { BeideMitKlasse, ZweiteOhneKlasse, GemeinsamMitEventklasse }

    internal sealed record Schule(Schuldatei D, Klasse X, Klasse Y, Lehrer A, Lehrer B, Raum R, Unterricht Team, Veranstaltung Va);

    /// <summary>
    /// Synthetische Schule: 1. Stunde B mit X, 3. Stunde Unterricht von Y mit A und B (je nach Form), 4. Stunde A mit X.
    /// Ganztägige Veranstaltung mit Klasse X und Lehrkraft B.
    /// </summary>
    internal static Schule Anlegen(Form form)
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
        Unterricht Neu(int stunde, params Kopplungszeile[] zeilen)
        {
            var u = new Unterricht { Id = d.NeueId(), Wochenstunden = 1, Zeilen = zeilen.ToList() };
            d.Unterrichte.Add(u);
            d.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = tag, Stunde = stunde, Raeume = zeilen.Select(_ => (int?)r.Id).ToList() });
            return u;
        }
        Kopplungszeile Z(Lehrer l, params Klasse[] k) => new() { LehrerId = l.Id, FachId = fach.Id, KlassenIds = k.Select(c => c.Id).ToList(), FachraumId = r.Id };
        Neu(1, Z(b, x));
        var team = form switch
        {
            Form.BeideMitKlasse => Neu(3, Z(a, y), Z(b, y)),
            Form.ZweiteOhneKlasse => Neu(3, Z(a, y), Z(b)),
            _ => Neu(3, Z(a, y), Z(b, x, y)),
        };
        Neu(4, Z(a, x));
        var va = new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 1, StundeBis = 99, KlassenIds = { x.Id }, LehrerIds = { b.Id }, Text = "Betriebsbesichtigung" };
        d.Veranstaltungen.Add(va);
        Vertretungen.Aktualisieren(d, Do);
        return new Schule(d, x, y, a, b, r, team, va);
    }

    [Theory]
    [InlineData(Form.BeideMitKlasse)]
    [InlineData(Form.ZweiteOhneKlasse)]
    [InlineData(Form.GemeinsamMitEventklasse)]
    public void Unterricht_der_anderen_Klasse_bleibt_regulaer_die_begleitende_Lehrkraft_fehlt_nur(Form form)
    {
        var s = Anlegen(form);
        var d = s.D;
        // Zeile von B im Unterricht von Y: offene Vertretung (B fehlt wegen der Veranstaltung), kein Entfall „in der Veranstaltung“
        var vb = Assert.Single(d.Vertretungen, v => v.UnterrichtId == s.Team.Id && v.Stunde == 3);
        Assert.Equal(s.B.Id, vb.LehrerId);
        Assert.Equal(VertretungsArt.Vertretung, vb.Art);
        Assert.Null(vb.VertreterId);
        Assert.False(vb.InVeranstaltung);
        Assert.Equal(s.Va.Id, vb.VeranstaltungId);
        // Zeile von A: unverändert regulär, keine Vertretungszeile
        var tp = Tagesplan.Berechnen(d, Do);
        var ea = Assert.Single(tp.Stunde(3), e => e.Regel?.LehrerId == s.A.Id);
        Assert.Equal(TagesStatus.Regulaer, ea.Status);
        Assert.Null(ea.Vertretung);
        // Veranstaltungszeilen: nur X und B
        Assert.All(d.Vertretungen.Where(v => v.Art == VertretungsArt.Veranstaltung), v =>
        {
            Assert.Equal(new[] { s.X.Id }, v.KlassenIds);
            Assert.Equal(s.B.Id, v.VertreterId);
        });
        // die Veranstaltung selbst bleibt unverändert
        Assert.Equal(new[] { s.X.Id }, s.Va.KlassenIds);
        Assert.Equal(new[] { s.B.Id }, s.Va.LehrerIds);
        // Y und A sind zu keiner Stunde abwesend bzw. in der Veranstaltung
        for (var st = 1; st <= d.Zeitraster.StundenProTag; st++)
        {
            Assert.False(Absenzen.KlasseAbwesend(d, s.Y.Id, Do, st));
            Assert.False(Absenzen.LehrerAbwesend(d, s.A.Id, Do, st));
        }
        // Unterricht von B mit X entfällt als Teil der Veranstaltung
        var vx = Assert.Single(d.Vertretungen, v => v.UnterrichtId.HasValue && v.Stunde == 1);
        Assert.True(vx.IstEntfall);
    }

    [Theory]
    [InlineData(Form.BeideMitKlasse)]
    [InlineData(Form.ZweiteOhneKlasse)]
    [InlineData(Form.GemeinsamMitEventklasse)]
    public void Alle_aus_den_Stunden_uebernimmt_weder_andere_Klasse_noch_Teamlehrkraft(Form form)
    {
        var s = Anlegen(form);
        var e = VeranstaltungsAuswahl.AusStunden(s.D, s.Va);
        // Lehrkräfte des Unterrichts von X (B in der 1., A in der 4. Stunde) – aber nie die Klasse Y
        Assert.DoesNotContain(s.Y.Id, e.KlassenIds);
        Assert.Contains(s.X.Id, e.KlassenIds);
        VeranstaltungsAuswahl.AllesUebernehmen(s.Va, e);
        Assert.Equal(new[] { s.X.Id }, s.Va.KlassenIds);
        // A kommt nur über den eigenen Unterricht mit X hinzu, nicht über den gemeinsamen Unterricht mit B in Y
        var ohneEigenenUnterricht = Anlegen(form);
        ohneEigenenUnterricht.D.Stundenplan.RemoveAll(p => p.Stunde == 4);
        var e2 = VeranstaltungsAuswahl.AusStunden(ohneEigenenUnterricht.D, ohneEigenenUnterricht.Va);
        Assert.DoesNotContain(ohneEigenenUnterricht.A.Id, e2.LehrerIds);
        Assert.DoesNotContain(ohneEigenenUnterricht.Y.Id, e2.KlassenIds);
    }

    [Fact]
    public void Alle_aus_den_Stunden_ohne_Klassen_uebernimmt_keine_Klassen_der_Lehrkraft()
    {
        var s = Anlegen(Form.BeideMitKlasse);
        s.Va.KlassenIds.Clear();
        var e = VeranstaltungsAuswahl.AusStunden(s.D, s.Va);
        Assert.Empty(e.KlassenIds);
        Assert.DoesNotContain(s.A.Id, e.LehrerIds);
        Assert.Contains(s.R.Id, e.RaumIds);
    }

    [Fact]
    public void Aus_gewaehlter_Kopplung_nur_die_Zeilen_der_teilnehmenden_Klasse()
    {
        var s = Anlegen(Form.BeideMitKlasse);
        // Kopplung: A mit Y, B mit X – die Veranstaltung hat X: nur B (und X) kommen hinzu
        var fach = s.D.Faecher.First();
        var u = new Unterricht
        {
            Id = s.D.NeueId(), Wochenstunden = 1,
            Zeilen = { new Kopplungszeile { LehrerId = s.A.Id, FachId = fach.Id, KlassenIds = { s.Y.Id } }, new Kopplungszeile { LehrerId = s.B.Id, FachId = fach.Id, KlassenIds = { s.X.Id } } },
        };
        var e = VeranstaltungsAuswahl.AusUnterricht(s.D, u, null, s.Va);
        Assert.Equal(new[] { s.X.Id }, e.KlassenIds);
        Assert.Equal(new[] { s.B.Id }, e.LehrerIds);
        // ohne Veranstaltung (neue Veranstaltung aus der gewählten Stunde): der ganze Unterricht
        var alle = VeranstaltungsAuswahl.AusUnterricht(s.D, u);
        Assert.Equal(new[] { s.X.Id, s.Y.Id }.OrderBy(i => i), alle.KlassenIds.OrderBy(i => i));
        Assert.Equal(new[] { s.A.Id, s.B.Id }.OrderBy(i => i), alle.LehrerIds.OrderBy(i => i));
    }
}
