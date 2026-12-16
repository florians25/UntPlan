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
    public IEnumerable<Abwesenheitsmeldung> AbwesenheitsmeldungenZu(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a) =>
        ErsterAbschnittGemeldet(s, e, w, a).Concat(FortsetzungenGemeldet(s, e, w, a));

    /// <summary>
    /// Anschließende simulierte Abschnitte (siehe <see cref="Verketten"/>): kurz nach der Verlängerung an die Verteilerliste (bzw. am Nachmittag
    /// davor) ab dem Tag nach dem bisherigen Ende gemeldet; die Übernahme verlängert die vorhandene Absenz. Unabhängig davon, ob der erste Abschnitt so
    /// gemeldet wurde (eine eingetragene Abwesenheit kennt die Vertretungsplanung schon, die Verlängerung nicht). Eingetragene Abschnitte sind
    /// schon bekannt.
    /// </summary>
    private IEnumerable<Abwesenheitsmeldung> FortsetzungenGemeldet(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a)
    {
        if (a.Folge.All(f => f.Eingetragen)) yield break;
        var startZeit = DateTime.TryParse(e.Start, Inv, DateTimeStyles.None, out var st) ? st.AddMinutes(1) : DateTime.MinValue;
        var verlaengerungen = Entwuerfe(s, e, w, a).Where(x => x.Bis is not null && !x.Schluessel.EndsWith("|start", StringComparison.Ordinal))
            .GroupBy(x => x.Bis!.Value).ToDictionary(g => g.Key, g => g.First().Zeit);
        foreach (var f in a.Folge.Where(f => !f.Eingetragen))
        {
            var zf = Zufall.Fuer(w.Seed, "kwf", a.Lehrer, a.Von, f.Bis);
            if (!zf.Chance(w.Intensitaet.Abwesenheitsmeldungen / 100.0)) continue;
            var zeitF = verlaengerungen.TryGetValue(f.Bis, out var v) ? Bis2230(w, v.AddMinutes(zf.Zahl(3, 45)), v) : Um(f.Von.AddDays(-1), zf.Zahl(16 * 60, 21 * 60));
            // ab dem Tag nach dem bisherigen Ende (freie Tage dazwischen eingeschlossen), damit die Übernahme lückenlos verlängert
            var ab = a.Tage.Last(t => t < f.Von).AddDays(1);
            yield return new($"kw|{a.Lehrer}|{a.Von:yyyy-MM-dd}|f{f.Bis:yyyy-MM-dd}", a.Lehrer, Max(zeitF, startZeit), "melden", ab, f.Bis, null, null, "sauber", a);
        }
    }

    private List<Abwesenheitsmeldung> ErsterAbschnittGemeldet(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a)
    {
        var it = w.Intensitaet;
        var z = Zufall.Fuer(w.Seed, "kw", a.Lehrer, a.Von);
        var anteil = it.Abwesenheitsmeldungen / 100.0;
        // schon eingetragene Absenz: meldet seltener zusätzlich (aber es kommt vor)
        if (!z.Chance(a.Eingetragen ? anteil * 0.5 : anteil)) return new();
        var startZeit = DateTime.TryParse(e.Start, Inv, DateTimeStyles.None, out var st) ? st.AddMinutes(1) : DateTime.MinValue;
        var basis = $"kw|{a.Lehrer}|{a.Von:yyyy-MM-dd}";
        var res = new List<Abwesenheitsmeldung>();
        void Neu(string teil, DateTime zeit, string art, DateOnly von, DateOnly bis, string variante, int? sv = null, int? sb = null) =>
            res.Add(new($"{basis}|{teil}", a.Lehrer, Max(zeit, startZeit), art, von, bis, sv, sb, variante, a));

        // Zeitpunkt: kurz nach der ersten Mitteilung an die Verteilerliste; ohne Mitteilung am Vortag bzw. am Morgen (nur am Vorabend: immer am Vortag,
        // spätestens 22:30 Uhr)
        var erste = a.Eingetragen ? null : Entwuerfe(s, e, w, a).Where(x => x.Schluessel.EndsWith("|start", StringComparison.Ordinal)).Select(x => (DateTime?)x.Zeit).FirstOrDefault();
        var zeit = erste is { } ez ? Bis2230(w, ez.AddMinutes(z.Zahl(3, 45)), ez)
            : (a.Eingetragen || z.Chance(0.3)) && !(w.NurAbends && !a.Eingetragen) ? Um(a.Von, z.Zahl(5 * 60 + 40, 7 * 60 + 20)) : Um(a.Von.AddDays(-1), z.Zahl(16 * 60, 21 * 60));
        var variante = z.Chance(it.UnsaubereMeldungen / 100.0) ? z.Wahl(Meldungsvarianten) : "sauber";
        // nur am Vorabend: keine nachträgliche (rückwirkende) Meldung, die Vertretungsplanung kennt den Ausfall rechtzeitig
        if (w.NurAbends && variante == "nachtraeglich") variante = "doppelt";
        if (a.Eingetragen) variante = "eingetragen";
        // eingetragene Abwesenheit: erst, wenn sie bekannt ist (sonst sähe die eingetragene Absenz wie eine aus dieser Meldung übernommene aus)
        if (a.Eingetragen && GesehenAm(a.Lehrer, a.Von).AddMinutes(Zufall.Fuer(w.Seed, "kwe", a.Lehrer, a.Von).Zahl(10, 90)) is var bekannt && zeit < bekannt) zeit = bekannt;
        if (a.Eingetragen) zeit = Fenster(w, zeit);

        if (a.Art.Teil)
        {
            // Teilausfall: ein Tag mit Stunden; unsauber nur doppelt bzw. nachträglich (nach dem Termin)
            var sb = a.StundeBis >= 20 ? (int?)null : a.StundeBis;
            if (variante == "nachtraeglich") zeit = Um(a.Von, z.Zahl(12 * 60, 16 * 60));
            else if (variante != "eingetragen") variante = variante == "doppelt" ? "doppelt" : "sauber";
            Neu("1", zeit, "melden", a.Von, a.Von, variante, a.StundeVon, sb);
            if (variante == "doppelt") Neu("2", Bis2230(w, zeit.AddMinutes(z.Zahl(20, 300)), zeit), "melden", a.Von, a.Von, variante, a.StundeVon, sb);
            return res;
        }

        // lange Ausfälle wie in den Mitteilungen: zunächst bis zum Ende der ersten Woche (Operation, Reha: zwei Wochen), dann Verlängerungen;
        // anschließende Abschnitte (siehe Verketten) werden wie in der Mitteilung als Verlängerung gemeldet
        var eigene = a.EigeneTage;
        var eigenesBis = eigene[^1];
        var abschnitt = a.Art.Id is "op" or "reha" ? 10 : 5;
        var lang = !a.Eingetragen && eigene.Count > abschnitt + 1;
        var ersteBis = lang ? eigene[abschnitt - 1] : eigenesBis;
        var von = a.Von;
        var bis = ersteBis;
        // Varianten, die für diesen Ausfall nicht passen, weichen auf eine verwandte aus
        if (variante == "frueher" && lang) variante = "gesamt";
        if (variante == "gesamt" && !lang) variante = "doppelt";
        if (variante == "korrektur" && (lang || eigene.Count < 2)) variante = "doppelt";
        // mit Verlängerung: kein zu langes bzw. zu kurzes Ende im ersten Abschnitt (die Verlängerung schließt direkt an)
        if (a.Folge.Count > 0 && variante is "frueher" or "korrektur" or "gesamt" or "kalender") variante = "doppelt";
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
                var tag = eigene.Count > 1 ? eigene[1] : w.Schultag(eigenesBis.AddDays(1), 0);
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
        // wie in der Mitteilung angekündigt: länger krankgeschrieben als nötig (früher zurück, siehe unten „wieder anwesend“) bzw. ohne Ende
        // (zunächst nur der erste Tag, das Ende kommt mit der Mitteilung dazu)
        var ankuendigung = Ankuendigung(w, a);
        if (ankuendigung == "frueh" && variante is "sauber" or "doppelt" or "frei") bis = AngekuendigtesEnde(w, a);
        if (ankuendigung == "offen" && variante == "sauber" && eigene.Count > 1)
        {
            var nachgereicht = Entwuerfe(s, e, w, a).FirstOrDefault(x => x.Schluessel.Contains("|verl|", StringComparison.Ordinal));
            if (nachgereicht.Schluessel is not null)
            {
                Neu("1", zeit, "melden", von, a.Von, variante);
                Neu("o", Bis2230(w, nachgereicht.Zeit.AddMinutes(z.Zahl(3, 45)), nachgereicht.Zeit), "melden", a.Von.AddDays(1), eigenesBis, variante);
                return res;
            }
        }
        if (variante == "korrektur")
        {
            // zuerst zu kurz gemeldet, kurz darauf richtig
            Neu("1", zeit, "melden", von, eigene[^2], variante);
            Neu("2", Bis2230(w, zeit.AddMinutes(z.Zahl(20, 240)), zeit), "melden", von, bis, variante);
        }
        else
        {
            Neu("1", zeit, "melden", von, bis, variante);
            if (variante is "doppelt" or "korrektur") Neu("2", Bis2230(w, zeit.AddMinutes(z.Zahl(20, 600)), zeit), "melden", von, bis, variante);
        }
        // Verlängerungen langer Ausfälle: am letzten gemeldeten Tag für die Zeit danach (bzw. „gesamt“ ab dem ersten Tag)
        if (lang)
            for (var i = abschnitt; i < eigene.Count; i += abschnitt)
            {
                var ende = eigene[Math.Min(eigene.Count - 1, i + abschnitt - 1)];
                var zv = Zufall.Fuer(w.Seed, "kwv", a.Lehrer, a.Von, i);
                var vorher = eigene[i - 1];
                Neu($"v{i}", Abendzeit(w, Um(vorher, zv.Zahl(12 * 60, 19 * 60)), vorher.AddDays(1)), "melden", variante == "gesamt" ? a.Von : vorher.AddDays(1), ende, variante);
            }
        // früher wieder da als gemeldet: am Vortag der Rückkehr „wieder anwesend“ (bei angekündigtem längerem Ende nach der Mitteilung dazu)
        if ((variante == "frueher" || ankuendigung == "frueh") && bis > a.Bis)
        {
            var zurueck = w.NaechsterEinsatz(a.Lehrer, a.Bis);
            var gesund = ankuendigung == "frueh" ? Entwuerfe(s, e, w, a).FirstOrDefault(x => x.Schluessel.EndsWith("|gesund", StringComparison.Ordinal)) : default;
            var zeitA = gesund.Schluessel is not null ? Bis2230(w, gesund.Zeit.AddMinutes(z.Zahl(3, 45)), gesund.Zeit) : Abendzeit(w, Um(zurueck.AddDays(-1), z.Zahl(14 * 60, 20 * 60)), zurueck);
            if (zurueck <= bis) Neu("anwesend", zeitA, "anwesend", zurueck, zurueck, variante);
        }
        return res;
    }
}
