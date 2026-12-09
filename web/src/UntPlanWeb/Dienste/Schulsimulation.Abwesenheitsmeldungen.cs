using System.Globalization;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Abwesenheitsmeldungen der simulierten Lehrkräfte über „Abwesenheit melden“ in UntPlanWeb (Rückmeldung „absenz“, von UntPlan mit „Absenzen*“
/// als Absenz übernommen) und Rückmeldungen „wieder anwesend“. Ein Teil der Ausfälle (<see cref="Simulationsintensitaet.Abwesenheitsmeldungen"/>)
/// wird so zusätzlich zur Mitteilung an die Verteilerliste gemeldet, ein Teil davon (<see cref="Simulationsintensitaet.UnsaubereMeldungen"/>)
/// so unsauber wie im echten Leben:
/// <list type="bullet">
/// <item><c>doppelt</c>: dieselbe Meldung ein zweites Mal abgeschickt.</item>
/// <item><c>gesamt</c>: Verlängerung als neue Meldung über den ganzen Zeitraum ab dem ersten Tag (überlappt die erste Meldung).</item>
/// <item><c>kalender</c>: Zeitraum bis zum Tag vor dem nächsten Unterrichtstag der Lehrkraft (Wochenende, Feiertage, Ferien, freie Tage).</item>
/// <item><c>frei</c>: Beginn schon am freien Tag davor („seit Samstag krank“).</item>
/// <item><c>nachtraeglich</c>: erst nach Beginn des Ausfalls gemeldet (rückwirkend).</item>
/// <item><c>frueher</c>: länger gemeldet als tatsächlich krank, am Vortag der Rückkehr „wieder anwesend“ (bzw., solange die Meldung noch nicht
///   übernommen ist, zurückgezogen und mit dem richtigen Ende neu gemeldet).</item>
/// <item><c>korrektur</c>: zunächst zu kurz gemeldet, kurz darauf mit dem richtigen Ende noch einmal.</item>
/// <item><c>eingetragen</c>: Meldung zu einer Absenz, die die Vertretungsplanung schon eingetragen hat.</item>
/// </list>
/// Teilausfälle (Arzttermin, später kommen, früher gehen) werden mit Stunden gemeldet. Schlüssel „kw|Lehrkraft|Beginn|…“.
/// </summary>
public sealed partial class Schulsimulation
{
    /// <summary>Geplante Meldung: Art „melden“ (Abwesenheit von–bis, Stunden) bzw. „anwesend“ (ab Von, 1. Stunde).</summary>
    public sealed record Abwesenheitsmeldung(string Schluessel, string Lehrer, DateTime Zeit, string Art, DateOnly Von, DateOnly Bis, int? StundeVon, int? StundeBis,
        string Variante, Ausfall Ausfall);

    public static readonly string[] Meldungsvarianten = { "doppelt", "gesamt", "kalender", "frei", "nachtraeglich", "frueher", "korrektur" };

    /// <summary>Alle geplanten Abwesenheitsmeldungen im Zeitraum (Tests und Vorschau), ohne sie zu senden.</summary>
    public List<Abwesenheitsmeldung> Abwesenheitsmeldungsplan(Stand s, Simulationseinstellungen e, DateTime von, DateTime bis)
    {
        var w = Welt(s, e, von, bis);
        return w.Ausfaelle.SelectMany(a => AbwesenheitsmeldungenZu(s, e, w, a)).Where(m => m.Zeit >= von && m.Zeit <= bis).OrderBy(m => m.Zeit).ToList();
    }

    private IEnumerable<Ereignis> Abwesenheitsereignisse(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a) =>
        AbwesenheitsmeldungenZu(s, e, w, a).Select(m => new Ereignis(m.Schluessel, m.Zeit, () => Ausfuehren(s, m)));

    private void Ausfuehren(Stand s, Abwesenheitsmeldung m)
    {
        var konto = LehrerKonto(s, m.Lehrer);
        var (grund, text) = Grundtext(m.Ausfall);
        if (m.Art == "melden")
        {
            _rm.Abwesenheit(konto, m.Von, m.Bis, m.StundeVon, m.StundeBis, grund, text);
            return;
        }
        // eigene Meldung noch nicht übernommen: zurückziehen und mit dem richtigen Ende neu melden (wie es die Oberfläche vorschlägt);
        // sonst „wieder anwesend“, UntPlan verkürzt die Absenz und gibt die Stunden wieder frei
        var offen = _rm.VonBenutzer(konto.Id).Where(x => x.Typ == UntPlan.Web.Contracts.WebRueckmeldungsTypen.Absenz && x.Status == "offen"
            && DateOnly.TryParse(x.Von, CultureInfo.InvariantCulture, out var v) && DateOnly.TryParse(string.IsNullOrEmpty(x.Bis) ? x.Von : x.Bis, CultureInfo.InvariantCulture, out var b)
            && v < m.Von && b >= m.Von).ToList();
        foreach (var x in offen)
        {
            _rm.Zurueckziehen(x.Id, konto.Id);
            var v = DateOnly.Parse(x.Von!, CultureInfo.InvariantCulture);
            _rm.Abwesenheit(konto, v, m.Von.AddDays(-1), x.StundeVon, null, x.Grund ?? grund, x.Text ?? text);
        }
        if (offen.Count == 0) _rm.WiederAnwesend(s, konto, m.Von, 1, "Wieder gesund");
    }

    /// <summary>Grund und kurzer Text der Meldung, wie eine Lehrkraft das Formular ausfüllt.</summary>
    private static (string Grund, string Text) Grundtext(Ausfall a) => (a.Art.Id switch
    {
        "kind" or "kita" => "Kind krank",
        "pflege" => "Familiäre Gründe",
        "arzt" or "facharzt" or "zahn" => "Arzttermin",
        _ => "Krankheit",
    }, a.Art.Kurz.Length > 0 ? a.Art.Kurz[0] : "");

    /// <summary>Meldungen zu einem Ausfall (fest je Startwert, Lehrkraft und Beginn).</summary>
    public IEnumerable<Abwesenheitsmeldung> AbwesenheitsmeldungenZu(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a)
    {
        var it = w.Intensitaet;
        var z = Zufall.Fuer(w.Seed, "kw", a.Lehrer, a.Von);
        var anteil = it.Abwesenheitsmeldungen / 100.0;
        // schon eingetragene Absenz: meldet seltener zusätzlich (aber es kommt vor)
        if (!z.Chance(a.Eingetragen ? anteil * 0.5 : anteil)) return Array.Empty<Abwesenheitsmeldung>();
        var startZeit = DateTime.TryParse(e.Start, Inv, DateTimeStyles.None, out var st) ? st.AddMinutes(1) : DateTime.MinValue;
        var basis = $"kw|{a.Lehrer}|{a.Von:yyyy-MM-dd}";
        var res = new List<Abwesenheitsmeldung>();
        void Neu(string teil, DateTime zeit, string art, DateOnly von, DateOnly bis, string variante, int? sv = null, int? sb = null) =>
            res.Add(new($"{basis}|{teil}", a.Lehrer, Max(zeit, startZeit), art, von, bis, sv, sb, variante, a));

        // Zeitpunkt: kurz nach der ersten Mitteilung an die Verteilerliste; ohne Mitteilung am Vortag bzw. am Morgen
        var erste = a.Eingetragen ? null : Entwuerfe(s, e, w, a).Where(x => x.Schluessel.EndsWith("|start", StringComparison.Ordinal)).Select(x => (DateTime?)x.Zeit).FirstOrDefault();
        var zeit = erste?.AddMinutes(z.Zahl(3, 45))
            ?? (a.Eingetragen || z.Chance(0.3) ? Um(a.Von, z.Zahl(5 * 60 + 40, 7 * 60 + 20)) : Um(a.Von.AddDays(-1), z.Zahl(16 * 60, 21 * 60)));
        var variante = z.Chance(it.UnsaubereMeldungen / 100.0) ? z.Wahl(Meldungsvarianten) : "sauber";
        if (a.Eingetragen) variante = "eingetragen";

        if (a.Art.Teil)
        {
            // Teilausfall: ein Tag mit Stunden; unsauber nur doppelt bzw. nachträglich (nach dem Termin)
            var sb = a.StundeBis >= 20 ? (int?)null : a.StundeBis;
            if (variante == "nachtraeglich") zeit = Um(a.Von, z.Zahl(12 * 60, 16 * 60));
            else if (variante != "eingetragen") variante = variante == "doppelt" ? "doppelt" : "sauber";
            Neu("1", zeit, "melden", a.Von, a.Von, variante, a.StundeVon, sb);
            if (variante == "doppelt") Neu("2", zeit.AddMinutes(z.Zahl(20, 300)), "melden", a.Von, a.Von, variante, a.StundeVon, sb);
            return res;
        }

        // lange Ausfälle wie in den Mitteilungen: zunächst bis zum Ende der ersten Woche (Operation, Reha: zwei Wochen), dann Verlängerungen
        var abschnitt = a.Art.Id is "op" or "reha" ? 10 : 5;
        var lang = !a.Eingetragen && a.Tage.Count > abschnitt + 1;
        var ersteBis = lang ? a.Tage[abschnitt - 1] : a.Bis;
        var von = a.Von;
        var bis = ersteBis;
        // Varianten, die für diesen Ausfall nicht passen, weichen auf eine verwandte aus
        if (variante == "frueher" && lang) variante = "gesamt";
        if (variante == "gesamt" && !lang) variante = "doppelt";
        if (variante == "korrektur" && (lang || a.Tage.Count < 2)) variante = "doppelt";
        if (variante == "frei")
        {
            // nur über Tage ohne Schule (Wochenende, Feiertag, Ferien): an Schultagen wäre die Lehrkraft ja anwesend gewesen
            for (var i = 0; i < 2 && !w.Schultag(von.AddDays(-1)); i++) von = von.AddDays(-1);
            if (von == a.Von) variante = "kalender";
        }
        if (variante == "kalender")
        {
            var weiter = w.NaechsterEinsatz(a.Lehrer, ersteBis).AddDays(-1);
            if (weiter > ersteBis && weiter.DayNumber - ersteBis.DayNumber <= 16) bis = weiter;
            else variante = "doppelt";
        }
        switch (variante)
        {
            case "nachtraeglich":
            {
                // erst am zweiten Tag bzw. (eintägig) am Tag danach gemeldet, rückwirkend ab dem ersten Tag
                var tag = a.Tage.Count > 1 ? a.Tage[1] : w.Schultag(a.Bis.AddDays(1), 0);
                zeit = Um(tag, z.Zahl(8 * 60, 15 * 60));
                break;
            }
            case "frueher":
                bis = w.Schultag(ersteBis.AddDays(1), z.Zahl(0, 2));
                break;
            case "eingetragen":
                // Zeitraum wie bekannt, gelegentlich bis einschließlich Wochenende bzw. Feiertag danach
                if (z.Chance(0.4))
                    for (var i = 0; i < 3 && !w.Schultag(bis.AddDays(1)); i++) bis = bis.AddDays(1);
                break;
        }
        if (variante == "korrektur")
        {
            // zuerst zu kurz gemeldet, kurz darauf richtig
            Neu("1", zeit, "melden", von, a.Tage[^2], variante);
            Neu("2", zeit.AddMinutes(z.Zahl(20, 240)), "melden", von, bis, variante);
        }
        else
        {
            Neu("1", zeit, "melden", von, bis, variante);
            if (variante is "doppelt" or "korrektur") Neu("2", zeit.AddMinutes(z.Zahl(20, 600)), "melden", von, bis, variante);
        }
        // Verlängerungen langer Ausfälle: am letzten gemeldeten Tag für die Zeit danach (bzw. „gesamt“ ab dem ersten Tag)
        if (lang)
            for (var i = abschnitt; i < a.Tage.Count; i += abschnitt)
            {
                var ende = a.Tage[Math.Min(a.Tage.Count - 1, i + abschnitt - 1)];
                var zv = Zufall.Fuer(w.Seed, "kwv", a.Lehrer, a.Von, i);
                var vorher = a.Tage[i - 1];
                Neu($"v{i}", Um(vorher, zv.Zahl(12 * 60, 19 * 60)), "melden", variante == "gesamt" ? a.Von : vorher.AddDays(1), ende, variante);
            }
        // früher wieder da als gemeldet: am Vortag der Rückkehr „wieder anwesend“
        if (variante == "frueher" && bis > a.Bis)
        {
            var zurueck = w.NaechsterEinsatz(a.Lehrer, a.Bis);
            if (zurueck <= bis) Neu("anwesend", Um(zurueck.AddDays(-1), z.Zahl(14 * 60, 20 * 60)), "anwesend", zurueck, zurueck, variante);
        }
        return res;
    }
}
