using System.Globalization;
using UntPlan.Web.Contracts;

namespace UntPlanWeb.Dienste;

/// <summary>Ein angezeigter Wert (Klasse, Lehrkraft, Raum); Alt = ursprünglicher Wert (durchgestrichen), Neu = geändert.</summary>
public sealed record Wert(string K, string? Alt = null, bool Neu = false)
{
    /// <summary>Hinzugefügtes Element (z. B. zusätzlicher Raum): neu, ohne ersetzten Wert – Anzeige „+B070“.</summary>
    public bool Plus => Neu && K.Length > 0 && string.IsNullOrEmpty(Alt);
}

/// <summary>Eine Seite einer Verlegung (Ursprung bzw. Ziel): Datum, Beginn/Ende des Blocks und dessen Stunden.</summary>
public sealed record Verlegungszeit(string Datum, string Beginn, string Ende, int Stunde, int BisStunde);

/// <summary>
/// Stundenkarte im Plan.
/// Status:
/// <list type="bullet">
/// <item>regulaer</item>
/// <item>geaendert (Vertretung, Raum- oder Fachänderung, zusätzliche Stunde)</item>
/// <item>offen (Vertretung noch ohne Lehrkraft)</item>
/// <item>entfall</item>
/// <item>abwesend (eigene Stunde wird von anderen übernommen; Lehrer- bzw. Raumplan)</item>
/// <item>klausur</item>
/// <item>bereitschaft</item>
/// <item>buchung (Raumbuchung)</item>
/// <item>vorgemerkt (in UntPlanWeb beantragt, von UntPlan noch nicht übernommen)</item>
/// </list>
/// </summary>
public sealed record Karte(
    string Datum, int Von, int Bis, string Beginn, string Ende, string Status,
    string Fach, string? FachAlt, string FachName, string Farbe,
    List<Wert> Klassen, List<Wert> Lehrer, List<Wert> Raeume,
    string Art, string Text, int? Vertretung, int? Unterricht, string Gruppe)
{
    /// <summary>Notizen für Schüler*innen aus dem Klassenbuch (Info-Symbol unten rechts auf der Karte).</summary>
    public string NotizSchueler { get; init; } = "";
    /// <summary>Notizen für Lehrkräfte (nur Kollegium).</summary>
    public string NotizLehrer { get; init; } = "";
    /// <summary>Zu dieser Stunde ist eine Hausaufgabe fällig (Hausaufgaben-Symbol auf der Karte).</summary>
    public bool HausaufgabeFaellig { get; init; }
    /// <summary>Die Stunde findet online statt (Klassenbuch, Schalter „Findet online statt“).</summary>
    public bool Online { get; init; }
    /// <summary>Link zum Online-Unterricht (Videokonferenz, http/https), nur bei <see cref="Online"/>; sonst leer.</summary>
    public string OnlineLink { get; init; } = "";
    /// <summary>
    /// Vertretung ohne Lehrkraft („+++“): in den Stundendetails steht „Vertr. o. Lehrkr.“ als Information zur Stunde – nie als
    /// Vertretungstext und ohne Info-Symbol auf der Karte.
    /// </summary>
    public bool OhneLehrkraft { get; init; }
    /// <summary>Zusätzlicher Unterricht (Stunde nicht im Regelplan) – Badge „Zusätzl. Unterrichtsstunde“, nie ein Vertretungstext.</summary>
    public bool Zusaetzlich { get; init; }
    /// <summary>In UntPlanWeb gebucht, aber in UntPlan noch nicht übernommen (nicht bestätigt): gestrichelte graue Karte mit „?“.</summary>
    public bool Unbestaetigt { get; init; }
    /// <summary>
    /// Verlegung: "von" = ursprüngliche Stunde (von hier weg verlegt; Symbol Pfeil nach rechts), "nach" = Zielstunde (hierher verlegt;
    /// Symbol Pfeil nach links), null = keine Verlegung. Nur an Ursprung und Ziel einer echten Verlegung (Vertretung mit „(Le.) nach“ bzw.
    /// „Vertr. von“, ältere Pakete: Vertretungsart „Verlegung“/„verlegt“) – nie bei Prüfungen, regulären Stunden, Bereitschaften, Buchungen,
    /// Veranstaltungen oder Vormerkungen; eine Statt-Vertretung (Vertretung durch eine freigesetzte Lehrkraft) ist keine Verlegung.
    /// </summary>
    public string? Verlegung => !(IstVerlegungsArt(Art) || VerlegungsZeile) || Status is not ("entfall" or "abwesend" or "geaendert" or "offen") ? null
        : VerlegungsSeite ?? (Status == "entfall" || (Status == "abwesend" && !LehrerAbwesend && !KlasseAbwesend) ? "von" : "nach");

    /// <summary>Die Vertretung gehört zu einer Verlegung (Desktop: „verlegt auf“ an der entfallenen Ursprungsstunde, „verlegt von“ am Ziel).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool VerlegungsZeile { get; init; }
    /// <summary>Seite der Verlegung laut Vertretung: "von" („(Le.) nach“ gesetzt – Ursprung), "nach" („Vertr. von“ gesetzt – Ziel), sonst null.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? VerlegungsSeite { get; init; }
    /// <summary>Verlegung: ursprüngliche Stunde (Datum, Zeiten) – bei <see cref="Verlegung"/> gesetzt, sonst null (Gegenseite unbekannt: null).</summary>
    public Verlegungszeit? VerlegungVon { get; init; }
    /// <summary>Verlegung: Zielstunde (Datum, Zeiten) – siehe <see cref="VerlegungVon"/>.</summary>
    public Verlegungszeit? VerlegungNach { get; init; }

    /// <summary>
    /// Zusätzliche Stunde (Marker „+“): echte Zusatzstunden (zusätzlicher Unterricht ohne reguläre Stunde zur selben Zeit, siehe
    /// <see cref="Plandienst.ZusatzPruefen"/>) und jede Stunde mit der Vertretungsart Sondereinsatz (auch anstelle einer regulären Stunde) –
    /// nie bei Verlegungen, Veranstaltungen, Vertretungen im regulären Unterricht, Entfall bzw. abgegebenen Stunden oder Sondereinsatz zu Vormerkung.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IstZusatz => Status == "geaendert" && Verlegung is null && Zusaetzlich;

    /// <summary>Ein Wert der Stunde hat sich geändert (Fach alt → neu, Wert ersetzt, hinzugefügt oder entfernt).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool WertGeaendert => !string.IsNullOrEmpty(FachAlt) ||
        Klassen.Concat(Lehrer).Concat(Raeume).Concat(Mitklassen).Any(w => !string.IsNullOrEmpty(w.Alt) || w.Plus || (w.K.Length == 0 && w.Neu));

    /// <summary>
    /// Wie <see cref="WertGeaendert"/>, bei einer zusätzlichen Unterrichtsstunde (Marker „+“, keine Verlegung) aber ohne die Lehrkräfte: Dort stehen alle beteiligten
    /// Lehrkräfte als „+“-Label (hinzugekommen) – das ist keine Änderung eines Werts.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool ZusatzWertGeaendert => !string.IsNullOrEmpty(FachAlt) ||
        Klassen.Concat(Raeume).Concat(Mitklassen).Concat(Zusaetzlich ? new List<Wert>() : Lehrer)
            .Any(w => !string.IsNullOrEmpty(w.Alt) || w.Plus || (w.K.Length == 0 && w.Neu));

    /// <summary>
    /// Symbole oben rechts, untereinander in dieser Reihenfolge: verlegungVon (rot, Pfeil), verlegungNach (grün, Pfeil), entfall
    /// (rotes Dreieck), pruefung (gelber Kreis), plus (grünes „+“), aenderung (grünes Quadrat, auch bei Veranstaltungen). Prüfung, Zusatzstunde und Zielstunde
    /// einer Verlegung bekommen zusätzlich „aenderung“, wenn sich ein Wert geändert hat (z. B. Prüfung mit Raumänderung).
    /// </summary>
    public List<string> Marker
    {
        get
        {
            var m = new List<string>();
            if (OhneMarker) return m;
            var verlegung = Verlegung;
            var entfallen = Status == "entfall" || (Status == "abwesend" && !LehrerAbwesend && !KlasseAbwesend);
            // Ursprung einer Verlegung: solange er noch offen ist (nicht auf Entfall gesetzt), nur das Änderungssymbol; das
            // Verlegungssymbol erst, wenn die Stunde dort entfällt
            if (verlegung == "von" && !entfallen) { m.Add("aenderung"); return m; }
            if (verlegung == "von") m.Add("verlegungVon");
            else if (verlegung == "nach") m.Add("verlegungNach");
            else if (entfallen) m.Add("entfall");
            if (Status == "klausur") { m.Add("pruefung"); if (WertGeaendert) m.Add("aenderung"); }
            else if (verlegung == "nach") { if (WertGeaendert && Status is "geaendert" or "offen") m.Add("aenderung"); }
            else if (verlegung is null && IstZusatz) { m.Add("plus"); if (ZusatzWertGeaendert) m.Add("aenderung"); }
            else if (verlegung is null && Status == "buchung" && Unbestaetigt) m.Add("unbestaetigt");
            // Veranstaltung wie in der Vorlage: „+“ (zusätzlich) und darunter das grüne Änderungssymbol
            else if (verlegung is null && Status == "veranstaltung") { m.Add("plus"); m.Add("aenderung"); }
            else if (verlegung is null && Status is "geaendert" or "offen" or "buchung") m.Add("aenderung");
            return m;
        }
    }

    /// <summary>
    /// Vertretungsart einer Verlegung (Verlegung, Wegverlegung, „verlegt“). Nicht: „Statt-Vertretung“ (eine freigesetzte Lehrkraft vertritt –
    /// keine verlegte Stunde) und „Raumverlegung“ (Raumänderung).
    /// </summary>
    /// <summary>Vertretungsart Sondereinsatz („Sondereinsatz“, „Sondereins.“) – nicht „Sondereins. zu Vormerkung“.</summary>
    public static bool IstSondereinsatzArt(string? art) => !string.IsNullOrWhiteSpace(art) &&
        art.TrimStart().StartsWith("Sondereins", StringComparison.OrdinalIgnoreCase) && !art.Contains("Vormerk", StringComparison.OrdinalIgnoreCase);
    public static bool IstVerlegungsArt(string? art) => !string.IsNullOrEmpty(art) &&
        art.Contains("verleg", StringComparison.OrdinalIgnoreCase) && !art.Contains("raum", StringComparison.OrdinalIgnoreCase);
    /// <summary>
    /// Abwesende Klassen dieser Stunde (Klassenabwesenheit). Findet die Stunde für die übrigen Klassen statt, steht jede abwesende Klasse
    /// durchgestrichen im grünen Label (wie ein entfernter Wert) und die Karte ist geändert; <see cref="Klassen"/> bleibt vollständig
    /// (Klassenbuch). Sind alle Klassen abwesend, entfällt die Stunde („Klasse abwesend“).
    /// </summary>
    public List<string> AbwesendeKlassen { get; init; } = new();
    /// <summary>Stundenplanformat ohne Hervorhebung: keine Symbole oben rechts.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool OhneMarker { get; init; }
    /// <summary>Hinweis zur abwesenden Klasse für Details bzw. Entfall, z. B. „abwesend“ bzw. „abwesend – Exkursion“ (Grund nur fürs Kollegium).</summary>
    public string AbwesendText { get; init; } = "";
    /// <summary>
    /// Im Plan der abwesenden Klasse selbst: die Stunde läuft mit den übrigen Klassen ohne sie weiter (Status „abwesend“) – Darstellung wie
    /// „Lehrkraft abwesend“ (durchsichtige Karte mit Eck-Klammern, die eigene Klasse durchgestrichen im Label), kein Entfall.
    /// </summary>
    public bool KlasseAbwesend { get; init; }
    /// <summary>
    /// Darstellung „Lehrkraft abwesend“ (gestrichelter Rahmen mit Eck-Klammern, Lehrer-Label grün bzw. durchgestrichen) statt Entfall:
    /// eigene Stunde im Lehrerplan wird von anderen gehalten, oder die Bereitschaft einer abwesenden Lehrkraft fällt weg.
    /// </summary>
    public bool LehrerAbwesend { get; init; }
    /// <summary>Bereitschaft (Fach mit Bereitschaft) – wird nie vertreten; fehlt die Lehrkraft, gilt <see cref="LehrerAbwesend"/>.</summary>
    public bool Bereitschaft { get; init; }
    /// <summary>
    /// Offene Lehrervertretung: die eingeplante Lehrkraft ist abwesend und es ist noch keine Vertretungslehrkraft eingeteilt.
    /// Lehrer enthält dann je abwesende Lehrkraft einen Wert { K = "", Alt = Kürzel, Neu = true } – Darstellung: altes Kürzel
    /// durchgestrichen im grünen Label. Gilt auch, wenn der Status im eigenen Lehrerplan „abwesend“ lautet.
    /// </summary>
    public bool VertretungOffen { get; init; }
    /// <summary>
    /// Mitklassen (nur im Klassenplan): andere Klassen, die zur selben Zeit bei derselben Lehrkraft im selben Fach und Raum Unterricht
    /// haben (gekoppelt bzw. parallel identisch, z. B. INF13 auf der Karte von INF12). <see cref="Klassen"/> bleibt die eigene Klasse
    /// (Klassenbuch, Anwesenheit). Fehlt eine Mitklasse (Absenz bzw. Entfall ihrer Stunde): { K = "", Alt = "INF13", Neu = true }
    /// und die Karte gilt als geändert.
    /// </summary>
    public List<Wert> Mitklassen { get; init; } = new();
    /// <summary>
    /// Nur bei Prüfungen (Status „klausur“): Name der Prüfung (z. B. „Mathe-Arbeit“) ohne die freien Angaben (Prüfungsart, Notenschema,
    /// Teilnehmende), die in <see cref="Text"/> stehen können – Bezeichnung auf der Karte in jedem Plan (Klassen-, Lehrer-, Raumplan).
    /// </summary>
    public string Pruefung { get; init; } = "";
    /// <summary>
    /// Nur bei Prüfungen: Name mit den Angaben der Prüfung für die Stundendetails (Bereich „Prüfung“), „Klausur“ dabei nur einmal
    /// (z. B. „Klausur FB Fachbez. Unterricht“). Der <see cref="Text"/> der Karte ist nur ein vom Planer eingegebener Vertretungstext.
    /// </summary>
    public string PruefungDetails { get; init; } = "";
    /// <summary>
    /// Nur bei Prüfungen: Beschreibung der Prüfung (freie Angaben des Termins ohne den Namen) für das Blatt „Prüfung“ der Stundendetails;
    /// leer, wenn die Prüfung keine Beschreibung hat.
    /// </summary>
    public string PruefungBeschreibung { get; init; } = "";
    /// <summary>
    /// Die Stunde entfällt wegen einer Veranstaltung (Klasse bzw. Lehrkraft nimmt an ihr teil): kein Vertretungstext und kein Info-Symbol
    /// auf der Karte (auch kein „Klasse abwesend“) – die Information steht allein an der Veranstaltung.
    /// </summary>
    public bool WegenVeranstaltung { get; init; }
    /// <summary>Veranstaltung aus UntPlan (Id), zu der die Karte gehört (nur intern: Zusammenfassen und Termin der Veranstaltung).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? VeranstaltungId { get; init; }
    /// <summary>Prüfung aus UntPlan (Klausur-Id), zu der die Karte gehört: Prüfungszeile bzw. wegen der Prüfung entfallener Unterricht.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int? Klausur { get; init; }
    /// <summary>
    /// Prüfung aus UntPlanWeb, die UntPlan noch nicht übernommen hat. Nur intern (Löschungen betreffen sie nicht); im Plan und in den Details
    /// erscheint sie genau wie eine übernommene Prüfung.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Vormerkung { get; init; }
    /// <summary>
    /// Nur Klassenbuch: die Karte steht für eine Einzelstunde eines Blocks (Von = Bis = diese Stunde) – Einträge gelten nur für sie
    /// (Speicherung mit negativer Stundennummer, siehe <see cref="Klassenbuchdienst.Schluessel"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public int? Einzelstunde { get; init; }
    /// <summary>
    /// Lehrerplan: entfallene Kopplungszeile einer Kollegin (nicht der angezeigten Lehrkraft) – nur, um sie in der gemeinsamen Karte
    /// durchgestrichen zu zeigen (siehe <see cref="Plandienst.TeilentfallInKopplung"/>); allein erscheint sie nie.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool NurKopplung { get; init; }

    /// <summary>
    /// Klassenbuch einer Stunde ohne Unterricht aus UntPlan: zusätzliche Unterrichtsstunde (Sondereinsatz bzw. zusätzliche Stunde vom
    /// Desktop, zusätzlicher Unterricht bzw. Aktivität aus dem Buchungsmodul) oder Veranstaltung, jeweils mit Klassen und mindestens einer
    /// Lehrkraft. Ersatz für <see cref="Unterricht"/> in allen Klassenbuch-Abfragen (Lehrstoff, Anwesenheitskontrolle, Hausaufgaben,
    /// Notizen): immer negativ, damit sich die Einträge nie mit regulärem Unterricht derselben Stunde mischen (siehe
    /// <see cref="Plandienst.KlassenbuchSchluesselSetzen"/>). Sonst null.
    /// </summary>
    public int? KlassenbuchSchluessel { get; init; }

    /// <summary>Unterricht, unter dem das Klassenbuch dieser Karte geführt wird: der Unterricht aus UntPlan bzw. <see cref="KlassenbuchSchluessel"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int? KlassenbuchUnterricht => Unterricht ?? KlassenbuchSchluessel;
}

/// <summary>
/// Pausenaufsicht im Lehrerplan. Status: regulaer, vertreten (fällt für diese Lehrkraft weg, Lehrer = Vertretung bzw. „???“, Alt = eigene
/// Lehrkraft), vertretung (zusätzlich übernommen, Alt = abwesende Lehrkraft), offen (noch ungeplant: Lehrkraft abwesend bzw. bei einer
/// Veranstaltung, keine Aufsichtsvertretung eingetragen; Lehrer = „???“, Alt = eingeteilte Lehrkraft, Grund „Abwesenheit“ bzw. Titel der
/// Veranstaltung), entfall (ausdrücklich entfallen: Vertreter „---“ bzw. Art „Entfall“; Lehrer = eingeteilte Lehrkraft, Grund = Text oder null).
/// </summary>
public sealed record Aufsicht(string Datum, int NachStunde, string Beginn, string Ende, string Gang, string GangName, string Status, string Lehrer, string? Alt)
{
    /// <summary>Nur bei Status „offen“ (Abwesenheit bzw. Titel der Veranstaltung) bzw. „entfall“ (Text der Vertretung): Anlass; sonst null.</summary>
    public string? Grund { get; init; }
    /// <summary>Vertretungstext der Aufsichtsvertretung (Status „vertreten“ bzw. „vertretung“) für die Details der Aufsicht; sonst null.</summary>
    public string? Text { get; init; }
}

public sealed record Tageskopf(string Datum, string Wochentag, string Woche, bool Frei, string? FreiGrund, bool Tagesaktuell, List<string> Hinweise, List<Ereignis> Ereignisse, string? FreiArt = null, string? FreiVon = null, string? FreiBis = null)
{
    /// <summary>Nur Datum und Wochentag (gesperrte Woche).</summary>
    public static Tageskopf Leer(Tageskopf k) => new(k.Datum, k.Wochentag, k.Woche, false, null, false, new(), new());
}

/// <summary>Veranstaltung an einem Tag: ganztägig (Leiste über dem Tag) oder in bestimmten Stunden (Karte im Raster).</summary>
public sealed record Ereignis(string Titel, string Art, int Von, int Bis, bool Ganztaegig, List<string> Klassen, List<string> Lehrer, List<string> Raeume);

public sealed record Zeit(int Nr, string Bezeichnung, string Beginn, string Ende);

/// <summary>Eigene Abwesenheit an einem Tag (Uhrzeiten HH:mm), Grund (Kürzel bzw. Name, sofern freigegeben) und Art (fehlt, verspaetet, vorzeitig).</summary>
public sealed record PlanAbwesenheit(string Datum, string Von, string Bis, string Grund, string Art)
{
    /// <summary>Kurzzeichen auf der Fläche bei Schüler*innen: Kürzel des Abwesenheitsgrunds (z. B. „K“), „?“ ohne Grund (offen); leer bei Lehrkräften („Abwesend“).</summary>
    public string Kuerzel { get; init; } = "";
}

public sealed record PlanformatKurz(int Id, string Name);

public sealed record Wochenplan(string Typ, string Element, string Name, string Montag, string Woche, List<Zeit> Zeitraster, List<Tageskopf> Tage,
    List<Karte> Karten, List<Aufsicht> Aufsichten)
{
    /// <summary>Woche außerhalb des Planfensters der Rolle: leeres Raster (keine Karten, Aufsichten, Hinweise) mit <see cref="Sperrhinweis"/>.</summary>
    public bool Gesperrt { get; init; }
    /// <summary>Zugeordnetes Stundenplanformat (null = Standarddarstellung), siehe <see cref="Planformatdienst"/>.</summary>
    public Planformat? Format { get; init; }
    /// <summary>Langnamen der Elemente im Plan je Art (klasse, lehrer, raum, fach) – nur mit Format.</summary>
    public Dictionary<string, Dictionary<string, string>>? Langnamen { get; init; }
    /// <summary>Alle Stundenplanformate (Id, Name) für die Auswahl im Menü „⋮“ und die Id des angewandten (0 = Standarddarstellung).</summary>
    public List<PlanformatKurz>? Formate { get; init; }
    public int FormatId { get; init; }
    public string? Sperrhinweis { get; init; }
    /// <summary>
    /// Eigene Abwesenheiten im eigenen Plan („Mein Stundenplan“): Lehrkraft (Absenzen aus UntPlan) bzw. Schüler*in (Abwesenheiten aus dem
    /// Klassenbuch). Der Plan zeigt sie als graue Fläche hinter den Stunden (Menü „⋮“ → „Abwesenheiten anzeigen“).
    /// </summary>
    public List<PlanAbwesenheit> Abwesenheiten { get; init; } = new();

    public Wochenplan Sperren() => this with
    {
        Tage = Tage.Select(Tageskopf.Leer).ToList(), Karten = new(), Aufsichten = new(), Gesperrt = true, Sperrhinweis = Planfenster.Sperrhinweis,
        Abwesenheiten = new(),
    };
}

public sealed record Tagesuebersicht(string Typ, string Datum, Tageskopf Kopf, List<Zeit> Zeitraster, List<Tageszeile> Zeilen)
{
    /// <summary>Tag außerhalb des Planfensters der Rolle (siehe <see cref="Wochenplan.Gesperrt"/>).</summary>
    public bool Gesperrt { get; init; }
    public string? Sperrhinweis { get; init; }

    public Tagesuebersicht Sperren() => this with { Kopf = Tageskopf.Leer(Kopf), Zeilen = new(), Gesperrt = true, Sperrhinweis = Planfenster.Sperrhinweis };
}
public sealed record Tageszeile(string Kurz, string Name, List<Karte> Karten);

/// <summary>Rohdaten einer Stunde (aus dem tagesaktuellen Plan, dem Regelplan oder einer Vormerkung).</summary>
public sealed record Rohstunde(int Stunde, int? Unterricht, string Fach, IReadOnlyList<string> Klassen, IReadOnlyList<string> Lehrer, IReadOnlyList<string> Raeume,
    string Status, int? Vertretung, string Text, string Art = "", IReadOnlyList<string>? LehrerAlt = null, bool Bereitschaft = false, int? Klausur = null,
    int? Veranstaltung = null, bool Unbestaetigt = false, string Schuelergruppe = "")
{
    /// <summary>Angaben einer in UntPlanWeb eingetragenen, noch nicht übernommenen Prüfung (Beschreibung wie bei einer übernommenen Prüfung).</summary>
    public string Beschreibung { get; init; } = "";
}

public static class Elementtyp
{
    public const string Klasse = "klasse";
    public const string Lehrer = "lehrer";
    public const string Raum = "raum";
    public static bool Gueltig(string t) => t is Klasse or Lehrer or Raum;
}

/// <summary>Stundenpläne (Woche, Tag), Tagesübersichten aller Elemente und Hinweise aus dem übertragenen Paket.</summary>
public sealed class Plandienst
{
    /// <summary>Automatischer Text einer Vertretung ohne Lehrkraft („+++“) älterer Desktop-Versionen – wird nie als Vertretungstext gezeigt.</summary>
    public const string OhneLehrkraftText = "Vertr. o. Lehrkr.";
    /// <summary>Vertretungstext einer Vertretung ohne Lehrkraft („+++“) in Karten und Stundendetails.</summary>
    public const string OhneLehrerText = "Vtr. ohne Lehrer";

    /// <summary>
    /// Älterer Hinweistext aus früheren UntPlan-Versionen → aktuelle Bezeichnung. Der automatische Hinweis „(Benutzer) Raumänderung“
    /// älterer Desktop-Versionen (Raumänderung aus einer Buchung) ist kein Vertretungstext und entfällt, ebenso die automatischen
    /// Standardtexte einer Verlegung („Vertretung durch Verlegung“, „Vorziehung“) und „Vertr. o. Lehrkr.“ – überall (Karten, Details, Heute, Vertretungsplan, Apps).
    /// </summary>
    public static string TextNormal(string text) =>
        string.Join(" · ", text.Replace("Vertr. o. Lehrkraft", OhneLehrkraftText, StringComparison.Ordinal)
            .Split(" · ").Where(t => !RaumaenderungsHinweis.IsMatch(t.Trim()) && !IstVerlegungsStandardtext(t) && t.Trim() != OhneLehrkraftText));

