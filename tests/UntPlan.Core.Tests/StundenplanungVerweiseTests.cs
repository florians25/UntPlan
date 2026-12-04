using System.Collections;
using System.Reflection;
using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Optimierung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Stundenplanung: Löschen von Stammdaten hinterlässt keine verwaisten Verweise (alle *Id- und *Ids-Felder der Datei).</summary>
public class StundenplanungVerweiseTests
{
    /// <summary>Alle int-Verweise (Eigenschaften „…Id“ bzw. „…Ids“, nicht die eigene „Id“) in der Datei mit Pfad.</summary>
    internal static List<(string Pfad, int Wert)> Verweise(object wurzel)
    {
        var liste = new List<(string, int)>();
        var gesehen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Gehe(object? o, string pfad, int tiefe)
        {
            if (o is null || tiefe > 12) return;
            var t = o.GetType();
            if (t.IsPrimitive || o is string || o is decimal || o is DateOnly || o is DateTime || o is TimeOnly || t.IsEnum) return;
            if (!t.IsValueType && !gesehen.Add(o)) return;
            if (o is IDictionary dict) { foreach (DictionaryEntry e in dict) Gehe(e.Value, $"{pfad}[{e.Key}]", tiefe + 1); return; }
            if (o is IEnumerable en) { var i = 0; foreach (var x in en) Gehe(x, $"{pfad}[{i++}]", tiefe + 1); return; }
            if (t.Namespace?.StartsWith("UntPlan.Core") != true) return;
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0 || !p.CanRead || !p.CanWrite) continue;
                object? w;
                try { w = p.GetValue(o); } catch { continue; }
                var name = p.Name;
                if (name != "Id" && name.EndsWith("Id") && w is int i1) liste.Add(($"{pfad}.{name}", i1));
                else if (name.EndsWith("Ids") && w is IEnumerable<int> ids) foreach (var x in ids) liste.Add(($"{pfad}.{name}", x));
                else Gehe(w, $"{pfad}.{name}", tiefe + 1);
            }
        }
        Gehe(wurzel, "d", 0);
        return liste;
    }

    /// <summary>Beispielschule mit einem vom Optimierer erzeugten Stundenplan (einmal je Testlauf).</summary>
    internal static Schuldatei Verplant() => _verplant.Value;
    private static readonly Lazy<Schuldatei> _verplant = new(() =>
    {
        var d = Demo.Beispielschule();
        var erg = Optimierer.Optimieren(d, new OptimierungsOptionen { Strategie = Strategie.A, AnzahlPlaene = 1, Schritte = 1, Seed = 1 });
        d.Stundenplan.Clear();
        d.Stundenplan.AddRange(erg[0].Plan.Select(p => p.Kopie()));
        return d;
    });

    public static IEnumerable<object[]> Typen() => new[] { ElementTyp.Klasse, ElementTyp.Lehrer, ElementTyp.Raum, ElementTyp.Fach, ElementTyp.Raumgruppe, ElementTyp.Gang, ElementTyp.Abteilung, ElementTyp.Abwesenheitsgrund }
        .Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(Typen))]
    public void Loeschen_hinterlaesst_keine_Verweise(ElementTyp typ)
    {
        var basis = Verplant();
        var fehler = new List<string>();
        foreach (var e0 in basis.AlleElemente(typ).ToList())
        {
            var d = Dokument.Klonen(basis);
            var e = d.AlleElemente(typ).First(x => x.Id == e0.Id);
            Stammdaten.Loeschen(d, e);
            foreach (var (pfad, wert) in Verweise(d).Where(v => v.Wert == e0.Id))
                fehler.Add($"{typ} {e0.Kurzname} ({e0.Id}): {pfad}");
        }
        Assert.True(fehler.Count == 0, string.Join("\n", fehler.Distinct().Take(40)));
    }

    [Fact]
    public void Verweissuche_findet_die_Verweise_der_Beispielschule()
    {
        var v = Verweise(Verplant());
        Assert.True(v.Any(x => x.Pfad.Contains(".KlassenIds")), string.Join("\n", v.Select(x => x.Pfad).Distinct().Take(30)) + $" ({v.Count})");
        Assert.True(v.Any(x => x.Pfad.EndsWith(".LehrerId")), string.Join("\n", v.Select(x => System.Text.RegularExpressions.Regex.Replace(x.Pfad, @"\[\d+\]", "[]")).Distinct()));
        Assert.Contains(v, x => x.Pfad.EndsWith(".UnterrichtId"));
        Assert.True(v.Count > 500, $"nur {v.Count} Verweise");
    }

    [Fact]
    public void Unterricht_loeschen_hinterlaesst_keine_Verweise()
    {
        var basis = Verplant();
        var fehler = new List<string>();
        foreach (var u0 in basis.Unterrichte.Take(60).ToList())
        {
            var d = Dokument.Klonen(basis);
            Stammdaten.UnterrichtLoeschen(d, u0.Id);
            foreach (var (pfad, wert) in Verweise(d).Where(v => v.Wert == u0.Id))
                fehler.Add($"U{u0.Id}: {pfad}");
        }
        Assert.True(fehler.Count == 0, string.Join("\n", fehler.Distinct().Take(40)));
    }
}
