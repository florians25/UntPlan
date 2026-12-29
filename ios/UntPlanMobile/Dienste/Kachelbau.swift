import SwiftUI

// Übersetzt den Wochenplan (Karten, Tagesköpfe, Aufsichten) in Kacheln für das Raster – nach derselben Logik wie
// UntPlanMobile (Dienste/Kachelbau.cs und app.js): Art der Kachel, Zeilen mit Plaketten, Durchstreichungen,
// abgegebene Stunden (Eckklammern), Bereitschaften, Veranstaltungen als grüne Kachel in einer Spur, Pausenaufsichten als Pillen,
// vergangene Stunden und die Anordnung paralleler Stunden (Spuren nebeneinander wie im Web, Zählerkarte).

// MARK: - Zeitraster

/// Stunde des Zeitrasters in Minuten seit Mitternacht.
struct Rasterzeit: Identifiable {
    let nr: Int
    let beginn: Int
    let ende: Int

    var id: Int { nr }

    static func minuten(_ text: String) -> Int? {
        let teile = text.split(separator: ":")
        guard teile.count >= 2, let h = Int(teile[0]), let m = Int(teile[1].prefix(2)) else { return nil }
        return h * 60 + m
    }

    static func uhrzeit(_ minuten: Int) -> String {
        String(format: "%02d:%02d", minuten / 60, minuten % 60)
    }

    /// Zeitraster aus dem Plan; ohne Raster 45-Minuten-Stunden ab 8 Uhr.
    static func aus(_ plan: Wochenplan) -> [Rasterzeit] {
        let aus = plan.zeitraster.compactMap { z -> Rasterzeit? in
            guard let b = minuten(z.beginn), let e = minuten(z.ende), e > b else { return nil }
            return Rasterzeit(nr: z.nr, beginn: b, ende: e)
        }
        .sorted { $0.beginn < $1.beginn }
        if !aus.isEmpty { return aus }
        let anzahl = max(plan.karten.map(\.bis).max() ?? 8, 8)
        return (1...anzahl).map { nr in
            let b = 480 + (nr - 1) * 50
            return Rasterzeit(nr: nr, beginn: b, ende: b + 45)
        }
    }
}

// MARK: - Kachel

/// Art einer Kachel (entspricht blockType der PWA).
enum Kachelart: Equatable {
    /// Unterricht wie geplant
    case normal
    /// Vertretung bzw. Änderung (grün)
    case aenderung
    /// Entfall (rosa, roter Rahmen, durchgestrichen)
    case entfall
    /// Klausur bzw. Prüfung (gelb)
    case klausur
    /// Raumbuchung bzw. Termin (hellgrün, dünner Rahmen)
    case termin
    /// Stunde läuft ohne die betrachtete Lehrkraft (durchsichtig, Eckklammern, Kürzel durchgestrichen)
    case abgegeben
    /// Bereitschaft (gestrichelter Rahmen)
    case bereitschaft
    /// Bereitschaft der abwesenden Lehrkraft (durchsichtig, Eckklammern, Kürzel durchgestrichen)
    case bereitschaftAbwesend
    /// Veranstaltung (grüne Kachel wie eine Änderung, in einer Spur neben parallelen Stunden)
    case veranstaltung
    /// Ganztägiger Termin als Pille über der ersten Stunde
    case ganztagTermin
    /// Pausenaufsicht als Pille in der Pause
    case aufsicht
    /// Raumsperre (Administration → Raumsperren): graue Fläche über die gesperrten Stunden, mittig „Gesperrt“ – nicht antippbar
    case gesperrt
}

enum Aufsichtsstand {
    case regulaer
    /// eingesprungen (grün, „…“ rechts)
    case vertretung
    /// abgegeben bzw. offen (durchsichtig, Eckklammern, „…“ rechts)
    case abgegeben
    /// entfällt (rosa, roter Rahmen, Ort durchgestrichen – wie eine entfallene Stunde)
    case entfall
}

/// Teil einer Kartenzeile: Text, grüne Plakette oder durchgestrichener (wegfallender) Wert.
struct Kachelteil: Hashable {
    enum Stil: Hashable {
        case text
        case plakette
        case weg
        /// Offene Vertretung: abwesende Lehrkraft durchgestrichen in grüner Plakette
        case offen
    }

    var text: String
    var stil: Stil = .text
    /// Trennzeichen nach dem Teil (bei Listen)
    var trenner: String = ""
}

/// Zeile einer Kachel (Klasse, Lehrkraft, Fach, Raum, Anlass).
struct Kachelzeile: Hashable {
    var schluessel: String
    var teile: [Kachelteil]
    var fett: Bool = false

    var text: String { teile.map { $0.text + $0.trenner }.joined() }
    var nurText: Bool { teile.allSatisfy { $0.stil == .text } }
}

/// Marker oben rechts auf der Karte (Feld `marker` der Karte, Reihenfolge vom Server).
enum Kachelmarker: String, Hashable {
    case verlegungVon
    case verlegungNach
    case entfall
    case pruefung
    case plus
    case aenderung

    /// Nachsichtig lesen (Groß-/Kleinschreibung, Umlaute, Bindestriche); Unbekanntes entfällt.
    static func lesen(_ roh: String) -> Kachelmarker? {
        let t = roh.lowercased().replacingOccurrences(of: "-", with: "").replacingOccurrences(of: "_", with: "")
            .replacingOccurrences(of: "ü", with: "ue").replacingOccurrences(of: "ä", with: "ae")
        switch t {
        case "verlegungvon", "von": return .verlegungVon
        case "verlegungnach", "nach": return .verlegungNach
        case "entfall": return .entfall
        case "pruefung", "klausur": return .pruefung
        case "plus", "zusatz": return .plus
        case "aenderung", "geaendert": return .aenderung
        default: return nil
        }
    }
}

/// Eine Kachel im Raster.
struct Kachel: Identifiable {
    var id = UUID()
    var karte: Karte?
    var aufsicht: Aufsicht?
    var art: Kachelart
    var datum: String
    var von: Int
    var bis: Int
    /// Beginn und Ende in Minuten (Aufsicht, Termin-Pille: nach Uhrzeit, sonst aus dem Raster)
    var beginn: Int
    var ende: Int
    /// Nach Uhrzeit gesetzt (Aufsicht, Termin-Pille)
    var inPause: Bool = false
    var vorErsterStunde: Bool = false
    /// Frühaufsicht mit Zeitraum aus dem Zeitraster (Pausendauer vor der 1. Stunde): steht maßstäblich über der Linie der 1. Stunde
    var fruehaufsichtMitZeit: Bool { vorErsterStunde && art == .aufsicht && ende > beginn }
    /// Feld (Raumsperre) – liegt vor den verdrängten Stunden
    var feld: Bool = false
    var vergangen: Bool = false
    var zeilen: [Kachelzeile] = []
    /// Balkenfarbe (Fachfarbe), nil = Grau
    var balkenHex: String = ""
    var info: Bool = false
    var hausaufgabe: Bool = false
    var aufsichtsstand: Aufsichtsstand = .regulaer
    /// Fach, Anlass bzw. Aufsichtsort
    var titel: String = ""
    var rang: Int = 1
    /// Zusatzstunde (Plakette in den Details)
    var zusatz: Bool = false
    /// Nur der Raum hat sich geändert (grüne Karte wie eine Änderung, neuer Raum als grüne Plakette – nie gelb wie eine Prüfung)
    var raumAenderung: Bool = false
    /// Stunde findet online statt: Online-Zeichen unten rechts
    var online: Bool = false
    /// Marker oben rechts (untereinander) laut Server; nil = älterer Server ohne Marker (iOS zeigt sie nicht)
    var marker: [Kachelmarker]? = nil
    /// An einer Pause geteilter Teil einer Karte: Kennung der ganzen Karte (alle Teile bekommen dieselbe Spur wie im Web)
    var stamm: UUID? = nil

    /// Zeigt Text beim Antippen (alles außer der Ganztags-Pille).
    var antippbar: Bool { art != .ganztagTermin && art != .gesperrt && !ohneDetails }
    /// Stundenplanformat ohne „Zugriff auf Stundendetails“: die Stunde lässt sich nicht öffnen
    var ohneDetails = false

    var dauer: Int { max(1, bis - von + 1) }

    /// Grüne Karte (Änderung, Vertretung, Raumänderung, Zusatzstunde, Veranstaltung): hat bei parallelen Blöcken immer Vorrang
    /// (steht ganz links, die parallelen Stunden – z. B. entfallene – rechts daneben).
    var gruen: Bool { art == .aenderung || art == .veranstaltung || (raumAenderung && art == .normal) }

    /// Überlappen sich die Zeiträume (Minuten)? Aneinanderstoßende Blöcke (Ende = Beginn) überlappen nicht.
    func ueberlappt(_ o: Kachel) -> Bool {
        beginn < o.ende && o.beginn < ende
    }
}

/// Lage einer Kachel in der Tagesspalte (Anteile der Spaltenbreite).
struct Kachellage: Identifiable {
    var kachel: Kachel
    /// linker Rand und Breite als Bruchteil der Spalte, dazu Abzug in Punkten (Luft zwischen Spuren)
    var links: CGFloat = 0
    var breite: CGFloat = 1
    var luecke: CGFloat = 0
    /// Spur (Spalte) in der Gruppe gleichzeitiger Kacheln und Zahl der Spuren im Bereich; jede Kachel ist eine Spur breit
    var spur: Int = 0
    var spuren: Int = 1

    var id: UUID { kachel.id }
}

/// Zählerkarte am rechten Rand der Tagesspalte: so viele Stunden liegen dahinter (nur wenn nicht alle gleichzeitigen
/// Blöcke mit Mindestbreite nebeneinander in die Spalte passen).
struct Zaehlstreifen: Identifiable {
    /// Feste Kennung aus vorderer Kachel und Stunden: bleibt beim erneuten Anordnen gleich (keine neuen Ansichten)
    var id: String { "\(vorne.id.uuidString)-\(von)-\(bis)" }
    var von: Int
    var bis: Int
    /// Zeitraum der verdeckten Kacheln in Minuten (Aufsicht: ihre Pause)
    var beginn: Int
    var ende: Int
    var kacheln: [Kachel]
    var vorne: Kachel

    var entfall: Bool { kacheln.contains { $0.art == .entfall } }
    /// Verdeckt eine grüne Karte (Vertretung, Änderung, Raumänderung) – hat Vorrang vor Prüfung und Entfall
    var aenderung: Bool { kacheln.contains(where: \.gruen) }
    var klausur: Bool { kacheln.contains { $0.art == .klausur } }
    /// Alle verdeckten Stunden liegen in der Vergangenheit
    var vergangen: Bool { !kacheln.isEmpty && kacheln.allSatisfy(\.vergangen) }
}

/// Ergebnis für eine Tagesspalte.
struct Tagesbelegung {
    var lagen: [Kachellage] = []
    var streifen: [Zaehlstreifen] = []
}

// MARK: - Kachelbau

