using UntPlanWeb.Daten;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Text;

namespace UntPlanWeb.Dienste;

/// <summary>
/// Krankmeldungen der Lehrkräfte an die Verteilerliste: viele Gründe, Teilausfälle und Verlängerungen. Wie im Schulalltag meist eine einzige,
/// kurze Meldung je Ausfall; eine zweite nur, wenn die Vertretungsplanung etwas Neues erfahren muss: das Ende nach einer Meldung ohne Ende
/// („ich melde mich, sobald ich mehr weiß“), eine Verlängerung bzw. (selten) eine Rückkehr früher als angekündigt. Keine Nachrichten nur über die
/// Bescheinigung (die geht an das Sekretariat, nicht an die Vertretungsplanung) und keine Gesundmeldung bei Rückkehr wie angekündigt. Jede Lehrkraft
/// schreibt in einem eigenen, gleichbleibenden Stil (Tonfall, Anrede, Grußformel, Signatur); die Texte entstehen aus Bausteinen, sodass sich über
/// Wochen keine Meldung wiederholt.
/// </summary>
public sealed partial class Schulsimulation
{
    /// <summary>
    /// Art einer Abwesenheit der Lehrkraft: Gewicht, Dauer in Schultagen (min, max), Teilausfall (<c>termin</c>: einzelne Stunden,
    /// <c>spaeter</c>: kommt erst später, <c>frueher</c>: geht früher; leer = ganze Tage), eigene Erkrankung oder Ausfall aus anderem Grund,
    /// Stichwort, Begründung mit „wegen …“, Sätze in der Ich-Form und ausführlichere Sätze.
    /// </summary>
    public sealed record Ausfallart(string Id, double Gewicht, int Min, int Max, string Modus, bool Selbst, string[] Kurz, string Wegen, string[] Saetze, string[] Lang)
    {
        /// <summary>Nur ein Teil des Tages (Arzttermin, später kommen, früher gehen).</summary>
        public bool Teil => Modus.Length > 0;
    }

    /// <summary>Ausfallarten mit den zusätzlichen Formulierungen aus dem Textbaukasten (texte.json, „krankmeldungen“).</summary>
    public static Ausfallart[] Ausfallarten => AusfallartenLaden.Value;

    private static readonly Lazy<Ausfallart[]> AusfallartenLaden = new(() => BasisAusfallarten.Select(a => Textbaukasten.Standard.Krankmeldungen.TryGetValue(a.Id, out var x)
        ? a with { Saetze = a.Saetze.Concat(x.GetValueOrDefault("saetze") ?? new()).ToArray(), Lang = a.Lang.Concat(x.GetValueOrDefault("lang") ?? new()).ToArray(),
                   Kurz = a.Kurz.Concat(x.GetValueOrDefault("kurz") ?? new()).ToArray() }
        : a).ToArray());

    private static readonly Ausfallart[] BasisAusfallarten =
    {
        new("erkaeltung", 20, 1, 3, "", true, new[] { "Erkältung", "stark erkältet", "Halsschmerzen und Schnupfen", "keine Stimme" }, "einer Erkältung",
            new[] { "mich hat eine Erkältung erwischt", "ich habe mir eine starke Erkältung eingefangen", "ich bin stark erkältet und habe kaum Stimme", "ich habe Halsschmerzen und kaum noch Stimme" },
            new[] { "Seit gestern Abend kratzt der Hals, inzwischen habe ich kaum noch Stimme.", "Die Erkältung ist über Nacht deutlich schlimmer geworden.", "Ich habe es heute noch versucht, aber ohne Stimme ist Unterricht nicht möglich." }),
        new("fieber", 10, 1, 3, "", true, new[] { "Fieber", "hohes Fieber", "Fieber und Gliederschmerzen" }, "Fieber",
            new[] { "ich liege mit Fieber im Bett", "ich habe seit heute Nachmittag hohes Fieber", "ich habe Fieber und starke Gliederschmerzen" },
            new[] { "Das Fieber ist heute Abend deutlich gestiegen.", "Seit dem Nachmittag habe ich Fieber, an Unterricht ist nicht zu denken." }),
        new("infekt", 12, 2, 5, "", true, new[] { "grippaler Infekt", "Grippe", "Infekt" }, "eines grippalen Infekts",
            new[] { "ich habe einen grippalen Infekt", "mein Arzt hat mich wegen eines fieberhaften Infekts krankgeschrieben", "ich bin an einer Grippe erkrankt" },
            new[] { "Der Infekt hat mich ziemlich erwischt, die Ärztin rechnet mit einigen Tagen.", "Ich war heute beim Arzt, es ist ein ausgewachsener Infekt.", "Nach Fieber und Husten hat mich der Arzt für mehrere Tage krankgeschrieben." }),
        new("magen", 11, 1, 2, "", true, new[] { "Magen-Darm", "Magen-Darm-Infekt", "Magenprobleme" }, "eines Magen-Darm-Infekts",
            new[] { "ich habe mir einen Magen-Darm-Infekt eingefangen", "mir geht es seit heute Nachmittag sehr schlecht, vermutlich Magen-Darm", "ich habe einen Magen-Darm-Infekt" },
            new[] { "Seit der Nacht habe ich mit Magen-Darm zu kämpfen.", "Mir geht es seit dem Nachmittag sehr schlecht, ich vermute einen Magen-Darm-Infekt.", "Seit der Nacht habe ich Magen-Darm und bleibe aus Rücksicht auf alle zu Hause, bis es vorbei ist." }),
        new("migraene", 6, 1, 1, "", true, new[] { "Migräne", "Migräneattacke" }, "einer Migräne",
            new[] { "ich habe eine starke Migräne", "ich habe eine heftige Migräneattacke", "mich hat eine Migräne erwischt" },
            new[] { "Die Migräne hat in der Nacht begonnen und ist noch nicht abgeklungen.", "Leider hat sich eine Migräneattacke angekündigt, die Medikamente wirken noch nicht." }),
        new("ruecken", 5, 1, 4, "", true, new[] { "Rücken", "Hexenschuss", "Rückenprobleme" }, "akuter Rückenbeschwerden",
            new[] { "ich habe mir den Rücken verrenkt und kann mich kaum bewegen", "ich habe einen Hexenschuss", "mein Rücken macht nicht mit" },
            new[] { "Beim Tragen einer Kiste ist es mir in den Rücken geschossen.", "Ich kann mich seit heute Morgen kaum bewegen, die Orthopädin hat mir Ruhe verordnet." }),
        new("corona", 4, 3, 5, "", true, new[] { "Corona positiv", "positiver Coronatest" }, "einer Coronainfektion",
            new[] { "mein Coronatest ist positiv", "ich habe Symptome und ein positives Testergebnis auf Corona", "ich bin positiv auf Corona getestet" },
            new[] { "Nach Halsschmerzen am Nachmittag war der Schnelltest am Abend deutlich positiv.", "Der Test in der Praxis war heute Vormittag positiv." }),
        new("kind", 8, 1, 2, "", false, new[] { "Kind krank", "krankes Kind", "Kinderkrankentag" }, "der Erkrankung meines Kindes",
            new[] { "mein Sohn ist krank und ich muss ihn betreuen", "meine Tochter hat Fieber und kann nicht in die Kita", "ich muss mein krankes Kind betreuen", "unser Kleiner ist krank und die Betreuung ist nicht anders zu organisieren" },
            new[] { "Unser Kind ist heute Nacht mit Fieber aufgewacht, mein Partner ist beruflich unterwegs.", "Die Betreuung lässt sich leider nicht anders regeln, ich nehme einen Kinderkrankentag." }),
        new("kita", 3, 1, 1, "frueher", false, new[] { "Kita ruft an", "Kind abholen" }, "der Betreuung meines Kindes",
            new[] { "die Kita hat gerade angerufen, mein Kind hat Fieber und muss abgeholt werden", "die Kita schließt heute wegen Personalmangels früher", "die Schule meiner Tochter hat angerufen, ich muss sie abholen" },
            new[] { "Ich habe es eben erst erfahren und versuche, die betroffenen Klassen noch zu informieren." }),
        new("unwohl", 4, 1, 1, "frueher", true, new[] { "Unwohlsein", "Kreislaufprobleme", "plötzlich krank" }, "akuter Beschwerden",
            new[] { "mir ist im Lauf des Vormittags sehr schlecht geworden", "ich habe plötzlich starke Kopfschmerzen und Schwindel bekommen", "ich habe im Unterricht Fieber bekommen und muss nach Hause",
                    "mein Kreislauf macht heute nicht mit" },
            new[] { "Schon in der ersten Stunde ging es mir nicht gut, inzwischen geht es gar nicht mehr.", "Ich habe es bis zur Pause versucht, aber es wird immer schlimmer." }),
        new("zahn", 3, 1, 1, "spaeter", true, new[] { "Zahnarzt", "Zahnarzt-Notfall" }, "eines zahnärztlichen Notfalls",
            new[] { "ich habe einen Zahnarzt-Notfall und bekomme erst am Morgen einen Termin", "mir ist eine Füllung herausgebrochen, ich muss morgens zum Zahnarzt", "ich habe starke Zahnschmerzen und gleich morgens einen Termin beim Zahnarzt" },
            new[] { "Die Schmerzen haben in der Nacht angefangen, die Praxis nimmt mich gleich zu Beginn dran." }),
        new("arzt", 5, 1, 1, "termin", true, new[] { "Arzttermin", "Untersuchung" }, "eines Arzttermins",
            new[] { "ich habe einen dringenden Arzttermin", "ich muss zu einer Untersuchung ins Krankenhaus", "ich habe einen Termin zur Nachuntersuchung" },
            new[] { "Den Termin habe ich kurzfristig bekommen und möchte ihn nicht verschieben." }),
        new("facharzt", 3, 1, 1, "termin", true, new[] { "Facharzt", "Facharzttermin" }, "eines Facharzttermins",
            new[] { "ich habe einen Facharzttermin, der sich nicht verschieben ließ", "ich habe endlich einen Termin beim Facharzt bekommen", "ich muss zu einer fachärztlichen Untersuchung" },
            new[] { "Auf diesen Termin warte ich seit Wochen, eine Verlegung würde wieder Monate dauern." }),
        new("pflege", 2, 1, 3, "", false, new[] { "Pflegefall in der Familie", "familiärer Notfall" }, "eines Pflegefalls in der Familie",
            new[] { "mein Vater ist gestürzt und ich muss mich um ihn kümmern", "in meiner Familie gibt es einen akuten Pflegefall", "meine Mutter kommt aus dem Krankenhaus und ich muss die Pflege organisieren" },
            new[] { "Ich muss mich in den nächsten Tagen um die Versorgung kümmern, bis der Pflegedienst übernimmt." }),
        new("unfall", 2, 2, 6, "", true, new[] { "Unfall", "Sturz" }, "eines Unfalls",
            new[] { "ich hatte einen Fahrradunfall und bin krankgeschrieben", "ich bin gestürzt und habe mir das Handgelenk verletzt", "ich bin umgeknickt, das Sprunggelenk ist stark geschwollen" },
            new[] { "Es ist zum Glück nichts gebrochen, aber ich darf das Bein vorerst nicht belasten.", "In der Notaufnahme wurde eine Bänderverletzung festgestellt." }),
        new("dienstunfall", 1, 2, 8, "", true, new[] { "Dienstunfall", "Unfall auf dem Schulweg" }, "eines Dienstunfalls",
            new[] { "ich hatte auf dem Weg zur Schule einen Unfall", "ich habe mich bei der Pausenaufsicht verletzt", "ich bin auf der Klassenfahrt gestürzt und habe mich verletzt" },
            new[] { "Ein Durchgangsarzt hat mich krankgeschrieben.", "In der Ambulanz wurde ich gleich versorgt, es braucht aber ein paar Tage." }),
        new("op", 3, 10, 20, "", true, new[] { "Operation", "OP" }, "einer Operation",
            new[] { "ich muss mich leider einer Operation unterziehen", "ich werde operiert und brauche danach einige Zeit zur Genesung", "die geplante Operation ist kurzfristig vorgezogen worden",
                    "ich werde kurzfristig operiert" },
            new[] { "Der Eingriff ist geplant, danach rechne ich mit einigen Wochen Genesung.", "Nach der Operation bin ich voraussichtlich mehrere Wochen krankgeschrieben.",
                    "Ich werde in der Klinik operiert und rechne danach mit einigen Wochen Genesung." }),
        new("reha", 1.5, 15, 25, "", true, new[] { "Reha", "Rehabilitation" }, "einer Rehabilitationsmaßnahme",
            new[] { "meine Reha ist bewilligt worden und beginnt kurzfristig", "ich trete eine Rehabilitationsmaßnahme an", "nach meinem Bandscheibenvorfall beginnt jetzt die Reha" },
            new[] { "Die Maßnahme dauert voraussichtlich drei bis vier Wochen.", "Die Klinik hat einen frei gewordenen Platz angeboten, den ich annehmen möchte." }),
        // längere Ausfälle (siehe Langzeitart): nur über die eigene Regel für längere Ausfälle, nie als gewöhnliche Krankmeldung des Tages
        new("fraktur", 2, 15, 30, "", true, new[] { "Unfall", "Beinbruch", "Knochenbruch" }, "eines Unfalls",
            new[] { "ich hatte einen Unfall und habe mir das Bein gebrochen", "ich bin gestürzt und habe mir den Arm gebrochen", "ich bin beim Sport verunglückt, das Sprunggelenk ist gebrochen" },
            new[] { "Der Bruch muss mehrere Wochen ruhiggestellt werden.", "Ich trage einen Gips und darf das Bein vorerst nicht belasten.", "Der Bruch wurde gestern im Krankenhaus versorgt, die Heilung dauert einige Wochen." }),
        new("bandscheibe", 2, 10, 25, "", true, new[] { "Bandscheibenvorfall", "Bandscheibe" }, "eines Bandscheibenvorfalls",
            new[] { "ich habe einen Bandscheibenvorfall", "mein Orthopäde hat einen Bandscheibenvorfall festgestellt", "die Bandscheibe macht mir leider schwer zu schaffen" },
            new[] { "Ich kann im Moment weder lange sitzen noch stehen, die Behandlung braucht Zeit.", "Die Orthopädin rechnet mit einigen Wochen, bis ich wieder unterrichten kann." }),
        new("langzeit", 2, 15, 35, "", true, new[] { "längerfristig erkrankt", "längere Erkrankung" }, "einer längeren Erkrankung",
            new[] { "ich bin leider längerfristig erkrankt", "ich muss mich leider für längere Zeit krankmelden", "ich bin leider für längere Zeit erkrankt" },
            new[] { "Meine Ärztin hat mich für mehrere Wochen krankgeschrieben.", "Ich bitte um Verständnis, dass ich dazu keine Einzelheiten nenne." }),
    };

