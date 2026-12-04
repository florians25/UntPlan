using System.Text.Json;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;
using Xunit.Abstractions;

namespace UntPlan.Core.Tests;

/// <summary>
/// Ende-zu-Ende-Szenarien der Vertretungsplanung: eine zufällige, aber feste Folge typischer Planungsschritte (Absenzen anlegen, verlängern,
/// verkürzen, löschen; Klassen- und Raumabsenzen; Vertretung zuweisen und entfernen; Entfall; Verlegung; Veranstaltung; Klausur samt
/// Absage) über zwei Wochen. Nach jedem Schritt gelten die Datenregeln: kein Fehler, erneuter Abgleich ändert nichts, keine Lehrkraft
/// zweimal in derselben Stunde, keine doppelten Zeilen, Rückgängig und Wiederholen stellen den Stand exakt her, Speichern und Laden
/// verlieren nichts, Export und Vertretungsliste laufen fehlerfrei.
/// </summary>
public class EndeZuEndeTests
{
    private readonly ITestOutputHelper _o;
    public EndeZuEndeTests(ITestOutputHelper o) { _o = o; }

    private static string Json(Schuldatei d) => JsonSerializer.Serialize(d, Dokument.JsonOptionen);

    private static List<string> Regeln(Schuldatei d, DateOnly von, DateOnly bis)
    {
        var res = new List<string>();
        for (var t = von; t <= bis; t = t.AddDays(1))
        {
            if (!Kalender.IstUnterrichtstag(d, t)) continue;
            var tp = Tagesplan.Berechnen(d, t);
            foreach (var g in tp.Eintraege.Where(e => e.Findetstatt && !tp.IstBereitschaft(e) && e.Vertretung?.Mitbetreuung != true
                         && e.Vertretung?.Art is not (VertretungsArt.Betreuung or VertretungsArt.Klausur or VertretungsArt.Veranstaltung or VertretungsArt.Pausenaufsicht))
                         .SelectMany(e => e.LehrerIds.Select(l => (l, e))).GroupBy(x => (x.l, x.e.Stunde)))
            {
                var unterrichte = g.Select(x => x.e.Unterricht?.Id ?? x.e.Vertretung?.UnterrichtId ?? -x.e.Vertretung?.Id ?? 0).Distinct().ToList();
                // zwei Sondereinsätze derselben Lehrkraft legt die Planung bewusst an (Kollision bleibt sichtbar)
                if (g.Count(x => x.e.Vertretung?.Art is VertretungsArt.Sondereinsatz or VertretungsArt.SondereinsatzVormerkung) > 1) continue;
                if (unterrichte.Count > 1 && g.All(x => x.e.Vertretung is null || x.e.Vertretung.Art != VertretungsArt.Lehrertausch))
                    res.Add($"{t:dd.MM.} {g.Key.Stunde}. Std.: Lehrkraft {d.Lehrer.First(l => l.Id == g.Key.l).Kurzname} doppelt ({string.Join(",", g.Select(x => x.e.Vertretung?.Art.ToString() ?? "regulär"))})");
            }
            foreach (var g in d.Vertretungen.Where(v => v.Datum == t && v.UnterrichtId.HasValue
                         && v.Art is not (VertretungsArt.Verlegung or VertretungsArt.Sondereinsatz or VertretungsArt.SondereinsatzVormerkung or VertretungsArt.Pausenaufsicht or VertretungsArt.Veranstaltung)
                         && !(v.Art == VertretungsArt.Klausur && v.UnterrichtId is null))
                         .GroupBy(v => (v.UnterrichtId, v.ZeilenIndex, v.Stunde, v.Art == VertretungsArt.Klausur)).Where(g => g.Count() > 1))
                res.Add($"{t:dd.MM.} {g.Key.Stunde}. Std.: U{g.Key.UnterrichtId}/{g.Key.ZeilenIndex} {g.Count()} Zeilen ({string.Join(",", g.Select(v => v.Art))})");
        }
        if (d.Vertretungen.GroupBy(v => v.Id).Any(g => g.Count() > 1)) res.Add("doppelte Vertretungsnummer");
        return res;
    }

