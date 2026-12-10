using System.Globalization;
using System.Text;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Weitere Anliegen der Lehrkräfte an die Verteilerliste „Vertretung“ (außer Krankmeldungen): Exkursion bzw. Unterrichtsgang, Fortbildung, Prüfungsausschuss
/// der Kammer (Berufskolleg), Klassenfahrt, Konferenz am Nachmittag, Arzttermin mit Bitte um Freistellung, Stundentausch mit einer Kollegin bzw. einem
/// Kollegen, Raumanfrage, Tausch einer Prüfungsaufsicht, Projekt- bzw. Sporttag, Praktikumsbesuche (Berufskolleg) und Wünsche zum Elternsprechtag.
/// Je Woche einige Anliegen (mit dem Kollegium skaliert; vor Ferien mehr Exkursionen, im Frühjahr Kammerprüfungen), meist Tage bis Wochen im Voraus, im
/// Stil der jeweiligen Lehrkraft. Die Betroffen-Liste nennt nur Stunden, die die Lehrkraft an dem Tag tatsächlich hat. Nur Mitteilungen.
/// </summary>
public sealed partial class Schulsimulation
{
    /// <summary>Art eines Anliegens: Gewicht, Vorlauf in Tagen (min, max), nur Berufskolleg, braucht Unterricht am Tag.</summary>
    public sealed record Anliegenart(string Id, double Gewicht, int VorlaufMin, int VorlaufMax, bool NurBk, bool BrauchtUnterricht);

    public static readonly Anliegenart[] Anliegenarten =
    {
        new("exkursion", 18, 7, 28, false, true),
        new("fortbildung", 14, 10, 35, false, true),
        new("kammer", 7, 14, 40, true, true),
        new("klassenfahrt", 3, 30, 60, false, true),
        new("konferenz", 6, 5, 14, false, true),
        new("arzt", 8, 5, 20, false, true),
        new("tausch", 12, 3, 10, false, true),
        new("raum", 8, 5, 21, false, true),
        new("aufsicht", 5, 2, 10, false, false),
        new("projekttag", 5, 21, 45, false, true),
        new("praktikum", 7, 5, 20, true, true),
        new("sprechtag", 3, 7, 21, false, false),
    };

    /// <summary>Geplantes Anliegen: Lehrkraft, Sendezeitpunkt, Art, Tag(e), Stunden (0 = ganzer Tag) und die betroffenen Stunden.</summary>
    public sealed record Anliegen(string Lehrer, DateTime Zeit, Anliegenart Art, List<DateOnly> Tage, int StundeVon, int StundeBis, List<BetroffeneStunde> Betroffen)
    {
        public string Klasse { get; init; } = "";
        public string Kollege { get; init; } = "";
        /// <summary>Stunde der Kollegin bzw. des Kollegen beim Stundentausch.</summary>
        public BetroffeneStunde? KollegeStunde { get; init; }
        public int Nummer { get; init; }
        /// <summary>Zu einer eingetragenen Abwesenheit (siehe <see cref="EingetrageneAnliegen"/>).</summary>
        public bool Eingetragen { get; init; }
    }

    /// <summary>Erwartete Anliegen je Woche nach Größe des Kollegiums (22 Lehrkräfte: 1,8; 60: 3,1; 130: 5,6).</summary>
    public static double Anliegenbasis(int lehrkraefte) => lehrkraefte <= 0 ? 0 : 1.0 + 0.035 * lehrkraefte;

    private readonly Dictionary<string, List<Anliegen>> _anliegenCache = new();