enum Kachelbau {
    /// Kacheln eines Tages.
    static func tag(_ tag: Tageskopf, plan: Wochenplan, raster: [Rasterzeit], typ: String, element: String, jetzt: Date) -> [Kachel] {
        guard !tag.frei, let erste = raster.first, let letzte = raster.last else { return [] }
        let ich = (plan.element.isEmpty ? element : plan.element).uppercased()
        var karten = plan.karten.filter { $0.datum == tag.datum }
        // Raumplan: Stunden, die aus diesem Raum genommen wurden (Raum nur noch als alter Wert), erscheinen nicht mehr
        if typ == "raum" && !ich.isEmpty {
            karten = karten.filter { !ausRaumGenommen($0, raum: ich) }
        }
        var kacheln = karten.compactMap { ausKarte($0, typ: typ, ich: ich, raster: raster) }
        // Bereitschaft im Lehrerplan: hält die Lehrkraft darin eine Vertretung, entfällt nur diese Stunde der Bereitschaft
        if typ == "lehrer" {
            var belegt = Set<Int>()
            for k in karten where ["geaendert", "klausur", "regulaer"].contains(k.status) && !istBereitschaft(k) {
                for s in k.von...max(k.bis, k.von) { belegt.insert(s) }
            }
            if !belegt.isEmpty { kacheln = bereitschaftenKuerzen(kacheln, belegt: belegt, raster: raster) }
        }

        // Veranstaltungen, die nicht schon als Karte (Teilnahme) im Plan stehen
        for e in tag.ereignisse {
            if karten.contains(where: { $0.text == e.titel && $0.von <= max(e.bis, e.von) && $0.bis >= e.von }) { continue }
            let von = max(e.von, erste.nr)
            let bis = min(max(e.bis, von), letzte.nr)
            let ganz = e.ganztaegig || e.von <= 0 || (von <= erste.nr && bis >= letzte.nr)
            let titel = e.titel.isEmpty ? e.art : e.titel
            if !ganz {
                let k = Karte(datum: tag.datum, von: von, bis: bis,
                              beginn: raster.first(where: { $0.nr == von }).map { Rasterzeit.uhrzeit($0.beginn) } ?? "",
                              ende: raster.first(where: { $0.nr == bis }).map { Rasterzeit.uhrzeit($0.ende) } ?? "",
                              status: "veranstaltung",
                              klassen: e.klassen.map { Wert(k: $0) }, lehrer: e.lehrer.map { Wert(k: $0) },
                              raeume: e.raeume.map { Wert(k: $0) }, art: e.art.isEmpty ? "Veranstaltung" : e.art, text: titel)
                if let v = ausKarte(k, typ: typ, ich: ich, raster: raster) { kacheln.append(v) }
                continue
            }
            // Findet an dem Tag Unterricht statt, steht der Termin als Pille über der ersten Stunde – sonst als Fläche über den Tag
            let unterricht = kacheln.contains { $0.art != .entfall && $0.art != .aufsicht && $0.art != .veranstaltung && !$0.feld }
            let k = Karte(datum: tag.datum, von: erste.nr, bis: letzte.nr, beginn: Rasterzeit.uhrzeit(erste.beginn),
                          ende: Rasterzeit.uhrzeit(letzte.ende), status: "termin",
                          klassen: e.klassen.map { Wert(k: $0) }, lehrer: e.lehrer.map { Wert(k: $0) },
                          raeume: e.raeume.map { Wert(k: $0) }, art: "Termin", text: titel)
            var kachel = Kachel(karte: k, art: unterricht ? .ganztagTermin : .termin, datum: tag.datum,
                                von: erste.nr, bis: unterricht ? erste.nr : letzte.nr,
                                beginn: unterricht ? erste.beginn - 15 : erste.beginn,
                                ende: unterricht ? erste.beginn : letzte.ende)
            kachel.titel = titel
            kachel.inPause = unterricht
            kachel.vorErsterStunde = unterricht
            kachel.zeilen = [Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: titel)], fett: true)]
            let wer = (e.lehrer + e.klassen).filter { !$0.isEmpty }
            if !unterricht && !wer.isEmpty {
                kachel.zeilen.append(Kachelzeile(schluessel: "klasse", teile: [Kachelteil(text: wer.joined(separator: ","))]))
            }
            kachel.rang = 2
            kacheln.append(kachel)
        }

        // Pausenaufsichten: Blöcke über ihre Pause hinweg teilen, damit die Aufsicht in einer echten Lücke steht
        let aufsichten = plan.aufsichten.filter { $0.datum == tag.datum }
        if !aufsichten.isEmpty {
            let pausen = Set(aufsichten.map(\.nachStunde).filter { $0 >= 1 })
            kacheln = anPausenTeilen(kacheln, pausen: pausen, raster: raster)
            kacheln.append(contentsOf: aufsichten.map { aufsichtKachel($0, raster: raster, ich: ich) })
        }

        // Vergangene Stunden
        for i in kacheln.indices {
            kacheln[i].vergangen = istVergangen(kacheln[i], jetzt: jetzt)
        }
        // Stundenplanformat der Administration: Zeilen in dessen Reihenfolge und Namensform
        if let format = plan.format, !format.elemente.isEmpty {
            for i in kacheln.indices where kacheln[i].art != .aufsicht && kacheln[i].art != .termin && kacheln[i].art != .ganztagTermin {
                kacheln[i].zeilen = formatZeilen(kacheln[i], format: format, namen: plan.langnamen)
            }
        }
        if plan.format?.details == false {
            for i in kacheln.indices where kacheln[i].art != .aufsicht { kacheln[i].ohneDetails = true }
        }
        return kacheln
    }

    /// Kachelzeilen nach Stundenplanformat: je Element (Klasse, Lehrkraft, Fach, Raum, Notizen) die vorhandene Zeile – Labels bleiben –,
    /// Kürzel durch Langname bzw. „Langname (Kurzname)“ ersetzt; das erste Element fett oben. Ohne passende Zeile bleibt die Kachel unverändert.
    static func formatZeilen(_ kachel: Kachel, format: Planformat, namen: [String: [String: String]]) -> [Kachelzeile] {
        let vorhanden = kachel.zeilen
        func benannt(_ zeile: Kachelzeile, art: String, form: String) -> Kachelzeile {
            guard form != "kurz", let tabelle = namen[art] else { return zeile }
            var z = zeile
            z.teile = z.teile.map { t in
                var n = t
                if let lang = tabelle[t.text] ?? tabelle.first(where: { $0.key.caseInsensitiveCompare(t.text) == .orderedSame })?.value {
                    n.text = form == "lang" ? lang : "\(lang) (\(t.text))"
                }
                return n
            }
            return z
        }
        var neu: [Kachelzeile] = []
        for el in format.elemente {
            if el.art == "notiz" {
                let notiz = kachel.karte?.notizSchueler.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                if !notiz.isEmpty { neu.append(Kachelzeile(schluessel: "notiz", teile: [Kachelteil(text: notiz)])) }
                continue
            }
            if let z = vorhanden.first(where: { $0.schluessel == el.art }) { neu.append(benannt(z, art: el.art, form: el.name)) }
        }
        guard !neu.isEmpty else { return vorhanden }
        for i in neu.indices { neu[i].fett = i == 0 }
        return neu
    }

    // MARK: Karte → Kachel

    /// Bereitschaftsstunde (ausdrücklich, Status oder Fach „BER“ …).
    static func istBereitschaft(_ k: Karte) -> Bool {
        if k.bereitschaft || k.status == "bereitschaft" { return true }
        let f = k.fach.uppercased()
        if f == "BER" || f == "ZBER" || f.hasPrefix("BER ") || f == "BEREIT" { return true }
        if k.fachName.lowercased().contains("bereitschaft") { return true }
        return k.art.lowercased().contains("bereitschaft")
    }

    /// Bereitschaft, bei der die eingeteilte Lehrkraft abwesend ist.
    static func istBereitschaftAbwesend(_ k: Karte) -> Bool {
        guard istBereitschaft(k) else { return false }
        if k.lehrerAbwesend { return true }
        if k.status == "abwesend" || k.status == "entfall" || k.status == "offen" { return true }
        return !k.lehrer.isEmpty && k.lehrer.allSatisfy { $0.k.isEmpty && !($0.alt ?? "").isEmpty }
    }

    /// Steht der Raum nur noch als alter (weggefallener) Wert in der Stunde – die Stunde wurde aus dem Raum genommen?
    static func ausRaumGenommen(_ k: Karte, raum: String) -> Bool {
        guard !raum.isEmpty else { return false }
        if k.raeume.contains(where: { gleich($0.k, raum) }) { return false }
        // offene Raumvertretung (noch kein neuer Raum, „???“): bleibt wie im Web im Raumplan – nur eine in einen anderen Raum
        // verlegte Stunde verschwindet
        guard k.raeume.contains(where: { !$0.k.isEmpty && $0.k != "???" }) else { return false }
        return k.raeume.contains { gleich($0.alt ?? "", raum) }
    }

    private static let zusatzArten = ["sondereinsatz", "zusatz", "verlegung", "statt", "mitbetreuung"]

    /// Vertretungsart Sondereinsatz („Sondereinsatz“, „Sondereins.“) – nicht „Sondereins. zu Vormerkung“.
    static func istSondereinsatz(_ art: String) -> Bool {
        let a = art.trimmingCharacters(in: .whitespaces).lowercased()
        return a.hasPrefix("sondereins") && !a.contains("vormerk")
    }

    static func istZusatzstunde(_ k: Karte) -> Bool {
        // Sondereinsatz: immer zusätzliche Unterrichtsstunde (auch anstelle einer regulären Stunde, auch ohne Fach) – nur nicht als
        // Entfall bzw. abgegebene Stunde und nicht als Verlegung
        if istSondereinsatz(k.art) { return k.status == "geaendert" && k.verlegung == nil }
        if k.zusaetzlich { return true }
        guard k.status == "geaendert", !k.fach.isEmpty else { return false }
        let a = k.art.lowercased()
        if zusatzArten.contains(where: { a.contains($0) }) { return true }
        // Fehlt nur eine Klasse der Kopplung (Klassenabwesenheit), ist das keine Zusatzstunde – die Lehrkraft hält ihre
        // Stunde wie immer (kein Lehrer-Label, keine Pille), auch wenn die Karte keinen Unterricht nennt
        if !weggefalleneKlassen(k).isEmpty || !k.abwesendeKlassen.isEmpty { return false }
        return k.unterricht == nil
    }

    private static func gleich(_ a: String, _ b: String) -> Bool {
        a.caseInsensitiveCompare(b) == .orderedSame
    }

    /// Platzhalter statt einer Lehrkraft (Zusatzstunde ohne Lehrkraft, offene Vertretung)
    static let platzhalter: Set<String> = ["---", "???", "+", "+++"]

    private static func werte(_ w: [Wert]) -> [String] {
        w.map(\.k).filter { !$0.isEmpty }
    }

    /// Werte ohne Doppelte (Groß-/Kleinschreibung egal), Reihenfolge bleibt.
    private static func einmal(_ liste: [String]) -> [String] {
        var ergebnis: [String] = []
        for w in liste where !w.isEmpty && !ergebnis.contains(where: { gleich($0, w) }) { ergebnis.append(w) }
        return ergebnis
    }

    /// Abwesende Koppelklassen: Einträge ohne neuen Wert mit gesetztem alten Wert (ohne Doppelte).
    static func weggefalleneKlassen(_ k: Karte) -> [String] {
        var ergebnis: [String] = []
        for w in k.klassen + k.mitklassen where w.k.isEmpty {
            if let a = w.alt, !a.isEmpty, !ergebnis.contains(where: { gleich($0, a) }) { ergebnis.append(a) }
        }
        return ergebnis
    }

    /// Ursprungswerte geänderter Einträge (ohne Doppelte; ein „alter“ Wert gleich dem neuen zählt nicht).
    private static func alte(_ w: [Wert]) -> [String] {
        var ergebnis: [String] = []
        for x in w where x.neu || x.k.isEmpty {
            if let a = x.alt, !a.isEmpty, !gleich(a, x.k), !ergebnis.contains(where: { gleich($0, a) }) { ergebnis.append(a) }
        }
        return ergebnis
    }

    /// Vertretungsart einer reinen Raumänderung (nur der Raum ändert sich; Lehrkraft, Klasse und Fach bleiben).
    static func istRaumaenderungsArt(_ art: String) -> Bool {
        let a = art.lowercased()
        return ["raumänderung", "raumaenderung", "raumvertretung", "raum-vertretung", "raumwechsel", "raumtausch"]
            .contains { a.contains($0) }
    }

    /// Reine Raumänderung laut Vertretungsart: Lehrkräfte tragen dann kein Änderungs-Label (auch wenn ein Wert als „neu“
    /// gekennzeichnet ist), der Raum dagegen immer – offene bzw. entfernte Lehrkräfte bleiben, wie sie sind.
    static func raumaenderungNormalisiert(_ original: Karte) -> Karte {
        var k = original
        guard istRaumaenderungsArt(k.art), k.status != "entfall", !k.istOffeneVertretung else { return k }
        k.lehrer = k.lehrer.map { w in
            guard !w.k.isEmpty, w.ersetzt || w.plus || w.neu else { return w }
            return Wert(k: w.k)
        }
        // Mehrere Klassen: bei einer reinen Raumänderung bleiben alle Klassen schlicht stehen (kein Klassen-Label, keine
        // fehlt) – nur „neu“/„plus“ ohne abweichenden alten Wert fällt weg; ersetzte bzw. abwesende Klassen bleiben.
        k.klassen = k.klassen.map { w in
            let alt = (w.alt ?? "").trimmingCharacters(in: .whitespaces)
            guard !w.k.isEmpty, w.plus || w.neu, alt.isEmpty || gleich(alt, w.k) else { return w }
            return Wert(k: w.k)
        }
        return k
    }

    /// Karte mit mehreren Lehrkräften (Kopplung, Konferenz, Zusatzstunde): Eine Lehrkraft, die fehlt und die niemand vertritt
    /// (kein neuer Wert), steht durchgestrichen im grünen Label – die Stunde findet mit den übrigen statt, die schlicht dastehen.
    /// Für eine Vertretung steht nur die Vertretung im Label. Fehlen alle (bzw. entfällt die Stunde), bleibt die Karte unverändert
    /// (Entfall bzw. offene Vertretung). Im Plan einer anderen beteiligten Lehrkraft (bzw. der Klasse, des Raums) ist die Stunde eine
    /// grüne Änderung, keine offene Vertretung (`ichAbwesend` false); im Plan der fehlenden Lehrkraft selbst „abwesend“ (Eckklammern).
    static func mitAbwesendenLehrkraeften(_ original: Karte, typ: String, ich: String) -> (karte: Karte, ichAbwesend: Bool) {
        var k = original
        let anwesend = k.lehrer.filter { !$0.k.isEmpty && !["???", "---", "+", "+++"].contains($0.k) }
        guard k.lehrer.count > 1, !anwesend.isEmpty, !k.istEntfall,
              k.lehrer.contains(where: { $0.k.isEmpty || $0.k == "???" }) else { return (k, false) }
        let ichAbwesend = typ == "lehrer" && !ich.isEmpty
            && k.lehrer.contains { ($0.k.isEmpty || $0.k == "???") && gleich($0.alt ?? "", ich) }
        if !ichAbwesend {
            k.vertretungOffen = false
            if k.status == "offen" || k.status == "abwesend" { k.status = "geaendert" }
        }
        return (k, ichAbwesend)
    }

    /// Lehrkräfte einer Zusatzstunde: alle Beteiligten je einmal schlicht (ohne Plakette, ohne „+“ – wie im Original) – auch ein als
    /// ersetzt gemeldeter alter Wert; nie durchgestrichen, nie „alt | neu“. „---“ und „???“ zählen nicht.
    static func zusatzLehrer(_ lehrer: [Wert]) -> [Wert] {
        var namen: [String] = []
        for w in lehrer {
            for x in [w.k, w.alt ?? ""] {
                let t = x.trimmingCharacters(in: .whitespaces)
                guard !t.isEmpty, !["---", "???", "+", "+++"].contains(t), !namen.contains(where: { gleich($0, t) }) else { continue }
                namen.append(t)
            }
        }
        return namen.map { Wert(k: $0) }
    }

    /// Zusatzstunde (Sondereinsatz, zusätzlicher Unterricht, Fachänderung): alle beteiligten Lehrkräfte schlicht ohne Plakette (keine
    /// Durchstreichung, kein „alt | neu“); nur ein geänderter Raum steht als grüne Plakette – nicht bei einer
    /// Veranstaltung und nicht bei einer Vertretung ohne bzw. noch ohne Lehrkraft (dort bleibt die bisherige durchgestrichen).
    static func zusatzNormalisiert(_ original: Karte) -> Karte {
        var k = original
        guard k.status == "geaendert", k.istZusatzstunde, !k.fach.isEmpty, !k.vertretungOffen,
              !k.lehrer.contains(where: { $0.k.isEmpty && !($0.alt ?? "").isEmpty }) else { return k }
        let neu = zusatzLehrer(k.lehrer)
        if !neu.isEmpty { k.lehrer = neu }
        return k
    }

    /// Raumplan: Stunden mit abwesender Lehrkraft erscheinen wie im Klassenplan als Änderung (grün) – nie als Entfall
    /// oder abgegebene Stunde. Ältere Antworten melden sie noch mit Status „abwesend“ (ohne `lehrerAbwesend`): mit
    /// Vertretung wird daraus „geaendert“ (abwesende Lehrkraft durchgestrichen, Vertretung als grüne Plakette), ohne
    /// Vertretung „offen“ (Kürzel durchgestrichen in der grünen Plakette).
    static func raumplanNormalisiert(_ original: Karte) -> Karte {
        var k = original
        guard !istBereitschaft(k) else { return k }
        k.lehrerAbwesend = false
        guard k.status == "abwesend" else { return k }
        let vertreten = k.lehrer.contains { $0.neu && !$0.k.isEmpty }
        let schonOffen = k.lehrer.contains { $0.k.isEmpty && !($0.alt ?? "").isEmpty }
        if vertreten {
            k.status = "geaendert"
        } else {
            if !schonOffen {
                k.lehrer = k.lehrer.map { w in
                    w.k.isEmpty ? w : Wert(k: "", alt: w.k, neu: true)
                }
            }
            if k.lehrer.isEmpty { k.vertretungOffen = true }
            k.status = "offen"
        }
        return k
    }

    /// Eine Stundenkarte als Kachel (nil = nichts anzuzeigen).
    static func ausKarte(_ original: Karte, typ: String, ich: String, raster: [Rasterzeit]) -> Kachel? {
        // Koppelklassen: abwesende Klassen kommen als {k:"", alt:"INF13"}. Im Plan der abwesenden Klasse selbst
        // erscheint die Stunde wie deren Abwesenheit (Klasse als abwesend vermerkt).
        var k = original
        if typ == "klasse" && !ich.isEmpty
            && k.klassen.contains(where: { $0.k.isEmpty && gleich($0.alt ?? "", ich) }) {
            k.klassen = k.klassen.map { w in
                w.k.isEmpty && gleich(w.alt ?? "", ich) ? Wert(k: w.alt ?? "", alt: nil, neu: false) : w
            }
            if !k.abwesendeKlassen.contains(where: { gleich($0, ich) }) { k.abwesendeKlassen.append(ich) }
        }
        if typ == "raum" { k = raumplanNormalisiert(k) }
        k = raumaenderungNormalisiert(k)
        // Mehrere Lehrkräfte, eine fehlt ohne Vertretung: sie steht durchgestrichen im Label (Kachel und Details)
        let abwesendeLehrkraefte = mitAbwesendenLehrkraeften(k, typ: typ, ich: ich)
        k = abwesendeLehrkraefte.karte
        k = zusatzNormalisiert(k)
        let lage = zeitraum(k, raster: raster)
        var kachel = Kachel(karte: k, art: .normal, datum: k.datum, von: k.von, bis: max(k.bis, k.von),
                            beginn: lage.beginn, ende: lage.ende)
        kachel.balkenHex = k.farbe
        // Info-Zeichen nur bei echtem Text (nicht bei bloßer Art wie „Sondereinsatz“) bzw. Notizen
        kachel.info = (!k.anzeigeText.isEmpty && !istEntfaelltText(k.anzeigeText)) || !k.notizSchueler.isEmpty || !k.notizLehrer.isEmpty
        kachel.hausaufgabe = k.hausaufgabeFaellig
        kachel.online = k.online && !k.istEntfall && k.status != "abwesend"
        // Server-Marker (oben rechts) zeigt nur das Web – iOS-Karten haben oben rechts nie ein Zeichen
        // Zusatzstunde: automatische Standardtexte erscheinen nicht – manuell eingegebene Vertretungstexte (und Notizen)
        // zeigen das Info-Zeichen
        if k.istZusatzstunde {
            kachel.info = !k.zusatzText.isEmpty || !k.notizSchueler.isEmpty || !k.notizLehrer.isEmpty
        }

        // Raumsperre: graue Fläche über die gesperrten Stunden, mittig „Gesperrt“ (bzw. der Text der Sperre)
        if k.status == "gesperrt" {
            kachel.art = .gesperrt
            kachel.feld = true
            kachel.info = false
            kachel.online = false
            kachel.hausaufgabe = false
            kachel.titel = k.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? "Gesperrt" : k.text
            kachel.zeilen = [Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: kachel.titel)])]
            kachel.rang = 3
            return kachel
        }

        // Veranstaltung: normale Kachel in einer Spur (neben parallelen Stunden), grün wie eine Änderung
        if k.status == "veranstaltung" || (k.status == "geaendert" && k.unterricht == nil && k.fach.isEmpty && !k.anzeigeText.isEmpty) {
            kachel.art = .veranstaltung
            kachel.online = false
            kachel.titel = k.anzeigeText.isEmpty ? k.anzeigeArt : k.anzeigeText
            kachel.zeilen = veranstaltungsZeilen(k, typ: typ, ich: ich, anlass: kachel.titel)
            // Infotext der Veranstaltung (in den Details als Zeile „Information“): Info-Zeichen unten rechts
            kachel.info = !veranstaltungsInfo(k).isEmpty
            kachel.rang = 2
            return kachel.zeilen.isEmpty ? nil : kachel
        }

        // Bereitschaft
        if istBereitschaft(k) {
            let titel = k.fach.isEmpty ? "Bereitschaft" : k.fach
            kachel.titel = titel
            kachel.info = !k.anzeigeText.isEmpty && !istEntfaelltText(k.anzeigeText)
            kachel.hausaufgabe = false
            kachel.online = false
            if istBereitschaftAbwesend(k) {
                kachel.art = .bereitschaftAbwesend
                var zeilen = [Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: titel)], fett: true)]
                var lehrkraefte = k.lehrer.map { $0.k.isEmpty ? ($0.alt ?? "") : $0.k }.filter { !$0.isEmpty }
                if lehrkraefte.isEmpty && !ich.isEmpty && typ == "lehrer" { lehrkraefte = [ich] }
                if !lehrkraefte.isEmpty {
                    // Abwesende Lehrkraft als Plakette mit durchgestrichenem Kürzel
                    zeilen.append(Kachelzeile(schluessel: "lehrer", teile: liste(lehrkraefte, stil: .offen, trenner: ",")))
                }
                kachel.zeilen = zeilen
                kachel.rang = 3
            } else {
                kachel.art = .bereitschaft
                kachel.zeilen = [Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: titel)])]
            }
            return kachel
        }

        // Geänderte Werte – je Element (Klasse, Lehrkraft, Raum, Fach) nur, was sich laut Server tatsächlich geändert hat:
        // ersetzt (alt ≠ k), hinzugekommen (plus), entfernt bzw. offen (k leer, alt gesetzt). „neu“ mit alt == k zählt nicht.
        var geaendert: Set<String> = []
        if k.klassen.contains(where: \.geaendert) { geaendert.insert("klasse") }
        if k.lehrer.contains(where: \.geaendert) { geaendert.insert("lehrer") }
        if k.raeume.contains(where: \.geaendert) { geaendert.insert("raum") }
        if let alt = k.fachAlt, !alt.isEmpty, !gleich(alt, k.fach) { geaendert.insert("fach") }
        // Raumänderung ohne gekennzeichneten Wert (nur an der Art erkennbar): der Raum steht trotzdem als Plakette da
        if !geaendert.contains("raum") && !werte(k.raeume).isEmpty && istRaumaenderungsArt(k.art) {
            geaendert.insert("raum")
        }

        let offen = k.vertretungOffen || abwesendeLehrkraefte.ichAbwesend || ((k.status == "offen" || k.status == "abwesend")
            && k.lehrer.contains { $0.neu && $0.k.isEmpty && !($0.alt ?? "").isEmpty })
        var titel = k.fach
        switch k.status {
        case "regulaer":
            kachel.art = .normal
        case "geaendert", "offen", "abwesend":
            kachel.art = .aenderung
            kachel.zusatz = istZusatzstunde(k)
        case "entfall":
            kachel.art = .entfall
        case "klausur":
            kachel.art = .klausur
            if titel.isEmpty { titel = k.text.isEmpty ? "Klausur" : k.text }
        case "buchung":
            kachel.art = .termin
            if !k.raeume.isEmpty { geaendert.insert("raum") }
            if titel.isEmpty { titel = !k.text.isEmpty && k.text != "Raumbuchung" ? k.text : "Raumbuchung" }
        case "vorgemerkt":
            kachel.art = k.art.lowercased().hasPrefix("klausur") ? .klausur : .aenderung
            if titel.isEmpty { titel = k.text.isEmpty ? k.art : k.text }
        default:
            kachel.art = k.istPruefung ? .klausur : .aenderung
        }
        if k.istPruefung && k.status != "entfall" && k.status != "abwesend" { kachel.art = .klausur }
        // Plan der abwesenden Klasse selbst: die Stunde läuft mit den übrigen Klassen ohne sie weiter (wie „Lehrkraft abwesend“)
        let klasseWeg = typ == "klasse" && k.klasseAbwesend && k.status == "abwesend"
        // Koppelklasse bzw. eine der Klassen abwesend, die Stunde findet für die übrigen statt: im Plan der anderen Klassen, der
        // Lehrkraft und des Raums grün wie eine Änderung (die abwesende Klasse durchgestrichen im Label)
        let teilweiseAbwesend = !k.abwesendeKlassen.isEmpty && !k.istEntfall
            && werte(k.klassen).contains { kl in !k.abwesendeKlassen.contains { gleich($0, kl) } }
        if !klasseWeg && kachel.art == .normal && (!weggefalleneKlassen(k).isEmpty || teilweiseAbwesend) {
            kachel.art = .aenderung
            geaendert.insert("klasse")
        }
        // Nur Klassen fehlen (Klassenabwesenheit in der Kopplung) bzw. Verlegung: ein bloß als „neu“ markierter Lehrerwert ohne
        // ersetzte bzw. gestrichene Lehrkraft ist keine Lehreränderung – kein Lehrer-Label (dieselbe Lehrkraft hält die Stunde)
        // Im eigenen Lehrerplan zählt dabei nur die eigene Zeile: in einer Kopplung fällt mit der abwesenden Klasse auch deren
        // Zeile samt Lehrkraft weg – das ist keine Änderung der eigenen Stunde (kein eigenes Kürzel als Label)
        let eigeneLehrer = typ == "lehrer" && !ich.isEmpty
            ? k.lehrer.filter { gleich($0.k, ich) || gleich($0.alt ?? "", ich) }
            : k.lehrer
        if teilweiseAbwesend || !weggefalleneKlassen(k).isEmpty || k.verlegung != nil,
           !eigeneLehrer.contains(where: { w in
               let a = (w.alt ?? "").trimmingCharacters(in: .whitespaces)
               return w.plus || w.k.isEmpty || (!a.isEmpty && !gleich(a, w.k))
           }) {
            geaendert.remove("lehrer")
        }
        // Raumbuchung ohne weitere Änderung: keine Vertretung, die Kachel bleibt regulär
        if k.istRaumbuchung && (kachel.art == .aenderung || kachel.art == .termin) && geaendert.subtracting(["raum"]).isEmpty && !offen {
            kachel.art = .normal
            kachel.zusatz = false
        }
        // Online-Unterricht: keine eigene Kartenfarbe und kein Raum-Label – nur das Online-Zeichen unten rechts
        // Reine Raumänderung (keine Raumbuchung, nicht online, keine offene Vertretung): grüne Karte wie eine Änderung
        kachel.raumAenderung = geaendert == ["raum"] && !offen && !k.istRaumbuchung && !kachel.zusatz
            && (kachel.art == .aenderung || kachel.art == .normal)
        // Bloße Art-Bezeichnungen (Sondereinsatz, zusätzlicher Unterricht) erscheinen nie als Titel
        if titel.isEmpty { titel = k.anzeigeArt }
        kachel.titel = titel

        // Im eigenen Plan: Stunde wird von jemand anderem übernommen (oder ist noch offen) → läuft ohne mich
        let jetztLehrer = werte(k.lehrer).joined(separator: ",").uppercased()
        let alteLehrer = alte(k.lehrer).joined(separator: ",").uppercased()
        let abgegebenAnMich = typ != "klasse" && geaendert.contains("lehrer") && !ich.isEmpty && alteLehrer == ich && jetztLehrer != ich
        let verlegtZiel = k.art.lowercased().contains("verleg") && kachel.art == .aenderung
        let alleKlassenAbwesend = !k.klassen.isEmpty && !k.abwesendeKlassen.isEmpty
            && werte(k.klassen).allSatisfy { kl in k.abwesendeKlassen.contains { gleich($0, kl) } }
        // Raumplan: offene Vertretung bleibt eine grüne Änderungskarte (Eckklammern nur im Plan der abwesenden Lehrkraft)
        let freigegeben = ((typ != "klasse" && ((offen && typ != "raum") || abgegebenAnMich || alleKlassenAbwesend)) || klasseWeg) && !verlegtZiel
            && (kachel.art == .aenderung || kachel.art == .entfall || kachel.art == .normal)
        if freigegeben { kachel.art = .abgegeben }

        kachel.zeilen = zeilen(k, typ: typ, ich: ich, art: kachel.art, geaendert: geaendert, titel: titel,
                               klassenAbwesend: alleKlassenAbwesend || klasseWeg)
        if kachel.zeilen.isEmpty { return nil }

        // Rang: vorne steht, was tatsächlich stattfindet
        let koppAlleWeg = k.lehrer.count > 1 && k.lehrer.allSatisfy { $0.neu && $0.k.isEmpty }
        if koppAlleWeg || kachel.art == .entfall {
            kachel.rang = 4
        } else if kachel.art == .abgegeben {
            kachel.rang = 3
        } else if kachel.art == .aenderung || !geaendert.isEmpty {
            kachel.rang = 0
        } else {
            kachel.rang = 1
        }
        return kachel
    }

    /// Infotext einer Veranstaltung: Text bzw. Art und Notizen (ohne Doppelte).
    static func veranstaltungsInfo(_ k: Karte) -> String {
        var teile: [String] = []
        for t in [k.anzeigeText.isEmpty ? k.anzeigeArt : k.anzeigeText, k.notizSchueler, k.notizLehrer] {
            let w = t.trimmingCharacters(in: .whitespacesAndNewlines)
            if !w.isEmpty && !teile.contains(where: { gleich($0, w) }) { teile.append(w) }
        }
        return teile.joined(separator: "\n")
    }

    private static func istEntfaelltText(_ text: String) -> Bool {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return t == "entfällt" || t == "entfällt." || t == "entfaellt" || t == "entfaellt."
    }

    private static func liste(_ werte: [String], stil: Kachelteil.Stil, trenner: String) -> [Kachelteil] {
        werte.enumerated().map { i, w in
            Kachelteil(text: w, stil: stil, trenner: i < werte.count - 1 ? trenner : "")
        }
    }

    /// Veranstaltung wie im Original (Vorlage 7c109a75, Konferenzplan) und wie im Web bzw. in der Web-App: mit eingeteilten Lehrkräften
    /// oben (fett) die Lehrkräfte als Kommaliste ohne Leerzeichen („AI,AY,BA“) – abwesende Lehrkräfte (kein neuer Wert, alter Wert
    /// gesetzt) an ihrer Stelle durchgestrichen in grüner Plakette –, darunter der Text der Veranstaltung, dann die Räume als grüne
    /// Labels (hinzugefügter Wert, ohne „+“), zuletzt die beteiligten Klassen (im Klassenplan ohne die eigene Klasse); ohne Lehrkräfte
    /// steht der Text oben. Jede Angabe nur einmal; jede Zeile einzeilig und nur mit „…“ gekürzt (keine Anzahl „+N“).
    private static func veranstaltungsZeilen(_ k: Karte, typ: String, ich: String, anlass: String) -> [Kachelzeile] {
        // ohne Lehrkräfte kein Platzhalter („---“, „???“); abwesende in der Reihenfolge der Daten
        var lehrkraefte: [(name: String, abwesend: Bool)] = []
        for w in k.lehrer {
            let jetzt = w.k.trimmingCharacters(in: .whitespaces)
            let alt = (w.alt ?? "").trimmingCharacters(in: .whitespaces)
            let abwesend = (jetzt.isEmpty || jetzt == "???") && !alt.isEmpty && !platzhalter.contains(alt)
            let name = abwesend ? alt : jetzt
            guard !name.isEmpty, !platzhalter.contains(name), !lehrkraefte.contains(where: { gleich($0.name, name) }) else { continue }
            lehrkraefte.append((name, abwesend))
        }
        // Mit abwesenden Lehrkräften je Kürzel ein Teil (ganze Kürzel bzw. Plaketten, dahinter „…“), sonst eine Kommaliste
        var zeilen: [Kachelzeile] = []
        if !lehrkraefte.isEmpty {
            let teile: [Kachelteil]
            if lehrkraefte.contains(where: \.abwesend) {
                teile = lehrkraefte.enumerated().map { i, l in
                    Kachelteil(text: l.name, stil: l.abwesend ? .offen : .text, trenner: i < lehrkraefte.count - 1 ? "," : "")
                }
            } else {
                teile = [Kachelteil(text: lehrkraefte.map(\.name).joined(separator: ","))]
            }
            zeilen.append(Kachelzeile(schluessel: "lehrer", teile: teile, fett: true))
        }
        if !anlass.isEmpty {
            zeilen.append(Kachelzeile(schluessel: "anlass", teile: [Kachelteil(text: anlass)], fett: lehrkraefte.isEmpty))
        }
        let raeume = einmal(werte(k.raeume))
        if !raeume.isEmpty {
            zeilen.append(Kachelzeile(schluessel: "raum", teile: liste(raeume, stil: .plakette, trenner: " ")))
        }
        let klassen = einmal(werte(k.klassen)).filter { typ != "klasse" || ich.isEmpty || !gleich($0, ich) }
        if !klassen.isEmpty {
            zeilen.append(Kachelzeile(schluessel: "klasse", teile: [Kachelteil(text: klassen.joined(separator: ","))]))
        }
        return zeilen
    }

    /// Zeilen nach Vorlage – Klassenplan: Lehrkraft · Fach · Raum · Klasse; Lehrer- und Raumplan: Klasse · Fach · Raum · Lehrkraft.
    /// Die letzte Zeile entfällt, wenn sie nur das betrachtete Element wiederholt und sich nichts geändert hat.
    private static func zeilen(_ k: Karte, typ: String, ich: String, art: Kachelart, geaendert: Set<String>,
                               titel: String, klassenAbwesend: Bool) -> [Kachelzeile] {
        if art == .termin {
            var termin: [Kachelzeile] = []
            if !titel.isEmpty {
                termin.append(Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: titel)]))
            }
            let lehrkraefte = werte(k.lehrer)
            if !lehrkraefte.isEmpty {
                termin.append(Kachelzeile(schluessel: "lehrer", teile: liste(lehrkraefte, stil: .text, trenner: ",")))
            }
            let klassenNamen = werte(k.klassen)
            if !klassenNamen.isEmpty {
                termin.append(Kachelzeile(schluessel: "klasse", teile: liste(klassenNamen, stil: .text, trenner: ",")))
            }
            let raumNamen = werte(k.raeume)
            if !raumNamen.isEmpty {
                termin.append(Kachelzeile(schluessel: "raum", teile: liste(raumNamen, stil: .plakette, trenner: " ")))
            }
            for i in termin.indices { termin[i].fett = i == 0 }
            return termin
        }
        let klasseOben = klassenAbwesend && typ == "klasse"
        let erste = typ == "klasse" ? "lehrer" : "klasse"
        let letzte = typ == "klasse" ? "klasse" : "lehrer"
        // Raumplan wie in der Vorlage: Klasse, Lehrkraft, Fach, Raum („FIS4F / WE / DEU“, mehrere Räume darunter)
        let reihenfolge = klasseOben || typ == "raum" ? ["klasse", "lehrer", "fach", "raum"] : [erste, "fach", "raum", letzte]
        // Offene Vertretung (Karte „offen“ bzw. Lehrkraft ohne neuen Wert, alter Wert gesetzt): alte Lehrkraft
        // immer durchgestrichen in grüner Plakette
        let lehrerOffen = art != .entfall && k.istOffeneVertretung

        var ergebnis: [Kachelzeile] = []
        for (i, schluessel) in reihenfolge.enumerated() {
            var zeile = Kachelzeile(schluessel: schluessel, teile: [], fett: i == 0)
            var hatListe = false
            var koppliste = false
            var geaendertWert = geaendert.contains(schluessel)
            switch schluessel {
            case "lehrer":
                if k.lehrer.count > 1 {
                    // Kopplung: alle Lehrkräfte, jedes Kürzel mit eigenem Zustand – auch im Plan der abwesenden Lehrkraft.
                    // Abwesend ohne Vertretung: durchgestrichen in der grünen Plakette (offen). Abwesend mit Vertretung: auf der
                    // Karte steht NUR die Vertretung als grüne Plakette – die vertretene Lehrkraft erscheint dort gar nicht
                    // (kein durchgestrichenes Kürzel, kein „alt | neu“); sie nennen allein die Details.
                    var teile: [Kachelteil] = []
                    // Jede Lehrkraft je Rolle nur einmal: doppelt ist nur dasselbe Kürzel im selben Stil. Nimmt eine beteiligte
                    // Lehrkraft regulär teil UND vertritt zusätzlich eine abwesende Kollegin, steht sie zweimal da – schlicht und
                    // als Plakette („CS,SZ [CS]“); der schlichte Wert steht dabei vor der Plakette
                    func hinzu(_ t: Kachelteil) {
                        if teile.contains(where: { gleich($0.text, t.text) && $0.stil == t.stil }) { return }
                        if t.stil == .text, let i = teile.firstIndex(where: { gleich($0.text, t.text) && $0.stil == .plakette }) {
                            teile.insert(t, at: i)
                            return
                        }
                        teile.append(t)
                    }
                    let offenStil: Kachelteil.Stil = art == .entfall ? .weg : .offen
                    for w in k.lehrer {
                        let alt = w.alt ?? ""
                        if w.k.isEmpty {
                            if !alt.isEmpty {
                                hinzu(Kachelteil(text: alt, stil: offenStil))
                            } else if w.neu && k.vertretungOffen {
                                hinzu(Kachelteil(text: "???", stil: offenStil))
                            }
                        } else if w.neu && !alt.isEmpty && !gleich(alt, w.k) {
                            hinzu(Kachelteil(text: w.k, stil: .plakette))
                        } else {
                            hinzu(Kachelteil(text: w.k))
                        }
                    }
                    // Wer vertreten wird, steht auf der Karte überhaupt nicht (weder „offen“ noch als gewöhnliches Kürzel)
                    let vertreten = k.lehrer.filter { w in w.neu && !w.k.isEmpty && !(w.alt ?? "").isEmpty && !gleich(w.alt ?? "", w.k) }
                        .compactMap { $0.alt }
                    teile.removeAll { t in t.stil != .plakette && vertreten.contains { gleich($0, t.text) } }
                    // Vorlagen (Kopplung/Konferenz): alphabetisch – ein Label steht an seiner Stelle in der Liste („HEU, [ILK] ,JOS“);
                    // derselbe Name schlicht vor dem Label
                    teile = teile.enumerated().sorted { a, b in
                        let c = a.element.text.localizedCaseInsensitiveCompare(b.element.text)
                        return c == .orderedSame ? a.offset < b.offset : c == .orderedAscending
                    }.map(\.element)
                    let mehrere = teile.count > 1
                    // Lehrerplan (wie Vorlage 375 und im Web): nur die übrigen Lehrkräfte, nicht die Lehrkraft des Plans selbst.
                    // Plaketten (Vertretung, Abwesenheit, hinzugefügt) bleiben immer stehen; die Details nennen weiterhin alle.
                    if mehrere && typ == "lehrer" && !ich.isEmpty
                        && !k.lehrer.contains(where: { gleich($0.k, ich) && ($0.plus || ($0.neu && ($0.alt ?? "").isEmpty)) }) {
                        let uebrige = teile.filter { $0.stil != .text || !gleich($0.text, ich) }
                        if !uebrige.isEmpty { teile = uebrige }
                    }
                    if mehrere {
                        // Mehrere Lehrkräfte immer durch Komma getrennt (ohne Leerzeichen: „CS,SZ“) – nie „alt | neu“
                        for j in teile.indices { teile[j].trenner = j < teile.count - 1 ? "," : "" }
                        zeile.teile = teile
                        hatListe = true
                        koppliste = true
                    }
                }
                if !hatListe {
                    let jetzt = werte(k.lehrer).joined(separator: ", ")
                    let vorher = alte(k.lehrer).joined(separator: ", ")
                    if art == .abgegeben && !klassenAbwesend {
                        // Abgegebene Stunde: neue Lehrkraft als grüne Plakette, sonst das eigene Kürzel durchgestrichen
                        if !jetzt.isEmpty {
                            zeile.teile = [Kachelteil(text: jetzt, stil: .plakette)]
                        } else {
                            let weg = vorher.isEmpty ? (k.lehrer.compactMap { $0.alt }.first ?? ich) : vorher
                            if !weg.isEmpty { zeile.teile = [Kachelteil(text: weg, stil: .weg)] }
                        }
                        geaendertWert = true
                    } else {
                        zeile.teile = wertTeile(jetzt: jetzt, vorher: vorher, geaendert: geaendertWert)
                    }
                }
                if lehrerOffen && !koppliste {
                    for j in zeile.teile.indices where zeile.teile[j].stil == .weg {
                        zeile.teile[j].stil = .offen
                    }
                    if zeile.teile.isEmpty {
                        zeile.teile = liste(k.offeneLehrkraefte, stil: .offen, trenner: ",")
                    }
                }
            case "klasse":
                // Eigene Klasse(n) und anwesende Koppelklassen (mitklassen) – ohne Doppelte
                var namen = werte(k.klassen)
                for m in werte(k.mitklassen) where !namen.contains(where: { gleich($0, m) }) { namen.append(m) }
                let abwesend = k.abwesendeKlassen
                // Abwesende Klassen (abwesendeKlassen bzw. Koppelklassen {k:"", alt}) stehen durchgestrichen im grünen Label
                // (wie eine abwesende Lehrkraft) – die Stunde findet für die übrigen Klassen statt; beim Entfall nur durchgestrichen
                let weg = weggefalleneKlassen(k)
                let wegStil: Kachelteil.Stil = art == .entfall || k.istEntfall ? .weg : .offen
                if namen.count > 1 || !abwesend.isEmpty || !weg.isEmpty {
                    var teile = namen.map { n -> Kachelteil in
                        Kachelteil(text: n, stil: abwesend.contains { gleich($0, n) } ? wegStil : .text)
                    }
                    teile += weg.filter { w in !namen.contains { gleich($0, w) } }
                        .map { Kachelteil(text: $0, stil: wegStil) }
                    // Alle Klassen in ihrer Reihenfolge (alphabetisch): die abwesende Klasse steht an ihrem Platz in der
                    // Reihe, mit Komma getrennt („ET13,INF13,ING13“) – nicht angehängt
                    teile.sort { $0.text.uppercased() < $1.text.uppercased() }
                    // Im Klassenplan steht nur, wer mit dabei ist – die eigene Klasse nur, wenn sie fehlt
                    if typ == "klasse" && !ich.isEmpty && teile.count > 1 {
                        teile = teile.filter { $0.text.uppercased() != ich || $0.stil != .text }
                    }
                    if !teile.isEmpty {
                        for j in 0..<(teile.count - 1) { teile[j].trenner = "," }
                        zeile.teile = teile
                        hatListe = namen.count > 1 || teile.contains { $0.stil == .weg || $0.stil == .offen }
                    }
                } else {
                    zeile.teile = wertTeile(jetzt: namen.joined(separator: ", "), vorher: alte(k.klassen).joined(separator: ", "),
                                            geaendert: geaendertWert)
                }
            case "fach":
                // Fachänderung: nie als grünes Label und nie durchgestrichen – eine Fachänderung steht ohnehin als eigener
                // (neuer) Block da; das bisherige Fach nennen nur die Details
                let vorher = k.fachAlt ?? ""
                let fach = titel.isEmpty ? vorher : titel
                if !fach.isEmpty { zeile.teile = [Kachelteil(text: fach)] }
                geaendertWert = false
            default: // raum
                let jetzt = werte(k.raeume)
                let vorher = alte(k.raeume)
                if jetzt.count > 1 {
                    // Mehrere Räume: jeder für sich; hervorgehoben nur, was ersetzt bzw. hinzugekommen ist. Ist kein Raum
                    // gekennzeichnet (Raumänderung nur an der Art erkennbar), stehen alle Räume im Label.
                    let neue = k.raeume.filter { !$0.k.isEmpty && $0.geaendert }.map { $0.k.uppercased() }
                    let markiert = k.raeume.contains(where: \.geaendert)
                    var raumTeile = jetzt.map { r in
                        Kachelteil(text: r, stil: geaendertWert && (markiert ? neue.contains(r.uppercased()) : true) ? .plakette : .text)
                    }
                    // wie in der Vorlage: der Raum mit Label steht vorne („[A103], C103“), durch Komma und Leerzeichen getrennt
                    raumTeile = raumTeile.filter { $0.stil == .plakette } + raumTeile.filter { $0.stil != .plakette }
                    for j in raumTeile.indices { raumTeile[j].trenner = j < raumTeile.count - 1 ? "," : "" }
                    zeile.teile = raumTeile
                    hatListe = true
                } else {
                    // Raumänderung immer mit Plakette (neuer Raum grün) – auch wenn sich sonst nichts geändert hat. Wurde nur
                    // ein anderer Raum entfernt, bleibt der verbleibende Raum ohne Label.
                    let markiert = k.raeume.contains(where: \.geaendert)
                    let raumNeu = geaendertWert
                        && (jetzt.isEmpty || !markiert || k.raeume.contains { !$0.k.isEmpty && $0.geaendert })
                    zeile.teile = wertTeile(jetzt: jetzt.joined(separator: ", "), vorher: vorher.joined(separator: ", "),
                                            geaendert: raumNeu)
                    // Offene Raumvertretung bzw. entfernter Raum (kein neuer Raum, bisheriger Raum {k:"", alt, neu}):
                    // durchgestrichen in der grünen Plakette – wie im Web
                    if jetzt.isEmpty && art != .entfall && (k.status == "offen" || k.raeume.contains { $0.k.isEmpty && $0.neu }) {
                        for j in zeile.teile.indices where zeile.teile[j].stil == .weg { zeile.teile[j].stil = .offen }
                    }
                }
                // Entfernte Räume ({k:"", alt}) neben einem verbleibenden Raum: durchgestrichen in der grünen Plakette dahinter
                if !jetzt.isEmpty && art != .entfall {
                    let entfernt = einmal(k.raeume.filter { $0.k.isEmpty }.compactMap { $0.alt }
                        .filter { a in !a.isEmpty && a != "???" && !jetzt.contains { gleich($0, a) } })
                    if !entfernt.isEmpty {
                        if let letzter = zeile.teile.indices.last { zeile.teile[letzter].trenner = " " }
                        zeile.teile += liste(entfernt, stil: .offen, trenner: " ")
                        hatListe = true
                    }
                }
            }
            // Online-Stunde: statt des Raums steht „Online“ ausgeschrieben als Label (nie gekürzt), dazu das Online-Zeichen unten
            if schluessel == "raum" && k.online && art != .entfall && k.status != "abwesend" {
                zeile.teile = [Kachelteil(text: "Online", stil: .plakette)]
            }
            if zeile.teile.isEmpty || zeile.text.trimmingCharacters(in: .whitespaces).isEmpty { continue }

            // Vertretungskachel im eigenen Lehrerplan: das eigene Kürzel steht als grünes Label (ich halte diese Stunde) –
            // ausdrücklicher Wunsch, wie vor Sprint 27; nicht bei einer reinen Raumänderung und nicht, wenn nur Klassen fehlen
            // (Klassenabwesenheit: die Lehrkraft hält ihre Stunde wie immer, nur die abwesende Klasse steht im Label)
            if schluessel == letzte && !hatListe && art == .aenderung && typ == "lehrer" && !klassenAbwesend && k.verlegung == nil
                && !(!geaendert.isEmpty && geaendert.allSatisfy { $0 == "raum" || $0 == "klasse" })
                && zeile.text.uppercased() == ich && !ich.isEmpty {
                if zeile.teile.count == 1 && zeile.teile[0].stil == .text { zeile.teile[0].stil = .plakette }
                geaendertWert = true
            }
            // Die letzte Zeile entfällt, wenn sie nur das betrachtete Element wiederholt
            let wiederholt = !ich.isEmpty && zeile.text.uppercased() == ich && zeile.nurText && !hatListe
            if schluessel == letzte && wiederholt && !geaendertWert { continue }
            if typ == "raum" && schluessel == "raum" && wiederholt && !geaendertWert { continue }
            ergebnis.append(zeile)
        }
        // Hinzugekommene Werte (plus): grünes Label wie jede Änderung – ohne „+“ davor (die Apps zeigen nie ein „+“)
        if art != .entfall {
            let plusWerte: [String: [String]] = [
                "lehrer": k.lehrer.filter(\.plus).map(\.k),
                "klasse": (k.klassen + k.mitklassen).filter(\.plus).map(\.k),
                "raum": k.raeume.filter(\.plus).map(\.k)
            ]
            for i in ergebnis.indices {
                guard let plus = plusWerte[ergebnis[i].schluessel], !plus.isEmpty else { continue }
                for j in ergebnis[i].teile.indices {
                    let t = ergebnis[i].teile[j]
                    guard t.stil == .text || t.stil == .plakette, plus.contains(where: { gleich($0, t.text) }) else { continue }
                    ergebnis[i].teile[j].stil = .plakette
                }
            }
        }
        // Die erste verbleibende Zeile ist fett
        for i in ergebnis.indices { ergebnis[i].fett = i == 0 }
        return ergebnis
    }

    /// Anzuzeigender Wert: fehlt der neue Wert, obwohl sich etwas geändert hat, steht der alte durchgestrichen da.
    /// Werte einer Zeile als einzelne Teile (je Wert ein Teil, damit mehrere geänderte Werte je ein eigenes Label bekommen;
    /// zwischen zwei Labels steht auf der Karte nur ein kleiner Abstand, zwischen zwei schlichten Werten das Komma).
    private static func wertTeile(jetzt: String, vorher: String, geaendert: Bool) -> [Kachelteil] {
        if geaendert && jetzt.isEmpty && !vorher.isEmpty { return einzeln(vorher, stil: .weg) }
        let text = jetzt.isEmpty ? vorher : jetzt
        if text.isEmpty { return [] }
        return einzeln(text, stil: geaendert ? .plakette : .text)
    }

    /// „A, B“ → Teile „A“, „B“ (Trenner „,“ ohne Leerzeichen wie im Original; die Karte ersetzt ihn zwischen zwei Labels durch einen kleinen Abstand).
    private static func einzeln(_ text: String, stil: Kachelteil.Stil) -> [Kachelteil] {
        let werte = text.components(separatedBy: ", ").filter { !$0.isEmpty }
        guard werte.count > 1 else { return [Kachelteil(text: text, stil: stil)] }
        return liste(werte, stil: stil, trenner: ",")
    }

    // MARK: Aufsichten

    /// Pausenaufsicht als Pille in der Pause nach der Stunde (vor der ersten Stunde: über dem Raster).
    static func aufsichtKachel(_ a: Aufsicht, raster: [Rasterzeit], ich: String = "") -> Kachel {
        let erste = raster.first
        var beginn = Rasterzeit.minuten(a.beginn)
        var ende = Rasterzeit.minuten(a.ende)
        let vorErster = a.nachStunde <= 0
        if vorErster, let erste {
            // Frühaufsicht: Zeitraum laut Zeitraster aus UntPlan (Pausendauer vor der 1. Stunde, vom Server als Beginn und Ende
            // geliefert); ohne gepflegte Dauer keine erfundene Länge – dann ein Punkt am Beginn der 1. Stunde (Pille in fester Größe)
            if let b = beginn, let e = ende, b < e {
                beginn = b
                ende = e
            } else {
                beginn = erste.beginn
                ende = erste.beginn
            }
        }
        if beginn == nil, let i = raster.firstIndex(where: { $0.nr == a.nachStunde }) {
            beginn = raster[i].ende
            // nach der letzten Stunde ohne Uhrzeit vom Server: keine erfundene Pausenlänge
            ende = i + 1 < raster.count ? raster[i + 1].beginn : raster[i].ende
        }
        let b = beginn ?? (erste?.beginn ?? 480)
        var e = ende ?? b
        // Ohne Pausenlänge (Stunden direkt hintereinander) bleibt die Aufsicht ein Punkt – das Raster dehnt dort eine Lücke
        if e < b { e = b }
        let stunde = max(1, a.nachStunde)
        var k = Kachel(aufsicht: a, art: .aufsicht, datum: a.datum, von: stunde, bis: stunde, beginn: b, ende: e)
        k.inPause = true
        k.vorErsterStunde = vorErster
        k.titel = !a.gangName.isEmpty ? a.gangName : (!a.gang.isEmpty ? a.gang : "Aufsicht")
        k.zeilen = [Kachelzeile(schluessel: "fach", teile: [Kachelteil(text: k.titel)], fett: true)]
        k.aufsichtsstand = Kachelbau.aufsichtsstand(a.status)
        // Auf der Karte steht immer nur der Ort (Vertretung: ganz rechts das grüne „…“, Entfall: Entfall-Stil) – keine Kürzel,
        // keine Plaketten, nichts Durchgestrichenes; wer vertritt bzw. warum sie entfällt, zeigen die Details beim Antippen
        k.balkenHex = ""
        return k
    }

    /// Zustand einer Aufsicht laut Server-Status (regulaer, vertreten, vertretung, entfall).
    static func aufsichtsstand(_ status: String) -> Aufsichtsstand {
        switch status {
        // offen: noch ungeplant (abwesend bzw. bei einer Veranstaltung, keine Vertretung eingetragen) – wie eine offene
        // Lehrervertretung im eigenen Plan (durchsichtig, Eckklammern, „…“)
        case "vertreten", "offen": return .abgegeben
        case "vertretung": return .vertretung
        case "entfall", "entfaellt", "entfällt": return .entfall
        default: return .regulaer
        }
    }

    /// Bereitschaftsblöcke um die Stunden kürzen, in denen die Lehrkraft Unterricht bzw. eine Vertretung hält.
    private static func bereitschaftenKuerzen(_ kacheln: [Kachel], belegt: Set<Int>, raster: [Rasterzeit]) -> [Kachel] {
        var ergebnis: [Kachel] = []
        for k in kacheln {
            guard k.art == .bereitschaft, (k.von...k.bis).contains(where: { belegt.contains($0) }) else {
                ergebnis.append(k)
                continue
            }
            var teilVon: Int? = nil
            func abschliessen(_ bis: Int) {
                guard let v = teilVon else { return }
                var teil = k
                teil.id = UUID()
                teil.von = v
                teil.bis = bis
                teil.beginn = raster.first(where: { $0.nr == v })?.beginn ?? k.beginn
                teil.ende = raster.first(where: { $0.nr == bis })?.ende ?? k.ende
                if let karte = k.karte {
                    teil.karte = karte.teil(von: v, bis: bis, beginn: Rasterzeit.uhrzeit(teil.beginn), ende: Rasterzeit.uhrzeit(teil.ende))
                }
                ergebnis.append(teil)
                teilVon = nil
            }
            for s in k.von...k.bis {
                if belegt.contains(s) {
                    abschliessen(s - 1)
                } else if teilVon == nil {
                    teilVon = s
                }
            }
            abschliessen(k.bis)
        }
        return ergebnis
    }

    /// Blöcke, die über die Pause einer Aufsicht hinweg laufen, dort teilen (Veranstaltungen bleiben durchgehend).
    private static func anPausenTeilen(_ kacheln: [Kachel], pausen: Set<Int>, raster: [Rasterzeit]) -> [Kachel] {
        guard !pausen.isEmpty else { return kacheln }
        var ergebnis: [Kachel] = []
        for k in kacheln {
            let schnitte = pausen.filter { $0 >= k.von && $0 < k.bis }.sorted()
            // Klausuren bleiben wie Veranstaltungen eine durchgehende Kachel (die Aufsicht steht in einer eigenen Spur daneben)
            guard !k.inPause, !k.feld, k.dauer >= 2, !schnitte.isEmpty, k.art != .termin, k.art != .klausur, k.art != .veranstaltung else {
                ergebnis.append(k)
                continue
            }
            var anfang = k.von
            for p in schnitte + [k.bis] {
                var teil = k
                teil.id = UUID()
                teil.stamm = k.stamm ?? k.id
                teil.von = anfang
                teil.bis = p
                let b = raster.first(where: { $0.nr == anfang })?.beginn ?? k.beginn
                let e = raster.first(where: { $0.nr == p })?.ende ?? k.ende
                teil.beginn = b
                teil.ende = e
                if let karte = k.karte {
                    teil.karte = karte.teil(von: anfang, bis: p, beginn: Rasterzeit.uhrzeit(b), ende: Rasterzeit.uhrzeit(e))
                }
                ergebnis.append(teil)
                anfang = p + 1
            }
        }
        return ergebnis
    }

    // MARK: Zeiten

    /// Beginn und Ende einer Karte in Minuten (aus dem Raster, sonst die eigene Uhrzeit).
    static func zeitraum(_ karte: Karte, raster: [Rasterzeit]) -> (beginn: Int, ende: Int) {
        let vonZeit = raster.first(where: { $0.nr == karte.von })
        let bisZeit = raster.first(where: { $0.nr == max(karte.bis, karte.von) })
        let beginn = vonZeit?.beginn ?? Rasterzeit.minuten(karte.beginn) ?? (raster.first?.beginn ?? 480)
        var ende = bisZeit?.ende ?? Rasterzeit.minuten(karte.ende) ?? (beginn + 45)
        if ende <= beginn { ende = beginn + 45 }
        return (beginn, ende)
    }

    private static func istVergangen(_ k: Kachel, jetzt: Date) -> Bool {
        switch k.art {
        case .normal, .aenderung, .entfall, .bereitschaft, .bereitschaftAbwesend, .aufsicht, .veranstaltung, .abgegeben:
            break
        default:
            return false
        }
        guard let tag = Datumsformat.datum(k.datum) else { return false }
        let ende = Datumsformat.kalender.date(byAdding: .minute, value: k.ende, to: Datumsformat.kalender.startOfDay(for: tag)) ?? tag
        return ende < jetzt
    }

    // MARK: - Anordnung

    /// Lage einer Kachel in ihrer Gruppe gleichzeitiger Kacheln: Spur (Spalte) und Zahl der Spuren der Gruppe.
    /// Jede Kachel ist genau eine Spur breit (wie im Web: `left = spur × 100 % / anzahl`, `width = 100 % / anzahl`).
    struct Spurlage: Equatable {
        var spur: Int = 0
        var spuren: Int = 1
    }

    /// Mindestbreite eines Blocks, damit er lesbar bleibt (Woche und Tag). Nebeneinander stehen gleichzeitige Blöcke nur,
    /// solange jeder mindestens so breit ist; sonst steht vorne der erste Block (Web-Reihenfolge, grüne Blöcke zuerst) mit der Zählerkarte daneben
    /// (iPhone-Woche in der Regel 1 Block + Zählerkarte wie im Original, iPad und Tagesansicht nebeneinander).
    static let spurMindestBreiteWoche: CGFloat = 40
    static let spurMindestBreiteTag: CGFloat = 40
    /// Breite der Zählerkarte am rechten Rand und der dafür freigehaltene Platz (Karte + Luft) – wie im Original.
    /// Die Zählerkarte ist eine eigene Spur: die sichtbaren Karten liegen nur in `Spaltenbreite − zaehlerPlatz`, nie
    /// darunter. Luft zwischen Karte und Streifen wie zwischen zwei Spuren im Original (Vorlage 28af4b02, 3 px/pt: 7 px = 2,33 pt).
    static let zaehlerBreite: CGFloat = 12
    static let zaehlerPlatz: CGFloat = zaehlerBreite + 2.33

    /// Spurverteilung genau wie `spuren()` in plangitter.js (Web) – reine Funktion, leicht prüfbar:
    /// 1. Einträge nach Beginn sortieren, bei gleichem Beginn die längeren zuerst, sonst Reihenfolge der Daten (stabil).
    /// 2. Zusammenhängende Gruppen bilden: ein Eintrag beginnt eine neue Gruppe, wenn er erst nach dem Ende aller bisherigen
    ///    Einträge der Gruppe beginnt (aneinanderstoßende Blöcke, Ende = Beginn, überlappen nicht).
    /// 3. In der Gruppe kommen zuerst die grünen Einträge (`gruen`: Änderung, Vertretung, Raumänderung, Zusatz) an die Reihe,
    ///    danach die übrigen – jeweils in der Reihenfolge aus 1. Jeder Eintrag kommt in die erste Spur, in der er keinen
    ///    Block überlappt (übrige Einträge erst rechts neben gleichzeitigen grünen, `abSpur`), sonst in eine neue Spur.
    ///    Grüne Blöcke stehen damit immer ganz links. Ohne grüne Einträge ist das genau die bisherige Verteilung.
    /// 4. Alle Einträge einer Gruppe teilen sich die Spalte durch die Zahl der Spuren der Gruppe.
    /// Nichts wird zusammengefasst, gestapelt oder über freie Spuren gedehnt. Zeiten in Minuten (Beginn < Ende).
    /// `teile`: an einer Pause geteilte Karten (je Eintrag die Zeiten ihrer Teile). Für die Gruppe zählt der ganze Zeitraum,
    /// ob zwei Einträge dieselbe Spur teilen dürfen, entscheiden die Teile – so liegt eine Pausenaufsicht in der Lücke
    /// einer geteilten Stunde nicht neben ihr, sondern in derselben Spur.
    static func spurenRechnen(_ zeiten: [(beginn: Int, ende: Int)], gruen: [Bool] = [],
                              teile: [[(beginn: Int, ende: Int)]] = []) -> [Spurlage] {
        var ergebnis = Array(repeating: Spurlage(), count: zeiten.count)
        let ueber: (Int, Int) -> Bool = { a, b in teileUeberlappen(a, b, zeiten: zeiten, teile: teile) }
        let sortiert = zeitSortiert(zeiten)
        var gruppen: [[Int]] = []
        var gruppenEnde = Int.min
        for i in sortiert {
            let z = zeiten[i]
            if gruppen.isEmpty || z.beginn >= gruppenEnde {
                gruppen.append([])
                gruppenEnde = z.ende
            }
            gruppen[gruppen.count - 1].append(i)
            gruppenEnde = max(gruppenEnde, z.ende)
        }
        for gruppe in gruppen {
            var spuren: [[Int]] = []
            for i in vorrangSortiert(gruppe, gruen: gruen) {
                let ab = abSpur(i, spuren: spuren, gruen: gruen, ueber: ueber)
                if let frei = spuren.indices.first(where: { n in n >= ab && spuren[n].allSatisfy { j in !ueber(j, i) } }) {
                    spuren[frei].append(i)
                    ergebnis[i].spur = frei
                } else {
                    ergebnis[i].spur = spuren.count
                    spuren.append([i])
                }
            }
            for j in gruppe { ergebnis[j].spuren = max(1, spuren.count) }
        }
        return ergebnis
    }

    /// Reihenfolge nach Beginn, bei gleichem Beginn die längeren zuerst, sonst Reihenfolge der Daten.
    private static func zeitSortiert(_ zeiten: [(beginn: Int, ende: Int)]) -> [Int] {
        zeiten.indices.sorted { a, b in
            if zeiten[a].beginn != zeiten[b].beginn { return zeiten[a].beginn < zeiten[b].beginn }
            if zeiten[a].ende != zeiten[b].ende { return zeiten[a].ende > zeiten[b].ende }
            return a < b
        }
    }

    /// Grüne Einträge zuerst, sonst die gegebene Reihenfolge (stabil).
    private static func vorrangSortiert(_ liste: [Int], gruen: [Bool]) -> [Int] {
        let istGruen: (Int) -> Bool = { $0 < gruen.count && gruen[$0] }
        return liste.filter(istGruen) + liste.filter { !istGruen($0) }
    }

    /// Erste Spur, die ein Eintrag belegen darf: grüne ab der ersten, alle übrigen erst rechts neben jedem grünen Block,
    /// mit dem sie sich überschneiden – so steht nie ein anderer Block links neben einem gleichzeitigen grünen.
    private static func abSpur(_ i: Int, spuren: [[Int]], gruen: [Bool], ueber: (Int, Int) -> Bool) -> Int {
        if i < gruen.count && gruen[i] { return 0 }
        var ab = 0
        for (s, spur) in spuren.enumerated()
        where spur.contains(where: { $0 < gruen.count && gruen[$0] && ueber($0, i) }) {
            ab = s + 1
        }
        return ab
    }

    /// Überlappen sich zwei Einträge? Mit Teilen (geteilte Karte) zählt jeder Teil für sich, sonst der ganze Zeitraum.
    private static func teileUeberlappen(_ a: Int, _ b: Int, zeiten: [(beginn: Int, ende: Int)],
                                         teile: [[(beginn: Int, ende: Int)]]) -> Bool {
        let ta = a < teile.count && !teile[a].isEmpty ? teile[a] : [zeiten[a]]
        let tb = b < teile.count && !teile[b].isEmpty ? teile[b] : [zeiten[b]]
        return ta.contains { x in tb.contains { y in ueberlappen(x, y) } }
    }

    private static func ueberlappen(_ a: (beginn: Int, ende: Int), _ b: (beginn: Int, ende: Int)) -> Bool {
        a.beginn < b.ende && b.beginn < a.ende
    }

    /// Spuren für die Kacheln einer Tagesspalte (Reihenfolge = Reihenfolge der Karten vom Server, wie im Web).
    /// An einer Pause geteilte Teile einer Karte (`stamm`) zählen wie im Web als eine Karte über den ganzen Zeitraum:
    /// alle Teile stehen in derselben Spur und gleich breit.
    /// Pausenaufsichten nehmen genauso teil wie Stunden (nach Uhrzeit); sie überlappen die Teile einer geteilten Stunde nicht.
    static func spurenVerteilen(_ liste: [Kachel]) -> [UUID: Spurlage] {
        var zeiten: [(beginn: Int, ende: Int)] = []
        var teile: [[(beginn: Int, ende: Int)]] = []
        var gruen: [Bool] = []
        var platz: [UUID: Int] = [:]
        for k in liste {
            let s = k.stamm ?? k.id
            let z = (beginn: k.beginn, ende: max(k.ende, k.beginn + 1))
            if let i = platz[s] {
                zeiten[i].beginn = min(zeiten[i].beginn, z.beginn)
                zeiten[i].ende = max(zeiten[i].ende, z.ende)
                teile[i].append(z)
                gruen[i] = gruen[i] || k.gruen
            } else {
                platz[s] = zeiten.count
                zeiten.append(z)
                teile.append([z])
                gruen.append(k.gruen)
            }
        }
        let lagen = spurenRechnen(zeiten, gruen: gruen, teile: teile)
        var ergebnis: [UUID: Spurlage] = [:]
        for k in liste {
            if let i = platz[k.stamm ?? k.id] { ergebnis[k.id] = lagen[i] }
        }
        return ergebnis
    }

    /// Überlauf (reine Funktion, leicht prüfbar): dieselbe Reihenfolge wie `spurenRechnen` (grüne Einträge zuerst, sonst
    /// nach Beginn), aber mit höchstens `maxSpuren` sichtbaren Spuren. Ein Eintrag, für den keine sichtbare Spur frei ist,
    /// liegt hinter dem sichtbaren Eintrag der niedrigsten Spur, der zu seiner Zeit läuft (`vorne` = dessen Index) – es gibt
    /// ihn immer, weil dann jede sichtbare Spur zu seiner Zeit belegt ist. Bleibt nur eine Spur (iPhone-Woche), ist der
    /// sichtbare Block damit immer der grüne. Ergebnis je Eintrag: sichtbare Spur oder Index des vorderen.
    static func spurenBegrenzen(_ zeiten: [(beginn: Int, ende: Int)], maxSpuren: Int, gruen: [Bool] = []) -> [(spur: Int?, vorne: Int?)] {
        var ergebnis: [(spur: Int?, vorne: Int?)] = Array(repeating: (spur: nil, vorne: nil), count: zeiten.count)
        let anzahl = max(1, maxSpuren)
        // je sichtbarer Spur: Indizes der Einträge darin
        var spuren: [[Int]] = Array(repeating: [], count: anzahl)
        let ueber: (Int, Int) -> Bool = { a, b in ueberlappen(zeiten[a], zeiten[b]) }
        for i in vorrangSortiert(zeitSortiert(zeiten), gruen: gruen) {
            let ab = abSpur(i, spuren: spuren, gruen: gruen, ueber: ueber)
            if let frei = spuren.indices.first(where: { n in n >= ab && spuren[n].allSatisfy { j in !ueberlappen(zeiten[j], zeiten[i]) } }) {
                spuren[frei].append(i)
                ergebnis[i].spur = frei
            } else {
                ergebnis[i].vorne = spuren.lazy.compactMap { spur in spur.first { j in ueberlappen(zeiten[j], zeiten[i]) } }.first ?? i
            }
        }
        return ergebnis
    }

    /// Zahl der Spuren, die bei der Mindestbreite in eine Breite passen (mindestens eine).
    static func spurenPassend(_ breite: CGFloat, mindestBreite: CGFloat, luecke: CGFloat) -> Int {
        max(1, Int((breite + luecke) / (mindestBreite + luecke)))
    }

    /// Kacheln einer Tagesspalte anordnen – wie das Web (plangitter.js):
    /// - Alle Stunden (auch Kopplungsteile, Vertretung neben Entfall, Veranstaltungen) stehen nebeneinander in gleich breiten
    ///   Spuren in der Reihenfolge der Daten, grüne Blöcke ganz links (`spurenVerteilen`). Nichts wird zusammengefasst oder untereinander geteilt.
    /// - Braucht eine Gruppe mehr Spuren, als bei der Mindestbreite (40 pt) in die Spalte passen, bleibt rechts die
    ///   Zählerkarte wie im Original; links stehen so viele Spuren, wie dann noch passen (iPhone-Woche: der erste Block, grüne Blöcke zuerst),
    ///   die übrigen Stunden liegen hinter der Zählerkarte (Tipp: Details mit allen parallelen Stunden als Reiter).
    /// - Pausenaufsichten gehören genauso dazu (nach Uhrzeit): Liegen sie neben einer durchgehenden Veranstaltung bzw. Klausur
    ///   oder neben einer weiteren Aufsicht derselben Pause, bekommen sie dieselbe Spurbreite wie jede Stunde – und
    ///   verschwinden bei Platzmangel genauso hinter der Zählerkarte. Keine Sonderbreite für Aufsichten.
    /// - Nur Pillen über der ersten Stunde (Aufsicht vor der 1. Stunde, ganztägiger Termin) stehen für sich.
    static func anordnen(_ alle: [Kachel], spaltenBreite: CGFloat, tagesansicht: Bool) -> Tagesbelegung {
        var belegung = Tagesbelegung()
        let inSpuren: (Kachel) -> Bool = { !$0.inPause || ($0.art == .aufsicht && !$0.vorErsterStunde) }
        let pausen = alle.filter { !inSpuren($0) }
        let stunden = alle.filter(inSpuren)
        let luecke: CGFloat = tagesansicht ? 4 : 2
        let mindestBreite = tagesansicht ? spurMindestBreiteTag : spurMindestBreiteWoche
        let grenze = spurenPassend(spaltenBreite, mindestBreite: mindestBreite, luecke: luecke)
        // bei Überlauf: Platz für die Zählerkarte rechts freihalten, links so viele Spuren wie dann noch passen
        let restBreite = max(0, spaltenBreite - zaehlerPlatz)
        let grenzeMitZaehler = spurenPassend(restBreite, mindestBreite: mindestBreite, luecke: luecke)
        let restAnteil: CGFloat = spaltenBreite > 0 ? restBreite / spaltenBreite : 1

        let lagen = spurenVerteilen(stunden)
        // Gruppen mit zu vielen Spuren gemeinsam begrenzen (verschiedene Gruppen überlappen sich nie)
        let ueberlauf = stunden.filter { (lagen[$0.id]?.spuren ?? 1) > grenze }
        let begrenzt = spurenBegrenzen(ueberlauf.map { (beginn: $0.beginn, ende: max($0.ende, $0.beginn + 1)) },
                                       maxSpuren: grenzeMitZaehler, gruen: ueberlauf.map(\.gruen))
        var verdraengt: [(karte: Kachel, vorne: Kachel)] = []
        for (i, k) in ueberlauf.enumerated() {
            if let spur = begrenzt[i].spur {
                belegung.lagen.append(spurLage(Kachellage(kachel: k), n: grenzeMitZaehler, i: spur, von: 0, bis: restAnteil, luecke: luecke))
            } else {
                let v = begrenzt[i].vorne ?? i
                verdraengt.append((k, ueberlauf[v]))
            }
        }
        for k in stunden where (lagen[k.id]?.spuren ?? 1) <= grenze {
            let s = lagen[k.id] ?? Spurlage()
            belegung.lagen.append(spurLage(Kachellage(kachel: k), n: s.spuren, i: s.spur, von: 0, bis: 1, luecke: luecke))
        }

        // Je vorderer Kachel ein Streifen; überlappende Streifen verschmelzen
        var roh: [Zaehlstreifen] = []
        for (karte, vorne) in verdraengt {
            if let j = roh.firstIndex(where: { $0.vorne.id == vorne.id }) {
                roh[j].kacheln.append(karte)
                roh[j].von = min(roh[j].von, karte.von)
                roh[j].bis = max(roh[j].bis, karte.bis)
                roh[j].beginn = min(roh[j].beginn, karte.beginn)
                roh[j].ende = max(roh[j].ende, karte.ende)
            } else {
                roh.append(Zaehlstreifen(von: karte.von, bis: karte.bis, beginn: karte.beginn, ende: karte.ende,
                                         kacheln: [karte], vorne: vorne))
            }
        }
        // Nach Uhrzeit: der Streifen einer Aufsicht (in der Pause) verschmilzt nicht mit dem einer Stunde davor oder danach
        roh.sort { $0.beginn < $1.beginn }
        for st in roh {
            if let letzter = belegung.streifen.indices.last, st.beginn < max(belegung.streifen[letzter].ende, belegung.streifen[letzter].beginn + 1) {
                belegung.streifen[letzter].bis = max(belegung.streifen[letzter].bis, st.bis)
                belegung.streifen[letzter].von = min(belegung.streifen[letzter].von, st.von)
                belegung.streifen[letzter].ende = max(belegung.streifen[letzter].ende, st.ende)
                for k in st.kacheln where !belegung.streifen[letzter].kacheln.contains(where: { $0.id == k.id }) {
                    belegung.streifen[letzter].kacheln.append(k)
                }
            } else {
                belegung.streifen.append(st)
            }
        }

        // Pillen über der ersten Stunde: eigene Reihe (siehe Stundenplanansicht)
        for p in pausen {
            belegung.lagen.append(Kachellage(kachel: p))
        }
        return belegung
    }

    /// Lage einer Spur: Bereich von…bis (Anteile der Spalte), n Spuren, Luft dazwischen wird von der Breite abgezogen.
    private static func spurLage(_ lage: Kachellage, n: Int, i: Int, von: CGFloat, bis: CGFloat, luecke: CGFloat) -> Kachellage {
        var l = lage
        let anzahl = max(1, n)
        l.spur = min(max(0, i), anzahl - 1)
        l.spuren = anzahl
        l.links = von
        l.breite = bis - von
        l.luecke = anzahl > 1 ? luecke : 0
        return l
    }

    /// Stunden, die zusammen mit dieser Kachel in derselben Zeit liegen (für die Reiter in den Details), nach Rang.
    static func parallele(_ k: Kachel, in alle: [Kachel]) -> [Karte] {
        let gruppe = alle.filter { !$0.inPause && $0.karte != nil && $0.ueberlappt(k) && $0.art != .ganztagTermin }
            .sorted { a, b in
                if a.rang != b.rang { return a.rang < b.rang }
                return a.von < b.von
            }
        let karten = gruppe.compactMap(\.karte)
        return karten.isEmpty ? k.karte.map { [$0] } ?? [] : karten
    }

    // MARK: Eigene Abwesenheit als Balken hinter den Stunden („Mein Plan“)

    /// Abwesenheitsbalken eines Tages im eigenen Plan – reine Funktion, leicht prüfbar. Quellen:
    /// - Hinweise des Tageskopfs („abwesend 1.–8. Std. – Grund“, „abwesend ab 3. Std.“, „Klasse abwesend 2. Std.“): Lehrkraft
    ///   bzw. Klasse; die Stunden werden über das Zeitraster in Uhrzeiten übersetzt.
    /// - Eigene Abwesenheiten der Schülerin bzw. des Schülers (bzw. des Kindes) aus „Meine Abwesenheiten“ (`zeitraeume`, nur
    ///   „fehlt“): am ersten bzw. letzten Tag ab bzw. bis zur Uhrzeit, dazwischen der ganze Tag.
    /// Überlappende Balken werden zusammengefasst; alles bleibt im Bereich des Zeitrasters. Freie Tage haben keinen Balken.
    /// Liefert der Server die eigenen Abwesenheiten mit dem Plan (`eigene`, Feld „abwesenheiten“), gelten nur diese.
    static func abwesenheitsbalken(_ tag: Tageskopf, raster: [Rasterzeit], zeitraeume: [Abwesenheitszeitraum] = [],
                                   eigene: [PlanAbwesenheit]? = nil) -> [Abwesenheitsbalken] {
        guard !tag.frei, let erste = raster.first, let letzte = raster.last else { return [] }
        let start = erste.beginn
        let schluss = letzte.ende
        var roh: [(beginn: Int, ende: Int, text: String)] = []
        for a in eigene ?? [] where a.datum == tag.datum {
            roh.append((Rasterzeit.minuten(a.von) ?? start, Rasterzeit.minuten(a.bis) ?? schluss, "Abwesend"))
        }
        for hinweis in eigene == nil ? tag.hinweise : [] {
            guard let stunden = abwesenheitsStunden(hinweis) else { continue }
            let bis = stunden.bis ?? Int.max
            let betroffen = raster.filter { $0.nr >= stunden.von && $0.nr <= bis }
            guard let b = betroffen.first?.beginn, let e = betroffen.last?.ende else { continue }
            roh.append((b, e, stunden.klasse ? "Klasse abwesend" : "Abwesend"))
        }
        for z in zeitraeume where eigene == nil && (z.art.isEmpty || z.art == "fehlt") && !z.vonDatum.isEmpty
            && z.vonDatum <= tag.datum && (z.bisDatum.isEmpty ? z.vonDatum : z.bisDatum) >= tag.datum {
            let b = z.vonDatum == tag.datum ? Rasterzeit.minuten(z.vonZeit) ?? start : start
            let e = (z.bisDatum.isEmpty || z.bisDatum == tag.datum) ? Rasterzeit.minuten(z.bisZeit) ?? schluss : schluss
            roh.append((b, e, "Abwesend"))
        }
        var balken: [Abwesenheitsbalken] = []
        for r in roh.map({ (beginn: max(start, $0.beginn), ende: min(schluss, $0.ende), text: $0.text) })
            .filter({ $0.ende > $0.beginn }).sorted(by: { $0.beginn < $1.beginn }) {
            if let i = balken.indices.last, r.beginn <= balken[i].ende {
                balken[i].ende = max(balken[i].ende, r.ende)
                if r.text == "Abwesend" { balken[i].text = r.text }
            } else {
                balken.append(Abwesenheitsbalken(datum: tag.datum, beginn: r.beginn, ende: r.ende, text: r.text))
            }
        }
        return balken
    }

    /// Stunden aus einem Hinweis „abwesend …“ bzw. „Klasse abwesend …“: (von, bis – nil = bis zum Ende, Klasse?).
    static func abwesenheitsStunden(_ hinweis: String) -> (von: Int, bis: Int?, klasse: Bool)? {
        let klein = hinweis.lowercased().trimmingCharacters(in: .whitespaces)
        let klasse = klein.hasPrefix("klasse abwesend")
        guard klasse || klein.hasPrefix("abwesend") else { return nil }
        // Teil vor dem Grund („ – Grund“)
        let vorGrund = klein.components(separatedBy: ": ").first ?? klein
        let teil = String(vorGrund.split(separator: "–", maxSplits: 1, omittingEmptySubsequences: false).first ?? "")
        let zahlen = teil.split(whereSeparator: { !$0.isNumber }).compactMap { Int($0) }
        guard let von = zahlen.first else { return (1, nil, klasse) }
        if teil.contains(" ab ") { return (von, nil, klasse) }
        // „1.–8. Std.“: der Gedankenstrich trennt hier die Stunden – nicht den Grund
        let mitBis = klein.range(of: #"(\d+)\.\s*[–-]\s*(\d+)\."#, options: .regularExpression).map { String(klein[$0]) }
        if let mitBis {
            let z = mitBis.split(whereSeparator: { !$0.isNumber }).compactMap { Int($0) }
            if z.count == 2 { return (z[0], z[1], klasse) }
        }
        return (von, von, klasse)
    }
}

/// Grauer Balken hinter den Stunden: Zeitraum einer eigenen Abwesenheit an einem Tag (Minuten).
struct Abwesenheitsbalken: Identifiable, Equatable {
    var datum: String
    var beginn: Int
    var ende: Int
    var text: String

    var id: String { "\(datum)|\(beginn)" }
}