    /// <summary>Schreibstil einer Lehrkraft: 0 knapp, 1 locker, 2 sachlich, 3 förmlich, 4 ausführlich; Signaturform; Kürzel in der Signatur.</summary>
    public sealed record Schreibstil(int Ton, int Signatur, int Anrede, int Gruss);

    public static readonly string[] Tonarten = { "knapp", "locker", "sachlich", "förmlich", "ausführlich" };

    /// <summary>Stil der Lehrkraft (für dieselbe Lehrkraft immer gleich).</summary>
    public static Schreibstil StilDer(long seed, string lehrer)
    {
        var z = Zufall.Fuer(seed, "stil", lehrer);
        var ton = z.Gewichtet(new[] { (0, 22.0), (1, 20.0), (2, 30.0), (3, 13.0), (4, 15.0) }, x => x.Item2).Item1;
        return new(ton, z.Zahl(0, 5), z.Zahl(0, 9), z.Zahl(0, 9));
    }

    private static readonly string[][] AnredeJeTon =
    {
        new[] { "Hallo,", "Moin,", "Hallo zusammen,", "", "Hi," },
        new[] { "Hallo zusammen,", "Hallo ihr Lieben,", "Liebes Vertretungsteam,", "Hi zusammen,", "Hallo liebes Vertretungsteam," },
        new[] { "Hallo zusammen,", "Liebe Kolleginnen und Kollegen,", "Liebes Vertretungsteam,", "Guten Tag,", "Hallo," },
        new[] { "Liebe Kolleginnen und Kollegen,", "Guten Tag,", "Liebes Vertretungsteam,", "Sehr geehrte Damen und Herren," },
        new[] { "Liebe Kolleginnen und Kollegen,", "Liebes Vertretungsteam,", "Hallo zusammen,", "Liebe Kolleginnen und Kollegen im Vertretungsteam," },
    };

    private static readonly string[][] GruesseJeTon =
    {
        new[] { "VG", "LG", "Gruß", "Viele Grüße", "Danke!" },
        new[] { "Liebe Grüße", "LG und danke euch!", "Danke euch und bis bald", "Viele Grüße und bis bald", "Liebe Grüße und danke fürs Einspringen" },
        new[] { "Viele Grüße", "Beste Grüße", "Freundliche Grüße", "Danke und viele Grüße" },
        new[] { "Mit freundlichen Grüßen", "Freundliche Grüße", "Mit besten Grüßen" },
        new[] { "Vielen Dank fürs Organisieren und viele Grüße", "Herzliche Grüße", "Danke für eure Unterstützung und viele Grüße", "Herzliche Grüße und danke im Voraus" },
    };

    private static string Gross(string t) => t.Length == 0 ? t : char.ToUpper(t[0], CultureInfo.GetCultureInfo("de-DE")) + t[1..];

    /// <summary>Name im Betreff: Nachname, Kürzel bzw. voller Name (wer im Betreff nur den Vornamen nennt, ist im Kollegium nicht eindeutig).</summary>
    private static string Name(Stand s, string lehrer, Zufall z) =>
        s.Lehrer.TryGetValue(lehrer, out var l) && l.Vorname.Length > 0 ? z.Wahl(new[] { l.Name, lehrer, $"{l.Vorname} {l.Name}" }) : lehrer;

    /// <summary>Signatur in der festen Form der Lehrkraft: Vorname, Kürzel bzw. voller Name, gelegentlich mit Kürzel (Mitteilung in der App, ohne Gerätezeile).</summary>
    private static string Signatur(Stand s, string lehrer, Schreibstil st)
    {
        if (!s.Lehrer.TryGetValue(lehrer, out var l) || l.Vorname.Length == 0) return lehrer;
        return (st.Ton, st.Signatur % 4) switch
        {
            (0, 0 or 1) => l.Vorname,
            (0, _) => lehrer,
            (1, _) => st.Signatur % 2 == 0 ? l.Vorname : $"{l.Vorname} ({lehrer})",
            (3, 0 or 1) => $"{l.Vorname} {l.Name}",
            (3, _) => $"{l.Vorname} {l.Name} ({lehrer})",
            (_, 0) => $"{l.Vorname} {l.Name}",
            (_, 1) => $"{l.Vorname} {l.Name} ({lehrer})",
            (_, 2) => $"{l.Vorname[0]}. {l.Name}",
            _ => l.Vorname,
        };
    }

    private string AnredeVon(Schreibstil st, Zufall z)
    {
        var h = _uhr.Jetzt.Hour;
        var liste = AnredeJeTon[st.Ton];
        // meist die gewohnte Anrede, manchmal eine andere bzw. eine zur Tageszeit
        if (st.Ton is 1 or 2 or 4 && z.Chance(0.15)) return h >= 18 ? "Guten Abend," : h < 9 ? "Guten Morgen," : z.Wahl(liste);
        return z.Chance(0.7) ? liste[st.Anrede % liste.Length] : z.Wahl(liste);
    }

    private static string GrussVon(Schreibstil st, Zufall z)
    {
        var liste = GruesseJeTon[st.Ton];
        return z.Chance(0.7) ? liste[st.Gruss % liste.Length] : z.Wahl(liste);
    }

    /// <summary>Text mit Anrede, Absätzen, Gruß und Signatur zusammensetzen (ohne Anrede beginnt der Text groß).</summary>
    private string Brief(Stand s, string lehrer, Schreibstil st, Zufall z, IEnumerable<string> absaetze)
    {
        var anrede = AnredeVon(st, z);
        var teile = absaetze.Where(a => a.Length > 0).ToList();
        if (teile.Count == 0) teile.Add("");
        if (anrede.Length == 0) teile[0] = Gross(teile[0]);
        var sb = new StringBuilder();
        if (anrede.Length > 0) sb.Append(anrede).Append("\n\n");
        sb.Append(string.Join("\n\n", teile));
        sb.Append("\n\n").Append(GrussVon(st, z)).Append('\n').Append(Signatur(s, lehrer, st));
        var text = sb.ToString().Replace(".. ", ". ").Replace("..\n", ".\n").Replace(" ,", ",");
        // Zeitbezug zum Sendezeitpunkt: vormittags gesendet ist „heute Nachmittag“ bzw. „heute Abend“ schon gestern gewesen; abends gesendet ist
        // das Kind nicht „heute Nacht aufgewacht“, sondern hat seit dem Nachmittag Fieber
        if (_uhr.Jetzt.Hour >= 12)
            text = text.Replace("Unser Kind ist heute Nacht mit Fieber aufgewacht", "Unser Kind hat seit heute Nachmittag Fieber");
        if (_uhr.Jetzt.Hour < 12)
            text = text.Replace("seit heute Nachmittag", "seit gestern Nachmittag").Replace("heute Abend", "gestern Abend").Replace("Seit dem Nachmittag", "Seit gestern Nachmittag")
                .Replace("am Abend deutlich positiv", "gestern Abend deutlich positiv").Replace("Nach Halsschmerzen am Nachmittag", "Nach Halsschmerzen gestern Nachmittag");
        return text;
    }

    // ------------------------------------------------------------------------------------------ Ereignisse

    /// <remarks>
    /// Folge- und Gesundmeldungen (Ende nachgereicht, Verlängerung, früher zurück) nur, wenn die Erstmeldung dieses Ausfalls tatsächlich
    /// verschickt wurde. Sonst (Erstmeldung vor der Nachholgrenze bzw. vor dem Start, Ausfall nach geänderten Reglern oder Ausnahmen neu berechnet,
    /// Krankmeldungen zeitweise ausgeschaltet) bliebe eine Gesundmeldung ohne vorherige Krankmeldung. Ausnahme: Verlängerung einer schon vor dem
    /// Bekanntwerden laufenden eingetragenen Abwesenheit („fort“), sie trägt die weiteren Meldungen. Außerdem nichts, was schon gemeldet ist
    /// (siehe <see cref="Ueberholt"/>).
    /// </remarks>
    private IEnumerable<Ereignis> Meldungen(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a) =>
        Entwuerfe(s, e, w, a).Select(x => new Ereignis(x.Schluessel, x.Zeit, () =>
        {
            if (!x.Schluessel.EndsWith("|start", StringComparison.Ordinal) && !x.Schluessel.Contains("|fort|", StringComparison.Ordinal) && !ErstmeldungGesendet(x.Schluessel))
                throw new InvalidOperationException(ErstmeldungFehlt);
            if (Ueberholt(x.Schluessel) is { } grund) throw new InvalidOperationException(grund);
            Senden(s, e, a.Lehrer, x.Text());
        }) { Relevant = a.Bis });

    private const string ErstmeldungFehlt = "Erstmeldung des Ausfalls nicht gesendet";

