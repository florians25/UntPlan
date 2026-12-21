using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Optimierung;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Symbole der Stundenkarten (Verlegung, Zusatzstunde) nur an den richtigen Stellen, keine automatischen Verlegungstexte und
/// Veranstaltungen ohne abwesende Lehrkräfte – Ende zu Ende: wie im Desktop angelegt → echter Export → Plandienst bzw. /api/app/plan.
/// </summary>
public class PlanSymboleTests
{
    private static readonly DateOnly Do = new(2026, 10, 15);
    private static readonly DateOnly Fr = Do.AddDays(1);

    private static Schuldatei Schule()
    {
        var d = Demo.Beispielschule();
        d.AktivePeriode.Plan = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Seed = 3 })[0].Plan;
        return d;
    }

    private static WebPaket Paket(Schuldatei d) => UntPlanWebExport.PaketErstellen(d, Do.AddDays(-3), new WebExportOptionen { TageVoraus = 7 });

    private static List<(string Typ, string Element)> Elemente(WebPaket p) =>
        p.Elemente.Klassen.Select(k => ("klasse", k.Kurz)).Concat(p.Elemente.Lehrer.Select(l => ("lehrer", l.Kurz))).Concat(p.Elemente.Raeume.Select(r => ("raum", r.Kurz))).ToList();

    private static List<Karte> Karten(Stand s, string typ, string element, DateOnly d, int stunde) =>
        new Plandienst().Karten(s, d, typ, element).Where(k => k.Von <= stunde && k.Bis >= stunde).ToList();

    private static Vertretungsplandienst Vertretungsplan(Plandienst plan) =>
        new(plan, new UntPlanWeb.Daten.Db(Directory.CreateTempSubdirectory("untplanweb-test-").FullName));

    private static bool Verlegungssymbol(Karte k) => k.Marker.Any(m => m.StartsWith("verlegung"));

    private static RegelStunde Normale(Schuldatei d, DateOnly tag, Func<RegelStunde, bool>? und = null) =>
        Tagesplan.Regulaer(d, tag).First(x => x.LehrerId.HasValue && x.Unterricht.Zeilen.Count == 1 && x.KlassenIds.Count == 1 && x.RaumId.HasValue
                                              && !Vertretungen.IstBereitschaftsfach(d, x.FachId) && (und is null || und(x)));

    // ------------------------------------------------------------------ Verlegungssymbol

    [Fact]
    public void Verlegung_ueber_Tage_Symbol_nur_an_Ursprung_und_Ziel()
    {
        var d = Schule();
        var tp = Tagesplan.Berechnen(d, Do);
        var tpf = Tagesplan.Berechnen(d, Fr);
        var (r, ziel) = Tagesplan.Regulaer(d, Do).Where(x => x.LehrerId.HasValue && x.Unterricht.Zeilen.Count == 1 && x.KlassenIds.Count == 1 && !Vertretungen.IstBereitschaftsfach(d, x.FachId))
            .SelectMany(x => Enumerable.Range(1, 8).Where(st => UntPlan.Core.Planung.Feldstatus.Frei == Tagesverlegung.Zielstatus(d, tp, x.Stunde, x.Unterricht.Id, null, tpf, st)
                && !tpf.Stunde(st).Any(e => e.Unterricht?.Id == x.Unterricht.Id)).Select(st => (x, st))).First();
        Tagesverlegung.Ausfuehren(d, Tagesverlegung.Analysieren(d, Do, r.Stunde, r.Unterricht.Id, null, 1, Fr, ziel), VerlegeModus.Verlegen);
        var p = Paket(d);
        var s = new Stand(p, "");
        var ix = new DatenIndex(d);
        foreach (var (typ, el) in new[] { ("klasse", ix.K(ElementTyp.Klasse, r.KlassenIds[0])), ("lehrer", ix.KLehrer(r.LehrerId)) })
        {
            // Ursprung noch offen (nicht auf Entfall gesetzt): nur das Änderungssymbol, das Verlegungssymbol erst bei Entfall
            var von = Assert.Single(Karten(s, typ, el, Do, r.Stunde), k => k.Unterricht == r.Unterricht.Id);
            Assert.Equal("von", von.Verlegung);
            Assert.Equal(new[] { "aenderung" }, von.Marker);
            var nach = Assert.Single(Karten(s, typ, el, Fr, ziel), k => k.Unterricht == r.Unterricht.Id);
            Assert.Equal("nach", nach.Verlegung);
            Assert.Equal("verlegungNach", nach.Marker[0]);
            Assert.NotNull(nach.VerlegungVon);
            // sonst trägt keine Karte der Woche ein Verlegungssymbol (der offene Ursprung auch nicht)
            var plan = new Plandienst();
            Assert.Equal(1, Enumerable.Range(0, 5).SelectMany(i => plan.Karten(s, Do.AddDays(i - 3), typ, el)).Count(Verlegungssymbol));
        }
    }

    [Fact]
    public void Ursprung_einer_Verlegung_zeigt_das_Verlegungssymbol_erst_bei_Entfall()
    {
        Karte K(string status) => new Karte("2026-10-12", 3, 3, "09:35", "10:20", status, "PK", null, "Politik", "", new(), new(), new(), "", "Verlegung", null, 42, "")
            { VerlegungsZeile = true, VerlegungsSeite = "von" };
        // offen bzw. geändert: Lehrkraft fehlt dort noch, Stunde nicht entfallen
        Assert.Equal(new[] { "aenderung" }, K("offen").Marker);
        Assert.Equal(new[] { "aenderung" }, K("geaendert").Marker);
        // auf Entfall gesetzt: Verlegungssymbol (rotes Dreieck mit Pfeil), kein Änderungssymbol
        Assert.Equal(new[] { "verlegungVon" }, K("entfall").Marker);
        // Ziel unverändert
        Assert.Equal(new[] { "verlegungNach" }, (K("geaendert") with { VerlegungsSeite = "nach" }).Marker);
    }

    [Fact]
    public void Verlegung_auf_eine_Stunde_desselben_Unterrichts_wird_nicht_mit_der_regulaeren_Stunde_vermischt()
    {
        var d = Schule();
        var tp = Tagesplan.Berechnen(d, Do);
        var tpf = Tagesplan.Berechnen(d, Fr);
        // Unterricht, der freitags in einer Stunde regulär liegt, in die er vom Donnerstag aus verlegt werden kann
        foreach (var r in Tagesplan.Regulaer(d, Do).Where(x => x.LehrerId.HasValue && x.Unterricht.Zeilen.Count == 1 && x.KlassenIds.Count == 1))
        {
            var ziel = Enumerable.Range(1, 8).FirstOrDefault(st => tpf.Stunde(st).Any(e => e.Unterricht?.Id == r.Unterricht.Id)
                && UntPlan.Core.Planung.Feldstatus.Frei == Tagesverlegung.Zielstatus(d, tp, r.Stunde, r.Unterricht.Id, null, tpf, st));
            if (ziel == 0) continue;
            Tagesverlegung.Ausfuehren(d, Tagesverlegung.Analysieren(d, Do, r.Stunde, r.Unterricht.Id, null, 1, Fr, ziel), VerlegeModus.Verlegen);
            var s = new Stand(Paket(d), "");
            var kl = new DatenIndex(d).K(ElementTyp.Klasse, r.KlassenIds[0]);
            var karten = Karten(s, "klasse", kl, Fr, ziel).Where(k => k.Unterricht == r.Unterricht.Id).ToList();
            Assert.Equal(2, karten.Count);
            Assert.Single(karten, k => k.Verlegung == "nach");
            var regulaer = Assert.Single(karten, k => k.Verlegung is null);
            Assert.DoesNotContain(regulaer.Marker, m => m.StartsWith("verlegung"));
            Assert.False(regulaer.Zusaetzlich);
            return;
        }
    }

    [Fact]
    public void Statt_Vertretung_und_Vertretung_im_regulaeren_Unterricht_ohne_Verlegungssymbol()
    {
        var d = Schule();
        var lehrer = Tagesplan.Regulaer(d, Do).Where(x => x.LehrerId.HasValue && !Vertretungen.IstBereitschaftsfach(d, x.FachId))
            .GroupBy(x => x.LehrerId!.Value).OrderByDescending(g => g.Count()).First().Key;
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = lehrer, Von = Do, Bis = Do });
        Vertretungen.Aktualisieren(d, Do);
        Vertretungsautomatik.Ausfuehren(d, Do, Do, AutomatikMethode.BesterVorschlag);
        // eine der Vertretungen als Statt-Vertretung (vertretende Lehrkraft ist freigesetzt), eine noch offen („???“)
        var vertretungen = d.Vertretungen.Where(v => v.Datum == Do && v.LehrerId == lehrer && v.UnterrichtId.HasValue).OrderBy(v => v.Stunde).ToList();
        Assert.True(vertretungen.Count >= 2);
        vertretungen[0].Art = VertretungsArt.StattVertretung;
        vertretungen[^1].VertreterId = null;
        vertretungen[^1].Art = VertretungsArt.Vertretung;
        var p = Paket(d);
        var s = new Stand(p, "");
        var plan = new Plandienst();
        var alle = Elemente(p).SelectMany(e => plan.Karten(s, Do, e.Typ, e.Element)).ToList();
        Assert.Contains(alle, k => k.Art.StartsWith("Statt", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(alle, k => k.Status == "offen");
        Assert.DoesNotContain(alle, Verlegungssymbol);
        Assert.DoesNotContain(alle, k => k.Marker.Contains("plus"));
        Assert.All(alle.Where(k => k.Status is "geaendert" or "offen"), k => Assert.Contains("aenderung", k.Marker));
    }

    [Fact]
    public void Raumaenderung_Pruefung_ohne_Verlegungs_und_Plussymbol_Veranstaltung_mit_Plus()
    {
        var d = Schule();
        var r = Normale(d, Do);
        var tp = Tagesplan.Berechnen(d, Do);
        var neu = d.Raeume.First(x => !x.Ignorieren && !tp.Stunde(r.Stunde).Any(e => e.RaumIds.Contains(x.Id)));
        Vertretungen.RaumAendern(d, r.Unterricht.Id, r.ZeilenIndex, Do, r.Stunde, neu.Id, false);
        var r2 = Normale(d, Do, x => x.Stunde != r.Stunde && !x.KlassenIds.Intersect(r.KlassenIds).Any());
        d.Klausuren.Add(new Klausur { Id = d.NeueId(), Name = "Mathe-Arbeit", Datum = Do, StundeVon = r2.Stunde, StundeBis = r2.Stunde, KlassenIds = r2.KlassenIds.ToList(),
            LehrerIds = new() { d.Lehrer.First(l => l.Id != r2.LehrerId).Id }, RaumIds = new() { neu.Id }, UnterrichtId = r2.Unterricht.Id });
        var r3 = Normale(d, Do, x => x.Stunde != r.Stunde && x.Stunde != r2.Stunde && !x.KlassenIds.Intersect(r.KlassenIds.Concat(r2.KlassenIds)).Any());
        d.Veranstaltungen.Add(new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = r3.Stunde, StundeBis = r3.Stunde, KlassenIds = r3.KlassenIds.ToList(),
            LehrerIds = new() { r3.LehrerId!.Value }, Text = "Exkursion" });
        Vertretungen.Aktualisieren(d, Do);
        var p = Paket(d);
        var s = new Stand(p, "");
        var plan = new Plandienst();
        var alle = Elemente(p).SelectMany(e => plan.Karten(s, Do, e.Typ, e.Element)).ToList();
        Assert.Contains(alle, k => k.Status == "klausur");
        Assert.Contains(alle, k => k.Status == "veranstaltung");
        Assert.Contains(alle, k => k.Raeume.Any(w => w.Alt is { Length: > 0 }) && k.Status == "geaendert");
        Assert.DoesNotContain(alle, Verlegungssymbol);
        Assert.DoesNotContain(alle.Where(k => k.Status != "veranstaltung"), k => k.Marker.Contains("plus"));
        // Veranstaltung wie in der Vorlage: „+“ und darunter das grüne Änderungssymbol
        Assert.All(alle.Where(k => k.Status == "veranstaltung"), k => Assert.Equal(new[] { "plus", "aenderung" }, k.Marker));
    }

    // ------------------------------------------------------------------ Prüfung: „Klausur“ nur einmal, keine Info zur Stunde aus der Prüfung

    [Theory]
    [InlineData("Klausur FB", "Klausur: Fachbez. Unterricht", "Klausur FB Fachbez. Unterricht")]
    [InlineData("Klausur FB", "Klausuraufsicht: Klausur FB Klausur: Fachbez. Unterricht", "Klausur FB Klausur: Fachbez. Unterricht")]
    [InlineData("Mathe-Arbeit", "", "Mathe-Arbeit")]
    [InlineData("", "Klausur: Fachbez. Unterricht", "Klausur: Fachbez. Unterricht")]
    [InlineData("E Klassenarbeit", "Klassenarbeit: Lektüre", "E Klassenarbeit Lektüre")]
    public void Pruefungsbezeichnung_nennt_die_Pruefungsart_einmal(string titel, string angaben, string erwartet) =>
        Assert.Equal(erwartet, Plandienst.Pruefungsbezeichnung(titel, angaben));

    /// <summary>Blatt „Prüfung“ der Stundendetails: Name und Beschreibung getrennt.</summary>
    [Theory]
    [InlineData("MB", "Formatierungen in WORD", "Formatierungen in WORD")]
    [InlineData("MB", "MB: Formatierungen in WORD", "Formatierungen in WORD")]
    [InlineData("MB", "MBA Thema", "MBA Thema")]
    [InlineData("Mathe-Arbeit", "", "")]
    [InlineData("Klausur FB", "Klausuraufsicht: Klausur FB", "")]
    public void Pruefungsbeschreibung_ohne_Namen(string titel, string angaben, string erwartet) =>
        Assert.Equal(erwartet, Plandienst.Pruefungsbeschreibung(titel, angaben));

    [Fact]
    public void Pruefung_mit_abwesender_Aufsicht_ohne_Klausur_in_der_Info()
    {
        // Prüfung wie aus UntPlanWeb übernommen (Name „Klausur FB“, Angaben „Klausur: Fachbez. Unterricht“), Aufsicht abwesend: Desktop
        // kennzeichnet die Zeile als „Klausuraufsicht: …“ – im Paket und in den Karten ist das kein Vertretungstext
        var d = Schule();
        var r = Normale(d, Do, x => Tagesplan.Regulaer(d, Do).Count(y => y.Stunde == x.Stunde && y.KlassenIds.Intersect(x.KlassenIds).Any()) == 1);
        var tp = Tagesplan.Berechnen(d, Do);
        var aufsicht = d.Lehrer.First(l => !l.Ignorieren && !tp.Stunde(r.Stunde).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id)));
        d.Klausuren.Add(new Klausur { Id = d.NeueId(), Name = "Klausur FB", Text = "Klausur: Fachbez. Unterricht", Datum = Do, StundeVon = r.Stunde, StundeBis = r.Stunde,
            KlassenIds = r.KlassenIds.ToList(), LehrerIds = new() { aufsicht.Id }, UnterrichtId = r.Unterricht.Id });
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = aufsicht.Id, Von = Do, Bis = Do });
        Vertretungen.Aktualisieren(d, Do);
        Assert.Contains(d.Vertretungen, v => v.Datum == Do && v.Text.StartsWith("Klausuraufsicht: Klausur FB"));
        var p = Paket(d);
        Assert.DoesNotContain(p.Vertretungen, v => v.Text.Contains("Klausur"));
        Assert.DoesNotContain(p.Tage.SelectMany(t => t.Stunden), x => x.Text.Contains("Klausur"));
        var s = new Stand(p, "");
        var ix = new DatenIndex(d);
        var karte = Assert.Single(Karten(s, "klasse", ix.K(ElementTyp.Klasse, r.KlassenIds[0]), Do, r.Stunde));
        Assert.Equal("klausur", karte.Status);
        Assert.Equal("", karte.Text);
        Assert.Equal("Klausur FB", karte.Pruefung);
        Assert.Equal("Klausur FB Fachbez. Unterricht", karte.PruefungDetails);
        Assert.Equal("Klausur: Fachbez. Unterricht", karte.PruefungBeschreibung);
    }

    // ------------------------------------------------------------------ Prüfung im Raumplan wie im Klassenplan

    [Fact]
    public void Pruefung_im_Raumplan_wie_im_Klassenplan_ohne_freie_Angaben()
    {
        var d = Schule();
        // Klasse mit genau einer Stunde zu dieser Zeit; Prüfung in einem anderen Raum, Aufsicht durch eine andere Lehrkraft
        var r = Normale(d, Do, x => Tagesplan.Regulaer(d, Do).Count(y => y.Stunde == x.Stunde && y.KlassenIds.Intersect(x.KlassenIds).Any()) == 1);
        var tp = Tagesplan.Berechnen(d, Do);
        var raum = d.Raeume.First(x => !x.Ignorieren && !tp.Stunde(r.Stunde).Any(e => e.RaumIds.Contains(x.Id)));
        var aufsicht = d.Lehrer.First(l => !l.Ignorieren && !tp.Stunde(r.Stunde).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id)));
        d.Klausuren.Add(new Klausur { Id = d.NeueId(), Name = "Mathe-Arbeit", Text = "Klassenarbeit: Bruchrechnung – Notenschema: Noten 1–6 – Teilnehmende: Max Muster",
            Datum = Do, StundeVon = r.Stunde, StundeBis = r.Stunde, KlassenIds = r.KlassenIds.ToList(), LehrerIds = new() { aufsicht.Id }, RaumIds = new() { raum.Id },
            UnterrichtId = r.Unterricht.Id });
        Vertretungen.Aktualisieren(d, Do);
        var p = Paket(d);
        // Name und Angaben der Prüfung gehen mit der Prüfung (Termin) hinaus, nicht als Vertretungstext
        Assert.DoesNotContain(p.Vertretungen, v => v.Text.Contains("Teilnehmende") || v.Text.Contains("Mathe-Arbeit"));
        Assert.Contains(p.Termine, t => t.Art == "klausur" && t.Titel == "Mathe-Arbeit" && t.Text.Contains("Teilnehmende"));
        var s = new Stand(p, "");
        var ix = new DatenIndex(d);
        var fach = ix.KFach(r.FachId);
        var inKlasse = Assert.Single(Karten(s, "klasse", ix.K(ElementTyp.Klasse, r.KlassenIds[0]), Do, r.Stunde));
        var imRaum = Assert.Single(Karten(s, "raum", ix.KRaum(raum.Id), Do, r.Stunde));
        var beiAufsicht = Assert.Single(Karten(s, "lehrer", ix.KLehrer(aufsicht.Id), Do, r.Stunde));
        foreach (var k in new[] { inKlasse, imRaum, beiAufsicht })
        {
            Assert.Equal("klausur", k.Status);
            Assert.Equal("Mathe-Arbeit", k.Pruefung);
            Assert.Equal("", k.Text);
            Assert.StartsWith("Mathe-Arbeit Klassenarbeit: Bruchrechnung", k.PruefungDetails);
            Assert.StartsWith("Klassenarbeit: Bruchrechnung", k.PruefungBeschreibung);
            Assert.Equal(fach, k.Fach);
            Assert.Equal(new[] { "pruefung" }, k.Marker.Take(1));
            Assert.Contains(k.Klassen, w => w.K == ix.K(ElementTyp.Klasse, r.KlassenIds[0]));
            Assert.Contains(k.Raeume, w => w.K == ix.KRaum(raum.Id));
        }
        Assert.Contains(imRaum.Lehrer, w => w.K == ix.KLehrer(aufsicht.Id));
        // Web: Bezeichnung bzw. Info ist der Name der Prüfung, nie der freie Text
        var js = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "plangitter.js"));
        Assert.Contains("k.status === 'klausur' && k.pruefung", js);
        Assert.Contains("`Prüfung: ${k.pruefung || k.text}`", js);
    }

    /// <summary>Web-Stundendetails wie in der Vorlage: Zeile „Prüfung“ mit dem Namen, Klick öffnet das Blatt mit Name und Beschreibung.</summary>
    [Fact]
    public void Web_Stundendetails_Pruefung_mit_Blatt_fuer_Name_und_Beschreibung()
    {
        var sd = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "stundendetails.js"));
        Assert.Contains("data-pruefung-info", sd);
        Assert.Contains("q('[data-pruefung-info]')?.addEventListener('click', pruefungDialog);", sd);
        Assert.Contains("[['Name', pruefungName()], ['Beschreibung', k.pruefungBeschreibung || '']].filter(([, w]) => w)", sd);
    }

    /// <summary>Haken „Lehrstoffeintragung vorhanden“ nur in eigenen Stunden der angemeldeten Lehrkraft, in fremden Stunden nie.</summary>
    [Fact]
    public void Web_Stundendetails_Lehrstoffhaken_nur_in_eigenen_Stunden()
    {
        var sd = File.ReadAllText(Path.Combine(Wurzel(), "src", "UntPlanWeb", "wwwroot", "js", "stundendetails.js"));
        Assert.Contains("const eigeneStunde = () => kollegium && !!ich.element", sd);
        Assert.Contains("${stoff ? (eigeneStunde() ? '<span class=\"ok\"><i class=\"bi bi-check-circle-fill\"></i> Lehrstoffeintragung vorhanden</span>' : '<span>Lehrstoffeintragung vorhanden</span>')", sd);
    }

    private static string Wurzel()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "UntPlanWeb", "UntPlanWeb.csproj"))) dir = dir.Parent;
        return dir!.FullName;
    }

    // ------------------------------------------------------------------ Zusatzstunde („+“)

    [Fact]
    public void Sondereinsatz_anstelle_einer_Stunde_ist_in_allen_Plaenen_Zusatzstunde()
    {
        // Neue Regel: jede Stunde mit der Vertretungsart Sondereinsatz trägt „+“ – auch anstelle einer regulären Stunde und nach dem
        // Zusammenfassen der Zeilen beider Lehrkräfte (je Lehrkraft eine Zeile). Die ersetzte reguläre Stunde selbst bekommt kein „+“.
        var d = Schule();
        var r = Normale(d, Do);
        var frei = d.Lehrer.First(l => !Tagesplan.Berechnen(d, Do).Stunde(r.Stunde).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id)));
        Vertretungen.Sondereinsatz(d, Do, r.Stunde, r.Stunde, r.KlassenIds.ToList(), new[] { frei.Id, r.LehrerId!.Value }, r.FachId, r.RaumId, "Projekt");
        var s = new Stand(Paket(d), "");
        var ix = new DatenIndex(d);
        Karte Einsatz(string typ, string el) => Assert.Single(Karten(s, typ, el, Do, r.Stunde), k => k.Unterricht is null && k.Status == "geaendert");
        var alle = new[] { ix.KLehrer(frei.Id), ix.KLehrer(r.LehrerId) }.OrderBy(x => x).ToList();
        foreach (var (typ, el) in new[] { ("klasse", ix.K(ElementTyp.Klasse, r.KlassenIds[0])), ("lehrer", ix.KLehrer(r.LehrerId)), ("raum", ix.KRaum(r.RaumId)), ("lehrer", ix.KLehrer(frei.Id)) })
        {
            var k = Einsatz(typ, el);
            Assert.True(k.Zusaetzlich, $"{typ} {el}");
            Assert.Equal("plus", k.Marker[0]);
            Assert.Equal("Sondereinsatz", k.Art);
            Assert.Null(k.Verlegung);
            // zusammengefasst: beide Lehrkräfte auf einer Karte
            Assert.Equal(alle, k.Lehrer.Select(w => w.K).OrderBy(x => x).ToList());
            // die ersetzte reguläre Stunde (entfallen bzw. abgegeben): kein „+“
            foreach (var x in Karten(s, typ, el, Do, r.Stunde).Where(x => x.Status is "entfall" or "abwesend"))
            {
                Assert.DoesNotContain("plus", x.Marker);
                Assert.False(x.Zusaetzlich);
            }
        }
    }

    [Fact]
    public void Sondereinsatz_ohne_regulaere_Stunde_bleibt_Zusatzstunde()
    {
        var d = Schule();
        var tp = Tagesplan.Berechnen(d, Do);
        var (stunde, klasse) = Enumerable.Range(1, 6).SelectMany(st => d.Klassen.Where(k => !tp.Stunde(st).Any(e => e.Findetstatt && e.KlassenIds.Contains(k.Id))).Select(k => (st, k))).First();
        var lehrer = d.Lehrer.Where(l => !tp.Stunde(stunde).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id))).Take(2).ToList();
        var fach = d.Faecher.First(f => !Vertretungen.IstBereitschaftsfach(d, f.Id)).Id;
        Vertretungen.Sondereinsatz(d, Do, stunde, stunde, new[] { klasse.Id }, lehrer.Select(l => l.Id).ToList(), fach, null, "AG");
        var s = new Stand(Paket(d), "");
        var ix = new DatenIndex(d);
        foreach (var (typ, el) in new[] { ("klasse", ix.K(ElementTyp.Klasse, klasse.Id)) }.Concat(lehrer.Select(l => ("lehrer", ix.KLehrer(l.Id)))))
        {
            var k = Assert.Single(Karten(s, typ, el, Do, stunde), x => x.Unterricht is null);
            Assert.True(k.Zusaetzlich);
            Assert.Equal("plus", k.Marker[0]);
            Assert.Null(k.Verlegung);
        }
    }

    [Fact]
    public void Sondereinsatz_zu_einer_regulaeren_Stunde_in_der_Kopplung_ist_Zusatzstunde()
    {
        // zweite Lehrkraft per Sondereinsatz in derselben Stunde (gleicher Unterricht, Fach und Raum): eine gemeinsame Karte – mit
        // Sondereinsatz trägt sie „+“ (Vertretungsart Sondereinsatz), auch nach dem Zusammenfassen mit der regulären Zeile
        var paket = Testserver.Beispielpaket();
        var tag = paket["tage"]!.AsArray().First(t => t!["datum"]!.GetValue<string>() == "2026-10-12")!;
        var stunden = tag["stunden"]!.AsArray();
        var basis = stunden.First(x => x!["unterricht"] is not null && x["klassen"]!.AsArray().Count == 1 && x["lehrer"]!.AsArray().Count == 1 && x["raeume"]!.AsArray().Count == 1
                                       && x["fach"]!.GetValue<string>().Length > 0)!;
        var zusatz = basis.DeepClone().AsObject();
        zusatz["status"] = "zusaetzlich";
        zusatz["lehrer"] = new JsonArray("ZZZ");
        zusatz["vertretung"] = 9901;
        stunden.Add(zusatz);
        paket["vertretungen"]!.AsArray().Add(new JsonObject
        {
            ["id"] = 9901, ["datum"] = "2026-10-12", ["stunde"] = basis["stunde"]!.GetValue<int>(), ["art"] = "Sondereinsatz", ["klassen"] = basis["klassen"]!.DeepClone(),
            ["lehrer"] = "", ["vertreter"] = "ZZZ", ["fach"] = basis["fach"]!.GetValue<string>(), ["neuesFach"] = basis["fach"]!.GetValue<string>(), ["raum"] = "",
            ["neuerRaum"] = basis["raeume"]![0]!.GetValue<string>(), ["vertrVon"] = "", ["nach"] = "", ["text"] = "wegen Sondereinsatz", ["nurLehrer"] = false,
        });
        var s = new Stand(JsonSerializer.Deserialize<WebPaket>(paket.ToJsonString(), UntPlanWebSchema.Json)!, "");
        var kl = basis["klassen"]![0]!.GetValue<string>();
        var k = Assert.Single(Karten(s, "klasse", kl, new DateOnly(2026, 10, 12), basis["stunde"]!.GetValue<int>()), x => x.Unterricht == basis["unterricht"]!.GetValue<int>());
        Assert.Contains(k.Lehrer, w => w.K == "ZZZ");
        Assert.Contains(k.Lehrer, w => w.K == basis["lehrer"]![0]!.GetValue<string>());
        Assert.True(k.Zusaetzlich);
        Assert.Equal("plus", k.Marker[0]);
        Assert.Equal("Sondereinsatz", k.Art);
        Assert.Null(k.Verlegung);
    }

    // ------------------------------------------------------------------ keine automatischen Verlegungstexte

    [Fact]
    public void Automatische_Verlegungstexte_entfallen()
    {
        Assert.Equal("", Plandienst.TextNormal("Vertretung durch Verlegung"));
        Assert.Equal("", Plandienst.TextNormal("Vertretung durch Verlegung erzeugen"));
        Assert.Equal("", Plandienst.TextNormal("Vorziehung"));
        Assert.Equal("Bitte Buch mitbringen", Plandienst.TextNormal("Vertretung durch Verlegung · Bitte Buch mitbringen"));
        Assert.Equal("Verlegung wegen Ausflug", Plandienst.TextNormal("Verlegung wegen Ausflug"));
    }

    [Fact]
    public void Verlegung_in_die_Luecke_einer_kranken_Lehrkraft_ohne_Standardtext_auf_Karten_und_im_Vertretungsplan()
    {
        var d = Schule();
        var normale = Tagesplan.Regulaer(d, Do).Where(r => r.LehrerId.HasValue && !Vertretungen.IstBereitschaftsfach(d, r.FachId) && r.Unterricht.Zeilen.Count == 1
                                                        && string.IsNullOrEmpty(r.Unterricht.Band) && r.KlassenIds.Count == 1).ToList();
        var (krank, verlegt) = normale.SelectMany(a => normale.Where(b => b.Stunde > a.Stunde && b.KlassenIds.SequenceEqual(a.KlassenIds) && b.LehrerId != a.LehrerId
                && !Tagesplan.Regulaer(d, Do).Any(x => x.Stunde == a.Stunde && x.LehrerId == b.LehrerId)).Select(b => (a, b))).First();
        d.Abwesenheiten.Add(new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = krank.LehrerId!.Value, Von = Do, Bis = Do });
        Vertretungen.Aktualisieren(d, Do);
        Tagesverlegung.Ausfuehren(d, Tagesverlegung.Analysieren(d, Do, verlegt.Stunde, verlegt.Unterricht.Id, null, 1, Do, krank.Stunde), VerlegeModus.Verlegen);
        var p = Paket(d);
        Assert.DoesNotContain(p.Vertretungen, v => v.Text == "Vertretung durch Verlegung");
        var s = new Stand(p, "");
        var plan = new Plandienst();
        var alle = Elemente(p).SelectMany(e => plan.Karten(s, Do, e.Typ, e.Element)).ToList();
        Assert.DoesNotContain(alle, k => k.Text.Contains("durch Verlegung", StringComparison.OrdinalIgnoreCase));
        var vp = Vertretungsplan(plan);
        foreach (var kollegium in new[] { true, false })
            Assert.DoesNotContain(vp.Tag(s, Do, kollegium).Zeilen, z => z.Text.Contains("durch Verlegung", StringComparison.OrdinalIgnoreCase));
        // die Klasse: Ursprung (von) und Ziel (nach) der Verlegung, die Stunde der kranken Lehrkraft ist ein schlichter Entfall
        var kl = new DatenIndex(d).K(ElementTyp.Klasse, krank.KlassenIds[0]);
        Assert.Contains(Karten(s, "klasse", kl, Do, krank.Stunde), k => k.Verlegung == "nach" && k.Unterricht == verlegt.Unterricht.Id);
        var luecke = Assert.Single(Karten(s, "klasse", kl, Do, krank.Stunde), k => k.Unterricht == krank.Unterricht.Id);
        Assert.Equal(new[] { "entfall" }, luecke.Marker);
        Assert.Contains(Karten(s, "klasse", kl, Do, verlegt.Stunde), k => k.Verlegung == "von");
    }

    // ------------------------------------------------------------------ Veranstaltung und abwesende Lehrkraft

    /// <param name="entfernen">Antwort auf die Frage beim Erfassen der Absenz, ob die Lehrkraft aus der Veranstaltung entfernt wird.</param>
    private static (Schuldatei D, Lehrer Krank, Lehrer Gesund, Klasse Klasse, int Von, int Bis) VeranstaltungMitKranker(int? krankVon = null, int? krankBis = null,
        bool entfernen = true)
    {
        var d = Schule();
        var tp = Tagesplan.Berechnen(d, Do);
        var lehrer = d.Lehrer.Where(l => !l.Ignorieren && !tp.Stunde(3).Concat(tp.Stunde(4)).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id))).Take(2).ToList();
        var klasse = d.Klassen.First(k => !k.Ignorieren);
        d.Veranstaltungen.Add(new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 3, StundeBis = 4, KlassenIds = { klasse.Id }, LehrerIds = lehrer.Select(l => l.Id).ToList(), Text = "Museumsbesuch" });
        var absenz = new Abwesenheit { Id = d.NeueId(), Art = AbwesenheitsArt.Lehrer, ElementId = lehrer[0].Id, Von = Do, Bis = Do, StundeVon = krankVon ?? 1, StundeBis = krankBis ?? 99 };
        d.Abwesenheiten.Add(absenz);
        Vertretungen.Aktualisieren(d, Do);
        if (entfernen) VeranstaltungsLogik.LehrerEntfernen(d, d.Veranstaltungen.Last().Id, lehrer[0].Id, new[] { Do }, absenz.Id);
        return (d, lehrer[0], lehrer[1], klasse, 3, 4);
    }

    [Fact]
    public void Veranstaltung_verschwindet_beim_kranken_Lehrer_und_er_aus_der_Veranstaltung()
    {
        var (d, krank, gesund, klasse, von, bis) = VeranstaltungMitKranker();
        var ix = new DatenIndex(d);
        var (k, g, kl) = (ix.KLehrer(krank.Id), ix.KLehrer(gesund.Id), ix.K(ElementTyp.Klasse, klasse.Id));
        var p = Paket(d);
        var s = new Stand(p, "");
        var plan = new Plandienst();
        for (var st = von; st <= bis; st++)
        {
            Assert.DoesNotContain(Karten(s, "lehrer", k, Do, st), x => x.Status == "veranstaltung");
            var bei = Assert.Single(Karten(s, "lehrer", g, Do, st), x => x.Status == "veranstaltung");
            Assert.DoesNotContain(bei.Lehrer, w => w.K == k);
            Assert.Contains(bei.Lehrer, w => w.K == g);
            var inKlasse = Assert.Single(Karten(s, "klasse", kl, Do, st), x => x.Status == "veranstaltung");
            Assert.DoesNotContain(inKlasse.Lehrer, w => w.K == k);
        }
        // Tageskopf (Veranstaltungsleiste, Tagesansicht): nicht im Plan der kranken Lehrkraft, nicht in der Teilnehmerliste
        Assert.DoesNotContain(plan.Ereignisse(s, Do, "lehrer", k), e => e.Titel == "Museumsbesuch");
        Assert.DoesNotContain(plan.Ereignisse(s, Do, "klasse", kl).Single(e => e.Titel == "Museumsbesuch").Lehrer, x => x == k);
        Assert.Contains(g, plan.Ereignisse(s, Do, "lehrer", g).Single(e => e.Titel == "Museumsbesuch").Lehrer);
        Assert.DoesNotContain(plan.Tag(s, "lehrer", Do, true).Zeilen.Where(z => z.Kurz == k).SelectMany(z => z.Karten), x => x.Status == "veranstaltung");
        // Vertretungsplan (Kollegium): Veranstaltungszeile ohne die kranke Lehrkraft
        var vp = Vertretungsplan(plan).Tag(s, Do, true);
        Assert.DoesNotContain(vp.Zeilen, z => z.Art.StartsWith("Veranst") && z.Lehrer.Split(',').Contains(k));
    }

    [Fact]
    public void Kranke_Lehrkraft_bleibt_in_der_Veranstaltung_wenn_sie_nicht_entfernt_wird()
    {
        // Frage beim Erfassen der Absenz mit „Nein“ beantwortet: die Lehrkraft bleibt in der Veranstaltung (in allen Plänen)
        var (d, krank, gesund, klasse, von, bis) = VeranstaltungMitKranker(1, 3, entfernen: false);
        var ix = new DatenIndex(d);
        var (k, kl) = (ix.KLehrer(krank.Id), ix.K(ElementTyp.Klasse, klasse.Id));
        var s = new Stand(Paket(d), "");
        var plan = new Plandienst();
        for (var st = von; st <= bis; st++)
        {
            Assert.Single(Karten(s, "lehrer", k, Do, st), x => x.Status == "veranstaltung");
            Assert.Contains(Assert.Single(Karten(s, "klasse", kl, Do, st), x => x.Status == "veranstaltung").Lehrer, w => w.K == k);
        }
        Assert.Contains(plan.Ereignisse(s, Do, "lehrer", k), e => e.Titel == "Museumsbesuch");
        Assert.Contains(k, plan.Ereignisse(s, Do, "klasse", kl).Single(e => e.Titel == "Museumsbesuch").Lehrer);
        Assert.Contains(Vertretungsplan(plan).Tag(s, Do, true).Zeilen, z => z.Art.StartsWith("Veranst") && z.Lehrer.Split(',').Contains(k));
    }

    [Fact]
    public async Task In_UntPlanWeb_gemeldete_Abwesenheit_laesst_die_Lehrkraft_in_der_Veranstaltung_in_der_App_API()
    {
        await using var server = await Testserver.StartenAsync(mitPaket: false);
        var d = Schule();
        var tp = Tagesplan.Berechnen(d, Do);
        var lehrer = d.Lehrer.Where(l => !l.Ignorieren && !tp.Stunde(3).Any(e => e.Findetstatt && e.LehrerIds.Contains(l.Id))).Take(2).ToList();
        var klasse = d.Klassen.First(k => !k.Ignorieren);
        d.Veranstaltungen.Add(new Veranstaltung { Id = d.NeueId(), Von = Do, Bis = Do, StundeVon = 3, StundeBis = 3, KlassenIds = { klasse.Id }, LehrerIds = lehrer.Select(l => l.Id).ToList(), Text = "Museumsbesuch" });
        Vertretungen.Aktualisieren(d, Do);
        var p = new PortalEinstellungen { Adresse = server.Adresse.ToString(), SchulId = Testserver.SchulId, ApiSchluessel = Testserver.ApiSchluessel };
        Assert.True((await UntPlanWebExport.HochladenAsync(p, Paket(d) with { Revision = 1 })).Ok);
        var ix = new DatenIndex(d);
        var (k, g, kl) = (ix.KLehrer(lehrer[0].Id), ix.KLehrer(lehrer[1].Id), ix.K(ElementTyp.Klasse, klasse.Id));
        var c = await server.AlsAsync(k.ToLowerInvariant(), "lehrer", k);
        async Task<List<JsonNode>> Veranstaltungen(string typ, string el) =>
            (await Testserver.HolenAsync(c, $"/api/app/plan?typ={typ}&element={Uri.EscapeDataString(el)}&datum={Do:yyyy-MM-dd}"))["karten"]!.AsArray()
                .Select(x => x!).Where(x => x["datum"]!.GetValue<string>() == $"{Do:yyyy-MM-dd}" && x["status"]!.GetValue<string>() == "veranstaltung").ToList();
        static List<string> Lehrer(JsonNode x) => x["lehrer"]!.AsArray().Select(w => w!["k"]!.GetValue<string>()).ToList();
        Assert.Single(await Veranstaltungen("lehrer", k));
        Assert.Contains(k, Lehrer((await Veranstaltungen("klasse", kl)).Single()));

        // Lehrkraft meldet sich in UntPlanWeb krank (noch nicht von UntPlan übernommen): Sie bleibt in der Veranstaltung – ob sie entfernt
        // wird, entscheidet UntPlan beim Übernehmen der Absenz (Frage „aus der Veranstaltung entfernen?“)
        var antwort = await c.PostAsJsonAsync("/api/app/meldungen/abwesenheit", new { von = Do, bis = Do, grund = "Krankheit" });
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        Assert.Single(await Veranstaltungen("lehrer", k));
        Assert.Contains(k, Lehrer((await Veranstaltungen("klasse", kl)).Single()));
        Assert.Contains(g, Lehrer((await Veranstaltungen("lehrer", g)).Single()));
    }
}
