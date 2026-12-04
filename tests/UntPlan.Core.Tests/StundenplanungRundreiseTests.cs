using System.Text.Json;
using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Optimierung;
using UntPlan.Core.Planung;
using Xunit;
using Xunit.Abstractions;

namespace UntPlan.Core.Tests;

/// <summary>Stundenplanung: Speichern/Laden ohne Datenverlust, Rückgängig/Wiederholen, Optimierung gültig, Grenzfälle.</summary>
public class StundenplanungRundreiseTests
{
    private readonly ITestOutputHelper _out;
    public StundenplanungRundreiseTests(ITestOutputHelper o) => _out = o;

    private static string Json(Schuldatei d) => JsonSerializer.Serialize(d, Dokument.JsonOptionen);

    [Fact]
    public void Speichern_und_Laden_verliert_nichts()
    {
        var d = Dokument.Klonen(StundenplanungVerweiseTests.Verplant());
        var pfad = Path.Combine(Path.GetTempPath(), $"rundreise_{Guid.NewGuid():N}.up");
        try
        {
            // erste Rundreise: Laden ergänzt einmalig fehlende Angaben (z. B. Schülergruppen), danach ist alles stabil
            var doc = new Dokument(d, pfad);
            doc.Speichern();
            var geladen = Dokument.Laden(pfad);
            geladen.Speichern();
            var vorher = Json(geladen.Daten);
            var zweite = Dokument.Laden(pfad);
            Assert.Equal(vorher, Json(zweite.Daten));
            Assert.Equal(d.Stundenplan.Count, zweite.Daten.Stundenplan.Count);
            Assert.Equal(d.Unterrichte.Count, zweite.Daten.Unterrichte.Count);
        }
        finally
        {
            foreach (var f in new[] { pfad, pfad + ".bak", pfad + ".tmp" }) if (File.Exists(f)) File.Delete(f);
        }
    }

    [Fact]
    public void Rueckgaengig_und_Wiederholen_beim_Planen()
    {
        var doc = new Dokument(Dokument.Klonen(StundenplanungVerweiseTests.Verplant())) { PlanaenderungenAbgleichen = false };
        var start = Json(doc.Daten);
        var n = doc.Daten.Stundenplan.Count;
        doc.Aendern("Stunde entplanen", AenderungsArt.Stundenplan, d => Planungsdienst.Entplanen(d, d.Stundenplan[0]));
        doc.Aendern("Alle entplanen", AenderungsArt.Stundenplan, d => Planungsdienst.AlleEntplanen(d, true));
        Assert.True(doc.Daten.Stundenplan.Count < n);
        doc.Rueckgaengig();
        Assert.Equal(n - 1, doc.Daten.Stundenplan.Count);
        doc.Rueckgaengig();
        Assert.Equal(start, Json(doc.Daten));
        doc.Wiederholen();
        Assert.Equal(n - 1, doc.Daten.Stundenplan.Count);
    }

    [Fact]
    public void Alle_entplanen_behaelt_fixierte_Stunden()
    {
        var d = Dokument.Klonen(StundenplanungVerweiseTests.Verplant());
        d.Stundenplan[0].Fixiert = true;
        d.Stundenplan[1].Fixiert = true;
        Planungsdienst.AlleEntplanen(d, true);
        Assert.Equal(2, d.Stundenplan.Count);
        Assert.All(d.Stundenplan, p => Assert.True(p.Fixiert));
    }