    /// <summary>
    /// Druck und Vertretungsformate: Druckliste (ohne „nicht drucken“) ist Teil der vollständigen Liste, offene Stunden stehen mit „???“
    /// im Druck und umgekehrt, zugewiesene Vertreter stehen in ihrer Zeile; HTML-Aushang (Schüler, Lehrer, Monitor) und Kalender der
    /// Lehrkräfte laufen fehlerfrei und nennen keine Lehrkraft zweimal in derselben Stunde.
    /// </summary>
    private static List<string> Druckregeln(Schuldatei d, IReadOnlyList<DateOnly> tage)
    {
        var res = new List<string>();
        var ix = new DatenIndex(d);
        foreach (var t in tage)
        {
            var alle = Vertretungsplan.Zeilen(d, t, true);
            var druck = Vertretungsplan.Zeilen(d, t);
            var alleIds = alle.Select(z => z.Id).ToHashSet();
            foreach (var z in druck.Where(z => !alleIds.Contains(z.Id))) res.Add($"{t:dd.MM.} Zeile {z.Id} nur im Druck");
            var nachId = alle.GroupBy(z => z.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (var v in Vertretungen.Am(d, t).Where(v => v.Art != VertretungsArt.Veranstaltung))
            {
                if (!nachId.TryGetValue(v.Id, out var z)) { res.Add($"{t:dd.MM.} {v.Stunde}. Std.: Vertretung {v.Id} ({v.Art}) fehlt in der Liste"); continue; }
                if (v.Offen && !v.IstEntfall && v.Art != VertretungsArt.Vormerkung && z.Vertreter != "???")
                    res.Add($"{t:dd.MM.} {v.Stunde}. Std.: offene Vertretung {v.Id} ({v.Art}) druckt Vertreter „{z.Vertreter}“");
                if (z.Vertreter == "???" && !v.Offen)
                    res.Add($"{t:dd.MM.} {v.Stunde}. Std.: Vertretung {v.Id} ({v.Art}, Vertreter {ix.KLehrer(v.VertreterId)}) druckt „???“ L={ix.KLehrer(v.LehrerId)} U={v.UnterrichtId} Q={v.Quelle} Vid={v.VerlegungsId} von={v.VonDatum}/{v.VonStunde} abw={(v.LehrerId is int ll && Absenzen.LehrerAbwesend(d, ll, t, v.Stunde))} kl={ix.KKlassen(v.KlassenIds)}");
                if (v.VertreterId is int l && !v.IstEntfall && v.Art != VertretungsArt.Vormerkung && z.Vertreter != ix.KLehrer(l))
                    res.Add($"{t:dd.MM.} {v.Stunde}. Std.: Vertretung {v.Id} ({v.Art}) druckt Vertreter „{z.Vertreter}“ statt {ix.KLehrer(l)}");
            }
        }
        Export.VertretungsplanHtml(d, tage, false);
        Export.VertretungsplanHtml(d, tage, true);
        Export.VertretungsplanHtml(d, tage.Take(1), false, true);
        foreach (var l in d.Vertretungen.Where(v => v.VertreterId.HasValue).Select(v => v.VertreterId!.Value).Distinct())
        {
            var ical = Export.ICal(d, l, tage[0], tage[^1]);
            var doppelt = System.Text.RegularExpressions.Regex.Matches(ical, "DTSTART;TZID=Europe/Berlin:(\\d+T\\d+)").Select(m => m.Groups[1].Value)
                .GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            foreach (var x in doppelt) res.Add($"Kalender {ix.KLehrer(l)}: zwei Termine am {x} " + System.Text.RegularExpressions.Regex.Matches(ical, "DTSTART;TZID=Europe/Berlin:" + x + "\\r\\nDTEND[^\\r]*\\r\\nSUMMARY:([^\\r]*)").Select(m => m.Groups[1].Value).Aggregate("", (a, b) => a + " | " + b));
        }
        return res;
    }

    /// <summary>Schuljahr ändern wie im Dialog „Schuldaten“ (eine Änderung).</summary>
    private static void SchuljahrSetzen(Schuldatei d, DateOnly von, DateOnly bis)
    {
        var e = JsonSerializer.Deserialize<Einstellungen>(JsonSerializer.Serialize(d.Einstellungen, Dokument.JsonOptionen), Dokument.JsonOptionen)!;
        e.SchuljahrVon = von;
        e.SchuljahrBis = bis;
        var (altVon, altBis) = (d.Einstellungen.SchuljahrVon, d.Einstellungen.SchuljahrBis);
        d.Einstellungen = e;
        Vertretungen.NachSchuljahraenderung(d, altVon, altBis);
    }

    public static IEnumerable<object[]> Mehr() => Enumerable.Range(17, 16).Select(i => new object[] { i });

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(16)]
    [MemberData(nameof(Mehr))]
    public void Zufaellige_Planungsfolge_haelt_alle_Regeln(int seed)
    {
        var d0 = Testdaten.Verplant();
        // wie eine geladene Datei (beim Laden ergänzte Schülergruppen sind schon da)
        Schuelergruppen.Ergaenzen(d0);
        var doc = new Dokument(d0);
        var r = new Random(seed);
        var von = Testdaten.Unterrichtstag(d0);
        var bis = von.AddDays(13);
        var tage = Enumerable.Range(0, 14).Select(i => von.AddDays(i)).Where(t => Kalender.IstUnterrichtstag(d0, t)).ToList();
        var fehler = new List<string>();
        var schuljahrBis = d0.Einstellungen.SchuljahrBis;
        for (var schritt = 0; schritt < 120; schritt++)
        {
            var d = doc.Daten;
            var tag = tage[r.Next(tage.Count)];
            var art = r.Next(29);
            // nach einem Schuljahreswechsel wird nur an Unterrichtstagen des (neuen) Schuljahres geplant
            if (art != 28 && !Kalender.IstUnterrichtstag(d, tag)) continue;
            var name = "";
            Action<Schuldatei>? aktion = null;
            switch (art)
            {
                case 0 or 1:
                {
                    var l = d.Lehrer[r.Next(d.Lehrer.Count)];
                    var dauer = r.Next(0, 7);
                    var teil = r.Next(3) == 0;
                    var sv = teil ? r.Next(1, 5) : 1;
                    name = $"Absenz {l.Kurzname} {tag:dd.MM.}+{dauer}{(teil ? $" ab {sv}." : "")}";
                    aktion = x => AbsenzVerwaltung.Speichern(x, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = l.Id, Von = tag, Bis = tag.AddDays(dauer), StundeVon = sv, StundeBis = teil ? sv + 1 : 99 } }, Array.Empty<Abwesenheit>());
                    break;
                }
                case 2 when d.Abwesenheiten.Count > 0:
                {
                    var a = d.Abwesenheiten[r.Next(d.Abwesenheiten.Count)];
                    var verlaengern = r.Next(2) == 0;
                    name = $"Absenz {a.Id} {(verlaengern ? "verlängern" : "verkürzen")}";
                    aktion = x =>
                    {
                        var alt = x.Abwesenheiten.First(y => y.Id == a.Id);
                        var neu = JsonSerializer.Deserialize<Abwesenheit>(JsonSerializer.Serialize(alt, Dokument.JsonOptionen), Dokument.JsonOptionen)!;
                        neu.Bis = verlaengern ? neu.Bis.AddDays(2) : (neu.Bis > neu.Von ? neu.Bis.AddDays(-1) : neu.Bis);
                        AbsenzVerwaltung.Speichern(x, new[] { neu }, new[] { alt });
                    };
                    break;
                }
                case 3 when d.Abwesenheiten.Count > 0:
                {
                    var a = d.Abwesenheiten[r.Next(d.Abwesenheiten.Count)];
                    name = $"Absenz {a.Id} löschen";
                    aktion = x => AbsenzVerwaltung.Speichern(x, Array.Empty<Abwesenheit>(), new[] { x.Abwesenheiten.First(y => y.Id == a.Id) });
                    break;
                }
                case 4 or 5:
                {
                    var offen = d.Vertretungen.Where(v => v.Offen && v.Art != VertretungsArt.Pausenaufsicht).ToList();
                    if (offen.Count == 0) continue;
                    var v = offen[r.Next(offen.Count)];
                    var k = VertretungsVorschlag.Berechnen(d, v).FirstOrDefault();
                    if (k is null) continue;
                    name = $"Vertretung {v.Id} an {k.Lehrer.Kurzname}";
                    aktion = x => Vertretungen.VertreterSetzen(x, x.Vertretungen.First(y => y.Id == v.Id), k.Lehrer.Id);
                    break;
                }
                case 6:
                {
                    var besetzt = d.Vertretungen.Where(v => v.VertreterId.HasValue && v.Bearbeitet && v.Art is VertretungsArt.Vertretung or VertretungsArt.Lehrertausch or VertretungsArt.StattVertretung).ToList();
                    if (besetzt.Count == 0) continue;
                    var v = besetzt[r.Next(besetzt.Count)];
                    name = $"Vertreter {v.Id} entfernen";
                    aktion = x => Vertretungen.VertreterSetzen(x, x.Vertretungen.First(y => y.Id == v.Id), null);
                    break;
                }
                case 7:
                {
                    var offen = d.Vertretungen.Where(v => v.Offen && v.Art == VertretungsArt.Vertretung).ToList();
                    if (offen.Count == 0) continue;
                    var v = offen[r.Next(offen.Count)];
                    name = $"Entfall {v.Id}";
                    aktion = x => Vertretungen.EntfallUmschalten(x, x.Vertretungen.First(y => y.Id == v.Id));
                    break;
                }
                case 8:
                {
                    var kl = d.Klassen[r.Next(d.Klassen.Count)];
                    name = $"Klassenabsenz {kl.Kurzname} {tag:dd.MM.}";
                    aktion = x => AbsenzVerwaltung.Speichern(x, new[] { new Abwesenheit { Art = AbwesenheitsArt.Klasse, ElementId = kl.Id, Von = tag, Bis = tag, StundeVon = r.Next(1, 4), StundeBis = 99 } }, Array.Empty<Abwesenheit>());
                    break;
                }
                case 9:
                {
                    var raum = d.Raeume[r.Next(d.Raeume.Count)];
                    name = $"Raumabsenz {raum.Kurzname} {tag:dd.MM.}";
                    aktion = x => AbsenzVerwaltung.Speichern(x, new[] { new Abwesenheit { Art = AbwesenheitsArt.Raum, ElementId = raum.Id, Von = tag, Bis = tag, StundeVon = 1, StundeBis = 99 } }, Array.Empty<Abwesenheit>());
                    break;
                }
                case 10:
                {
                    var regel = Tagesplan.Regulaer(d, tag).Where(x => x.LehrerId.HasValue && x.KlassenIds.Count > 0).ToList();
                    if (regel.Count == 0) continue;
                    var rs = regel[r.Next(regel.Count)];
                    var mitAbsage = r.Next(3) == 0;
                    name = $"Klausur U{rs.Unterricht.Id} {tag:dd.MM.} {rs.Stunde}.{(mitAbsage ? " krank+Absage" : "")}";
                    aktion = x =>
                    {
                        var k = new Klausur { Id = x.NeueId(), Name = "Arbeit", Datum = tag, StundeVon = rs.Stunde, StundeBis = rs.Stunde, KlassenIds = rs.KlassenIds.ToList(), LehrerIds = { rs.LehrerId!.Value } };
                        x.Klausuren.Add(k);
                        Vertretungen.Aktualisieren(x, tag);
                        if (!mitAbsage) return;
                        AbsenzVerwaltung.Speichern(x, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = rs.LehrerId!.Value, Von = tag, Bis = tag, StundeVon = 1, StundeBis = 99 } }, Array.Empty<Abwesenheit>());
                        if (x.Klausuren.FirstOrDefault(y => y.Id == k.Id) is { } kk && x.Vertretungen.Any(v => v.KlausurId == kk.Id && Klausurabsage.IstOffeneAufsicht(v))) Klausurabsage.Absagen(x, kk);
                    };
                    break;
                }
                case 12:
                {
                    var tp = Tagesplan.Berechnen(d, tag);
                    var e = tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null).ToList();
                    if (e.Count < 2) continue;
                    var q = e[r.Next(e.Count)];
                    var ziel = tage[r.Next(tage.Count)];
                    var zs = r.Next(1, d.Zeitraster.StundenProTag + 1);
                    var a = Tagesverlegung.Analysieren(d, tag, q.Stunde, q.Regel!.Unterricht.Id, q.Regel.ZeilenIndex, 1, ziel, zs);
                    if (!a.TauschMoeglich || !Kalender.IstUnterrichtstag(d, ziel)) continue;
                    name = $"Tausch U{q.Regel.Unterricht.Id} {tag:dd.MM.} {q.Stunde}. mit {ziel:dd.MM.} {zs}.";
                    aktion = x => Tagesverlegung.Ausfuehren(x, Tagesverlegung.Analysieren(x, tag, q.Stunde, q.Regel.Unterricht.Id, q.Regel.ZeilenIndex, 1, ziel, zs), VerlegeModus.Tauschen);
                    break;
                }
                case 13:
                {
                    var verlegt = d.Vertretungen.Where(v => Verlegungsaufhebung.IstVerlegung(d, v)).ToList();
                    if (verlegt.Count == 0) continue;
                    var v = verlegt[r.Next(verlegt.Count)];
                    name = $"Verlegung {v.Id} aufheben";
                    aktion = x => Verlegungsaufhebung.Aufheben(x, x.Vertretungen.First(y => y.Id == v.Id));
                    break;
                }
                case 14:
                {
                    var zeilen = d.Vertretungen.Where(v => v.UnterrichtId.HasValue && !v.IstEntfall && v.Art is VertretungsArt.Vertretung or VertretungsArt.Raumvertretung or VertretungsArt.StattVertretung).ToList();
                    if (zeilen.Count == 0) continue;
                    var v = zeilen[r.Next(zeilen.Count)];
                    var raum = Raumvertretungen.MoeglicheRaeume(d, v, false, false).FirstOrDefault();
                    if (raum is null) continue;
                    name = $"Raum für {v.Id}";
                    aktion = x => Raumvertretungen.Zuordnen(x, x.Vertretungen.First(y => y.Id == v.Id), raum.Raum.Id, false, RaumKollisionsLoesung.MitKollision);
                    break;
                }
                case 15:
                {
                    var kl = d.Klassen[r.Next(d.Klassen.Count)];
                    var l = d.Lehrer[r.Next(d.Lehrer.Count)];
                    var s0 = r.Next(1, 6);
                    name = $"Sondereinsatz {kl.Kurzname} {l.Kurzname} {tag:dd.MM.} {s0}.";
                    aktion = x => Vertretungen.Sondereinsatz(x, tag, s0, s0, new[] { kl.Id }, new[] { l.Id }, null, null, "Projekt");
                    break;
                }
                case 16:
                {
                    var kl = d.Klassen[r.Next(d.Klassen.Count)];
                    var l = d.Lehrer[r.Next(d.Lehrer.Count)];
                    name = $"Veranstaltung {kl.Kurzname}/{l.Kurzname} {tag:dd.MM.}";
                    aktion = x =>
                    {
                        x.Veranstaltungen.Add(new Veranstaltung { Id = x.NeueId(), Von = tag, Bis = tag, StundeVon = 2, StundeBis = 4, KlassenIds = { kl.Id }, LehrerIds = { l.Id }, Text = "Ausflug" });
                        Vertretungen.Aktualisieren(x, tag);
                    };
                    break;
                }
                case 17:
                {
                    var se = d.Vertretungen.Where(v => v.Art == VertretungsArt.Sondereinsatz).ToList();
                    if (se.Count == 0) continue;
                    var v = se[r.Next(se.Count)];
                    name = $"Sondereinsatz {v.Id} löschen";
                    aktion = x => Verlegungsaufhebung.SondereinsaetzeLoeschen(x, new[] { v.Id });
                    break;
                }
                case 18:
                {
                    if (d.Veranstaltungen.Count == 0) continue;
                    var va = d.Veranstaltungen[r.Next(d.Veranstaltungen.Count)];
                    name = $"Veranstaltung {va.Id} löschen";
                    aktion = x => { x.Veranstaltungen.RemoveAll(y => y.Id == va.Id); Vertretungen.Aktualisieren(x, va.Von); };
                    break;
                }
                case 19:
                {
                    if (d.Klausuren.Count == 0) continue;
                    var k = d.Klausuren[r.Next(d.Klausuren.Count)];
                    name = $"Klausur {k.Id} löschen";
                    aktion = x =>
                    {
                        var kk = x.Klausuren.First(y => y.Id == k.Id);
                        x.Klausuren.Remove(kk);
                        StundenplanAenderungen.KlausurZeilenEntfernen(x, kk);
                        Vertretungen.Aktualisieren(x, kk.Datum);
                    };
                    break;
                }
                case 20:
                {
                    var tp = Tagesplan.Berechnen(d, tag);
                    var e = tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null).ToList();
                    if (e.Count == 0) continue;
                    var q = e[r.Next(e.Count)];
                    var (start, laenge) = Tagesverlegung.Blockumfang(tp, q.Stunde, 1, q.Regel!.Unterricht.Id, q.Regel.ZeilenIndex);
                    if (laenge < 2) continue;
                    var ziel = tage[r.Next(tage.Count)];
                    var zs = r.Next(1, d.Zeitraster.StundenProTag - laenge + 2);
                    var a = Tagesverlegung.Analysieren(d, tag, start, q.Regel.Unterricht.Id, q.Regel.ZeilenIndex, laenge, ziel, zs);
                    if (a.Kollision || a.LehrerAbwesend || (tag == ziel && start == zs) || !Kalender.IstUnterrichtstag(d, ziel)) continue;
                    name = $"Block U{q.Regel.Unterricht.Id} {tag:dd.MM.} {start}.+{laenge} nach {ziel:dd.MM.} {zs}.";
                    aktion = x => Tagesverlegung.Ausfuehren(x, Tagesverlegung.Analysieren(x, tag, start, q.Regel.Unterricht.Id, q.Regel.ZeilenIndex, laenge, ziel, zs), VerlegeModus.Verlegen);
                    break;
                }
                case 21:
                {
                    // Prüfung aus UntPlanWeb (wie von der Simulation gemeldet), für eine Klasse der Stunde
                    var regel = Tagesplan.Regulaer(d, tag).Where(x => x.LehrerId.HasValue && x.KlassenIds.Count > 0).ToList();
                    if (regel.Count == 0) continue;
                    var rs = regel[r.Next(regel.Count)];
                    var ix = new DatenIndex(d);
                    var m = new UntPlan.Web.Contracts.WebRueckmeldung
                    {
                        Id = $"W{schritt}", Typ = UntPlan.Web.Contracts.WebRueckmeldungsTypen.Klausur, Lehrer = ix.KLehrer(rs.LehrerId), Von = tag.ToString("yyyy-MM-dd"),
                        StundeVon = rs.Stunde, StundeBis = rs.Stunde, Klassen = { ix.K(ElementTyp.Klasse, rs.KlassenIds[0]) }, Titel = "Klassenarbeit", Erstellt = new DateTime(2026, 9, 1),
                    };
                    name = $"Web-Klausur {m.Klassen[0]} {tag:dd.MM.} {rs.Stunde}.";
                    aktion = x => UntPlanWebExport.Uebernehmen(x, new[] { m });
                    break;
                }
                case 22:
                {
                    // Pausenaufsicht einer abwesenden Lehrkraft vertreten (erste freie Lehrkraft laut Vorschlag)
                    var pa = d.Vertretungen.Where(v => v.Art == VertretungsArt.Pausenaufsicht && v.VertreterId is null).ToList();
                    if (pa.Count == 0) continue;
                    var v = pa[r.Next(pa.Count)];
                    var tp = Tagesplan.Berechnen(d, v.Datum);
                    var frei = d.Lehrer.FirstOrDefault(l => l.Id != v.LehrerId && !Absenzen.LehrerAbwesend(d, l.Id, v.Datum, v.Stunde)
                        && Vertretungen.LehrerBelegt(d, tp, l.Id, v.Stunde, v) is null && Vertretungen.LehrerBelegt(d, tp, l.Id, v.Stunde + 1, v) is null);
                    if (frei is null) continue;
                    name = $"Pausenaufsicht {v.Id} an {frei.Kurzname}";
                    aktion = x => Vertretungen.VertreterSetzen(x, x.Vertretungen.First(y => y.Id == v.Id), frei.Id);
                    break;
                }
                case 23:
                {
                    // Vertretung bevorzugt durch eine Lehrkraft mit Bereitschaft
                    var offen = d.Vertretungen.Where(v => v.Offen && v.Art == VertretungsArt.Vertretung).ToList();
                    if (offen.Count == 0) continue;
                    var v = offen[r.Next(offen.Count)];
                    if (VertretungsVorschlag.Berechnen(d, v).FirstOrDefault(k => k.Bereitschaft) is not { } k) continue;
                    name = $"Bereitschaft {k.Lehrer.Kurzname} vertritt {v.Id}";
                    aktion = x => Vertretungen.VertreterSetzen(x, x.Vertretungen.First(y => y.Id == v.Id), k.Lehrer.Id);
                    break;
                }
                case 24:
                {
                    // Krankmeldung aus UntPlanWeb
                    var l = d.Lehrer[r.Next(d.Lehrer.Count)];
                    var m = new UntPlan.Web.Contracts.WebRueckmeldung
                    {
                        Id = $"A{schritt}", Typ = UntPlan.Web.Contracts.WebRueckmeldungsTypen.Absenz, Lehrer = l.Kurzname, Absender = l.Kurzname,
                        Von = tag.ToString("yyyy-MM-dd"), Bis = tag.AddDays(r.Next(3)).ToString("yyyy-MM-dd"), Grund = "Krankheit", Erstellt = new DateTime(2026, 9, 1),
                    };
                    name = $"Web-Krankmeldung {l.Kurzname} {tag:dd.MM.}";
                    aktion = x => UntPlanWebExport.Uebernehmen(x, new[] { m });
                    break;
                }
                case 25:
                {
                    // Raumbuchung bzw. Raumänderung aus UntPlanWeb (Simulation): freier Raum in einer Unterrichtsstunde der Lehrkraft
                    var tp = Tagesplan.Berechnen(d, tag);
                    var e = tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.LehrerIds.Count == 1).ToList();
                    if (e.Count == 0) continue;
                    var q = e[r.Next(e.Count)];
                    var raum = d.Raeume.FirstOrDefault(rr => !tp.Stunde(q.Stunde).Any(x => x.Findetstatt && x.RaumIds.Contains(rr.Id)));
                    if (raum is null) continue;
                    var ix = new DatenIndex(d);
                    var m = new UntPlan.Web.Contracts.WebRueckmeldung
                    {
                        Id = $"B{schritt}", Typ = UntPlan.Web.Contracts.WebRueckmeldungsTypen.Raumbuchung, Lehrer = ix.KLehrer(q.LehrerIds[0]), Absender = ix.KLehrer(q.LehrerIds[0]),
                        Von = tag.ToString("yyyy-MM-dd"), StundeVon = q.Stunde, StundeBis = q.Stunde, Raum = raum.Kurzname, Klassen = q.KlassenIds.Select(k => ix.K(ElementTyp.Klasse, k)).ToList(),
                        Titel = "Raumänderung", Erstellt = new DateTime(2026, 9, 1),
                    };
                    name = $"Web-Raumbuchung {raum.Kurzname} {tag:dd.MM.} {q.Stunde}.";
                    aktion = x => UntPlanWebExport.Uebernehmen(x, new[] { m });
                    break;
                }
                case 27:
                {
                    // Schuljahreswechsel: Schuljahresende in den geplanten Zeitraum (Schuldaten), die Tage danach liegen außerhalb des Schuljahres
                    name = $"Schuljahresende {tag:dd.MM.}";
                    aktion = x => SchuljahrSetzen(x, x.Einstellungen.SchuljahrVon, tag);
                    break;
                }
                case 28 when d.Einstellungen.SchuljahrBis != schuljahrBis:
                {
                    name = "Schuljahresende zurück";
                    aktion = x => SchuljahrSetzen(x, x.Einstellungen.SchuljahrVon, schuljahrBis);
                    break;
                }
                case 26:
                {
                    // Prüfung aus UntPlanWeb mit eigenem Klausurraum
                    var regel = Tagesplan.Regulaer(d, tag).Where(x => x.LehrerId.HasValue && x.KlassenIds.Count > 0).ToList();
                    if (regel.Count == 0) continue;
                    var rs = regel[r.Next(regel.Count)];
                    var tp = Tagesplan.Berechnen(d, tag);
                    var raum = d.Raeume.FirstOrDefault(rr => !tp.Stunde(rs.Stunde).Any(x => x.Findetstatt && x.RaumIds.Contains(rr.Id)));
                    if (raum is null) continue;
                    var ix = new DatenIndex(d);
                    var m = new UntPlan.Web.Contracts.WebRueckmeldung
                    {
                        Id = $"K{schritt}", Typ = UntPlan.Web.Contracts.WebRueckmeldungsTypen.Klausur, Lehrer = ix.KLehrer(rs.LehrerId), Von = tag.ToString("yyyy-MM-dd"),
                        StundeVon = rs.Stunde, StundeBis = rs.Stunde, Klassen = { ix.K(ElementTyp.Klasse, rs.KlassenIds[0]) }, Raeume = { raum.Kurzname }, Titel = "Klausur", Erstellt = new DateTime(2026, 9, 1),
                    };
                    name = $"Web-Klausur mit Raum {raum.Kurzname} {tag:dd.MM.} {rs.Stunde}.";
                    aktion = x => UntPlanWebExport.Uebernehmen(x, new[] { m });
                    break;
                }
                default:
                {
                    var tp = Tagesplan.Berechnen(d, tag);
                    var e = tp.Eintraege.Where(x => x.Findetstatt && x.Regel != null && x.Vertretung is null).ToList();
                    if (e.Count == 0) continue;
                    var q = e[r.Next(e.Count)];
                    var ziel = tage[r.Next(tage.Count)];
                    var zs = r.Next(1, d.Zeitraster.StundenProTag + 1);
                    var a = Tagesverlegung.Analysieren(d, tag, q.Stunde, q.Regel!.Unterricht.Id, q.Regel.ZeilenIndex, 1, ziel, zs);
                    if (a.Kollision || a.LehrerAbwesend || (tag == ziel && q.Stunde == zs) || !Kalender.IstUnterrichtstag(d, ziel)) continue;
                    name = $"Verlegung U{q.Regel.Unterricht.Id} {tag:dd.MM.} {q.Stunde}. nach {ziel:dd.MM.} {zs}.";
                    aktion = x => Tagesverlegung.Ausfuehren(x, Tagesverlegung.Analysieren(x, tag, q.Stunde, q.Regel.Unterricht.Id, q.Regel.ZeilenIndex, 1, ziel, zs), VerlegeModus.Verlegen);
                    break;
                }
            }
            if (aktion is null) continue;
            var vorher = Json(doc.Daten);
            try { doc.Aendern(name, AenderungsArt.Vertretung, aktion); }
            catch (Exception ex) { fehler.Add($"{schritt} {name}: Ausnahme {ex.GetType().Name}: {ex.Message}"); continue; }
            var nachher = Json(doc.Daten);
            var dd = doc.Daten;
            foreach (var regel in Regeln(dd, von, bis)) fehler.Add($"{schritt} {name}: {regel}");
            // erneuter Abgleich ändert nichts
            var probe = Dokument.Klonen(dd);
            for (var t = von; t <= bis.AddDays(3); t = t.AddDays(1)) Vertretungen.Aktualisieren(probe, t);
            if (Json(probe) != nachher)
            {
                fehler.Add($"{schritt} {name}: erneuter Abgleich ändert die Daten ({Unterschied(nachher, Json(probe))})");
            }
            // Rückgängig und Wiederholen
            doc.Rueckgaengig();
            if (Json(doc.Daten) != vorher) fehler.Add($"{schritt} {name}: Rückgängig stellt den Stand nicht her");
            doc.Wiederholen();
            if (Json(doc.Daten) != nachher) fehler.Add($"{schritt} {name}: Wiederholen stellt den Stand nicht her");
            try
            {
                UntPlanWebExport.PaketErstellen(Dokument.Klonen(doc.Daten), von, new WebExportOptionen { TageZurueck = 0, TageVoraus = 14 });
                foreach (var t in tage) Vertretungsplan.Zeilen(doc.Daten, t);
                Zaehlung.Lehrer(doc.Daten, doc.Daten.Lehrer[0], von, bis);
                Vertretungsnachrichten.Erzeugen(doc.Daten, von, bis);
                foreach (var f in Druckregeln(doc.Daten, tage)) fehler.Add($"{schritt} {name}: Druck {f}");
            }
            catch (Exception ex) { fehler.Add($"{schritt} {name}: Ausgabe {ex.GetType().Name}: {ex.Message}"); }
            _o.WriteLine($"{schritt,2} {name}");
        }
        // Speichern und Laden
        var pfad = Path.Combine(Path.GetTempPath(), $"e2e_{seed}_{Guid.NewGuid():N}.untplan");
        try
        {
            doc.Speichern(pfad);
            var geladen = Dokument.Laden(pfad).Daten;
            if (Json(geladen) != Json(doc.Daten)) fehler.Add($"Laden: Daten verändert ({Unterschied(Json(doc.Daten), Json(geladen))})");
        }
        finally { File.Delete(pfad); File.Delete(pfad + ".bak"); }
        foreach (var f in fehler) _o.WriteLine("FEHLER " + f);
        Assert.Empty(fehler);
    }

    private static string Unterschied(string a, string b)
    {
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        return $"ab Zeichen {i}: …{a.Substring(Math.Max(0, i - 120), Math.Min(220, a.Length - Math.Max(0, i - 120)))}… statt …{b.Substring(Math.Max(0, i - 120), Math.Min(220, b.Length - Math.Max(0, i - 120)))}…".Replace("\n", " ").Replace("  ", "");
    }
}
