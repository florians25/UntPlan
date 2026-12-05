using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Raum für vier gewählte Stunden, in denen er nur in zwei Stunden belegt ist: jede Stunde wird einzeln geprüft.</summary>
public class RaumMehrereStundenTests
{
    private sealed record Fall(Schuldatei D, DateOnly Tag, Raum Raum, List<Vertretung> Zeilen, List<int> Frei, List<int> Belegt);

    /// <summary>Sucht einen Raum, der in zwei Stunden belegt und in zwei Stunden frei ist, und je Stunde eine Unterrichtsstunde in einem anderen Raum.</summary>
    private static Fall Aufbauen()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var tp = Tagesplan.Berechnen(d, tag);
        var normale = Tagesplan.Regulaer(d, tag).Where(r => r.LehrerId.HasValue && r.RaumId.HasValue && !Vertretungen.IstBereitschaftsfach(d, r.FachId)
                                                           && r.Unterricht.Zeilen.Count == 1 && string.IsNullOrEmpty(r.Unterricht.Band)).ToList();
        var stunden = normale.Select(x => x.Stunde).Distinct().OrderBy(x => x).ToList();
        foreach (var raum in d.Raeume.Where(x => !x.Ignorieren))
        {
            RegelStunde? Kandidat(int s) => normale.FirstOrDefault(r => r.Stunde == s && r.RaumId != raum.Id &&
                tp.Stunde(s).Count(e => e.Findetstatt && e.Unterricht?.Id == r.Unterricht.Id) == 1);
            bool Belegt(int s, RegelStunde r) => tp.Stunde(s).Any(e => e.Findetstatt && e.RaumIds.Contains(raum.Id) && e.Unterricht?.Id != r.Unterricht.Id);
            var belegt = stunden.Where(s => Kandidat(s) is { } r && Belegt(s, r)).Take(2).ToList();
            var frei = stunden.Where(s => Kandidat(s) is { } r && !tp.Stunde(s).Any(e => e.RaumIds.Contains(raum.Id))).Take(2).ToList();
            if (belegt.Count < 2 || frei.Count < 2) continue;
            var zeilen = new List<Vertretung>();
            foreach (var s in frei.Concat(belegt).OrderBy(x => x))
            {
                var r = Kandidat(s)!;
                var plan = Tagesplan.Berechnen(d, tag);
                zeilen.Add(Raumvertretungen.ZeileFuer(d, plan, plan.Stunde(s).Single(e => e.Findetstatt && e.Unterricht?.Id == r.Unterricht.Id)));
            }
            return new Fall(d, tag, raum, zeilen, frei, belegt);
        }
        throw new InvalidOperationException("Kein passender Raum in den Testdaten.");
    }

    [Fact]
    public void PruefungJeStundeErkenntZweiFreieUndZweiBelegteStunden()
    {
        var f = Aufbauen();
        var p = Raumvertretungen.Pruefen(f.D, f.Zeilen, f.Raum.Id);
        Assert.Equal(4, p.Count);
        Assert.Equal(f.Frei.OrderBy(x => x), p.Where(x => x.Frei).Select(x => x.Zeile.Stunde).OrderBy(x => x));
        Assert.Equal(f.Belegt.OrderBy(x => x), p.Where(x => !x.Frei).Select(x => x.Zeile.Stunde).OrderBy(x => x));
        Assert.All(p.Where(x => !x.Frei), x => Assert.NotEmpty(x.Belegung));

        var text = Raumvertretungen.KollisionsText(f.D, f.Raum, p);
        Assert.Contains($"Der Raum {f.Raum.Kurzname} ist am {f.Tag.Day}.{f.Tag.Month}. in der {Raumvertretungen.StundenText(f.Belegt)} Stunde nicht frei (2 von 4 gewählten Stunden).", text);
        Assert.Contains($"Frei ist der Raum am {f.Tag.Day}.{f.Tag.Month}. in der {Raumvertretungen.StundenText(f.Frei)} Stunde.", text);
        foreach (var s in f.Belegt) Assert.Contains($"{s}. Stunde: Unt. ", text);
    }

    [Fact]
    public void RaumvorschlaegeZeigenTeilweiseFreienRaum()
    {
        var f = Aufbauen();
        // ohne „besetzte Räume“: der Raum erscheint trotzdem, gekennzeichnet als in 2 von 4 Stunden belegt
        var m = Raumvertretungen.MoeglicheRaeume(f.D, f.Zeilen, false).Single(x => x.Raum.Id == f.Raum.Id);
        Assert.True(m.Besetzt);
        Assert.True(m.Teilweise);
        Assert.Equal(2, m.BesetzteStunden);
        Assert.Equal(4, m.StundenAnzahl);
        Assert.Equal("2/4", m.BesetztText);
        Assert.Equal(f.Belegt.OrderBy(x => x), m.NichtFreieZeiten.Select(x => x.Stunde));
        // eine einzelne belegte Stunde: weiterhin nicht in der Liste der freien Räume, mit besetzten Räumen voll belegt
        var eine = f.Zeilen.Where(z => f.Belegt.Contains(z.Stunde)).Take(1).ToList();
        Assert.DoesNotContain(Raumvertretungen.MoeglicheRaeume(f.D, eine, false), x => x.Raum.Id == f.Raum.Id);
        var voll = Raumvertretungen.MoeglicheRaeume(f.D, eine, true).Single(x => x.Raum.Id == f.Raum.Id);
        Assert.False(voll.Teilweise);
        Assert.Equal("✔", voll.BesetztText);
        // nur die beiden belegten Stunden: in keiner frei, also nicht unter den freien Räumen
        var belegt = f.Zeilen.Where(z => f.Belegt.Contains(z.Stunde)).ToList();
        Assert.DoesNotContain(Raumvertretungen.MoeglicheRaeume(f.D, belegt, false), x => x.Raum.Id == f.Raum.Id);
    }

    [Fact]
    public void NurFreieStundenVerplantRaumNurDort()
    {
        var f = Aufbauen();
        var vorher = f.Zeilen.ToDictionary(z => z.Id, z => z.VertretungsraumId);
        Raumvertretungen.Zuordnen(f.D, f.Zeilen, f.Raum.Id, false, RaumKollisionsLoesung.NurFreieStunden);
        foreach (var z in f.Zeilen)
            if (f.Frei.Contains(z.Stunde)) Assert.Equal(f.Raum.Id, z.VertretungsraumId);
            else Assert.Equal(vorher[z.Id], z.VertretungsraumId);
        var tp = Tagesplan.Berechnen(f.D, f.Tag);
        foreach (var s in f.Belegt)
        {
            // der belegende Unterricht behält den Raum, keine Kollision
            Assert.Single(tp.Stunde(s), e => e.Findetstatt && e.RaumIds.Contains(f.Raum.Id));
            Assert.DoesNotContain(tp.Stunde(s), e => e.Findetstatt && e.Vertretung != null && f.Zeilen.Contains(e.Vertretung) && e.RaumIds.Contains(f.Raum.Id));
        }
        foreach (var s in f.Frei) Assert.Contains(tp.Stunde(s), e => e.Findetstatt && e.Vertretung != null && f.Zeilen.Contains(e.Vertretung) && e.RaumIds.Contains(f.Raum.Id));
    }

    [Fact]
    public void OhneKollisionVerplantAlleVierStundenUndVerdraengtNurInBelegten()
    {
        var f = Aufbauen();
        var geaendert = Raumvertretungen.Zuordnen(f.D, f.Zeilen, f.Raum.Id, false, RaumKollisionsLoesung.OhneKollision);
        Assert.All(f.Zeilen, z => Assert.Equal(f.Raum.Id, z.VertretungsraumId));
        // in den beiden belegten Stunden verliert der andere Unterricht den Raum (offene Raumvertretung)
        Assert.Equal(2, geaendert.Count(w => !f.Zeilen.Contains(w) && w.RaumVerdraengt));
    }

    [Fact]
    public void BlockzuordnungMitNurFreienStundenUeberspringtBelegteStunde()
    {
        var f = Aufbauen();
        var z = f.Zeilen.First(x => f.Belegt.Contains(x.Stunde));
        var vorher = z.VertretungsraumId;
        var res = Raumvertretungen.Zuordnen(f.D, z.UnterrichtId!.Value, z.ZeilenIndex, f.Tag, new[] { z.Stunde }, f.Raum.Id, false, RaumKollisionsLoesung.NurFreieStunden);
        Assert.Empty(res);
        Assert.Equal(vorher, z.VertretungsraumId);
    }

    [Fact]
    public void StundenTextAufzaehlung()
    {
        Assert.Equal("3.", Raumvertretungen.StundenText(new[] { 3 }));
        Assert.Equal("3. und 4.", Raumvertretungen.StundenText(new[] { 4, 3 }));
        Assert.Equal("1., 3. und 4.", Raumvertretungen.StundenText(new[] { 1, 3, 4 }));
    }
}
