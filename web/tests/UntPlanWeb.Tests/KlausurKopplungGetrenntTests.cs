using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlanWeb.Dienste;

namespace UntPlanWeb.Tests;

/// <summary>
/// Prüfungen bleiben auch bei Kopplungen bzw. parallelem Unterricht getrennte Blöcke: Hat die Klasse zur selben Zeit zwei Blöcke (z. B. ET bei
/// ZZ und MPT bei CK im selben Raum, als Kopplung eines Unterrichts oder als zwei Unterrichte), wird nur der Teil der Aufsicht zur Prüfung –
/// mit genau ihren Lehrkräften. Der Block der anderen Lehrkraft bleibt in Klassen-, Lehrer- und Raumplan als regulärer Block daneben stehen,
/// nach der Übernahme in UntPlan ebenso wie bei einer erst vorgemerkten Prüfung.
/// </summary>
public class KlausurKopplungGetrenntTests
{
    private static List<Karte> Stunde3(Func<string, string, List<Karte>> karten, string typ, string kurz) => karten(typ, kurz).Where(k => k.Von <= 3 && k.Bis >= 3).ToList();

    private static List<string> Lehrer(Karte k) => k.Lehrer.Select(w => w.K).Where(l => l.Length > 0).ToList();

    [Theory]
    [InlineData("Kopplung", "ZZ", false)]
    [InlineData("Kopplung", "ZZ", true)]
    [InlineData("Kopplung", "CK", false)]
    [InlineData("Kopplung", "CK", true)]
    [InlineData("getrennt", "ZZ", false)]
    [InlineData("getrennt", "ZZ", true)]
    [InlineData("getrennt", "CK", false)]
    [InlineData("getrennt", "CK", true)]
    [InlineData("Teamteaching", "ZZ", false)]
    [InlineData("Teamteaching", "ZZ", true)]
    public async Task Pruefung_eines_Teils_laesst_den_anderen_Block_daneben_stehen(string aufbau, string aufsicht, bool vorgemerkt)
    {
        await using var s = await Testserver.StartenAsync(mitPaket: false);
        var x = new KlausurDesktopWebTests.Schule();
        var et = new Fach { Id = x.D.NeueId(), Kurzname = "ET" };
        var mpt = aufbau == "Teamteaching" ? et : new Fach { Id = x.D.NeueId(), Kurzname = "MPT" };
        x.D.Faecher.Add(et);
        if (mpt != et) x.D.Faecher.Add(mpt);
        if (aufbau == "getrennt")
        {
            x.Unterricht("et", 3, new[] { (x.ZZ, et, x.Ing) }, x.B063);
            x.Unterricht("mpt", 3, new[] { (x.CK, mpt, x.Ing) }, x.B063);
        }
        else x.Unterricht("k", 3, new[] { (x.ZZ, et, x.Ing), (x.CK, mpt, x.Ing) }, x.B063);
        Vertretungen.Aktualisieren(x.D, x.Tag);
        var a = aufsicht == "ZZ" ? x.ZZ : x.CK;
        var andere = aufsicht == "ZZ" ? "CK" : "ZZ";
        Func<string, string, List<Karte>> karten;
        if (vorgemerkt)
        {
            await x.UebertragenAsync(s);
            var bd = s.Dienst<Benutzerdienst>();
            var b = bd.Anlegen("lk", "test-passwort-1", Rollen.Lehrer, aufsicht, aufsicht);
            var m = s.Dienst<Rueckmeldungsdienst>().Klausur(s.Dienst<Paketdienst>().Aktuell!, bd.Holen(b.Id)!, x.Tag, 3, 3, new[] { "ING12" }, new[] { "B063" }, new[] { aufsicht }, "Klausur ET", "");
            Assert.Equal(new[] { "ING12" }, m.Klassen);
            var stand = s.Dienst<Paketdienst>().Aktuell!;
            karten = (typ, kurz) => s.Dienst<Plandienst>().Karten(stand, x.Tag, typ, kurz, s.Dienst<Rueckmeldungsdienst>().Vorgemerkt(x.Tag, stand));
        }
        else
        {
            x.Uebernehmen(x.Pruefung("p1", 3, 3, a, new[] { x.Ing }, new[] { x.B063 }));
            // nur die Aufsicht ist in der Prüfung; die Zeile der anderen Lehrkraft bleibt regulär (weder Entfall noch zweite Aufsicht)
            Assert.DoesNotContain(x.D.Vertretungen, v => v.Datum == x.Tag && v.Stunde == 3 && (v.LehrerId == (andere == "CK" ? x.CK : x.ZZ).Id || v.VertreterId == (andere == "CK" ? x.CK : x.ZZ).Id));
            karten = await x.UebertragenAsync(s);
        }
        foreach (var (typ, kurz) in new[] { (Elementtyp.Klasse, "ING12"), (Elementtyp.Raum, "B063"), (Elementtyp.Lehrer, aufsicht), (Elementtyp.Lehrer, andere) })
        {
            var liste = Stunde3(karten, typ, kurz);
            var info = $"{typ} {kurz}: {KlausurDesktopWebTests.Text(liste)}";
            var pruefungen = liste.Where(k => k.Status == "klausur").ToList();
            var regulaer = liste.Where(k => k.Status != "klausur").ToList();
            if (kurz == andere)
            {
                // Plan der anderen Lehrkraft: nur ihr eigener Block, regulär
                Assert.True(pruefungen.Count == 0, info);
                var r = Assert.Single(regulaer);
                Assert.Equal("regulaer", r.Status);
                Assert.Equal(new[] { andere }, Lehrer(r));
                continue;
            }
            // genau eine Prüfungskarte – nur mit der Aufsicht
            var p = Assert.Single(pruefungen);
            Assert.True(Lehrer(p).SequenceEqual(new[] { aufsicht }), info);
            Assert.Equal(new[] { "ING12" }, p.Klassen.Select(w => w.K));
            if (kurz == aufsicht) { Assert.True(regulaer.Count == 0, info); continue; }
            // Klassen- und Raumplan: daneben der reguläre Block der anderen Lehrkraft
            var block = Assert.Single(regulaer);
            Assert.True(block.Status == "regulaer" && Lehrer(block).SequenceEqual(new[] { andere }), info);
            Assert.Equal(andere == "CK" ? mpt.Kurzname : et.Kurzname, block.Fach);
            Assert.Equal(new[] { "B063" }, block.Raeume.Select(w => w.K));
        }
    }
}
