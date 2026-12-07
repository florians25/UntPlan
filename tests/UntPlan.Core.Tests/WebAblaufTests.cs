using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Ablauf zwischen UntPlanWeb und Desktop im Fenster „Stundenplanänderungen aus UntPlanWeb“: nur bestätigte Buchungen, Probleme in der
/// Spalte „Fehler“, „Im Web löschen“, geschützte Vertretungen aus Buchungen (mit „[Benutzer]: Bemerkung“) und Storno stellt den
/// ursprünglichen Zustand wieder her.
/// </summary>
public class WebAblaufTests
{
    private sealed record Umgebung(Schuldatei D, DateOnly Tag, TagesEintrag Stunde, Lehrer Lehrer, Raum Frei, int FreieStunde, Lehrer FreierLehrer)
    {
        public string Datum => Tag.ToString("yyyy-MM-dd");
    }

    private static Umgebung Aufbauen()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var tp = Tagesplan.Berechnen(d, tag);
        var stunde = tp.Eintraege.First(e => e.Unterricht != null && e.KlassenIds.Count == 1 && e.RaumIds.Count == 1 && e.LehrerIds.Count == 1);
        var frei = d.Raeume.First(r => !tp.Stunde(stunde.Stunde).Any(e => e.RaumIds.Contains(r.Id)));
        var (fl, fs) = d.Lehrer.SelectMany(l => Enumerable.Range(1, d.Zeitraster.StundenProTag).Select(s => (l, s)))
            .First(x => !tp.Stunde(x.s).Any(e => e.LehrerIds.Contains(x.l.Id)) && d.Raeume.Any(r => !tp.Stunde(x.s).Any(e => e.RaumIds.Contains(r.Id))));
        return new Umgebung(d, tag, stunde, d.Lehrer.First(l => l.Id == stunde.LehrerIds[0]), frei, fs, fl);
    }

    private static Raum FreierRaum(Umgebung u, int stunde)
    {
        var tp = Tagesplan.Berechnen(u.D, u.Tag);
        return u.D.Raeume.First(r => !tp.Stunde(stunde).Any(e => e.RaumIds.Contains(r.Id)));
    }

    private static WebRueckmeldung Buchung(string id, Umgebung u, string lehrer, int stunde, string raum, string? fach = null, string titel = "Neue Aktivität", int? unterricht = null) => new()
    {
        Id = id, Typ = WebRueckmeldungsTypen.Raumbuchung, Absender = "admin", Lehrer = lehrer, Von = u.Datum, StundeVon = stunde, StundeBis = stunde,
        Raum = raum, Raeume = { raum }, Fach = fach, Titel = titel, UnterrichtNr = unterricht,
    };

    private static WebRueckmeldung Storno(WebRueckmeldung b) => b with
    {
        Id = "storno-" + b.Id, Typ = WebRueckmeldungsTypen.BuchungStorno, BezugId = b.Id, Grund = "storniert",
    };

    private static List<StplAenderung> Analysieren(Umgebung u, bool erledigte, params WebRueckmeldung[] liste) =>
        StundenplanAenderungen.Analysieren(u.D, liste, u.Tag.AddDays(-1), u.Tag.AddDays(1), erledigte);

    private static (List<string> Ok, List<(string Id, string Grund)> Nein) Dialog(Umgebung u, params WebRueckmeldung[] liste) =>
        StundenplanAenderungen.Uebernehmen(u.D, Analysieren(u, false, liste), "test");

    /// <summary>Plan des Tages als vergleichbare Zeilen (Stunde, Unterricht, Klassen, Lehrkräfte, Räume, findet statt).</summary>
    private static List<string> Plan(Umgebung u) =>
        Tagesplan.Berechnen(u.D, u.Tag).Eintraege
            .Select(e => $"{e.Stunde}|{e.Unterricht?.Id}|{string.Join(",", e.KlassenIds.Order())}|{string.Join(",", e.LehrerIds.Order())}|{string.Join(",", e.RaumIds.Order())}|{e.Findetstatt}")
            .Order().ToList();

    [Fact]
    public void Reservierung_wird_weder_angeboten_noch_uebernommen()
    {
        var u = Aufbauen();
        var raum = FreierRaum(u, u.FreieStunde);
        var b = Buchung("buchung-11", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname) with { Reserviert = true };
        Assert.False(StundenplanAenderungen.Angeboten(b));
        Assert.Empty(Analysieren(u, true, b));
        var n = u.D.Vertretungen.Count;
        // auch direkt übergeben: abgelehnt, nichts angelegt, nicht vermerkt
        var (ok, nein) = StundenplanAenderungen.Uebernehmen(u.D, new[] { StundenplanAenderungen.Zeile(u.D, b) }, "test");
        Assert.Empty(ok);
        Assert.Contains(nein, x => x.Id == b.Id && x.Grund.Contains("Reservierung"));
        // automatischer Abgleich: bleibt auf dem Server (weder übernommen noch abgelehnt)
        var (ok2, nein2) = UntPlanWebExport.Uebernehmen(u.D, new[] { b });
        Assert.DoesNotContain(b.Id, ok2);
        Assert.DoesNotContain(b.Id, nein2);
        Assert.Equal(n, u.D.Vertretungen.Count);
        Assert.DoesNotContain(u.D.Einstellungen.Portal.StplAenderungen, e => e.Id == b.Id);
        // bestätigt: wird angeboten und übernommen
        var bestaetigt = b with { Reserviert = false };
        Assert.Single(Analysieren(u, false, bestaetigt));
        (ok, _) = Dialog(u, bestaetigt);
        Assert.Equal(new[] { b.Id }, ok);
    }

    [Fact]
    public void Aktivitaet_traegt_Web_Benutzer_im_Text_und_ist_am_Desktop_geschuetzt()
    {
        var u = Aufbauen();
        var raum = FreierRaum(u, u.FreieStunde);
        var fach = u.D.Faecher[0];
        var b = Buchung("buchung-56", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, fach.Kurzname);
        Dialog(u, b);
        var v = Assert.Single(u.D.Vertretungen, x => x.WebId == b.Id);
        Assert.Equal("[admin]: Neue Aktivität", v.Text);
        Assert.True(StundenplanAenderungen.AusWebGeschuetzt(v));
        Assert.Equal($"Vertretung aus UntPlanWeb, Änderung nicht möglich. Vtr-Nr. {v.Id} ({u.Tag.Day}.{u.Tag.Month}/{u.FreieStunde}): {u.FreierLehrer.Kurzname}, {fach.Kurzname}",
            StundenplanAenderungen.SchutzHinweis(u.D, v));
        Assert.Equal("Neue Aktivität", StundenplanAenderungen.OhneWebBenutzer(v.Text));
        Assert.Equal("", StundenplanAenderungen.WebText("admin", " "));
        // Storno findet die Buchung auch ohne Kennung über den Text (ältere Übernahme)
        v.WebId = "";
        Dialog(u, Storno(b) with { BezugId = null, Id = "storno-alt" });
        Assert.DoesNotContain(v, u.D.Vertretungen);
    }

    [Fact]
    public void Raumaenderung_ist_geschuetzt_Klausurzeilen_und_offene_Stunden_nicht()
    {
        var u = Aufbauen();
        var b = Buchung("buchung-9", u, u.Lehrer.Kurzname, u.Stunde.Stunde, u.Frei.Kurzname, titel: "Raumbuchung", unterricht: u.Stunde.Unterricht!.Id);
        Dialog(u, b);
        var rv = Assert.Single(u.D.Vertretungen, x => x.WebId == b.Id);
        Assert.Equal(VertretungsArt.Raumvertretung, rv.Art);
        Assert.Equal("", rv.Text);
        Assert.True(StundenplanAenderungen.AusWebGeschuetzt(rv));
        // offen gewordene Zeile (Lehrkraft abwesend) muss vertreten werden können
        Assert.False(StundenplanAenderungen.AusWebGeschuetzt(new Vertretung { WebId = b.Id, Art = VertretungsArt.Vertretung }));
        // Prüfung aus dem Web: Aufsicht und Raum bleiben am Desktop änderbar
        var klasse = u.D.Klassen.First(k => k.Id == u.Stunde.KlassenIds[0]);
        Dialog(u, new WebRueckmeldung
        {
            Id = "p1", Typ = WebRueckmeldungsTypen.Klausur, Lehrer = u.Lehrer.Kurzname, Von = u.Datum, StundeVon = u.Stunde.Stunde, StundeBis = u.Stunde.Stunde,
            Klassen = { klasse.Kurzname }, Raeume = { u.Frei.Kurzname }, Titel = "Mathe Klausur",
        });
        Assert.Contains(u.D.Vertretungen, x => x.KlausurId.HasValue);
        Assert.All(u.D.Vertretungen.Where(x => x.KlausurId.HasValue), x => Assert.False(StundenplanAenderungen.AusWebGeschuetzt(x)));
    }

    [Fact]
    public void Fehlerspalte_nennt_Storno_ohne_Gegenstueck_und_nicht_verfuegbare_Lehrkraft()
    {
        var u = Aufbauen();
        var raum = FreierRaum(u, u.FreieStunde);
        var ohne = Storno(Buchung("buchung-77", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname));
        var z = Assert.Single(Analysieren(u, false, ohne));
        Assert.Null(z.Fehler);
        Assert.Equal("Keine korrespondierende Vertretung", z.Problem);
        // Gegenstück vorhanden: kein Problem
        var b = Buchung("buchung-78", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname);
        Dialog(u, b);
        Assert.Null(Assert.Single(Analysieren(u, false, Storno(b))).Problem);
        // Aktivität einer Lehrkraft, die in der Stunde unterrichtet
        var belegt = Buchung("buchung-79", u, u.Lehrer.Kurzname, u.Stunde.Stunde, u.Frei.Kurzname, u.D.Faecher.First(f => f.Id != u.Stunde.FachId).Kurzname) with
        {
            Klassen = new() { u.D.Klassen.First(k => !u.Stunde.KlassenIds.Contains(k.Id)).Kurzname },
        };
        var zb = Assert.Single(Analysieren(u, false, belegt));
        Assert.Equal(StplAenderungsArt.Aktivitaet, zb.Art);
        Assert.StartsWith("Lehrkraft nicht verfügbar", zb.Problem);
        // abwesende Lehrkraft
        u.D.Abwesenheiten.Add(new Abwesenheit { Id = u.D.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = u.FreierLehrer.Id, Von = u.Tag, Bis = u.Tag });
        var weg = Buchung("buchung-80", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname);
        Assert.Equal($"Lehrkraft nicht verfügbar: {u.FreierLehrer.Kurzname} abwesend", Assert.Single(Analysieren(u, false, weg)).Problem);
    }

    [Fact]
    public void Im_Web_loeschen_entfernt_entstandene_Vertretungen_und_vermerkt_die_Loeschung()
    {
        var u = Aufbauen();
        var vorher = Plan(u);
        var raum = FreierRaum(u, u.FreieStunde);
        var akt = Buchung("buchung-1", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname);
        var rae = Buchung("buchung-2", u, u.Lehrer.Kurzname, u.Stunde.Stunde, u.Frei.Kurzname, titel: "Raumbuchung", unterricht: u.Stunde.Unterricht!.Id);
        var offen = Buchung("buchung-3", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname, titel: "Theater-AG");
        Dialog(u, akt, rae);
        Assert.NotEqual(vorher, Plan(u));

        // bereits übernommene (bei angezeigten erledigten Änderungen) und eine noch offene Änderung im Web löschen
        var zeilen = Analysieren(u, true, akt, rae, offen);
        Assert.Equal(3, zeilen.Count);
        var hinweise = StundenplanAenderungen.ImWebLoeschen(u.D, zeilen, "test");
        Assert.Contains($"Die Raumänderung {u.Frei.Kurzname} ({u.Tag:dd.MM.yyyy}) wurde im Web gelöscht.", hinweise);
        Assert.Contains($"Die Aktivität „Neue Aktivität“ ({u.Tag:dd.MM.yyyy}) wurde im Web gelöscht.", hinweise);
        Assert.Contains($"Die Aktivität „Theater-AG“ ({u.Tag:dd.MM.yyyy}) wurde im Web gelöscht.", hinweise);
        Assert.DoesNotContain(u.D.Vertretungen, v => v.WebId is "buchung-1" or "buchung-2" or "buchung-3");
        Assert.Equal(vorher, Plan(u));

        // nicht erneut angeboten; mit erledigten als „gelöscht“
        Assert.Empty(Analysieren(u, false, akt, rae, offen));
        var erledigt = Analysieren(u, true, akt, rae, offen);
        Assert.All(erledigt, z => { Assert.True(z.Geloescht); Assert.Equal("gelöscht", z.StatusText); });
        Assert.Empty(StundenplanAenderungen.Uebernehmen(u.D, zeilen, "test").Uebernommen);
        // zweites Löschen: nichts mehr zu tun
        Assert.Empty(StundenplanAenderungen.ImWebLoeschen(u.D, zeilen, "test"));
    }

    [Fact]
    public void Im_Web_loeschen_einer_Pruefung_entfernt_Pruefung_und_Entfaelle()
    {
        var u = Aufbauen();
        var vorher = Plan(u);
        var klasse = u.D.Klassen.First(k => k.Id == u.Stunde.KlassenIds[0]);
        var p = new WebRueckmeldung
        {
            Id = "klausur-5", Typ = WebRueckmeldungsTypen.Klausur, Absender = "admin", Lehrer = u.Lehrer.Kurzname, Von = u.Datum, StundeVon = u.Stunde.Stunde,
            StundeBis = u.Stunde.Stunde, Klassen = { klasse.Kurzname }, Raeume = { u.Frei.Kurzname }, Titel = "Mathe Klausur",
        };
        Dialog(u, p);
        Assert.Single(u.D.Klausuren);
        Assert.Contains(u.D.Vertretungen, v => v.KlausurId.HasValue);
        var hinweis = Assert.Single(StundenplanAenderungen.ImWebLoeschen(u.D, Analysieren(u, true, p), "test"));
        Assert.Equal($"Die Prüfung „Mathe Klausur“ ({u.Tag:dd.MM.yyyy}) wurde im Web gelöscht.", hinweis);
        Assert.Empty(u.D.Klausuren);
        Assert.DoesNotContain(u.D.Vertretungen, v => v.KlausurId.HasValue);
        Assert.Equal(vorher, Plan(u));
    }

    [Fact]
    public void Storno_im_Web_stellt_den_urspruenglichen_Zustand_wieder_her()
    {
        var u = Aufbauen();
        var vorher = Plan(u);
        var anzahl = u.D.Vertretungen.Count;
        var raum = FreierRaum(u, u.FreieStunde);
        var akt = Buchung("buchung-21", u, u.FreierLehrer.Kurzname, u.FreieStunde, raum.Kurzname, u.D.Faecher[0].Kurzname);
        var rae = Buchung("buchung-22", u, u.Lehrer.Kurzname, u.Stunde.Stunde, u.Frei.Kurzname, titel: "Raumbuchung", unterricht: u.Stunde.Unterricht!.Id);
        var (ok, nein) = Dialog(u, akt, rae);
        Assert.Equal(2, ok.Count);
        Assert.Empty(nein);
        Assert.NotEqual(vorher, Plan(u));

        (ok, nein) = Dialog(u, Storno(akt), Storno(rae));
        Assert.Equal(2, ok.Count);
        Assert.Empty(nein);
        Assert.Equal(vorher, Plan(u));
        Assert.Equal(anzahl, u.D.Vertretungen.Count);

        // mit erledigten: übernommene Stornierungen (rot hinterlegt) erkennbar
        var erledigt = Analysieren(u, true, akt, rae, Storno(akt), Storno(rae));
        Assert.Equal(2, erledigt.Count(z => z.IstStorno && z.Uebernommen == true));
        Assert.Equal(2, erledigt.Count(z => !z.IstStorno && z.Uebernommen == true));
        Assert.All(erledigt, z => Assert.Null(z.Problem));
    }
}