    /// <summary>
    /// Schon gemeldet (eine Meldungskette je Lehrkraft): eine Erstmeldung für Tage, die eine frühere Verlängerung bereits abdeckt; eine Verlängerung,
    /// deren Ende schon genannt wurde (bzw. ein späteres), oder deren Zeitraum schon eine eigene Erstmeldung hatte (Ausfall nachträglich mit einer
    /// davor eingetragenen Abwesenheit zusammengeführt). Grund bzw. null.
    /// </summary>
    private string? Ueberholt(string schluessel)
    {
        var teile = schluessel.Split('|');
        if (teile.Length < 4 || !DateOnly.TryParseExact(teile[2], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var von)) return null;
        var gesendet = _db.Liste("SELECT schluessel FROM simulation_ereignisse WHERE schluessel LIKE @p AND ergebnis = 'ok'", r => r.Text("schluessel"),
                Db.P("@p", $"km|{teile[1]}|%"))
            .Select(k => k.Split('|')).Where(k => k.Length >= 4 && DateOnly.TryParseExact(k[2], "yyyy-MM-dd", Inv, DateTimeStyles.None, out _))
            .Select(k => (Von: DateOnly.ParseExact(k[2], "yyyy-MM-dd", Inv), Art: k[3],
                Bis: k.Length >= 5 && DateOnly.TryParseExact(k[4], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var b) ? b : (DateOnly?)null)).ToList();
        if (teile[3] == "start")
            return gesendet.Any(g => g.Art is "verl" or "fort" && g.Von < von && g.Bis >= von) ? "Zeitraum bereits als Verlängerung gemeldet" : null;
        if (teile[3] is "verl" or "fort" && teile.Length >= 5 && DateOnly.TryParseExact(teile[4], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var bis))
        {
            if (gesendet.Any(g => g.Art is "verl" or "fort" && g.Von == von && g.Bis >= bis)) return "Ende bereits gemeldet";
            if (gesendet.Any(g => g.Art == "start" && g.Von > von && g.Von <= bis)) return "Zeitraum bereits mit eigener Krankmeldung gemeldet";
        }
        return null;
    }

    /// <summary>Basis „km|Lehrkraft|Beginn“ eines Krankmeldungsschlüssels.</summary>
    private static string Ausfallbasis(string schluessel)
    {
        var teile = schluessel.Split('|');
        return string.Join("|", teile.Take(3));
    }

    /// <summary>Erstmeldung bzw. (ohne sie) Verlängerung einer schon laufenden eingetragenen Abwesenheit gesendet.</summary>
    private bool ErstmeldungGesendet(string schluessel) =>
        Convert.ToInt32(_db.Wert("SELECT COUNT(*) FROM simulation_ereignisse WHERE (schluessel = @s OR schluessel LIKE @f) AND ergebnis = 'ok'",
            Db.P("@s", Ausfallbasis(schluessel) + "|start"), Db.P("@f", Ausfallbasis(schluessel) + "|fort|%"))) > 0;

    /// <summary>
    /// Nachbessern: bereits verschickte Folge- bzw. Gesundmeldungen ohne gesendete Erstmeldung (ältere Versionen) entfernen, nur Mitteilungen der
    /// simulierten Konten. Das Ereignis bleibt als erledigt vermerkt, damit es nicht erneut gesendet wird.
    /// </summary>
    private int VerwaisteKrankmeldungenEntfernen(Stand s)
    {
        var gesendet = _db.Liste("SELECT schluessel, zeit, ergebnis FROM simulation_ereignisse WHERE schluessel LIKE 'km|%'",
            r => (S: r.Text("schluessel"), Z: r.Text("zeit"), E: r.Text("ergebnis"))).ToList();
        bool Erste(string k) => k.EndsWith("|start", StringComparison.Ordinal) || k.Contains("|fort|", StringComparison.Ordinal);
        var erste = gesendet.Where(x => x.E == "ok" && Erste(x.S)).Select(x => Ausfallbasis(x.S)).ToHashSet(StringComparer.Ordinal);
        var n = 0;
        foreach (var x in gesendet.Where(x => x.E == "ok" && !Erste(x.S) && !erste.Contains(Ausfallbasis(x.S))))
        {
            var lehrer = x.S.Split('|')[1];
            var login = KontoPraefix + "l." + (s.Lehrer.TryGetValue(lehrer, out var l) ? l.Kurz : lehrer).ToLowerInvariant();
            if (_bd.NachLogin(login) is not { } konto) continue;
            var ids = _db.Liste("SELECT id FROM mitteilungen WHERE absender_id = @a AND erstellt = @z", r => r.Zahl("id"), Db.P("@a", konto.Id), Db.P("@z", x.Z));
            _db.Transaktion(c =>
            {
                foreach (var id in ids)
                {
                    Db.Ausfuehren(c, "DELETE FROM mitteilung_empfaenger WHERE mitteilung_id = @m", Db.P("@m", id));
                    Db.Ausfuehren(c, "DELETE FROM mitteilung_anhaenge WHERE mitteilung_id = @m", Db.P("@m", id));
                    Db.Ausfuehren(c, "DELETE FROM mitteilungen WHERE id = @m", Db.P("@m", id));
                }
                Db.Ausfuehren(c, "UPDATE simulation_ereignisse SET ergebnis = @e WHERE schluessel = @s", Db.P("@e", ErstmeldungFehlt + " (entfernt)"), Db.P("@s", x.S));
            });
            n += ids.Count();
        }
        return n;
    }

    /// <summary>Alle Meldungen der Lehrkräfte im Zeitraum, wie sie verschickt würden (Lehrkraft, Zeitpunkt, Betreff, Text), ohne sie zu senden.</summary>
    /// <remarks>Erste = erste Meldung eines Ausfalls (keine Verlängerung, kein nachgereichtes Ende und keine Gesundmeldung).</remarks>
    public List<(string Lehrer, DateTime Zeit, string Betreff, string Text, bool Erste)> Krankmeldungsvorschau(Stand s, Simulationseinstellungen e, DateTime von, DateTime bis)
    {
        var w = Welt(s, e, von, bis);
        var res = new List<(string, DateTime, string, string, bool)>();
        foreach (var a in w.Ausfaelle)
            foreach (var x in Entwuerfe(s, e, w, a))
                using (_uhr.Simuliert(x.Zeit))
                {
                    var (b, t) = x.Text();
                    res.Add((a.Lehrer, x.Zeit, b, t, x.Schluessel.EndsWith("|start", StringComparison.Ordinal)));
                }
        return res;
    }

    private Stand? _betroffeneStand;
    private object? _betroffeneWeb;
    private readonly Dictionary<string, bool> _hatBetroffene = new(StringComparer.Ordinal);

    /// <summary>
    /// Hat der Ausfall laut aktuellem Plan mindestens eine betroffene Stunde? Zwischengespeichert je Lehrkraft, Tagen und Stunden, solange sich Stand und
    /// gemeldete Abwesenheiten nicht ändern (die Welt wird täglich neu berechnet, die Pläne bleiben gleich).
    /// </summary>
    private bool HatBetroffene(Stand s, Weltstand w, Ausfall a)
    {
        var schluessel = $"{a.Lehrer}|{string.Join(",", a.Tage.Select(t => t.DayNumber))}|{(a.Art.Teil ? $"{a.StundeVon}-{a.StundeBis}" : "")}|{w.Seed}|{w.Klassentermine}";
        lock (_hatBetroffene)
        {
            if (!ReferenceEquals(_betroffeneStand, s) || !ReferenceEquals(_betroffeneWeb, _plan.WebAbsenzen) || _hatBetroffene.Count > 20000)
            {
                _hatBetroffene.Clear();
                _betroffeneStand = s;
                _betroffeneWeb = _plan.WebAbsenzen;
            }
            if (_hatBetroffene.TryGetValue(schluessel, out var ja)) return ja;
        }
        var neu = BetroffeneStunden(s, a, a.Bis, w).Count > 0;
        lock (_hatBetroffene) _hatBetroffene[schluessel] = neu;
        return neu;
    }

    /// <summary>Wie <see cref="Krankmeldungsvorschau"/>, mit Ausfall und Ereignisschlüssel (Tests: genanntes Ende, Uhrzeiten).</summary>
    public List<(Ausfall Ausfall, string Schluessel, DateTime Zeit, string Betreff, string Text)> KrankmeldungenJeAusfall(Stand s, Simulationseinstellungen e, DateTime von, DateTime bis)
    {
        var w = Welt(s, e, von, bis);
        var res = new List<(Ausfall, string, DateTime, string, string)>();
        foreach (var a in w.Ausfaelle)
            foreach (var x in Entwuerfe(s, e, w, a).Where(x => x.Zeit >= von && x.Zeit <= bis))
                using (_uhr.Simuliert(x.Zeit))
                {
                    var (b, t) = x.Text();
                    res.Add((a, x.Schluessel, x.Zeit, b, t));
                }
        return res;
    }

    /// <summary>
    /// Meldungen eines Ausfalls, eine Kette je Lehrkraft: Erstmeldung, Verlängerungen bzw. nachgereichtes Ende (jede mit einem späteren
    /// Rückkehrtag als zuletzt genannt) und selten eine Gesundmeldung (früher zurück, Rückkehr nach einer Meldung ohne Ende); Bis = in der Meldung
    /// genanntes Ende (Erstmeldung, Verlängerung), sonst null. An einem Tag höchstens eine Meldung: die Gesundmeldung entfällt an einem Tag, an dem
    /// schon eine andere Meldung der Kette kommt.
    /// </summary>
    private List<(string Schluessel, DateTime Zeit, Func<(string, string)> Text, DateOnly? Bis)> Entwuerfe(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a)
    {
        var res = new List<(string Schluessel, DateTime Zeit, Func<(string, string)> Text, DateOnly? Bis)>();
        foreach (var x in EntwuerfeRoh(s, e, w, a).OrderBy(x => x.Bis is null ? 1 : 0).ThenBy(x => x.Zeit))
            if (x.Bis is not null || !res.Any(y => y.Zeit.Date == x.Zeit.Date)) res.Add(x);
        return res.OrderBy(x => x.Zeit).ToList();
    }

    /// <summary>Zuletzt (bis <paramref name="jetzt"/>) in einer Meldung genanntes Ende des Ausfalls; ohne Meldung null.</summary>
    private DateOnly? GenanntesEnde(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a, DateTime jetzt) =>
        Entwuerfe(s, e, w, a).Where(x => x.Bis is not null && x.Zeit <= jetzt).Select(x => x.Bis).LastOrDefault();

    /// <summary>Verlängert ein neues Ende die Abwesenheit wirklich (späterer Rückkehrtag als beim zuletzt genannten Ende)?</summary>
    private static bool Verlaengert(Weltstand w, string lehrer, DateOnly alt, DateOnly neu) => neu > alt && w.NaechsterEinsatz(lehrer, neu) > w.NaechsterEinsatz(lehrer, alt);

