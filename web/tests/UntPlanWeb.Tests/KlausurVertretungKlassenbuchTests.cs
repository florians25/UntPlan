using System.Text.Json;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Vertretung als Aufsicht einer Prüfung (Lehrkraft der Stunde krank): Die Prüfungskarte im Plan der Vertretung gehört zum ersetzten
/// Unterricht, damit Details und Klassenbuch geöffnet und Einträge gespeichert werden können.
/// </summary>
public class KlausurVertretungKlassenbuchTests
{
    private static readonly DateOnly Tag = new(2026, 10, 15);

    [Fact]
    public async Task Vertretung_der_Aufsicht_hat_Klassenbuch_der_Pruefungsstunde()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        Assert.True((await s.PaketSendenAsync(KlausurAbwesenheitTests.Paket("FIS"))).IsSuccessStatusCode);
        var st = s.Dienst<Paketdienst>().Aktuell!;
        var k = Assert.Single(s.Dienst<Plandienst>().Karten(st, Tag, Elementtyp.Lehrer, "FIS").Where(k => k.Von <= 9 && k.Bis >= 9));
        Assert.Equal("klausur", k.Status);
        Assert.Equal(910, k.Unterricht);

        var b = s.Dienst<Benutzerdienst>().Anlegen("fis", "test-passwort", "lehrer", "FIS", "FIS");
        var kb = s.Dienst<Klassenbuchdienst>();
        Assert.NotNull(kb.StundeKarte(b, st, Tag, 9, 910));
        var daten = JsonSerializer.SerializeToElement(kb.Anwesenheit(b, st, Tag, 9, 910));
        Assert.True(daten.GetProperty("darf").GetBoolean());
        var e = kb.Speichern(b, st, Tag, 9, 910, "Klassenarbeit geschrieben", "", null, "");
        Assert.Equal("FIS", e.Lehrer);

        // eine fremde Lehrkraft ohne Bezug zur Stunde darf nicht eintragen
        var fremd = s.Dienst<Benutzerdienst>().Anlegen("sne", "test-passwort", "lehrer", "SNE", "SNE");
        Assert.False(JsonSerializer.SerializeToElement(kb.Anwesenheit(fremd, st, Tag, 9, 910)).GetProperty("darf").GetBoolean());
    }
}
