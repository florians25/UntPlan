using UntPlanWeb.Daten;
using UntPlanWeb.Dienste;
using Xunit;

namespace UntPlanWeb.Tests;

/// <summary>
/// Folge- und Gesundmeldungen (nachgereichtes Ende, Verlängerung, früher zurück) gibt es nur, wenn die Erstmeldung desselben
/// Ausfalls tatsächlich verschickt wurde: auch bei Start mitten im Schuljahr, Neustart, längerer Pause (Nachholgrenze), geänderten Reglern bzw.
/// Ausnahmen und Nachpflegen. Verwaiste Meldungen aus älteren Versionen entfernt das Nachbessern.
/// </summary>
public class KrankmeldungFolgeTests
{
    private static Schulsimulation NeueInstanz(Testserver s) => new(s.Dienst<Db>(), s.Dienst<Uhr>(), s.Dienst<Einstellungen>(), s.Dienst<Paketdienst>(), s.Dienst<Plandienst>(),
        s.Dienst<Klassenbuchdienst>(), s.Dienst<Entschuldigungsdienst>(), s.Dienst<Mitteilungsdienst>(), s.Dienst<Benutzerdienst>(), s.Dienst<Rueckmeldungsdienst>(),
        s.Dienst<Listendienst>(), s.Dienst<Verwaltungsdienst>(), s.Dienst<Sprechtagdienst>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<Schulsimulation>.Instance);

    /// <summary>Gesendete Krankmeldungsereignisse (Schlüssel „km|Lehrkraft|Beginn|Art“).</summary>
    private static List<string> Gesendet(Db db) => db.Liste("SELECT schluessel FROM simulation_ereignisse WHERE schluessel LIKE 'km|%' AND ergebnis = 'ok'", r => r.Text("schluessel"));

    private static string Basis(string schluessel) => string.Join("|", schluessel.Split('|').Take(3));

    [Fact]
    public async Task Folgemeldungen_nur_nach_gesendeter_Erstmeldung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        // Start mitten im Schuljahr, nur Krankmeldungen
        uhr.Fest = new DateTime(2027, 1, 13, 10, 17, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false, Anfragen = false });
        var t = uhr.Fest!.Value;
        void Bis(DateTime ende, TimeSpan schritt)
        {
            for (; t < ende; t += schritt) { uhr.Fest = t; sim.Lauf(); }
        }
        Bis(new DateTime(2027, 2, 20), TimeSpan.FromHours(7));
        // Regler ändern (andere Ausfälle) und Lehrkräfte ausnehmen
        sim.Speichern(admin, sim.Laden() with { Intensitaet = new Simulationsintensitaet { Lehrerausfaelle = 250, LangeAusfaelle = 300 } });
        Bis(new DateTime(2027, 3, 10), TimeSpan.FromHours(5));
        // Server drei Wochen aus (Nachholgrenze 14 Tage), dann Neustart mit neuer Instanz
        t = new DateTime(2027, 4, 1, 18, 3, 0);
        sim = NeueInstanz(s);
        Bis(new DateTime(2027, 4, 20), TimeSpan.FromHours(9));
        sim.Speichern(admin, sim.Laden() with { Intensitaet = new Simulationsintensitaet() });
        sim.Nachpflegen(s.Dienst<Paketdienst>().Aktuell!, sim.Laden(), new DateOnly(2027, 1, 13), new DateOnly(2027, 4, 19));
        Bis(new DateTime(2027, 6, 30), TimeSpan.FromHours(11));

        var gesendet = Gesendet(db);
        var erste = gesendet.Where(x => x.EndsWith("|start", StringComparison.Ordinal)).Select(Basis).ToHashSet();
        var folge = gesendet.Where(x => !x.EndsWith("|start", StringComparison.Ordinal)).ToList();
        Assert.True(erste.Count > 20, $"{erste.Count}");
        Assert.True(folge.Count > 10, $"{folge.Count}");
        var verwaist = folge.Where(x => !erste.Contains(Basis(x))).ToList();
        Assert.True(verwaist.Count == 0, string.Join("\n", verwaist.Take(10)));
        // jede Folgemeldung kommt nach der Erstmeldung
        var zeit = db.Liste("SELECT schluessel, zeit FROM simulation_ereignisse WHERE schluessel LIKE 'km|%'", r => (S: r.Text("schluessel"), Z: r.Text("zeit"))).ToDictionary(x => x.S, x => x.Z);
        foreach (var f in folge) Assert.True(string.CompareOrdinal(zeit[Basis(f) + "|start"], zeit[f]) <= 0, f);
    }

    [Fact]
    public async Task Nachbessern_entfernt_verwaiste_Folgemeldung()
    {
        var s = await Testserver.StartenAsync();
        await using var _ = s;
        var uhr = s.Dienst<Uhr>();
        var db = s.Dienst<Db>();
        var admin = s.Dienst<Benutzerdienst>().NachLogin("admin")!;
        var sim = s.Dienst<Schulsimulation>();
        s.Dienst<Einstellungen>().Schreiben("simulation.einstellungen", """{"seed":4711}""");
        uhr.Fest = new DateTime(2026, 10, 12, 6, 30, 0);
        sim.Speichern(admin, new Simulationseinstellungen { Aktiv = true, Klassenbuch = false, Abwesenheiten = false, Entschuldigungen = false, Pruefungen = false,
            Sprechtag = false, Lehreraktionen = false, Anfragen = false });
        // laufend (nicht in einem Schritt nachgeholt: dabei entfallen Meldungen zu Ausfällen, die schon vorbei sind)
        for (var t = uhr.Jetzt.AddHours(6); t <= new DateTime(2026, 11, 20, 20, 0, 0); t = t.AddHours(6)) { uhr.Fest = t; sim.Lauf(); }
        // Folgemeldungen sind selten (Gesundmeldung nur bei früherer Rückkehr bzw. nach einer Meldung ohne Ende): Gesundmeldung oder Verlängerung
        var folge = Gesendet(db).First(x => x.EndsWith("|gesund", StringComparison.Ordinal) || x.Contains("|verl|", StringComparison.Ordinal));
        var lehrer = folge.Split('|')[1];
        var konto = sim.LehrerKonto(s.Dienst<Paketdienst>().Aktuell!, lehrer).Id;
        int Meldungen() => Convert.ToInt32(db.Wert("SELECT COUNT(*) FROM mitteilungen WHERE absender_id = @a", Db.P("@a", konto)));
        var vorher = Meldungen();
        // wie in älteren Versionen: Erstmeldung fehlt (Nachholgrenze), die Folgemeldung wurde trotzdem verschickt
        var start = Basis(folge) + "|start";
        var startZeit = db.Wert("SELECT zeit FROM simulation_ereignisse WHERE schluessel = @s", Db.P("@s", start))?.ToString();
        db.Ausfuehren("DELETE FROM mitteilungen WHERE absender_id = @a AND erstellt = @z", Db.P("@a", konto), Db.P("@z", startZeit));
        db.Ausfuehren("DELETE FROM simulation_ereignisse WHERE schluessel = @s", Db.P("@s", start));
        var verbleibend = Meldungen();
        Assert.True(verbleibend < vorher);
        sim.Nachbessern(s.Dienst<Paketdienst>().Aktuell!, sim.Laden(), new DateOnly(2026, 10, 12), new DateOnly(2026, 11, 20));
        Assert.DoesNotContain(folge, Gesendet(db));
        Assert.True(Meldungen() < verbleibend, "verwaiste Meldung entfernt");
    }
}
