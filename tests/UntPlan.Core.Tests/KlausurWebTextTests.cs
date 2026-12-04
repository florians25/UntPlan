using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Kennzeichnungen einer Prüfung („Klausuraufsicht: Name“ an der Prüfungszeile, „Klausuraufsicht“ am eigenen Unterricht der Aufsicht,
/// „Klausur Name“ am entfallenden Unterricht) stehen nur in der Vertretungsliste des Desktops. An UntPlanWeb geht die Prüfung über ihre
/// eigenen Daten (Termin mit Name und Angaben); als Vertretungstext geht nur ein vom Planer eingegebener Text hinaus.
/// </summary>
public class KlausurWebTextTests
{
    [Fact]
    public void Kennzeichnungen_der_Pruefung_sind_kein_Vertretungstext_im_Paket()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var regel = Tagesplan.Regulaer(d, tag);
        var r = regel.First(x => x.LehrerId.HasValue && x.KlassenIds.Count > 0 && regel.Count(y => y.Stunde == x.Stunde && y.KlassenIds.Intersect(x.KlassenIds).Any()) == 1);
        var tp = Tagesplan.Berechnen(d, tag);
        // Aufsicht mit eigenem Unterricht in einer anderen Stunde des Tages: dort „Klausuraufsicht“
        var aufsicht = d.Lehrer.First(l => tp.VonLehrer(l.Id).Any(e => e.Findetstatt && e.Stunde == r.Stunde) && l.Id != r.LehrerId);
        var k = new Klausur
        {
            Id = d.NeueId(), Name = "Klausur FB", Text = "Klausur: Fachbez. Unterricht", Datum = tag, StundeVon = r.Stunde, StundeBis = r.Stunde,
            KlassenIds = r.KlassenIds.ToList(), LehrerIds = { aufsicht.Id }, UnterrichtId = r.Unterricht.Id,
        };
        d.Klausuren.Add(k);
        Vertretungen.Aktualisieren(d, tag);
        // Aufsicht wird krank: Prüfungszeile als offene Klausuraufsicht gekennzeichnet (Desktop)
        AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = aufsicht.Id, Von = tag, Bis = tag } }, Array.Empty<Abwesenheit>());
        var zeilen = d.Vertretungen.Where(v => v.Datum == tag && v.KlausurId == k.Id).ToList();
        Assert.Contains(zeilen, v => v.Text == "Klausuraufsicht: Klausur FB Klausur: Fachbez. Unterricht");
        Assert.All(zeilen, v => Assert.True(Klausurabsage.IstAutomatischerText(d, v), v.Text));

        var p = UntPlanWebExport.PaketErstellen(d, tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        Assert.DoesNotContain(p.Vertretungen, v => v.Text.Contains("Klausur"));
        Assert.DoesNotContain(p.Tage.SelectMany(t => t.Stunden), x => x.Text.Contains("Klausur"));
        var termin = Assert.Single(p.Termine, t => t.Art == "klausur" && t.Id == k.Id);
        Assert.Equal("Klausur FB", termin.Titel);
        Assert.Equal("Klausur: Fachbez. Unterricht", termin.Text);

        // vom Planer eingegebener Text an der Prüfungszeile geht als Vertretungstext hinaus
        var pz = d.Vertretungen.First(v => v.Datum == tag && v.KlausurId == k.Id && v.Art == VertretungsArt.Klausur);
        pz.Text = "Bitte Taschenrechner mitbringen";
        Assert.False(Klausurabsage.IstAutomatischerText(d, pz));
        p = UntPlanWebExport.PaketErstellen(d, tag, new WebExportOptionen { TageZurueck = 0, TageVoraus = 1 });
        Assert.Contains(p.Tage.SelectMany(t => t.Stunden), x => x.Text == "Bitte Taschenrechner mitbringen");
    }
}
