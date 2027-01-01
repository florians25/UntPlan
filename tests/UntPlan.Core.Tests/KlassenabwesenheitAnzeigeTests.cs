using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>Veranstaltung einer Klasse mit einer teilnehmenden Lehrkraft: Unterricht der Klasse entfällt, gemeinsamer Unterricht nur in ihrem Plan.</summary>
public class KlassenabwesenheitAnzeigeTests
{
    private static (Schuldatei d, DateOnly tag, List<RegelStunde> stunden, int klasse, Veranstaltung va) Projekttag()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        var regel = Tagesplan.Regulaer(d, tag);
        var klasse = regel.Where(r => r.KlassenIds.Count == 1 && r.LehrerId.HasValue).GroupBy(r => r.KlassenIds[0])
            .First(g => g.Select(r => r.LehrerId).Distinct().Count() > 1).Key;
        var stunden = regel.Where(r => r.KlassenIds.Contains(klasse) && !Vertretungen.IstBereitschaftsfach(d, r.FachId)).ToList();
        var va = new Veranstaltung
        {
            Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = 1, StundeBis = 99, KlassenIds = new() { klasse },
            LehrerIds = new() { stunden.First(r => r.LehrerId.HasValue).LehrerId!.Value }, Text = "Projekttag",
        };
        d.Veranstaltungen.Add(va);
        return (d, tag, stunden, klasse, va);
    }

    [Fact]
    public void GanzeKlasseKeinUnterrichtFindetMehrStatt()
    {
        var (d, tag, stunden, klasse, _) = Projekttag();
        Vertretungen.Aktualisieren(d, tag);
        var tp = Tagesplan.Berechnen(d, tag);
        Assert.NotEmpty(stunden);
        foreach (var e in tp.Eintraege.Where(e => e.Regel?.KlassenIds.Contains(klasse) == true))
            Assert.Equal(TagesStatus.Entfall, Klassenabwesenheit.Anzeige(d, tag, klasse, e).Status);
        // die Veranstaltung selbst bleibt stehen
        Assert.All(tp.Eintraege.Where(e => e.Vertretung?.Art == VertretungsArt.Veranstaltung), e => Assert.Same(e, Klassenabwesenheit.Anzeige(d, tag, klasse, e)));
    }

    [Fact]
    public void GemeinsameStundeEntfaelltNurImPlanDerAbwesendenKlasse()
    {
        var (d, tag, stunden, klasse, va) = Projekttag();
        var r = stunden.First(x => x.KlassenIds.Count == 1 && x.LehrerId.HasValue && !va.LehrerIds.Contains(x.LehrerId.Value));
        var andere = d.Klassen.First(k => k.Id != klasse).Id;
        r.Zeile.KlassenIds.Add(andere);
        Vertretungen.Aktualisieren(d, tag);
        var e = Tagesplan.Berechnen(d, tag).Eintraege.Single(x => x.Regel?.Unterricht.Id == r.Unterricht.Id && x.Regel.ZeilenIndex == r.ZeilenIndex && x.Stunde == r.Stunde);
        Assert.Equal(TagesStatus.Regulaer, e.Status);
        Assert.Equal(TagesStatus.Entfall, Klassenabwesenheit.Anzeige(d, tag, klasse, e).Status);
        Assert.Same(e, Klassenabwesenheit.Anzeige(d, tag, andere, e));
        // andere Stunde bzw. anderer Tag: unverändert
        va.Von = va.Bis = tag.AddDays(7);
        Assert.Same(e, Klassenabwesenheit.Anzeige(d, tag, klasse, e));
    }

    [Fact]
    public void KlTeilLaesstUnterrichtStehenUndGanzeKlasseNimmtIhnHeraus()
    {
        var (d, tag, stunden, klasse, va) = Projekttag();
        VeranstaltungsAuswahl.Uebernehmen(va, VeranstaltungsAuswahl.Feld.Klassenteil, new[] { klasse });
        Vertretungen.Aktualisieren(d, tag);
        var r = stunden.First(x => x.KlassenIds.Count == 1 && x.LehrerId.HasValue && !va.LehrerIds.Contains(x.LehrerId.Value));
        TagesEintrag Eintrag() => Tagesplan.Berechnen(d, tag).Eintraege.Single(x => x.Regel?.Unterricht.Id == r.Unterricht.Id && x.Regel.ZeilenIndex == r.ZeilenIndex && x.Stunde == r.Stunde);
        Assert.Equal(TagesStatus.Regulaer, Klassenabwesenheit.Anzeige(d, tag, klasse, Eintrag()).Status);

        // „Ganze Klasse nimmt teil“
        VeranstaltungsAuswahl.Uebernehmen(va, VeranstaltungsAuswahl.Feld.Klassen, va.KlassenteilIds.ToList());
        Assert.Empty(va.KlassenteilIds);
        Vertretungen.Aktualisieren(d, tag);
        Assert.Equal(TagesStatus.Entfall, Eintrag().Status);
    }
}
