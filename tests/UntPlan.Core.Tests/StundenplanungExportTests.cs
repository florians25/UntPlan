using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Stundenplanung: Export (GPU, HTML, Info-Stundenplan, iCal) mit verplanter Schule.</summary>
public class StundenplanungExportTests
{
    [Fact]
    public void Gpu_Rundreise_uebernimmt_auch_den_Stundenplan()
    {
        var d = StundenplanungVerweiseTests.Verplant();
        var neu = Demo.NeueDatei("Import", "GY");
        Import.Gpu(neu, Export.Gpu(d));
        Assert.Equal(d.Stundenplan.Count, neu.Stundenplan.Count);
        // dieselben Zeitpunkte je Klasse
        string Schluessel(Schuldatei x) => string.Join("|", x.Stundenplan.Select(p =>
        {
            var u = x.Unterrichte.First(y => y.Id == p.UnterrichtId);
            var kl = string.Join(",", u.KlassenIds.Select(k => x.Klassen.First(c => c.Id == k).Kurzname).OrderBy(s => s));
            return $"{kl}@{p.Tag}/{p.Stunde}";
        }).OrderBy(s => s));
        Assert.Equal(Schluessel(d), Schluessel(neu));
    }

    [Fact]
    public void Html_und_iCal_fuer_alle_Elemente_ohne_Fehler()
    {
        var d = StundenplanungVerweiseTests.Verplant();
        foreach (var k in d.Klassen) Assert.Contains("<", Export.StundenplanHtml(d, ElementTyp.Klasse, k.Id));
        foreach (var l in d.Lehrer) Assert.Contains("<", Export.StundenplanHtml(d, ElementTyp.Lehrer, l.Id));
        foreach (var r in d.Raeume) Assert.Contains("<", Export.StundenplanHtml(d, ElementTyp.Raum, r.Id));
        Assert.NotEmpty(Export.InfoStundenplan(d));
        var von = d.Einstellungen.SchuljahrVon;
        var l0 = d.Lehrer.First(x => Stammdaten.Verwendung(d, x) > 0);
        var ical = Export.ICal(d, l0.Id, von, von.AddDays(13));
        Assert.Contains("BEGIN:VCALENDAR", ical);
        Assert.Contains("BEGIN:VEVENT", ical);
    }
}