    private IEnumerable<(string Schluessel, DateTime Zeit, Func<(string, string)> Text, DateOnly? Bis)> EntwuerfeRoh(Stand s, Simulationseinstellungen e, Weltstand w, Ausfall a)
    {
        var z = Zufall.Fuer(w.Seed, "km", a.Lehrer, a.Von);
        var startZeit = DateTime.TryParse(e.Start, Inv, DateTimeStyles.None, out var st) ? st.AddMinutes(1) : DateTime.MinValue;
        var basis = $"km|{a.Lehrer}|{a.Von:yyyy-MM-dd}";
        // ohne eine einzige betroffene Stunde laut aktuellem Plan (freie Tage, alles entfällt ohnehin) meldet sich niemand
        if (!HatBetroffene(s, w, a)) yield break;
        // erster Abschnitt; anschließende Abschnitte (siehe Verketten) kommen als Verlängerung
        var eigene = a.EigeneTage;
        var eigenesBis = eigene[^1];
        // Erste Meldung: Termine einige Tage vorher; später kommen am Morgen selbst; früher gehen im Lauf des Vormittags;
        // sonst meist am Nachmittag bzw. Abend davor, manchmal nachts bzw. früh morgens
        // Mit „nur am Vorabend“ (w.NurAbends) alles am Abend davor bzw. an einem freien Tag davor (siehe Abendzeit)
        DateTime zeit;
        if (a.Art.Modus == "termin") zeit = Um(a.Von.AddDays(-z.Zahl(1, 5)), z.Zahl(14 * 60, 20 * 60 + 30));
        else if (a.Art.Modus == "spaeter") zeit = w.NurAbends ? Um(a.Von.AddDays(-1), z.Zahl(17 * 60, 21 * 60 + 30)) : Um(a.Von, z.Zahl(5 * 60 + 40, 7 * 60 + 15));
        else if (a.Art.Modus == "frueher") zeit = w.NurAbends ? Um(a.Von.AddDays(-1), z.Zahl(17 * 60, 21 * 60)) : Um(a.Von, z.Zahl(9 * 60 + 30, 11 * 60 + 30));
        else
        {
            var vortag = a.Von.AddDays(-1);
            // überwiegend am Vortag zwischen 11:00 und 20:30 Uhr; früh morgens für den Tag selbst nur selten (akute Fälle wie Magen-Darm, krankes Kind,
            // Unfall), später am Abend gelegentlich, nachts sehr selten. Nur am Vorabend: zwischen 16:00 und 22:00 Uhr, akute Fälle eher spät am Abend
            var akut = a.Art.Id is "magen" or "kind" or "unfall" or "dienstunfall" or "migraene" or "fieber" or "fraktur";
            zeit = w.NurAbends
                ? z.Gewichtet(new[] { (1, 48.0), (2, 22.0), (5, akut ? 18.0 : 6.0) }, x => x.Item2).Item1 switch
                {
                    1 => Um(vortag, z.Zahl(17 * 60, 20 * 60 + 30)),
                    2 => Um(vortag, z.Zahl(16 * 60, 17 * 60)),
                    _ => Um(vortag, z.Zahl(20 * 60 + 31, 22 * 60)),
                }
                : z.Gewichtet(new[] { (1, 48.0), (2, 34.0), (5, 6.0), (3, akut ? 2.5 : 0.3), (4, akut ? 16.0 : 3.0) }, x => x.Item2).Item1 switch
                {
                    1 => Um(vortag, z.Zahl(17 * 60, 20 * 60 + 30)),
                    2 => Um(vortag, z.Zahl(11 * 60, 17 * 60)),
                    5 => Um(vortag, z.Zahl(20 * 60 + 31, 22 * 60 + 30)),
                    3 => z.Chance(0.5) ? Um(vortag, z.Zahl(22 * 60 + 30, 23 * 60 + 59)) : Um(a.Von, z.Zahl(0, 4 * 60 + 30)),
                    _ => Um(a.Von, z.Zahl(5 * 60 + 15, 7 * 60 + 15)),
                };
            // nach einem Wochenende bzw. Ferien: meist am letzten freien Tag (Sonntag bzw. letzter Ferientag) nachmittags oder abends, gelegentlich schon
            // am Samstag bzw. einige Tage vorher (Erkrankung seit Freitag), selten erst am Morgen
            if (!w.Schultag(vortag) && z.Chance(0.12))
            {
                var frei = vortag;
                while (!w.Schultag(frei.AddDays(-1)) && frei.AddDays(-1) >= vortag.AddDays(-2)) frei = frei.AddDays(-1);
                zeit = Um(frei, z.Zahl(11 * 60, 20 * 60 + 30));
            }
            // geplante Operation bzw. Reha: einige Tage vorher angekündigt
            if (a.Art.Id is "op" or "reha" && z.Chance(0.6)) zeit = Um(a.Von.AddDays(-z.Zahl(3, 10)), z.Zahl(13 * 60, 20 * 60));
        }
        if (!a.Eingetragen) zeit = Abendzeit(w, zeit, a.Von);
        // eingetragene Abwesenheit: nie vor dem Zeitpunkt, zu dem sie bekannt war; erst am ersten Tag nach Unterrichtsbeginn bekannt, gibt es keine
        // (rückdatierte) Meldung, nur eine anschließende Verlängerung; genannt wird das zuerst eingetragene Ende, eine spätere Verlängerung kommt
        // als eigene Meldung
        DateOnly? festEnde = null;
        var ohneStart = false;
        if (a.Eingetragen)
        {
            var bekannt = GesehenAm(a.Lehrer, a.Von).AddMinutes(Zufall.Fuer(w.Seed, "kme", a.Lehrer, a.Von).Zahl(10, 90));
            if (zeit < bekannt) zeit = bekannt;
            // nur am Vorabend: nie früher als bekannt, also gegebenenfalls erst am Abend (für den ersten Tag dann zu spät, siehe unten)
            zeit = Fenster(w, zeit);
            if (zeit > Um(a.Von, 7 * 60 + 30))
            {
                if (a.Folge.Count == 0) yield break;
                ohneStart = true;
            }
            festEnde = ErstesEnde(a);
        }
        // lange Ausfälle in Abschnitten (siehe Abschnittsenden): zuerst bis zum Ende des ersten, dann Verlängerungen (Folgebescheinigungen)
        var enden = festEnde is null ? Abschnittsenden(w.Seed, a) : new List<int> { eigene.Count - 1 };
        var lang = enden.Count > 1;
        // längerer Ausfall über mehrere Wochen: Ende genannt, in Abschnitten bzw. offen („voraussichtlich mehrere Wochen“)
        var langzeit = festEnde is null ? Langzeitankuendigung(w.Seed, a) : "";
        // ohne genanntes Ende („ich melde mich, sobald ich mehr weiß“) bzw. länger angekündigt als tatsächlich krank (früher zurück)
        var ankuendigung = ohneStart || lang ? "fest" : Ankuendigung(w, a);
        var ersteBis = festEnde ?? (lang ? eigene[enden[0]] : ankuendigung switch { "offen" => a.Von, "frueh" => AngekuendigtesEnde(w, a), _ => eigenesBis });
        var erstZeit = Max(zeit, startZeit);
        var offen = ankuendigung == "offen";
        if (!ohneStart) yield return (basis + "|start", erstZeit, () => Krankmeldung(s, w, a, ersteBis, Zufall.Fuer(w.Seed, "km", a.Lehrer, a.Von, "text"), offen), ersteBis);
        // zuletzt genanntes Ende: jede Verlängerung nennt einen späteren Rückkehrtag
        var genannt = ersteBis;
        // ohne genanntes Ende und mehrtägig: am ersten Tag (nach dem Arztbesuch) das Ende nachreichen, spätestens am Abend vor dem zweiten Tag
        if (offen && langzeit != "offen" && eigene.Count > 1 && Verlaengert(w, a.Lehrer, genannt, eigenesBis))
        {
            var zo = Zufall.Fuer(w.Seed, "kmo", a.Lehrer, a.Von);
            var zeitO = Abendzeit(w, Um(a.Von, zo.Zahl(11 * 60, 18 * 60)), eigene[1]);
            if (!w.NurAbends && zeitO < erstZeit.AddHours(8)) zeitO = erstZeit.AddHours(8);
            yield return ($"{basis}|verl|{eigenesBis:yyyy-MM-dd}", Max(zeitO, startZeit), () => EndeNachgereicht(s, w, a, eigenesBis, Zufall.Fuer(w.Seed, "kmo", a.Lehrer, a.Von, "text")), eigenesBis);
            genannt = eigenesBis;
        }
        if (festEnde is { } fe && Verlaengert(w, a.Lehrer, fe, eigenesBis))
        {
            var zv = Zufall.Fuer(w.Seed, "kmv", a.Lehrer, a.Von, eigenesBis);
            var zeitV = Um(fe, zv.Zahl(12 * 60, 19 * 60));
            var bekannt = GesehenAm(a.Lehrer, a.Von, eigenesBis).AddMinutes(zv.Zahl(10, 90));
            if (zeitV < bekannt) zeitV = bekannt;
            zeitV = Fenster(w, zeitV);
            yield return ($"{basis}|verl|{eigenesBis:yyyy-MM-dd}", Max(zeitV, startZeit), () => Verlaengerung(s, w, a, eigenesBis, Zufall.Fuer(w.Seed, "kmv", a.Lehrer, a.Von, eigenesBis, "text")), eigenesBis);
            genannt = eigenesBis;
        }
        if (lang)
            for (var k = 1; k < enden.Count; k++)
            {
                // i: erster Tag des neuen Abschnitts
                var i = enden[k - 1] + 1;
                var bis = eigene[enden[k]];
                if (!Verlaengert(w, a.Lehrer, genannt, bis)) continue;
                var zv = Zufall.Fuer(w.Seed, "kmv", a.Lehrer, a.Von, i);
                var tag = eigene[i - 1];
                // liegt ein Wochenende dazwischen, kommt die Folgebescheinigung oft erst am Samstag bzw. Sonntag
                var naechster = eigene[i];
                var wochenende = Enumerable.Range(1, Math.Max(0, naechster.DayNumber - tag.DayNumber - 1)).Select(n => tag.AddDays(n)).ToList();
                var zeitV = Abendzeit(w, wochenende.Count > 0 && zv.Chance(0.45) ? Um(zv.Wahl(wochenende), zv.Zahl(11 * 60, 20 * 60 + 30)) : Um(tag, zv.Zahl(12 * 60, 19 * 60)), naechster);
                yield return ($"{basis}|verl|{i}", Max(zeitV, startZeit), () => Verlaengerung(s, w, a, bis, Zufall.Fuer(w.Seed, "kmv", a.Lehrer, a.Von, i, "text")), bis);
                genannt = bis;
            }
        // anschließende Abschnitte (noch krank, nach dem Wochenende bzw. den freien Tagen nicht wieder da): Verlängerung am letzten Tag davor
        // (nachmittags, nach dem Arztbesuch) bzw. an einem freien Tag dazwischen; eingetragene nie vor ihrem Bekanntwerden
        foreach (var f in a.Folge)
        {
            if (!Verlaengert(w, a.Lehrer, genannt, f.Bis)) continue;
            var zf = Zufall.Fuer(w.Seed, "kmf", a.Lehrer, a.Von, f.Bis);
            var vorher = a.Tage.Last(t => t < f.Von);
            var frei = Enumerable.Range(1, Math.Max(0, f.Von.DayNumber - vorher.DayNumber - 1)).Select(n => vorher.AddDays(n)).ToList();
            var zeitF = frei.Count > 0 && zf.Chance(0.4) ? Um(zf.Wahl(frei), zf.Zahl(11 * 60, 19 * 60)) : Um(vorher, zf.Zahl(12 * 60, 19 * 60));
            if (f.Eingetragen && GesehenAm(a.Lehrer, f.Von, f.Bis).AddMinutes(zf.Zahl(10, 90)) is var bekannt && zeitF < bekannt) zeitF = bekannt;
            // nicht am selben Abend wie die Erstmeldung
            if (!ohneStart && zeitF < erstZeit.AddHours(12)) zeitF = erstZeit.AddHours(12);
            zeitF = f.Eingetragen ? Fenster(w, zeitF) : Abendzeit(w, zeitF, f.Von);
            var bisF = f.Bis;
            // ohne eigene Erstmeldung trägt die Verlängerung die weiteren Meldungen („fort“)
            yield return ($"{basis}|{(ohneStart ? "fort" : "verl")}|{bisF:yyyy-MM-dd}", Max(zeitF, startZeit), () => Verlaengerung(s, w, a, bisF, Zufall.Fuer(w.Seed, "kmf", a.Lehrer, a.Von, bisF, "text")), bisF);
            genannt = bisF;
        }
        // Bescheinigungen gehen an das Sekretariat, nicht an die Vertretungsplanung: keine eigene Meldung dazu. Eine Rückmeldung zur Rückkehr nur,
        // wenn die Planung sie braucht: früher zurück als angekündigt (immer) bzw. nach einer eintägigen Meldung ohne Ende (oft, aber nicht immer;
        // wer nichts schreibt, kommt einfach). Wer wie angekündigt zurückkommt, meldet sich nicht noch einmal.
        if (ankuendigung == "frueh" || offen && langzeit == "offen" || offen && a.Tage.Count == 1 && Zufall.Fuer(w.Seed, "kmg", a.Lehrer, a.Von, "offen").Chance(0.55))
        {
            var zg = Zufall.Fuer(w.Seed, "kmg", a.Lehrer, a.Von);
            // vor einem Wochenende bzw. Ferien: auch am Sonntag bzw. letzten Ferientag
            var wieder = w.NaechsterEinsatz(a.Lehrer, a.Bis);
            var tagG = wieder.DayNumber - a.Bis.DayNumber > 1 && zg.Chance(0.4) ? wieder.AddDays(-1) : a.Bis;
            var zeitG = Abendzeit(w, Um(tagG, zg.Zahl(15 * 60, 20 * 60 + 30)), wieder);
            if (!w.NurAbends && zeitG < erstZeit.AddHours(8)) zeitG = erstZeit.AddHours(8);
            var frueh = ankuendigung == "frueh";
            yield return ($"{basis}|gesund", Max(zeitG, startZeit), () => Gesundmeldung(s, w, a, Zufall.Fuer(w.Seed, "kmg", a.Lehrer, a.Von, "text"), frueh), null);
        }
    }