    /// <summary>Anliegen, deren Sendezeitpunkt zwischen <paramref name="von"/> und <paramref name="bis"/> liegt (gleiche Eingaben, gleiche Anliegen).</summary>
    public List<Anliegen> Anliegenplanung(Stand s, Simulationseinstellungen e, Weltstand w, DateTime von, DateTime bis)
    {
        var schluessel = $"{w.Seed}|{s.Empfangen}|{e.I.Kennung}|{string.Join(",", w.Ausgenommen.Order(StringComparer.Ordinal))}|{von:yyyy-MM-dd}|{bis:yyyy-MM-dd}";
        lock (_anliegenCache)
            if (_anliegenCache.TryGetValue(schluessel, out var fertig)) return fertig;
        var res = new List<Anliegen>();
        var lehrer = w.KlassenDerLehrkraft.Keys.Where(l => !w.Ausgenommen.Contains(l) && s.Lehrer.ContainsKey(l)).Order(StringComparer.Ordinal).ToList();
        var faktor = Simulationsintensitaet.F(e.I.Anfragen);
        if (lehrer.Count == 0 || faktor <= 0) return res;
        var bk = s.Paket.Elemente.Klassen.Any(k => Bildungsgang(s, k.Kurz) is not ("sek1u" or "sek1o" or "sek2"));
        var arten = Anliegenarten.Where(a => bk || !a.NurBk).ToList();
        var tage = w.Tagesliste;
        var basis = Anliegenbasis(lehrer.Count) * faktor;
        for (var montag = Plandienst.Montag(DateOnly.FromDateTime(von)); montag <= DateOnly.FromDateTime(bis); montag = montag.AddDays(7))
        {
            var woche = tage.Where(d => d >= montag && d < montag.AddDays(5)).ToList();
            if (woche.Count == 0) continue;
            var z = Zufall.Fuer(w.Seed, "vp", montag);
            var anzahl = Krankmeldungszahl(basis * woche.Count / 5.0, z, false);
            for (var n = 0; n < anzahl; n++)
            {
                var za = Zufall.Fuer(w.Seed, "vpa", montag, n);
                var sendetag = za.Wahl(woche);
                var zeit = Um(sendetag, za.Chance(0.7) ? za.Zahl(13 * 60, 21 * 60) : za.Zahl(7 * 60, 13 * 60));
                if (zeit < von || zeit > bis) continue;
                // vor Ferien mehr Exkursionen, im Frühjahr (und vor Weihnachten) die Kammerprüfungen
                var vorFerien = tage.FirstOrDefault(t => t > sendetag.AddDays(7) && t <= sendetag.AddDays(35) && w.Schultag(t, 1).DayNumber - t.DayNumber > 4) != default;
                var art = za.Gewichtet(arten, a => a.Gewicht * (a.Id == "exkursion" && vorFerien ? 2 : 1)
                    * (a.Id == "kammer" ? (sendetag.Month is 2 or 3 or 4 or 5 ? 3 : sendetag.Month is 10 or 11 ? 1.5 : 0.3) : 1)
                    * (a.Id == "klassenfahrt" && sendetag.Month is 8 or 9 or 4 or 5 ? 2.5 : 1));
                if (Planen(s, w, lehrer, res, art, sendetag, zeit, za, n) is { } a) res.Add(a);
            }
        }
        lock (_anliegenCache)
        {
            if (_anliegenCache.Count > 16) _anliegenCache.Clear();
            _anliegenCache[schluessel] = res;
        }
        return res;
    }

