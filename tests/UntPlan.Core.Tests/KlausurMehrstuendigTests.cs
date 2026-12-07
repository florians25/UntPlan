using UntPlan.Core.Austausch;
using UntPlan.Core.Model;
using UntPlan.Core.Vertretungsplanung;
using UntPlan.Web.Contracts;
using Xunit;

namespace UntPlan.Core.Tests;

/// <summary>
/// Prüfung aus UntPlanWeb über mehrere Stunden, deren weitere Stunde eine andere Lehrkraft in der Klasse hat: Dieser Unterricht ist kein
/// Parallelkurs – er entfällt, die Aufsicht führt die Prüfung. Nur Unterricht zur selben Zeit wie der eigene Unterricht der Aufsicht bleibt.
/// </summary>
public class KlausurMehrstuendigTests
{
    private readonly Schuldatei _d = Demo.NeueDatei("Test", "BK");
    private readonly Lehrer _ck, _ts;
    private readonly Klasse _ing;
    private readonly Fach _mik, _pk;
    private readonly Raum _b063, _r1;
    private readonly DateOnly _tag;

    public KlausurMehrstuendigTests()
    {
        _d.Lehrer.Clear(); _d.Klassen.Clear(); _d.Raeume.Clear(); _d.Unterrichte.Clear(); _d.Stundenplan.Clear();
        _ck = new Lehrer { Id = _d.NeueId(), Kurzname = "CK", Wochensoll = 25 };
        _ts = new Lehrer { Id = _d.NeueId(), Kurzname = "TS", Wochensoll = 25 };
        _ing = new Klasse { Id = _d.NeueId(), Kurzname = "ING12" };
        _mik = new Fach { Id = _d.NeueId(), Kurzname = "MIK" };
        _pk = new Fach { Id = _d.NeueId(), Kurzname = "PK" };
        _b063 = new Raum { Id = _d.NeueId(), Kurzname = "B063" };
        _r1 = new Raum { Id = _d.NeueId(), Kurzname = "R1" };
        _d.Lehrer.AddRange(new[] { _ck, _ts }); _d.Klassen.Add(_ing); _d.Faecher.AddRange(new[] { _mik, _pk }); _d.Raeume.AddRange(new[] { _b063, _r1 });
        _tag = Kalender.Montag(Kalender.NaechsterUnterrichtstag(_d, _d.Einstellungen.SchuljahrVon.AddDays(21)));
        while (!Kalender.IstUnterrichtstag(_d, _tag)) _tag = _tag.AddDays(7);
    }

    private Unterricht Unterricht(Lehrer l, Fach f, Raum r, params int[] stunden)
    {
        var u = new Unterricht { Id = _d.NeueId(), Wochenstunden = stunden.Length };
        u.Zeilen.Add(new Kopplungszeile { LehrerId = l.Id, FachId = f.Id, KlassenIds = { _ing.Id } });
        _d.Unterrichte.Add(u);
        foreach (var s in stunden) _d.Stundenplan.Add(new Planstunde { UnterrichtId = u.Id, Tag = Kalender.TagIndex(_d, _tag), Stunde = s, Raeume = new List<int?> { r.Id } });
        return u;
    }

    private Klausur Uebernehmen(int von, int bis)
    {
        Vertretungen.Aktualisieren(_d, _tag);
        var m = new WebRueckmeldung
        {
            Id = "p1", Typ = WebRueckmeldungsTypen.Klausur, Lehrer = "CK", Von = _tag.ToString("yyyy-MM-dd"), StundeVon = von, StundeBis = bis,
            Klassen = { "ING12" }, Raeume = { "B063" }, Titel = "Klausur MIK", Absender = "Lehrkraft CK",
        };
        var (_, nein) = StundenplanAenderungen.Uebernehmen(_d, StundenplanAenderungen.Analysieren(_d, new[] { m }, _tag.AddDays(-1), _tag.AddDays(1), false), "test");
        Assert.Empty(nein);
        return Assert.Single(_d.Klausuren);
    }

    private List<Vertretung> Am(int stunde) => _d.Vertretungen.Where(v => v.Datum == _tag && v.Stunde == stunde).ToList();

    [Fact]
    public void Weitere_Stunde_einer_anderen_Lehrkraft_entfaellt()
    {
        Unterricht(_ck, _mik, _b063, 3);
        var pk = Unterricht(_ts, _pk, _b063, 4);
        var k = Uebernehmen(3, 4);
        Assert.True(k.UnterrichtEntfaellt);
        Assert.Null(k.UnterrichtId);
        Assert.Contains(Am(4), v => v.Art == VertretungsArt.Klausur && v.VertreterId == _ck.Id);
        var e = Assert.Single(Am(4), v => v.UnterrichtId == pk.Id);
        Assert.Equal(VertretungsArt.Entfall, e.Art);
        Assert.Equal(k.Id, e.KlausurId);
    }

    [Fact]
    public void Parallelkurs_bleibt_nur_neben_der_Stunde_der_Aufsicht()
    {
        var mik = Unterricht(_ck, _mik, _b063, 3);
        var pk = Unterricht(_ts, _pk, _r1, 3, 4);
        var k = Uebernehmen(3, 4);
        Assert.False(k.UnterrichtEntfaellt);
        Assert.Equal(mik.Id, k.UnterrichtId);
        // 3. Stunde: Parallelkurs findet statt
        Assert.DoesNotContain(Am(3), v => v.UnterrichtId == pk.Id);
        // 4. Stunde: kein eigener Unterricht der Aufsicht – der Unterricht der Klasse entfällt, die Aufsicht führt die Prüfung
        var e = Assert.Single(Am(4), v => v.UnterrichtId == pk.Id);
        Assert.Equal(VertretungsArt.Entfall, e.Art);
        Assert.Equal(k.Id, e.KlausurId);
        Assert.Contains(Am(4), v => v.Art == VertretungsArt.Klausur && v.VertreterId == _ck.Id);
        // der Raum des entfallenen Unterrichts ist für die Prüfung frei, der des Parallelkurses in der 3. Stunde belegt nur dort
        Assert.DoesNotContain(Klausurraeume.Belegungen(_d, k), b => b.Stunde == 4);
    }

    [Fact]
    public void Aeltere_Zuordnung_als_Parallelkurs_wird_beim_Export_korrigiert()
    {
        var mik = Unterricht(_ck, _mik, _b063, 3);
        var pk = Unterricht(_ts, _pk, _b063, 4);
        var k = Uebernehmen(3, 4);
        // Stand älterer Importe: andere Stunde als Parallelkurs gewertet
        k.UnterrichtId = mik.Id;
        k.UnterrichtEntfaellt = false;
        if (_tag >= DateOnly.FromDateTime(DateTime.Today))
        {
            Assert.Equal(1, StundenplanAenderungen.ImportierteKlausurenZuordnen(_d));
            Assert.True(k.UnterrichtEntfaellt);
        }
        // auch ohne Korrektur der Zuordnung: in der 4. Stunde entfällt der Unterricht der Klasse
        Vertretungen.Aktualisieren(_d, _tag);
        Assert.Equal(VertretungsArt.Entfall, Assert.Single(Am(4), v => v.UnterrichtId == pk.Id).Art);
    }
}