    /// <summary>
    /// Wie die Lehrkraft einen längeren Ausfall (<see cref="Langzeitart"/>, mindestens zehn Schultage) meldet: <c>fest</c> (Ende von Anfang an
    /// bekannt), <c>abschnitte</c> (Bescheinigungen über zwei bis vier Wochen, jeweils mit Folgebescheinigung) bzw. <c>offen</c> („voraussichtlich
    /// mehrere Wochen“, kurze Rückmeldung vor der Rückkehr). Leer für alle anderen Ausfälle; fest je Startwert, Lehrkraft und Beginn.
    /// </summary>
    public static string Langzeitankuendigung(long seed, Ausfall a)
    {
        if (a.Eingetragen || !Langzeitart(a.Art) || a.EigeneTage.Count < 10) return "";
        var w = Zufall.Fuer(seed, "klz", a.Lehrer, a.Von).Wert();
        return w < 0.3 ? "fest" : w < 0.8 ? "abschnitte" : "offen";
    }

    /// <summary>
    /// Enden der Abschnitte, in denen die Lehrkraft den ersten Abschnitt eines Ausfalls meldet (Indizes in <see cref="Ausfall.EigeneTage"/>, das letzte
    /// ist immer das Ende): längere Ausfälle mit Bescheinigungen über 10 bis 20 Schultage (zwei bis vier Wochen, auch der letzte Abschnitt nie kürzer als
    /// zehn Schultage), andere Ausfälle über mehr als sechs Schultage zunächst bis zum Ende der ersten Woche und dann wochenweise; sonst nur das Ende.
    /// </summary>
    public static List<int> Abschnittsenden(long seed, Ausfall a)
    {
        var n = a.EigeneTage.Count;
        var res = new List<int>();
        var lz = Langzeitankuendigung(seed, a);
        if (lz == "abschnitte")
        {
            var z = Zufall.Fuer(seed, "kla", a.Lehrer, a.Von);
            for (var i = z.Zahl(9, 14); i < n - 1; i += z.Zahl(10, 20)) res.Add(i);
            while (res.Count > 0 && n - 1 - res[^1] < 10) res.RemoveAt(res.Count - 1);
        }
        else if (lz.Length == 0 && !a.Eingetragen && n > 6)
            for (var i = 4; i < n - 1; i += 5) res.Add(i);
        res.Add(n - 1);
        return res;
    }

    /// <summary>
    /// Wie die Lehrkraft das Ende in der ersten Meldung ankündigt: <c>fest</c> (das tatsächliche Ende, der Normalfall), <c>offen</c> (kein Ende,
    /// „ich melde mich, sobald ich mehr weiß“: eintägig bleibt es dabei, mehrtägig kommt am ersten Tag nach dem Arztbesuch das Ende) bzw.
    /// <c>frueh</c> (länger krankgeschrieben als nötig, kommt früher zurück und sagt Bescheid). Nur für ganztägige Ausfälle ohne Vorgeschichte
    /// (kein Rückfall, nicht eingetragen, ohne Fortsetzung); fest je Startwert, Lehrkraft und Beginn.
    /// </summary>
    public static string Ankuendigung(Weltstand w, Ausfall a)
    {
        if (a.Eingetragen || a.Art.Teil || a.Folge.Count > 0 || a.Bezug is "rueckfall" or "erneut" or "folgetermin") return "fest";
        if (Langzeitankuendigung(w.Seed, a) is { Length: > 0 } lz) return lz == "offen" ? "offen" : "fest";
        if (a.Tage.Count > 6) return "fest";
        var z = Zufall.Fuer(w.Seed, "kmk", a.Lehrer, a.Von);
        var n = a.Tage.Count;
        if (a.Art.Id is "erkaeltung" or "fieber" or "infekt" or "magen" or "ruecken" or "kind" && z.Chance(n == 1 ? 0.1 : 0.15)) return "offen";
        if (a.Art.Id is "erkaeltung" or "fieber" or "infekt" or "ruecken" or "unfall" or "corona" && n >= 2 && z.Chance(0.08)
            && AngekuendigtesEnde(w, a).DayNumber - a.Bis.DayNumber <= 7) return "frueh";
        return "fest";
    }

    /// <summary>Früher zurück: angekündigt war ein späteres Ende (meist der nächste Unterrichtstag der Lehrkraft nach dem Ausfall, selten einer mehr).</summary>
    private static DateOnly AngekuendigtesEnde(Weltstand w, Ausfall a)
    {
        var ende = w.NaechsterEinsatz(a.Lehrer, a.Bis);
        return Zufall.Fuer(w.Seed, "kmk", a.Lehrer, a.Von, "ende").Chance(0.3) ? w.NaechsterEinsatz(a.Lehrer, ende) : ende;
    }

    /// <summary>Ende des Abendfensters (Meldungen nur am Vorabend).</summary>
    private const int Abendende = 22 * 60 + 30;

    /// <summary>
    /// Nur am Vorabend (<see cref="Weltstand.NurAbends"/>): Zeitpunkt in das Fenster schieben, in dem die Vertretungsplanung Meldungen bearbeiten kann,
    /// an Schultagen 16:00 bis 22:30 Uhr, an freien Tagen 9:00 bis 22:30 Uhr. Nur nach vorn (nie früher als <paramref name="t"/>): vor dem
    /// Fenster in das Fenster desselben Tages, danach in das des nächsten Tages. Sonst unverändert.
    /// </summary>
    private static DateTime Fenster(Weltstand w, DateTime t)
    {
        if (!w.NurAbends) return t;
        for (var i = 0; i < 3; i++)
        {
            var tag = DateOnly.FromDateTime(t);
            var m = (int)t.TimeOfDay.TotalMinutes;
            var ab = w.Schultag(tag) ? 16 * 60 : 9 * 60;
            if (m >= ab && m <= Abendende) return t;
            // vor dem Fenster: gestreut in dessen erste Stunden; danach: am nächsten Tag
            if (m < ab) return Um(tag, ab + m % Math.Min(240, Abendende - ab));
            t = Um(tag.AddDays(1), m % 60);
        }
        return t;
    }

    /// <summary>
    /// Nur am Vorabend: wie <see cref="Fenster"/>, aber höchstens bis zum Abend vor <paramref name="ersterTag"/> (22:30 Uhr); läge der Zeitpunkt
    /// später (am Morgen bzw. im Lauf des Tages selbst), kommt die Meldung am Abend davor zwischen 16:00 und 22:00 Uhr.
    /// </summary>
    private static DateTime Abendzeit(Weltstand w, DateTime t, DateOnly ersterTag)
    {
        if (!w.NurAbends) return t;
        var f = Fenster(w, t);
        var frist = Um(ersterTag.AddDays(-1), Abendende);
        return f <= frist ? f : Um(ersterTag.AddDays(-1), 16 * 60 + (int)t.TimeOfDay.TotalMinutes % 360);
    }

    /// <summary>Nur am Vorabend: Folgezeitpunkt (kurz nach einer Meldung) höchstens bis 22:30 Uhr desselben Tages, nie vor <paramref name="nach"/>.</summary>
    private static DateTime Bis2230(Weltstand w, DateTime t, DateTime nach)
    {
        if (!w.NurAbends) return t;
        var grenze = Um(DateOnly.FromDateTime(nach), Abendende);
        return t <= grenze ? t : grenze < nach ? nach : grenze;
    }

    // ------------------------------------------------------------------------------------------ Texte

