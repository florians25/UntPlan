namespace UntPlanWeb.Dienste;

/// <summary>
/// Termine einer Klasse außerhalb des regulären Unterrichts, aus denen die Simulation Klassenbucheinträge macht (nur über vorhandene Wege: Lehrstoff
/// der Stunde, Anwesenheit mit Abwesenheitsgrund). Je Schuljahr regelbasiert und fest (Seed):
/// Exkursion (ganztägig), Klassenfahrt bzw. Studienfahrt (Jahrgang 6, 8, Q1), Betriebspraktikum (Jahrgang 9), Praktikumsphase (Berufsfachschule,
/// Ausbildungsvorbereitung), Wandertag (Sekundarstufe I, schulweit), Sportfest und Projekttage vor den Sommerferien (allgemeinbildend, schulweit).
/// Bei Fahrt, Exkursion, Wandertag und Praktikum ist die Klasse nicht im Unterricht (Grund Schulveranstaltung bzw. Praktikum); Sportfest und
/// Projekttage finden in der Schule statt.
/// </summary>
public sealed partial class Schulsimulation
{
    public sealed record Klassentermin(string Art, DateOnly Von, DateOnly Bis, string Text, bool Abwesend, string Grund);

    private readonly Dictionary<(string, string, long), List<Klassentermin>> _klassentermine = new();

    /// <summary>Termin der Klasse am Tag (null = regulärer Unterricht).</summary>
    public Klassentermin? KlassenterminAm(Stand s, Weltstand w, string klasse, DateOnly d) =>
        w.Klassentermine ? KlassentermineDer(s, w.Seed, klasse).FirstOrDefault(t => t.Von <= d && d <= t.Bis) : null;

    public List<Klassentermin> KlassentermineDer(Stand s, long seed, string klasse)
    {
        lock (_klassentermine)
        {
            if (_klassentermine.TryGetValue((s.Empfangen, klasse, seed), out var l)) return l;
            if (_klassentermine.Count > 4000) _klassentermine.Clear();
            return _klassentermine[(s.Empfangen, klasse, seed)] = KlassentermineBerechnen(s, seed, klasse);
        }
    }