    /// <summary>Ein Anliegen planen: Lehrkraft, Zieltag (Schultag im Vorlauf) und betroffene Stunden; null, wenn es dazu nicht passt.</summary>
    private Anliegen? Planen(Stand s, Weltstand w, List<string> lehrer, List<Anliegen> bisher, Anliegenart art, DateOnly sendetag, DateTime zeit, Zufall z, int nummer)
    {
        for (var versuch = 0; versuch < 6; versuch++)
        {
            var l = z.Wahl(lehrer);
            // Kammerprüfungen und Betriebs- bzw. Praktikumsbesuche nur für Lehrkräfte der entsprechenden Bildungsgänge
            var bgs = w.KlassenDerLehrkraft.TryGetValue(l, out var kl) ? kl.Select(k => Bildungsgang(s, k)).ToHashSet() : new HashSet<string>();
            if (art.Id == "kammer" && !bgs.Contains("bs")) continue;
            if (art.Id == "praktikum" && !bgs.Overlaps(new[] { "bs", "fs", "fos11", "bfs" })) continue;
            if (art.Id == "klassenfahrt" && bisher.Any(x => x.Lehrer == l && x.Art.Id == "klassenfahrt")) continue;
            if (w.Krank(l, sendetag, 1)) continue;
            var ziel = w.Schultag(sendetag.AddDays(z.Zahl(art.VorlaufMin, art.VorlaufMax)), 0);
            if (!w.Schultag(ziel) || ziel <= sendetag) continue;
            var tage = art.Id == "klassenfahrt" ? Enumerable.Range(0, z.Zahl(3, 5)).Select(i => w.Schultag(ziel, i)).Distinct().ToList() : new List<DateOnly> { ziel };
            if (tage.Any(t => w.Krank(l, t, 1) || w.Eingetragen.Any(x => Ci.Equals(x.Lehrer, l) && x.Tage.Contains(t)))) continue;
            // kein zweites Anliegen derselben Lehrkraft für denselben Tag (nicht Kammerprüfung und Arzttermin am selben Montag)
            if (bisher.Any(x => Ci.Equals(x.Lehrer, l) && x.Tage.Any(tage.Contains))) continue;
            var stunden = Unterrichtsstunden(s, l, tage);
            if (art.BrauchtUnterricht && stunden.Count == 0) continue;
            var klasse = stunden.Count > 0 ? z.Wahl(stunden).Klassen.Split('/')[0] : "";
            int von = 0, bis = 0;
            var betroffen = stunden;
            string kollege = "";
            BetroffeneStunde? kollegeStunde = null;
            switch (art.Id)
            {
                case "konferenz":
                    // Konferenz am Nachmittag: nur die späten Stunden
                    von = Math.Max(6, stunden.Max(x => x.Bis) - 1); bis = 99;
                    betroffen = stunden.Where(x => x.Bis >= von).ToList();
                    break;
                case "arzt":
                    von = z.Zahl(1, 3); bis = von + z.Zahl(1, 2);
                    betroffen = stunden.Where(x => x.Bis >= von && x.Von <= bis).ToList();
                    break;
                case "praktikum":
                    von = z.Zahl(1, 4); bis = von + z.Zahl(2, 3);
                    betroffen = stunden.Where(x => x.Bis >= von && x.Von <= bis).ToList();
                    break;
                case "raum":
                case "tausch":
                    var st = z.Wahl(stunden);
                    von = st.Von; bis = st.Bis;
                    betroffen = new List<BetroffeneStunde> { st };
                    klasse = st.Klassen.Split('/')[0];
                    if (art.Id == "tausch")
                    {
                        // Tausch mit einer Lehrkraft, die die Klasse am selben Tag ebenfalls unterrichtet
                        var partner = Unterrichtsstunden(s, lehrer.Where(x => x != l), ziel, klasse).Where(x => x.Stunde.Von != st.Von).ToList();
                        if (partner.Count == 0) continue;
                        (kollege, kollegeStunde) = z.Wahl(partner);
                    }
                    break;
                case "exkursion":
                case "projekttag":
                case "klassenfahrt":
                    // mit einer Klasse unterwegs: betroffen sind die übrigen Stunden der Lehrkraft (die eigene Klasse ist dabei)
                    betroffen = stunden.Where(x => !x.Klassen.Split('/').Contains(klasse)).ToList();
                    break;
                case "aufsicht":
                    // nur, wenn die Lehrkraft an dem Tag tatsächlich eine Prüfung beaufsichtigt
                    var aufsicht = Pruefungsaufsichten(s, l, ziel);
                    if (aufsicht.Count == 0) continue;
                    betroffen = new List<BetroffeneStunde> { z.Wahl(aufsicht) };
                    von = betroffen[0].Von; bis = betroffen[0].Bis;
                    klasse = betroffen[0].Klassen.Split('/')[0];
                    break;
                case "sprechtag":
                    betroffen = new();
                    break;
            }
            // Stunden, deren Klassen ohnehin unterwegs sind (Veranstaltung, Klassenabsenz, Klassentermin), brauchen keine Vertretung
            betroffen = betroffen.Where(b => !KlassenUnterwegs(s, w, b)).ToList();
            if (art.Id is "raum" or "tausch" or "aufsicht" && betroffen.Count == 0) continue;
            if (art.BrauchtUnterricht && art.Id is "arzt" or "praktikum" or "konferenz" && betroffen.Count == 0) continue;
            return new Anliegen(l, zeit, art, tage, von, bis, betroffen) { Klasse = klasse, Kollege = kollege, KollegeStunde = kollegeStunde, Nummer = nummer };
        }
        return null;
    }

