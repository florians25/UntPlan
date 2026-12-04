using UntPlanWeb.Daten;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Bearbeitung offener Abwesenheiten durch die Klassenleitungen in festem Rhythmus: viele schauen täglich (morgens vor dem Unterricht, in der großen
/// Pause oder nachmittags), andere zwei- bis dreimal je Woche, wenige sammeln bis Freitag. Bei jedem Durchgang werden alle Abwesenheiten ihrer
/// Klassen bearbeitet, für die eine Entschuldigung vorliegt (entschuldigt), und Unentschuldigtes nach Ablauf der Frist (drei bis fünf Schultage,
/// bei Volljährigen am Berufskolleg drei) auf „nicht entschuldigt“ gesetzt. Gemeldete Krankheiten werden wie bisher sofort entschuldigt. Nur
/// simulierte Fehlzeiten, nie Einträge anderer Benutzer.
/// </summary>
public sealed partial class Schulsimulation
{
    /// <summary>Gewohnheit einer Klassenleitung: Wochentage (0 = Montag; leer = täglich), Minute des Durchgangs, Anteil vergessener Tage.</summary>
    public sealed record Klassenleitungsrhythmus(string Art, int[] Wochentage, int Minute);

    /// <summary>Rhythmus der Klassenleitung (für dieselbe Lehrkraft immer gleich).</summary>
    public static Klassenleitungsrhythmus RhythmusDer(long seed, string leitung)
    {
        var z = Zufall.Fuer(seed, "klrhythmus", leitung);
        var w = z.Wert();
        // Uhrzeit: morgens vor dem Unterricht, in der großen Pause bzw. nachmittags nach dem Unterricht
        var slot = z.Gewichtet(new[] { (7 * 60 + 15, 40.0), (9 * 60 + 40, 20.0), (13 * 60 + 40, 40.0) }, x => x.Item2).Item1;
        if (w < 0.65) return new("taeglich", Array.Empty<int>(), slot);
        if (w < 0.92) return new("mehrmals", z.Wahl(new[] { new[] { 0, 2, 4 }, new[] { 1, 3 }, new[] { 0, 3 }, new[] { 1, 4 }, new[] { 0, 2 } }), slot);
        return new("freitag", new[] { 4 }, 12 * 60 + 40);
    }

    /// <summary>Was mit einer Abwesenheit geschieht: Status (leer = bleibt offen) und ab welchem Schultag die Klassenleitung ihn setzen kann.</summary>
    public (string Status, DateOnly Ab) Entschuldigungsplan(Stand s, Weltstand w, Schuelerausfall a)
    {
        var z = Zufall.Fuer(w.Seed, "en", a.SchuelerId, a.Von);
        // Intensität: Faktor auf den Anteil entschuldigter Fehlzeiten bzw. auf den Verzug
        var fe = Simulationsintensitaet.F(w.Intensitaet.Entschuldigungen);
        var status = a.Art switch
        {
            "verspaetet" => a.Grund == "Z" ? z.Gewichtet(new[] { ("entschuldigt", 85.0 * fe), ("unentschuldigt", 12.0), ("", 3.0) }, x => x.Item2).Item1
                : z.Gewichtet(new[] { ("entschuldigt", 40.0 * fe), ("unentschuldigt", 55.0), ("", 5.0) }, x => x.Item2).Item1,
            "arzt" => z.Gewichtet(new[] { ("entschuldigt", 95.0 * fe), ("", 5.0) }, x => x.Item2).Item1,
            "betrieb" => z.Gewichtet(new[] { ("entschuldigt", 45.0 * fe), ("unentschuldigt", 50.0), ("", 5.0) }, x => x.Item2).Item1,
            _ => z.Gewichtet(new[] { ("entschuldigt", 85.0 * fe), ("unentschuldigt", 10.0), ("", 5.0) }, x => x.Item2).Item1,
        };
        var bg = Bildungsgang(s, a.Klasse);
        // Entschuldigung liegt nach null bis vier Schultagen vor (Bahn bzw. Bus meist gleich), Frist für Unentschuldigtes drei bis fünf Schultage
        // (Volljährige am Berufskolleg drei)
        var verzug = status == "unentschuldigt" ? (Volljaehrig(bg, a.SchuelerId) && bg is not ("sek1u" or "sek1o" or "sek2") ? 3 : z.Zahl(3, 4))
            : a.Art == "verspaetet" && a.Grund == "Z" ? z.Zahl(0, 1) : z.Gewichtet(new[] { (0, 35.0), (1, 35.0), (2, 20.0), (3, 7.0), (4, 3.0) }, x => x.Item2).Item1;
        if (status == "entschuldigt" && w.Intensitaet.Entschuldigungsverzug != 100) verzug = (int)Math.Round(verzug * Simulationsintensitaet.F(w.Intensitaet.Entschuldigungsverzug));
        var ab = w.Schultag(a.Bis, verzug);
        // längere Krankheit: meist melden sich Eltern bzw. Volljährige während der Krankheit (Anruf, Mail, Rückfrage der Klassenleitung), dann
        // werden die bisherigen Tage schon nach zwei Schultagen entschuldigt, die weiteren laufend
        if (status == "entschuldigt" && a.Art == "krank" && a.Tage.Count >= 3 && z.Chance(0.85)) ab = new[] { ab, w.Schultag(a.Von, 1) }.Min();
        return (status, ab);
    }

    /// <summary>Durchgänge der Klassenleitungen an einem Schultag (je Klassenleitung höchstens einer, laut Rhythmus).</summary>
    private IEnumerable<Ereignis> Klassenleitungsdurchgaenge(Stand s, Simulationseinstellungen e, Weltstand w, DateOnly d)
    {
        if (!w.Schultag(d)) yield break;
        var leitungen = s.Klassen.Keys.Select(k => Klassenleitung(s, w, k)).OfType<string>().Distinct(Ci).Order(StringComparer.Ordinal);
        foreach (var l in leitungen)
        {
            var r = RhythmusDer(w.Seed, l);
            var wt = Plandienst.TagIndex(d);
            // Freitagssammler bzw. feste Tage: ist der Tag kein Schultag, der nächste Schultag
            var heute = r.Wochentage.Length == 0 || r.Wochentage.Contains(wt) || (r.Wochentage.Contains(Plandienst.TagIndex(d.AddDays(-1))) && !w.Schultag(d.AddDays(-1)));
            var z = Zufall.Fuer(w.Seed, "kld", l, d);
            // gelegentlich vergessen bzw. keine Zeit
            if (!heute || z.Chance(0.1)) continue;
            var zeit = Um(d, Math.Max(7 * 60, r.Minute + z.Zahl(-10, 25)));
            yield return new($"en|kl|{l}|{d:yyyy-MM-dd}", zeit, () => Durchgang(s, w, l));
        }
    }

    /// <summary>Ein Durchgang: offene simulierte Fehlzeiten der eigenen Klassen bearbeiten, soweit Entschuldigung bzw. Fristablauf vorliegen.</summary>
    private void Durchgang(Stand s, Weltstand w, string leitung)
    {
        var heute = DateOnly.FromDateTime(_uhr.Jetzt);
        if (w.Krank(leitung, heute, 1)) throw new InvalidOperationException("Die Klassenleitung ist krank.");
        // eigene Klassen und Klassen, deren Klassenleitung krank ist und für die sie die Stellvertretung ist
        var klassen = s.Klassen.Keys.Where(k => Klassenleitungen(s, w, k) is var kl && kl.Count > 0
            && (Ci.Equals(kl[0], leitung) || (kl.Count > 1 && Ci.Equals(kl[1], leitung) && w.Krank(kl[0], heute, 1)))).ToHashSet(Ci);
        var n = Bearbeiten(s, w, klassen, leitung, heute);
        if (n == 0) throw new InvalidOperationException("Keine offenen Fehlzeiten mit Entschuldigung bzw. abgelaufener Frist.");
    }

    /// <summary>Bearbeitet offene simulierte Fehlzeiten der Klassen der Klassenleitung (bzw. aller Klassen, wenn leer) bis zum Tag; Anzahl der Abwesenheiten.</summary>
    private int Bearbeiten(Stand s, Weltstand w, HashSet<string>? nur, string? leitung, DateOnly heute)
    {
        var klassen = nur ?? s.Klassen.Keys.Where(k => Klassenleitung(s, w, k) is not null).ToHashSet(Ci);
        if (klassen.Count == 0) return 0;
        var offen = _db.Liste($"""
            SELECT id, schueler_id, datum, klasse FROM fehlzeiten WHERE status = 'offen' AND datum <= @h AND benutzer_id IN {SimKonten}
            """, r => (Id: r.Zahl("id"), Schueler: r.Zahl("schueler_id"), Datum: DateOnly.Parse(r.Text("datum")), Klasse: r.Text("klasse")), Db.P("@h", heute))
            .Where(x => klassen.Contains(x.Klasse)).ToList();
        var n = 0;
        foreach (var g in offen.GroupBy(x => w.SchuelerAm.TryGetValue((x.Schueler, x.Datum), out var a) ? a : null))
        {
            if (g.Key is not { } a) continue;
            var (status, ab) = Entschuldigungsplan(s, w, a);
            if (status.Length == 0 || ab > heute) continue;
            var kl = leitung ?? Klassenleitung(s, w, a.Klasse);
            if (kl is null) continue;
            var z = Zufall.Fuer(w.Seed, "en", a.SchuelerId, a.Von);
            z.Wert(); z.Wert();
            var (text, nachweis) = EntschuldigungText(a, status, z, Bildungsgang(s, a.Klasse));
            try { _ent.AbwesenheitEntschuldigen(LehrerKonto(s, kl), s, g.Select(x => x.Id).ToList(), status, text, Plandienst.Iso(heute), nachweis); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentException) { continue; }
            if (status == "entschuldigt" && Convert.ToInt32(_db.Wert("SELECT COUNT(*) FROM abwesenheitsgruende WHERE kurz = @k", Db.P("@k", a.Grund)) ?? 0) > 0)
                foreach (var x in g) _db.Ausfuehren("UPDATE fehlzeiten SET grund = @g WHERE id = @i", Db.P("@g", a.Grund), Db.P("@i", x.Id));
            n++;
        }
        return n;
    }
}
