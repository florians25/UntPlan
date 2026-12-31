using System.Text.Json;
using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Eine Stunde ist schon vertreten, verlegt, getauscht oder in einen anderen Raum gelegt, danach wird ihr Raum gesperrt (Raumabsenz oder
/// Veranstaltung im Raum): Der Raum ist offen („???“) und kehrt nach dem Ende der Sperre zurück.
/// </summary>
public class RaumsperreNachVertretungTests
{
    private sealed class Schule
    {
        public readonly Schuldatei D = Demo.NeueDatei("Raum", "GY");
        public readonly List<Lehrer> L = new();
        public readonly List<Klasse> K = new();
        public readonly List<Raum> R = new();
        public readonly DateOnly Tag;

        public Schule()
        {
            D.Lehrer.Clear(); D.Klassen.Clear(); D.Faecher.Clear(); D.Raeume.Clear(); D.Unterrichte.Clear(); D.Stundenplan.Clear();
            D.Vertretungen.Clear(); D.Abwesenheiten.Clear(); D.Veranstaltungen.Clear();
            D.Faecher.Add(new Fach { Id = D.NeueId(), Kurzname = "M" });
            for (var i = 0; i < 6; i++)
            {
                L.Add(new Lehrer { Id = D.NeueId(), Kurzname = "L" + i, Wochensoll = 25 });
                R.Add(new Raum { Id = D.NeueId(), Kurzname = "R" + i, Kapazitaet = 30 });
            }
            for (var i = 0; i < 3; i++) K.Add(new Klasse { Id = D.NeueId(), Kurzname = $"{5 + i}a", StammraumId = R[i].Id });
            D.Lehrer.AddRange(L); D.Klassen.AddRange(K); D.Raeume.AddRange(R);
            var tag = Kalender.NaechsterUnterrichtstag(D, D.Einstellungen.SchuljahrVon.AddDays(20));
            while (Kalender.TagIndex(D, tag) != 0) tag = Kalender.NaechsterUnterrichtstag(D, tag);
            Tag = tag;
        }

        public Unterricht U(int l, int k, int raum, int stunde)
        {
            var u = new Unterricht { Id = D.NeueId(), Wochenstunden = 1 };
            u.Zeilen.Add(new Kopplungszeile { LehrerId = L[l].Id, FachId = D.Faecher[0].Id, KlassenIds = { K[k].Id } });
            D.Unterrichte.Add(u);
            D.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = 0, Stunde = stunde, Raeume = new List<int?> { R[raum].Id } });
            return u;
        }

        /// <summary>Raum sperren; liefert das Aufheben der Sperre.</summary>
        public Action Sperren(int raum, int stunde, bool veranstaltung)
        {
            if (!veranstaltung)
            {
                var a = AbsenzVerwaltung.Speichern(D, new[] { new Abwesenheit { Art = AbwesenheitsArt.Raum, ElementId = R[raum].Id, Von = Tag, Bis = Tag, StundeVon = stunde, StundeBis = stunde } },
                    Array.Empty<Abwesenheit>()).Single();
                return () => AbsenzVerwaltung.Loeschen(D, new[] { a });
            }
            var va = new Veranstaltung { Id = D.NeueId(), Text = "Vortrag", Von = Tag, Bis = Tag, StundeVon = stunde, StundeBis = stunde, RaumIds = { R[raum].Id } };
            D.Veranstaltungen.Add(va);
            Vertretungen.Aktualisieren(D, Tag, Tag);
            return () => { D.Veranstaltungen.Remove(va); Vertretungen.Aktualisieren(D, Tag, Tag); };
        }

        public Vertretung Zeile(Unterricht u, int stunde) => D.Vertretungen.Single(v => v.Datum == Tag && v.Stunde == stunde && v.UnterrichtId == u.Id);

        public List<int> RaeumeVon(int unterrichtId, int stunde) =>
            Tagesplan.Berechnen(D, Tag).Stunde(stunde).Where(e => e.Findetstatt && (e.Unterricht?.Id ?? e.Vertretung?.UnterrichtId) == unterrichtId).SelectMany(e => e.RaumIds).ToList();

        public void Vertreten(Unterricht u, int l, int vertreter, int stunde)
        {
            AbsenzVerwaltung.Speichern(D, new[] { new Abwesenheit { Art = AbwesenheitsArt.Lehrer, ElementId = L[l].Id, Von = Tag, Bis = Tag } }, Array.Empty<Abwesenheit>());
            Vertretungen.VertreterSetzen(D, Zeile(u, stunde), L[vertreter].Id);
        }

        public void Raum(Unterricht u, int stunde, int raum, bool zusatz = false) =>
            Raumvertretungen.Zuordnen(D, u.Id, 0, Tag, new[] { stunde }, R[raum].Id, zusatz, RaumKollisionsLoesung.MitKollision);

        public void Verlegen(Unterricht u, int von, int nach, RaumMitnahme m) =>
            Tagesverlegung.Ausfuehren(D, Tagesverlegung.Analysieren(D, Tag, von, u.Id, null, 1, Tag, nach), VerlegeModus.Verlegen, "", new VerlegeRaumWahl(m));

        public void IstOffen(Vertretung v)
        {
            Assert.True(v.RaumOffen);
            Assert.Equal(Vertretungsanzeige.Offen, Vertretungsanzeige.NeuerRaum(D, v));
            var paket = UntPlanWebExport.PaketErstellen(D, Tag, new WebExportOptionen { TageVoraus = 1, TageZurueck = 0 });
            Assert.Equal("???", paket.Vertretungen.Single(x => x.Id == v.Id).NeuerRaum);
        }

        /// <summary>Erneutes Berechnen ändert nichts (auch nicht das Kennzeichen „geändert“).</summary>
        public void Stabil()
        {
            var vorher = JsonSerializer.Serialize(D.Vertretungen);
            Vertretungen.Aktualisieren(D, Tag, Tag);
            Assert.Equal(vorher, JsonSerializer.Serialize(D.Vertretungen));
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void VertretungMitErsatzraum(bool veranstaltung)
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Vertreten(u, 0, 1, 2);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, veranstaltung);
        var v = s.Zeile(u, 2);
        s.IstOffen(v);
        Assert.Equal(s.L[1].Id, v.VertreterId);
        Assert.Equal(!veranstaltung, v.RaumAbwesenheitId.HasValue);
        Assert.Empty(s.RaeumeVon(u.Id, 2));
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
        Assert.False(s.Zeile(u, 2).RaumGesperrt);
        s.Stabil();
    }

    [Theory, InlineData(false, RaumMitnahme.Mitnehmen, 4), InlineData(true, RaumMitnahme.Mitnehmen, 4), InlineData(false, RaumMitnahme.Belassen, 0), InlineData(true, RaumMitnahme.Belassen, 0)]
    public void VerlegteStunde(bool veranstaltung, RaumMitnahme mitnahme, int raum)
    {
        var s = new Schule();
        var u = s.U(0, 0, 4, 1);
        s.Verlegen(u, 1, 2, mitnahme);
        Assert.Equal(new[] { s.R[raum].Id }, s.RaeumeVon(u.Id, 2));
        var aufheben = s.Sperren(raum, 2, veranstaltung);
        s.IstOffen(s.Zeile(u, 2));
        Assert.Empty(s.RaeumeVon(u.Id, 2));
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[raum].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Fact]
    public void VerlegteStundeOhneEigenenRaumeintrag()
    {
        var s = new Schule();
        var u = s.U(0, 0, 4, 1);
        s.Verlegen(u, 1, 2, RaumMitnahme.Mitnehmen);
        s.Zeile(u, 2).VertretungsraumId = null;
        Assert.Equal(new[] { s.R[4].Id }, s.RaeumeVon(u.Id, 2));
        var aufheben = s.Sperren(4, 2, false);
        s.IstOffen(s.Zeile(u, 2));
        s.Stabil();
        aufheben();
        Assert.False(s.Zeile(u, 2).RaumOffen);
        Assert.Equal(new[] { s.R[4].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void GetauschteStunde(bool veranstaltung)
    {
        var s = new Schule();
        var a = s.U(0, 0, 3, 1);
        var b = s.U(1, 0, 4, 2);
        Vertretungen.Tauschen(s.D, a.Id, s.Tag, 1, b.Id, s.Tag, 2);
        var ziel = s.D.Vertretungen.Single(v => v.UnterrichtId == a.Id && v.Stunde == 2);
        var raum = s.R.FindIndex(r => r.Id == s.RaeumeVon(a.Id, 2).Single());
        s.Sperren(raum, 2, veranstaltung);
        s.IstOffen(ziel);
        Assert.Empty(s.RaeumeVon(a.Id, 2));
        s.Stabil();
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Raumaenderung(bool veranstaltung)
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, veranstaltung);
        s.IstOffen(s.Zeile(u, 2));
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Fact]
    public void ErsatzraumEinerRaumvertretungWirdEbenfallsGesperrt()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Sperren(0, 2, false);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, true);
        s.IstOffen(s.Zeile(u, 2));
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Sondereinsatz(bool veranstaltung)
    {
        var s = new Schule();
        var v = Vertretungen.Sondereinsatz(s.D, s.Tag, 2, 2, new[] { s.K[0].Id }, new[] { s.L[0].Id }, s.D.Faecher[0].Id, s.R[3].Id, "", "", null, "", false).Single();
        s.Sperren(3, 2, veranstaltung);
        s.IstOffen(v);
        s.Stabil();
    }

    [Fact]
    public void NurDerGesperrteZusatzraumEntfaellt()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Raum(u, 2, 3);
        s.Raum(u, 2, 4, zusatz: true);
        var aufheben = s.Sperren(4, 2, false);
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
        Assert.False(s.Zeile(u, 2).RaumOffen);
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[3].Id, s.R[4].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Fact]
    public void NeuGewaehlterRaumBleibtNachEndeDerSperre()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, false);
        s.Raum(u, 2, 5);
        Vertretungen.Aktualisieren(s.D, s.Tag, s.Tag);
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[5].Id }, s.RaeumeVon(u.Id, 2));
    }

    [Fact]
    public void InzwischenBelegterRaumKehrtNichtZurueck()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        var w = s.U(1, 1, 1, 2);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, false);
        s.Raum(w, 2, 3);
        aufheben();
        s.IstOffen(s.Zeile(u, 2));
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(w.Id, 2));
        s.Stabil();
    }

    [Fact]
    public void TrotzSperreZugeordneterRaumBleibt()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        var aufheben = s.Sperren(3, 2, false);
        s.Raum(u, 2, 3);
        Vertretungen.Aktualisieren(s.D, s.Tag, s.Tag);
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
        // die Bestätigung gilt nur für diese Sperre
        aufheben();
        s.Sperren(3, 2, true);
        s.IstOffen(s.Zeile(u, 2));
    }

    [Fact]
    public void AndereStundeUndEntfallBleibenUnberuehrt()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        s.Raum(u, 2, 3);
        s.Sperren(3, 5, false);
        Assert.Equal(new[] { s.R[3].Id }, s.RaeumeVon(u.Id, 2));
        Vertretungen.Entfallen(s.D, u.Id, 0, s.Tag, 2);
        s.Sperren(3, 2, false);
        Assert.False(s.Zeile(u, 2).RaumOffen);
    }

    [Fact]
    public void GekoppelteZeilenWerdenGemeinsamOffen()
    {
        var s = new Schule();
        var u = s.U(0, 0, 0, 2);
        u.Zeilen.Add(new Kopplungszeile { LehrerId = s.L[1].Id, FachId = s.D.Faecher[0].Id, KlassenIds = { s.K[1].Id } });
        s.D.Stundenplan.Single(p => p.UnterrichtId == u.Id).Raeume.Add(s.R[0].Id);
        s.Raum(u, 2, 3);
        var aufheben = s.Sperren(3, 2, false);
        Assert.Equal(2, s.D.Vertretungen.Count(v => v.UnterrichtId == u.Id && v.RaumOffen));
        s.Stabil();
        aufheben();
        Assert.Equal(new[] { s.R[3].Id, s.R[3].Id }, s.RaeumeVon(u.Id, 2));
    }
}
