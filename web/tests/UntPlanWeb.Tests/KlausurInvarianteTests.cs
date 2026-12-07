using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Klassen-, Lehrer- und Raumplan zeigen dieselbe Prüfung (Web und App beziehen die Karten vom selben Plandienst): Jede Lehrkraft auf der
/// Prüfungskarte der Klasse sieht in ihrem Plan in dieser Stunde die Prüfung und keinen Entfall der Klasse; eine Lehrkraft, deren Unterricht
/// wegen der Prüfung entfällt, steht nicht auf der Prüfungskarte. Die Lehrkraft, die die Prüfung in ihrer Stunde einträgt, führt Aufsicht.
/// Jeweils vorgemerkt (in UntPlanWeb eingetragen) und nach der Übernahme in UntPlan (Export des Desktops).
/// </summary>
public class KlausurInvarianteTests
{
    public static IEnumerable<object[]> Faelle() =>
        new[] { "mehrstündig", "vor der eigenen Stunde", "mehrstündig, Aufsicht belegt", "andere Aufsicht", "Teilung", "Doppelstunde", "weitere Aufsicht", "Parallelkurs" }
            .SelectMany(f => new[] { new object[] { f, false }, new object[] { f, true } });

    [Theory]
    [MemberData(nameof(Faelle))]
    public async Task Pruefung_in_allen_Plaenen_gleich(string fall, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new KlausurDesktopWebTests.Schule();
        var ts = new Lehrer { Id = x.D.NeueId(), Kurzname = "TS", Wochensoll = 25 };
        x.D.Lehrer.Add(ts);
        var pk = new Fach { Id = x.D.NeueId(), Kurzname = "PK" };
        x.D.Faecher.Add(pk);
        int von = 3, bis = 3;
        var aufsicht = new List<Lehrer> { x.CK };
        // Unterricht, der wegen der Prüfung entfällt (Lehrkraft und Stunde), und Unterricht, der daneben stattfindet
        var entfaellt = new List<(string L, int Stunde)>();
        var parallel = new List<(string L, int Stunde)>();
        void Stunde(Unterricht u, int st, Raum r) => x.D.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = x.TagIndex, Stunde = st, Raeume = new List<int?> { r.Id } });
        switch (fall)
        {
            case "mehrstündig":
                // Prüfung 3.–4. Stunde in der eigenen Stunde eingetragen; die 4. Stunde hat TS in der Klasse
                x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
                x.Unterricht("pk", 4, new[] { (ts, pk, x.Ing) }, x.B063);
                bis = 4;
                entfaellt.Add(("TS", 4));
                break;
            case "vor der eigenen Stunde":
                // wie gemeldet: die erste Stunde der Prüfung hat TS (PK, B063), die eigene Stunde folgt
                x.Unterricht("pk", 3, new[] { (ts, pk, x.Ing) }, x.B063);
                x.Unterricht("mik", 4, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
                bis = 4;
                entfaellt.Add(("TS", 3));
                break;
            case "mehrstündig, Aufsicht belegt":
                x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
                x.Unterricht("pk", 4, new[] { (ts, pk, x.Ing) }, x.B063);
                x.Unterricht("de", 4, new[] { (x.CK, x.De, x.Et) }, x.R1);
                bis = 4;
                entfaellt.Add(("TS", 4));
                break;
            case "andere Aufsicht":
                x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
                aufsicht = new() { x.ZZ };
                entfaellt.Add(("CK", 3));
                break;
            case "Teilung":
                x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing), (x.CK, x.Mik, x.Ing) }, x.B063, x.B063);
                break;
            case "Doppelstunde":
                Stunde(x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063), 4, x.B063);
                bis = 4;
                break;
            case "weitere Aufsicht":
                // in der Stunde von TS eingetragen, die Aufsicht übernimmt die Lehrkraft der Stunde
                x.Unterricht("pk", 3, new[] { (ts, pk, x.Ing) }, x.B063);
                aufsicht = new() { x.CK, ts };
                break;
            case "Parallelkurs":
                // 3. Stunde: eigener Kurs und Parallelkurs von TS; 4. Stunde nur TS – dort entfällt der Unterricht
                x.Unterricht("mik", 3, new[] { (x.CK, x.Mik, x.Ing) }, x.B063);
                Stunde(x.Unterricht("pk", 3, new[] { (ts, pk, x.Ing) }, x.R1), 4, x.R1);
                bis = 4;
                parallel.Add(("TS", 3));
                entfaellt.Add(("TS", 4));
                break;
        }
        Vertretungen.Aktualisieren(x.D, x.Tag);
        Func<string, string, List<Karte>> karten;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("ck", "test-passwort-1", Rollen.Lehrer, "CK", "CK");
            s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, von, bis, new[] { "ING12" }, new[] { "B063" },
                aufsicht.Select(l => l.Kurzname), "Klausur MIK", "");
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", von, bis, aufsicht[0], new[] { x.Ing }, new[] { x.B063 }, aufsicht.Skip(1).ToArray()));
            karten = await x.UebertragenAsync(s);
        }
        var alle = new[] { "CK", "TS", "ZZ" };
        string Plaene() => string.Join("\n", new[] { (Elementtyp.Klasse, "ING12"), (Elementtyp.Raum, "B063") }.Concat(alle.Select(l => (Elementtyp.Lehrer, l)))
            .Select(e => $"{e.Item2}: {KlausurDesktopWebTests.Text(karten(e.Item1, e.Item2))}"));
        static bool Ing(Karte k) => k.Klassen.Any(w => w.K == "ING12");
        for (var h = von; h <= bis; h++)
        {
            List<Karte> Am(string typ, string kurz) => karten(typ, kurz).Where(k => k.Von <= h && k.Bis >= h).ToList();
            var klasse = Am(Elementtyp.Klasse, "ING12");
            var pruefung = klasse.Where(k => k.Status == "klausur").ToList();
            Assert.True(pruefung.Count == 1, $"{h}. Stunde, ein Prüfungsblock:\n{Plaene()}");
            Assert.True(klasse.All(k => k.Status == "klausur" || parallel.Contains((k.Lehrer.FirstOrDefault()?.K ?? "", h))), $"{h}. Stunde:\n{Plaene()}");
            var raum = Am(Elementtyp.Raum, "B063").Where(k => k.Status == "klausur").ToList();
            Assert.True(raum.Count == 1, $"{h}. Stunde, Raum:\n{Plaene()}");
            var genannt = pruefung.Concat(raum).SelectMany(k => k.Lehrer).Select(w => w.K).Where(l => l.Length > 0).Distinct().ToList();
            // jede genannte Lehrkraft sieht die Prüfung, keinen Entfall der Klasse
            foreach (var l in genannt)
            {
                var plan = Am(Elementtyp.Lehrer, l);
                Assert.True(plan.Any(k => k.Status == "klausur" && Ing(k)), $"{h}. Stunde, {l} sieht die Prüfung nicht:\n{Plaene()}");
                Assert.False(plan.Any(k => k.Status is "entfall" or "abwesend" && Ing(k)), $"{h}. Stunde, {l} sieht einen Entfall:\n{Plaene()}");
            }
            // die Aufsicht (auch die Lehrkraft, die die Prüfung in ihrer Stunde eingetragen hat) sieht die Prüfung
            foreach (var a in aufsicht)
                Assert.True(Am(Elementtyp.Lehrer, a.Kurzname).Any(k => k.Status == "klausur" && Ing(k)), $"{h}. Stunde, Aufsicht {a.Kurzname}:\n{Plaene()}");
            // Lehrkräfte, deren Unterricht entfällt: Entfall im eigenen Plan, nicht auf der Prüfungskarte
            foreach (var l in alle)
            {
                var plan = Am(Elementtyp.Lehrer, l);
                if (plan.Any(k => k.Status == "entfall" && Ing(k))) Assert.DoesNotContain(l, genannt);
            }
            foreach (var (l, st) in entfaellt.Where(e => e.Stunde == h))
            {
                Assert.DoesNotContain(l, genannt);
                Assert.True(Am(Elementtyp.Lehrer, l).Any(k => k.Status == "entfall" && Ing(k)), $"{h}. Stunde, Entfall bei {l}:\n{Plaene()}");
            }
            foreach (var (l, st) in parallel.Where(e => e.Stunde == h))
                Assert.True(Am(Elementtyp.Lehrer, l).Any(k => k.Status == "regulaer" && Ing(k)), $"{h}. Stunde, Parallelkurs {l}:\n{Plaene()}");
        }
    }
}