    [Fact]
    public void Optimierter_Plan_ist_kollisionsfrei_und_haelt_Sperrungen_ein()
    {
        var d = StundenplanungVerweiseTests.Verplant();
        var ix = new DatenIndex(d);
        var fehler = new List<string>();
        foreach (var p in d.Stundenplan)
        {
            var u = ix.Unterrichte[p.UnterrichtId];
            foreach (var h in Planungsdienst.Hindernisse(d, ix, u, p.Tag, p.Stunde))
                fehler.Add($"U{u.Id} {p.Tag}/{p.Stunde}: {h.Grund}");
            if (!d.Zeitraster.Verfuegbar(p.Tag, p.Stunde)) fehler.Add($"U{u.Id} {p.Tag}/{p.Stunde}: außerhalb des Zeitrasters");
            foreach (var l in u.LehrerIds)
                if (ix.Lehrer.TryGetValue(l, out var le) && le.Zeitwuensche.Gesperrt(p.Tag, p.Stunde)) fehler.Add($"U{u.Id} {p.Tag}/{p.Stunde}: Lehrer gesperrt");
            // Raum doppelt belegt?
            foreach (var r in p.Raeume.Where(r => r.HasValue))
                if (d.Stundenplan.Any(q => q != p && q.Tag == p.Tag && q.Stunde == p.Stunde && q.Raeume.Contains(r)
                                           && ix.Unterrichte.TryGetValue(q.UnterrichtId, out var o) && (string.IsNullOrWhiteSpace(u.Band) || u.Band != o.Band)
                                           && Kalender.GleicheWoche(d, u, o)))
                    fehler.Add($"U{u.Id} {p.Tag}/{p.Stunde}: Raum {r} doppelt");
        }
        Assert.True(fehler.Count == 0, string.Join("\n", fehler.Distinct().Take(30)));
        // keine Stunde doppelt an derselben Stelle
        Assert.Equal(d.Stundenplan.Count, d.Stundenplan.Select(p => (p.UnterrichtId, p.Tag, p.Stunde)).Distinct().Count());
        // nicht mehr Stunden verplant als Wochenstunden
        foreach (var g in d.Stundenplan.GroupBy(p => p.UnterrichtId))
            Assert.True(g.Count() <= ix.Unterrichte[g.Key].Wochenstunden, $"U{g.Key}: {g.Count()} > {ix.Unterrichte[g.Key].Wochenstunden}");
    }

    [Fact]
    public void Leere_Schule_laesst_sich_optimieren_und_pruefen()
    {
        var d = Demo.NeueDatei("Leer", "GY");
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Schritte = 1, Seed = 1 });
        Assert.NotEmpty(erg);
        Assert.Empty(erg[0].Plan);
        _ = Diagnose.Eingabedaten(d); _ = Diagnose.Stundenplan(d);
    }

    [Fact]
    public void Lehrkraft_ohne_Unterricht_und_Fach_ohne_Lehrkraft_stoeren_nicht()
    {
        var d = Dokument.Klonen(StundenplanungVerweiseTests.Verplant());
        Stammdaten.Neu(d, ElementTyp.Lehrer, "ZZQ9");
        var f = (Fach)Stammdaten.Neu(d, ElementTyp.Fach, "ZQX");
        var k = d.Klassen[0];
        d.Unterrichte.Add(new Unterricht { Id = d.NeueId(), Wochenstunden = 2, Zeilen = { new Kopplungszeile { FachId = f.Id, KlassenIds = { k.Id } } } });
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Schritte = 1, Seed = 2 });
        Assert.Equal(0, erg[0].Kennzahlen.Kollisionen);
        _ = Diagnose.Eingabedaten(d); _ = Diagnose.Stundenplan(d);
    }

    [Fact]
    public void Optimierung_grosse_Schule_laeuft_in_vertretbarer_Zeit_und_laesst_sich_abbrechen()
    {
        var d = GrosseSchule.Erzeugen();
        d.Stundenplan.Clear();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Schritte = 1, Seed = 1 });
        var dauer = sw.ElapsedMilliseconds;
        _out.WriteLine($"Große Schule (120 Lehrkräfte, 60 Klassen): {dauer} ms, Kollisionen {erg[0].Kennzahlen.Kollisionen}, nicht verplant {erg[0].Kennzahlen.NichtVerplant}");
        Assert.Equal(0, erg[0].Kennzahlen.Kollisionen);
        Assert.True(dauer < 120_000, $"{dauer} ms");
        using var cts = new CancellationTokenSource(200);
        sw.Restart();
        try { Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 4, Schritte = 5, Seed = 2 }, null, cts.Token); }
        catch (OperationCanceledException) { }
        _out.WriteLine($"Abbrechen nach 200 ms: Ende nach {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 15_000, $"Abbrechen dauerte {sw.ElapsedMilliseconds} ms");
    }
}