    /// <summary>
    /// Erste Meldung: Grund, Dauer bzw. betroffene Stunden, selten ein Hinweis zu Aufgaben, im Stil der Lehrkraft. Mit <paramref name="offen"/> ohne
    /// Ende („ich melde mich, sobald ich mehr weiß“).
    /// </summary>
    private (string, string) Krankmeldung(Stand s, Weltstand w, Ausfall a, DateOnly bis, Zufall z, bool offen = false)
    {
        if (Langzeitart(a.Art) && a.Art.Modus.Length == 0) return LangzeitKrankmeldung(s, w, a, bis, z, offen);
        var st = StilDer(w.Seed, a.Lehrer);
        var art = a.Art;
        var satz = z.Wahl(art.Saetze);
        var kurz = z.Wahl(art.Kurz);
        var mehrtaegig = bis > a.Von;
        var absaetze = new List<string>();
        var stunden = a.StundeBis >= 10 ? $"ab der {a.StundeVon}. Stunde" : a.StundeVon == a.StundeBis ? $"in der {a.StundeVon}. Stunde" : $"von der {a.StundeVon}. bis zur {a.StundeBis}. Stunde";
        var zurueck = Zurueck(w, a.Lehrer, bis);
        // Beginn aus Sicht des Sendezeitpunkts; ganztägige Ausfälle über mehrere Tage als Zeitraum („ab morgen“, „morgen und übermorgen“),
        // eintägige vor einem Wochenende bzw. freien Tag mit Wochentag („morgen (Freitag)“), Teilausfälle und geplante Ausfälle wie genannt
        var ganztaegig = art.Modus is not ("termin" or "spaeter" or "frueher") && !(art.Id is "op" or "reha");
        var tag = ganztaegig ? Zeitraumwort(a.Von, bis, zurueck) : Tagwort(a.Von);
        // „für morgen“ bzw. „für Montag, 05.10.“ (nicht „für am Montag“); Zeiträume ohne „für“ („ab morgen“)
        var fuer = tag.StartsWith("ab ", StringComparison.Ordinal) ? tag : tag.StartsWith("am ", StringComparison.Ordinal) ? $"für {tag[3..]}" : $"für {tag}";
        // Grund-spezifische Vorlage: Einleitung (Grund und Beginn), Dauer bzw. Rückkehr, selten ein Hinweis. Jeder Baustein passt zum Grund:
        // krankes Kind ohne eigene Genesung und Krankschreibung, Termin ohne Krankschreibung, Operation bzw. Reha ohne „morgen wieder da“
        var kategorie = art.Id switch
        {
            "kind" or "pflege" => "familie",
            "op" or "reha" => "geplant",
            "corona" => "corona",
            "unfall" or "dienstunfall" => "unfall",
            _ => "krank",
        };
        string einleitung;
        var dauer = "";
        switch (art.Modus)
        {
            case "termin":
                einleitung = st.Ton switch
                {
                    0 => z.Wahl(new[] { $"{kurz} {tag}, ich fehle {stunden}.", $"bin {tag} {stunden} wegen {kurz} nicht da." }),
                    3 => z.Wahl(new[] { $"hiermit teile ich Ihnen mit, dass ich {tag} {stunden} wegen {art.Wegen} nicht im Dienst sein kann.", $"wegen {art.Wegen} bin ich {tag} {stunden} verhindert." }),
                    _ => z.Wahl(new[] { $"{satz}, deshalb fehle ich {tag} {stunden}.", $"{satz} und bin deshalb {tag} {stunden} nicht in der Schule." }),
                };
                break;
            case "spaeter":
            {
                var ab = a.StundeBis + 1;
                einleitung = st.Ton switch
                {
                    0 => z.Wahl(new[] { $"{kurz}, komme {tag} erst zur {ab}. Stunde.", $"bin {tag} erst ab der {ab}. Stunde da ({kurz})." }),
                    3 => $"wegen {art.Wegen} kann ich {tag} erst zur {ab}. Stunde zum Dienst erscheinen.",
                    _ => z.Wahl(new[] { $"{satz}, deshalb komme ich {tag} erst zur {ab}. Stunde.", $"{satz}. Ich bin {tag} frühestens zur {ab}. Stunde in der Schule." }),
                };
                break;
            }
            case "frueher":
                einleitung = st.Ton switch
                {
                    0 => z.Wahl(new[] { tag == "heute" ? $"{kurz}, ich muss gleich los und bin {stunden} nicht mehr da." : $"{kurz}, ich bin {tag} {stunden} nicht mehr da.", $"muss {tag} früher weg ({kurz}), {stunden} bin ich nicht mehr da." }),
                    3 => $"wegen {art.Wegen} muss ich {tag} den Dienst vorzeitig beenden und bin {stunden} nicht mehr anwesend.",
                    _ => z.Wahl(new[] { $"{satz}. Ich muss deshalb {tag} früher gehen und bin {stunden} nicht mehr da.", $"{satz}, deshalb bin ich {tag} {stunden} nicht mehr im Haus." }),
                };
                break;
            default:
                einleitung = (kategorie, st.Ton) switch
                {
                    ("geplant", _) => z.Wahl(new[] { $"wegen {art.Wegen} falle ich {tag} und danach länger aus.", $"{satz}, deshalb bin ich {tag} und die folgenden Wochen nicht im Dienst.",
                                                      $"ich muss mich {tag} wegen {art.Wegen} für längere Zeit abmelden." }),
                    ("familie", 0) => z.Wahl(new[] { $"{kurz}, {tag} nicht da.", $"kann {tag} nicht kommen ({kurz})." }),
                    ("familie", 3) => $"wegen {art.Wegen} bin ich {tag} leider verhindert.",
                    ("familie", 4) when z.Chance(0.5) => $"{Klein(z.Wahl(art.Lang))} {Gross(tag)} kann ich deshalb nicht kommen.",
                    ("familie", _) => z.Wahl(new[] { $"{satz}, deshalb kann ich {tag} nicht kommen.", $"{satz}. {Gross(tag)} kann ich deshalb leider nicht in die Schule kommen." }),
                    ("corona", 0) => z.Wahl(new[] { $"Corona positiv, {tag} nicht da.", $"{kurz}, ich bleibe {tag} zu Hause." }),
                    ("corona", 3) => $"wegen {art.Wegen} bin ich {tag} dienstunfähig.",
                    ("corona", 4) when z.Chance(0.5) => $"{Klein(z.Wahl(art.Lang))} Ich bleibe deshalb {tag} zu Hause.",
                    ("corona", _) => z.Wahl(new[] { $"{satz}, ich bleibe deshalb {tag} zu Hause.", $"{satz}. {Gross(tag)} bin ich nicht da." }),
                    (_, 0) => z.Wahl(new[] { $"{tag} krank.", $"bin {tag} krank.", $"{kurz}, {tag} nicht da." }),
                    (_, 1) => z.Wahl(new[] { $"{satz}, {tag} bin ich nicht da.", $"{satz}. {Gross(tag)} kann ich nicht kommen.", $"ich bin {tag} krank, {satz}." }),
                    (_, 3) => z.Wahl(new[] { $"hiermit melde ich mich {fuer} krank.", $"ich bin {tag} leider krank und kann nicht unterrichten.", $"wegen {art.Wegen} bin ich {tag} dienstunfähig." }),
                    (_, 4) when z.Chance(0.4) => $"{Klein(z.Wahl(art.Lang))} {Gross(tag)} kann ich deshalb nicht unterrichten.",
                    _ => z.Wahl(new[] { $"ich bin {tag} krank.", $"ich melde mich {fuer} krank.", $"{satz}, deshalb bin ich {tag} nicht da." }),
                };
                // Dauer bzw. Rückkehr (mehrtägig mit Ende, eintägig nur gelegentlich ein Satz)
                var kind = art.Id == "kind";
                // wer wieder in die Kita bzw. Schule kann: wie in der Einleitung genannt (Sohn, Tochter), sonst „mein Kind“
                var er = !einleitung.Contains(satz) ? "mein Kind" : satz.Contains("Tochter") ? "meine Tochter" : satz.Contains("Sohn") ? "mein Sohn" : satz.Contains("Kleiner") ? "unser Kleiner" : "mein Kind";
                dauer = (kategorie, mehrtaegig) switch
                {
                    ("geplant", _) => z.Wahl(new[] { $"Die Krankschreibung gilt zunächst {BisText(z, bis)}.", $"Ich rechne mit einem Ausfall {BisText(z, bis)}." }),
                    ("familie", true) => kind ? z.Wahl(new[] { $"Voraussichtlich bin ich {BisText(z, bis)} zu Hause.", $"Die Betreuung lässt sich {BisText(z, bis)} nicht anders regeln." })
                                              : $"Ich kümmere mich voraussichtlich {BisText(z, bis)} um die Versorgung.",
                    ("familie", false) => kind && z.Chance(0.6) ? $"Sobald {er} wieder in die Kita bzw. Schule kann, bin ich wieder da." : z.Chance(0.3) ? "Ich melde mich, falls es länger dauert." : "",
                    ("corona", _) => z.Wahl(new[] { $"Ich bin {BisText(z, bis)} krankgeschrieben.", $"Ich bleibe {BisText(z, bis)} zu Hause und teste mich weiter." }),
                    (_, true) => st.Ton == 0 ? z.Wahl(new[] { $"Bis {Datum(bis)} krankgeschrieben.", $"Voraussichtlich {BisText(z, bis)}." })
                        : z.Wahl(new[] { $"Ich bin {BisText(z, bis)} krankgeschrieben.", $"Krankgeschrieben bin ich {BisText(z, bis)}.", $"Ab {Datum(zurueck)} bin ich voraussichtlich wieder da." }),
                    (_, false) => st.Ton == 0 || z.Chance(0.55) ? ""
                        : z.Wahl(new[] { "Ich gehe davon aus, dass es bei einem Tag bleibt.", $"{Gross(Tagwort(zurueck))} bin ich voraussichtlich wieder da.", "Ich melde mich, falls es länger dauert." }),
                };
                // ohne genanntes Ende: noch offen, die Lehrkraft meldet sich (nach dem Arztbesuch bzw. wenn klar ist, wie es weitergeht)
                if (offen)
                    dauer = st.Ton == 0 ? z.Wahl(new[] { "Melde mich, wenn ich mehr weiß.", "Wie lange, weiß ich noch nicht." })
                        : kind ? z.Wahl(new[] { "Wie lange die Betreuung nötig ist, weiß ich noch nicht, ich melde mich.", "Ich melde mich, sobald ich mehr weiß." })
                        : z.Wahl(new[] { "Wie lange es dauert, kann ich noch nicht sagen, ich melde mich.", "Ich gehe zum Arzt und melde mich dann noch einmal.",
                                         "Ich melde mich, sobald ich mehr weiß.", "Ich gebe Bescheid, wie es weitergeht." });
                break;
        }
        // Bezug auf die vorherige Abwesenheit (Rückfall, Kontrolltermin, selten ein anderer Grund kurz danach)
        var bezug = a.Bezug switch
        {
            "rueckfall" => z.Wahl(new[] { "leider bin ich wieder krank geworden, ich war wohl noch nicht ganz auskuriert.", "kaum wieder da, hat es mich erneut erwischt, offenbar war ich noch nicht ganz gesund.",
                "es tut mir leid, aber es geht schon wieder los, der Infekt ist zurück.", "der Arzt meint, ich habe mich zu früh wieder belastet." }),
            "folgetermin" => z.Wahl(new[] { "nach meinem längeren Ausfall steht noch ein Kontrolltermin an.", "zur Nachsorge muss ich noch einmal zu einer Untersuchung.", "nach meiner Rückkehr ist noch ein Folgetermin nötig." }),
            "heimgegangen" => z.Wahl(new[] { "nachdem ich zuletzt schon früher nach Hause gehen musste, geht es mir leider nicht besser.",
                "leider hat sich mein Zustand seit dem Heimgehen nicht gebessert.", "wie schon befürchtet, bin ich nach dem vorzeitigen Heimgehen richtig krank geworden." }),
            "erneut" => z.Wahl(new[] { "kaum wieder da, hat es mich jetzt anders erwischt, es tut mir wirklich leid.", "ausgerechnet so kurz nach meiner letzten Abwesenheit muss ich mich schon wieder abmelden, diesmal aus einem anderen Grund.",
                "ich war gerade erst wieder da und jetzt kommt das Nächste dazu." }),
            _ => "",
        };
        // „krankgeschrieben“ nicht zweimal (die Einleitung nennt es schon)
        if (einleitung.Contains("krankgeschrieben", StringComparison.Ordinal) && dauer.Contains("krankgeschrieben", StringComparison.Ordinal))
            dauer = $"Ab {Datum(zurueck)} bin ich voraussichtlich wieder da.";
        var erst = dauer.Length > 0 ? $"{einleitung} {dauer}" : einleitung;
        absaetze.Add(bezug.Length > 0 ? $"{bezug} {Gross(erst)}" : erst);
        // Aufgaben bzw. Hinweis: meist ohne Klassen (die Vertretungsplanung sieht die Stunden im Plan), selten mit einem Zweck für eine Klasse
        var betroffen = BetroffeneStunden(s, a, bis, w);
        var hinweis = KrankmeldungHinweis(s, a, betroffen, st, z);
        if (hinweis.Length > 0) absaetze.Add(hinweis);
        // weitere Hinweise je nach Stil und Grund (selten, damit die meisten Meldungen kurz bleiben)
        var hinweise = new List<string>();
        if (art.Id == "dienstunfall" && z.Chance(0.6)) hinweise.Add(z.Wahl(new[] { "Den Unfall habe ich dem Sekretariat gemeldet, die Unfallanzeige folgt.", "Die Unfallmeldung für die Unfallkasse reiche ich nach." }));
        if (kategorie == "geplant" && z.Chance(0.6)) hinweise.Add(z.Wahl(new[] { "Für die Übergabe meiner Kurse habe ich eine Übersicht in Teams abgelegt.", "Notenlisten und Unterlagen liegen in meinem Fach, die Fachschaft weiß Bescheid." }));
        // Bescheinigung höchstens als Nebensatz in der ersten Meldung (förmlicher Stil, mehrtägig), nie als eigene Nachricht
        if (art.Selbst && !art.Teil && kategorie is "krank" or "unfall" && st.Ton == 3 && mehrtaegig && z.Chance(0.25)) hinweise.Add("Die Bescheinigung geht an das Sekretariat.");
        if (_uhr.Jetzt.Hour is >= 6 and < 9 && !art.Teil && z.Chance(0.15)) hinweise.Add("Im Sekretariat habe ich schon angerufen.");
        if (!art.Teil && (_uhr.Jetzt.Hour < 7 || _uhr.Jetzt.Hour >= 22) && st.Ton is 2 or 3 or 4 && z.Chance(0.3)) hinweise.Add("Entschuldigung für die kurzfristige Meldung.");
        if (hinweise.Count > 0) absaetze.Add(string.Join(" ", hinweise));

        var name = Name(s, a.Lehrer, Zufall.Fuer(w.Seed, "n", a.Lehrer));
        var morgen = tag.StartsWith("morgen", StringComparison.Ordinal);
        // typisch kurz: meist „Krankmeldung“, sonst je nach Stil mit Name, Tag bzw. Datum
        var betreff = art.Modus switch
        {
            "termin" => z.Wahl(new[] { $"{Gross(kurz)} {Datum(a.Von)}", $"Abwesenheit {Datum(a.Von)}, {stunden}", $"Abwesenheit wegen {kurz}", $"Fehle {Kurztag(a.Von)} {Stunden(a.StundeVon, Math.Min(a.StundeBis, 10))} Std." }),
            "spaeter" => z.Wahl(new[] { $"Komme {tag} später", $"Später da ({kurz})", $"{Gross(tag)} erst ab der {a.StundeBis + 1}. Stunde" }),
            "frueher" => z.Wahl(new[] { $"Muss {tag} früher gehen", $"Ab der {a.StundeVon}. Stunde nicht mehr da", $"Kurzfristig: {kurz}" }),
            _ when z.Chance(0.4) => "Krankmeldung",
            _ => st.Ton switch
            {
                0 => z.Wahl(new[] { "Krank", "krank", morgen ? "morgen krank" : mehrtaegig ? $"Fehle ab {Kurztag(a.Von)}" : $"Fehle {Kurztag(a.Von)}", $"{Gross(kurz)}" }),
                1 => z.Wahl(new[] { "Bin leider krank", $"Krankmeldung {name}", "Mich hat es erwischt", morgen ? "Morgen krank" : "Krank" }),
                3 => z.Wahl(new[] { mehrtaegig ? $"Krankmeldung ab {Datum(a.Von)}" : $"Krankmeldung für {Datum(a.Von)}", mehrtaegig ? $"Abwesenheit ab {Datum(a.Von)}" : $"Abwesenheit {Datum(a.Von)}",
                    $"Krankmeldung {name}" }),
                4 => z.Wahl(new[] { mehrtaegig ? $"Krankmeldung bis voraussichtlich {Datum(bis)}" : $"Krankmeldung für {Datum(a.Von)}", $"Krankmeldung {name}", mehrtaegig ? $"Ausfall ab {Datum(a.Von)}" : $"Ausfall {Datum(a.Von)}" }),
                _ => z.Wahl(new[] { mehrtaegig ? $"Krankmeldung ab {Datum(a.Von)}" : $"Krankmeldung {Datum(a.Von)}", morgen && !mehrtaegig ? "Ausfall morgen" : mehrtaegig ? $"Ausfall ab {Datum(a.Von)}" : $"Ausfall {Datum(a.Von)}",
                    $"Krankmeldung {name}" }),
            },
        };
        if (!art.Selbst && art.Modus.Length == 0 && Regex.IsMatch(betreff, "^(Krank$|krank$|[Mm]orgen krank|Krankmeldung$|Bin leider krank|Mich hat es erwischt|Dienstunfähigkeit)"))
            betreff = mehrtaegig ? z.Wahl(new[] { $"Ausfall ab {Datum(a.Von)}", $"Abwesenheit ab {Datum(a.Von)}", $"{Gross(kurz)}, fehle ab {Kurztag(a.Von)}" })
                : z.Wahl(new[] { $"Ausfall {Datum(a.Von)}", $"Abwesenheit {Datum(a.Von)}", $"{Gross(kurz)}, fehle {Kurztag(a.Von)}" });
        if (a.Bezug == "rueckfall") betreff = z.Wahl(new[] { "Leider erneut krank", "Rückfall, Krankmeldung", mehrtaegig ? $"Erneut krank ab {Datum(a.Von)}" : $"Erneut krank am {Datum(a.Von)}" });
        if (a.Bezug == "erneut") betreff = z.Wahl(new[] { "Schon wieder eine Krankmeldung", $"Erneuter Ausfall {Datum(a.Von)}" });
        if (art.Id is "kind") betreff = z.Chance(0.5) ? betreff : z.Wahl(new[] { "Kind krank", $"Betreuung krankes Kind {Datum(a.Von)}", "Kinderkrankentag" });
        if (art.Id is "corona" && z.Chance(0.5)) betreff = z.Wahl(new[] { "Corona positiv", "Coronatest positiv, Krankmeldung" });
        if (art.Id is "dienstunfall" && z.Chance(0.5)) betreff = "Dienstunfall, Krankmeldung";
        if (art.Id is "op" or "reha") betreff = art.Id == "op" ? $"Krankmeldung wegen OP ab {Datum(a.Von)}" : $"Reha ab {Datum(a.Von)}";
        return (betreff, Brief(s, a.Lehrer, st, z, absaetze));
    }