    private static readonly System.Text.RegularExpressions.Regex RaumaenderungsHinweis = new(@"^\([^()]*\)\s*Raumänderung$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Automatisch erzeugter Text einer Verlegung (Desktop: Lücke durch Verlegung gefüllt bzw. Vorziehung) – kein Vertretungstext.</summary>
    public static bool IstVerlegungsStandardtext(string? text) => VerlegungsStandardtext.IsMatch(text ?? "");

    private static readonly System.Text.RegularExpressions.Regex VerlegungsStandardtext = new(@"^\s*(vertretung\s+durch\s+verlegung(\s+erzeugen)?|vorziehung)\s*\.?\s*$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    /// <summary>Lehrkraft eines zusätzlichen Unterrichts, für den (noch) keine Lehrkraft eingetragen ist.</summary>
    public const string OhneLehrkraftZusatz = "---";
    public static readonly string[] Wochentage = { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };
    private static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;

    public static DateOnly Montag(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    public static int TagIndex(DateOnly d) => ((int)d.DayOfWeek + 6) % 7;
    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    public List<Zeit> Zeitraster(Stand s) => s.Paket.Zeitraster.Stunden.Select(z => new Zeit(z.Nr, z.Bezeichnung.Length > 0 ? z.Bezeichnung : z.Nr.ToString(), z.Beginn, z.Ende)).ToList();

    public string Name(Stand s, string typ, string kurz) => typ switch
    {
        Elementtyp.Klasse => s.Klassen.TryGetValue(kurz, out var k) ? (k.Name.Length > 0 && k.Name != k.Kurz ? $"{k.Kurz} ({k.Name})" : $"Klasse {k.Kurz}") : kurz,
        Elementtyp.Lehrer => s.Lehrer.TryGetValue(kurz, out var l) ? $"{l.Kurz} ({string.Join(" ", new[] { l.Vorname, l.Name }.Where(x => x.Length > 0))})" : kurz,
        Elementtyp.Raum => s.Raeume.TryGetValue(kurz, out var r) ? (r.Name.Length > 0 && r.Name != r.Kurz ? $"{r.Kurz} ({r.Name})" : $"Raum {r.Kurz}")
            : s.Gaenge.TryGetValue(kurz, out var g) ? (g.Name.Length > 0 && g.Name != g.Kurz ? $"{g.Kurz} ({g.Name})" : $"Aufsichtsort {g.Kurz}") : kurz,
        _ => kurz,
    };

    /// <summary>Wochentyp (A/B …) eines Datums: aus dem tagesaktuellen Plan, sonst aus dem Wochenzyklus ab Schuljahresbeginn.</summary>
    public string Woche(Stand s, DateOnly d)
    {
        if (s.Tage.TryGetValue(Iso(d), out var t) && t.Woche.Length > 0) return t.Woche;
        var n = Math.Max(1, s.Paket.Schule.Wochenperiodizitaet);
        if (n == 1 || s.SchuljahrVon == DateOnly.MinValue) return "";
        var wochen = (Montag(d).DayNumber - Montag(s.SchuljahrVon).DayNumber) / 7;
        return ((char)('A' + ((wochen % n) + n) % n)).ToString();
    }

    public WebFerien? Ferien(Stand s, DateOnly d) =>
        s.Zusatzferien.Concat(s.Paket.Ferien).FirstOrDefault(f => DateOnly.TryParse(f.Von, out var v) && DateOnly.TryParse(f.Bis, out var b) && d >= v && d <= b);

    /// <summary>In UntPlanWeb gepflegter freier Tag (gilt auch an tagesaktuellen Tagen).</summary>
    private static WebFerien? Zusatz(Stand s, DateOnly d) =>
        s.Zusatzferien.FirstOrDefault(f => DateOnly.TryParse(f.Von, out var v) && DateOnly.TryParse(f.Bis, out var b) && d >= v && d <= b);

    /// <summary>Unterrichtsfrei (Wochenende, Ferien, außerhalb des Schuljahres oder im Paket als unterrichtsfrei markiert)?</summary>
    public (bool Frei, string? Grund) Frei(Stand s, DateOnly d)
    {
        if (TagIndex(d) < Math.Max(1, s.Paket.Zeitraster.TageProWoche) && Zusatz(s, d) is { } z) return (true, z.Name);
        if (s.Tage.TryGetValue(Iso(d), out var t))
            return t.Unterrichtstag ? (false, null) : (true, Ferien(s, d)?.Name ?? (TagIndex(d) >= s.Paket.Zeitraster.TageProWoche ? null : "unterrichtsfrei"));
        if (TagIndex(d) >= Math.Max(1, s.Paket.Zeitraster.TageProWoche)) return (true, null);
        if (d < s.SchuljahrVon || d > s.SchuljahrBis) return (true, "außerhalb des Schuljahres");
        if (Ferien(s, d) is { } f) return (true, f.Name);
        return (false, null);
    }

    /// <summary>Alle Stunden eines Tages (tagesaktuell, sonst Regelplan der gültigen Periode).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Stand, Dictionary<int, List<string>>> KopplungsKlassenCache = new();

    /// <summary>Klassen je Unterricht über alle Kopplungszeilen (für Zeilen ohne eigene Klassen, z. B. zweite Lehrkraft).</summary>
    private static Dictionary<int, List<string>> KopplungsKlassen(Stand s) => KopplungsKlassenCache.GetValue(s, st =>
        st.Paket.Perioden.SelectMany(p => p.Unterricht).GroupBy(u => u.Id)
            .ToDictionary(g => g.Key, g => g.SelectMany(u => u.Zeilen).SelectMany(z => z.Klassen).Where(k => k.Length > 0).Distinct(Ci).ToList()));

    private static IReadOnlyList<string> KlassenOderKopplung(Stand s, int? unterricht, IReadOnlyList<string> klassen) =>
        klassen.Count > 0 || unterricht is not int u ? klassen : KopplungsKlassen(s).TryGetValue(u, out var k) ? k : klassen;

    /// <summary>
    /// Belegung mit vorgemerkten Raumänderungen (noch nicht übernommene Raumbuchung zu einem Unterricht): die Raumliste der Buchung gilt
    /// für den ganzen Unterricht in dieser Stunde – Räume laut Plan, die darin nicht mehr vorkommen, werden frei (z. B. andere Lehrkraft
    /// bucht für ihre Stunde einen anderen Raum: der ursprüngliche Raum steht wieder zur Buchung bereit). Liefert Plan und Vormerkungen.
    /// </summary>
    /// <summary>
    /// Nennt das Paket die aus Veranstaltungen entfernten Lehrkräfte (<see cref="WebTermin.Entfernt"/>)? Dann entscheidet allein UntPlan über die
    /// Teilnahme; ältere Pakete: abwesende Lehrkräfte nehmen nicht teil.
    /// </summary>
    /// <summary>Wurde die Lehrkraft am Tag aus der Veranstaltung entfernt? null = das Paket nennt die entfernten Lehrkräfte nicht (ältere Pakete).</summary>
    internal static bool? AusVeranstaltungEntfernt(WebTermin t, DateOnly d, string lehrer) =>
        t.Entfernt is { } e ? e.Any(x => x.Datum == Iso(d) && Ci.Equals(x.Lehrer, lehrer)) : null;

    internal static bool MitEntferntenLehrkraeften(Stand s) => s.Paket.Termine.Any(t => t.Art == "veranstaltung" && t.Entfernt != null);

    public static List<Rohstunde> MitRaumaenderungen(IEnumerable<Rohstunde> plan, IEnumerable<Rohstunde> vorgemerkt)
    {
        var vm = vorgemerkt.ToList();
        var aenderungen = vm.Where(v => v.Status == "vorgemerkt" && v.Unterricht.HasValue && IstBuchung(v.Art)).ToList();
        var res = plan.Select(r =>
        {
            if (r.Unterricht is not int u || r.Status == "vorgemerkt") return r;
            // Raumänderung nur eines Teils der Kopplung (Fach der Meldung): nur die Zeilen dieses Fachs
            var neu = aenderungen.LastOrDefault(v => v.Unterricht == u && v.Stunde == r.Stunde && (v.Fach.Length == 0 || Ci.Equals(v.Fach, r.Fach)));
            if (neu is null) return r;
            var liste = neu.Raeume.SelectMany(RaumListe).Where(x => x.Length > 0).ToList();
            if (liste.Count == 0) return r;
            return r with { Raeume = r.Raeume.Select(x => string.Join(",", RaumListe(x).Where(y => liste.Contains(y, Ci)))).Where(x => x.Length > 0).ToList() };
        }).ToList();
        res.AddRange(vm);
        return res;
    }

    public List<Rohstunde> Rohstunden(Stand s, DateOnly d)
    {
        Rohstunde Aus(WebStunde x) => new(x.Stunde, x.Unterricht, x.Fach, KlassenOderKopplung(s, x.Unterricht, x.Klassen), x.Lehrer, x.Raeume, x.Status, x.Vertretung, x.Text, "", x.LehrerAlt, x.Bereitschaft, x.Klausur, x.Veranstaltung, Schuelergruppe: x.Schuelergruppe ?? "");
        if (s.Tage.TryGetValue(Iso(d), out var tag) && !tag.NurAenderungen)
            return tag.Unterrichtstag ? tag.Stunden.Select(Aus).ToList() : new List<Rohstunde>();
        if (tag is { NurAenderungen: true })
        {
            // nur Vertretungen übertragen: die geänderten Stunden über den zuletzt übertragenen Stundenplan legen
            if (!tag.Unterrichtstag) return new List<Rohstunde>();
            var basis = RegelStunden(s, d);
            // Prüfungen stehen als geänderte Stunden (Prüfungszeile, entfallener Unterricht) bereits im Tag: die Prüfungszeilen aus den
            // Terminen (RegelStunden) dann nicht zusätzlich – sonst erschiene die Prüfung als zweiter Block neben der Stunde
            basis.RemoveAll(b => b.Art == "Klausur" && b.Unterricht is null && tag.Stunden.Any(x => x.Stunde == b.Stunde && x.Klassen.Any(k => Enthaelt(b.Klassen, k))
                && (x.Klausur.HasValue || (x.Unterricht is null && x.Status is "zusaetzlich" or "vertreten"))));
            foreach (var x in tag.Stunden)
            {
                // an die Stelle der ersetzten Zeile (Reihenfolge der Kopplungszeilen bleibt)
                var ersetzt = ErsetzteZeilen(s, basis, x);
                var stelle = ersetzt.Count > 0 ? basis.IndexOf(ersetzt[0]) : -1;
                foreach (var b in ersetzt) basis.Remove(b);
                if (stelle >= 0) basis.Insert(Math.Min(stelle, basis.Count), Aus(x));
                else basis.Add(Aus(x));
            }
            return basis.OrderBy(b => b.Stunde).ToList();
        }
        return RegelStunden(s, d);
    }

    /// <summary>
    /// „Nur Änderungen“: Zeilen des Stundenplans, die eine geänderte Stunde ersetzt. Bei Kopplungen (mehrere Zeilen desselben
    /// Unterrichts zur selben Zeit) genau die betroffene Zeile – alle anderen Blöcke bleiben nebeneinander stehen:
    /// zuerst die Zeile der abwesenden bzw. ursprünglichen Lehrkraft (LehrerAlt, Lehrkraft der Vertretung) – nie die Zeile einer
    /// Kollegin, nur weil sie vertritt –, dann die Zeile derselben Lehrkraft (z. B. Raumänderung), dann gleiches Fach und gleicher
    /// Raum, zuletzt die einzige Zeile mit gleichem Fach. Zusätzliche Stunden ersetzen ohne eindeutige Zuordnung nichts.
    /// </summary>
    internal static List<Rohstunde> ErsetzteZeilen(Stand s, IReadOnlyList<Rohstunde> basis, WebStunde x)
    {
        if (!x.Unterricht.HasValue) return new();
        var gleich = basis.Where(b => b.Stunde == x.Stunde && b.Unterricht == x.Unterricht && b.Art != "Klausur").ToList();
        if (gleich.Count == 0) return gleich;
        WebVertretung? v = x.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vx) ? vx : null;
        var alt = new HashSet<string>((x.LehrerAlt ?? new List<string>()).Where(l => l.Length > 0), Ci);
        if (v != null && v.Lehrer.Length > 0) alt.Add(v.Lehrer);
        var treffer = gleich.Where(b => b.Lehrer.Any(alt.Contains)).ToList();
        if (treffer.Count > 1 && treffer.Any(b => Ci.Equals(b.Fach, x.Fach))) treffer = treffer.Where(b => Ci.Equals(b.Fach, x.Fach)).ToList();
        if (treffer.Count == 0) treffer = gleich.Where(b => b.Lehrer.Any(l => Enthaelt(x.Lehrer, l))).ToList();
        if (treffer.Count == 0 && x.Status == "zusaetzlich") return treffer;
        static HashSet<string> R(IEnumerable<string> l) => l.SelectMany(RaumListe).ToHashSet(Ci);
        if (treffer.Count == 0)
        {
            var raeume = R(x.Raeume.Concat(v != null ? new[] { v.Raum } : Array.Empty<string>()));
            treffer = gleich.Where(b => Ci.Equals(b.Fach, x.Fach) && raeume.Count > 0 && R(b.Raeume).Overlaps(raeume)).Take(1).ToList();
        }
        if (treffer.Count == 0)
        {
            var fach = gleich.Where(b => Ci.Equals(b.Fach, x.Fach) || (v != null && Ci.Equals(b.Fach, v.Fach))).ToList();
            if (fach.Count == 1 || gleich.Count == 1) treffer = fach.Count == 1 ? fach : gleich;
        }
        // Kopplung mit derselben Lehrkraft in mehreren Zeilen (je Klasse eine Zeile): nur die Zeilen der Klassen der geänderten Stunde –
        // sonst nähme z. B. die Freisetzung der Zeile einer abwesenden Klasse die Stunde auch den übrigen Klassen weg
        var klassen = x.Klassen.Where(k => k.Length > 0).ToList();
        if (treffer.Count > 1 && klassen.Count > 0 && treffer.Any(b => b.Klassen.Any(k => Enthaelt(klassen, k))))
            treffer = treffer.Where(b => b.Klassen.Count == 0 || b.Klassen.Any(k => Enthaelt(klassen, k))).ToList();
        return treffer;
    }

    /// <summary>Räume eines Unterrichts laut Stundenplan (vor Raumänderungen) – damit ein entfernter ursprünglicher Raum wieder gewählt werden kann.</summary>
    public List<string> UrspruenglicheRaeume(Stand s, DateOnly d, int unterricht, int von, int bis) =>
        RegelStunden(s, d).Where(r => r.Unterricht == unterricht && r.Stunde >= von && r.Stunde <= bis)
            .SelectMany(r => r.Raeume.SelectMany(RaumListe)).Where(x => x.Length > 0).Distinct(Ci).ToList();

    /// <summary>
    /// Lehrkräfte, die am Tag laut Stundenplan Unterricht (mit Klasse) oder eine Pausenaufsicht haben (Periodenstundenplan, ohne Vertretungen und
    /// Absenzen; an freien Tagen niemand). Für die Schulsimulation: Ausfälle beginnen und enden nur an solchen Tagen.
    /// </summary>
    public HashSet<string> LehrerImEinsatz(Stand s, DateOnly d) => StundenImEinsatz(s, d).Keys.ToHashSet(Ci);

    /// <summary>Wie <see cref="LehrerImEinsatz"/>, je Lehrkraft mit den Unterrichtsstunden des Tages (nur Aufsicht: leer).</summary>
    public Dictionary<string, List<int>> StundenImEinsatz(Stand s, DateOnly d)
    {
        var res = new Dictionary<string, List<int>>(Ci);
        if (Frei(s, d).Frei) return res;
        foreach (var r in RegelStunden(s, d).Where(r => r.Klassen.Count > 0))
            foreach (var l in r.Lehrer.Where(l => l.Length > 0))
            {
                if (!res.TryGetValue(l, out var st)) res[l] = st = new();
                if (!st.Contains(r.Stunde)) st.Add(r.Stunde);
            }
        foreach (var st in res.Values) st.Sort();
        foreach (var a in RegelAufsichten(s, d).Where(a => a.Lehrer.Length > 0))
            res.TryAdd(a.Lehrer, new());
        return res;
    }

    /// <summary>Periode, die an diesem Tag gilt (innerste, d. h. zuletzt beginnende Periode, die das Datum abdeckt).</summary>
    private static WebPeriode? PeriodeAm(Stand s, DateOnly d) => s.Paket.Perioden
        .Where(p => DateOnly.TryParse(p.Von, out var v) && v <= d && (!DateOnly.TryParse(p.Bis, out var b) || d <= b))
        .OrderByDescending(p => DateOnly.Parse(p.Von)).ThenByDescending(p => p.Id).FirstOrDefault();

    /// <summary>
    /// Reguläre Pausenaufsichten eines Tages: die der an diesem Tag gültigen Periode, passend zur Woche. Ältere Pakete ohne Aufsichten je
    /// Periode: die gemeinsame Liste des Pakets.
    /// </summary>
    private IEnumerable<WebAufsicht> RegelAufsichten(Stand s, DateOnly d)
    {
        var woche = Woche(s, d);
        var t = TagIndex(d);
        var iso = Iso(d);
        return (PeriodeAm(s, d)?.Pausenaufsichten ?? (s.Paket.Perioden.Any(p => p.Pausenaufsichten != null) ? new() : s.Paket.Pausenaufsichten))
            .Where(a => a.Tag == t && (a.Datum is null || a.Datum == iso) && (woche.Length == 0 || a.Wochen.Length == 0 || a.Wochen.Contains(woche)));
    }

    /// <summary>Stunden laut zuletzt übertragenem Periodenstundenplan (ohne Vertretungen).</summary>
    private List<Rohstunde> RegelStunden(Stand s, DateOnly d)
    {
        if (Frei(s, d).Frei) return new List<Rohstunde>();
        var periode = PeriodeAm(s, d);
        if (periode is null) return new List<Rohstunde>();
        var unterricht = periode.Unterricht.ToDictionary(u => u.Id);
        var woche = Woche(s, d);
        var t = TagIndex(d);
        var res = new List<Rohstunde>();
        foreach (var ps in periode.Stundenplan.Where(p => p.Tag == t))
        {
            if (!unterricht.TryGetValue(ps.Unterricht, out var u)) continue;
            if (woche.Length > 0 && u.Wochen.Length > 0 && !u.Wochen.Contains(woche, StringComparison.OrdinalIgnoreCase)) continue;
            for (var i = 0; i < u.Zeilen.Count; i++)
            {
                var z = u.Zeilen[i];
                var raeume = ps.Raeume.Count == u.Zeilen.Count ? new List<string> { ps.Raeume[i] } : ps.Raeume;
                res.Add(new Rohstunde(ps.Stunde, u.Id, z.Fach, KlassenOderKopplung(s, u.Id, z.Klassen), z.Lehrer.Length > 0 ? new List<string> { z.Lehrer } : new List<string>(), raeume, "regulaer", null, ""));
            }
        }
        // Klausuren aus den Terminen (im tagesaktuellen Plan sind sie bereits enthalten)
        foreach (var k in s.Paket.Termine.Where(x => x.Art == "klausur" && DateOnly.TryParse(x.Von, out var v) && v == d)
                     .DistinctBy(x => (x.StundeVon, x.StundeBis, string.Join(",", x.Klassen.Order()), x.Titel)))
            for (var st = k.StundeVon; st <= Math.Max(k.StundeVon, k.StundeBis); st++)
                res.Add(new Rohstunde(st, null, "", k.Klassen, k.Lehrer, k.Raeume, "zusaetzlich", null, k.Titel, "Klausur"));
        return res;
    }

    private static bool Enthaelt(IReadOnlyList<string> liste, string kurz) => liste.Any(x => Ci.Equals(x, kurz));

    /// <summary>
    /// In UntPlanWeb gemeldete, von UntPlan noch nicht übernommene Abwesenheiten von Lehrkräften (Rückmeldungen „absenz“, Status offen) –
    /// gesetzt vom <see cref="Rueckmeldungsdienst"/>. Gelten wie Absenzen aus UntPlan (siehe <see cref="LehrerAbwesend"/>).
    /// </summary>
    public IReadOnlyList<WebAbsenz> WebAbsenzen { get; set; } = Array.Empty<WebAbsenz>();

    /// <summary>Liegt Stunde <paramref name="stunde"/> am Tag d in der Absenz (erster Tag ab StundeVon, letzter bis StundeBis, dazwischen ganztägig)?</summary>
    private static bool StundeInAbsenz(WebAbsenz a, DateOnly d, int stunde)
    {
        if (!DateOnly.TryParse(a.Von, out var v) || !DateOnly.TryParse(a.Bis.Length > 0 ? a.Bis : a.Von, out var b) || d < v || d > b) return false;
        var ab = d == v ? Math.Max(1, a.StundeVon) : 1;
        var ende = d == b && a.StundeBis > 0 && a.StundeBis < 20 && a.StundeBis >= a.StundeVon ? a.StundeBis : int.MaxValue;
        return stunde >= ab && stunde <= ende;
    }

    /// <summary>
    /// Ist die Lehrkraft am Tag d in Stunde <paramref name="stunde"/> abwesend (krank bzw. abwesend)? Quellen: Absenzen aus UntPlan (Paket) und in
    /// UntPlanWeb gemeldete, noch nicht übernommene Abwesenheiten (<see cref="WebAbsenzen"/>).
    /// </summary>
    public bool LehrerAbwesend(Stand s, DateOnly d, string lehrer, int stunde) =>
        lehrer.Length > 0 && s.Paket.Absenzen.Concat(WebAbsenzen).Any(a => a.Art == "lehrer" && Ci.Equals(a.Element, lehrer) && StundeInAbsenz(a, d, stunde));

    /// <summary>Ist die Lehrkraft am Tag d in allen Stunden von <paramref name="von"/> bis <paramref name="bis"/> abwesend?</summary>
    public bool LehrerAbwesend(Stand s, DateOnly d, string lehrer, int von, int bis) =>
        Enumerable.Range(von, Math.Max(1, bis - von + 1)).All(st => LehrerAbwesend(s, d, lehrer, st));

    public static bool IstBereitschaft(Stand s, string fach) =>
        fach.Equals("BER", StringComparison.OrdinalIgnoreCase) || (s.Faecher.TryGetValue(fach, out var f) && f.Name.Contains("Bereitschaft", StringComparison.OrdinalIgnoreCase));

    /// <summary>Karten eines Elements an einem Tag; zusammenhängende gleiche Stunden werden zu Blöcken zusammengefasst.</summary>
    public List<Karte> Karten(Stand s, DateOnly d, string typ, string kurz, IEnumerable<Rohstunde>? zusaetzlich = null)
    {
        // Ohne zusätzliche (vorgemerkte) Zeilen hängen die Karten nur vom Stand, den offenen Web-Absenzen und den zusätzlich freien Tagen ab:
        // zwischengespeichert (je Aufruf eine Kopie der Liste), sonst rechnet jede Karte eines Tages den ganzen Tag der Schule neu
        // (Schulsimulation, Tagesansichten großer Schulen)
        if (zusaetzlich is null)
        {
            var schluessel = (s, (object)WebAbsenzen, (object)s.Zusatzferien, s.Zusatzferien.Count, (object)s.Zuordnungen, (object)s.Schueler, d, typ, kurz.ToLowerInvariant());
            if (_kartenCache.TryGetValue(schluessel, out var fertig)) return new List<Karte>(fertig);
            var neu = KartenBerechnen(s, d, typ, kurz, null).Select(RaumEinmalErsetzt).ToList();
            if (_kartenCache.Count > 20000) _kartenCache.Clear();
            _kartenCache[schluessel] = neu;
            return new List<Karte>(neu);
        }
        return KartenBerechnen(s, d, typ, kurz, zusaetzlich).Select(RaumEinmalErsetzt).ToList();
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Stand, object, object, int, object, object, DateOnly, string, string), List<Karte>> _kartenCache = new();

    private List<Karte> KartenBerechnen(Stand s, DateOnly d, string typ, string kurz, IEnumerable<Rohstunde>? zusaetzlich)
    {
        var zeiten = s.Paket.Zeitraster.Stunden.ToDictionary(z => z.Nr);
        var einzel = new List<Karte>();
        var vorgemerkt = new List<(Rohstunde R, Karte K)>();
        var amPlatz = AmPlatz(s, d);
        var roh = TeilfreisetzungenAufheben(s, d, Rohstunden(s, d).Concat(zusaetzlich ?? Enumerable.Empty<Rohstunde>()).ToList(), amPlatz);
        // Kopplung mit EINEM gemeinsamen Raum im Stundenplan: die Raumänderung (z. B. Raum gesperrt) steht nur an einer Zeile – sie gilt für alle
        roh = RaumaenderungAufKopplung(s, d, roh, out var raumVertretung);
        // Prüfung in einer Kopplung: gilt für die ganze Kopplung (alle Klassen der gekoppelten Zeilen zur selben Zeit)
        roh = PruefungAufKopplung(s, roh);
        // Veranstaltung: Wer teilnimmt, entscheidet UntPlan (eine abwesende Lehrkraft bleibt, bis sie beim Erfassen der Absenz ausdrücklich
        // entfernt wird). Nur ältere Pakete ohne diese Angabe: abwesende (kranke) Lehrkräfte nehmen nicht teil – sie verschwinden aus der
        // Veranstaltung (in allen Plänen) und die Veranstaltung aus ihrem eigenen Plan (siehe betrifft)
        bool IstVeranstaltung(Rohstunde x) => IstVeranstaltungsStunde(s, x);
        bool Abwesend(string l, int stunde) => LehrerAbwesend(s, d, l, stunde);
        if (!MitEntferntenLehrkraeften(s))
            roh = roh.Select(x => IstVeranstaltung(x) && x.Lehrer.Any(l => Abwesend(l, x.Stunde)) ? x with { Lehrer = x.Lehrer.Where(l => !Abwesend(l, x.Stunde)).ToList() } : x).ToList();
        // Kopplung mit gleichem Fach und gleichem Raum: im Lehrerplan auch die Zeilen der Kolleg*innen (eine gemeinsame Karte)
        static bool GleicherRaum(Rohstunde a, Rohstunde b) => a.Raeume.Count == b.Raeume.Count && a.Raeume.All(x => Enthaelt(b.Raeume, x));
        // Zusatzstunde ohne Unterricht (z. B. Konferenz, Besprechung, Sondereinsatz mehrerer Lehrkräfte – UntPlan legt je Lehrkraft eine
        // eigene Zeile an, oft ohne Fach): gleiche Stunde, gleiches (auch leeres) Fach, gleiche Räume und Klassen, ohne Fach auch gleicher
        // Text – im Lehrerplan stehen dann ebenfalls alle beteiligten Lehrkräfte auf der gemeinsamen Karte
        string ArtVon(Rohstunde x) => x.Art.Length > 0 ? x.Art : x.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vv) && (vv.Art ?? "").Length > 0 ? vv.Art! : VeranstaltungsArt(x);
        bool ZusatzOhneUnterricht(Rohstunde x) => x.Unterricht is null && x.Status == "zusaetzlich" && (x.Fach.Length > 0 || x.Klassen.Count > 0 || x.Text.Trim().Length > 0)
            && !IstKlausur(ArtVon(x)) && !IstBuchung(ArtVon(x)) && !IstVeranstaltungsStunde(s, x) && x.Klausur is null;
        static bool GleicheKlassen(Rohstunde a, Rohstunde b) => a.Klassen.Count == b.Klassen.Count && a.Klassen.All(x => Enthaelt(b.Klassen, x));
        static bool GleicherZusatz(Rohstunde a, Rohstunde b) => a.Stunde == b.Stunde && Ci.Equals(a.Fach, b.Fach) && GleicherRaum(a, b) && GleicheKlassen(a, b)
            && (a.Fach.Length > 0 || Ci.Equals(a.Text.Trim(), b.Text.Trim()));
        // auch entfallene Kopplungszeilen der Kolleg*innen: in der gemeinsamen Karte durchgestrichen (siehe TeilentfallInKopplung)
        // (nur in Stunden, in denen die Lehrkraft selbst eine Zeile hat: vorab gesammelt, sonst wäre jede Prüfung ein Durchlauf über alle Zeilen)
        var eigeneStunden = typ == Elementtyp.Lehrer ? roh.Where(x => Enthaelt(x.Lehrer, kurz)).Select(x => x.Stunde).ToHashSet() : new HashSet<int>();
        bool Mitgekoppelt(Rohstunde r) => r.Status is not "vorgemerkt" && eigeneStunden.Contains(r.Stunde) &&
            (r.Unterricht is int u
                ? r.Fach.Length > 0 && roh.Any(x => !ReferenceEquals(x, r) && x.Stunde == r.Stunde && x.Unterricht == u && x.Status is not ("entfall" or "vorgemerkt") && Ci.Equals(x.Fach, r.Fach) && GleicherRaum(x, r) && Enthaelt(x.Lehrer, kurz))
                : ZusatzOhneUnterricht(r) && roh.Any(x => !ReferenceEquals(x, r) && ZusatzOhneUnterricht(x) && GleicherZusatz(x, r) && Enthaelt(x.Lehrer, kurz)));
        // Kolleg*innen derselben Stunde (Kopplungszeilen desselben Unterrichts bzw. gemeinsame Zusatzstunde ohne Unterricht): auf der Karte
        // der abwesenden Lehrkraft stehen sie schlicht neben der Vertretung (Label) – in der Reihenfolge der Zeilen, jede Lehrkraft je Rolle einmal
        Karte MitKollegen(Karte k, Rohstunde r)
        {
            bool Gruppe(Rohstunde x) => ReferenceEquals(x, r) || (x.Stunde == r.Stunde && x.Status is not ("entfall" or "vorgemerkt" or "offen") && x.Art != "KlausurLoeschen"
                && (r.Unterricht is int u ? r.Fach.Length > 0 && x.Unterricht == u && Ci.Equals(x.Fach, r.Fach) && GleicherRaum(x, r)
                    : ZusatzOhneUnterricht(r) && ZusatzOhneUnterricht(x) && GleicherZusatz(x, r)));
            var zeilen = roh.Where(Gruppe).ToList();
            if (zeilen.Count < 2) return k;
            var liste = new List<Wert>();
            foreach (var x in zeilen)
            {
                if (ReferenceEquals(x, r)) { liste.AddRange(k.Lehrer); continue; }
                WebVertretung? xv = x.Vertretung is int xid && s.Vertretungen.TryGetValue(xid, out var xvx) ? xvx : null;
                // das eigene Kürzel aus den übrigen Zeilen nur, wenn es auf der eigenen Karte als Vertretung (Label) steht: nimmt die Lehrkraft
                // regulär teil UND betreut zusätzlich eine abwesende Kollegin, steht sie zweimal da – als Label und schlicht
                var selbstAlsVertretung = k.Lehrer.Any(w => Ci.Equals(w.K, kurz) && !string.IsNullOrEmpty(w.Alt)) && !k.Lehrer.Any(w => Ci.Equals(w.K, kurz) && string.IsNullOrEmpty(w.Alt));
                foreach (var l in x.Lehrer.Where(l => l.Length > 0 && l is not ("???" or "---" or "+" or "+++") && (!Ci.Equals(l, kurz) || (selbstAlsVertretung && x.Status is not ("vertreten")))))
                    liste.Add(xv != null && x.Status is "vertreten" or "zusaetzlich" && xv.Lehrer.Length > 0 && Ci.Equals(xv.Vertreter, l) && !Ci.Equals(xv.Lehrer, l) ? new Wert(l, xv.Lehrer, true) : new Wert(l));
            }
            var lehrer = LehrerEinmal(liste);
            if (lehrer.Count <= k.Lehrer.Count) return k;
            // ebenso alle Klassen der Stunde (wie auf den Karten der Kolleg*innen), alphabetisch
            var klassen = k.Klassen.Concat(zeilen.Where(x => !ReferenceEquals(x, r)).SelectMany(x => x.Klassen).Where(x => x.Length > 0).Select(x => new Wert(x)))
                .DistinctBy(w => (w.K.Length > 0 ? w.K : w.Alt ?? "").ToLowerInvariant())
                .OrderBy(w => w.K.Length > 0 ? w.K : w.Alt ?? "", StringComparer.OrdinalIgnoreCase).ToList();
            return k with { Lehrer = lehrer, Klassen = klassen };
        }
        // Aufsicht einer vorgemerkten Prüfung, die zu dieser Zeit abwesend ist bzw. an einer Veranstaltung teilnimmt: die Prüfung findet statt,
        // die Aufsicht ist offen (bisherige Aufsicht durchgestrichen im grünen Label) – wie nach der Übernahme in UntPlan
        bool AufsichtFehlt(string l, int stunde) => l.Length > 0 && !IstPlatzhalter(l)
            && (Abwesend(l, stunde) || roh.Any(x => x.Stunde == stunde && IstVeranstaltung(x) && Enthaelt(x.Lehrer, l)));
        // vorgemerkte Prüfung, deren Aufsicht abwesend ist: die Vertretung in der Stunde der Aufsicht (Klasse der Prüfung) führt die Aufsicht –
        // auch in ihrem Plan wird die vertretene Stunde zur Prüfung (wie nach der Übernahme in UntPlan)
        bool VertrittAufsicht(Rohstunde r) => r.Status == "vorgemerkt" && r.Art == "Klausur" && r.Lehrer.Count > 0 && roh.Any(y => y.Stunde == r.Stunde
            && y.Unterricht.HasValue && y.Status == "vertreten" && Enthaelt(y.Lehrer, kurz) && (y.LehrerAlt ?? Array.Empty<string>()).Any(a => Enthaelt(r.Lehrer, a))
            && y.Klassen.Any(c => Enthaelt(r.Klassen, c)));
        // vorgemerkte Löschungen von Prüfungen (werden unten angewandt)
        var loeschungen = roh.Where(r => r.Status == "vorgemerkt" && r.Art == "KlausurLoeschen").ToList();
        foreach (var r in roh)
        {
            if (r.Art == "KlausurLoeschen") continue;
            WebVertretung? v = r.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vx) ? vx : raumVertretung.TryGetValue(r, out var rv) ? rv : null;
            var betrifft = typ switch
            {
                Elementtyp.Klasse => Enthaelt(r.Klassen, kurz),
                Elementtyp.Lehrer => IstVeranstaltung(r) ? Enthaelt(r.Lehrer, kurz) || (v != null && Ci.Equals(v.Lehrer, kurz) && !Abwesend(kurz, r.Stunde))
                    : Enthaelt(r.Lehrer, kurz) || (v != null && Ci.Equals(v.Lehrer, kurz)) || Mitgekoppelt(r) || VertrittAufsicht(r),
                // Veranstaltung mit Raum: der Raum steht (bei älteren Paketen) nur in der Vertretung
                // (Zielstunde einer Verlegung: „Raum“ ist der Raum am Ursprung – zur Zielzeit war die Stunde nie dort)
                Elementtyp.Raum => Enthaelt(r.Raeume, kurz) || (v != null && ((v.VertrVon.Trim().Length == 0 && RaumListe(v.Raum).Contains(kurz, Ci)) || (r.Raeume.Count == 0 && r.Status != "entfall" && RaumListe(v.NeuerRaum).Contains(kurz, Ci)))),
                _ => false,
            };
            // vorgemerkte Raumänderung eines Unterrichts: wird unten auf die Stunde gelegt, falls diese im Plan steht
            // ebenso im Raumplan eine vorgemerkte Prüfung in einem anderen Raum: die Stunde der Klasse in diesem Raum findet dann woanders statt
            if (!betrifft && !(r.Status == "vorgemerkt" && r.Unterricht.HasValue && r.Art != "Klausur")
                && !(typ == Elementtyp.Raum && r.Status == "vorgemerkt" && r.Art == "Klausur" && r.Raeume.Count > 0)) continue;
            var k = KarteBauen(s, d, typ, kurz, r, v, zeiten);
            if (typ == Elementtyp.Lehrer && r.Status == "entfall" && !Enthaelt(r.Lehrer, kurz) && !(v != null && Ci.Equals(v.Lehrer, kurz))) k = k with { NurKopplung = true };
            if (typ == Elementtyp.Klasse && r.Status != "vorgemerkt") k = MitklassenSetzen(k, r, roh, kurz, amPlatz, KlasseAbwesend(s, d));
            // Plan der abwesenden Lehrkraft: eine Stunde mehrerer Lehrkräfte (Kopplung, Konferenz) nennt weiter alle Kolleg*innen
            // Fachänderung im Plan der ursprünglichen (abwesenden bzw. ersetzten) Lehrkraft: ihre Stunde entfällt (rot, bisheriges Fach) – die
            // neue Stunde mit dem neuen Fach gehört nicht in ihren Plan
            if (typ == Elementtyp.Lehrer && k.Status == "abwesend" && k.LehrerAbwesend && !k.Bereitschaft && Fachwechsel(s, k with { Status = "geaendert" }, typ, kurz) is { } entfallen)
            {
                einzel.Add(entfallen);
                continue;
            }
            if (typ == Elementtyp.Lehrer && k.Status == "abwesend" && k.LehrerAbwesend && !k.Bereitschaft) k = MitKollegen(k, r);
            // Fachänderung mit Raumwechsel im Plan des bisherigen Raums: die ursprüngliche Stunde entfällt hier (rot, bisheriges Fach) – die
            // neue Stunde mit dem neuen Fach findet im neuen Raum statt und gehört nicht in diesen Plan (offen wie nicht offen)
            if (typ == Elementtyp.Raum && k.Status == "abwesend" && !k.Bereitschaft && Fachwechsel(s, k with { Status = "geaendert" }, typ, kurz) is { } raumEntfall)
            {
                einzel.Add(raumEntfall);
                continue;
            }
            if (r.Status == "vorgemerkt") vorgemerkt.Add((r, k));
            else
            {
                // Fachänderung wie in der Vorlage: die neue Stunde ist eine zusätzliche Unterrichtsstunde (Badge, Lehrkräfte als „+“,
                // nur von Hand eingegebener Vertretungstext), daneben die ursprüngliche Stunde als Entfall
                // Die neue Stunde ist in jedem Plan eine Zusatzstunde (Klassen-, Lehrer-, Raumplan und Tagesansichten) – auch dort, wo die
                // ursprüngliche Stunde nicht stand (z. B. Raumplan des neuen Raums): nur die Entfallkarte hängt vom Element ab
                var fachwechsel = IstFachwechsel(k);
                var alt = fachwechsel ? Fachwechsel(s, k, typ, kurz) : null;
                if (fachwechsel) k = k with { Zusaetzlich = true, Lehrer = ZusatzLehrer(k.Lehrer.Where(w => w.K.Length > 0).Select(w => new Wert(w.K))), Text = ZusatzText(k.Text, k.Art) };
                // Ursprung einer Verlegung mit neuem Fach (in UntPlan im freien Platz das Fach geändert): verlegt ist die ursprüngliche
                // Stunde (sie liegt am Ziel), die neue Stunde ist eine Zusatzstunde – Symbole „+“ und Änderung statt des Verlegungssymbols
                if (fachwechsel && k.Verlegung == "von")
                    k = k with { VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null, VerlegungNach = null };
                // Fach und Schülergruppe gehören zu einem anderen Unterricht der Klasse: zusätzliche Stunde dieses Unterrichts
                if (fachwechsel && r.Schuelergruppe.Length > 0 && UnterrichtZuGruppe(s, k.Fach, r.Schuelergruppe, k.Klassen.Select(w => w.K), k.Unterricht) is int anderer)
                    k = k with { Unterricht = anderer };
                einzel.Add(k);
                if (alt is not null) einzel.Add(alt);
            }
        }
        // zum Löschen vorgemerkte Prüfungen (auch der alte Termin einer verlegten Prüfung) ausblenden – vor dem Auflegen vorgemerkter
        // Prüfungen, damit der wieder reguläre Unterricht die neue Prüfung aufnehmen kann
        einzel = LoeschungenAnwenden(einzel, loeschungen, typ, kurz);
        // Vorgemerkte Klausuren und Raumbuchungen zu einer Unterrichtsstunde direkt auf die Stundenkarte legen.
        // Raumbuchung zu einem Unterricht (Stundendetails: Ersetzen, Löschen, zusätzlicher Raum) = reine Raumänderung:
        // nur die Räume ändern sich (alt → neu), kein Vertretungstext, kein zusätzlicher Eintrag im Stundenplan.
        foreach (var (r, k) in vorgemerkt)
        {
            List<Wert> AufsichtWerte(IEnumerable<string> liste) => liste.Where(l => l.Length > 0)
                .Select(l => AufsichtFehlt(l, r.Stunde) ? new Wert("", l, true) : new Wert(l)).ToList();
            var raumbuchung = r.Art != "Klausur";
            int i;
            if (raumbuchung && r.Unterricht is int uz)
            {
                RaumaenderungAuflegen(s, d, typ, kurz, r, uz, roh, einzel, zeiten);
                continue;
            }
            var fremd = false;
            {
                // (Lehrerplan einer abwesenden Aufsicht – krank bzw. auf einer Veranstaltung: ihre eigene Stunde „Lehrkraft abwesend“ wird zur
                // Prüfung mit offener bzw. vertretener Aufsicht, wie nach der Übernahme in UntPlan – keine zweite Karte daneben)
                bool Passt(Karte x) => x.Von == r.Stunde && x.Unterricht.HasValue && x.Klassen.Any(w => Enthaelt(r.Klassen, w.K))
                    && (x.Status is not ("entfall" or "abwesend") || (!raumbuchung && x.Status == "abwesend" && x.LehrerAbwesend && !x.Bereitschaft
                        && x.Lehrer.Any(w => w.Alt is { Length: > 0 } a && Enthaelt(r.Lehrer, a))));
                // paralleler Unterricht der Klasse (Kurse, Gruppen): bevorzugt die Stunde der Aufsicht – wie nach der Übernahme in UntPlan
                // (auch als bisherige Lehrkraft einer offenen bzw. vertretenen Stunde)
                i = r.Klassen.Count == 0 ? -1 : einzel.FindIndex(x => Passt(x) && x.Lehrer.Any(w => Enthaelt(r.Lehrer, w.K) || (w.Alt is { Length: > 0 } a && Enthaelt(r.Lehrer, a))));
                if (i < 0 && r.Klassen.Count > 0)
                {
                    i = einzel.FindIndex(Passt);
                    // Stunde ohne Aufsicht darunter (Prüfung einer anderen Lehrkraft bzw. weitere Stunde einer längeren Prüfung): nach der Übernahme
                    // entfällt dieser Unterricht, die Aufsicht führt die Prüfung – auf der Karte steht die Aufsicht, nicht die Lehrkraft der Stunde
                    // (außer in einer Kopplung, in der die Aufsicht eine andere Zeile hat: dort bleibt die Lehrkraft bei ihrer Klasse)
                    fremd = i >= 0 && !raumbuchung && r.Lehrer.Count > 0 && !AufsichtImUnterricht(roh, r, einzel[i].Unterricht);
                }
            }
            // Raumplan eines Raums, in dem die vorgemerkte Prüfung nicht stattfindet (nur der bisherige Raum der Stunde)
            var anderswo = !raumbuchung && typ == Elementtyp.Raum && !Enthaelt(r.Raeume, kurz);
            if (i < 0)
            {
                if (anderswo) continue;
                // reine Raumbuchung ohne Unterricht: nur im Raumplan, kein zusätzlicher Eintrag im eigenen Stundenplan.
                // Vorgemerkte Prüfung ohne Stunde darunter (z. B. Raumplan des Prüfungsraums): gleich als gelbe Prüfungskarte – mit dem Fach der
                // Stunde der Klasse (bevorzugt der Aufsicht) wie eine übernommene Prüfung
                if (!raumbuchung) einzel.Add(VorgemerktePruefungMitFach(s, k with { Status = "klausur", Art = "Klausur", Vormerkung = true, PruefungBeschreibung = r.Beschreibung,
                    Lehrer = AufsichtWerte(k.Lehrer.Select(w => w.K)) }, r, roh));
                else if (typ == Elementtyp.Raum) einzel.Add(k);
                continue;
            }
            var ziel = einzel[i];
            if (!raumbuchung)
            {
                // Raum der Prüfung: unverändert, wenn die Stunde (bzw. eine Zeile ihrer Kopplung) ohnehin dort stattfindet – sonst Änderung vom
                // bisherigen Raum; nie „+“ nur deshalb, weil die Zeile keinen eigenen Raum hat
                var kr = r.Raeume.Count == 0 ? ziel.Raeume : PruefungsRaeume(ziel, r.Raeume.Select(x => new Wert(x)), roh);
                List<Wert> Lehrer(Karte x) => fremd ? AufsichtWerte(r.Lehrer) : x.Lehrer;
                var pk = einzel[i] = ziel with { Status = "klausur", Art = "Klausur", Vormerkung = true, PruefungBeschreibung = r.Beschreibung, Text = r.Text, Raeume = kr, Lehrer = Lehrer(ziel),
                    LehrerAbwesend = false };
                // übriger Unterricht der Klasse in dieser Stunde ohne Aufsicht: entfällt nach der Übernahme ebenfalls (genau ein Prüfungsblock)
                if (fremd && typ == Elementtyp.Klasse)
                {
                    einzel.RemoveAll(x => !ReferenceEquals(x, pk) && x.Von == r.Stunde && x.Unterricht.HasValue && x.Unterricht != ziel.Unterricht
                        && x.Status is not ("entfall" or "abwesend" or "klausur") && x.Klassen.Any(w => Enthaelt(r.Klassen, w.K)));
                    i = einzel.FindIndex(x => ReferenceEquals(x, pk));
                }
                // Kopplung: die übrigen Zeilen desselben Unterrichts zur selben Zeit gehören zur Prüfung (keine davon „abgegeben“) – außer Zeilen
                // anderer Lehrkräfte, wenn eine Aufsicht im Unterricht eine Zeile hat: sie bleiben eigene Blöcke neben der Prüfung
                for (var j = 0; j < einzel.Count; j++)
                    if (j != i && einzel[j].Unterricht == ziel.Unterricht && einzel[j].Von == ziel.Von && einzel[j].Status != "klausur" && KarteZurPruefung(einzel[j], r.Lehrer, roh))
                        einzel[j] = einzel[j] with { Status = "klausur", Art = "Klausur", Vormerkung = true, PruefungBeschreibung = r.Beschreibung, Text = r.Text,
                            Raeume = r.Raeume.Count == 0 ? einzel[j].Raeume : kr, Lehrer = Lehrer(einzel[j]) };
                // Raumplan des bisherigen Raums: die Stunde findet als Prüfung woanders statt – wie nach der Übernahme erscheint sie hier nicht mehr
                if (anderswo)
                    einzel.RemoveAll(x => x.Vormerkung && x.Status == "klausur" && x.Unterricht == ziel.Unterricht && x.Von == ziel.Von && !x.Raeume.Any(w => Ci.Equals(w.K, kurz)));
                continue;
            }
            var raeume = RaeumeNachBuchung(ziel.Raeume, r.Raeume);
            // nur die Räume ändern sich (alt → neu): Status, Art und Text der Stunde bleiben – keine Vertretung
            var status = ziel.Status;
            // Raumplan des bisherigen Raums: die Stunde findet woanders statt
            if (typ == Elementtyp.Raum && !raeume.Any(w => Ci.Equals(w.K, kurz))) status = "abwesend";
            einzel[i] = ziel with { Status = status, Raeume = raeume };
        }
        // Lehrerplan: Unterricht, der wegen einer vorgemerkten Prüfung einer anderen Lehrkraft entfällt (wie nach der Übernahme in UntPlan)
        if (typ == Elementtyp.Lehrer) VorgemerktEntfall(einzel, roh, kurz);
        einzel = PruefungStattEntfall(PruefungenZusammenfuehren(einzel, loeschungen, typ, kurz, roh), roh);
        // Lehrerplan: Zeilen von Kolleg*innen derselben Kopplung (nur für die gemeinsame Karte im Plan) stehen hier nicht mehr, wenn die
        // Lehrkraft selbst bzw. die Kollegin zu dieser Zeit in einer Prüfung ist – Prüfung und übriger Unterricht sind getrennte Blöcke
        if (typ == Elementtyp.Lehrer)
        {
            bool InPruefung(string l, int von, int bis) => roh.Any(p => p.Unterricht is null && p.Stunde >= von && p.Stunde <= bis && p.Status != "entfall" && p.Art != "KlausurLoeschen"
                && (p.Klausur.HasValue || Ci.Equals(p.Art, "Klausur") || (p.Vertretung is int pv && s.Vertretungen.TryGetValue(pv, out var pw) && IstKlausur(pw.Art)))
                && Enthaelt(p.Lehrer, l));
            einzel.RemoveAll(x => x.Unterricht.HasValue && x.Status != "klausur" && !x.Lehrer.Any(w => Ci.Equals(w.K, kurz) || Ci.Equals(w.Alt, kurz))
                && (einzel.Any(p => p.Status == "klausur" && p.Unterricht == x.Unterricht && p.Von <= x.Bis && p.Bis >= x.Von && p.Lehrer.Any(w => Ci.Equals(w.K, kurz)))
                    || x.Lehrer.Any(w => w.K.Length > 0 && InPruefung(w.K, x.Von, x.Bis))));
        }
        einzel = PruefungenBenennen(s, d, einzel, roh);
        // Lehrerplan: Prüfung, die genau einen Unterricht ersetzt (z. B. Aufsicht als Vertretung der kranken Lehrkraft) – Unterricht der Stunde
        // wie im Klassenplan, damit die Aufsicht Details und Klassenbuch der Stunde öffnen und eintragen kann
        if (typ == Elementtyp.Lehrer) einzel = einzel.Select(k => MitErsetztemUnterricht(k, roh)).ToList();
        // Raumplan: Stunden, die aus diesem Raum genommen wurden (Raumänderung bzw. Raumbuchung weg, Prüfung in einem anderen Raum),
        // erscheinen hier gar nicht mehr – weder als Entfall noch als „findet woanders statt“
        if (typ == Elementtyp.Raum) einzel.RemoveAll(k => AusRaumGenommen(k, kurz));
        // Teilnahmen mehrerer Lehrkräfte an derselben Veranstaltung: eine Karte mit allen Beteiligten
        // (zwei verschiedene Veranstaltungen mit gleichem Titel zur selben Zeit bleiben getrennt: Schlüssel ist die Veranstaltung selbst)
        var veranstaltungen = einzel.Where(k => k.Status == "veranstaltung").GroupBy(k => (k.Von, k.Text, k.VeranstaltungId))
            .Select(g => g.First() with
            {
                Klassen = g.SelectMany(k => k.Klassen).DistinctBy(w => w.K.ToLowerInvariant()).ToList(),
                // ohne Lehrkräfte kein Platzhalter („---“)
                // Jede Lehrkraft je Rolle einmal: vertritt eine Teilnehmerin zusätzlich eine abwesende Kollegin, steht sie schlicht UND als
                // Vertretung da; abwesende Lehrkräfte (ohne Kürzel) je Person einmal
                Lehrer = LehrerEinmal(g.SelectMany(k => k.Lehrer).Where(w => !IstPlatzhalter(w.K) && (w.K.Length > 0 || (!string.IsNullOrEmpty(w.Alt) && !IstPlatzhalter(w.Alt)))))
                    .DistinctBy(w => w.K.Length > 0 ? "\u0001" + w.K.ToLowerInvariant() + "\u0001" + (w.Alt ?? "").ToLowerInvariant() : (w.Alt ?? "").ToLowerInvariant()).ToList(),
                Raeume = g.SelectMany(k => k.Raeume).DistinctBy(w => w.K.ToLowerInvariant()).ToList(),
            }).ToList();
        einzel = einzel.Where(k => k.Status != "veranstaltung").Concat(veranstaltungen.Select(k => RaeumeHinzugefuegt(MitTermin(s, d, k, l => Abwesend(l, k.Von))))).ToList();
        // Veranstaltung der Klassen erst nach dem Zusammenfassen der Kopplungen: entfällt nur, wenn alle Klassen der gemeinsamen Karte teilnehmen
        // Klassenabwesenheit je Stunde vor dem Zusammenfassen zu Blöcken: deckt die Absenz nur einen Teil eines Blocks, wird nur dieser Teil markiert
        // Zusatzstunden: Vertretungen erst jetzt (nach dem Zusammenfassen) auflösen – siehe ZusatzLehrer
        var gekoppelt = Kopplungen(TeilentfallInKopplung(einzel)).Where(k => !k.NurKopplung).Select(k => k.Zusaetzlich && k.Status == "geaendert" && k.Verlegung is null
            && k.Lehrer.Any(w => w.K.Length > 0 && !string.IsNullOrEmpty(w.Alt)) ? k with { Lehrer = ZusatzLehrer(k.Lehrer) } : k).ToList();
        // erst nach ZusatzPruefen steht fest, welche Karten Zusatzstunden sind – deren Räume gelten dann als hinzugefügt („+B003“)
        return ZusatzRaeume(ZusatzPruefen(Zusammenfassen(KlassenAbwesenheit(s, d, KlassenVeranstaltung(s, d, gekoppelt), typ, kurz), zeiten))).Select(LabelVorne)
            .Select(KlassenbuchSchluesselSetzen).ToList();
    }

