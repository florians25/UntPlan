using UntPlanWeb.Daten;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Antworten simulierter Lehrkräfte auf Mitteilungen von Benutzern (z. B. Rückfrage der Vertretungsplanung zur Krankmeldung): nach einer
/// realistischen Verzögerung (tagsüber Minuten bis Stunden, abends bzw. nachts erst am nächsten Morgen) eine kurze Antwort im Stil der
/// Lehrkraft, passend zur Frage (Aufgaben, Rückkehr, Klausur, Vertretung, sonst eine Bestätigung). Nur auf Mitteilungen ab dem Start der
/// Simulation, die eine Antwort erlauben.
/// </summary>
public sealed partial class Schulsimulation
{
    private IEnumerable<Ereignis> Antwortereignisse(Stand s, Simulationseinstellungen e, Weltstand w, DateTime start, DateTime bis)
    {
        var offen = _db.Liste($"""
            SELECT m.id, m.betreff, m.text, m.erstellt, e.benutzer_id, b.element FROM mitteilungen m
            JOIN mitteilung_empfaenger e ON e.mitteilung_id = m.id JOIN benutzer b ON b.id = e.benutzer_id
            WHERE b.login LIKE 'sim~l.%' AND m.absender_id NOT IN {SimKonten} AND m.entwurf = 0 AND m.keine_antwort = 0 AND m.erstellt >= @v
            """, r => (Id: r.Zahl("id"), Betreff: r.Text("betreff"), Text: r.Text("text"), Erstellt: DateTime.Parse(r.Text("erstellt")), Konto: r.Zahl("benutzer_id"), Lehrer: r.Text("element")),
            Db.P("@v", Zeit(new[] { start, bis.AddDays(-7) }.Max())));
        foreach (var m in offen.Where(m => !w.Ausgenommen.Contains(m.Lehrer) && s.Lehrer.ContainsKey(m.Lehrer)))
        {
            var z = Zufall.Fuer(w.Seed, "aw", m.Id, m.Lehrer);
            // gelegentlich keine Antwort (gelesen, aber nichts zu sagen)
            if (z.Chance(0.1)) continue;
            yield return new($"aw|{m.Id}|{m.Lehrer}", Antwortzeit(m.Erstellt, z), () => Antworten(s, e, w, m.Id, m.Betreff, m.Text, m.Lehrer, z));
        }
    }

    /// <summary>Tagsüber 10 Minuten bis 4 Stunden später, abends bis 21:30; sonst am nächsten Morgen bzw. nach dem Unterricht.</summary>
    private static DateTime Antwortzeit(DateTime erstellt, Zufall z)
    {
        var t = erstellt.AddMinutes(z.Gewichtet(new[] { (z.Zahl(10, 45), 40.0), (z.Zahl(45, 120), 35.0), (z.Zahl(120, 240), 25.0) }, x => x.Item2).Item1);
        if (t.Hour is >= 7 && t.TimeOfDay <= new TimeSpan(21, 30, 0)) return t;
        var tag = DateOnly.FromDateTime(t.Hour < 7 ? t : t.AddDays(1));
        return Um(tag, z.Chance(0.6) ? z.Zahl(6 * 60 + 30, 7 * 60 + 50) : z.Zahl(13 * 60 + 30, 16 * 60));
    }

    private void Antworten(Stand s, Simulationseinstellungen e, Weltstand w, int id, string betreff, string text, string lehrer, Zufall z)
    {
        if (_db.Wert("SELECT 1 FROM mitteilungen WHERE antwort_auf = @m AND absender_id = @a", Db.P("@m", id), Db.P("@a", LehrerKonto(s, lehrer).Id)) is not null)
            throw new InvalidOperationException("Bereits beantwortet.");
        var absender = Convert.ToInt32(_db.Wert("SELECT absender_id FROM mitteilungen WHERE id = @m", Db.P("@m", id)));
        var frage = $"{betreff} {text}".ToLowerInvariant();
        var heute = DateOnly.FromDateTime(_uhr.Jetzt);
        var ausfall = w.Ausfaelle.FirstOrDefault(a => Ci.Equals(a.Lehrer, lehrer) && a.Von <= heute.AddDays(3) && a.Bis >= heute);
        // Rückkehr wie zuletzt gemeldet (Erstmeldung bzw. letzte Verlängerung), nicht eine erst später gemeldete Verlängerung vorwegnehmen
        var ende = ausfall is null ? default : GenanntesEnde(s, e, w, ausfall, _uhr.Jetzt) ?? ausfall.EigeneTage[^1];
        var st = StilDer(w.Seed, lehrer);
        string inhalt;
        if (frage.Contains("aufgabe") || frage.Contains("material") || frage.Contains("arbeitsauftr"))
            inhalt = z.Wahl(new[] { "die Aufgaben liegen in Teams im Ordner der jeweiligen Klasse.", "die Arbeitsaufträge habe ich eben in Teams hochgeladen.",
                "für die Klassen liegt Material in meinem Fach im Lehrerzimmer.", "die Klassen wissen, woran sie weiterarbeiten, der Auftrag steht zusätzlich in Teams." });
        else if ((frage.Contains("wann") || frage.Contains("wieder") || frage.Contains("rückkehr") || frage.Contains("dauer")) && ausfall is not null)
            inhalt = ausfall.Art.Selbst
                ? $"nach jetzigem Stand bin ich {Tagwort(w.NaechsterEinsatz(lehrer, ende))} wieder da, ich melde mich, falls sich etwas ändert."
                : $"die Betreuung ist voraussichtlich bis einschließlich {Datum(ende)} nötig, danach bin ich wieder da.";
        else if (frage.Contains("klausur") || frage.Contains("klassenarbeit") || frage.Contains("prüfung"))
            inhalt = z.Wahl(new[] { "die Klausur liegt im Umschlag in meinem Fach, die Aufsicht muss nur austeilen und einsammeln.", "bitte die Klausur verschieben, ich gebe einen Nachtermin bekannt.",
                "die Aufgaben für die Klausur liegen im Sekretariat, Bearbeitungszeit 90 Minuten." });
        else if (frage.Contains("vertret") || frage.Contains("übernehm") || frage.Contains("einspring"))
            inhalt = z.Wahl(new[] { "ja, das übernehme ich gern.", "das passt, ich bin dann im Raum.", "leider habe ich da selbst Unterricht, vielleicht kann jemand anderes einspringen.",
                "geht klar, ich übernehme die Stunde." });
        else
            inhalt = z.Wahl(new[] { "danke für die Info, ich kümmere mich darum.", "alles klar, danke!", "danke, ist notiert.", "vielen Dank für die Rückmeldung.", "verstanden, danke für den Hinweis." });
        var antwort = Brief(s, lehrer, st, z, new[] { inhalt });
        var titel = betreff.StartsWith("AW:", StringComparison.OrdinalIgnoreCase) ? betreff : $"AW: {betreff}";
        _mit.Simulationszustellung(LehrerKonto(s, lehrer), new[] { absender }, titel.Length > 200 ? titel[..200] : titel, antwort, "", id);
    }
}