    /// <summary>
    /// Erste Meldung eines längeren Ausfalls (<see cref="Langzeitart"/>): Grund, Beginn und Ende der ersten Bescheinigung bzw. mit
    /// <paramref name="offen"/> „voraussichtlich mehrere Wochen“, gelegentlich ein Hinweis zur Übergabe. Bei einer längeren Erkrankung ohne
    /// Einzelheiten zur Diagnose.
    /// </summary>
    private (string, string) LangzeitKrankmeldung(Stand s, Weltstand w, Ausfall a, DateOnly bis, Zufall z, bool offen)
    {
        var st = StilDer(w.Seed, a.Lehrer);
        var art = a.Art;
        var satz = z.Wahl(art.Saetze);
        var kurz = z.Wahl(art.Kurz);
        var tag = Tagwort(a.Von);
        var ab = tag.StartsWith("am ", StringComparison.Ordinal) ? $"ab {tag[3..]}" : $"ab {tag}";
        var reha = art.Id == "reha";
        // die Dauer steht im zweiten Satz (offen: „voraussichtlich mehrere Wochen“), die Einleitung nennt sie dann nicht noch einmal
        var laenger = offen || art.Id == "langzeit" ? "" : " für längere Zeit";
        var einleitung = st.Ton switch
        {
            0 => art.Id == "langzeit" ? $"bin {ab} länger krankgeschrieben." : $"{Gross(kurz)}, ich falle {ab} länger aus.",
            3 => $"hiermit teile ich Ihnen mit, dass ich {ab} wegen {art.Wegen}{laenger} {(reha ? "nicht im Dienst" : "dienstunfähig")} bin.",
            // der Satz nennt schon eine längere Zeit (längere Erkrankung, Operation mit Genesung)
            _ when art.Id == "langzeit" || satz.Contains("Zeit", StringComparison.Ordinal) => $"{satz} und fehle {ab}.",
            _ => z.Wahl(new[] { $"{satz}, deshalb falle ich {ab}{laenger} aus.", $"{satz}. {Gross(ab)} bin ich deshalb{(offen ? "" : " für einige Wochen")} nicht im Dienst." }),
        };
        var dauer = offen
            ? st.Ton == 0 ? "Voraussichtlich mehrere Wochen, ich melde mich."
                : reha ? "Wie lange die Maßnahme genau dauert, steht noch nicht fest, voraussichtlich mehrere Wochen."
                : z.Wahl(new[] { "Wie lange es genau dauert, kann ich noch nicht sagen, voraussichtlich mehrere Wochen.", "Ich rechne mit voraussichtlich mehreren Wochen und melde mich, sobald ich mehr weiß.",
                                 "Es wird voraussichtlich mehrere Wochen dauern, ich gebe Bescheid, sobald ein Ende absehbar ist." })
            : st.Ton == 0 ? $"Vorerst {BisText(z, bis)}."
            : reha ? $"Die Maßnahme dauert voraussichtlich {BisText(z, bis)}."
            : z.Wahl(new[] { $"Die Krankschreibung gilt zunächst {BisText(z, bis)}.", $"Ich bin vorerst {BisText(z, bis)} krankgeschrieben.", $"Ich rechne mit einem Ausfall {BisText(z, bis)}." });
        // „krankgeschrieben“ nicht zweimal
        if (einleitung.Contains("krankgeschrieben", StringComparison.Ordinal) && dauer.Contains("krankgeschrieben", StringComparison.Ordinal))
            dauer = $"Ich rechne mit einem Ausfall {BisText(z, bis)}.";
        var absaetze = new List<string> { $"{einleitung} {dauer}" };
        // ausführlicher Stil: ein Satz mehr (bei einer längeren Erkrankung ohne Einzelheiten)
        if (st.Ton is 2 or 4 && z.Chance(0.5)) absaetze[0] += " " + z.Wahl(art.Lang);
        if (st.Ton != 0 && z.Chance(0.5))
            absaetze.Add(z.Wahl(new[] { "Für die Übergabe meiner Kurse habe ich eine Übersicht in Teams abgelegt.", "Notenlisten und Unterlagen liegen in meinem Fach, die Fachschaft weiß Bescheid." }));
        var name = Name(s, a.Lehrer, Zufall.Fuer(w.Seed, "n", a.Lehrer));
        var betreff = art.Id switch
        {
            "op" => $"Krankmeldung wegen OP ab {Datum(a.Von)}",
            "reha" => $"Reha ab {Datum(a.Von)}",
            _ => z.Wahl(new[] { "Krankmeldung", $"Längerer Ausfall ab {Datum(a.Von)}", $"Krankmeldung ab {Datum(a.Von)}", $"Krankmeldung {name}" }),
        };
        return (betreff, Brief(s, a.Lehrer, st, z, absaetze));
    }