    /// <summary>
    /// Stunde ohne Unterricht aus UntPlan, die trotzdem ein Klassenbuch (Lehrstoff, Anwesenheitskontrolle) bekommt: zusätzliche
    /// Unterrichtsstunde (Status „geaendert“, z. B. Sondereinsatz), zusätzlicher Unterricht aus dem Buchungsmodul (Status „buchung“, Art
    /// „… Zusätzlicher Unterricht“) bzw. Veranstaltung oder Aktivität (Status „veranstaltung“) – jeweils nur mit mindestens einer Klasse und
    /// mindestens einer Lehrkraft in dieser Stunde. Veranstaltungen ohne Klassen bzw. ohne Lehrkraft, Raumbuchungen, Prüfungen, Entfall und
    /// Vormerkungen nie.
    /// </summary>
    public static bool ZusatzMitKlassenbuch(Karte k)
    {
        if (k.Unterricht.HasValue || k.Klausur.HasValue || k.Bereitschaft) return false;
        if (!k.Klassen.Any(w => w.K.Length > 0) || !k.Lehrer.Any(w => w.K.Length > 0 && !IstPlatzhalter(w.K))) return false;
        return k.Status switch
        {
            "geaendert" => true,
            "buchung" => k.Art.Contains("Zusätzlicher Unterricht", StringComparison.OrdinalIgnoreCase),
            "veranstaltung" => true,
            _ => false,
        };
    }

