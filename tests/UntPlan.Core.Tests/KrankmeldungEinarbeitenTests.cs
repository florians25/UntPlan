using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Krankmeldungen aus UntPlanWeb, wie sie im Schulalltag eingehen (doppelt, überlappend, als Verlängerung, für freie Tage und Wochenenden,
/// trotz eingetragener Absenz, mit früherer Rückkehr): Die Übernahme ergibt je Lehrkraft eine zusammenhängende Absenz, keine doppelten
/// offenen Vertretungen, an Tagen ohne Unterricht keine offenen Vertretungen, und „wieder anwesend“ gibt die Stunden wieder frei.
/// </summary>
public class KrankmeldungEinarbeitenTests
{
    private sealed record Schule(Schuldatei D, Lehrer Lehrer, DateOnly Montag)
    {
        public DateOnly Tag(int n) => Montag.AddDays(n);
        public List<Abwesenheit> Absenzen => D.Abwesenheiten.Where(a => a.Art == AbwesenheitsArt.Lehrer && a.ElementId == Lehrer.Id).ToList();
        public List<Vertretung> Offene => D.Vertretungen.Where(v => v.LehrerId == Lehrer.Id && v.Offen && v.UnterrichtId.HasValue).ToList();
    }

    /// <summary>Lehrkraft mit Unterricht an mehreren Tagen einer vollen Unterrichtswoche, auf die eine volle Unterrichtswoche folgt.</summary>
    private static Schule Neu()
    {
        var d = Testdaten.Verplant();
        var montag = Testdaten.Unterrichtstag(d);
        while (!(montag.DayOfWeek == DayOfWeek.Monday && Enumerable.Range(0, 12).Where(i => i % 7 < 5).All(i => Kalender.IstUnterrichtstag(d, montag.AddDays(i)))))
            montag = montag.AddDays(1);
        var lehrer = d.Lehrer.OrderByDescending(l => Enumerable.Range(0, 5).Count(i => Stunden(d, l.Id, montag.AddDays(i)) > 0)).First();
        return new Schule(d, lehrer, montag);
    }

    private static int Stunden(Schuldatei d, int lehrer, DateOnly tag) =>
        Tagesplan.Regulaer(d, tag).Count(r => r.LehrerId == lehrer && r.KlassenIds.Count > 0 && !Vertretungen.IstBereitschaftsfach(d, r.FachId) && !r.Unterricht.KeineVertretung);

    private static WebRueckmeldung Meldung(Schule s, string id, DateOnly von, DateOnly bis, int? stundeVon = null, int? stundeBis = null) => new()
    {
        Id = id, Typ = WebRueckmeldungsTypen.Absenz, Lehrer = s.Lehrer.Kurzname, Absender = s.Lehrer.Kurzname, Von = von.ToString("yyyy-MM-dd"),
        Bis = bis.ToString("yyyy-MM-dd"), StundeVon = stundeVon, StundeBis = stundeBis, Grund = "Krankheit", Text = "krank",
    };

    private static void KeineDoppeltenVertretungen(Schule s) =>
        Assert.DoesNotContain(s.D.Vertretungen.Where(v => v.UnterrichtId.HasValue && v.LehrerId == s.Lehrer.Id).GroupBy(v => (v.Datum, v.Stunde, v.UnterrichtId, v.ZeilenIndex)), g => g.Count() > 1);

    [Fact]
    public void Doppelte_Meldung_ergibt_eine_Absenz_und_dieselben_offenen_Vertretungen()
    {
        var s = Neu();
        var (ok, nein) = UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a1", s.Tag(0), s.Tag(2)) });
        Assert.Equal(new[] { "a1" }, ok);
        Assert.Empty(nein);
        var offen = s.Offene.Count;
        Assert.True(offen > 0);
        // dieselbe Meldung noch einmal (zweimal abgeschickt) und eine mit kürzerem Zeitraum
        (ok, _) = UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a2", s.Tag(0), s.Tag(2)), Meldung(s, "a3", s.Tag(1), s.Tag(1)) });
        Assert.Equal(new[] { "a2", "a3" }, ok);
        var a = Assert.Single(s.Absenzen);
        Assert.Equal((s.Tag(0), s.Tag(2)), (a.Von, a.Bis));
        Assert.Equal(offen, s.Offene.Count);
        KeineDoppeltenVertretungen(s);
    }

    [Fact]
    public void Ueberlappende_und_anschliessende_Meldungen_verlaengern_die_Absenz()
    {
        var s = Neu();
        // Mo bis Mi, dann Di bis Fr (Verlängerung mit Überlappung), dann ab dem nächsten Montag (anschließend über das Wochenende)
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a1", s.Tag(0), s.Tag(2)) });
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a2", s.Tag(1), s.Tag(4)) });
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a3", s.Tag(7), s.Tag(8)) });
        var a = Assert.Single(s.Absenzen);
        Assert.Equal((s.Tag(0), s.Tag(8)), (a.Von, a.Bis));
        KeineDoppeltenVertretungen(s);
        // jede Unterrichtsstunde der Lehrkraft im Zeitraum genau einmal offen
        var erwartet = Enumerable.Range(0, 9).Select(s.Tag).Where(t => Kalender.IstUnterrichtstag(s.D, t)).Sum(t => Stunden(s.D, s.Lehrer.Id, t));
        Assert.Equal(erwartet, s.Offene.Count);
    }

    [Fact]
    public void Meldung_bis_Sonntag_und_ueber_freie_Tage_ergibt_keine_offenen_Vertretungen_an_diesen_Tagen()
    {
        var s = Neu();
        // nur das Wochenende gemeldet: Absenz eingetragen, aber keine offenen Vertretungen
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "w", s.Tag(5), s.Tag(6)) });
        Assert.Single(s.Absenzen);
        Assert.Empty(s.Offene);
        // Do bis Sonntag: schließt an die Wochenendmeldung an, offen nur Do und Fr
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "d", s.Tag(3), s.Tag(6)) });
        var a = Assert.Single(s.Absenzen);
        Assert.Equal((s.Tag(3), s.Tag(6)), (a.Von, a.Bis));
        Assert.All(s.Offene, v => Assert.True(v.Datum == s.Tag(3) || v.Datum == s.Tag(4)));
        Assert.Equal(Stunden(s.D, s.Lehrer.Id, s.Tag(3)) + Stunden(s.D, s.Lehrer.Id, s.Tag(4)), s.Offene.Count);
    }

    [Fact]
    public void Tag_ohne_Unterricht_der_Lehrkraft_wird_eingetragen_ohne_offene_Vertretungen()
    {
        var d = Testdaten.Verplant();
        var start = Testdaten.Unterrichtstag(d);
        // Lehrkraft mit einem Unterrichtstag ohne eigene Stunden (Teilzeit bzw. freier Tag)
        var tage = Enumerable.Range(0, 14).Select(start.AddDays).Where(t => Kalender.IstUnterrichtstag(d, t)).ToList();
        var (lehrer, frei) = d.Lehrer.SelectMany(l => tage.Where(t => Stunden(d, l.Id, t) == 0 && tage.Any(x => Stunden(d, l.Id, x) > 0)).Select(t => (l, t))).First();
        var s = new Schule(d, lehrer, frei);
        var (ok, _) = UntPlanWebExport.Uebernehmen(d, new[] { Meldung(s, "f", frei, frei) });
        Assert.Equal(new[] { "f" }, ok);
        Assert.Single(s.Absenzen);
        Assert.Empty(s.Offene);
    }

    [Fact]
    public void Meldung_trotz_eingetragener_Absenz_und_teilweise_Stunden_fuehren_zusammen()
    {
        var s = Neu();
        // Vertretungsplanung hat die Absenz Mo bis Di schon eingetragen (Anruf am Morgen); die Lehrkraft meldet nachträglich Mo bis Mi
        AbsenzVerwaltung.Speichern(s.D, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = s.Lehrer.Id, Von = s.Tag(0), Bis = s.Tag(1) } }, Array.Empty<Abwesenheit>());
        var id = Assert.Single(s.Absenzen).Id;
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "n", s.Tag(0), s.Tag(2)) });
        var a = Assert.Single(s.Absenzen);
        Assert.Equal(id, a.Id);
        Assert.Equal((s.Tag(0), s.Tag(2)), (a.Von, a.Bis));
        // am Donnerstag ab der 3. Stunde nach Hause gegangen, dann für Freitag krank gemeldet: eine Absenz Do 3. Stunde bis Fr
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "h", s.Tag(3), s.Tag(3), 3, 99), Meldung(s, "h2", s.Tag(4), s.Tag(4)) });
        Assert.Equal(1, s.Absenzen.Count(x => x.Von == s.Tag(0)));
        KeineDoppeltenVertretungen(s);
    }

    [Fact]
    public void Frueher_wieder_anwesend_nach_zusammengefuehrten_Meldungen_gibt_Stunden_frei()
    {
        var s = Neu();
        // bis Freitag gemeldet (zweimal, mit Überlappung), am Donnerstag wieder da
        UntPlanWebExport.Uebernehmen(s.D, new[] { Meldung(s, "a1", s.Tag(0), s.Tag(2)), Meldung(s, "a2", s.Tag(0), s.Tag(4)) });
        Assert.Single(s.Absenzen);
        var hinweise = new List<string>();
        var anwesend = new WebRueckmeldung { Id = "w", Typ = WebRueckmeldungsTypen.Anwesend, Lehrer = s.Lehrer.Kurzname, Absender = s.Lehrer.Kurzname, Von = s.Tag(3).ToString("yyyy-MM-dd"), StundeVon = 1 };
        var (ok, _) = UntPlanWebExport.Uebernehmen(s.D, new[] { anwesend }, hinweise);
        Assert.Contains("w", ok);
        var a = Assert.Single(s.Absenzen);
        Assert.Equal((s.Tag(0), s.Tag(2)), (a.Von, a.Bis));
        Assert.DoesNotContain(s.Offene, v => v.Datum >= s.Tag(3));
        Assert.Single(hinweise);
    }

    [Fact]
    public void Absenz_mit_anderem_Grund_wird_nicht_verlaengert_deckt_aber_doppelte_Meldung()
    {
        var s = Neu();
        var fortbildung = new Abwesenheitsgrund { Id = s.D.NeueId(), Kurzname = "FB", Langname = "Fortbildung" };
        s.D.Abwesenheitsgruende.Add(fortbildung);
        AbsenzVerwaltung.Speichern(s.D, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = s.Lehrer.Id, Von = s.Tag(0), Bis = s.Tag(1), GrundId = fortbildung.Id } }, Array.Empty<Abwesenheit>());
        var krank = new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = s.Lehrer.Id, Von = s.Tag(1), Bis = s.Tag(1) };
        Assert.Equal(AbsenzVerwaltung.Meldungsergebnis.Gedeckt, AbsenzVerwaltung.MeldungEinarbeiten(s.D, krank));
        var grund = s.D.Abwesenheitsgruende.FirstOrDefault(g => g.Id != fortbildung.Id);
        var weiter = new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = s.Lehrer.Id, Von = s.Tag(1), Bis = s.Tag(3), GrundId = grund?.Id ?? -1 };
        Assert.Equal(AbsenzVerwaltung.Meldungsergebnis.Neu, AbsenzVerwaltung.MeldungEinarbeiten(s.D, weiter));
        Assert.Equal(2, s.Absenzen.Count);
        // zwei überlappende Absenzen: trotzdem jede Stunde nur einmal offen
        KeineDoppeltenVertretungen(s);
    }
}