    /// <summary>Gehaltene Unterrichtsstunden der Lehrkraft an den Tagen (wie bei den Krankmeldungen).</summary>
    private List<BetroffeneStunde> Unterrichtsstunden(Stand s, string lehrer, IEnumerable<DateOnly> tage)
    {
        var res = new List<BetroffeneStunde>();
        foreach (var d in tage)
        {
            List<Karte> karten;
            try { karten = _plan.Karten(s, d, Elementtyp.Lehrer, lehrer); }
            catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException) { continue; }
            foreach (var k in karten.Where(k => (Gehalten(k) && k.Lehrer.Any(x => Ci.Equals(x.K, lehrer)) || VertretenWegenAbsenz(s, d, k, lehrer)) && k.Status != "klausur" && k.Klassen.Count > 0)
                         .Where(k => Zuordnung(k.Fach, s.Faecher.TryGetValue(k.Fach, out var f) ? f.Name : null) is not null)
                         .DistinctBy(k => (k.Unterricht, k.Von)).OrderBy(k => k.Von))
            {
                var neu = new BetroffeneStunde(d, k.Von, k.Bis, string.Join("/", k.Klassen.Select(x => x.K)), k.Fach);
                // Doppelstunden bzw. Blöcke zusammenfassen
                if (res.Count > 0 && res[^1] is var v && v.Tag == d && v.Klassen == neu.Klassen && v.Fach == neu.Fach && v.Bis + 1 >= neu.Von) res[^1] = v with { Bis = Math.Max(v.Bis, neu.Bis) };
                else res.Add(neu);
            }
        }
        return res;
    }

    private List<BetroffeneStunde> Pruefungsaufsichten(Stand s, string lehrer, DateOnly d)
    {
        try
        {
            return _plan.Karten(s, d, Elementtyp.Lehrer, lehrer).Where(k => k.Status == "klausur" && k.Klassen.Count > 0 && k.Lehrer.Any(x => Ci.Equals(x.K, lehrer)))
                .DistinctBy(k => k.Von).Select(k => new BetroffeneStunde(d, k.Von, k.Bis, string.Join("/", k.Klassen.Select(x => x.K)), k.Fach)).ToList();
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException) { return new(); }
    }

    private IEnumerable<(string Lehrer, BetroffeneStunde Stunde)> Unterrichtsstunden(Stand s, IEnumerable<string> lehrer, DateOnly d, string klasse) =>
        lehrer.SelectMany(l => Unterrichtsstunden(s, l, new[] { d }).Where(x => x.Klassen.Split('/').Contains(klasse, Ci)).Select(x => (l, x)));

    private IEnumerable<Ereignis> Anfrageereignisse(Stand s, Simulationseinstellungen e, Weltstand w, DateTime start, DateTime bis)
    {
        foreach (var a in Anliegenplanung(s, e, w, start, bis.AddDays(1)))
            yield return new($"vp|{a.Lehrer}|{a.Zeit:yyyy-MM-dd}|{a.Nummer}", a.Zeit, () => Senden(s, e, a.Lehrer, AnliegenText(s, w, a)));
        foreach (var a in EingetrageneAnliegen(s, w))
            yield return new($"vp|abs|{a.Lehrer}|{a.Tage[0]:yyyy-MM-dd}", a.Zeit, () => Senden(s, e, a.Lehrer, AnliegenText(s, w, a)));
    }

    /// <summary>Anliegen der Lehrkräfte im Zeitraum, wie sie verschickt würden (ohne zu senden).</summary>
    public List<(Anliegen Anliegen, string Betreff, string Text)> Anliegenvorschau(Stand s, Simulationseinstellungen e, DateTime von, DateTime bis)
    {
        var w = Welt(s, e, von, bis);
        var res = new List<(Anliegen, string, string)>();
        foreach (var a in Anliegenplanung(s, e, w, von, bis).Concat(EingetrageneAnliegen(s, w).Where(x => x.Zeit >= von && x.Zeit <= bis)))
            using (_uhr.Simuliert(a.Zeit))
            {
                var (b, t) = AnliegenText(s, w, a);
                res.Add((a, b, t));
            }
        return res;
    }


    /// <summary>Text eines Anliegens im Stil der Lehrkraft.</summary>
    public (string Betreff, string Text) AnliegenText(Stand s, Weltstand w, Anliegen a)
    {
        var st = StilDer(w.Seed, a.Lehrer);
        var z = Zufall.Fuer(w.Seed, "vpt", a.Lehrer, a.Zeit);
        var tag = Tagwort(a.Tage[0]);
        var bisTag = a.Tage.Count > 1 ? Datum(a.Tage[^1]) : "";
        var k = a.Klasse;
        var kollegeName = a.Kollege.Length > 0 && s.Lehrer.TryGetValue(a.Kollege, out var kl) && kl.Vorname.Length > 0 ? $"{kl.Vorname} {kl.Name} ({a.Kollege})" : a.Kollege;
        var stunden = a.StundeBis >= 99 ? $"ab der {a.StundeVon}. Stunde" : a.StundeVon > 0 ? (a.StundeVon == a.StundeBis ? $"in der {a.StundeVon}. Stunde" : a.StundeBis == a.StundeVon + 1 ? $"in der {a.StundeVon}. und {a.StundeBis}. Stunde" : $"von der {a.StundeVon}. bis zur {a.StundeBis}. Stunde") : "";
        var foermlich = st.Ton == 3;
        var knapp = st.Ton == 0;
        string satz;
        string betreff;
        var bitte = "";
        switch (a.Art.Id)
        {
            case "exkursion":
                var ziel = z.Wahl(Bildungsgang(s, k) is "bs" or "fs" or "fos11" or "fos12" or "fos13" or "bfs" or "bg"
                    ? new[] { "einer Betriebsbesichtigung", "einer Exkursion zur Messe", "einem Besuch im Ausbildungszentrum der Kammer", "einer Exkursion ins Rechenzentrum der Stadtwerke" }
                    : new[] { "einem Unterrichtsgang ins Stadtmuseum", "einer Exkursion in den Zoo", "einem Theaterbesuch", "einer Exkursion zur Gedenkstätte", "einem Besuch im Landtag" });
                satz = knapp ? $"{tag} bin ich mit der {k} unterwegs ({ziel[(ziel.IndexOf(' ') + 1)..]})." : foermlich
                    ? $"hiermit teile ich Ihnen mit, dass ich {tag} mit der Klasse {k} an {ziel} teilnehme."
                    : z.Wahl(new[] { $"{tag} bin ich mit der {k} bei {ziel}.", $"ich fahre {tag} mit der {k} zu {ziel}, das ist mit der Klassenleitung abgesprochen." });
                bitte = a.Betroffen.Count > 0 ? "Für meine übrigen Stunden bräuchte ich bitte eine Vertretung." : "Weitere Stunden habe ich an dem Tag nicht.";
                betreff = z.Wahl(new[] { $"Exkursion {k} am {Kurztag(a.Tage[0])}", $"Unterrichtsgang {Datum(a.Tage[0])}", $"Außerschulischer Lernort {k}" });
                break;
            case "fortbildung":
                var thema = z.Wahl(new[] { "zur digitalen Unterrichtsgestaltung", "zum Thema Inklusion", "der Bezirksregierung zu den neuen Lehrplänen", "zur Ersten Hilfe", "zur Datenschutz-Grundverordnung in der Schule", "im Kompetenzteam" });
                var zeitraum = a.Tage.Count > 1 ? $"vom {Datum(a.Tage[0])} bis einschließlich {Datum(a.Tage[^1])}" : tag;
                satz = foermlich ? $"ich nehme {zeitraum} an einer Fortbildung {thema} teil und bin daher nicht im Haus."
                    : knapp ? $"{zeitraum} Fortbildung, ganztägig." : $"{zeitraum} bin ich auf einer Fortbildung {thema}, die Genehmigung liegt vor.";
                bitte = "Die Aufgaben für meine Klassen lege ich in Teams bereit.";
                betreff = z.Wahl(new[] { $"Fortbildung {Datum(a.Tage[0])}", "Dienstreise, Bitte um Vertretung", $"Abwesenheit wegen Fortbildung" });
                break;
            case "kammer":
                satz = foermlich ? $"ich bin {tag} als Mitglied des Prüfungsausschusses der Kammer bei den Abschlussprüfungen eingesetzt."
                    : $"{tag} sitze ich im Prüfungsausschuss der Kammer (Abschlussprüfung), ich bin den ganzen Tag weg.";
                bitte = "Die Freistellung hat die Schulleitung bereits bestätigt.";
                betreff = z.Wahl(new[] { $"Prüfungsausschuss Kammer {Datum(a.Tage[0])}", "Kammerprüfung, Freistellung", "IHK-Prüfungen, Abwesenheit" });
                break;
            case "klassenfahrt":
                satz = foermlich ? $"vom {Datum(a.Tage[0])} bis {bisTag} begleite ich die Klassenfahrt der {k}."
                    : $"ich bin vom {Datum(a.Tage[0])} bis {bisTag} mit der {k} auf Klassenfahrt, die Begleitung ist geklärt.";
                bitte = "Für meine anderen Klassen bräuchte ich in dieser Zeit Vertretung, Material liegt in Teams.";
                betreff = z.Wahl(new[] { $"Klassenfahrt {k}", Bildungsgang(s, k) is "sek1u" or "sek1o" ? $"Klassenfahrt {Kurztag(a.Tage[0])} bis {Kurztag(a.Tage[^1])}" : $"Studienfahrt {Kurztag(a.Tage[0])} bis {Kurztag(a.Tage[^1])}" });
                break;
            case "konferenz":
                satz = $"{tag} findet {z.Wahl(new[] { "die Fachkonferenz", "die Zeugniskonferenz der Abschlussklassen", "eine Bildungsgangkonferenz", "die Steuergruppe" })} schon {stunden} statt, ich bin dort eingeplant.";
                bitte = a.Betroffen.Count == 1 && a.Betroffen[0].Von == a.Betroffen[0].Bis ? "Könnte jemand die Stunde übernehmen oder soll sie entfallen?" : "Könnte jemand die Stunden übernehmen oder sollen sie entfallen?";
                betreff = z.Wahl(new[] { $"Konferenz {Datum(a.Tage[0])}", "Überschneidung mit Konferenz" });
                break;
            case "arzt":
                satz = foermlich ? $"ich bitte um Freistellung für einen Arzttermin {tag} {stunden}, ein früherer Termin war nicht zu bekommen."
                    : $"ich habe {tag} {stunden} einen Arzttermin, den ich leider nicht in die Ferien legen konnte. Wäre eine Freistellung möglich?";
                betreff = z.Wahl(new[] { "Bitte um Freistellung", $"Arzttermin {Datum(a.Tage[0])}" });
                break;
            case "tausch":
                var b0 = a.Betroffen[0];
                var b1 = a.KollegeStunde!;
                satz = $"ich würde {tag} in der {k} gern meine {Stunden(b0.Von, b0.Bis)} Stunde ({b0.Fach}) gegen die {Stunden(b1.Von, b1.Bis)} Stunde ({b1.Fach}) von {kollegeName} tauschen, wir haben das schon abgesprochen.";
                bitte = knapp ? "Passt das?" : "Wäre das für euch in Ordnung? Dann trage ich es so ins Klassenbuch ein.";
                if (foermlich) bitte = "Ich bitte um Ihre Zustimmung.";
                betreff = z.Wahl(new[] { $"Stundentausch {Kurztag(a.Tage[0])}", "Bitte um Stundentausch" });
                break;
            case "raum":
                var raum = z.Wahl(new[] { "die Aula", "einen Computerraum", "den Mehrzweckraum", "die Mensa", "einen größeren Raum" });
                satz = $"für die Präsentationen der {k} bräuchte ich {tag} {stunden} {raum}. Ist der Raum frei?";
                betreff = z.Wahl(new[] { "Raumanfrage", $"Raum für Präsentationen {Kurztag(a.Tage[0])}" });
                break;
            case "aufsicht":
                satz = z.Wahl(new[] { $"ich habe {tag} {stunden} die Aufsicht bei der Klassenarbeit der {k}, das kollidiert mit einem Termin. Könnte jemand mit mir tauschen?",
                    $"könnte jemand {tag} {stunden} meine Aufsicht in der {k} übernehmen? Ich übernehme gern eine andere Aufsicht." });
                betreff = z.Wahl(new[] { "Tausch Klausuraufsicht", "Aufsicht tauschen?" });
                break;
            case "projekttag":
                satz = $"ich möchte {tag} mit der {k} einen {z.Wahl(new[] { "Projekttag", "Sporttag", "Methodentag" })} machen, die Klassenleitung ist einverstanden.";
                bitte = "Ginge das, und wer hätte in der Klasse an dem Tag Unterricht?";
                betreff = z.Wahl(new[] { $"Anfrage Projekttag {k}", $"Projekttag {Datum(a.Tage[0])}" });
                break;
            case "praktikum":
                var bgs = w.KlassenDerLehrkraft.TryGetValue(a.Lehrer, out var kls) ? kls.Select(c => Bildungsgang(s, c)).ToHashSet() : new HashSet<string>();
                var azubis = bgs.Contains("bs") && !bgs.Overlaps(new[] { "fs", "fos11", "bfs" });
                satz = azubis ? $"{tag} {stunden} besuche ich Auszubildende in ihren Ausbildungsbetrieben."
                    : $"{tag} {stunden} besuche ich Praktikantinnen und Praktikanten in ihren Einrichtungen.";
                bitte = "Für die betroffenen Stunden bräuchte ich bitte Vertretung, Aufgaben liegen in Teams.";
                betreff = z.Wahl(new[] { "Praktikumsbesuche", $"Praktikumsbesuche {Kurztag(a.Tage[0])}" });
                break;
            default:
                satz = $"zum Elternsprechtag: ich kann {z.Wahl(new[] { "erst ab 15 Uhr", "nur bis 17 Uhr", "wegen einer Fortbildung nur am Nachmittag" })} Termine anbieten.";
                bitte = "Bitte berücksichtigt das bei der Raum- und Zeitplanung.";
                if (foermlich) bitte = "Ich bitte, das bei der Planung zu berücksichtigen.";
                betreff = z.Wahl(new[] { "Elternsprechtag, Zeiten", "Sprechtag: meine Zeiten" });
                break;
        }
        var absaetze = new List<string> { satz };
        if (a.Betroffen.Count > 0 && a.Art.Id is not ("tausch" or "raum" or "aufsicht"))
        {
            var mehrere = a.Betroffen.Select(x => x.Tag).Distinct().Count() > 1;
            absaetze.Add(mehrere
                ? "Betroffen:\n" + string.Join("\n", a.Betroffen.GroupBy(x => x.Tag).Select(g => $"{Kurztag(g.Key)}: {string.Join(", ", g.Select(x => $"{x.Klassen} ({Stunden(x.Von, x.Bis)} Std.)"))}"))
                : $"Betroffen {(a.Betroffen.Count == 1 ? "ist" : "sind")} {Aufzaehlung(a.Betroffen.Select(x => $"die {Stunden(x.Von, x.Bis)} Stunde in der {x.Klassen}").ToList())}.");
        }
        if (bitte.Length > 0) absaetze.Add(bitte);
        if (st.Ton == 4 && z.Chance(0.5)) absaetze.Add("Gebt mir gern Bescheid, falls es nicht passt.");
        return (betreff, Brief(s, a.Lehrer, st, z, absaetze));
    }
}