    /// <summary>
    /// Schlüssel im Klassenbuch für eine Stunde ohne Unterricht (siehe <see cref="ZusatzMitKlassenbuch"/>): aus Fach und Klassen der Stunde
    /// abgeleitet, damit er in jedem Plan (Klassen-, Lehrer-, Raumplan, Apps) gleich ist und auch nach der Übernahme einer Buchung in UntPlan
    /// (dann als Sondereinsatz im Paket) erhalten bleibt. Zusammen mit Datum, Blockbeginn und Lehrkraft ist der Eintrag eindeutig.
    /// Immer negativ (−1 … −1 073 741 824): Unterrichte aus UntPlan sind positiv, reguläre Stunden derselben Zeit mischen sich nie mit ihm.
    /// </summary>
    public static int KlassenbuchSchluesselVon(string fach, IEnumerable<string> klassen)
    {
        var text = (fach ?? "").Trim().ToLowerInvariant() + "|" + string.Join(",", klassen.Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0)
            .Distinct().OrderBy(x => x, StringComparer.Ordinal));
        // FNV-1a (32 Bit): stabil über Programmstarts und Plattformen (string.GetHashCode ist zufällig je Prozess)
        uint h = 2166136261;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(text)) { h ^= b; h *= 16777619; }
        return -(int)(h & 0x3FFFFFFF) - 1;
    }

    /// <summary>Setzt <see cref="Karte.KlassenbuchSchluessel"/> an Stunden ohne Unterricht mit Klassenbuch (siehe <see cref="ZusatzMitKlassenbuch"/>).</summary>
    public static Karte KlassenbuchSchluesselSetzen(Karte k) => !ZusatzMitKlassenbuch(k) ? k.KlassenbuchSchluessel is null ? k : k with { KlassenbuchSchluessel = null }
        : k with { KlassenbuchSchluessel = KlassenbuchSchluesselVon(k.Fach, k.Klassen.Select(w => w.K)) };

    /// <summary>Ist der Unterricht ein Schlüssel einer Stunde ohne Unterricht (siehe <see cref="Karte.KlassenbuchSchluessel"/>)?</summary>
    public static bool IstKlassenbuchSchluessel(int unterricht) => unterricht < 0;

    /// <summary>Räume mit Label (geändert, hinzugekommen, entfernt) stehen vorne – wie in der Vorlage („[A103], C103“); sonst bleibt die Reihenfolge.</summary>
    internal static Karte LabelVorne(Karte k)
    {
        static bool Label(Wert w) => !string.IsNullOrEmpty(w.Alt) || (w.Neu && w.K.Length > 0);
        static List<Wert> Vorne(List<Wert> l) => l.Count < 2 || !l.Any(Label) ? l : l.Where(Label).Concat(l.Where(w => !Label(w))).ToList();
        return k with { Raeume = Vorne(k.Raeume) };
    }

    /// <summary>
    /// Kopplung mit einem gemeinsamen Raum (im Stundenplan steht EIN Raum für mehrere Zeilen): UntPlan ordnet den Raum nur der ersten Zeile zu,
    /// eine Raumänderung bzw. Raumsperre (offene Raumvertretung „???“) steht daher nur an dieser Zeile. Die übrigen Zeilen derselben Stunde ohne
    /// eigene Änderung, deren Raum fehlt bzw. der bisherige Raum ist, ziehen mit: gleicher (neuer bzw. offener) Raum, die Raumänderung als Label
    /// wie bei einer Einzelstunde – ihre Lehrkraft, ihr Fach und ihre Klassen bleiben (die Raumänderung wird für sie ohne Lehrer- und
    /// Fachangaben übernommen). Ergebnis: Zeilen und je übernommener Zeile die Raumänderung.
    /// </summary>
    /// <summary>Steht im Stundenplan für diesen Unterricht zu dieser Stunde ein gemeinsamer Raum (weniger Räume als Zeilen)?</summary>
    private bool GemeinsamerRaum(Stand s, DateOnly d, int unterricht, int stunde)
    {
        var periode = s.Paket.Perioden.Where(p => DateOnly.TryParse(p.Von, out var v) && v <= d && (!DateOnly.TryParse(p.Bis, out var b) || d <= b))
            .OrderByDescending(p => DateOnly.Parse(p.Von)).FirstOrDefault();
        var u = periode?.Unterricht.FirstOrDefault(x => x.Id == unterricht);
        var ps = periode?.Stundenplan.FirstOrDefault(p => p.Unterricht == unterricht && p.Tag == TagIndex(d) && p.Stunde == stunde);
        return u != null && ps != null && u.Zeilen.Count > 1 && ps.Raeume.Count != u.Zeilen.Count;
    }

    internal List<Rohstunde> RaumaenderungAufKopplung(Stand s, DateOnly d, List<Rohstunde> roh, out Dictionary<Rohstunde, WebVertretung> raumVertretung)
    {
        raumVertretung = new Dictionary<Rohstunde, WebVertretung>(ReferenceEqualityComparer.Instance);
        if (!roh.Any(r => r.Unterricht.HasValue && r.Status is "vertreten" or "offen")) return roh;
        var res = roh.ToList();
        foreach (var x in roh)
        {
            if (x.Unterricht is not int u || x.Status is not ("vertreten" or "offen") || x.Vertretung is not int vid || !s.Vertretungen.TryGetValue(vid, out var v)) continue;
            // Raumänderung nur dieser Zeile (Teil der Kopplung): die übrigen Zeilen bleiben in ihrem Raum
            if (v.NurZeile) continue;
            var alt = RaumListe(v.Raum).Where(r => r != "???").ToHashSet(Ci);
            var neu = RaumListe(v.NeuerRaum).ToHashSet(Ci);
            if (alt.Count == 0 || neu.Count == 0 || alt.SetEquals(neu)) continue;
            for (var i = 0; i < res.Count; i++)
            {
                var y = res[i];
                if (ReferenceEquals(y, x) || y.Stunde != x.Stunde || y.Unterricht != u || y.Status != "regulaer" || y.Vertretung.HasValue || y.Klausur.HasValue
                    || raumVertretung.ContainsKey(y)) continue;
                var yr = y.Raeume.SelectMany(RaumListe).Where(r => r.Length > 0).ToHashSet(Ci);
                // eigener Raum der Zeile (Raum je Zeile im Stundenplan): die Zeile bleibt, wo sie ist – nur der gemeinsame Raum zieht mit
                if ((yr.Count > 0 && !yr.SetEquals(alt)) || !GemeinsamerRaum(s, d, u, x.Stunde)) continue;
                var lehrer = y.Lehrer.FirstOrDefault(l => l.Length > 0) ?? "";
                var z = y with { Status = "vertreten", Raeume = x.Raeume.ToList() };
                res[i] = z;
                raumVertretung[z] = v with { Lehrer = lehrer, Vertreter = lehrer, Fach = "", NeuesFach = "", Nach = "", VertrVon = "", Klassen = y.Klassen.ToList() };
            }
        }
        return res;
    }

    /// <summary>
    /// Vorgemerkte Raumänderung eines Unterrichts (aus den Stundendetails, noch nicht von UntPlan übernommen) auf die Karten legen. Die Meldung
    /// enthält die vollständige neue Raumliste des Unterrichts zu dieser Stunde – bei Kopplungen bzw. Stunden mehrerer Klassen gilt sie für
    /// JEDEN Block des Unterrichts: Blöcke, deren Raum ersetzt bzw. entfernt wird, bekommen den neuen Raum als Label (alt → neu, wie bei einer
    /// Einzelstunde); Blöcke, deren Räume bleiben (andere Gruppe in eigenem Raum), bleiben unverändert. Nur hinzugefügte Räume gelten für alle
    /// Blöcke. Status, Art und Text bleiben (keine Vertretung). Raumplan des neuen Raums: alle Zeilen des Unterrichts, die jetzt dort stattfinden;
    /// Raumplan des bisherigen Raums: die Stunde findet woanders statt („abwesend“, wird dort ausgeblendet).
    /// </summary>
    private void RaumaenderungAuflegen(Stand s, DateOnly d, string typ, string kurz, Rohstunde r, int uz, List<Rohstunde> roh, List<Karte> einzel,
        Dictionary<int, WebStundenzeit> zeiten)
    {
        // Raumänderung nur eines Teils der Kopplung (Fach der Meldung, z. B. nur E neben MPT): nur die Zeilen und Karten dieses Fachs
        bool ImTeil(string fach) => r.Fach.Length == 0 || Ci.Equals(fach, r.Fach);
        bool Laeuft(Karte x) => x.Unterricht == uz && r.Stunde >= x.Von && r.Stunde <= x.Bis && x.Status is not ("entfall" or "abwesend") && ImTeil(x.Fach);
        var zeilen = roh.Where(x => x.Unterricht == uz && x.Stunde == r.Stunde && x.Status is not ("entfall" or "vorgemerkt") && x.Art != "KlausurLoeschen" && ImTeil(x.Fach)).ToList();
        var ziele = einzel.Select((x, j) => (x, j)).Where(t => Laeuft(t.x)).Select(t => t.j).ToList();
        // Raumplan des neuen Raums: die hierher verlegte Stunde anzeigen (alle Zeilen; wer nicht hierher kommt, fällt unten wieder heraus)
        if (ziele.Count == 0 && typ == Elementtyp.Raum && Enthaelt(r.Raeume, kurz))
            foreach (var basis in zeilen)
            {
                WebVertretung? bv = basis.Vertretung is int bid && s.Vertretungen.TryGetValue(bid, out var bx) ? bx : null;
                einzel.Add(KarteBauen(s, d, typ, kurz, basis, bv, zeiten));
                ziele.Add(einzel.Count - 1);
            }
        if (ziele.Count == 0) return;
        var neu = r.Raeume.SelectMany(RaumListe).Where(x => x.Length > 0).Distinct(Ci).ToList();
        // Räume aller Zeilen des Unterrichts jetzt (auch der Blöcke, die in diesem Plan nicht stehen)
        var jetzt = zeilen.SelectMany(x => x.Raeume.SelectMany(RaumListe)).Concat(ziele.SelectMany(j => einzel[j].Raeume.Select(w => w.K)))
            .Where(x => x.Length > 0 && x != "???").ToHashSet(Ci);
        var hinzu = neu.Where(x => !jetzt.Contains(x)).ToList();
        // betroffene Blöcke: ein Raum fällt weg (bzw. Block ohne Raum); sonst – nur Räume hinzugefügt – alle Blöcke
        // (über alle Zeilen des Unterrichts – auch die Blöcke, die in diesem Plan nicht stehen)
        var betroffen = ziele.Where(j => einzel[j].Raeume.Count(w => w.K.Length > 0) == 0 || einzel[j].Raeume.Any(w => w.K.Length > 0 && !Enthaelt(neu, w.K))).ToList();
        var irgendwoWeg = zeilen.Any(x => x.Raeume.Count == 0 || x.Raeume.SelectMany(RaumListe).Any(y => y.Length > 0 && !Enthaelt(neu, y)));
        if (betroffen.Count == 0 && !irgendwoWeg) betroffen = ziele;
        foreach (var j in betroffen)
        {
            var ziel = einzel[j];
            var liste = ziel.Raeume.Select(w => w.K).Where(x => x.Length > 0 && Enthaelt(neu, x)).Concat(hinzu).Distinct(Ci).ToList();
            var raeume = RaeumeNachBuchung(ziel.Raeume, liste);
            // nur die Räume ändern sich (alt → neu): Art und Text der Stunde bleiben – keine Vertretung; eine sonst reguläre Stunde
            // wird wie jede Raumänderung zur grünen Änderungskarte
            var status = ziel.Status == "regulaer" && raeume.Any(w => w.Neu) ? "geaendert" : ziel.Status;
            if (typ == Elementtyp.Raum && !raeume.Any(w => Ci.Equals(w.K, kurz))) status = "abwesend";
            einzel[j] = ziel with { Status = status, Raeume = raeume };
        }
        // Raumplan: aus der Meldung gebaute Blöcke, die nicht in diesen Raum kommen
        if (typ == Elementtyp.Raum)
            foreach (var j in ziele.Except(betroffen).OrderByDescending(j => j))
                if (!einzel[j].Raeume.Any(w => Ci.Equals(w.K, kurz))) einzel[j] = einzel[j] with { Status = "abwesend" };
    }

    /// <summary>
    /// Symbole bereinigen (letzter Schritt der Karten eines Elements):
    /// <list type="bullet">
    /// <item>Zusatzstunde („+“) nur, wenn das Element zur selben Zeit keine reguläre Stunde hat (auch nicht entfallen bzw. abgegeben): ein
    ///   zusätzlicher Unterricht anstelle einer Stunde ist eine Änderung, keine zusätzliche Stunde. Ausnahme Sondereinsatz: er trägt immer
    ///   „+“ (auch anstelle einer Stunde) – nur nicht als Entfall bzw. abgegebene Stunde.</item>
    /// <item>Ohne Verlegung keine Angaben zu Ursprung und Ziel.</item>
    /// </list>
    /// </summary>
    internal static List<Karte> ZusatzPruefen(List<Karte> karten)
    {
        static bool Regulaer(Karte x) => x.Unterricht.HasValue && !x.Zusaetzlich && x.Verlegung != "nach" && x.Status is not ("vorgemerkt" or "veranstaltung" or "buchung");
        return karten.Select(k =>
        {
            var sonder = Karte.IstSondereinsatzArt(k.Art);
            if (k.Zusaetzlich && (sonder ? k.Status is "entfall" or "abwesend"
                    : karten.Any(x => !ReferenceEquals(x, k) && x.Datum == k.Datum && x.Von <= k.Bis && x.Bis >= k.Von && Regulaer(x))))
                k = k with { Zusaetzlich = false };
            if (k.Verlegung is null && (k.VerlegungVon != null || k.VerlegungNach != null)) k = k with { VerlegungVon = null, VerlegungNach = null };
            return k;
        }).ToList();
    }

    /// <summary>
    /// Prüfungskarten in allen Plänen gleich: Name der Prüfung aus den Terminen (ohne freie Angaben wie Prüfungsart, Notenschema,
    /// Teilnehmende), und eine Prüfung ohne Unterrichtsstunde darunter (z. B. im Raumplan des Prüfungsraums oder im Plan der Aufsicht)
    /// bekommt das Fach des Unterrichts, an dessen Stelle sie stattfindet (wenn eindeutig) – wie die Karte im Klassenplan.
    /// </summary>
    private static Karte MitErsetztemUnterricht(Karte k, IReadOnlyList<Rohstunde> roh)
    {
        if (k.Status != "klausur" || k.Unterricht.HasValue || k.Vormerkung || k.Klausur is not int kid) return k;
        var ersetzt = roh.Where(r => r.Klausur == kid && r.Unterricht.HasValue && r.Status == "entfall" && r.Stunde >= k.Von && r.Stunde <= k.Bis
                && r.Klassen.Any(c => k.Klassen.Any(w => Ci.Equals(w.K, c))))
            .Select(r => r.Unterricht!.Value).Distinct().ToList();
        return ersetzt.Count == 1 ? k with { Unterricht = ersetzt[0] } : k;
    }

    internal static List<Karte> PruefungenBenennen(Stand s, DateOnly d, List<Karte> einzel, IReadOnlyList<Rohstunde> roh)
    {
        // ältere Pakete: Kennzeichnungen des Desktops („Klausuraufsicht“ am eigenen Unterricht der Aufsicht, „Klausur Name“ am wegen der
        // Prüfung entfallenen Unterricht) sind kein Vertretungstext – die Prüfung erscheint über ihre eigenen Daten
        einzel = einzel.Select(k => k.Status != "klausur" && IstPruefungsKennzeichnung(k) ? k with { Text = "" } : k).ToList();
        if (!einzel.Any(k => k.Status == "klausur")) return einzel;
        var iso = Iso(d);
        var termine = s.Paket.Termine.Where(t => t.Art == "klausur" && t.Von == iso).ToList();
        WebTermin? Termin(Karte k)
        {
            var text = OhneAufsichtsHinweis(k.Text).Trim();
            return (k.Klausur is int kid ? termine.FirstOrDefault(x => x.Id == kid) : null)
                   ?? termine.Where(x => x.StundeVon <= k.Bis && Math.Max(x.StundeVon, x.StundeBis) >= k.Von && x.Titel.Trim().Length > 0
                                         && (x.Klassen.Count == 0 || k.Klassen.Any(w => Enthaelt(x.Klassen, w.K)))
                                         && (text.Length == 0 || text.Equals(x.Titel.Trim(), StringComparison.OrdinalIgnoreCase) || text.StartsWith(x.Titel.Trim() + " ", StringComparison.OrdinalIgnoreCase)))
                       .OrderByDescending(x => x.Titel.Length).FirstOrDefault();
        }
        return einzel.Select(k =>
        {
            if (k.Status != "klausur") return k;
            if (k.Unterricht is null && k.Fach.Length == 0 && k.Klausur is int id)
            {
                var faecher = roh.Where(r => r.Klausur == id && r.Unterricht.HasValue && r.Fach.Length > 0 && r.Stunde >= k.Von && r.Stunde <= k.Bis)
                    .Select(r => r.Fach).Distinct(Ci).ToList();
                // keine Stunde mit dieser Prüfung verknüpft: die schon entfallende Stunde der Aufsicht (siehe PruefungStattEntfall)
                if (faecher.Count == 0)
                    faecher = roh.Where(r => r.Unterricht.HasValue && r.Status == "entfall" && r.Fach.Length > 0 && r.Stunde >= k.Von && r.Stunde <= k.Bis
                            && r.Klassen.Any(c => k.Klassen.Any(w => Ci.Equals(w.K, c))) && r.Lehrer.Any(l => k.Lehrer.Any(w => Ci.Equals(w.K, l) || Ci.Equals(w.Alt, l))))
                        .Select(r => r.Fach).Distinct(Ci).ToList();
                if (faecher.Count == 1)
                {
                    s.Faecher.TryGetValue(faecher[0], out var f);
                    k = k with { Fach = faecher[0], FachName = f?.Name ?? faecher[0], Farbe = f?.Farbe ?? k.Farbe };
                }
            }
            var t = Termin(k);
            var text = OhneAufsichtsHinweis(k.Text).Trim();
            // noch nicht übernommene Prüfung aus UntPlanWeb: Name und Angaben aus der Eintragung, genau wie bei einer übernommenen Prüfung
            if (t is null && k.Vormerkung)
                return k with { Pruefung = text, PruefungDetails = Pruefungsbezeichnung(text, k.PruefungBeschreibung),
                    PruefungBeschreibung = Pruefungsbeschreibung(text, k.PruefungBeschreibung), Text = "" };
            if (t is null) return k with { Pruefung = text, PruefungDetails = text };
            // Name und Angaben der Prüfung stehen in der Prüfung; der Text der Karte ist nur ein vom Planer eingegebener Vertretungstext
            var titel = t.Titel.Trim();
            var automatisch = text.Length == 0 || text.Equals(titel, StringComparison.OrdinalIgnoreCase) || text.StartsWith(titel + " ", StringComparison.OrdinalIgnoreCase)
                              || text.Equals(t.Text.Trim(), StringComparison.OrdinalIgnoreCase) || text.Equals(Pruefungsbezeichnung(titel, t.Text), StringComparison.OrdinalIgnoreCase);
            var angaben = t.Text.Trim().Length > 0 ? t.Text : automatisch && text.StartsWith(titel + " ", StringComparison.OrdinalIgnoreCase) ? text[titel.Length..] : "";
            return k with { Pruefung = titel, PruefungDetails = Pruefungsbezeichnung(titel, angaben), PruefungBeschreibung = Pruefungsbeschreibung(titel, angaben),
                Text = automatisch ? "" : k.Text };
        }).ToList();
    }

    /// <summary>Beschreibung einer Prüfung: ihre Angaben ohne vorangestellten Namen („MB: Formatierungen“ mit Name „MB“ ergibt „Formatierungen“).</summary>
    public static string Pruefungsbeschreibung(string titel, string? angaben)
    {
        titel = titel.Trim();
        var rest = OhneAufsichtsHinweis(angaben ?? "").Trim();
        if (titel.Length > 0 && rest.StartsWith(titel, StringComparison.OrdinalIgnoreCase)
            && (rest.Length == titel.Length || rest[titel.Length] is ' ' or ':'))
            rest = rest[titel.Length..].TrimStart(' ', ':').Trim();
        return rest;
    }

    /// <summary>
    /// Bezeichnung einer Prüfung aus Name und Angaben, „Klausur“ (bzw. die Prüfungsart) dabei nur einmal: „Klausur FB“ und
    /// „Klausur: Fachbez. Unterricht“ ergeben „Klausur FB Fachbez. Unterricht“.
    /// </summary>
    public static string Pruefungsbezeichnung(string titel, string? angaben)
    {
        titel = titel.Trim();
        var rest = OhneAufsichtsHinweis(angaben ?? "").Trim();
        if (rest.Length == 0) return titel;
        if (titel.Length == 0) return rest;
        if (rest.StartsWith(titel, StringComparison.OrdinalIgnoreCase)) return rest;
        var doppelpunkt = rest.IndexOf(':');
        if (doppelpunkt > 0 && titel.Contains(rest[..doppelpunkt].Trim(), StringComparison.OrdinalIgnoreCase)) rest = rest[(doppelpunkt + 1)..].Trim();
        else if (rest.Split(' ', 2) is [var erstes, var uebrig] && titel.Split(' ').Contains(erstes, Ci)) rest = uebrig.Trim();
        return rest.Length == 0 ? titel : $"{titel} {rest}";
    }

    /// <summary>
    /// Kennzeichnung einer Stunde durch eine Prüfung aus älteren Desktop-Paketen: „Klausuraufsicht“ (eigener Unterricht der Aufsicht) bzw.
    /// „Klausur Name“ am wegen der Prüfung entfallenen Unterricht.
    /// </summary>
    internal static bool IstPruefungsKennzeichnung(Karte k)
    {
        var t = k.Text.Trim();
        if (t.Length == 0) return false;
        if (t.Equals("Klausuraufsicht", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Klausuraufsicht:", StringComparison.OrdinalIgnoreCase)) return true;
        return k.Klausur.HasValue && k.Status is "entfall" or "abwesend" && t.StartsWith("Klausur ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// UntPlan Desktop kennzeichnet die Prüfungszeile mit abwesender Aufsicht als „Klausuraufsicht: Name“ (offene Vertretung im Vertretungsfenster).
    /// Im Web steht die Aufsicht in den Lehrerlabels; Name und Text der Prüfung ohne diesen Hinweis.
    /// </summary>
    internal static string OhneAufsichtsHinweis(string text) =>
        text.TrimStart().StartsWith("Klausuraufsicht:", StringComparison.OrdinalIgnoreCase) ? text.TrimStart()["Klausuraufsicht:".Length..].TrimStart() : text;

    /// <summary>Stunde findet nicht (mehr) in diesem Raum statt (im Raumplan „abwesend“; weggefallene Bereitschaften ausgenommen).</summary>
    internal static bool AusRaumGenommen(Karte k, string raum) => k.Status == "abwesend" && !k.Bereitschaft;

    /// <summary>
    /// Prüfung in einer Kopplung (Zeilen desselben Unterrichts zur selben Zeit, z. B. ET13, INF13 und ING13 in WW): Die Prüfung gilt für die ganze
    /// Kopplung. Die Prüfungszeile erhält die Klassen aller gekoppelten Zeilen ihrer Stunde. Gekoppelt ist der Unterricht, der wegen der Prüfung
    /// entfällt (Klausur-Id bzw. Entfalltext), den die Aufsicht hält bzw. (ohne Aufsicht) der einzige Unterricht der Klasse zu dieser Zeit.
    /// </summary>
    internal static List<Rohstunde> PruefungAufKopplung(Stand s, List<Rohstunde> roh)
    {
        bool Pruefungszeile(Rohstunde x) => x.Unterricht is null && x.Status != "entfall" && (x.Klausur.HasValue || Ci.Equals(x.Art, "Klausur")
            || (x.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var v) && IstKlausur(v.Art)));
        if (!roh.Any(Pruefungszeile)) return roh;
        var res = new List<Rohstunde>(roh.Count);
        foreach (var x in roh)
        {
            if (!Pruefungszeile(x) || x.Klassen.Count == 0) { res.Add(x); continue; }
            var kandidaten = roh.Where(z => z.Stunde == x.Stunde && z.Unterricht.HasValue && z.Klassen.Any(k => Enthaelt(x.Klassen, k))).ToList();
            var name = x.Text.Trim();
            var u = kandidaten.Where(z => (x.Klausur.HasValue && z.Klausur == x.Klausur)
                    || (z.Status == "entfall" && z.Text.Trim().StartsWith("Klausur ", StringComparison.OrdinalIgnoreCase) && name.Length > 0
                        && name.StartsWith(z.Text.Trim()[8..].Trim(), StringComparison.OrdinalIgnoreCase))
                    || z.Lehrer.Concat(z.LehrerAlt ?? Array.Empty<string>()).Any(l => Enthaelt(x.Lehrer, l)))
                .Select(z => z.Unterricht!.Value).ToHashSet();
            if (u.Count == 0 && kandidaten.Where(z => z.Status != "entfall").Select(z => z.Unterricht).Distinct().Count() == 1)
                u.Add(kandidaten.First(z => z.Status != "entfall").Unterricht!.Value);
            // Zeilen anderer Lehrkräfte (nicht Aufsicht) in einem Unterricht, in dem eine Aufsicht unterrichtet, gehören nicht zur Prüfung
            var aufsicht = x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Where(l => l.Length > 0).ToList();
            var klassen = x.Klassen.Concat(roh.Where(z => z.Stunde == x.Stunde && z.Unterricht is int zu && u.Contains(zu)
                    && ((z.Klausur.HasValue && z.Klausur == x.Klausur) || (z.Status == "entfall" && z.Text.TrimStart().StartsWith("Klausur ", StringComparison.OrdinalIgnoreCase))
                        || ZeileZurPruefung(z, aufsicht, roh))).SelectMany(z => z.Klassen))
                .Where(k => k.Length > 0).Distinct(Ci).ToList();
            res.Add(klassen.Count > x.Klassen.Count ? x with { Klassen = klassen } : x);
        }
        return res;
    }

    /// <summary>
    /// Gehört eine Zeile eines Unterrichts zur Prüfung mit diesen Aufsichten? Ja, wenn sie keine Lehrkraft hat, eine Aufsicht ihre Lehrkraft ist
    /// (auch als abgegebene bzw. vertretene Lehrkraft) oder keine Aufsicht in diesem Unterricht zur selben Zeit eine Zeile hat (die Prüfung
    /// ersetzt dann den Unterricht der Klasse). Eine Zeile einer anderen Lehrkraft in einer Kopplung, in der eine Aufsicht unterrichtet, bleibt
    /// dagegen ein eigener Block neben der Prüfung.
    /// </summary>
    internal static bool ZeileZurPruefung(Rohstunde z, IReadOnlyCollection<string> aufsicht, IReadOnlyList<Rohstunde> roh)
    {
        if (aufsicht.Count == 0 || z.Unterricht is null) return true;
        bool Von(Rohstunde x) => x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Any(l => aufsicht.Contains(l, Ci));
        if (!z.Lehrer.Concat(z.LehrerAlt ?? Array.Empty<string>()).Any(l => l.Length > 0 && !IstPlatzhalter(l)) || Von(z)) return true;
        return !roh.Any(y => y.Unterricht == z.Unterricht && y.Stunde == z.Stunde && y.Status != "vorgemerkt" && Von(y));
    }

    /// <summary>Wie <see cref="ZeileZurPruefung(Rohstunde, IReadOnlyCollection{string}, IReadOnlyList{Rohstunde})"/> für eine Karte.</summary>
    internal static bool KarteZurPruefung(Karte x, IReadOnlyCollection<string> aufsicht, IReadOnlyList<Rohstunde> roh)
    {
        if (aufsicht.Count == 0 || x.Unterricht is null) return true;
        static IEnumerable<string> Kuerzel(Karte k) => k.Lehrer.SelectMany(w => new[] { w.K, w.Alt ?? "" }).Where(l => l.Length > 0 && !IstPlatzhalter(l));
        if (!Kuerzel(x).Any() || Kuerzel(x).Any(l => aufsicht.Contains(l, Ci))) return true;
        return !roh.Any(y => y.Unterricht == x.Unterricht && y.Stunde >= x.Von && y.Stunde <= x.Bis && y.Status != "vorgemerkt"
            && y.Lehrer.Concat(y.LehrerAlt ?? Array.Empty<string>()).Any(l => aufsicht.Contains(l, Ci)));
    }

    /// <summary>
    /// Räume, in denen der Unterricht der Karte zu ihrer Zeit laut Paket stattfindet – über alle Zeilen desselben Unterrichts (Kopplung):
    /// Zeilen ohne eigenen Raum bzw. in einem anderen Raum der Kopplung gehören zum selben Unterricht.
    /// </summary>
    internal static List<string> KopplungsRaeume(Karte x, IReadOnlyList<Rohstunde> roh) => x.Unterricht is not int u ? new List<string>()
        : roh.Where(r => r.Unterricht == u && r.Stunde >= x.Von && r.Stunde <= x.Bis && r.Status != "vorgemerkt")
            .SelectMany(r => r.Raeume.SelectMany(RaumListe)).Where(r => r.Length > 0).Distinct(Ci).ToList();

    /// <summary>
    /// Bisherige Räume, die ein neuer Raum ersetzen kann (alle, die nicht weiter genutzt werden). Jeder wird nur einmal ersetzt: Weitere neue
    /// Räume sind hinzugekommen („B207 → A301 | A300“, nicht zweimal „B207 → …“).
    /// </summary>
    private static Queue<string> Ersetzbar(IEnumerable<string> bisher, IReadOnlyCollection<string> neu) =>
        new(bisher.Where(r => !neu.Contains(r, Ci)).Distinct(Ci));

    /// <summary>
    /// Derselbe bisherige Raum steht auf einer Karte höchstens einmal als ersetzt (z. B. zwei Zeilen derselben Stunde mit je eigenem neuen Raum),
    /// und nie, wenn die Stunde ihn weiter hat – der andere Raum ist dann hinzugekommen.
    /// </summary>
    public static Karte RaumEinmalErsetzt(Karte k)
    {
        if (!k.Raeume.Any(w => w.K.Length > 0 && !string.IsNullOrEmpty(w.Alt))) return k;
        var ersetzt = k.Raeume.Where(w => w.K.Length > 0 && string.IsNullOrEmpty(w.Alt) && !w.Neu).Select(w => w.K).ToHashSet(Ci);
        var raeume = k.Raeume.Select(w => w.K.Length == 0 || string.IsNullOrEmpty(w.Alt) || ersetzt.Add(w.Alt) ? w : new Wert(w.K, null, true)).ToList();
        return raeume.SequenceEqual(k.Raeume) ? k : k with { Raeume = raeume };
    }

    /// <summary>
    /// Räume einer Stunde, die zur Prüfung wird: Ein Prüfungsraum ist unverändert (kein Label), wenn die Stunde bzw. eine Zeile ihrer Kopplung
    /// ohnehin dort stattfindet; sonst eine Änderung vom bisherigen Raum („alt → neu“). Hatte weder die Stunde noch ihre Kopplung einen Raum,
    /// steht der Prüfungsraum schlicht da – nie „+“ nur deshalb, weil eine Kopplungszeile keinen eigenen Raum hat.
    /// </summary>
    internal static List<Wert> PruefungsRaeume(Karte x, IEnumerable<Wert> pruefung, IReadOnlyList<Rohstunde> roh)
    {
        var bisher = x.Raeume.Select(w => w.Alt is { Length: > 0 } a && w.K.Length == 0 ? new Wert(a) : w).Where(w => w.K.Length > 0).ToList();
        var kopplung = KopplungsRaeume(x, roh);
        var alt = bisher.FirstOrDefault()?.K ?? kopplung.FirstOrDefault();
        var liste = pruefung.ToList();
        var raeume = liste.Where(w => w.K.Length > 0).Select(w => w.K).ToList();
        var frei = Ersetzbar(bisher.Count > 0 ? bisher.Select(w => w.K) : kopplung, raeume);
        var res = raeume.Select(k => bisher.FirstOrDefault(b => Ci.Equals(b.K, k))
            ?? (kopplung.Contains(k, Ci) || alt is null ? new Wert(k) : new Wert(k, frei.TryDequeue(out var weg) ? weg : null, true))).OrderBy(w => w.Plus).ToList();
        // Prüfungsraum gesperrt, noch ohne Ersatz (offene Raumvertretung): bisheriger Raum durchgestrichen wie bei Unterricht
        if (liste.Any(w => w.K.Length == 0 && w.Neu)) res.Insert(0, new Wert("", alt ?? "???", true));
        return res;
    }

    /// <summary>
    /// Hat eine Aufsicht der vorgemerkten Prüfung zu ihrer Zeit eine Zeile im Unterricht (bzw. – ohne Unterricht – in einem Unterricht der
    /// Klassen der Prüfung)? Dann führt sie die Prüfung in ihrer Stunde; sonst entfällt der Unterricht der Klassen nach der Übernahme.
    /// Auch als bisherige Lehrkraft einer offenen bzw. vertretenen Zeile (Aufsicht abwesend oder auf einer Veranstaltung): die Stunde bleibt
    /// ihre Stunde, die Prüfung findet darin mit offener bzw. vertretener Aufsicht statt.
    /// </summary>
    internal static bool AufsichtImUnterricht(IReadOnlyList<Rohstunde> roh, Rohstunde r, int? unterricht) =>
        roh.Any(x => x.Stunde == r.Stunde && x.Unterricht.HasValue && x.Status is not ("entfall" or "vorgemerkt") && x.Art != "KlausurLoeschen"
            && (unterricht.HasValue ? x.Unterricht == unterricht : x.Klassen.Any(k => Enthaelt(r.Klassen, k)))
            && x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Any(l => Enthaelt(r.Lehrer, l)));

    /// <summary>
    /// Vorgemerkte Prüfung ohne Stunde darunter in diesem Plan (z. B. Raumplan des Prüfungsraums): das Fach der Stunde der Klasse zu dieser Zeit
    /// (bevorzugt der Aufsicht), wie es eine übernommene Prüfung trägt – die Karte sieht dann genau wie diese aus.
    /// </summary>
    private static Karte VorgemerktePruefungMitFach(Stand s, Karte k, Rohstunde r, IReadOnlyList<Rohstunde> roh)
    {
        if (k.Fach.Length > 0 || r.Klassen.Count == 0) return k;
        // auch die schon entfallende Stunde der Aufsicht (siehe PruefungStattEntfall)
        bool Eigene(Rohstunde x) => x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Any(l => Enthaelt(r.Lehrer, l));
        var stunde = roh.Where(x => x.Stunde == r.Stunde && x.Unterricht.HasValue && x.Fach.Length > 0 && x.Status != "vorgemerkt"
                && (x.Status != "entfall" || Eigene(x)) && x.Art != "KlausurLoeschen" && x.Klassen.Any(c => Enthaelt(r.Klassen, c)))
            .OrderBy(x => x.Status == "entfall").ThenByDescending(Eigene).FirstOrDefault();
        if (stunde is null) return k;
        s.Faecher.TryGetValue(stunde.Fach, out var f);
        return k with { Fach = stunde.Fach, FachName = f?.Name ?? stunde.Fach, Farbe = f?.Farbe ?? k.Farbe };
    }

    /// <summary>
    /// Vorgemerkte Prüfung einer anderen Lehrkraft in der Klasse (bzw. weitere Stunde einer längeren Prüfung): Der eigene Unterricht in dieser
    /// Stunde entfällt nach der Übernahme in UntPlan (die Aufsicht führt die Prüfung) – im Lehrerplan schon jetzt als Entfall, damit Klassen-
    /// und Lehrerplan übereinstimmen. Hat eine Aufsicht in der Stunde eigenen Unterricht der Klasse (Parallelkurse), bleibt der übrige Unterricht.
    /// </summary>
    internal static void VorgemerktEntfall(List<Karte> einzel, IReadOnlyList<Rohstunde> roh, string kurz)
    {
        foreach (var r in roh.Where(r => r.Status == "vorgemerkt" && r.Art == "Klausur" && r.Lehrer.Count > 0 && r.Klassen.Count > 0 && !Enthaelt(r.Lehrer, kurz)))
        {
            if (AufsichtImUnterricht(roh, r, null)) continue;
            for (var j = 0; j < einzel.Count; j++)
            {
                var x = einzel[j];
                if (x.Unterricht.HasValue && x.Von <= r.Stunde && x.Bis >= r.Stunde && x.Status is not ("entfall" or "abwesend" or "klausur" or "vorgemerkt")
                    && x.Klassen.Any(w => Enthaelt(r.Klassen, w.K)) && x.Lehrer.Any(w => Ci.Equals(w.K, kurz)))
                    einzel[j] = x with { Status = "entfall", Art = "Entfall", Vormerkung = true };
            }
        }
    }

    /// <summary>
    /// Prüfung in einer Stunde, die im Plan schon entfällt (z. B. von Hand eingetragener Entfall, Klasse abwesend): Unterrichtet eine Aufsicht
    /// diese Stunde selbst, findet dort die Prüfung statt – genau eine Prüfungskarte mit Unterricht, Fach und bisherigem Raum der Stunde statt
    /// Prüfung und Entfall nebeneinander. Gilt für vorgemerkte und übernommene Prüfungen; eine verlegte Stunde bleibt an ihrem Ursprung stehen.
    /// </summary>
    internal static List<Karte> PruefungStattEntfall(List<Karte> einzel, IReadOnlyList<Rohstunde> roh)
    {
        static IEnumerable<string> Kuerzel(Karte k) => k.Lehrer.SelectMany(w => new[] { w.K, w.Alt ?? "" }).Where(l => l.Length > 0 && !IstPlatzhalter(l));
        foreach (var kl in einzel.Where(x => x.Status == "klausur").ToList())
        {
            var aufsicht = Kuerzel(kl).ToHashSet(Ci);
            var entfall = einzel.Where(x => x.Status == "entfall" && x.Unterricht.HasValue && x.Verlegung is null && x.Von == kl.Von && x.Bis == kl.Bis
                && x.Klassen.Any(w => kl.Klassen.Any(z => Ci.Equals(z.K, w.K))) && Kuerzel(x).Any(aufsicht.Contains)).ToList();
            if (entfall.Count == 0) continue;
            if (kl.Unterricht is null)
            {
                var stunde = entfall[0];
                var raeume = kl.Raeume.Count == 0 ? stunde.Raeume : PruefungsRaeume(stunde, kl.Raeume, roh);
                einzel[einzel.FindIndex(x => ReferenceEquals(x, kl))] = kl with
                {
                    Unterricht = stunde.Unterricht, Gruppe = stunde.Gruppe, Fach = stunde.Fach, FachName = stunde.FachName, Farbe = stunde.Farbe, Raeume = raeume,
                };
            }
            einzel.RemoveAll(x => entfall.Any(e => ReferenceEquals(e, x)));
        }
        return einzel;
    }

    private static bool IstPruefungsKarte(Karte x) => x.Unterricht is null && (x.Status == "klausur" || Ci.Equals(x.Art, "Klausur"));

    /// <summary>
    /// Entfällt der Unterricht wegen dieser Prüfung? Mit Klausur-Id aus dem Paket eindeutig; ältere Pakete: Entfalltext
    /// „Klausur &lt;Name&gt;“ passend zum Text der Prüfung.
    /// </summary>
    private static bool WegenPruefung(Karte x, Karte pruefung)
    {
        if (x.Status != "entfall" || !x.Unterricht.HasValue) return false;
        if (x.Klausur.HasValue || pruefung.Klausur.HasValue) return x.Klausur == pruefung.Klausur;
        var t = x.Text.Trim();
        if (!t.StartsWith("Klausur ", StringComparison.OrdinalIgnoreCase)) return false;
        var name = t[8..].Trim();
        return name.Length > 0 && pruefung.Text.Trim().StartsWith(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Prüfungskarten aufbereiten:
    /// <list type="bullet">
    /// <item>doppelt übertragene Prüfungen (ältere Mehrfachimporte, je Aufsicht eine Zeile) nur einmal zeigen,</item>
    /// <item>zum Löschen vorgemerkte Prüfungen ausblenden,</item>
    /// <item>übernommene Prüfungen auf die Unterrichtsstunden der Klasse legen: die Stundenkarte wird zur Prüfung (Lehrkraft und Fach
    ///   bleiben, Raum der Prüfung als „alt → neu“) – auch wenn der Unterricht wegen der Prüfung in UntPlan entfällt. So entsteht genau
    ///   eine Karte statt Prüfungskarte(n) plus Entfall.</item>
    /// <item>Raumplan des bisherigen Raums: der wegen der Prüfung entfallene Unterricht findet woanders statt („abwesend“).</item>
    /// </list>
    /// </summary>
    internal static List<Karte> PruefungenZusammenfuehren(List<Karte> einzel, IReadOnlyList<Rohstunde> loeschungen, string typ, string kurz, IReadOnlyList<Rohstunde> roh)
    {
        static string Klassen(Karte x) => string.Join(",", x.Klassen.Select(w => w.K.ToLowerInvariant()).Order());
        bool Gleich(Karte a, Karte b) => a.Von == b.Von && a.Bis == b.Bis && ((a.Klausur.HasValue && a.Klausur == b.Klausur)
            || (Ci.Equals(a.Text.Trim(), b.Text.Trim()) && Klassen(a) == Klassen(b)));
        var res = new List<Karte>();
        foreach (var x in einzel)
        {
            var i = IstPruefungsKarte(x) ? res.FindIndex(y => IstPruefungsKarte(y) && Gleich(x, y)) : -1;
            if (i < 0) { res.Add(x); continue; }
            // gleiche Prüfung mehrfach (z. B. je Aufsicht eine Zeile): eine Karte mit allen Lehrkräften und Räumen, Fach bevorzugt
            var y = res[i];
            res[i] = y with
            {
                Fach = y.Fach.Length > 0 ? y.Fach : x.Fach, FachName = y.Fach.Length > 0 ? y.FachName : x.FachName,
                Lehrer = y.Lehrer.Concat(x.Lehrer).DistinctBy(w => (w.K.ToLowerInvariant(), (w.Alt ?? "").ToLowerInvariant())).ToList(),
                Raeume = y.Raeume.Concat(x.Raeume).DistinctBy(w => (w.K.ToLowerInvariant(), (w.Alt ?? "").ToLowerInvariant())).ToList(),
            };
        }
        // zum Löschen vorgemerkte Prüfungen nicht mehr zeigen (vorgemerkte neue Prüfungen bleiben)
        if (loeschungen.Count > 0) res = LoeschungenAnwenden(res, loeschungen, typ, kurz);
        foreach (var kl in res.Where(IstPruefungsKarte).ToList())
        {
            // Aufsichten der Prüfung (auch abwesende bzw. vertretene): Zeilen anderer Lehrkräfte einer Kopplung, in der eine Aufsicht unterrichtet,
            // gehören nicht zur Prüfung – sie bleiben als eigener Block daneben stehen
            var aufsicht = kl.Lehrer.SelectMany(w => new[] { w.K, w.Alt ?? "" }).Where(l => l.Length > 0 && !IstPlatzhalter(l)).Distinct(Ci).ToList();
            bool Gehoert(Karte x) => WegenPruefung(x, kl) || (kl.Klausur.HasValue && x.Klausur == kl.Klausur) || KarteZurPruefung(x, aufsicht, roh);
            var treffer = res.Select((x, i) => (x, i)).Where(t => t.x.Unterricht.HasValue && t.x.Von <= kl.Bis && t.x.Bis >= kl.Von
                && t.x.Klassen.Any(w => kl.Klassen.Any(z => Ci.Equals(z.K, w.K)))
                && (t.x.Status is not ("entfall" or "abwesend") || WegenPruefung(t.x, kl)) && Gehoert(t.x)).ToList();
            if (treffer.Count == 0) continue;
            // Prüfung aus dem Paket: nur der Unterricht dieser Prüfung (ihre Zeile bzw. wegen ihr entfallen) – ein paralleler Kurs der
            // Klasse, der stattfindet, wird nicht zur (zweiten) Prüfung
            if (kl.Klausur is int kid && treffer.Any(t => t.x.Klausur == kid)) treffer = treffer.Where(t => t.x.Klausur == kid).ToList();
            // mehrere Stunden der Klasse zur selben Zeit: nur die Stunde(n) der Aufsicht werden zur Prüfung; anderer Unterricht, der wegen
            // der Prüfung entfällt, erscheint im Klassenplan nicht daneben (genau ein Prüfungsblock), paralleler Unterricht bleibt
            static string Kurz(Wert w) => w.K.Length > 0 ? w.K : w.Alt ?? "";
            var weg = new List<Karte>();
            var eigene = treffer.Where(t => t.x.Lehrer.Any(w => kl.Lehrer.Any(z => Ci.Equals(z.K, Kurz(w))))).ToList();
            if (eigene.Count > 0 && eigene.Count < treffer.Count)
            {
                foreach (var (x, _) in treffer.Except(eigene))
                    if (typ == Elementtyp.Klasse && x.Status == "entfall" && WegenPruefung(x, kl)) weg.Add(x);
                treffer = eigene;
            }
            // ohne Stunde der Aufsicht: entfällt mehrerer Unterricht der Klasse wegen der Prüfung, wird nur einer davon zur Prüfung (genau
            // ein Prüfungsblock), der übrige erscheint im Klassenplan nicht daneben
            else if (eigene.Count == 0 && typ == Elementtyp.Klasse && treffer.All(t => WegenPruefung(t.x, kl)) && treffer.Select(t => t.x.Unterricht).Distinct().Count() > 1)
            {
                var erster = treffer[0].x.Unterricht;
                weg.AddRange(treffer.Where(t => t.x.Unterricht != erster).Select(t => t.x));
                treffer = treffer.Where(t => t.x.Unterricht == erster).ToList();
            }
            // Kopplung: weitere Zeilen desselben Unterrichts zur selben Zeit (andere Klassen bzw. Gruppen, auch wenn die Lehrkraft dort wegen der
            // Aufsicht als abgegeben gilt) gehören zur Prüfung – nicht aber Zeilen anderer Lehrkräfte, die nicht Aufsicht sind: sie bleiben
            // reguläre Blöcke neben der Prüfung
            var gekoppelt = treffer.Select(t => t.x.Unterricht).ToHashSet();
            treffer.AddRange(res.Select((x, i) => (x, i)).Where(t => t.x.Unterricht.HasValue && gekoppelt.Contains(t.x.Unterricht) && t.x.Von <= kl.Bis && t.x.Bis >= kl.Von
                && t.x.Status != "klausur" && !treffer.Any(z => z.i == t.i) && !weg.Any(w => ReferenceEquals(w, t.x)) && Gehoert(t.x)).ToList());
            foreach (var (x, i) in treffer)
            {
                var raeume = x.Raeume;
                // Unterricht entfällt wegen der Prüfung: die Prüfung findet in ihrem Raum statt – bisheriger Raum als Änderung
                if (WegenPruefung(x, kl) && kl.Raeume.Count > 0) raeume = PruefungsRaeume(x, kl.Raeume, roh);
                // Unterricht entfällt wegen der Prüfung (seine Lehrkraft führt nicht Aufsicht): auf der Karte steht die Aufsicht, nicht die
                // Lehrkraft des entfallenen Unterrichts – in deren eigenem Plan entfällt die Stunde, sie nimmt an der Prüfung nicht teil
                var wegen = WegenPruefung(x, kl);
                var bisher = wegen ? new List<Wert>() : x.Lehrer;
                // abwesende Aufsicht (offen bzw. vertreten): die Lehrkräfte der Prüfungszeile, die bisherige Aufsicht durchgestrichen
                var lehrer = kl.Lehrer.Any(w => !string.IsNullOrEmpty(w.Alt))
                    ? LehrerEinmal(kl.Lehrer.Concat(bisher.Where(w => !kl.Lehrer.Any(z => Ci.Equals(z.Alt, w.K) || Ci.Equals(z.K, w.K)))).ToList())
                    : wegen ? kl.Lehrer.ToList() : bisher;
                res[i] = x with { Status = "klausur", Art = "Klausur", Text = OhneAufsichtsHinweis(kl.Text), Raeume = raeume, Klausur = x.Klausur ?? kl.Klausur, Lehrer = lehrer };
            }
            // Kopplung (mehrere Zeilen desselben Unterrichts, z. B. ET13, INF13 und ING13 in WW, je mit eigenem Raum): eine Prüfungskarte mit allen
            // Klassen und den Räumen der Prüfung. Der Prüfungsraum ist keine Änderung, wenn eine der Zeilen ohnehin dort stattfand; sonst Änderung
            // vom bisherigen Raum (nie „+“ nur deshalb, weil eine Zeile keinen eigenen Raum hatte)
            var gruppen = treffer.GroupBy(t => (t.x.Unterricht, t.x.Von, t.x.Bis)).Where(g => g.Count() > 1).ToList();
            var zusammengefasst = new List<int>();
            foreach (var g in gruppen)
            {
                var teile = g.OrderBy(t => t.i).ToList();
                var erste = res[teile[0].i];
                var bisherAlle = teile.SelectMany(t => t.x.Raeume).Select(w => w.Alt is { Length: > 0 } a && w.K.Length == 0 ? a : w.K).Where(r => r.Length > 0)
                    .Concat(KopplungsRaeume(erste, roh)).Distinct(Ci).ToList();
                var pr = kl.Raeume.Where(w => w.K.Length > 0).ToList();
                var frei = Ersetzbar(bisherAlle, pr.Select(w => w.K).ToList());
                var raeume = pr.Count == 0
                    ? teile.SelectMany(t => res[t.i].Raeume).DistinctBy(w => (w.K.ToLowerInvariant(), (w.Alt ?? "").ToLowerInvariant())).ToList()
                    : pr.Select(w => bisherAlle.Contains(w.K, Ci) || bisherAlle.Count == 0 ? new Wert(w.K) : new Wert(w.K, frei.TryDequeue(out var ersetzt) ? ersetzt : null, true)).OrderBy(w => w.Plus).ToList();
                res[teile[0].i] = erste with
                {
                    Klassen = teile.SelectMany(t => res[t.i].Klassen).DistinctBy(w => (w.K.Length > 0 ? w.K : w.Alt ?? "").ToLowerInvariant())
                        .OrderBy(w => w.K.Length > 0 ? w.K : w.Alt ?? "", StringComparer.OrdinalIgnoreCase).ToList(),
                    Lehrer = LehrerEinmal(teile.SelectMany(t => res[t.i].Lehrer).ToList()),
                    Raeume = raeume,
                };
                zusammengefasst.AddRange(teile.Skip(1).Select(t => t.i));
            }
            // Prüfung einer Kopplung in einer Ansicht mit nur einer ihrer Zeilen (Klassenplan, Raumplan): die Karte nennt alle Klassen der Prüfung
            if (kl.Klassen.Count > 1 && treffer.Select(t => t.x.Unterricht).Distinct().Count() == 1)
                foreach (var (_, i) in treffer.Where(t => !zusammengefasst.Contains(t.i)))
                    res[i] = res[i] with
                    {
                        Klassen = res[i].Klassen.Concat(kl.Klassen).DistinctBy(w => (w.K.Length > 0 ? w.K : w.Alt ?? "").ToLowerInvariant())
                            .OrderBy(w => w.K.Length > 0 ? w.K : w.Alt ?? "", StringComparer.OrdinalIgnoreCase).ToList(),
                    };
            foreach (var j in zusammengefasst.OrderByDescending(j => j)) res.RemoveAt(j);
            res.RemoveAll(x => weg.Any(w => ReferenceEquals(w, x)));
            res.Remove(kl);
        }
        // Raumplan des bisherigen Raums: kein Entfall – die Stunde findet als Prüfung statt (hier, wenn die Prüfung keinen
        // eigenen Raum hat, sonst in einem anderen Raum)
        if (typ == Elementtyp.Raum)
            res = res.Select(x =>
            {
                if (x.Status != "entfall" || x.Klausur is not int kid || !x.Unterricht.HasValue) return x;
                var zeilen = roh.Where(r => r.Klausur == kid && r.Unterricht is null && r.Stunde >= x.Von && r.Stunde <= x.Bis).ToList();
                if (zeilen.Count == 0) return x;
                var raeume = zeilen.SelectMany(r => r.Raeume.SelectMany(RaumListe)).ToList();
                return raeume.Count == 0 || Enthaelt(raeume, kurz)
                    ? x with { Status = "klausur", Art = "Klausur", Text = zeilen[0].Text }
                    : x with { Status = "abwesend", Art = "Klausur", Text = zeilen[0].Text };
            }).ToList();
        return res;
    }

    /// <summary>
    /// Zum Löschen vorgemerkte Prüfungen anwenden: die Prüfungskarten aus dem Paket (nicht die vorgemerkten neuen) verschwinden – bei
    /// gleichem Raum bevorzugt genau dieser Termin –, und der Unterricht, der wegen dieser Prüfung entfiel bzw. wegen der Aufsicht
    /// vertreten wurde, erscheint wieder regulär (keine verwaisten Entfälle).
    /// </summary>
    internal static List<Karte> LoeschungenAnwenden(List<Karte> einzel, IReadOnlyList<Rohstunde> loeschungen, string typ, string kurz)
    {
        if (loeschungen.Count == 0) return einzel;
        static bool GleicheRaeume(IEnumerable<string> a, IReadOnlyList<string> b)
        {
            var x = a.Where(r => r.Length > 0).Distinct(Ci).ToList();
            return x.Count == b.Distinct(Ci).Count() && x.All(r => b.Contains(r, Ci));
        }
        var pruefungen = einzel.Where(x => IstPruefungsKarte(x) && x.Status != "vorgemerkt" && !x.Vormerkung).ToList();
        var weg = new HashSet<Karte>(ReferenceEqualityComparer.Instance);
        foreach (var g in loeschungen.GroupBy(l => (string.Join(",", l.Klassen), string.Join(",", l.Raeume), l.Text)))
        {
            var kandidaten = pruefungen.Where(x => g.Any(l => l.Stunde >= x.Von && l.Stunde <= x.Bis && (l.Klassen.Count == 0 || x.Klassen.Any(w => Enthaelt(l.Klassen, w.K))))).ToList();
            var genau = kandidaten.Where(x => GleicheRaeume(x.Raeume.Select(w => w.K), g.First().Raeume)).ToList();
            foreach (var x in genau.Count > 0 ? genau : kandidaten) weg.Add(x);
        }
        if (weg.Count == 0) return einzel;
        var ids = weg.Select(x => x.Klausur).OfType<int>().ToHashSet();
        bool Ueberlappt(Karte x, Karte p) => x.Von <= p.Bis && x.Bis >= p.Von;
        Wert Bisher(Wert w) => w.Alt is { Length: > 0 } a ? new Wert(a) : new Wert(w.K);
        Karte Regulaer(Karte x) => x with
        {
            Status = "regulaer", Art = "", Text = "", Vertretung = null, LehrerAbwesend = false, VertretungOffen = false, Klausur = null,
            Zusaetzlich = false, VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null, VerlegungNach = null,
            Lehrer = x.Lehrer.Select(Bisher).Where(w => w.K.Length > 0).DistinctBy(w => w.K.ToLowerInvariant()).ToList(),
            Raeume = x.Raeume.Select(Bisher).Where(w => w.K.Length > 0).DistinctBy(w => w.K.ToLowerInvariant()).ToList(),
        };
        var res = new List<Karte>();
        foreach (var x in einzel)
        {
            if (weg.Contains(x)) continue;
            if (!x.Unterricht.HasValue) { res.Add(x); continue; }
            // wegen der gelöschten Prüfung entfallener Unterricht der Klasse
            if (x.Status == "entfall" && ((x.Klausur is int kid && ids.Contains(kid)) || weg.Any(p => Ueberlappt(x, p) && WegenPruefung(x, p))))
            {
                res.Add(Regulaer(x));
                continue;
            }
            // eigener Unterricht einer Aufsicht („Klausuraufsicht“): wieder bei der eingeplanten Lehrkraft
            if ((x.Text.Contains("Klausuraufsicht", StringComparison.OrdinalIgnoreCase) || x.Status is "offen" or "vertreten" or "entfall" or "abwesend")
                && weg.Any(p => Ueberlappt(x, p)
                    && x.Lehrer.Any(w => (w.Alt ?? w.K) is { Length: > 0 } l && p.Lehrer.Any(z => Ci.Equals(z.K, l)))))
            {
                var r = Regulaer(x);
                // Lehrerplan der bisherigen Vertretung: die Stunde gehört nicht mehr hierher
                if (typ == Elementtyp.Lehrer && !Enthaelt(r.Lehrer.Select(w => w.K).ToList(), kurz)) continue;
                res.Add(r);
                continue;
            }
            res.Add(x);
        }
        return res;
    }

    /// <summary>
    /// Steht die Zeile so im Stundenplan – Unterricht zu dieser Stunde laut Periodenstundenplan und keine verlegte Stunde (Ursprung bzw.
    /// Ziel einer Verlegung, Tausch)? Nur solche Zeilen verschiedener Unterrichte bilden eine gemeinsame Stunde (Mitklassen): eine in die
    /// Stunde einer anderen Klasse verlegte Stunde derselben Lehrkraft (gleiches Fach, gleicher Raum) ist keine Kopplung. Ohne
    /// Stundenplan des Tages (z. B. Paket nur mit Tagen) zählt nur die Vertretungsart.
    /// </summary>
    internal Func<Rohstunde, bool> AmPlatz(Stand s, DateOnly d)
    {
        var regel = RegelStunden(s, d).Where(x => x.Unterricht.HasValue).Select(x => (x.Unterricht!.Value, x.Stunde)).ToHashSet();
        string ArtVon(Rohstunde x) => x.Art.Length > 0 ? x.Art : x.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vv) ? vv.Art ?? "" : "";
        return x => x.Unterricht is int u && !Karte.IstVerlegungsArt(ArtVon(x)) && (regel.Count == 0 || regel.Contains((u, x.Stunde)));
    }

    /// <summary>
    /// Fehlt die Klasse am Tag d in allen Stunden von <paramref name="von"/> bis <paramref name="bis"/> (Klassenabsenz bzw. Teilnahme an einer
    /// Veranstaltung)? Ihr Unterricht braucht dann keine Vertretung.
    /// </summary>
    internal static bool KlasseAbwesend(Stand s, DateOnly d, string klasse, int von, int bis)
    {
        var abwesend = KlasseAbwesend(s, d);
        return Enumerable.Range(von, Math.Max(1, bis - von + 1)).All(st => abwesend(klasse, st));
    }

    /// <summary>Hat die Klasse in dieser Stunde eine Klassenabwesenheit (Absenz bzw. Teilnahme an einer Veranstaltung)?</summary>
    private static Func<string, int, bool> KlasseAbwesend(Stand s, DateOnly d)
    {
        var absenzen = KlassenAbsenzen(s, d, out _);
        return (klasse, stunde) => absenzen.Any(a => Ci.Equals(a.Element, klasse) && StundeInAbsenz(a, d, stunde));
    }

    /// <summary>
    /// Mitklassen einer Stunde im Klassenplan: Stunden anderer Klassen zur selben Zeit mit gleichem Fach, gemeinsamer Lehrkraft und
    /// gleichem Raum (Kopplung über getrennte Unterrichte bzw. parallel identischer Unterricht) – bei verschiedenen Unterrichten nur, wenn
    /// beide so im Stundenplan stehen (<see cref="AmPlatz"/>; nie eine verlegte Stunde bzw. der Ursprung einer Verlegung). Entfällt die
    /// Stunde der Mitklasse wegen einer Klassenabwesenheit, fehlt die Mitklasse: sie steht durchgestrichen ({ K = "", Alt = Klasse }) und die
    /// eigene Stunde gilt als geändert. Entfällt sie aus einem anderen Grund, ist sie keine Mitklasse (sie hat dann keinen Unterricht).
    /// </summary>
    internal static Karte MitklassenSetzen(Karte k, Rohstunde r, List<Rohstunde> roh, string kurz, Func<Rohstunde, bool> amPlatz, Func<string, int, bool> klasseAbwesend)
    {
        if (!r.Unterricht.HasValue || r.Fach.Length == 0 || k.Status is "entfall" or "veranstaltung" or "vorgemerkt" or "buchung") return k;
        var eigeneAmPlatz = amPlatz(r) && k.Verlegung is null && !k.VerlegungsZeile;
        static HashSet<string> Personen(Rohstunde x) => new(x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Where(l => l.Length > 0 && l is not ("???" or "---" or "+" or "+++")), Ci);
        // ohne eigene Lehrkraft (z. B. Kopplungszeile ohne Lehrkraft) nur die Zeilen desselben Unterrichts
        var eigene = Personen(r);
        var raeume = r.Raeume.SelectMany(RaumListe).ToHashSet(Ci);
        var da = new Dictionary<string, bool>(Ci);
        foreach (var x in roh)
        {
            if (ReferenceEquals(x, r) || x.Stunde != r.Stunde || x.Status == "vorgemerkt" || x.Art == "KlausurLoeschen" || x.Klassen.Count == 0 || Enthaelt(x.Klassen, kurz)) continue;
            // gemeinsame Lehrkraft (parallel identischer Unterricht) bzw. Kopplungszeile desselben Unterrichts
            if (!Ci.Equals(x.Fach, r.Fach) || (!Personen(x).Overlaps(eigene) && x.Unterricht != r.Unterricht)) continue;
            // verschiedene Unterrichte: beide stehen so im Stundenplan (keine verlegte Stunde, kein Ursprung einer Verlegung)
            if (x.Unterricht != r.Unterricht && !(eigeneAmPlatz && amPlatz(x))) continue;
            // Entfall: nur wegen einer Klassenabwesenheit (alle Klassen der Zeile abwesend) fehlt die Mitklasse
            if (x.Status == "entfall" && !x.Klassen.Where(c => c.Length > 0).All(c => klasseAbwesend(c, x.Stunde))) continue;
            var xr = x.Raeume.SelectMany(RaumListe).ToHashSet(Ci);
            if (x.Status != "entfall" && !xr.SetEquals(raeume)) continue;
            if (x.Status == "entfall" && xr.Count > 0 && raeume.Count > 0 && !xr.Overlaps(raeume)) continue;
            foreach (var kl in x.Klassen.Where(c => c.Length > 0 && !Enthaelt(r.Klassen, c)))
                da[kl] = (da.TryGetValue(kl, out var vorher) && vorher) || x.Status != "entfall";
        }
        if (da.Count == 0) return k;
        var liste = da.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => x.Value ? new Wert(x.Key) : new Wert("", x.Key, true)).ToList();
        return k with { Mitklassen = liste, Status = liste.Any(w => w.K.Length == 0) && k.Status == "regulaer" ? "geaendert" : k.Status };
    }

    /// <summary>
    /// Veranstaltung einer Klasse (Termin mit Klassen): regulärer Unterricht ohne Vertretung, dessen Klassen alle an der Veranstaltung
    /// teilnehmen, entfällt – auch wenn das Paket (z. B. aus einer älteren UntPlan-Version) dafür keinen Entfall enthält.
    /// </summary>
    internal static List<Karte> KlassenVeranstaltung(Stand s, DateOnly d, List<Karte> einzel)
    {
        var termine = s.Paket.Termine.Where(t => t.Art == "veranstaltung" && t.Klassen.Count > 0 && DateOnly.TryParse(t.Von, out var v) && DateOnly.TryParse(t.Bis, out var b)
            && d >= v && d <= b).ToList();
        if (termine.Count == 0) return einzel;
        bool Deckt(WebTermin t, int stunde)
        {
            // mehrtägig: am ersten Tag ab StundeVon, am letzten bis StundeBis, dazwischen ganztägig
            var erster = DateOnly.Parse(t.Von) == d;
            var letzter = DateOnly.Parse(t.Bis) == d;
            return (!erster || stunde >= t.StundeVon) && (!letzter || t.StundeBis < 1 || stunde <= t.StundeBis);
        }
        return einzel.Select(k =>
        {
            if (k.Status != "regulaer" || k.Vertretung.HasValue || k.Klassen.Count == 0 || k.Fach.Length == 0) return k;
            // anwesende Mitklassen (gemeinsame Stunde mit Klassen, die nicht teilnehmen): die Stunde findet statt
            var t = termine.FirstOrDefault(t => Deckt(t, k.Von) && k.Klassen.All(w => Enthaelt(t.Klassen, w.K))
                && !k.Mitklassen.Any(w => w.K.Length > 0 && !Enthaelt(t.Klassen, w.K)));
            // kein Vertretungstext (Titel der Veranstaltung) auf jeder entfallenen Stunde – die Information steht an der Veranstaltung
            return t is null ? k : k with { Status = "entfall", Art = "Entfall", Text = "", WegenVeranstaltung = true };
        }).ToList();
    }

    /// <summary>
    /// Abwesenheiten von Klassen am Tag d: Klassenabsenzen und Veranstaltungen mit Klassen (die Klasse nimmt teil, ist also nicht im
    /// Unterricht – wie im Desktop). <paramref name="ausVeranstaltung"/>: die aus Veranstaltungen abgeleiteten Einträge.
    /// </summary>
    private static List<WebAbsenz> KlassenAbsenzen(Stand s, DateOnly d, out HashSet<WebAbsenz> ausVeranstaltung)
    {
        var va = new HashSet<WebAbsenz>(ReferenceEqualityComparer.Instance);
        var liste = s.Paket.Absenzen.Where(a => a.Art == "klasse")
            .Concat(s.Paket.Termine.Where(t => t.Art == "veranstaltung" && t.Klassen.Count > 0)
                .SelectMany(t => t.Klassen.Select(kl => new WebAbsenz { Art = "klasse", Element = kl, Von = t.Von, Bis = t.Bis, StundeVon = t.StundeVon, StundeBis = t.StundeBis }))
                .Select(a => { va.Add(a); return a; }))
            .Where(a => DateOnly.TryParse(a.Von, out var v) && DateOnly.TryParse(a.Bis.Length > 0 ? a.Bis : a.Von, out var b) && d >= v && d <= b).ToList();
        ausVeranstaltung = va;
        return liste;
    }

    /// <summary>
    /// Pakete aus älteren UntPlan-Versionen: Fehlte nur ein Teil der Klassen einer gemeinsamen Stunde (Kopplungszeilen desselben Unterrichts
    /// bzw. parallel identischer Unterricht einer Lehrkraft, gleiches Fach und gleicher Raum), wurde die Zeile der abwesenden Klasse freigesetzt
    /// (Entfall) – im Plan der Lehrkraft verschwand die Stunde. Steht daneben noch reguläre Stunde der gemeinsamen Stunde mit einer anwesenden
    /// Klasse und sind alle Klassen der entfallenen Zeile abwesend, gilt die Zeile wieder als regulär; die abwesende Klasse markiert dann
    /// <see cref="KlassenAbwesenheit"/> (grüne Karte, Klasse durchgestrichen; im eigenen Plan „abwesend“).
    /// </summary>
    internal static List<Rohstunde> TeilfreisetzungenAufheben(Stand s, DateOnly d, List<Rohstunde> roh, Func<Rohstunde, bool> amPlatz)
    {
        var absenzen = KlassenAbsenzen(s, d, out _);
        if (absenzen.Count == 0) return roh;
        bool Abwesend(string klasse, int stunde) => absenzen.Any(a => Ci.Equals(a.Element, klasse) && StundeInAbsenz(a, d, stunde));
        string ArtVon(Rohstunde x) => x.Art.Length > 0 ? x.Art : x.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vv) && (vv.Art ?? "").Length > 0 ? vv.Art! : VeranstaltungsArt(x);
        static HashSet<string> Raeume(Rohstunde x) => x.Raeume.SelectMany(RaumListe).ToHashSet(Ci);
        static IEnumerable<string> Personen(Rohstunde x) => x.Lehrer.Concat(x.LehrerAlt ?? Array.Empty<string>()).Where(l => l.Length > 0 && l is not ("???" or "---" or "+" or "+++"));
        bool Gemeinsam(Rohstunde a, Rohstunde b) => a.Stunde == b.Stunde && Ci.Equals(a.Fach, b.Fach) && Raeume(a).SetEquals(Raeume(b))
            && ((a.Unterricht.HasValue && a.Unterricht == b.Unterricht) || (Personen(a).Intersect(Personen(b), Ci).Any() && amPlatz(a) && amPlatz(b)));
        return roh.Select(r =>
        {
            if (r.Status != "entfall" || !r.Unterricht.HasValue || r.Fach.Length == 0 || r.Klausur.HasValue || r.Klassen.Count == 0) return r;
            // nur Freisetzung bzw. Entfall wegen einer Veranstaltung der Klasse – kein Entfall aus anderen Gründen
            var art = ArtVon(r);
            if (!art.Contains("Freisetz", StringComparison.OrdinalIgnoreCase) && !(r.Veranstaltung.HasValue && !art.StartsWith("Veranst", StringComparison.OrdinalIgnoreCase))) return r;
            if (!r.Klassen.All(k => Abwesend(k, r.Stunde))) return r;
            var laeuft = roh.Any(x => !ReferenceEquals(x, r) && x.Status is "regulaer" or "vertreten" or "offen" && x.Klausur is null && Gemeinsam(x, r)
                && x.Klassen.Any(k => k.Length > 0 && !Abwesend(k, x.Stunde)));
            return laeuft ? r with { Status = "regulaer", Vertretung = null, Text = "", Art = "", LehrerAlt = null, Veranstaltung = null } : r;
        }).ToList();
    }

    /// <summary>
    /// Abwesende Klassen (Absenzen aus UntPlan bzw. Teilnahme an einer Veranstaltung) auf den Karten markieren – echte Entfälle und Veranstaltungen bleiben unverändert.
    /// Findet die Stunde für andere Klassen statt: im Plan der Lehrkraft, des Raums und der übrigen Klassen eine grüne Änderungskarte mit der
    /// abwesenden Klasse durchgestrichen im Label; im Plan der abwesenden Klasse Status „abwesend“ mit <see cref="Karte.KlasseAbwesend"/>.
    /// Sind alle Klassen abwesend, entfällt die Stunde.
    /// </summary>
    private static List<Karte> KlassenAbwesenheit(Stand s, DateOnly d, List<Karte> karten, string typ, string kurz)
    {
        var absenzen = KlassenAbsenzen(s, d, out var ausVeranstaltung);
        if (absenzen.Count == 0) return karten;
        bool Trifft(WebAbsenz a, int von, int bis) => Enumerable.Range(von, Math.Max(1, bis - von + 1)).Any(st => StundeInAbsenz(a, d, st));
        return karten.Select(k =>
        {
            if (k.Status is "entfall" or "veranstaltung" or "vorgemerkt" or "buchung") return k;
            // abwesende Mitklasse: im Plan der anderen Klasse durchgestrichen im grünen Label, Stunde geändert
            if (k.Mitklassen.Any(w => w.K.Length > 0 && absenzen.Any(a => Ci.Equals(a.Element, w.K) && Trifft(a, k.Von, k.Bis))))
                k = k with
                {
                    Mitklassen = k.Mitklassen.Select(w => w.K.Length > 0 && absenzen.Any(a => Ci.Equals(a.Element, w.K) && Trifft(a, k.Von, k.Bis)) ? new Wert("", w.K, true) : w).ToList(),
                    Status = k.Status == "regulaer" ? "geaendert" : k.Status,
                };
            // Veranstaltungen betreffen nur Unterricht (nicht die Veranstaltung selbst bzw. andere Termine ohne Unterricht)
            var treffer = absenzen.Where(a => k.Klassen.Any(w => Ci.Equals(w.K, a.Element)) && Trifft(a, k.Von, k.Bis) && (k.Unterricht.HasValue || !ausVeranstaltung.Contains(a))).ToList();
            if (treffer.Count == 0) return k;
            var grund = treffer.Select(a => a.Grund).FirstOrDefault(g => !string.IsNullOrWhiteSpace(g));
            var weg = treffer.Select(a => a.Element).ToHashSet(Ci);
            // alle Klassen der Stunde abwesend (auch keine anwesende Mitklasse): die Stunde entfällt (wie ein Entfall aus der Vertretungsplanung)
            var andereDa = k.Klassen.Any(w => w.K.Length > 0 && !weg.Contains(w.K)) || k.Mitklassen.Any(w => w.K.Length > 0);
            // alle wegen Veranstaltungen: Entfall ohne Text wie bei KlassenVeranstaltung (die Information steht an der Veranstaltung)
            if (k.Klassen.Count > 0 && !andereDa && treffer.All(ausVeranstaltung.Contains))
                return k with
                {
                    Status = "entfall", Art = "Entfall", Text = "", WegenVeranstaltung = true, VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null,
                    VerlegungNach = null, Zusaetzlich = false,
                };
            if (k.Klassen.Count > 0 && !andereDa)
                return k with
                {
                    Status = "entfall", Art = "Klasse abwesend", VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null, VerlegungNach = null, Zusaetzlich = false,
                    AbwesendeKlassen = k.Klassen.Select(w => w.K).ToList(), AbwesendText = grund is null ? "Klasse abwesend" : $"Klasse abwesend: {grund}",
                };
            var abwesend = treffer.Select(a => k.Klassen.First(w => Ci.Equals(w.K, a.Element)).K).Distinct(Ci).ToList();
            var text = grund is null ? "abwesend" : $"abwesend: {grund}";
            // Plan der abwesenden Klasse selbst: die Stunde läuft ohne sie weiter – wie „Lehrkraft abwesend“ (kein Entfall)
            if (typ == Elementtyp.Klasse && weg.Contains(kurz) && k.Status is "regulaer" or "geaendert" or "offen")
                return k with
                {
                    Status = "abwesend", KlasseAbwesend = true, AbwesendeKlassen = abwesend, AbwesendText = text,
                    VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null, VerlegungNach = null, Zusaetzlich = false,
                };
            // Lehrer-, Raum- und Klassenplan der übrigen Klassen: grüne Änderungskarte, die abwesende Klasse durchgestrichen im Label
            return k with { AbwesendeKlassen = abwesend, AbwesendText = text, Status = k.Status == "regulaer" ? "geaendert" : k.Status };
        }).ToList();
    }

    /// <summary>
    /// Räume einer Stunde nach einer Raumbuchung (neu = vollständige neue Raumliste): ersetzte Räume als „alt → neu“,
    /// zusätzliche Räume als neuer Wert, entfernte Räume durchgestrichen.
    /// </summary>
    /// <summary>Räume aus einem Feld wie „D017,C151“ bzw. „D017, C151“.</summary>
    internal static List<string> RaumListe(string? text) =>
        (text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(Ci).ToList();

    internal static List<Wert> RaeumeNachBuchung(List<Wert> bisher, IReadOnlyList<string> neu)
    {
        // ursprünglicher Raum je bisherigem Wert (bei schon geändertem Raum der Wert vor der Änderung)
        var entfernt = bisher.Where(w => w.K.Length > 0 && !Enthaelt(neu, w.K)).Select(w => w.Alt is { Length: > 0 } a ? a : w.K).Distinct(Ci).ToList();
        var res = new List<Wert>();
        var j = 0;
        foreach (var x in neu.Where(x => x.Length > 0).Distinct(Ci))
            res.Add(bisher.FirstOrDefault(w => Ci.Equals(w.K, x)) ?? new Wert(x, j < entfernt.Count ? entfernt[j++] : null, true));
        for (; j < entfernt.Count; j++) res.Add(new Wert("", entfernt[j], true));
        // wie im Original („C007, +C101“): reguläre und geänderte Räume zuerst, rein hinzugefügte Räume („+“) dahinter
        return res.Where(w => !(w.Neu && w.K.Length > 0 && string.IsNullOrEmpty(w.Alt))).Concat(res.Where(w => w.Neu && w.K.Length > 0 && string.IsNullOrEmpty(w.Alt))).ToList();
    }

    /// <summary>Vertretung mit anderem Fach (die Stunde findet mit neuem Fach statt): in jedem Plan eine neue, zusätzliche Stunde.</summary>
    internal static bool IstFachwechsel(Karte k) => k.Status is "geaendert" or "offen" && !string.IsNullOrEmpty(k.FachAlt) && !Ci.Equals(k.FachAlt, k.Fach);

    /// <summary>
    /// Fachwechsel wie im Original: Eine Vertretung mit anderem Fach ist immer ein neuer, paralleler Block (grün, neues Fach mit dessen
    /// Fachfarbe, das bisherige Fach in <see cref="Karte.FachAlt"/> für die Details); daneben erscheint die ursprüngliche Stunde als Entfall
    /// (altes Fach mit der Farbe des alten Fachs, ursprüngliche Lehrkräfte und Räume, ohne Text). Im Lehrerplan nur, wenn die Lehrkraft
    /// die ursprüngliche Stunde gehalten hätte.
    /// </summary>
    internal static Karte? Fachwechsel(Stand s, Karte k, string typ, string kurz)
    {
        if (!IstFachwechsel(k)) return null;
        static List<Wert> Urspruenglich(IEnumerable<Wert> l) => l.Select(w => w.Alt is { Length: > 0 } a ? a : w.K).Where(x => x.Length > 0).Distinct(Ci).Select(x => new Wert(x)).ToList();
        var lehrer = Urspruenglich(k.Lehrer);
        var raeume = Urspruenglich(k.Raeume);
        if (typ == Elementtyp.Lehrer && !lehrer.Any(w => Ci.Equals(w.K, kurz))) return null;
        if (typ == Elementtyp.Raum && !raeume.Any(w => Ci.Equals(w.K, kurz))) return null;
        s.Faecher.TryGetValue(k.FachAlt!, out var altesFach);
        return k with
        {
            Status = "entfall", Fach = k.FachAlt!, FachAlt = null, FachName = altesFach?.Name is { Length: > 0 } n ? n : k.FachAlt!, Farbe = altesFach?.Farbe ?? "",
            Lehrer = lehrer, Raeume = raeume,
            Klassen = k.Klassen.Select(w => new Wert(w.Alt is { Length: > 0 } a ? a : w.K)).Where(w => w.K.Length > 0).ToList(),
            Art = "Entfall", Text = "", Unterricht = null, VerlegungsZeile = false, VerlegungsSeite = null, VerlegungVon = null, VerlegungNach = null,
            // die ursprüngliche Stunde trägt die Schülergruppe ihres Unterrichts (nicht die der neuen Stunde)
            Gruppe = k.Unterricht is int fu && GruppeDesUnterrichts(s, fu, k.FachAlt!, lehrer.Select(w => w.K)) is { Length: > 0 } ug ? ug : k.Gruppe,
            Zusaetzlich = false, VertretungOffen = false, LehrerAbwesend = false, Mitklassen = new(), NotizSchueler = "", NotizLehrer = "", HausaufgabeFaellig = false,
            Online = false, OnlineLink = "",
        };
    }

    /// <summary>
    /// Kopplung, in der nur ein Teil entfällt (z. B. „SN, CS, SZ“, nur SN entfällt): Die Stunde findet für die übrigen statt – keine rote
    /// Entfall-Karte daneben, sondern eine grüne Änderungskarte mit dem entfallenen Element durchgestrichen im Label (Lehrkraft
    /// { K = "", Alt = "SN", Neu = true }; eine nur dort stehende Klasse ebenso als Mitklasse). Gleiche Stunde heißt: gleiche Zeit, gleiches
    /// Fach und gleiche Räume laut Stundenplan wie eine stattfindende Zeile (wie beim Zusammenfassen in <see cref="Kopplungen"/>). Nicht bei
    /// Verlegung, Prüfung, Veranstaltung, Klassenabwesenheit, Bereitschaft und Zusatzstunden. Entfallen alle Elemente, bleibt es ein Entfall.
    /// </summary>
    internal static List<Karte> TeilentfallInKopplung(List<Karte> einzel)
    {
        static bool Kandidat(Karte k) => k.Unterricht is int && k.Fach.Length > 0 && k.Verlegung is null && k.Klausur is null && !k.WegenVeranstaltung
                                         && !k.Bereitschaft && !k.Zusaetzlich && k.AbwesendeKlassen.Count == 0 && k.Art != "Klasse abwesend";
        static string Raeume(Karte k) => string.Join(",", k.Raeume.Select(w => (w.Alt is { Length: > 0 } a ? a : w.Plus ? "" : w.K).ToLowerInvariant()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal));
        static string Schluessel(Karte k) => $"{k.Datum}|{k.Von}|{k.Bis}|{(string.IsNullOrEmpty(k.FachAlt) ? k.Fach : k.FachAlt).ToLowerInvariant()}|{k.Fach.ToLowerInvariant()}|{Raeume(k)}";
        var entfall = einzel.Where(k => k.Status == "entfall" && Kandidat(k)).ToList();
        if (entfall.Count == 0) return einzel;
        var res = einzel.ToList();
        foreach (var e in entfall)
        {
            var sk = Schluessel(e);
            var ziele = res.Where(k => k.Status is "regulaer" or "geaendert" or "offen" && Kandidat(k) && Schluessel(k) == sk).ToList();
            if (ziele.Count == 0) continue;
            var ziel = ziele.FirstOrDefault(k => k.Unterricht == e.Unterricht) ?? ziele[0];
            bool Steht(string kuerzel, Func<Karte, IEnumerable<Wert>> werte) => ziele.Any(z => werte(z).Any(w => Ci.Equals(w.K, kuerzel) || Ci.Equals(w.Alt, kuerzel)));
            var lehrer = e.Lehrer.Select(w => w.K.Length > 0 ? w.K : w.Alt ?? "").Where(l => l.Length > 0 && !IstPlatzhalter(l) && !Steht(l, z => z.Lehrer)).Distinct(Ci).ToList();
            var klassen = e.Klassen.Select(w => w.K).Where(c => c.Length > 0 && !Steht(c, z => z.Klassen.Concat(z.Mitklassen))).Distinct(Ci).ToList();
            // nichts, was wegfällt (gleiche Lehrkraft und Klasse): wie bisher
            if (lehrer.Count == 0 && klassen.Count == 0) continue;
            var i = res.FindIndex(k => ReferenceEquals(k, ziel));
            res[i] = ziel with
            {
                Status = ziel.Status == "regulaer" ? "geaendert" : ziel.Status,
                Lehrer = ziel.Lehrer.Concat(lehrer.Select(l => new Wert("", l, true))).ToList(),
                Mitklassen = ziel.Mitklassen.Concat(klassen.Select(c => new Wert("", c, true))).ToList(),
            };
            res.RemoveAll(k => ReferenceEquals(k, e));
        }
        return res;
    }

    /// <summary>
    /// Kopplungen: Stunden zur selben Zeit werden nur dann auf einer Karte zusammengefasst, wenn Fach UND Raum gleich sind –
    /// dann stehen alle Lehrkräfte und Klassen auf der Karte. Gekoppelte Stunden mit unterschiedlichen Fächern (z. B. KR und ER)
    /// oder in unterschiedlichen Räumen bleiben einzelne Karten. Entfall und abgegebene Stunden werden nur untereinander zusammengefasst.
    /// </summary>
    internal static List<Karte> Kopplungen(List<Karte> einzel)
    {
        static string Gruppe(string status) => status is "regulaer" or "geaendert" or "offen" ? "laeuft" : status;
        // Zuordnung nach Fach und Räumen laut Stundenplan (vor Änderungen): Blöcke einer Kopplung, die getrennt waren, bleiben auch nach
        // einer Vertretung bzw. Raumänderung getrennt nebeneinander (z. B. KR nach R106 zu ER verlegt) – es fällt nie ein Block weg
        static string Raeume(Karte k) => string.Join(",", k.Raeume.Select(w => (w.Alt is { Length: > 0 } a ? a : w.Plus ? "" : w.K).ToLowerInvariant()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal));
        // … und nach den Räumen, in denen die Stunde jetzt stattfindet: Zeilen, die vorher einen Block bildeten, nach einer Raumänderung nur
        // einer Zeile aber in verschiedenen Räumen sind, bleiben getrennte Blöcke (je Block der neue Raum als Label wie bei einer Einzelstunde,
        // nie „R200 (statt B117), B117“ auf einer Karte)
        static string Jetzt(Karte k) => string.Join(",", k.Raeume.Select(w => w.K.ToLowerInvariant()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal));
        static string Fach(Karte k) => (string.IsNullOrEmpty(k.FachAlt) ? k.Fach : k.FachAlt).ToLowerInvariant();
        static List<Wert> Vereinigen(IEnumerable<Wert> l) => l.GroupBy(w => (w.K.ToLowerInvariant(), (w.Alt ?? "").ToLowerInvariant())).Select(g => g.First()).ToList();
        var res = new List<Karte>();
        // Zusatzstunde ohne Unterricht mehrerer Lehrkräfte (je Lehrkraft eine Zeile, z. B. Sondereinsatz): gleiche Zeit, gleiches (auch leeres)
        // Fach, gleiche Räume und Klassen (ohne Fach auch gleicher Text) ergeben ebenfalls eine gemeinsame Karte mit allen Beteiligten
        static string Klassen(Karte k) => string.Join(",", k.Klassen.Select(w => w.K.ToLowerInvariant()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal));
        // verlegte Stunden (Ursprung bzw. Ziel) nur mit gleich verlegten Stunden: eine reguläre Stunde derselben Zeit bekommt nie das
        // Verlegungssymbol (und die verlegte Stunde verliert es nicht)
        foreach (var g in einzel.GroupBy(k => k.Unterricht is int && k.Fach.Length > 0
                     ? $"{k.Datum}|{k.Von}|{k.Bis}|{Gruppe(k.Status)}|{Fach(k)}|{k.Fach.ToLowerInvariant()}|{Raeume(k)}|{(Gruppe(k.Status) == "laeuft" ? Jetzt(k) : "")}|{k.Verlegung}"
                     : k.Unterricht is null && k.Zusaetzlich && k.Status == "geaendert" && k.Verlegung is null && k.Klausur is null
                       && (k.Fach.Length > 0 || Klassen(k).Length > 0 || k.Text.Trim().Length > 0)
                         ? $"zusatz|{k.Datum}|{k.Von}|{k.Bis}|{Fach(k)}|{Raeume(k)}|{Klassen(k)}|{(k.Fach.Length > 0 ? "" : k.Text.Trim().ToLowerInvariant())}"
                         : Guid.NewGuid().ToString()))
        {
            var liste = g.ToList();
            if (liste.Count == 1) { res.AddRange(liste); continue; }
            var f = liste[0];
            var texte = liste.Select(x => x.Text).Where(x => x.Length > 0).Distinct().ToList();
            // zusätzlich, wenn alle Zeilen zusätzlich sind oder eine Zeile ein Sondereinsatz ist (z. B. zweite Lehrkraft zu einer
            // regulären Stunde): dann gilt die Art des Sondereinsatzes; sonst Art bevorzugt von den regulären Zeilen
            var sonder = liste.FirstOrDefault(x => x.Zusaetzlich && Karte.IstSondereinsatzArt(x.Art));
            var zusatz = sonder is not null || liste.All(x => x.Zusaetzlich);
            res.Add(f with
            {
                Zusaetzlich = zusatz,
                VerlegungsZeile = liste.Any(x => x.VerlegungsZeile),
                VerlegungsSeite = liste.Select(x => x.VerlegungsSeite).FirstOrDefault(x => x != null),
                VerlegungVon = liste.Select(x => x.VerlegungVon).FirstOrDefault(x => x != null),
                VerlegungNach = liste.Select(x => x.VerlegungNach).FirstOrDefault(x => x != null),
                Status = liste.Any(x => x.Status == "offen") ? "offen" : liste.Any(x => x.Status == "geaendert") ? "geaendert" : f.Status,
                FachAlt = liste.Select(x => x.FachAlt).FirstOrDefault(x => !string.IsNullOrEmpty(x)),
                // Klassen in ihrer Reihenfolge (alphabetisch) – auch eine abwesende Klasse steht an ihrem Platz in der Reihe
                Klassen = Vereinigen(liste.SelectMany(x => x.Klassen)).OrderBy(w => w.K.Length > 0 ? w.K : w.Alt ?? "", StringComparer.OrdinalIgnoreCase).ToList(),
                Lehrer = LehrerEinmal(Vereinigen(liste.SelectMany(x => x.Lehrer))),
                Raeume = Vereinigen(liste.SelectMany(x => x.Raeume)),
                Art = sonder?.Art ?? liste.Where(x => zusatz || !x.Zusaetzlich).Select(x => x.Art).FirstOrDefault(x => x.Length > 0) ?? liste.Select(x => x.Art).FirstOrDefault(x => x.Length > 0) ?? "",
                Text = string.Join(" · ", texte),
                Vertretung = liste.Select(x => x.Vertretung).FirstOrDefault(x => x.HasValue),
                VertretungOffen = liste.Any(x => x.VertretungOffen),
                Mitklassen = Vereinigen(liste.SelectMany(x => x.Mitklassen)).Where(w => !liste.Any(x => x.Klassen.Any(kl => Ci.Equals(kl.K, w.K.Length > 0 ? w.K : w.Alt)))).ToList(),
            });
        }
        return res;
    }

    /// <summary>
    /// Jede Lehrkraft je Rolle nur einmal auf der Karte: doppelt ist nur derselbe Wert in derselben Rolle (schlicht bzw. hinzugekommen
    /// zweimal, dieselbe Vertretung zweimal). Nimmt eine beteiligte Lehrkraft regulär teil UND vertritt zusätzlich eine abwesende Kollegin
    /// derselben Kopplung, steht sie zweimal da – schlicht für den eigenen Teil und als Label für die Vertretung („CS, SZ [CS]“); der
    /// schlichte Wert steht dabei vor dem Label. Werte ohne Kürzel (abwesend, offen) bleiben unverändert.
    /// </summary>
    public static List<Wert> LehrerEinmal(IEnumerable<Wert> lehrer)
    {
        static bool Label(Wert w) => !string.IsNullOrEmpty(w.Alt);
        var res = new List<Wert>();
        foreach (var w in lehrer)
        {
            if (w.K.Length == 0) { res.Add(w); continue; }
            // gleiche Rolle: schlicht/hinzugekommen bzw. Vertretung derselben Lehrkraft
            var i = res.FindIndex(x => Ci.Equals(x.K, w.K) && Label(x) == Label(w) && (!Label(w) || Ci.Equals(x.Alt, w.Alt)));
            if (i >= 0)
            {
                if (!Label(w) && w.Neu && !res[i].Neu) res[i] = w;
                continue;
            }
            // schlichter Wert einer Lehrkraft, die schon als Vertretung dasteht: vor das Label
            var j = Label(w) ? -1 : res.FindIndex(x => Ci.Equals(x.K, w.K) && Label(x));
            if (j >= 0) res.Insert(j, w);
            else res.Add(w);
        }
        return res;
    }

    /// <summary>Veranstaltungskarte um Räume, Lehrkräfte (und Klassen) der zugehörigen Veranstaltung aus den Terminen ergänzen.</summary>
    private static Karte MitTermin(Stand s, DateOnly d, Karte k, Func<string, bool> abwesend)
    {
        // die Veranstaltung der Karte selbst (nicht eine andere mit gleichem Titel am selben Tag); ältere Pakete ohne Bezug: nach Titel
        var t = k.VeranstaltungId is int vid
            ? s.Paket.Termine.FirstOrDefault(x => x.Art != "klausur" && x.Id == vid)
            : s.Paket.Termine.FirstOrDefault(x => x.Art != "klausur" && Ci.Equals(x.Titel.Trim(), k.Text.Trim()) &&
                                                  DateOnly.TryParse(x.Von, out var v) && DateOnly.TryParse(x.Bis, out var b) && d >= v && d <= b);
        if (t is null) return k;
        var raeume = k.Raeume.Concat(t.Raeume.Where(r => !k.Raeume.Any(w => Ci.Equals(w.K, r))).Select(r => new Wert(r))).ToList();
        var klassen = k.Klassen.Count > 0 ? k.Klassen : t.Klassen.Select(x => new Wert(x)).ToList();
        // alle teilnehmenden Lehrkräfte der Veranstaltung (nicht nur die des angezeigten Plans)
        // (ohne Lehrkräfte, die an diesem Tag aus der Veranstaltung entfernt wurden; ältere Pakete: ohne abwesende Lehrkräfte)
        // Steht eine Teilnehmerin nur als Vertretung (Label) auf der Karte, kommt sie zusätzlich schlicht dazu: SN nimmt regulär teil UND
        // vertritt SZ → „SN, [SN]“ (schlicht vor dem Label)
        var lehrer = LehrerEinmal(k.Lehrer.Concat(t.Lehrer.Where(l => !(AusVeranstaltungEntfernt(t, d, l) ?? abwesend(l)) && !k.Lehrer.Any(w => Ci.Equals(w.K, l) && string.IsNullOrEmpty(w.Alt)))
            .Select(l => new Wert(l))));
        return k with { Raeume = raeume, Klassen = klassen, Lehrer = lehrer };
    }

    /// <summary>
    /// Der Raum einer Veranstaltung bzw. einer zusätzlichen Unterrichtsstunde (Marker „+“, z. B. Sondereinsatz; nicht Verlegung) ist ein
    /// hinzugefügter Wert (die Stunde kommt zum Plan hinzu): { K = Raum, Neu = true } – Web „+A103“-Label (wie in der Vorlage „+B003“),
    /// Apps grünes Label ohne „+“; die Zusatzkarte trägt dann unter dem „+“ auch das Änderungssymbol. Ersetzte bzw. entfernte Räume
    /// (Alt gesetzt) bleiben unverändert. Lehrkräfte einer Zusatzstunde stehen dagegen weiter schlicht da (siehe <see cref="ZusatzLehrer"/>).
    /// </summary>
    public static Karte RaeumeHinzugefuegt(Karte k) => RaeumeHinzugefuegt(k, Array.Empty<string>());

    /// <summary>Wie oben; <paramref name="bleibt"/> = Räume, die schon die ersetzte Stunde hatte (kein „+“).</summary>
    internal static Karte RaeumeHinzugefuegt(Karte k, IReadOnlyCollection<string> bleibt) => k.Status != "veranstaltung" && !k.IstZusatz ? k
        : k with { Raeume = k.Raeume.Select(w => w.K.Length > 0 && string.IsNullOrEmpty(w.Alt) && !w.Neu && !bleibt.Contains(w.K, Ci) ? w with { Neu = true } : w).ToList() };

    /// <summary>
    /// Räume der Zusatzstunden als hinzugefügt markieren (siehe <see cref="RaeumeHinzugefuegt(Karte)"/>) – außer einem Raum, den die zur
    /// selben Zeit entfallene bzw. abgegebene Stunde schon hatte (z. B. Fachänderung im selben Raum: der Raum bleibt, kein „+“).
    /// </summary>
    internal static List<Karte> ZusatzRaeume(List<Karte> karten) => karten.Select(k => !k.IstZusatz ? k
        : RaeumeHinzugefuegt(k, karten.Where(x => !ReferenceEquals(x, k) && x.Datum == k.Datum && x.Von <= k.Bis && x.Bis >= k.Von && x.Status is "entfall" or "abwesend")
            .SelectMany(x => x.Raeume).Select(w => w.K.Length > 0 ? w.K : w.Alt ?? "").Where(r => r.Length > 0).ToList())).ToList();

    /// <summary>
    /// Veranstaltungen, die ausdrücklich für dieses Element gelten (nicht schulweit) und noch nicht als Karte vorhanden sind –
    /// für die Tagesübersicht, damit z. B. ein Raum mit Veranstaltung dort erscheint.
    /// </summary>
    public List<Karte> EreignisKarten(Stand s, DateOnly d, string typ, string kurz, IReadOnlyCollection<Karte> vorhanden)
    {
        var zeiten = s.Paket.Zeitraster.Stunden.ToDictionary(z => z.Nr);
        return Ereignisse(s, d, typ, kurz)
            .Where(e => e.Klassen.Count + e.Lehrer.Count + e.Raeume.Count > 0 && !vorhanden.Any(k => k.Status == "veranstaltung" && Ci.Equals(k.Text, e.Titel)))
            .Select(e => new Karte(Iso(d), e.Von, e.Bis, zeiten.TryGetValue(e.Von, out var a) ? a.Beginn : "", zeiten.TryGetValue(e.Bis, out var b) ? b.Ende : "",
                "veranstaltung", "", null, "", "", e.Klassen.Select(x => new Wert(x)).ToList(),
                e.Lehrer.Select(x => new Wert(x)).ToList(), e.Raeume.Select(x => new Wert(x, Neu: true)).ToList(),
                "Veranstaltung", e.Titel, null, null, ""))
            .ToList();
    }

    /// <summary>Raumbuchung bzw. Raumänderung aus einer Buchung – erzeugt nie eine Vertretung, einen Vertretungstext oder eine Änderungsart.</summary>
    public static bool IstBuchung(string? art) => !string.IsNullOrEmpty(art) &&
        (art.StartsWith("Raumbuchung", StringComparison.OrdinalIgnoreCase) || art.StartsWith("Buchung", StringComparison.OrdinalIgnoreCase) ||
         art.StartsWith("Raumänderung (vorgemerkt)", StringComparison.OrdinalIgnoreCase));

    /// <summary>Klausur bzw. Prüfung – eigener Status „klausur“, nie eine Vertretung.</summary>
    public static bool IstKlausur(string? art) => !string.IsNullOrEmpty(art) &&
        (art.StartsWith("Klausur", StringComparison.OrdinalIgnoreCase) || art.StartsWith("Prüfung", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Zusatzzeile einer Veranstaltung, deren Vertretungszeile nicht im Paket steht (Veranstaltung ohne Lehrkräfte – der Vertretungsplan
    /// des Desktops führt sie nicht): an der Veranstaltungs-Id erkennbar, Art „Veranstaltung“ – sonst wäre es eine Zusatzstunde ohne
    /// Lehrkraft („---“).
    /// </summary>
    private static string VeranstaltungsArt(Rohstunde r) =>
        r.Status == "zusaetzlich" && r.Veranstaltung.HasValue && !r.Unterricht.HasValue && r.Klausur is null ? "Veranstaltung" : "";

    /// <summary>Platzhalter statt einer Lehrkraft („---“, „???“, „+“, „+++“) – nie auf einer Veranstaltung.</summary>
    public static bool IstPlatzhalter(string? kurz) => (kurz ?? "").Trim() is "---" or "???" or "+" or "+++" or "?";

    /// <summary>
    /// Vertretungszeile einer Veranstaltung – unabhängig von der Bezeichnung der Art (im Desktop umbenennbar, z. B. „Veranst.“, „Ausflug“):
    /// Veranstaltungs-Id der Zeile (nur Veranstaltungszeilen tragen sie) bzw. Art „Veranst…“.
    /// </summary>
    public static bool IstVeranstaltungsVertretung(WebVertretung? v) =>
        v != null && (v.Veranstaltung.HasValue || (v.Art ?? "").StartsWith("Veranst", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Stunde einer Veranstaltung (zusätzliche Zeile ohne Unterricht): eigene Art „Veranst…“ (z. B. Aktivität aus einer Buchung), sonst
    /// Veranstaltungs-Id der Stunde bzw. ihrer Vertretung – so bleibt sie eine Veranstaltung, auch wenn die Art im Desktop anders heißt;
    /// sonst würde sie zur Zusatzstunde ohne Lehrkraft („---“).
    /// </summary>
    internal static bool IstVeranstaltungsStunde(Stand s, Rohstunde r)
    {
        if (r.Status != "zusaetzlich" || r.Klausur.HasValue) return false;
        if (r.Art.Length > 0) return r.Art.StartsWith("Veranst", StringComparison.OrdinalIgnoreCase);
        WebVertretung? v = r.Vertretung is int vid && s.Vertretungen.TryGetValue(vid, out var vx) ? vx : null;
        if ((v?.Art ?? "").StartsWith("Veranst", StringComparison.OrdinalIgnoreCase)) return true;
        return !r.Unterricht.HasValue && (r.Veranstaltung.HasValue || v?.Veranstaltung is not null);
    }

    private Karte KarteBauen(Stand s, DateOnly d, string typ, string kurz, Rohstunde r, WebVertretung? v, Dictionary<int, WebStundenzeit> zeiten)
    {
        var art = r.Art.Length > 0 ? r.Art : v != null && (v.Art ?? "").Length > 0 ? v.Art! : VeranstaltungsArt(r);
        // Buchungen (Raum) und Klausuren sind keine Vertretungen: kein Status „geändert“, keine Vertretungsart, kein Vertretungstext
        var buchung = r.Status == "vertreten" && IstBuchung(art);
        var klausur = r.Status == "vertreten" && IstKlausur(art);
        var status = buchung ? (IstBereitschaft(s, r.Fach) ? "bereitschaft" : "regulaer") : klausur ? "klausur" : r.Status switch
        {
            "entfall" => "entfall",
            "offen" => "offen",
            "vertreten" => "geaendert",
            "zusaetzlich" when art.StartsWith("Klausur", StringComparison.OrdinalIgnoreCase) => "klausur",
            "zusaetzlich" when art.StartsWith("Raumbuchung", StringComparison.OrdinalIgnoreCase) => "buchung",
            "zusaetzlich" when art.StartsWith("Veranst", StringComparison.OrdinalIgnoreCase) || IstVeranstaltungsStunde(s, r) => "veranstaltung",
            "zusaetzlich" => "geaendert",
            "vorgemerkt" => "vorgemerkt",
            _ => IstBereitschaft(s, r.Fach) ? "bereitschaft" : "regulaer",
        };
        var fach = r.Fach;
        string? fachAlt = null;
        if (v != null && v.NeuesFach.Length > 0 && v.Fach.Length > 0 && !Ci.Equals(v.NeuesFach, v.Fach) && status != "entfall")
        {
            fach = v.NeuesFach;
            fachAlt = v.Fach;
        }
        if (fach.Length == 0 && v != null) fach = v.NeuesFach.Length > 0 ? v.NeuesFach : v.Fach;
        // Fachänderung auch ohne neues Fach in der Vertretungszeile (ältere bzw. nachbearbeitete Exporte): Fach der Stunde weicht vom Fach
        // der Vertretung bzw. – wenn es im Unterricht gar nicht vorkommt – vom Fach der Zeile laut Stundenplan ab
        if (fachAlt is null && r.Status is "vertreten" or "offen" && status is "geaendert" or "offen" && fach.Length > 0 && r.Unterricht is int fu)
        {
            var regel = s.Unterricht.TryGetValue(fu, out var fun) ? fun.Zeilen : new List<WebZeile>();
            var bisherLehrer = (r.LehrerAlt ?? Array.Empty<string>()).Concat(v != null && v.Lehrer.Length > 0 ? new[] { v.Lehrer } : Array.Empty<string>()).ToList();
            var vorher = v != null && v.Fach.Length > 0 && v.NeuesFach.Length == 0 ? v.Fach
                : regel.Count > 0 && !regel.Any(z => Ci.Equals(z.Fach, fach))
                    ? regel.FirstOrDefault(z => bisherLehrer.Contains(z.Lehrer, Ci))?.Fach ?? (regel.Select(z => z.Fach).Distinct(Ci).Count() == 1 ? regel[0].Fach : null)
                    : null;
            if (!string.IsNullOrEmpty(vorher) && !Ci.Equals(vorher, fach)) fachAlt = vorher;
        }

        var lehrer = r.Lehrer.Select(l => new Wert(l)).ToList();
        var raeume = r.Raeume.Select(x => new Wert(x)).ToList();
        // Vertretung ohne Lehrkraft („+++“): die Stunde findet statt, die bisherige Lehrkraft steht durchgestrichen in der grünen Plakette
        var bisher = v != null && v.Lehrer.Length > 0 ? new List<string> { v.Lehrer } : r.LehrerAlt?.Where(x => x.Length > 0).ToList() ?? new List<string>();
        // Prüfung mit abwesender Aufsicht ohne Vertretung: die Prüfung findet statt, die Aufsicht ist offen (bisherige Aufsicht durchgestrichen)
        var aufsichtOffen = r.Status == "zusaetzlich" && r.Klausur.HasValue && r.Lehrer.Count == 0 && bisher.Count > 0;
        var ohneLehrer = (r.Status == "vertreten" && r.Lehrer.Count == 0 && bisher.Count > 0 && (v is null || v.Vertreter is "" or "+" or "+++")) || aufsichtOffen;
        if (ohneLehrer)
            lehrer = bisher.Select(x => new Wert("", x, true)).ToList();
        // offene Lehrervertretung: die abwesende Lehrkraft steht durchgestrichen im grünen Label ({ k: "", alt: "FIS", neu: true })
        var lehrerOffen = status == "offen" && (v != null || bisher.Count > 0);
        if (lehrerOffen)
        {
            var abwesend = bisher.Count > 0 ? bisher : r.Lehrer.Where(x => x.Length > 0 && x != "???").ToList();
            var weg = abwesend.Count > 0 ? abwesend.Distinct(Ci).Select(x => new Wert("", x, true)).ToList() : new List<Wert> { new("", null, true) };
            // Koppelstunde: anwesende Lehrkräfte derselben Stunde bleiben erhalten (nur die abwesende steht durchgestrichen)
            var anwesend = bisher.Count > 0 ? r.Lehrer.Where(x => x.Length > 0 && x is not ("???" or "---" or "+" or "+++") && !Enthaelt(abwesend, x)).Distinct(Ci).Select(x => new Wert(x)).ToList() : new List<Wert>();
            lehrer = anwesend.Concat(weg).ToList();
        }
        if (v != null)
        {
            if (lehrerOffen) { }
            else if (ohneLehrer) { }
            // (auch Prüfung mit vertretener Aufsicht: Vertretung führt die Aufsicht, bisherige Aufsicht durchgestrichen)
            else if (status is "geaendert" or "klausur" && v.Lehrer.Length > 0 && v.Vertreter.Length > 0 && v.Vertreter is not ("+" or "+++" or "---" or "???") && !Ci.Equals(v.Lehrer, v.Vertreter))
            {
                lehrer = lehrer.Select(l => Ci.Equals(l.K, v.Vertreter) ? new Wert(l.K, v.Lehrer, true) : l).ToList();
                if (!lehrer.Any(l => l.Neu)) lehrer.Insert(0, new Wert(v.Vertreter, v.Lehrer, true));
            }
            else if (status == "entfall" && lehrer.Count == 0 && v.Lehrer.Length > 0)
                lehrer.Add(new Wert(v.Lehrer));
            // mehrere Räume kommen als „D017,C151“: einzeln vergleichen – unveränderte Räume bleiben, ersetzte als „alt → neu“,
            // zusätzliche als neuer Raum, entfernte durchgestrichen (keine doppelten Räume)
            var alteR = RaumListe(v.Raum);
            var neueR = RaumListe(v.NeuerRaum);
            if (status != "entfall" && neueR.Count > 0 && alteR.Count > 0 && !(alteR.Count == neueR.Count && alteR.All(x => neueR.Contains(x, Ci))) && v.NeuerRaum != "???")
            {
                if (neueR.Count == 1 && alteR.Count == 1)
                {
                    // hat die Stunde den bisherigen Raum weiterhin (beide Räume), ist der neue Raum hinzugekommen („+C101“), kein Ersatz
                    var ersetzt = raeume.Any(x => Ci.Equals(x.K, alteR[0])) ? null : alteR[0];
                    raeume = raeume.Select(x => Ci.Equals(x.K, neueR[0]) ? new Wert(x.K, ersetzt, true) : x).ToList();
                    if (!raeume.Any(x => x.Neu)) raeume.Insert(0, new Wert(neueR[0], ersetzt, true));
                }
                else raeume = RaeumeNachBuchung(alteR.Select(x => new Wert(x)).ToList(), neueR);
            }
            else if (raeume.Count == 0 && (v.Raum.Length > 0 || v.NeuerRaum.Length > 0))
                raeume.Add(new Wert(v.NeuerRaum.Length > 0 && status != "entfall" ? v.NeuerRaum : v.Raum));
            // Raum gelöscht bzw. für einen anderen Unterricht freigegeben (ältere Exporte ohne „???“): die vertretene Stunde hat keinen
            // Raum mehr, die Vertretung nennt aber weiter den bisherigen Raum als neuen – bisheriger Raum durchgestrichen im grünen Label
            var raumWeg = status == "geaendert" && r.Status == "vertreten" && r.Raeume.Count == 0 && alteR.Count > 0
                          && alteR.Count == neueR.Count && alteR.All(x => neueR.Contains(x, Ci));
            if (raumWeg) raeume = alteR.Select(x => new Wert("", x, true)).ToList();
            // offene Raumvertretung (Raum „???“): wie eine offene Lehrervertretung – bisheriger Raum durchgestrichen
            if (status != "entfall" && (v.NeuerRaum == "???" || raeume.Any(x => x.K == "???")))
            {
                var bisherRaum = v.Raum.Length > 0 && v.Raum != "???" ? v.Raum : null;
                raeume = raeume.Where(x => x.K != "???").ToList();
                raeume.RemoveAll(x => bisherRaum != null && Ci.Equals(x.K, bisherRaum));
                raeume.Insert(0, new Wert("", bisherRaum ?? "???", true));
                if (status is "regulaer" or "geaendert") status = "offen";
            }
            // Eigene Stunde wird von jemand anderem gehalten bzw. findet in einem anderen Raum statt
            if (typ == Elementtyp.Lehrer && Ci.Equals(v.Lehrer, kurz) && !Enthaelt(r.Lehrer, kurz) && status is "geaendert" or "offen")
                status = "abwesend";
            // (Raumplan: nur bei echter Raumänderung – fehlen die Räume der Stunde und bleibt der Raum laut Vertretung gleich, findet die
            // vertretene Stunde weiter hier statt und erscheint wie im Klassenplan als Änderung)
            var raumBleibt = !raumWeg && r.Raeume.Count == 0 && (v.NeuerRaum.Length == 0 || RaumListe(v.NeuerRaum).Contains(kurz, Ci));
            // offene Vertretung (Lehrkraft „???“) in einem anderen, schon feststehenden Raum: wie eine geänderte Stunde aus diesem Raum
            // genommen – nicht bei offener Raumvertretung („???“, die Stunde hat noch keinen neuen Raum) bzw. unverändertem Raum
            var offenVerlegt = status == "offen" && neueR.Count > 0 && !neueR.Contains("???") && !neueR.Contains(kurz, Ci);
            if (typ == Elementtyp.Raum && RaumListe(v.Raum).Contains(kurz, Ci) && !Enthaelt(r.Raeume, kurz) && ((status is "geaendert" && !raumBleibt) || (offenVerlegt && !raumBleibt) || buchung))
                status = "abwesend";
        }
        // Bereitschaft fällt weg: kein Entfall, sondern Abwesenheit der eingeteilten Lehrkraft (Kürzel durchgestrichen)
        var bereitschaft = r.Bereitschaft || IstBereitschaft(s, fach) || (v != null && v.Art.Contains("Bereitschaft", StringComparison.OrdinalIgnoreCase));
        if (bereitschaft && status == "entfall")
        {
            var eingeteilt = lehrer.Select(w => w.K.Length > 0 ? w.K : w.Alt ?? "").Where(x => x.Length > 0).ToList();
            if (eingeteilt.Count == 0 && v != null && v.Lehrer.Length > 0) eingeteilt.Add(v.Lehrer);
            // Raumplan: wie im Klassenplan eine grüne Änderungskarte, die abwesende Lehrkraft durchgestrichen im grünen Label
            // ({ k: "", alt: "MUE", neu: true }) – die Darstellung „Lehrkraft abwesend“ gilt nur im Plan der Lehrkraft selbst
            if (typ == Elementtyp.Raum)
            {
                status = "geaendert";
                lehrer = eingeteilt.Distinct(Ci).Select(x => new Wert("", x, true)).ToList();
            }
            else
            {
                status = "abwesend";
                lehrer = eingeteilt.Distinct(Ci).Select(x => new Wert("", x)).ToList();
            }
        }
        // zusätzlicher Unterricht ohne Lehrkraft: „---“; jede Stunde mit der Vertretungsart Sondereinsatz ist eine Zusatzstunde („+“),
        // auch wenn sie einen Unterricht ändert (nicht: Sondereinsatz zu Vormerkung)
        var zusatz = status == "geaendert" && (r.Status == "zusaetzlich" || Karte.IstSondereinsatzArt(art));
        if (zusatz && lehrer.Count == 0) lehrer.Add(new Wert(OhneLehrkraftZusatz));
        // Veranstaltung: nie ein Platzhalter („---“, „???“, „+++“) bzw. ein leerer Wert als Lehrkraft – ohne Lehrkräfte bleibt die Liste leer
        if (status == "veranstaltung")
            lehrer = lehrer.Where(w => !IstPlatzhalter(w.K) && (w.K.Length > 0 || (!string.IsNullOrEmpty(w.Alt) && !IstPlatzhalter(w.Alt)))).ToList();
        var text = buchung ? "" : string.Join(" · ", new[] { r.Text, v != null && v.Text != r.Text ? v.Text : "" }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        if (buchung) art = "";
        text = TextNormal(text);
        // Vertretung ohne Lehrkraft („+++“): Vertretungstext „Vtr. ohne Lehrer“ (Info-Symbol auf der Karte) – UntPlan Desktop speichert
        // keinen Text, erkannt wird sie am „+++“
        // (nicht bei einer Prüfung mit offener Aufsicht: die Prüfung findet statt, nur die Aufsicht fehlt)
        if (ohneLehrer && text.Length == 0 && !aufsichtOffen) text = OhneLehrerText;
        // zusätzliche Unterrichtsstunde: kein automatisch erzeugter Vertretungstext (Badge „Zusätzl. Unterrichtsstunde“ statt Text);
        // von Hand eingegebene Texte bleiben (Info-Symbol auf der Karte)
        if (zusatz && fach.Length > 0) text = ZusatzText(text, art);
        // Unterricht entfällt wegen einer Veranstaltung (Klasse bzw. Lehrkraft nimmt teil): kein Vertretungstext (UntPlan kopiert den Text
        // der Veranstaltung auf jede entfallene Stunde) und damit kein Info-Symbol auf der Karte – die Veranstaltung selbst behält ihn.
        // Ältere Pakete ohne Bezug: Text gleich dem Titel einer Veranstaltung des Tages.
        var wegenVeranstaltung = status == "entfall" && (r.Veranstaltung.HasValue || v?.Veranstaltung is not null || IstVeranstaltungstitel(s, d, text));
        if (wegenVeranstaltung) text = "";
        s.Faecher.TryGetValue(fach, out var fe);
        var zb = zeiten.TryGetValue(r.Stunde, out var z) ? z : null;
        var verlegungsZeile = v != null && (v.Nach.Trim().Length > 0 || v.VertrVon.Trim().Length > 0) && status != "klausur";
        var karte = new Karte(Iso(d), r.Stunde, r.Stunde, zb?.Beginn ?? "", zb?.Ende ?? "", status, fach, fachAlt, fe?.Name ?? fach, fe?.Farbe ?? "",
            r.Klassen.Select(k => new Wert(k)).ToList(), lehrer, raeume, art, text, v?.Id ?? r.Vertretung, r.Unterricht, Gruppe(s, r))
        {
            Zusaetzlich = zusatz, Bereitschaft = bereitschaft, Klausur = r.Klausur, WegenVeranstaltung = wegenVeranstaltung, Unbestaetigt = r.Unbestaetigt,
            VeranstaltungId = r.Veranstaltung ?? v?.Veranstaltung,
            // abwesende Lehrkraft: eigene Stunde im Lehrerplan von anderen gehalten bzw. weggefallene Bereitschaft (Lehrer- und
            // Tagesansichten); im Raumplan nie – dort ist die Stunde wie im Klassenplan „geaendert“ bzw. „offen“
            LehrerAbwesend = status == "abwesend" && typ != Elementtyp.Raum && (typ == Elementtyp.Lehrer || bereitschaft),
            VertretungOffen = lehrerOffen,
            OhneLehrkraft = ohneLehrer,
            VerlegungsZeile = verlegungsZeile,
            // Ursprung trägt „(Le.) nach“, Ziel „Vertr. von“ (beides gesetzt: aus dem Status)
            VerlegungsSeite = !verlegungsZeile ? null : v!.Nach.Trim().Length > 0 == v.VertrVon.Trim().Length > 0 ? null : v.Nach.Trim().Length > 0 ? "von" : "nach",
        };
        // zusätzliche Unterrichtsstunde (nicht die Zielstunde einer Verlegung): alle beteiligten Lehrkräfte als „+“-Label
        // (Vertretungen bleiben vorerst als Label: erst nach dem Zusammenfassen mehrerer Zeilen steht fest, ob die Vertretung selbst teilnimmt)
        if (zusatz && karte.Verlegung is null) karte = karte with { Lehrer = ZusatzLehrer(karte.Lehrer, vertretungBehalten: true) };
        return karte.Verlegung is null ? karte : VerlegungsRaum(s, d, typ, kurz, VerlegungSetzen(VerlegungOhneZusatz(s, karte), d, v, zeiten), v);
    }

    /// <summary>
    /// Zielstunde einer Verlegung bzw. eines Tauschs in einem anderen Raum als ihr Bezugsraum: der Raum als grünes Label („alt → neu“,
    /// hinzugefügter Raum „+R“) wie bei jeder Raumänderung. Wie im Vorbild gilt die Stunde, die an der Zielposition laut Stundenplan
    /// stattfände, als Ursprungsstunde: Bezug ist deren Raum (<see cref="RegelraumAmZiel"/>; z. B. WL/SP in TH3 in die Stunde verlegt, in der
    /// die Klasse regulär GF in B043 hat: Label „TH3“, Hinweis „B043 → TH3“). Hat das Element dort keinen Unterricht, ist es der Raum, den
    /// UntPlan in der Vertretung als bisherigen Raum nennt („Raum“, der Raum am Ursprung; „Räume mitnehmen“ = kein Label), bei älteren Paketen
    /// ohne diesen Raum die Räume des Unterrichts laut Stundenplan an der ursprünglichen Stunde.
    /// </summary>
    private Karte VerlegungsRaum(Stand s, DateOnly d, string typ, string kurz, Karte k, WebVertretung? v)
    {
        if (k.Verlegung != "nach" || k.Status is not ("geaendert" or "offen") || k.Unterricht is not int u || k.VerlegungVon is not { Stunde: > 0 } von
            || !DateOnly.TryParse(von.Datum, out var vd)) return k;
        var jetzt = k.Raeume.Select(w => w.K).Where(x => x.Length > 0 && x != "???").Distinct(Ci).ToList();
        if (jetzt.Count == 0) return k;
        // reguläre Stunde am Ziel: sie bestimmt den Bezug, auch wenn das Paket als bisherigen Raum den Raum am Ursprung nennt (ältere Pakete)
        // – die Labels werden neu bestimmt (nicht bei entferntem bzw. offenem Raum)
        var amZiel = RegelraumAmZiel(s, d, typ, kurz, k);
        if (amZiel.Count > 0 && !k.Raeume.Any(w => w.K is "" or "???"))
        {
            // Mehrere Räume: kein Raum ersetzt einen einzelnen Raum der Zielstunde – Räume, die die Stunde laut Stundenplan selbst hat
            // (am Ursprung), sind keine Raumänderung und stehen ohne Label da; nur andere Räume bekommen eines (z. B. B043 und C101
            // mitgenommen in die Stunde, in der die Klasse regulär in B118 ist: beide ohne Label). Ein einzelner Raum bleibt beim Vergleich
            // mit der Zielstunde (wie im Vorbild: TH3 statt B043 = Raumänderung).
            var bezug = jetzt.Count > 1
                ? amZiel.Concat(jetzt.Where(x => Enthaelt(RaeumeAmUrsprung(s, vd, von.Stunde, u, k, v), x))).Distinct(Ci).ToList()
                : amZiel;
            return k with
            {
                Raeume = jetzt.All(x => Enthaelt(bezug, x)) ? jetzt.Select(x => new Wert(x)).ToList() : RaeumeNachBuchung(bezug.Select(x => new Wert(x)).ToList(), jetzt),
            };
        }
        if (k.Raeume.Any(w => w.Neu || !string.IsNullOrEmpty(w.Alt))) return k;
        var regel = RaumListe(v?.Raum ?? "").Where(x => x.Length > 0 && x != "???").Distinct(Ci).ToList();
        if (regel.Count == 0) regel = RaeumeAmUrsprung(s, vd, von.Stunde, u, k, v);
        if (regel.Count == 0 || jetzt.All(x => Enthaelt(regel, x))) return k;
        return k with { Raeume = RaeumeNachBuchung(regel.Select(x => new Wert(x)).ToList(), jetzt) };
    }

    /// <summary>Räume des Unterrichts laut Stundenplan an der ursprünglichen Stunde einer verlegten Stunde (Kopplung: die Zeile(n) der Lehrkraft dieser Karte).</summary>
    private List<string> RaeumeAmUrsprung(Stand s, DateOnly vd, int stunde, int u, Karte k, WebVertretung? v)
    {
        var zeilen = RegelStunden(s, vd).Where(r => r.Unterricht == u && r.Stunde == stunde).ToList();
        var lehrer = k.Lehrer.SelectMany(w => new[] { w.K, w.Alt ?? "" }).Append(v?.Lehrer ?? "").Where(x => x.Length > 0).ToList();
        var eigene = zeilen.Where(r => r.Lehrer.Any(l => Enthaelt(lehrer, l))).ToList();
        return (eigene.Count > 0 ? eigene : zeilen).SelectMany(r => r.Raeume.SelectMany(RaumListe)).Where(x => x.Length > 0).Distinct(Ci).ToList();
    }

    /// <summary>
    /// Räume der Stunde, die an der Zielposition einer verlegten Stunde laut Stundenplan stattfände (die verdrängte Stunde): im Klassenplan
    /// die reguläre Stunde der Klasse, im Lehrer- und Raumplan die der Klasse(n) der verlegten Stunde – bei mehreren Klassen bzw. Stunden die
    /// Stunde der ersten Klasse, die dort Unterricht hat. Hat keine Klasse dort Unterricht: leer.
    /// </summary>
    private List<string> RegelraumAmZiel(Stand s, DateOnly d, string typ, string kurz, Karte k)
    {
        var klassen = typ == Elementtyp.Klasse ? new List<string> { kurz }
            : k.Klassen.SelectMany(w => new[] { w.K, w.Alt ?? "" }).Where(x => x.Length > 0 && !IstPlatzhalter(x)).Distinct(Ci).ToList();
        if (klassen.Count == 0) return new List<string>();
        var ziel = RegelStunden(s, d).Where(r => r.Stunde == k.Von && r.Unterricht.HasValue && r.Status == "regulaer" && r.Raeume.Any(x => x.Length > 0)).ToList();
        foreach (var kl in klassen)
        {
            var stunden = ziel.Where(r => Enthaelt(r.Klassen, kl)).ToList();
            if (stunden.Count == 0) continue;
            return stunden.SelectMany(r => r.Raeume.SelectMany(RaumListe)).Where(x => x.Length > 0).Distinct(Ci).ToList();
        }
        return new List<string>();
    }

    /// <summary>
    /// Verlegte Stunde (Ursprung bzw. Ziel): keine zusätzliche Unterrichtsstunde (kein Badge, keine „+“-Lehrkräfte) und – bei einer reinen
    /// Verlegung – kein Lehrer-Label: Hält eine Lehrkraft des Unterrichts laut Stundenplan die verlegte Stunde, hat sich an der Lehrkraft nichts
    /// geändert (auch wenn die Vertretung am Ziel die Lehrkraft nennt, deren Stunde dort vorher lag). Nur tatsächlich geänderte Werte (z. B. ein
    /// anderer Raum) behalten ihr Label.
    /// </summary>
    internal static Karte VerlegungOhneZusatz(Stand s, Karte k)
    {
        k = k with { Zusaetzlich = false };
        if (k.Unterricht is not int u || !s.Unterricht.TryGetValue(u, out var un)) return k;
        var regel = un.Zeilen.Select(z => z.Lehrer).Where(x => x.Length > 0).ToHashSet(Ci);
        if (regel.Count == 0 || !k.Lehrer.Any(w => w.K.Length > 0 && (w.Neu || !string.IsNullOrEmpty(w.Alt)) && regel.Contains(w.K))) return k;
        return k with { Lehrer = k.Lehrer.Select(w => w.K.Length > 0 && regel.Contains(w.K) ? new Wert(w.K) : w).DistinctBy(w => (w.K.ToLowerInvariant(), (w.Alt ?? "").ToLowerInvariant())).ToList() };
    }

    /// <summary>Text gleich dem Titel einer Veranstaltung am Tag d (ältere Pakete ohne Bezug der entfallenen Stunde zur Veranstaltung)?</summary>
    private static bool IstVeranstaltungstitel(Stand s, DateOnly d, string text)
    {
        var t = text.Trim();
        return t.Length > 0 && s.Paket.Termine.Any(x => x.Art == "veranstaltung" && Ci.Equals(x.Titel.Trim(), t)
            && DateOnly.TryParse(x.Von, out var v) && DateOnly.TryParse(x.Bis, out var b) && d >= v && d <= b);
    }

    /// <summary>
    /// Ursprung und Ziel einer Verlegung: die eigene Seite aus der Karte, die Gegenseite aus der Vertretung („VertrVon“ bzw. „Nach“,
    /// Format „Fr-09.10. / 4“). Unbekannte Gegenseite: null.
    /// </summary>
    internal static Karte VerlegungSetzen(Karte k, DateOnly d, WebVertretung? v, IReadOnlyDictionary<int, WebStundenzeit> zeiten)
    {
        var eigen = new Verlegungszeit(k.Datum, k.Beginn, k.Ende, k.Von, k.Bis);
        var von = VerlegungsZeitLesen(v?.VertrVon, d, zeiten);
        var nach = VerlegungsZeitLesen(v?.Nach, d, zeiten);
        return k.Verlegung == "von"
            ? k with { VerlegungVon = eigen, VerlegungNach = nach }
            : k with { VerlegungVon = von, VerlegungNach = eigen };
    }

    private static readonly System.Text.RegularExpressions.Regex VerlegungsAngabe = new(@"(\d{1,2})\.(\d{1,2})\.?(\d{2,4})?\s*(?:/\s*(\d+))?", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>„Fr-09.10. / 4“ → Datum (Jahr: das dem Bezugsdatum nächstliegende) mit Beginn und Ende der Stunde; null, wenn leer bzw. unlesbar.</summary>
    public static Verlegungszeit? VerlegungsZeitLesen(string? text, DateOnly bezug, IReadOnlyDictionary<int, WebStundenzeit> zeiten)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = VerlegungsAngabe.Match(text);
        if (!m.Success) return null;
        var tag = int.Parse(m.Groups[1].Value);
        var monat = int.Parse(m.Groups[2].Value);
        if (monat is < 1 or > 12 || tag < 1) return null;
        DateOnly? datum = null;
        if (m.Groups[3].Success)
        {
            var j = int.Parse(m.Groups[3].Value);
            if (j < 100) j += 2000;
            if (tag <= DateTime.DaysInMonth(j, monat)) datum = new DateOnly(j, monat, tag);
        }
        else
            datum = new[] { bezug.Year - 1, bezug.Year, bezug.Year + 1 }.Where(j => tag <= DateTime.DaysInMonth(j, monat))
                .Select(j => new DateOnly(j, monat, tag)).OrderBy(x => Math.Abs(x.DayNumber - bezug.DayNumber)).Cast<DateOnly?>().FirstOrDefault();
        if (datum is not DateOnly dt) return null;
        var stunde = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
        var z = zeiten.TryGetValue(stunde, out var x) ? x : null;
        return new Verlegungszeit(Iso(dt), z?.Beginn ?? "", z?.Ende ?? "", stunde, stunde);
    }

    /// <summary>Verlegung über mehrere Stunden (Block): Gegenseite um die nächste Stunde verlängern, wenn sie direkt anschließt.</summary>
    private static Verlegungszeit? VerlegungVerbinden(Verlegungszeit? a, Verlegungszeit? b) =>
        a is null || b is null ? a : a.Datum == b.Datum && b.Stunde == a.BisStunde + 1 ? a with { BisStunde = b.BisStunde, Ende = b.Ende } : a;

    /// <summary>
    /// Automatisch erzeugte Standardtexte (Desktop bzw. Web), die bei einer zusätzlichen Unterrichtsstunde nicht als Vertretungstext
    /// erscheinen – dort steht das Badge „Zusätzl. Unterrichtsstunde“. Von Hand eingegebene Texte bleiben erhalten.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex ZusatzStandardtext = new(
        @"^(wegen sondereinsatz|sondereinsatz|vertretung durch verlegung|vorziehung|vertr\. o\. lehrkr\.?|vertr\. o\. lehrkraft|zusatzunterricht|zusätzlicher unterricht|zusätzl\. unterrichtsstunde|zusätzliche unterrichtsstunde|mitbetreuung|aus vertretung \d+.*)$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Vertretungstext einer zusätzlichen Unterrichtsstunde: nur von Hand eingegebene Teile (ohne Standardtexte und ohne die Art selbst).</summary>
    public static string ZusatzText(string text, string art) =>
        string.Join(" · ", text.Split(" · ").Select(t => t.Trim())
            .Where(t => t.Length > 0 && !ZusatzStandardtext.IsMatch(t) && !string.Equals(t, art.Trim(), StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Schülergruppe der Stunde: die von UntPlan je Stunde übertragene (Vertretung bzw. Sondereinsatz vor Unterricht), sonst die des
    /// Unterrichts (Kopplungszeile mit gleichem Fach bzw. gleicher Lehrkraft), sonst leer.
    /// </summary>
    private static string Gruppe(Stand s, Rohstunde r) =>
        r.Schuelergruppe is { Length: > 0 } g ? g : r.Unterricht is int u ? GruppeDesUnterrichts(s, u, r.Fach, r.Lehrer) : "";

    /// <summary>Schülergruppe eines Unterrichts laut Paket: Zeile mit gleichem Fach und gleicher Lehrkraft, sonst gleichem Fach, sonst die einzige Zeile.</summary>
    internal static string GruppeDesUnterrichts(Stand s, int unterricht, string fach, IEnumerable<string> lehrer)
    {
        if (!s.Unterricht.TryGetValue(unterricht, out var un)) return "";
        var zeile = un.Zeilen.FirstOrDefault(z => Ci.Equals(z.Fach, fach) && lehrer.Any(l => Ci.Equals(l, z.Lehrer)))
                    ?? un.Zeilen.FirstOrDefault(z => Ci.Equals(z.Fach, fach)) ?? (un.Zeilen.Count == 1 ? un.Zeilen[0] : null);
        return zeile?.Gruppe ?? "";
    }

    /// <summary>
    /// Kombination Fach–Schülergruppe (wie im Desktop): eine Stunde mit neuem Fach, deren Schülergruppe zu einem anderen Unterricht mit
    /// genau diesem Fach gehört, ist eine zusätzliche Stunde dieses Unterrichts (Klassenbuch dort); sonst null.
    /// </summary>
    internal static int? UnterrichtZuGruppe(Stand s, string fach, string gruppe, IEnumerable<string> klassen, int? ausser)
    {
        if (fach.Length == 0 || gruppe.Length == 0) return null;
        var kl = klassen.Where(k => k.Length > 0).ToList();
        return s.Unterricht.Values.Where(u => u.Id != ausser && u.Zeilen.Any(z => Ci.Equals(z.Fach, fach) && Ci.Equals(z.Gruppe, gruppe))
                && (kl.Count == 0 || u.Zeilen.Any(z => z.Klassen.Any(k => Enthaelt(kl, k)))))
            .Select(u => (int?)u.Id).FirstOrDefault();
    }

    /// <summary>
    /// Vertretungsarten, die nur sagen, wie die Vertretungslehrkraft eingesetzt ist (Vertretung, Lehrertausch, Betreuung, Statt-Vertretung,
    /// Bereitschaftsvertretung, Teilvertretung, trotz Absenz): Sie trennen keinen Block. UntPlan vergibt die Art je Stunde – vertritt eine
    /// Lehrkraft eine Doppelstunde und in deren erster Stunde zusätzlich eine weitere Klasse, ist die erste Stunde ein Lehrertausch und die
    /// zweite eine Vertretung. Die Karte bleibt trotzdem EIN Block über beide Stunden (die Arten stehen zusammen in <see cref="Karte.Art"/>).
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex EinsatzArt = new(
        @"^(vertretung|lehrertausch|betreuung|mitbetreuung|statt-vertretung|bereitschaftsvertretung|teil-?vtr\.?|teilvertretung|trotz absenz)$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static string BlockArt(Karte k) => EinsatzArt.IsMatch(k.Art.Trim()) ? "\u0001einsatz" : k.Art;

    /// <summary>Arten eines Blocks: jede verschiedene Art einmal in der Reihenfolge der Stunden („Lehrertausch, Vertretung“).</summary>
    private static string ArtenVerbinden(string a, string b) =>
        string.Join(", ", a.Split(", ").Concat(b.Split(", ")).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

    private static string Schluessel(Karte k) =>
        $"{k.Unterricht}|{k.Status}|{k.Fach}|{k.FachAlt}|{BlockArt(k)}|{k.Text}|{string.Join(",", k.Klassen.Select(x => x.K))}|" +
        $"{string.Join(",", k.Lehrer.Select(x => x.K + "/" + x.Alt))}|{string.Join(",", k.Raeume.Select(x => x.K + "/" + x.Alt))}|{string.Join(",", k.Mitklassen.Select(x => x.K + "/" + x.Alt))}|{string.Join(",", k.AbwesendeKlassen)}|{k.KlasseAbwesend}";

    private static List<Karte> Zusammenfassen(List<Karte> einzel, Dictionary<int, WebStundenzeit> zeiten)
    {
        var res = new List<Karte>();
        foreach (var g in einzel.GroupBy(Schluessel))
        {
            Karte? offen = null;
            foreach (var k in g.OrderBy(x => x.Von))
            {
                if (offen != null && k.Von == offen.Bis + 1)
                {
                    offen = offen with
                    {
                        Bis = k.Bis, Ende = k.Ende, Art = ArtenVerbinden(offen.Art, k.Art),
                        VerlegungVon = offen.Verlegung == "von" && offen.VerlegungVon is { } ev ? ev with { BisStunde = k.Bis, Ende = k.Ende } : VerlegungVerbinden(offen.VerlegungVon, k.VerlegungVon),
                        VerlegungNach = offen.Verlegung == "nach" && offen.VerlegungNach is { } en ? en with { BisStunde = k.Bis, Ende = k.Ende } : VerlegungVerbinden(offen.VerlegungNach, k.VerlegungNach),
                    };
                    continue;
                }
                if (offen != null) res.Add(offen);
                offen = k;
            }
            if (offen != null) res.Add(offen);
        }
        // doppelte Karten (gleiche Stunde, gleicher Inhalt aus mehreren Kopplungszeilen) entfernen
        return res.GroupBy(k => (k.Von, k.Bis, Schluessel(k))).Select(g => g.First()).OrderBy(k => k.Von).ThenBy(k => k.Fach).ToList();
    }

    /// <summary>
    /// Lehrkräfte einer zusätzlichen Unterrichtsstunde (Zusatzunterricht, Sondereinsatz, Fachänderung): alle Beteiligten (auch ein als
    /// „ersetzt“ gemeldeter alter Wert) je einmal schlicht – ohne Plakette und ohne „+“ wie in der Vorlage (die Karte trägt das „+“ oben
    /// rechts); nie durchgestrichen und nie „alt → neu“. Nur eine Vertretung (siehe unten) bleibt als Label. Ohne Lehrkraft: „---“.
    /// </summary>
    public static List<Wert> ZusatzLehrer(IEnumerable<Wert> lehrer, bool vertretungBehalten = false)
    {
        static bool Platzhalter(string x) => x is "---" or "???" or "+" or "+++";
        var liste = lehrer.ToList();
        // Vertretung durch eine Lehrkraft, die selbst regulär teilnimmt (z. B. SN vertritt CS in der Konferenz): SN steht schlicht UND als
        // Vertretung (Label) da – die vertretene Lehrkraft ist keine Teilnehmerin. Sonst wie bisher alle Beteiligten als „+“
        static bool Vertretung(Wert w) => w.K.Trim().Length > 0 && !Platzhalter(w.K.Trim()) && (w.Alt ?? "").Trim().Length > 0
            && !Platzhalter(w.Alt!.Trim()) && !Ci.Equals(w.K.Trim(), w.Alt.Trim());
        var vertretungen = liste.Where(w => Vertretung(w) && (vertretungBehalten || liste.Any(x => !ReferenceEquals(x, w) && Ci.Equals(x.K.Trim(), w.K.Trim()) && string.IsNullOrEmpty(x.Alt)))).ToList();
        var res = new List<Wert>();
        foreach (var w in liste)
        {
            if (vertretungen.Contains(w))
            {
                if (!res.Any(x => Ci.Equals(x.K, w.K.Trim()) && Ci.Equals(x.Alt, w.Alt!.Trim()))) res.Add(new Wert(w.K.Trim(), w.Alt!.Trim(), true));
                continue;
            }
            foreach (var x in new[] { w.K, w.Alt ?? "" }.Select(x => x.Trim()))
                if (x.Length > 0 && !Platzhalter(x) && !vertretungen.Any(v => Ci.Equals(v.Alt!.Trim(), x)) && !res.Any(r => Ci.Equals(r.K, x) && r.Alt is null))
                    res.Add(new Wert(x));
        }
        return res.Count == 0 ? new List<Wert> { new(OhneLehrkraftZusatz) } : LehrerEinmal(res);
    }

    /// <summary>Nimmt eine Abwesenheit (Lehrkraft) bzw. Veranstaltung am Tag d die Pause nach Stunde <paramref name="nach"/> ein?</summary>
    private static bool PauseBelegt(DateOnly d, string von, string bis, int stundeVon, int stundeBis, int nach)
    {
        if (!DateOnly.TryParse(von, out var v) || !DateOnly.TryParse(bis, out var b) || d < v || d > b) return false;
        // erster Tag ab StundeVon, letzter Tag bis StundeBis (0 bzw. ≥ 20 = bis Tagesende), dazwischen ganztägig
        var ab = d == v ? Math.Max(1, stundeVon) : 1;
        var ende = d == b && stundeBis > 0 && stundeBis < 20 ? stundeBis : int.MaxValue;
        // die Pause nach Stunde n liegt zwischen n und n + 1 (vor der 1. Stunde: n = 0)
        return ab <= Math.Max(1, nach) && ende >= nach + 1;
    }

    /// <summary>
    /// Grund, aus dem eine Aufsicht ohne eingetragene Vertretung offen ist: die Lehrkraft ist abwesend bzw. nimmt an einer Veranstaltung
    /// teil, die die Pause einschließt; null = findet wie geplant statt.
    /// </summary>
    private static string? AufsichtOffenGrund(Stand s, DateOnly d, string lehrer, int nach)
    {
        if (s.Paket.Absenzen.Any(a => a.Art == "lehrer" && Ci.Equals(a.Element, lehrer) && PauseBelegt(d, a.Von, a.Bis, a.StundeVon, a.StundeBis, nach)))
            return "Abwesenheit";
        var t = s.Paket.Termine.FirstOrDefault(x => x.Art == "veranstaltung" && (x.AlleLehrer || Enthaelt(x.Lehrer, lehrer))
                                                    && PauseBelegt(d, x.Von, x.Bis, x.StundeVon, x.StundeBis, nach));
        return t is null ? null : t.Titel.Trim().Length > 0 ? t.Titel.Trim() : "Veranstaltung";
    }

    /// <summary>
    /// Beginn und Ende der Pause nach Stunde <paramref name="nach"/> laut Zeitraster aus UntPlan: zwischen zwei Stunden vom Ende der einen
    /// bis zum Beginn der nächsten; vor der ersten Stunde (Frühaufsicht, „nach der 0. Stunde“) bzw. nach der letzten Stunde mit der im
    /// Raster gepflegten Pausendauer. Ohne Stunde bzw. ohne Pausendauer bleibt die fehlende Uhrzeit leer (keine erfundenen Zeiten).
    /// </summary>
    public static (string Beginn, string Ende) PausenZeit(WebZeitraster raster, int nach)
    {
        var vor = raster.Stunden.FirstOrDefault(z => z.Nr == nach);
        var danach = raster.Stunden.FirstOrDefault(z => z.Nr == nach + 1);
        var dauer = raster.Pausen.FirstOrDefault(p => p.NachStunde == nach)?.Minuten ?? 0;
        static TimeOnly? Zeit(string t) => TimeOnly.TryParseExact(t.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : null;
        static string Text(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
        var beginn = vor?.Ende ?? "";
        var ende = danach?.Beginn ?? "";
        if (vor is null && dauer > 0 && Zeit(ende) is { } b && b.Hour * 60 + b.Minute >= dauer) beginn = Text(b.AddMinutes(-dauer));
        if (danach is null && dauer > 0 && Zeit(beginn) is { } e && e.Hour * 60 + e.Minute + dauer < 24 * 60) ende = Text(e.AddMinutes(dauer));
        return (beginn, ende);
    }

    /// <summary>
    /// Pausenaufsichten einer Lehrkraft an einem Tag (regelmäßige und Vertretungen). Status: regulaer, vertreten (jemand anderes bzw.
    /// noch niemand – „???“ – übernimmt), vertretung (zusätzlich übernommen), offen (noch ungeplant: Lehrkraft abwesend bzw. bei einer
    /// Veranstaltung, keine Aufsichtsvertretung eingetragen – Grund in <see cref="Aufsicht.Grund"/>), entfall (nur ausdrücklich: Vertretung
    /// „---“ bzw. Art „Entfall“).
    /// </summary>
    public List<Aufsicht> Aufsichten(Stand s, DateOnly d, string lehrer)
    {
        var res = new List<Aufsicht>();
        if (Frei(s, d).Frei) return res;
        (string, string) Pause(int nach) => PausenZeit(s.Paket.Zeitraster, nach);
        string GangName(string g) => s.Gaenge.TryGetValue(g, out var x) && x.Name.Length > 0 ? x.Name : g;
        var vertretungen = s.Paket.Vertretungen.Where(v => v.Datum == Iso(d) && v.NurLehrer && v.Art.Contains("Pausenaufsicht", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var a in RegelAufsichten(s, d).Where(a => Ci.Equals(a.Lehrer, lehrer)))
        {
            var (b, e) = Pause(a.NachStunde);
            var v = vertretungen.FirstOrDefault(x => x.Stunde == a.NachStunde && Ci.Equals(x.Lehrer, lehrer));
            // Entfall nur ausdrücklich („---“ bzw. Art „Entfall“); ohne eingetragene Vertretung bei Abwesenheit bzw. Veranstaltung: offen
            var entfall = v != null && (v.Vertreter.Trim() == "---" || v.Art.Contains("Entfall", StringComparison.OrdinalIgnoreCase))
                ? (v.Text.Trim().Length > 0 ? v.Text.Trim() : "") : null;
            var offen = v is null ? AufsichtOffenGrund(s, d, lehrer, a.NachStunde) : null;
            res.Add(entfall is not null
                ? new Aufsicht(Iso(d), a.NachStunde, b, e, a.Gang, GangName(a.Gang), "entfall", lehrer, null) { Grund = entfall.Length > 0 ? entfall : null }
                : offen is not null
                ? new Aufsicht(Iso(d), a.NachStunde, b, e, a.Gang, GangName(a.Gang), "offen", "???", lehrer) { Grund = offen }
                : v is null
                ? new Aufsicht(Iso(d), a.NachStunde, b, e, a.Gang, GangName(a.Gang), "regulaer", lehrer, null)
                : new Aufsicht(Iso(d), a.NachStunde, b, e, a.Gang, GangName(a.Gang), "vertreten", v.Vertreter is "" or "???" ? "???" : v.Vertreter, lehrer) { Text = Vertretungstext(v.Text) });
        }
        foreach (var v in vertretungen.Where(x => Ci.Equals(x.Vertreter, lehrer) && !Ci.Equals(x.Lehrer, lehrer)))
        {
            var (b, e) = Pause(v.Stunde);
            var gang = v.NeuerRaum.Length > 0 ? v.NeuerRaum : v.Raum;
            res.Add(new Aufsicht(Iso(d), v.Stunde, b, e, gang, GangName(gang), "vertretung", lehrer, v.Lehrer) { Text = Vertretungstext(v.Text) });
        }
        return res.OrderBy(x => x.NachStunde).ToList();
    }

    private static string? Vertretungstext(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

    /// <summary>
    /// Gehört der Aufsichtsbereich (Gang) zum Ort <paramref name="ort"/> des Raumplans? Gleiches Kürzel, bzw. Name des Bereichs gleich dem
    /// Kürzel oder Namen des Raums (z. B. Raum „Einfahrt“ und Aufsichtsbereich „EIN – Einfahrt“).
    /// </summary>
    public static bool IstAufsichtsort(Stand s, string gang, string ort)
    {
        if (gang.Length == 0 || ort.Length == 0) return false;
        if (Ci.Equals(gang, ort)) return true;
        var name = s.Gaenge.TryGetValue(gang, out var g) ? g.Name.Trim() : "";
        var raumName = s.Raeume.TryGetValue(ort, out var r) ? r.Name.Trim() : "";
        return (name.Length > 0 && (Ci.Equals(name, ort) || (raumName.Length > 0 && Ci.Equals(name, raumName)))) || (raumName.Length > 0 && Ci.Equals(gang, raumName));
    }

    /// <summary>Aufsichtsbereiche, die kein Raum sind (für die Auswahl der Raumpläne: Pläne der Aufsichtsorte mit ihren Aufsichten).</summary>
    public static List<WebElement> Aufsichtsorte(Stand s) =>
        s.Paket.Elemente.Gaenge.Where(g => g.Kurz.Length > 0 && s.Paket.Perioden.SelectMany(p => p.Pausenaufsichten ?? new()).Concat(s.Paket.Pausenaufsichten).Any(a => Ci.Equals(a.Gang, g.Kurz))
                && !s.Paket.Elemente.Raeume.Any(r => IstAufsichtsort(s, g.Kurz, r.Kurz)))
            .DistinctBy(g => g.Kurz, Ci).ToList();

    /// <summary>
    /// Pausenaufsichten an einem Ort (Raumplan eines Aufsichtsorts): je Aufsicht, wer sie führt. Status aus Sicht des Orts: regulaer (eingeteilte
    /// Lehrkraft), vertretung (Lehrer = Vertretung, Alt = eingeteilte Lehrkraft), offen (noch niemand: Lehrer „???“, Alt = eingeteilte Lehrkraft),
    /// entfall (Lehrer = eingeteilte Lehrkraft).
    /// </summary>
    public List<Aufsicht> AufsichtenAmOrt(Stand s, DateOnly d, string ort)
    {
        if (Frei(s, d).Frei) return new();
        var iso = Iso(d);
        var lehrer = RegelAufsichten(s, d).Where(a => IstAufsichtsort(s, a.Gang, ort))
            .Select(a => a.Lehrer)
            .Concat(s.Paket.Vertretungen.Where(v => v.Datum == iso && v.NurLehrer && v.Art.Contains("Pausenaufsicht", StringComparison.OrdinalIgnoreCase)
                && IstAufsichtsort(s, v.NeuerRaum.Length > 0 ? v.NeuerRaum : v.Raum, ort)).Select(v => v.Vertreter))
            .Where(l => l.Length > 0 && !IstPlatzhalter(l)).Distinct(Ci).ToList();
        var res = new List<Aufsicht>();
        foreach (var l in lehrer)
            foreach (var a in Aufsichten(s, d, l).Where(a => IstAufsichtsort(s, a.Gang, ort)))
                res.Add(a.Status switch
                {
                    // abgegeben: aus Sicht des Orts führt die Vertretung die Aufsicht (bzw. noch niemand)
                    "vertreten" => a with { Status = IstPlatzhalter(a.Lehrer) || a.Lehrer.Length == 0 ? "offen" : "vertretung", Lehrer = IstPlatzhalter(a.Lehrer) || a.Lehrer.Length == 0 ? "???" : a.Lehrer },
                    _ => a,
                });
        return res.DistinctBy(a => (a.NachStunde, a.Status == "regulaer" || a.Status == "entfall" ? a.Lehrer.ToLowerInvariant() : (a.Alt ?? "").ToLowerInvariant()))
            .OrderBy(a => a.NachStunde).ThenBy(a => a.Alt ?? a.Lehrer, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Hinweise im Tageskopf: Veranstaltungen, Abwesenheiten (Kollegium), Raumsperren.</summary>
    public List<string> Hinweise(Stand s, DateOnly d, string typ, string kurz, bool kollegium)
    {
        var res = new List<string>();
        string Std(int von, int bis) => bis >= 20 || bis < von ? $"ab {von}. Std." : von == bis ? $"{von}. Std." : $"{von}.–{bis}. Std.";
        foreach (var a in s.Paket.Absenzen.Where(x => DateOnly.TryParse(x.Von, out var v) && DateOnly.TryParse(x.Bis, out var b) && d >= v && d <= b && Ci.Equals(x.Element, kurz)))
        {
            if (a.Art == "lehrer" && typ == Elementtyp.Lehrer && kollegium) res.Add($"abwesend {Std(a.StundeVon, a.StundeBis)}{(string.IsNullOrEmpty(a.Grund) ? "" : ": " + a.Grund)}");
            if (a.Art == "klasse" && typ == Elementtyp.Klasse) res.Add($"Klasse abwesend {Std(a.StundeVon, a.StundeBis)}{(string.IsNullOrEmpty(a.Grund) || !kollegium ? "" : ": " + a.Grund)}");
            if (a.Art == "raum" && typ == Elementtyp.Raum) res.Add($"Raum gesperrt {Std(a.StundeVon, a.StundeBis)}");
        }
        return res;
    }

    public Tageskopf Kopf(Stand s, DateOnly d, string typ, string kurz, bool kollegium)
    {
        var (frei, grund) = Frei(s, d);
        return new Tageskopf(Iso(d), Wochentage[TagIndex(d)], Woche(s, d), frei, grund, s.Tage.ContainsKey(Iso(d)),
            frei ? new List<string>() : Hinweise(s, d, typ, kurz, kollegium), frei ? new List<Ereignis>() : Ereignisse(s, d, typ, kurz),
            !frei ? null : Ferien(s, d) is { } f ? (f.Feiertag ? "feiertag" : "ferien") : TagIndex(d) >= s.Paket.Zeitraster.TageProWoche ? "wochenende" : "frei",
            frei ? Ferien(s, d)?.Von : null, frei ? Ferien(s, d)?.Bis : null);
    }

    /// <summary>
    /// Veranstaltungen eines Tages für ein Element (ohne Klausuren, die als Karten erscheinen). Veranstaltungen ohne
    /// zugeordnete Elemente gelten für die ganze Schule. Mehrtägige Veranstaltungen beginnen am ersten Tag mit
    /// StundeVon und enden am letzten Tag mit StundeBis; dazwischen sind sie ganztägig.
    /// </summary>
    public List<Ereignis> Ereignisse(Stand s, DateOnly d, string typ, string kurz)
    {
        var letzte = s.Paket.Zeitraster.Stunden.Count > 0 ? s.Paket.Zeitraster.Stunden.Max(z => z.Nr) : 10;
        var res = new List<Ereignis>();
        foreach (var t in s.Paket.Termine.Where(x => x.Art != "klausur" && DateOnly.TryParse(x.Von, out var v) && DateOnly.TryParse(x.Bis, out var b) && d >= v && d <= b))
        {
            var schulweit = t.Klassen.Count == 0 && t.Lehrer.Count == 0 && t.Raeume.Count == 0;
            var betrifft = schulweit || typ switch
            {
                Elementtyp.Klasse => Enthaelt(t.Klassen, kurz),
                Elementtyp.Lehrer => Enthaelt(t.Lehrer, kurz),
                Elementtyp.Raum => Enthaelt(t.Raeume, kurz),
                _ => kurz.Length == 0,
            };
            if (!betrifft) continue;
            var von = DateOnly.Parse(t.Von) == d ? Math.Max(1, t.StundeVon) : 1;
            var bis = DateOnly.Parse(t.Bis) == d && t.StundeBis > 0 ? Math.Min(t.StundeBis, letzte) : letzte;
            if (bis < von) bis = von;
            // Lehrkräfte, die an diesem Tag aus der Veranstaltung entfernt wurden (UntPlan; ältere Pakete: während der ganzen Veranstaltung
            // abwesend), nehmen nicht teil: nicht in der Liste und im eigenen Plan keine Veranstaltung (ausgenommen schulweite Veranstaltungen
            // ohne Teilnehmerliste)
            var iso = Iso(d);
            var lehrer = t.Entfernt is { } entfernt
                ? t.Lehrer.Where(l => !entfernt.Any(x => x.Datum == iso && Ci.Equals(x.Lehrer, l))).ToList()
                : t.Lehrer.Where(l => !LehrerAbwesend(s, d, l, von, bis)).ToList();
            if (typ == Elementtyp.Lehrer && !schulweit && Enthaelt(t.Lehrer, kurz) && !Enthaelt(lehrer, kurz)) continue;
            res.Add(new Ereignis(t.Titel, t.Art, von, bis, von <= 1 && bis >= letzte, t.Klassen, lehrer, t.Raeume));
        }
        return res.OrderBy(e => !e.Ganztaegig).ThenBy(e => e.Von).ToList();
    }

    /// <summary>Wochenplan eines Elements ab Montag.</summary>
    public Wochenplan Wochenplan(Stand s, string typ, string kurz, DateOnly datum, bool kollegium, Func<DateOnly, IEnumerable<Rohstunde>>? zusaetzlich = null)
    {
        var montag = Montag(datum);
        var tage = Math.Clamp(s.Paket.Zeitraster.TageProWoche, 1, 7);
        var koepfe = new List<Tageskopf>();
        var karten = new List<Karte>();
        var aufsichten = new List<Aufsicht>();
        for (var i = 0; i < tage; i++)
        {
            var d = montag.AddDays(i);
            var kopf = Kopf(s, d, typ, kurz, kollegium);
            koepfe.Add(kopf);
            if (kopf.Frei) continue;
            karten.AddRange(Karten(s, d, typ, kurz, zusaetzlich?.Invoke(d)));
            if (typ == Elementtyp.Lehrer && kollegium) aufsichten.AddRange(Aufsichten(s, d, kurz));
            // Raumplan eines Aufsichtsorts (z. B. „Einfahrt“, „Hof“): wer dort wann Aufsicht führt
            if (typ == Elementtyp.Raum && kollegium) aufsichten.AddRange(AufsichtenAmOrt(s, d, kurz));
        }
        return new Wochenplan(typ, kurz, Name(s, typ, kurz), Iso(montag), Woche(s, montag), Zeitraster(s), koepfe, karten, aufsichten);
    }

    /// <summary>Tagesübersicht aller Klassen, Lehrkräfte bzw. Räume (nur Elemente mit Stunden).</summary>
    public Tagesuebersicht Tag(Stand s, string typ, DateOnly d, bool kollegium, Func<DateOnly, IEnumerable<Rohstunde>>? zusaetzlich = null)
    {
        var kopf = Kopf(s, d, "", "", kollegium);
        var zeilen = new List<Tageszeile>();
        if (!kopf.Frei)
        {
            var extra = zusaetzlich?.Invoke(d).ToList();
            IEnumerable<WebElement> elemente = typ switch
            {
                Elementtyp.Klasse => s.Paket.Elemente.Klassen,
                Elementtyp.Lehrer => s.Paket.Elemente.Lehrer,
                _ => s.Paket.Elemente.Raeume,
            };
            foreach (var e in elemente.OrderBy(e => e.Kurz, StringComparer.Create(new System.Globalization.CultureInfo("de-DE"), true)))
            {
                var k = Karten(s, d, typ, e.Kurz, extra);
                k = k.Concat(EreignisKarten(s, d, typ, e.Kurz, k)).OrderBy(x => x.Von).ToList();
                if (k.Count > 0) zeilen.Add(new Tageszeile(e.Kurz, e.Name, k));
            }
        }
        return new Tagesuebersicht(typ, Iso(d), kopf, Zeitraster(s), zeilen);
    }
}