    /// <summary>
    /// Hinweis in der Krankmeldung: meist keiner oder einer ohne Klassen („Aufgaben liegen in Teams.“). Klassen nur selten und mit Zweck: Aufgaben für
    /// eine bestimmte Klasse, eine Prüfung, die jemand beaufsichtigen muss, bzw. eine Berufsschulklasse, die früher in den Betrieb kann.
    /// </summary>
    private string KrankmeldungHinweis(Stand s, Ausfall a, List<BetroffeneStunde> betroffen, Schreibstil st, Zufall z)
    {
        if (betroffen.Count == 0) return "";
        // Prüfung in den betroffenen Stunden: Bitte um Aufsicht (der Zweck rechtfertigt die Klasse)
        foreach (var b in betroffen.Take(12))
        {
            List<Karte> karten;
            try { karten = _plan.Karten(s, b.Tag, Elementtyp.Lehrer, a.Lehrer); }
            catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException) { continue; }
            if (karten.Any(k => k.Status == "klausur" && k.Von <= b.Bis && k.Bis >= b.Von) && z.Chance(0.8))
                return $"Die Klausur der {b.Klassen.Split('/')[0]} {Tagwort(b.Tag)} müsste bitte jemand beaufsichtigen, die Aufgaben liegen in meinem Fach.";
        }
        var w = z.Wert();
        var klassen = betroffen.SelectMany(x => x.Klassen.Split('/')).Where(k => k.Length > 0).Distinct().ToList();
        var k1 = z.Wahl(klassen);
        var bk = klassen.Any(k => Bildungsgang(s, k) is not ("sek1u" or "sek1o" or "sek2"));
        var bsKlasse = klassen.FirstOrDefault(k => Bildungsgang(s, k) == "bs");
        // selten mit Klasse (zusammen höchstens etwa jede zehnte Meldung)
        if (w < 0.05) return z.Wahl(new[] { $"Für die {k1} liegen Aufgaben in Teams.", $"Für die {k1} habe ich Aufgaben in Teams eingestellt." });
        if (w < 0.08 && bsKlasse is not null) return $"Entfallen bei der {bsKlasse} die letzten Stunden, kann sie gern früher in den Betrieb.";
        // sonst ohne Klassen; knappe Meldungen meist ganz ohne
        if (w < (st.Ton == 0 ? 0.85 : 0.62)) return "";
        bool Beruflich(BetroffeneStunde x) => BeruflicheGruppen.Contains(Zuordnung(x.Fach, s.Faecher.TryGetValue(x.Fach, out var f) ? f.Name : null)?.Id ?? "");
        bool Buch(BetroffeneStunde x) => Zuordnung(x.Fach, s.Faecher.TryGetValue(x.Fach, out var f) ? f.Name : null)?.Id is "deutsch" or "englisch" or "mathe" or "franzoesisch"
            or "latein" or "spanisch" or "biologie" or "chemie" or "physik" or "erdkunde" or "geschichte" or "politik" or "wirtschaft" && !Beruflich(x);
        var w2 = z.Wert();
        if (bk)
        {
            if (w2 < 0.25) return z.Wahl(new[] { "Material liegt in den Moodle-Kursen.", "Die Aufgaben liegen in LOGINEO.", "Arbeitsaufträge liegen im jeweiligen Moodle-Kurs." });
            if (w2 < 0.5 && betroffen.Any(Beruflich))
                return z.Wahl(new[] { "Die Klassen arbeiten selbstständig an der Lernsituation weiter, Material liegt in Teams.", "Die Projektgruppen kennen ihre Aufgaben und arbeiten weiter." });
            return z.Wahl(new[] { "Aufgaben liegen in Teams.", "Die Arbeitsaufträge habe ich in Teams hochgeladen.", "Material für die Klassen liegt in Teams." });
        }
        if (w2 < 0.25 && betroffen.Any(Buch))
            return z.Zahlen(z.Wahl(new[] { "Kopien liegen in meinem Fach im Lehrerzimmer.", "Die Klassen können am Arbeitsblatt aus der letzten Stunde weiterarbeiten.", "Im Buch geht es mit den Übungen auf S. {s} weiter." }));
        return z.Wahl(new[] { "Aufgaben liegen in Teams.", "Die Arbeitsaufträge habe ich in Teams hochgeladen.", "Material für die Klassen liegt in Teams." });
    }

    /// <summary>
    /// Enddatum im Text: immer der letzte Ausfalltag (wie bei der Arbeitsunfähigkeitsbescheinigung). Meist eindeutig „bis einschließlich …“,
    /// gelegentlich knapp „bis …“ (gleiche Bedeutung).
    /// </summary>
    /// <summary>Erster Buchstabe klein (Satzanfang nach der Anrede mit Komma; die ausführlichen Sätze beginnen nie mit einem Substantiv).</summary>
    private static string Klein(string t) => t.Length > 0 ? char.ToLowerInvariant(t[0]) + t[1..] : t;

    /// <summary>
    /// Beginn und Dauer aus Sicht des Sendezeitpunkts: ein Tag „morgen“, „heute“ bzw. „am Montag, 05.10.“ (liegt danach ein Wochenende bzw. ein
    /// freier Tag, mit Wochentag: „morgen (Freitag)“); zwei aufeinanderfolgende Tage „morgen und übermorgen“ bzw. „heute und morgen“; sonst „ab …“.
    /// </summary>
    private string Zeitraumwort(DateOnly von, DateOnly bis, DateOnly zurueck)
    {
        var heute = _uhr.Heute;
        var wort = Tagwort(von);
        if (bis <= von)
            return zurueck.DayNumber - von.DayNumber > 1 && wort == "morgen" ? $"{wort} ({Wochentage[((int)von.DayOfWeek + 6) % 7]})" : wort;
        if (bis == von.AddDays(1) && von == heute.AddDays(1)) return "morgen und übermorgen";
        if (bis == von.AddDays(1) && von == heute) return "heute und morgen";
        return wort.StartsWith("am ", StringComparison.Ordinal) ? $"ab {wort[3..]}" : $"ab {wort}";
    }

    private static string BisText(Zufall z, DateOnly bis) => z.Chance(0.8) ? $"bis einschließlich {Datum(bis)}" : $"bis {Datum(bis)}";

    /// <summary>Erster Tag mit Unterricht nach dem Ausfall (endet er freitags bzw. vor Ferien bzw. hat die Lehrkraft frei, der nächste danach).</summary>
    private static DateOnly Zurueck(Weltstand w, string lehrer, DateOnly bis) => w.NaechsterEinsatz(lehrer, bis);

    private (string, string) Verlaengerung(Stand s, Weltstand w, Ausfall a, DateOnly bis, Zufall z)
    {
        var st = StilDer(w.Seed, a.Lehrer);
        // krankes Kind bzw. Pflegefall: keine Krankschreibung der Lehrkraft
        if (!a.Art.Selbst)
            return (z.Wahl(new[] { "Verlängerung", $"Weiter verhindert {BisText(z, bis)}", "Noch nicht wieder da" }), Brief(s, a.Lehrer, st, z, new[]
            {
                a.Art.Id == "kind"
                    ? z.Wahl(new[] { $"mein Kind ist noch nicht wieder gesund, ich bin voraussichtlich {BisText(z, bis)} weiter zu Hause.", $"die Betreuung ist leider weiter nötig, voraussichtlich {BisText(z, bis)}." })
                    : $"die Versorgung zu Hause ist noch nicht geregelt, ich bin voraussichtlich {BisText(z, bis)} weiter verhindert.",
            }));
        var text = st.Ton switch
        {
            0 => z.Wahl(new[] { $"bin weiter krank, Folgebescheinigung {BisText(z, bis)}.", $"Verlängerung {BisText(z, bis)}." }),
            3 => z.Wahl(new[] { $"meine Arbeitsunfähigkeit wurde bis einschließlich {Datum(bis)} verlängert. Die Folgebescheinigung reiche ich nach.",
                                $"hiermit teile ich Ihnen mit, dass ich weiterhin dienstunfähig bin, voraussichtlich {BisText(z, bis)}." }),
            _ => $"{z.Wahl(new[] { "ich bin leider weiterhin krankgeschrieben.", "leider geht es mir noch nicht besser.", "meine Krankschreibung wurde verlängert.", "die Ärztin hat mich noch nicht gesundgeschrieben.", "es dauert leider doch länger als gedacht." })} " +
                 z.Wahl(new[] { $"Die Folgebescheinigung gilt {BisText(z, bis)}.", $"Ich falle voraussichtlich {BisText(z, bis)} aus.", $"Die neue Bescheinigung reicht {BisText(z, bis)}.", $"Jetzt erst einmal {BisText(z, bis)}.",
                                $"Die Folgebescheinigung geht bis einschließlich {Datum(bis)}, ab {Datum(Zurueck(w, a.Lehrer, bis))} bin ich voraussichtlich wieder da." }),
        };
        var zusatz = a.Art.Id is "fraktur" or "bandscheibe" && z.Chance(0.4) ? z.Wahl(new[] { "Die Heilung braucht leider noch etwas Zeit.", "Es geht langsam aufwärts, ich brauche aber noch etwas Geduld." })
            : a.Art.Id == "langzeit" ? ""
            : a.Art.Id is "op" or "reha" && z.Chance(0.4) ? (a.Art.Id == "reha" ? z.Wahl(new[] { "Die Genesung verläuft gut, braucht aber noch etwas Zeit.", "Die Klinik hat die Maßnahme um eine Woche verlängert." })
                : z.Wahl(new[] { "Die Genesung verläuft gut, braucht aber noch etwas Zeit.", "Die Wundheilung dauert länger als gedacht." }))
            : st.Ton is 1 or 4 && z.Chance(0.2) ? z.Wahl(new[] { "Danke, dass ihr meine Klassen so gut versorgt!", "Die Aufgaben in Teams habe ich für die nächste Woche ergänzt.", "Ich halte euch auf dem Laufenden." }) : "";
        return (z.Wahl(new[] { "Verlängerung der Krankmeldung", "Verlängerung Krankmeldung", $"Folgebescheinigung {BisText(z, bis)}", "Folgemeldung", "Verlängerung" }),
            Brief(s, a.Lehrer, st, z, new[] { text, zusatz }));
    }

    /// <summary>
    /// Ende nach einer Meldung ohne Ende (siehe <see cref="Ankuendigung"/>): am ersten Tag, meist nach dem Arztbesuch, kurz das Ende bzw. die
    /// Rückkehr. Kein „weiterhin krank“, denn ein Ende war noch gar nicht genannt.
    /// </summary>
    private (string, string) EndeNachgereicht(Stand s, Weltstand w, Ausfall a, DateOnly bis, Zufall z)
    {
        var st = StilDer(w.Seed, a.Lehrer);
        var zurueck = Zurueck(w, a.Lehrer, bis);
        var text = !a.Art.Selbst
            ? z.Wahl(new[] { $"mein Kind ist noch nicht wieder gesund, ich bleibe voraussichtlich {BisText(z, bis)} zu Hause.", $"die Betreuung ist leider noch {BisText(z, bis)} nötig, ab {Datum(zurueck)} bin ich wieder da." })
            : st.Ton switch
            {
                0 => z.Wahl(new[] { $"war beim Arzt, bin {BisText(z, bis)} krankgeschrieben.", $"Nachtrag: {Gross(BisText(z, bis))} krankgeschrieben." }),
                3 => $"ich bin {BisText(z, bis)} krankgeschrieben und ab {Datum(zurueck)} voraussichtlich wieder im Dienst.",
                _ => z.Wahl(new[] { $"ich war heute beim Arzt und bin {BisText(z, bis)} krankgeschrieben.", $"kurzer Nachtrag: Ich bin {BisText(z, bis)} krankgeschrieben.",
                                    $"es bleibt leider nicht bei einem Tag, die Ärztin hat mich {BisText(z, bis)} krankgeschrieben.", $"ich bin {BisText(z, bis)} krankgeschrieben, ab {Datum(zurueck)} bin ich voraussichtlich wieder da." }),
            };
        return (z.Wahl(new[] { "Nachtrag Krankmeldung", $"Krank bis {Datum(bis)}", "Krankmeldung", $"Ab {Datum(zurueck)} wieder da" }), Brief(s, a.Lehrer, st, z, new[] { text }));
    }

    /// <summary>
    /// Rückmeldung zur Rückkehr, nur wenn die Planung sie braucht: früher als angekündigt (<paramref name="frueh"/>) bzw. nach einer Meldung ohne Ende.
    /// Kurz, selten mit Dank.
    /// </summary>
    private (string, string) Gesundmeldung(Stand s, Weltstand w, Ausfall a, Zufall z, bool frueh)
    {
        var st = StilDer(w.Seed, a.Lehrer);
        // nächster Tag mit Unterricht der Lehrkraft (Teilzeitkräfte: nicht der freie Tag)
        var naechster = w.NaechsterEinsatz(a.Lehrer, a.Bis);
        var morgen = naechster == _uhr.Heute.AddDays(1);
        var wann = morgen ? "morgen" : $"am {Datum(naechster)}";
        var betreff = z.Wahl(new[] { morgen ? "Ab morgen wieder da" : $"Ab {Datum(naechster)} wieder da", "Wieder da", morgen ? "Morgen wieder da" : "Bin wieder da", "Gesundmeldung" });
        // krankes Kind bzw. Pflegefall: nicht „ich bin wieder gesund“
        if (!a.Art.Selbst)
            return (betreff, Brief(s, a.Lehrer, st, z, new[]
            {
                a.Art.Id == "kind" ? z.Wahl(new[] { $"mein Kind ist wieder gesund, ich bin {wann} wieder da.", $"die Betreuung ist geregelt, {wann} bin ich wieder in der Schule." })
                    : $"die Versorgung ist jetzt geregelt, ich bin {wann} wieder da.",
            }));
        var text = Langzeitart(a.Art) && !frueh
            ? st.Ton switch
            {
                0 => z.Wahl(new[] { $"bin {wann} wieder da.", $"{wann} wieder im Dienst." }),
                3 => $"nach meiner längeren Abwesenheit bin ich {wann} wieder im Dienst.",
                _ => z.Wahl(new[] { $"nach meiner längeren Abwesenheit bin ich {wann} wieder da.", $"ich bin {wann} wieder in der Schule und freue mich auf meine Klassen.",
                                    $"kurze Rückmeldung: {Gross(wann)} bin ich wieder im Dienst." }),
            }
            : frueh
            ? st.Ton switch
            {
                0 => z.Wahl(new[] { $"bin doch schon {wann} wieder da.", $"geht schneller als gedacht, {wann} wieder da." }),
                3 => $"ich bin früher als erwartet wieder dienstfähig und {wann} wieder im Dienst.",
                _ => z.Wahl(new[] { $"mir geht es schon besser, ich bin {wann} wieder da.", $"kurze Info: Ich bin schon {wann} wieder in der Schule.", $"es ging schneller als gedacht, {wann} bin ich wieder da." }),
            }
            : st.Ton switch
            {
                0 => z.Wahl(new[] { $"bin {wann} wieder da.", $"{wann} wieder im Dienst." }),
                3 => $"ich bin {wann} wieder im Dienst.",
                _ => z.Wahl(new[] { $"ich bin {wann} wieder da.", $"mir geht es besser, {wann} bin ich wieder in der Schule.", $"kurze Rückmeldung: {Gross(wann)} bin ich wieder da." }),
            };
        if (st.Ton != 0 && z.Chance(0.25)) text += " " + z.Wahl(new[] { "Danke fürs Vertreten!", "Danke an alle, die eingesprungen sind." });
        if (frueh && z.Chance(0.4)) betreff = morgen ? "Doch schon morgen wieder da" : "Früher wieder da";
        return (betreff, Brief(s, a.Lehrer, st, z, new[] { text }));
    }
}
