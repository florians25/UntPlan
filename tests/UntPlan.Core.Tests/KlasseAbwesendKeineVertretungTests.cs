using UntPlan.Core;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Abwesende Lehrkraft und gleichzeitig abwesende Klasse (Veranstaltung bzw. Klassenabsenz): Für eine Stunde, deren Teilnehmer
/// alle abwesend sind, wird keine Vertretung gesucht. Die Stunde entfällt (Freisetzung bzw. Entfall), unabhängig davon, ob die
/// Absenz oder die Veranstaltung zuerst eingetragen wurde. Fehlt nur ein Teil der Teilnehmer, bleibt die Vertretung offen.
/// </summary>
public class KlasseAbwesendKeineVertretungTests
{
    private static bool Einfach(Schuldatei d, RegelStunde r) =>
        r.LehrerId.HasValue && r.KlassenIds.Count == 1 && r.Unterricht.Zeilen.Count == 1 && !Vertretungen.IstBereitschaftsfach(d, r.FachId)
        && !r.Unterricht.KeineVertretung && !(r.FachId is int f && d.Faecher.First(x => x.Id == f).KeineVertretung);

    /// <summary>
    /// Zwei Stunden derselben Lehrkraft mit derselben Klasse an einem Tag (andere Stunden), dazu eine Stunde der Lehrkraft mit einer anderen
    /// Klasse; ohne andere Unterrichte der Lehrkraft in diesen Stunden.
    /// </summary>
    private static (Schuldatei d, DateOnly tag, RegelStunde r1, RegelStunde r2, RegelStunde? fremd) Daten()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        for (var i = 0; i < 15; i++)
        {
            var regel = Tagesplan.Regulaer(d, tag);
            foreach (var g in regel.Where(r => Einfach(d, r)).GroupBy(r => r.LehrerId!.Value))
            {
                var eigene = regel.Where(r => r.LehrerId == g.Key).ToList();
                var einzeln = g.Where(r => eigene.Count(x => x.Stunde == r.Stunde) == 1).ToList();
                foreach (var r1 in einzeln)
                {
                    var r2 = einzeln.FirstOrDefault(x => x.Stunde != r1.Stunde && x.KlassenIds[0] == r1.KlassenIds[0]);
                    if (r2 is null) continue;
                    var fremd = einzeln.FirstOrDefault(x => x.KlassenIds[0] != r1.KlassenIds[0]);
                    return (d, tag, r1, r2, fremd);
                }
            }
            tag = Kalender.NaechsterUnterrichtstag(d, tag);
        }
        throw new InvalidOperationException("Keine passenden Stunden in den Testdaten.");
    }

    private static Vertretung? Zeile(Schuldatei d, DateOnly tag, RegelStunde r) =>
        d.Vertretungen.SingleOrDefault(v => v.Datum == tag && v.UnterrichtId == r.Unterricht.Id && v.ZeilenIndex == r.ZeilenIndex && v.Stunde == r.Stunde);

    private static Abwesenheit Krank(Schuldatei d, DateOnly tag, int lehrer) =>
        AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = lehrer, Von = tag, Bis = tag, Text = "krank" } },
            Array.Empty<Abwesenheit>()).Single();

    private static Veranstaltung Ausflug(Schuldatei d, DateOnly tag, int klasse, int von, int bis, params int[] lehrer)
    {
        var va = new Veranstaltung
        {
            Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = von, StundeBis = bis, KlassenIds = new() { klasse }, LehrerIds = lehrer.ToList(), Text = "Museumsbesuch",
        };
        d.Veranstaltungen.Add(va);
        Vertretungen.Aktualisieren(d, tag);
        return va;
    }

    /// <summary>Stunde entfällt wegen der abwesenden Klasse: keine offene Vertretung, in der Liste, im Plan und im Export.</summary>
    private static void Entfaellt(Schuldatei d, DateOnly tag, RegelStunde r)
    {
        var v = Zeile(d, tag, r);
        Assert.NotNull(v);
        Assert.True(v!.IstEntfall, $"Art {v.Art} statt Entfall bzw. Freisetzung");
        Assert.False(v.Offen);
        var e = Tagesplan.Berechnen(d, tag).Stunde(r.Stunde).Single(x => x.Regel?.Unterricht.Id == r.Unterricht.Id && x.Regel.ZeilenIndex == r.ZeilenIndex);
        Assert.NotEqual(TagesStatus.Offen, e.Status);
        var paket = UntPlanWebExport.PaketErstellen(d, tag);
        var webTag = paket.Tage.Single(t => t.Datum == tag.ToString("yyyy-MM-dd"));
        Assert.DoesNotContain(webTag.Stunden, x => x.Vertretung == v.Id && x.Status == "offen");
        Assert.DoesNotContain(d.Vertretungen, x => x.Datum == tag && x.Stunde == r.Stunde && x.UnterrichtId == r.Unterricht.Id && x.Offen);
    }

    private static void IstOffen(Schuldatei d, DateOnly tag, RegelStunde r)
    {
        var v = Zeile(d, tag, r);
        Assert.NotNull(v);
        Assert.True(v!.Offen || v.Art == VertretungsArt.EigenverantwortlichesArbeiten, $"Art {v.Art} statt offener Vertretung");
    }

    [Fact]
    public void A_KrankeLehrkraftKlasseInVeranstaltung_KeineOffeneVertretung()
    {
        var (d, tag, r1, _, _) = Daten();
        var va = new Veranstaltung { Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = r1.Stunde, StundeBis = r1.Stunde, KlassenIds = new() { r1.KlassenIds[0] }, Text = "Theaterbesuch" };
        d.Veranstaltungen.Add(va);
        Krank(d, tag, r1.LehrerId!.Value);
        Entfaellt(d, tag, r1);
        Assert.Equal(va.Id, Zeile(d, tag, r1)!.VeranstaltungId);
    }

    [Fact]
    public void B_VeranstaltungNachAbsenz_LoestOffeneVertretungAufUndZurueck()
    {
        var (d, tag, r1, r2, _) = Daten();
        Krank(d, tag, r1.LehrerId!.Value);
        IstOffen(d, tag, r1);
        var id = Zeile(d, tag, r1)!.Id;

        var va = Ausflug(d, tag, r1.KlassenIds[0], r1.Stunde, r1.Stunde);
        Entfaellt(d, tag, r1);
        Assert.Equal(id, Zeile(d, tag, r1)!.Id);
        IstOffen(d, tag, r2);

        // verkürzt (Stunde nicht mehr erfasst): wieder offen
        va.StundeVon = va.StundeBis = r2.Stunde;
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, r1);
        Entfaellt(d, tag, r2);

        // gelöscht: beide offen
        d.Veranstaltungen.Remove(va);
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, r1);
        IstOffen(d, tag, r2);
    }

    [Fact]
    public void B2_BearbeiteteOffeneVertretungEntfaelltBeiVeranstaltung()
    {
        var (d, tag, r1, _, _) = Daten();
        Krank(d, tag, r1.LehrerId!.Value);
        var v = Zeile(d, tag, r1)!;
        v.Text = "Aufgaben im Fach";
        Vertretungen.AlsGeaendertMarkieren(v);
        v.Bearbeitet = true;
        var va = Ausflug(d, tag, r1.KlassenIds[0], r1.Stunde, r1.Stunde);
        Entfaellt(d, tag, r1);
        d.Veranstaltungen.Remove(va);
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, r1);
    }

    [Fact]
    public void C_AbsenzNachVeranstaltung_KeineOffeneVertretung()
    {
        var (d, tag, r1, r2, _) = Daten();
        Ausflug(d, tag, r1.KlassenIds[0], 1, d.Zeitraster.StundenProTag);
        Assert.True(Zeile(d, tag, r1)!.IstEntfall);
        Krank(d, tag, r1.LehrerId!.Value);
        Entfaellt(d, tag, r1);
        Entfaellt(d, tag, r2);
    }

    [Fact]
    public void C2_KrankmeldungNachVeranstaltung_KeineOffeneVertretung()
    {
        var (d, tag, r1, r2, _) = Daten();
        Ausflug(d, tag, r1.KlassenIds[0], 1, d.Zeitraster.StundenProTag);
        AbsenzVerwaltung.MeldungEinarbeiten(d, new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = r1.LehrerId!.Value, Von = tag, Bis = tag });
        Entfaellt(d, tag, r1);
        Entfaellt(d, tag, r2);
    }

    [Fact]
    public void D_VeranstaltungNurEinzelneStunden_UebrigeBleibenOffen()
    {
        var (d, tag, r1, r2, fremd) = Daten();
        Krank(d, tag, r1.LehrerId!.Value);
        Ausflug(d, tag, r1.KlassenIds[0], r1.Stunde, r1.Stunde);
        Entfaellt(d, tag, r1);
        IstOffen(d, tag, r2);
        if (fremd != null) IstOffen(d, tag, fremd);
    }

    [Fact]
    public void F_BegleitendeLehrkraft_EigeneKlasseAlsVeranstaltung_UebrigeOffen()
    {
        var (d, tag, r1, r2, fremd) = Daten();
        var l = r1.LehrerId!.Value;
        Ausflug(d, tag, r1.KlassenIds[0], 1, d.Zeitraster.StundenProTag, l);
        var v1 = Zeile(d, tag, r1)!;
        Assert.True(v1.InVeranstaltung);
        Assert.False(v1.Offen);
        Assert.False(Zeile(d, tag, r2)!.Offen);
        if (fremd != null)
        {
            IstOffen(d, tag, fremd);
            // ist auch die andere Klasse unterwegs, entfällt auch diese Stunde
            Ausflug(d, tag, fremd.KlassenIds[0], fremd.Stunde, fremd.Stunde);
            Entfaellt(d, tag, fremd);
        }
    }

    [Fact]
    public void G_Klassenabsenz_KeineOffeneVertretung()
    {
        var (d, tag, r1, r2, _) = Daten();
        Krank(d, tag, r1.LehrerId!.Value);
        IstOffen(d, tag, r1);
        var abs = AbsenzVerwaltung.Speichern(d, new[] { new Abwesenheit { Art = AbwesenheitsArt.Klasse, ElementId = r1.KlassenIds[0], Von = tag, Bis = tag, StundeVon = r1.Stunde, StundeBis = r1.Stunde } },
            Array.Empty<Abwesenheit>());
        Entfaellt(d, tag, r1);
        IstOffen(d, tag, r2);
        AbsenzVerwaltung.Loeschen(d, abs);
        IstOffen(d, tag, r1);
    }

    /// <summary>Unterrichtszeile mit mindestens zwei Klassen (z. B. Religion klassenübergreifend).</summary>
    private static (Schuldatei d, DateOnly tag, RegelStunde r) MehrereKlassen()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        for (var i = 0; i < 15; i++)
        {
            var regel = Tagesplan.Regulaer(d, tag);
            var r = regel.FirstOrDefault(x => x.LehrerId.HasValue && x.KlassenIds.Count >= 2 && !Vertretungen.IstBereitschaftsfach(d, x.FachId)
                && !x.Unterricht.KeineVertretung && regel.Count(y => y.LehrerId == x.LehrerId && y.Stunde == x.Stunde) == 1);
            if (r != null) return (d, tag, r);
            tag = Kalender.NaechsterUnterrichtstag(d, tag);
        }
        // Testdaten ohne klassenübergreifenden Unterricht: eine zweite Klasse ergänzen
        var (d2, tag2, r1, _, _) = Daten();
        var zweite = d2.Klassen.First(k => k.Id != r1.KlassenIds[0]).Id;
        r1.Unterricht.Zeilen[r1.ZeilenIndex].KlassenIds.Add(zweite);
        Vertretungen.NachPlanaenderung(d2, tag2);
        var neu = Tagesplan.Regulaer(d2, tag2).First(x => x.Unterricht.Id == r1.Unterricht.Id && x.Stunde == r1.Stunde && x.ZeilenIndex == r1.ZeilenIndex);
        return (d2, tag2, neu);
    }

    [Fact]
    public void E_MehrereKlassen_NurWennAlleUnterwegs()
    {
        var (d, tag, r) = MehrereKlassen();
        Krank(d, tag, r.LehrerId!.Value);
        IstOffen(d, tag, r);
        var va = Ausflug(d, tag, r.KlassenIds[0], r.Stunde, r.Stunde);
        // ein Teil der Klassen bleibt: weiterhin offen
        IstOffen(d, tag, r);
        va.KlassenIds = r.KlassenIds.ToList();
        Vertretungen.Aktualisieren(d, tag);
        Entfaellt(d, tag, r);
    }

    /// <summary>Gekoppelter Unterricht mit zwei Lehrkräften und denselben Klassen (z. B. Sport getrennt nach Gruppen).</summary>
    private static (Schuldatei d, DateOnly tag, RegelStunde a, RegelStunde b) Kopplung()
    {
        var d = Testdaten.Verplant();
        var tag = Testdaten.Unterrichtstag(d);
        for (var i = 0; i < 15; i++)
        {
            var regel = Tagesplan.Regulaer(d, tag);
            foreach (var g in regel.Where(r => r.LehrerId.HasValue && !Vertretungen.IstBereitschaftsfach(d, r.FachId) && !r.Unterricht.KeineVertretung)
                         .GroupBy(r => (r.Unterricht.Id, r.Stunde)))
            {
                var l = g.ToList();
                if (l.Count < 2 || l.Select(x => x.LehrerId).Distinct().Count() < 2 || l.Any(x => x.KlassenIds.Count == 0)) continue;
                var a = l[0];
                var b = l.First(x => x.LehrerId != a.LehrerId);
                if (regel.Count(y => y.LehrerId == a.LehrerId && y.Stunde == a.Stunde) != 1) continue;
                return (d, tag, a, b);
            }
            tag = Kalender.NaechsterUnterrichtstag(d, tag);
        }
        throw new InvalidOperationException("Keine Kopplung in den Testdaten.");
    }

    [Fact]
    public void E_KlTeilMitSchuelergruppe_NurDieseGruppeEntfaellt()
    {
        var (d, tag, a, b) = Kopplung();
        a.Unterricht.Zeilen[a.ZeilenIndex].Schuelergruppe = "SportJ";
        b.Unterricht.Zeilen[b.ZeilenIndex].Schuelergruppe = "SportM";
        Krank(d, tag, a.LehrerId!.Value);
        IstOffen(d, tag, a);
        // nur die Gruppe der anderen Lehrkraft ist unterwegs: Vertretung bleibt offen
        var va = new Veranstaltung
        {
            Id = d.NeueId(), Von = tag, Bis = tag, StundeVon = a.Stunde, StundeBis = a.Stunde, KlassenteilIds = a.KlassenIds.Union(b.KlassenIds).ToList(),
            Schuelergruppe = "SportM", Text = "Turnier",
        };
        d.Veranstaltungen.Add(va);
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, a);
        // die Gruppe der kranken Lehrkraft ist unterwegs: keine Vertretung nötig
        va.Schuelergruppe = "SportJ";
        Vertretungen.Aktualisieren(d, tag);
        Entfaellt(d, tag, a);
        // die andere Lehrkraft unterrichtet ihre Gruppe weiter
        Assert.True(Zeile(d, tag, b) is null or { IstEntfall: false });
        // Kl-Teil ohne Schülergruppe: ein Teil der Klasse bleibt, die Vertretung ist offen
        va.Schuelergruppe = "";
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, a);
    }

    [Fact]
    public void E_KopplungNurEineKlasseUnterwegs_VertretungBleibtOffen()
    {
        var (d, tag, a, b) = Kopplung();
        var klassen = a.KlassenIds.Union(b.KlassenIds).ToList();
        Krank(d, tag, a.LehrerId!.Value);
        IstOffen(d, tag, a);
        var va = Ausflug(d, tag, a.KlassenIds[0], a.Stunde, a.Stunde);
        // die Zeile der kranken Lehrkraft hat weitere Klassen, die nicht unterwegs sind: offen
        if (a.KlassenIds.Count >= 2) IstOffen(d, tag, a);
        va.KlassenIds = klassen;
        Vertretungen.Aktualisieren(d, tag);
        Entfaellt(d, tag, a);
    }
    [Fact]
    public void H_KlausuraufsichtWaehrendKlasseUnterwegs_KeineOffeneVertretung()
    {
        var (d, tag, r1, _, _) = Daten();
        var l = r1.LehrerId!.Value;
        var andere = d.Klassen.First(k => k.Id != r1.KlassenIds[0]).Id;
        d.Klausuren.Add(new Klausur { Id = d.NeueId(), Name = "Arbeit", Datum = tag, StundeVon = r1.Stunde, StundeBis = r1.Stunde, KlassenIds = { andere }, LehrerIds = { l } });
        Vertretungen.Aktualisieren(d, tag);
        // Aufsicht hat eigenen Unterricht: offen
        IstOffen(d, tag, r1);
        Ausflug(d, tag, r1.KlassenIds[0], r1.Stunde, r1.Stunde);
        // die Klasse ist unterwegs: niemand muss ihren Unterricht übernehmen
        Entfaellt(d, tag, r1);
    }

    [Fact]
    public void I_RaumaenderungKrankeLehrkraftKlasseUnterwegs_KeineOffeneVertretung()
    {
        var (d, tag, r1, _, _) = Daten();
        var raum = d.Raeume.First(x => x.Id != r1.RaumId).Id;
        Vertretungen.RaumAendern(d, r1.Unterricht.Id, r1.ZeilenIndex, tag, r1.Stunde, raum, false);
        Krank(d, tag, r1.LehrerId!.Value);
        IstOffen(d, tag, r1);
        var va = Ausflug(d, tag, r1.KlassenIds[0], r1.Stunde, r1.Stunde);
        Entfaellt(d, tag, r1);
        d.Veranstaltungen.Remove(va);
        Vertretungen.Aktualisieren(d, tag);
        IstOffen(d, tag, r1);
    }
}