    private List<Klassentermin> KlassentermineBerechnen(Stand s, long seed, string klasse)
    {
        var res = new List<Klassentermin>();
        var tage = Schuljahrestage(s);
        if (tage.Count < 60) return res;
        var bg = Bildungsgang(s, klasse);
        var tb = Textbaukasten.Standard;
        var z = Zufall.Fuer(seed, "klt", klasse);
        var (anfang, ende) = (tage[0], tage[^1]);
        var jahr = anfang.Year;
        var n = klasse.ToUpperInvariant();
        var jg = s.Klassen.TryGetValue(klasse, out var kk) && int.TryParse(kk.Jahrgang, out var j0) ? j0
            : klasse.Length > 0 && char.IsDigit(klasse[0]) && int.TryParse(new string(klasse.TakeWhile(char.IsDigit).ToArray()), out var j1) ? j1 : 0;
        var q1 = n.StartsWith("Q1", StringComparison.Ordinal);
        bool Frei(DateOnly a, DateOnly b) => res.All(t => b < t.Von || a > t.Bis);
        // zusammenhängende Schultage (ohne Ferien und Wochenenden dazwischen) im Fenster
        List<DateOnly>? Folge(DateOnly von, DateOnly bis, int laenge, Zufall zz)
        {
            var moeglich = new List<List<DateOnly>>();
            for (var i = 0; i + laenge <= tage.Count; i++)
            {
                if (tage[i] < von || tage[i + laenge - 1] > bis) continue;
                var f = tage.Skip(i).Take(laenge).ToList();
                // Montag bis Freitag einer Woche bzw. aufeinanderfolgende Wochen ohne Ferien
                if ((f[^1].DayNumber - f[0].DayNumber) > laenge + 2 * ((laenge + 4) / 5)) continue;
                // Fahrten und Praktika ab fünf Tagen beginnen montags
                if (laenge >= 5 && f[0].DayOfWeek != DayOfWeek.Monday) continue;
                if (Frei(f[0], f[^1])) moeglich.Add(f);
            }
            return moeglich.Count == 0 ? null : zz.Wahl(moeglich);
        }
        void Plus(string art, List<DateOnly>? f, string text, bool abwesend, string grund)
        {
            if (f is not null) res.Add(new(art, f[0], f[^1], text, abwesend, grund));
        }
        var allgemein = bg is "sek1u" or "sek1o" or "sek2";
        var sek1 = bg is "sek1u" or "sek1o";
        // schulweit: Wandertag (Ende September), Sportfest und Projekttage in den letzten beiden Wochen vor den Sommerferien
        var zs = Zufall.Fuer(seed, "klt-schule", s.Empfangen);
        var projekt = Folge(ende.AddDays(-16), ende.AddDays(-4), 3, zs);
        if (allgemein && projekt is not null)
            for (var i = 0; i < projekt.Count; i++)
                res.Add(new("Projekttage", projekt[i], projekt[i], $"Projekttage: {tb.Slots["projekt"][Math.Min(i, tb.Slots["projekt"].Count - 1)]}", false, ""));
        var sportfest = Folge(ende.AddDays(-22), ende.AddDays(-10), 1, zs);
        if (allgemein) Plus("Sportfest", sportfest, "Sportfest der Schule", false, "");
        var wandertag = Folge(new DateOnly(jahr, 9, 15), new DateOnly(jahr, 10, 5), 1, zs);
        if (sek1) Plus("Wandertag", wandertag, "Wandertag der Klasse", true, "S");
        // Klassenfahrt (6), Klassenfahrt (8), Studienfahrt (Q1), jeweils Montag bis Freitag bzw. drei Tage
        if (bg == "sek1u" && jg == 6) Plus("Klassenfahrt", Folge(new DateOnly(jahr + 1, 5, 4), new DateOnly(jahr + 1, 6, 26), 3, z),
            $"Klassenfahrt {tb.Fuellen("{fahrtunter}", z)}, kein Unterricht", true, "S");
        if (bg == "sek1o" && jg == 8) Plus("Klassenfahrt", Folge(new DateOnly(jahr, 9, 1), new DateOnly(jahr, 10, 10), 5, z),
            $"Klassenfahrt {tb.Fuellen("{fahrtmitte}", z)}, kein Unterricht", true, "S");
        if (bg == "sek2" && q1) Plus("Studienfahrt", Folge(new DateOnly(jahr, 9, 8), new DateOnly(jahr, 10, 10), 5, z),
            $"Studienfahrt {tb.Fuellen("{studienfahrt}", z)}, kein Unterricht", true, "S");
        // Praktika: Jahrgang 9 drei Wochen im Januar und Februar, Berufsfachschule und Ausbildungsvorbereitung zwei Wochen im Frühjahr
        if (bg == "sek1o" && jg == 9) Plus("Praktikum", Folge(new DateOnly(jahr + 1, 1, 12), new DateOnly(jahr + 1, 2, 27), 15, z),
            "Betriebspraktikum der Klasse, kein Unterricht", true, "P");
        if (bg is "bfs" or "av") Plus("Praktikum", Folge(new DateOnly(jahr + 1, 2, 23), new DateOnly(jahr + 1, 4, 30), 10, z),
            "Praktikumsphase der Klasse, kein Unterricht", true, "P");
        // Exkursionen (ganztägig): eine im Schuljahr, in der Oberstufe und den Vollzeit-Bildungsgängen des Berufskollegs teils zwei; nicht in der Berufsschule
        if (bg != "bs")
        {
            var ziel = bg is "sek1u" or "sek1o" ? "{zielsek}" : bg == "sek2" ? "{zieloberstufe}" : "{zielbk}";
            var anzahl = bg is "sek1u" or "sek1o" ? 1 : z.Chance(0.5) ? 2 : 1;
            for (var i = 0; i < anzahl; i++)
            {
                var hj = i == 0 ? (new DateOnly(jahr, 9, 20), new DateOnly(jahr, 12, 12)) : (new DateOnly(jahr + 1, 2, 20), new DateOnly(jahr + 1, 6, 12));
                if (anzahl == 1 && z.Chance(0.5)) hj = (new DateOnly(jahr + 1, 3, 2), new DateOnly(jahr + 1, 6, 12));
                Plus("Exkursion", Folge(hj.Item1, hj.Item2, 1, z), $"Exkursion: {tb.Fuellen(ziel, z)}", true, "S");
            }
        }
        return res.OrderBy(t => t.Von).ToList();
    }

    /// <summary>Unterrichtsgang in einzelnen Stunden passender Fächer (z. B. Biologie zum Teich, Deutsch in die Stadtbibliothek); null = keiner.</summary>
    public static string? Unterrichtsgang(string? gruppe, Zufall z)
    {
        var slot = gruppe switch
        {
            "biologie" => "{ugbio}", "erdkunde" => "{ugerdkunde}", "geschichte" => "{uggeschichte}", "religion" => "{ugreligion}", "kunst" => "{ugkunst}",
            "deutsch" => "{ugdeutsch}", "politik" or "sowi" => "{ugpolitik}", _ => null,
        };
        return slot is null ? null : $"Unterrichtsgang {Textbaukasten.Standard.Fuellen(slot, z)}";
    }
}
