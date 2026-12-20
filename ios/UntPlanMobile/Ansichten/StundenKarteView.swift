import SwiftUI

/// Kachel im Raster (Maße und Farben aus app.css, .card): Balken links in Fachfarbe, darunter die Zeilen.
/// Darstellung wie in UntPlanMobile:
/// - Vertretung grün mit grünem Rahmen, Entfall rosa mit rotem Rahmen und durchgestrichen, Klausur gelb.
/// - Vergangene Stunden: nur der farbige Rahmen entfällt (im Dunkeln die Fläche), reguläre Stunden werden leicht grau;
///   hell ist der Balken links halb deckend.
/// - Abgegebene Stunde und Bereitschaft der abwesenden Lehrkraft: durchsichtig mit feinen Eckklammern, Kürzel durchgestrichen,
///   neue Lehrkraft als grüne Plakette.
/// - Veranstaltung: normale Kachel in einer Spur neben parallelen Stunden (ganz links), grün wie eine Änderung (vergangen dunkel:
///   graue Fläche mit grünem Rahmen); oben fett die Lehrkräfte (abwesende durchgestrichen in grüner Plakette), darunter der Text,
///   die Räume als grüne Plaketten und die weiteren Klassen; Info-Zeichen unten rechts.
/// - Aufsicht: schmale Pille in der Pause mit lila Balken, darauf immer nur der Ort; Vertretung (übernommen: grün,
///   abgegeben: durchsichtig mit Eckklammern) mit dem grünen „…“ ganz rechts – keine Kürzel, keine Plaketten (wer vertritt,
///   zeigen die Details); entfallene Aufsicht wie eine entfallene Stunde (rosa, roter Rahmen, Ort durchgestrichen).
/// - Erste Zeile Semibold (auch in Plaketten), weitere Zeilen Regular; Info-Zeichen (info.svg), 4 pt vom Rand unten rechts.
/// Maße wie im Original (nachgemessen an den Vorlagen, Woche und Tag gleich): Balken 4 pt breit, oben, links und unten je
/// 4 pt vom Kartenrand; Text 4 pt rechts vom Balken (Glyphe ≈ 13,05 pt von der Kante) und 4 pt unter der Oberkante; Schrift
/// 12 pt bei 14,33 pt Zeilenabstand (iPad 12,4/14,3). Nachgemessen (Vorlagen dunkel 567a139b/6d696e75, 1206 px = 402 pt,
/// 3 px/pt, Farben aus Display P3 nach sRGB): Ecken 4 pt kontinuierlich, Rahmen 2 pt, Kartenabstand waagrecht 2,33 pt. Jede Zeile ist einzeilig – was nicht passt, endet mit „…“, auch
/// innerhalb grüner Plaketten; Zeilen auf Höhe der Zeichen unten rechts (Info, Hausaufgabe) lassen dafür Platz.
/// Mehrere Räume: passen alle in die Zeile (breite Karte, Tagesansicht, Querformat), stehen alle mit Komma getrennt da; sonst nur der
/// erste Raum, direkt dahinter ein Komma und das Feld „…“ (alle Räume in den Details und im Text für die Sprachausgabe).
/// In der Tagesansicht (gross) dieselbe Karte ohne zusätzliche Angaben, nur breiter.
struct KachelView: View {
    let kachel: Kachel
    var gross: Bool = false
    var breite: CGFloat = 100
    var hoehe: CGFloat = 60

    @Environment(\.colorScheme) private var schema
    @Environment(\.horizontalSizeClass) private var groessenklasse

    private var dunkel: Bool { schema == .dark }
    /// iPhone: Schrift 12 pt bei 14,33 pt Zeilenabstand wie im Original – nachgemessen (3 px/pt, Kantenglättung
    /// ausgewertet): Versalhöhe 25,36 px = 8,45 pt = 0,704 em bei 12 pt (vorher 12,3 pt, Versalhöhe 8,67 pt zu groß),
    /// Grundlinie 46 px = 15,33 pt unter der Kartenoberkante, Zeilenabstand 43 px; Stammbreite oben 1,50 pt (Semibold),
    /// darunter 1,05 pt (Regular). iPad 12,4/14,3 (Woche wie Tag).
    private var kompakt: Bool { groessenklasse == .compact }
    private var schrift: CGFloat { kompakt ? 12 : 12.4 }
    /// Zeilenabstand wie im Original nachgemessen (iPhone 33 px bei 2,34 px/pt ≈ 14 pt, iPad 14,3 pt) – die Labels darin
    /// 13,7 pt hoch (etwas größer als in Sprint 26, dort 12,7 pt bei 13,5 pt Zeilenabstand).
    private var zeilenHoehe: CGFloat { kompakt ? 14.33 : 14.3 }

    // Balken und Textbeginn (nachgemessen an 567a139b/6d696e75, 3 px/pt: Balken 12 px = 4 pt breit, voll gerundet,
    // #bec8cf auf allen Karten, oben/links/unten je 12 px = 4 pt vom Kartenrand – auch bei 2-pt-Rahmen; Text 4 pt rechts
    // vom Balken)
    static let balkenRand: CGFloat = 4
    static let balkenBreite: CGFloat = 4
    /// Abgeglichen mit Bildschirmfotos der App (175/176) gegen das Original (173, gleicher Maßstab 2,289 px/pt): mit 4 pt
    /// stand die Schrift 0,44 pt (1 px) weiter rechts als im Original – daher 3,56 pt (Glyphe „B“ 13,11 pt von der Kante)
    static let textAbstand: CGFloat = 3.56
    static var textLinks: CGFloat { balkenRand + balkenBreite + textAbstand }
    static let textOben: CGFloat = 4
    /// Untere Zeilen (ab der zweiten) sitzen um diesen Betrag höher (nur optisch, ohne Einfluss auf das Layout).
    static let untereZeilenHub: CGFloat = 0

    var body: some View {
        let a = Kachelaussehen(kachel, dunkel: dunkel)
        Group {
            if kachel.art == .aufsicht || kachel.art == .ganztagTermin {
                pille(a)
            } else if kachel.art == .gesperrt {
                gesperrtFeld
            } else {
                karte(a)
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(barrierefreiText)
        .accessibilityAddTraits(kachel.antippbar ? .isButton : [])
    }

    // MARK: - Karte

    private func karte(_ a: Kachelaussehen) -> some View {
        ZStack(alignment: .topLeading) {
            if let balken = a.balken {
                RoundedRectangle(cornerRadius: 2, style: .continuous)
                    .fill(balken)
                    .opacity(a.balkenDeckkraft)
                    .frame(width: Self.balkenBreite)
                    .padding(.vertical, Self.balkenRand)
                    .padding(.leading, Self.balkenRand)
                    .frame(maxHeight: .infinity, alignment: .topLeading)
            }
            inhalt(a)
        }
        // Nie breiter als die Spur (minWidth 0): ohne Untergrenze nimmt der Rahmen die Breite des Inhalts an – eine Zeile
        // mit fester Breite (z. B. das Label „Online“ neben dem Info-Zeichen) machte die Karte breiter als ihre Spur, sie
        // wurde mittig über die Spur hinaus gezeichnet und lag rechts unter der Zählerkarte (Info-Zeichen und Rand verdeckt).
        // Zu breiter Inhalt wird jetzt am rechten Kartenrand abgeschnitten; Rand und Zeichen liegen darüber.
        .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .topLeading)
        .background(a.hintergrund, in: RoundedRectangle(cornerRadius: a.radius, style: .continuous))
        .clipShape(RoundedRectangle(cornerRadius: a.radius, style: .continuous))
        // Die ganze Fläche ist antippbar – auch bei durchsichtigen Karten (vergangen, abgegeben, Bereitschaft)
        .contentShape(Rectangle())
        .overlay { rahmen(a) }
        // Hell: feine Kante seitlich und unten, künftige Stunden mit weichem Schatten nach unten (Vorlage nachgemessen);
        // dunkel unverändert
        .background {
            if !dunkel && a.schatten != .keiner {
                Kartenschatten(radius: a.radius, voll: a.schatten == .voll)
            }
        }
        // Dunkel ohne Schatten (Vorlagen 4cc11c37/e450e6b4: Rastergrund direkt neben der Karte)
        // Zeichen unten rechts erst nach dem Kartenschatten: flach, ohne eigenen Schatten (auch auf durchsichtigen
        // Karten), innerhalb der Karte 4 pt vom unteren und rechten Rand; auf sehr kleinen Karten verkleinert bzw.
        // ausgeblendet, damit nichts über Rand oder Balken hinausragt
        .overlay(alignment: .bottomTrailing) {
            let faktor = zeichenFaktor
            if faktor > 0 {
                zeichen(a)
                    .scaleEffect(faktor, anchor: .bottomTrailing)
                    .padding(.trailing, Self.zeichenRand)
                    .padding(.bottom, zeichenUnten)
                    .allowsHitTesting(false)
            }
        }
        // Oben rechts nie ein Zeichen (ausdrücklicher Wunsch): die Server-Marker zeigt nur das Web
    }

    /// Verkleinerung der Zeichen unten rechts, falls die Karte zu niedrig bzw. zu schmal ist (0 = ausblenden).
    /// Oben bleibt der Rand von 4 pt frei, links reichen die Zeichen nie bis an den Balken.
    private var zeichenFaktor: CGFloat {
        let b = zeichenBreite
        guard b > 0 else { return 0 }
        let platzHoch = hoehe - 2 * Self.zeichenRand
        let platzBreit = breite - Self.zeichenRand - (Self.balkenRand + Self.balkenBreite + 2)
        let f = min(1, platzHoch / max(zeichenHoehe, 1), platzBreit / b)
        return f < 0.6 ? 0 : f
    }

    @ViewBuilder
    private func rahmen(_ a: Kachelaussehen) -> some View {
        if a.ecken {
            // Vorlage 178 (2,289 px/pt): Schenkel ≈ 7,5 pt, Linie ≈ 0,7 pt, Rundung ≈ 1,5 pt, an der Kartenkante
            Eckklammern(laenge: 7.5, radius: 3.5)
                .stroke(Farben.eckklammer, style: StrokeStyle(lineWidth: 0.7, lineCap: .round, lineJoin: .round))
                .padding(0.35)
        } else if let rand = a.rand {
            if a.gestrichelt {
                RoundedRectangle(cornerRadius: a.radius, style: .continuous)
                    .strokeBorder(rand, style: StrokeStyle(lineWidth: a.randBreite, dash: [5, 3]))
            } else {
                RoundedRectangle(cornerRadius: a.radius, style: .continuous)
                    .strokeBorder(rand, lineWidth: a.randBreite)
            }
        }
    }

    /// Wie viele Zeilen passen in die Kachel?
    private var platzZeilen: Int {
        max(1, Int((hoehe - Self.textOben - 4) / zeilenHoehe))
    }

    private var gekuerzt: Bool {
        kachel.art != .bereitschaft && kachel.art != .veranstaltung && kachel.zeilen.count > platzZeilen
    }

    /// Sichtbare Zeilen: passen nicht alle, bleibt die erste Zeile stehen und Zeilen mit wichtigen Änderungen gehen vor
    /// (Raumänderung mit Plakette, Kopplung mit abwesender bzw. vertretener Lehrkraft, fehlende Koppelklasse); die
    /// Reihenfolge bleibt erhalten.
    private var sichtbareZeilen: [Kachelzeile] {
        let alle = kachel.zeilen
        guard kachel.art != .veranstaltung, alle.count > platzZeilen else { return alle }
        var gewaehlt: Set<Int> = [0]
        for i in alle.indices.dropFirst() where gewaehlt.count < platzZeilen && Self.wichtig(alle[i]) {
            gewaehlt.insert(i)
        }
        for i in alle.indices where gewaehlt.count < platzZeilen {
            gewaehlt.insert(i)
        }
        return alle.indices.filter { gewaehlt.contains($0) }.map { alle[$0] }
    }

    private static func wichtig(_ z: Kachelzeile) -> Bool {
        switch z.schluessel {
        case "raum":
            return z.teile.contains { $0.stil == .plakette }
        case "lehrer", "klasse":
            return z.teile.count > 1 && z.teile.contains { $0.stil != .text }
        default:
            return false
        }
    }

    @ViewBuilder
    private func inhalt(_ a: Kachelaussehen) -> some View {
        if kachel.art == .bereitschaft {
            Text(kachel.titel)
                .font(.system(size: schrift))
                .foregroundStyle(a.text)
                .multilineTextAlignment(.center)
                .lineLimit(2)
                .minimumScaleFactor(0.8)
                .padding(4)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            // Woche wie Tag: dieselben Zeilen, in der Tagesansicht nur breiter (keine zusätzlichen Angaben)
            zeilenBlock(a)
                .padding(.leading, Self.textLinks)
                .padding(.top, Self.textOben)
                .padding(.trailing, 3)
                .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .topLeading)
        }
    }

    private func zeilenBlock(_ a: Kachelaussehen) -> some View {
        let sichtbar = sichtbareZeilen
        // Zeichen unten rechts (4 pt vom Rand): Zeilen auf ihrer Höhe lassen rechts Platz, damit nichts verdeckt wird
        let breiteZeichen = zeichenBreite
        let zeichenOben = hoehe - zeichenUnten - zeichenHoehe
        let zeichenUnterkante = hoehe - zeichenUnten
        return VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(sichtbar.enumerated()), id: \.offset) { eintrag in
                let oben = Self.textOben + CGFloat(eintrag.offset) * zeilenHoehe
                let unten = oben + zeilenHoehe
                let freiUnten: CGFloat = breiteZeichen > 0 && unten > zeichenOben + 1 && oben < zeichenUnterkante - 1 ? breiteZeichen + Self.zeichenRand - 1 : 0
                let frei = freiUnten
                // Erste Zeile (oberer Wert) Semibold, alle weiteren Regular
                KachelzeileView(zeile: eintrag.element, aussehen: a, schrift: schrift, oben: eintrag.offset == 0,
                                titelFarbe: kachel.art == .termin && eintrag.offset == 0 ? Farben.terminTitel : nil,
                                zeilenHoehe: zeilenHoehe)
                    .padding(.trailing, frei)
                    .frame(height: zeilenHoehe, alignment: .leading)
                    // Untere Zeilen (Labels) einen Hauch höher, die erste Zeile bleibt
                    .offset(y: eintrag.offset == 0 ? 0 : -Self.untereZeilenHub)
            }
        }
    }

    /// Kantenlänge der Zeichen unten rechts (Hausaufgabe, Kürzung).
    static let zeichenGroesse: CGFloat = 14
    /// Kantenlänge des Info-Zeichens (nachgemessen an 6d696e75, 3 px/pt: Feld 42 × 42 px = 14 pt, darin die graue
    /// Scheibe mit ausgespartem „i“).
    static let infoGroesse: CGFloat = 14
    /// Kantenlänge des Online-Zeichens (online_lesson.svg, flach, ohne Feld).
    static let onlineGroesse: CGFloat = 15
    /// Abstand der Zeichen zum unteren und rechten Kartenrand (nachgemessen: rechts 12 px, unten 12,25 px = 4 pt).
    static let zeichenRand: CGFloat = 4

    /// Zeichen unten rechts.
    enum Eckzeichen: Hashable {
        case online
        case hausaufgabe
        case info

        var groesse: CGFloat {
            switch self {
            case .online: return KachelView.onlineGroesse
            case .info: return KachelView.infoGroesse
            default: return KachelView.zeichenGroesse
            }
        }
    }

    /// Sichtbare Zeichen unten rechts in der Anzeigereihenfolge Online, Hausaufgabe, Info (ein Verlegungszeichen gibt es in
    /// iOS nicht). Reicht die Breite nicht für alle (links bleibt der Balken frei), fällt zuerst die Hausaufgabe weg, dann das
    /// Online-Zeichen; Info bleibt am längsten stehen.
    private var eckzeichen: [Eckzeichen] {
        guard !gekuerzt else { return [] }
        var vorrang: [Eckzeichen] = []
        if kachel.info && kachel.art != .termin { vorrang.append(.info) }
        if kachel.online { vorrang.append(.online) }
        if kachel.hausaufgabe && kachel.art != .bereitschaft { vorrang.append(.hausaufgabe) }
        let platz = max(1, Int((breite - (Self.balkenRand + Self.balkenBreite + 2) - Self.zeichenRand + 2) / (Self.zeichenGroesse + 2)))
        var gewaehlt = Array(vorrang.prefix(platz))
        // Das Label „Online“ in einer Zeile auf Höhe der Zeichen steht immer ausgeschrieben: reicht die Breite daneben nicht,
        // rücken die Zeichen eine Zeile höher (neben die kürzere Zeile darüber, z. B. das Fach); geht auch das nicht, fallen
        // Zeichen weg (zuerst Hausaufgabe, dann Online-Zeichen, zuletzt Info)
        if let o = onlineZeileUnten, !zeichenHoeher(gewaehlt) {
            while !gewaehlt.isEmpty {
                if breite - Self.textLinks - 3 - (Self.breite(gewaehlt) + Self.zeichenRand - 1) >= o.bedarf { break }
                gewaehlt.removeLast()
            }
        }
        let reihenfolge: [(Eckzeichen) -> Bool] = [
            { if case .online = $0 { return true }; return false },
            { if case .hausaufgabe = $0 { return true }; return false },
            { if case .info = $0 { return true }; return false }
        ]
        return reihenfolge.compactMap { passt in gewaehlt.first(where: passt) }
    }

    /// Breite einer Reihe von Zeichen unten rechts (je 2 pt Abstand).
    private static func breite(_ liste: [Eckzeichen]) -> CGFloat {
        liste.isEmpty ? 0 : liste.map(\.groesse).reduce(0, +) + CGFloat(liste.count - 1) * 2
    }

    /// Rücken die Zeichen eine Zeile höher? Ja, wenn neben „Online“ (Zeile auf Höhe der Zeichen) kein Platz für sie ist, die Zeile
    /// darüber aber samt Zeichen in die Karte passt.
    private func zeichenHoeher(_ liste: [Eckzeichen]) -> Bool {
        guard let o = onlineZeileUnten, o.index > 0, !liste.isEmpty else { return false }
        let frei = breite - Self.textLinks - 3 - (Self.breite(liste) + Self.zeichenRand - 1)
        guard frei < o.bedarf else { return false }
        return frei >= zeilenTextBreite(o.index - 1)
    }

    /// Abstand der Zeichen vom unteren Kartenrand: sonst 4 pt; eine Zeile höher mittig neben der Zeile über „Online“.
    private var zeichenUnten: CGFloat {
        guard !gekuerzt, let o = onlineZeileUnten else { return Self.zeichenRand }
        let liste = eckzeichen
        guard zeichenHoeher(liste) else { return Self.zeichenRand }
        let h = liste.map(\.groesse).max() ?? Self.zeichenGroesse
        return max(Self.zeichenRand, hoehe - (Self.textOben + CGFloat(o.index) * zeilenHoehe) + (zeilenHoehe - h) / 2)
    }

    /// Ungefähre Breite einer sichtbaren Zeile (Texte, Trenner, Innenabstand der Labels).
    private func zeilenTextBreite(_ i: Int) -> CGFloat {
        let zeilen = sichtbareZeilen
        guard zeilen.indices.contains(i) else { return .infinity }
        let schriftart = UIFont.systemFont(ofSize: schrift, weight: i == 0 ? .semibold : .regular)
        func weite(_ t: String) -> CGFloat { ceil((t as NSString).size(withAttributes: [.font: schriftart]).width) }
        return zeilen[i].teile.reduce(0) { summe, t in
            summe + weite(t.text) + weite(t.trenner) + (t.stil == .plakette || t.stil == .offen ? Plakettenwert.innen + Plakettenwert.innenRechts + 1 : 0)
        }
    }

    /// Zeile mit dem Label „Online“ auf Höhe der Zeichen unten rechts und die Breite, die sie mindestens braucht (nil = keine
    /// solche Zeile). Steht „Online“ nicht vorn, kürzen die Teile davor bis auf „…“ und den Trenner.
    private var onlineZeileUnten: (index: Int, bedarf: CGFloat)? {
        let zeichenOben = hoehe - Self.zeichenRand - Self.onlineGroesse
        for (i, z) in sichtbareZeilen.enumerated() {
            let unten = Self.textOben + CGFloat(i + 1) * zeilenHoehe
            guard unten > zeichenOben + 1,
                  let pos = z.teile.firstIndex(where: { $0.stil == .plakette && $0.text == "Online" }) else { continue }
            let schriftart = UIFont.systemFont(ofSize: schrift, weight: i == 0 ? .semibold : .regular)
            func weite(_ t: String) -> CGFloat { ceil((t as NSString).size(withAttributes: [.font: schriftart]).width) }
            var bedarf = weite("Online") + Plakettenwert.innen + Plakettenwert.innenRechts
            bedarf += pos == 0 ? -Plakettenwert.vorsprung : weite("…, ") * CGFloat(pos)
            return (i, bedarf)
        }
        return nil
    }

    /// Höhe der Zeichen unten rechts.
    private var zeichenHoehe: CGFloat {
        if gekuerzt { return Self.zeichenGroesse }
        return eckzeichen.map(\.groesse).max() ?? Self.zeichenGroesse
    }

    /// Breite der Zeichen unten rechts (0 = keine) – wie in `zeichen(_:)`.
    private var zeichenBreite: CGFloat {
        if gekuerzt { return Self.zeichenGroesse }
        let liste = eckzeichen
        guard !liste.isEmpty else { return 0 }
        return liste.map(\.groesse).reduce(0, +) + CGFloat(liste.count - 1) * 2
    }

    // MARK: - Zeichen unten rechts (Online, Hausaufgabe, Info, Kürzung)

    @ViewBuilder
    private func zeichen(_ a: Kachelaussehen) -> some View {
        if gekuerzt {
            Kuerzungszeichen(gruen: kachel.art == .aenderung || kachel.art == .abgegeben)
        } else {
            let liste = eckzeichen
            if !liste.isEmpty {
                HStack(alignment: .center, spacing: 2) {
                    ForEach(liste, id: \.self) { z in
                        switch z {
                        case .online: Onlinezeichen(groesse: z.groesse)
                        case .hausaufgabe: Hausaufgabenzeichen(groesse: z.groesse)
                        case .info: Infozeichen(groesse: z.groesse)
                        }
                    }
                }
            }
        }
    }

    // MARK: - Pille (Aufsicht, ganztägiger Termin)

    /// Pille (Aufsicht, ganztägiger Termin), nachgemessen an den Vorlagen dunkel 6a2e7724/da72165b/eedec6e2 (3 px/pt):
    /// Fläche wie eine Karte (künftig #5e7382, vergangen #323c45), Ecken 3,33 pt (2bb77419: Rundung 10 px); lila Balken 4 pt breit, 4 pt vom linken Rand,
    /// oben und unten 1 pt Luft; Ort 12 pt Semibold wie die erste Kartenzeile, Textbeginn 12,67 pt von der Kante.
    /// Abgegebene Aufsicht: durchsichtig mit Eckklammern, Balken halb deckend, grünes „⋮“-Feld (14 pt) rechts, in der Höhe mittig
    /// (2,33 pt vom rechten Rand). Aufsicht vor der 1. Stunde („STD-früh“) ohne Dauer im Zeitraster: 11 pt hoch, Ort 8 pt.
    private func pille(_ a: Kachelaussehen) -> some View {
        // klein nur die Frühaufsicht ohne Dauer im Zeitraster (11-pt-Pille); mit Dauer so groß wie die Aufsichten in den Pausen
        let klein = kachel.vorErsterStunde && kachel.art == .aufsicht && !kachel.fruehaufsichtMitZeit
        let mitFeld = kachel.art == .aufsicht && (kachel.aufsichtsstand == .vertretung || kachel.aufsichtsstand == .abgegeben)
        // Mit farbigem Rahmen (z. B. übernommene Vertretung) bleiben Balken und „⋮“-Feld innerhalb des Rahmens:
        // Abstand oben und unten = Rahmenbreite + 1 pt, das Feld wird bei niedrigen Pillen entsprechend kleiner.
        let innen: CGFloat = (a.rand != nil && !a.ecken) ? a.randBreite + 1 : 1
        let feldHoehe = max(6, min(klein ? 9 : 14, hoehe - 2 * innen))
        let feldBreite = klein ? 11 : max(feldHoehe, 11)
        return HStack(spacing: klein ? 4.33 : 4.0) {
            RoundedRectangle(cornerRadius: 2, style: .continuous)
                .fill(a.balken ?? Farben.aufsichtBalken)
                .opacity(kachel.aufsichtsstand == .abgegeben ? 0.5 : a.balkenDeckkraft)
                .frame(width: 4)
                .padding(.vertical, innen)   // ohne Rahmen 1 pt kürzer als die Pille (oben und unten), mit Rahmen innerhalb
            // Immer nur der Ortsname (keine Kürzel, keine Plaketten); entfallene Aufsicht durchgestrichen
            Text(kachel.titel)
                // Aufsicht in Woche und Tag gleich (Tageskarten haben dieselbe Schrift wie die Woche, e23ea538)
                .font(.system(size: klein ? 8 : (gross && kachel.art != .aufsicht ? 13.5 : 12), weight: .semibold))
                .strikethrough(a.durchgestrichen, color: a.text)
                .foregroundStyle(a.text)
                .lineLimit(1)
                .truncationMode(.tail)
            // Tagesansicht: keine Uhrzeiten auf der Aufsichtskarte (die Pause zeigt das Raster selbst)
            if gross && kachel.art != .aufsicht {
                Text("\(Rasterzeit.uhrzeit(kachel.beginn))–\(Rasterzeit.uhrzeit(kachel.ende))")
                    .font(.system(size: 12.5).monospacedDigit())
                    .foregroundStyle(a.text.opacity(0.75))
                    .lineLimit(1)
            }
            Spacer(minLength: 0)
            // Vertretung (übernommen oder abgegeben): rechts das grüne „⋮“, in der Höhe mittig (ausdrücklicher Wunsch) – Details beim Antippen
            if mitFeld {
                Kuerzungszeichen(gruen: true, breite: feldBreite, hoehe: feldHoehe)
                    .frame(maxHeight: .infinity, alignment: .center)
                    .layoutPriority(1)
            }
        }
        .padding(.leading, 4)
        .padding(.trailing, mitFeld ? max(2.33, innen + 1) : 4)
        .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity)
        .background(a.hintergrund, in: RoundedRectangle(cornerRadius: klein ? 3 : 3.33, style: .continuous))
        .clipShape(RoundedRectangle(cornerRadius: klein ? 3 : 3.33, style: .continuous))
        .contentShape(Rectangle())
        .overlay { rahmen(a) }
        // Dunkel ohne Schatten (2bb77419: Rastergrund und Linie direkt unter der Pille unverändert)
        .shadow(color: a.schatten == .keiner || dunkel ? .clear : Farben.kartenSchattenFlach,
                radius: a.schatten == .keiner || dunkel ? 0 : 1.5, y: a.schatten == .keiner || dunkel ? 0 : 1)
    }

    private var aufsichtHinweis: String? {
        guard let a = kachel.aufsicht else { return nil }
        switch kachel.aufsichtsstand {
        case .abgegeben:
            guard a.lehrer.isEmpty || a.lehrer == "???" else { return "Vertretung: \(a.lehrer)" }
            return (a.grund ?? "").isEmpty ? "Vertretung offen" : "Vertretung offen, \(a.grund ?? "")"
        case .vertretung: return (a.alt ?? "").isEmpty ? "Vertretung" : "Vertretung für \(a.alt ?? "")"
        case .entfall: return (a.grund ?? "").isEmpty ? "Aufsicht entfällt" : "Aufsicht entfällt, \(a.grund ?? "")"
        case .regulaer: return nil
        }
    }

    /// Raumsperre: graue Fläche (hell #c8d0d7, dunkel #848f9b), Text mittig – ohne Balken, Zeiten und Zeichen (wie in der Vorlage)
    private var gesperrtFeld: some View {
        RoundedRectangle(cornerRadius: 4, style: .continuous)
            .fill(Color(hell: 0xC8D0D7, dunkel: 0x848F9B))
            .overlay(
                Text(kachel.titel.isEmpty ? "Gesperrt" : kachel.titel)
                    .font(.system(size: schrift + 0.7, weight: .medium))
                    .foregroundStyle(Color(hell: 0x24323D, dunkel: 0x1B2229))
                    .multilineTextAlignment(.center)
                    .lineLimit(3)
                    .minimumScaleFactor(0.7)
                    .padding(.horizontal, 3)
            )
            .frame(width: breite, height: hoehe)
    }

    private var barrierefreiText: String {
        var teile: [String] = []
        switch kachel.art {
        case .entfall: teile.append("Entfall")
        case .aenderung: teile.append("Änderung")
        case .abgegeben: teile.append("Abgegeben")
        case .bereitschaftAbwesend: teile.append("Bereitschaft, Lehrkraft abwesend")
        case .veranstaltung: teile.append("Veranstaltung")
        case .aufsicht: teile.append("Pausenaufsicht")
        case .klausur: teile.append("Klausur")
        case .gesperrt: teile.append("Gesperrt")
        default: break
        }
        teile.append(contentsOf: kachel.zeilen.map(\.text))
        if kachel.online { teile.append("findet online statt") }
        if let v = kachel.karte?.verlegungText { teile.append("verlegt: \(v)") }
        teile.append("\(Rasterzeit.uhrzeit(kachel.beginn)) bis \(Rasterzeit.uhrzeit(kachel.ende))")
        if let h = aufsichtHinweis { teile.append(h) }
        return teile.joined(separator: ", ")
    }
}

/// Eine Zeile der Kachel: Text, grüne Plaketten, durchgestrichene Werte. Immer genau eine Zeile – was nicht passt,
/// endet mit „…“ (vollständig in den Details): reiner Text wird am Ende gekürzt; bei Teilen kürzt zuerst der letzte
/// Teil, Plaketten kürzen ihren Text innerhalb der grünen Fläche.
struct KachelzeileView: View {
    let zeile: Kachelzeile
    let aussehen: Kachelaussehen
    let schrift: CGFloat
    /// Erste (obere) Zeile der Karte: Medium, sonst Regular
    var oben: Bool = false
    var titelFarbe: Color? = nil
    /// Zeilenabstand der Karte (Höhe der Plaketten bleibt knapp darunter)
    var zeilenHoehe: CGFloat = 14

    var body: some View {
        Group {
            if let erster = ersterVonMehrerenRaeumen {
                // Breite reicht: alle Räume in einer Zeile; sonst der erste Raum mit Komma und dem Feld „…“
                ViewThatFits(in: .horizontal) {
                    teileReihe(kuerzbar: false)
                    raumMitWeiteren(erster)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            } else if zeile.abschneiden {
                // Liste mehrerer Lehrkräfte (Kopplung, Konferenz): eine Zeile, kein Umbruch, gleiche Schriftgröße. Passt sie nicht,
                // stehen so viele ganze Kürzel wie möglich und dahinter „…“ (nie ein halb abgeschnittenes Kürzel oder Label)
                ViewThatFits(in: .horizontal) {
                    ForEach(Array(stride(from: zeile.teile.count, through: 1, by: -1)), id: \.self) { n in
                        teileReihe(kuerzbar: false, anzahl: n)
                    }
                    teileReihe(kuerzbar: true, anzahl: 1)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            } else if zeile.nurText && !aussehen.durchgestrichen {
                Text(zeile.text)
                    .lineLimit(1)
                    .truncationMode(.tail)
            } else {
                ViewThatFits(in: .horizontal) {
                    teileReihe(kuerzbar: false)
                    teileReihe(kuerzbar: true)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        // Obere Zeile (auch die grüne Plakette darin) Semibold (ausdrücklicher Wunsch), weitere Zeilen Regular
        .font(.system(size: schrift, weight: oben ? .semibold : .regular))
        .foregroundStyle(titelFarbe ?? aussehen.text)
    }

    /// Mehrere (aktuelle) Räume: der erste Raum – mit seinem Label, falls er geändert ist; weggefallene Räume (durchgestrichen
    /// im Label) zählen nicht mit und stehen wie bisher nur neben einem einzelnen Raum.
    private var ersterVonMehrerenRaeumen: Kachelteil? {
        guard zeile.schluessel == "raum" else { return nil }
        let aktuell = zeile.teile.filter { $0.stil == .text || $0.stil == .plakette }
        return aktuell.count > 1 ? aktuell[0] : nil
    }

    /// Mehrere Räume wie im Original (Vorlage dunkel 28af4b02, 3 px/pt): „C009,“ und direkt dahinter das Feld „…“ – Abstand
    /// vom Komma bis zur Fläche wie vor einem Label in einer Kommaliste (Tinte 8–9 px), Fläche zeilenhoch (43 px = 14,33 pt) und
    /// 41 px = 13,67 pt breit (Innenabstand je 2 pt wie die Plaketten), Ecken 2 pt, „…“ in Zeilenschrift auf derselben
    /// Grundlinie; Farbe der Fläche = Akzentfarbe der Karte (grüne Karten: das Grün der Raum-Labels #1fc0a0 mit „…“ #10161d,
    /// auch vergangen). Das Komma folgt dem Raum bzw. seinem Label unmittelbar (kein Abstand davor, wie „C009,“). Der Raum
    /// kürzt mit „…“, Komma und Feld bleiben immer stehen.
    private func raumMitWeiteren(_ erster: Kachelteil) -> some View {
        HStack(spacing: 0) {
            teil(erster, kuerzbar: true)
                .padding(.leading, istLabel(erster) ? -Plakettenwert.vorsprung : 0)
            Text(",")
                .strikethrough(aussehen.durchgestrichen)
                .fixedSize()
            // „…“ nur im grünen Label, wenn unter den weiteren Räumen eine Änderung ist; sonst ohne Label als normaler Text
            // (nie ein weißes bzw. graues Label, auch nicht auf Prüfungskarten)
            if weitereRaeumeGeaendert {
                Color.clear.frame(width: Self.vorLabel, height: 1)
                Plakettenwert(text: "…", farbe: Farben.gruen, schriftFarbe: Farben.gruenSchrift, zeilenHoehe: zeilenHoehe)
                    .layoutPriority(1)
            } else {
                Text(" …")
                    .strikethrough(aussehen.durchgestrichen)
                    .fixedSize()
                    .layoutPriority(1)
            }
        }
        .lineLimit(1)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// Ist unter den weiteren (nicht gezeigten) Räumen ein geänderter bzw. hinzugefügter Raum (Label)?
    private var weitereRaeumeGeaendert: Bool {
        guard !aussehen.durchgestrichen else { return false }
        let aktuell = zeile.teile.filter { $0.stil == .text || $0.stil == .plakette }
        return aktuell.dropFirst().contains { $0.stil == .plakette }
    }

    /// Abstand zwischen einem Label und dem nächsten Wert (statt Komma bzw. Leerzeichen).
    static let labelAbstand: CGFloat = 3
    /// Label mitten in einer Kommaliste („HEU, [ILK] ,JOS“), Vorlage 3 px/pt nachgemessen: vom Komma (Tinte) bis zur Fläche 9 px,
    /// von der Fläche bis zum nächsten Komma 7 px – abzüglich der Glyphenränder des Kommas
    static let vorLabel: CGFloat = 2.6
    static let nachLabel: CGFloat = 1.7

    /// Das Label „Online“ (behält in einer Zeile Vorrang vor den übrigen Teilen).
    private func istOnline(_ t: Kachelteil) -> Bool {
        t.stil == .plakette && t.text == "Online"
    }

    /// Erscheint der Teil als Label (grüne Fläche)? Auf entfallenen Karten gibt es keine Labels.
    private func istLabel(_ t: Kachelteil) -> Bool {
        !aussehen.durchgestrichen && (t.stil == .plakette || t.stil == .offen)
    }

    /// Trenner nach dem Teil: zwischen allen Werten das Komma – auch zwischen einem schlichten Wert und einem Label; nur
    /// zwischen zwei Labels steht kein Komma, sondern ein kleiner Abstand.
    private func labelNachbar(_ i: Int) -> Bool {
        let teile = zeile.teile
        guard i + 1 < teile.count else { return false }
        return istLabel(teile[i]) && istLabel(teile[i + 1])
    }

    /// Alle Teile nebeneinander ohne Umbruch. Kürzbar: jeder Teil darf mit „…“ enden, vordere Teile haben Vorrang.
    /// Teile der Zeile in einer Reihe; mit `anzahl` nur die ersten Teile und dahinter „…“.
    @ViewBuilder
    private func teileReihe(kuerzbar: Bool, anzahl gezeigt: Int? = nil) -> some View {
        let anzahl = zeile.teile.count
        let n = min(gezeigt ?? anzahl, anzahl)
        HStack(spacing: 0) {
            ForEach(Array(zeile.teile.prefix(n).enumerated()), id: \.offset) { eintrag in
                HStack(spacing: 0) {
                    teil(eintrag.element, kuerzbar: kuerzbar)
                        // Label vorn: Fläche ragt nach links, die Schrift bleibt bündig mit den anderen Zeilen
                        .padding(.leading, eintrag.offset == 0 && istLabel(eintrag.element) ? -Plakettenwert.vorsprung : 0)
                    if eintrag.offset == n - 1 && n < anzahl {
                        // gekürzt: „…“ statt Trenner, nach einem Label mit kleinem Abstand
                        if istLabel(eintrag.element) { Color.clear.frame(width: Self.labelAbstand, height: 1) }
                        Text("…")
                            .strikethrough(aussehen.durchgestrichen)
                            .fixedSize()
                    } else if labelNachbar(eintrag.offset) {
                        Color.clear
                            .frame(width: Self.labelAbstand, height: 1)
                    } else if !eintrag.element.trenner.isEmpty {
                        // Räume: Komma direkt hinter dem Label („[B043],“ wie „C009,“); Kommalisten der Lehrkräfte mit Abstand
                        if istLabel(eintrag.element) && eintrag.element.trenner.hasPrefix(",") && zeile.schluessel != "raum" {
                            Color.clear.frame(width: Self.nachLabel, height: 1)
                        }
                        Text(eintrag.element.trenner)
                            .strikethrough(aussehen.durchgestrichen)
                            .fixedSize()
                        if eintrag.offset + 1 < anzahl && istLabel(zeile.teile[eintrag.offset + 1]) && eintrag.element.trenner.hasSuffix(",") {
                            Color.clear.frame(width: Self.vorLabel, height: 1)
                        }
                    }
                }
                // „Online“ behält vor allen anderen Teilen seine volle Breite (andere Teile kürzen zuerst)
                .layoutPriority(istOnline(eintrag.element) ? Double(anzahl + 1) : Double(anzahl - eintrag.offset))
            }
        }
        .lineLimit(1)
        .fixedSize(horizontal: !kuerzbar, vertical: false)
        .frame(maxWidth: kuerzbar ? .infinity : nil, alignment: .leading)
    }

    @ViewBuilder
    private func teil(_ t: Kachelteil, kuerzbar: Bool) -> some View {
        if aussehen.durchgestrichen {
            // Entfall: alles durchgestrichen, Plaketten ohne grüne Fläche
            Text(t.text)
                .strikethrough(true)
                .foregroundStyle(t.stil == .plakette ? Farben.entfallPlakettenText : aussehen.text)
                .truncationMode(.tail)
        } else {
            switch t.stil {
            case .text:
                Text(t.text)
                    .truncationMode(.tail)
            case .plakette:
                // „Online“ immer ausgeschrieben: andere Teile kürzen zuerst (siehe teileReihe), Zeichen unten rechts weichen
                // (siehe eckzeichen); nur auf einer Karte, die selbst dafür zu schmal ist, endet es mit „…“
                Plakettenwert(text: t.text, kuerzbar: kuerzbar, zeilenHoehe: zeilenHoehe)
            case .weg:
                // Wegfallender Wert (z. B. vertretene Lehrkraft): durchgestrichen, ohne grüne Fläche
                Text(t.text)
                    .strikethrough(true)
                    .truncationMode(.tail)
            case .offen:
                // Offene Vertretung: abwesende Lehrkraft durchgestrichen in grüner Plakette
                Plakettenwert(text: t.text, durchgestrichen: true, kuerzbar: kuerzbar, zeilenHoehe: zeilenHoehe)
            }
        }
    }
}

// MARK: - Aussehen

/// Fläche, Rahmen, Schatten und Schrift einer Kachel – Werte aus app.css (hell und dunkel).
struct Kachelaussehen {
    enum Schatten {
        case voll
        case flach
        case keiner
    }

    var hintergrund: Color = Farben.karte
    var rand: Color? = nil
    var randBreite: CGFloat = 2
    var gestrichelt = false
    /// Ecken der Stundenkarten: nachgemessen an den Vorlagen dunkel (3 px/pt, Kantenglättung von 14 Ecken grauer und
    /// grüner Karten gegen gerechnete Ecken verglichen): kontinuierliche iOS-Rundung mit 4,0 pt passt am besten
    /// (Fehler 0,10 gegen 0,35 bei kreisförmiger Rundung); vorher kreisförmig 3,5 pt
    var radius: CGFloat = 4
    var schatten: Schatten = .voll
    var ecken = false
    var text: Color = Farben.karteText
    var durchgestrichen = false
    var balken: Color? = Farben.karteBalken
    var balkenDeckkraft: Double = 1
    /// Feld „…“ hinter dem ersten von mehreren Räumen: grüne Karten im Grün der Raum-Labels (Farben.gruen), andere farbige
    /// Karten in ihrer kräftigen Rahmenfarbe – in jedem Zustand gleich, auch vergangen (nie die dunklere Vergangen-Farbe des
    /// Rahmens, so wie die Labels selbst hell bleiben) –, mit der Schrift der Plaketten (hell weiß, dunkel #10161d); Karten
    /// ohne farbigen Rahmen im Balkengrau #bec8cf mit dunkler Schrift.
    var akzent: Color = Farben.karteBalken
    var akzentSchrift: Color = Color(hexWert: 0x10161D)

    init(_ k: Kachel, dunkel: Bool) {
        let v = k.vergangen
        let fach = Color(hex: k.balkenHex) ?? Farben.karteBalken
        // Der Balken links bleibt in der Fachfarbe; vergangene Stunden mit halb deckendem Balken wie in den Vorlagen
        // (hell #d9dee2 auf #f3f5f7, dunkel #78828a auf #323c45). Schrift vergangener Stunden weicher (hell #3f525e,
        // dunkel #dbdfe5)
        balken = fach
        balkenDeckkraft = v ? 0.5 : 1
        text = v ? Farben.karteTextVergangen : Farben.karteText
        switch k.art {
        case .normal:
            hintergrund = v ? Farben.karteVergangen : Farben.karte
            schatten = v ? .flach : .voll
        case .aenderung:
            farbigeKarte(flaeche: Farben.aenderungHintergrund, vergangeneFlaeche: Farben.aenderungVergangen, rand: Farben.aenderungRand, vergangenerRand: Farben.aenderungRandVergangen, akzent: Farben.gruen, vergangen: v, dunkel: dunkel, schatten: true)
            text = v ? Farben.karteTextVergangen : Farben.aenderungText
        case .entfall:
            // Wie in der Vorlage 3af53475 mit Kartenschatten (hell), Fläche #fff3f3, Rand 2 pt #df0046
            farbigeKarte(flaeche: Farben.entfallHintergrund, vergangeneFlaeche: Farben.entfallVergangen, rand: Farben.entfallRand, vergangenerRand: Farben.entfallRandVergangen,
                         vergangen: v, dunkel: dunkel, schatten: true)
            text = v ? Farben.karteTextVergangen : Farben.entfallText
            durchgestrichen = true
        case .klausur:
            // Wie in der Vorlage mit Schatten (dunkel ohnehin ohne)
            farbigeKarte(flaeche: Farben.pruefungHintergrund, vergangeneFlaeche: Farben.pruefungVergangen, rand: Farben.pruefungRand, vergangenerRand: Farben.pruefungRandVergangen,
                         vergangen: v, dunkel: dunkel, schatten: true)
            // Feld „…“ auf Prüfungskarten nicht gelb/orange, sondern wie bei einer regulären Stunde (Balkengrau, dunkle Schrift)
            akzent = Farben.karteBalken
            akzentSchrift = Color(hexWert: 0x10161D)
        case .termin:
            hintergrund = Farben.veranstaltungHintergrund
            rand = Farben.terminRand
            randBreite = 1.5
            schatten = .keiner
            // Räume stehen hier als grüne Plaketten – das Feld „…“ in derselben Farbe
            akzent = Farben.gruen
            akzentSchrift = Farben.gruenSchrift
        case .abgegeben:
            // Vorlagen 178/180: keine Fläche, kein Rahmen, nur die feinen Eckklammern; Balken und Schrift wie bei anderen
            // (vergangenen) Stunden
            hintergrund = .clear
            schatten = .keiner
            ecken = true
            radius = 0
            text = v ? Farben.karteTextVergangen : Farben.karteText
        case .bereitschaft:
            hintergrund = v ? .clear : Farben.karte
            rand = v ? Farben.bereitschaftRandVergangen : Farben.bereitschaftRand
            gestrichelt = true
            radius = 5
            schatten = .keiner
            balken = nil
            text = v ? Farben.gedaempft : Farben.bereitschaftText
        case .bereitschaftAbwesend:
            hintergrund = .clear
            schatten = .keiner
            ecken = true
            balken = Farben.bereitschaftBalken
            text = v ? Farben.karteTextVergangen : Farben.karteText
        case .veranstaltung:
            // Wie die grüne Vertretungskarte: hell #e3fff2 mit 2-pt-Rahmen #019169, dunkel dunkelgrün mit türkisem Rahmen;
            // vergangen fällt nur der Rahmen weg
            farbigeKarte(flaeche: Farben.aenderungHintergrund, vergangeneFlaeche: Farben.aenderungVergangen, rand: Farben.aenderungRand, vergangenerRand: Farben.aenderungRandVergangen, akzent: Farben.gruen, vergangen: v, dunkel: dunkel, schatten: true)
            text = v ? Farben.karteTextVergangen : Farben.aenderungText
        case .ganztagTermin:
            hintergrund = Farben.veranstaltungHintergrund
            rand = Farben.terminRand
            randBreite = 1
            schatten = .keiner
            balken = Farben.aenderungRand
            text = Farben.terminTitel
        case .aufsicht:
            // Aufsicht wie eine Stundenkarte mit abwesender Lehrkraft (gleiche Logik und Optik); der Text verblasst auch
            // nach dem Ende der Aufsicht nicht
            balken = Farben.aufsichtBalken
            balkenDeckkraft = 1
            text = Farben.karteText
            switch k.aufsichtsstand {
            case .regulaer:
                hintergrund = v ? Farben.karteVergangen : Farben.karte
                schatten = .flach
            case .vertretung:
                // Eingesprungen: grüne Änderungskarte, abwesende Lehrkraft durchgestrichen, Vertretung als grüne Plakette
                farbigeKarte(flaeche: Farben.aenderungHintergrund, vergangeneFlaeche: Farben.aenderungVergangen,
                             rand: Farben.aenderungRand, vergangenerRand: Farben.aenderungRandVergangen, akzent: Farben.gruen, vergangen: v, dunkel: dunkel, schatten: false)
                randBreite = 1.5
                text = Farben.aenderungText
            case .abgegeben:
                // Eigene Aufsicht übernimmt jemand anderes: wie die abgegebene Stunde durchsichtig mit Eckklammern
                hintergrund = .clear
                schatten = .keiner
                ecken = true
                radius = 0
            case .entfall:
                // Entfallene Aufsicht: wie eine entfallene Stunde (rosa, roter Rahmen, Ort durchgestrichen); Balken bleibt lila
                farbigeKarte(flaeche: Farben.entfallHintergrund, vergangeneFlaeche: Farben.entfallVergangen,
                             rand: Farben.entfallRand, vergangenerRand: Farben.entfallRandVergangen, vergangen: v, dunkel: dunkel, schatten: false)
                randBreite = 1.5
                text = v ? Farben.karteTextVergangen : Farben.entfallText
                durchgestrichen = true
            }
        case .gesperrt:
            // eigene Darstellung (gesperrtFeld) – hier nur ohne Schatten und Balken
            schatten = .keiner
            balken = nil
        }
        // Reine Raumänderung: wie eine Änderung/Vertretung (grüne Fläche mit grünem Rahmen), der neue Raum als grüne
        // Plakette – nie gelb/braun (das ist ausschließlich Prüfungen bzw. Klausuren vorbehalten)
        if k.raumAenderung && (k.art == .aenderung || k.art == .normal) {
            farbigeKarte(flaeche: Farben.aenderungHintergrund, vergangeneFlaeche: Farben.aenderungVergangen, rand: Farben.aenderungRand, vergangenerRand: Farben.aenderungRandVergangen, akzent: Farben.gruen, vergangen: v, dunkel: dunkel, schatten: true)
            text = v ? Farben.karteTextVergangen : Farben.aenderungText
        }
    }

    /// Farbige Kachel (Vertretung, Raumänderung, Entfall, Klausur, Veranstaltung) wie im Original: künftig farbige Fläche
    /// mit Rahmen. Vergangen hell: farbige Fläche ohne Rahmen; vergangen dunkel: neutrale Schieferfläche, der farbige
    /// Rahmen bleibt. Plaketten bleiben grün.
    private mutating func farbigeKarte(flaeche: Color, vergangeneFlaeche: Color? = nil, rand farbe: Color,
                                       vergangenerRand: Color? = nil, akzent akzentFarbe: Color? = nil, vergangen: Bool, dunkel: Bool,
                                       schatten mitSchatten: Bool) {
        // Feld „…“: immer die kräftige Farbe (wie die Labels), auch auf vergangenen Karten mit dunklerem Rahmen
        akzent = akzentFarbe ?? farbe
        akzentSchrift = Farben.gruenSchrift
        if vergangen && dunkel {
            // Dunkel vergangen: Schieferfläche, Rahmen in der dunkleren Vergangen-Farbe (grün #007d64, gelb #c57d00, rot #df0046)
            hintergrund = Farben.karteVergangen
            rand = vergangenerRand ?? farbe
            schatten = .keiner
        } else if vergangen {
            hintergrund = vergangeneFlaeche ?? flaeche
            rand = nil
            schatten = .flach
        } else {
            hintergrund = flaeche
            rand = farbe
            schatten = mitSchatten ? .voll : .keiner
        }
    }
}

// MARK: - Bausteine

/// Feine Eckklammern (.corners): die Stunde läuft, aber ohne die betrachtete Lehrkraft.
struct Eckklammern: Shape {
    var laenge: CGFloat = 13
    var radius: CGFloat = 3.5

    func path(in r: CGRect) -> Path {
        var p = Path()
        let l = min(laenge, r.width / 2, r.height / 2)
        let rd = min(radius, l)
        // oben links
        p.move(to: CGPoint(x: r.minX, y: r.minY + l))
        p.addLine(to: CGPoint(x: r.minX, y: r.minY + rd))
        p.addQuadCurve(to: CGPoint(x: r.minX + rd, y: r.minY), control: CGPoint(x: r.minX, y: r.minY))
        p.addLine(to: CGPoint(x: r.minX + l, y: r.minY))
        // oben rechts
        p.move(to: CGPoint(x: r.maxX - l, y: r.minY))
        p.addLine(to: CGPoint(x: r.maxX - rd, y: r.minY))
        p.addQuadCurve(to: CGPoint(x: r.maxX, y: r.minY + rd), control: CGPoint(x: r.maxX, y: r.minY))
        p.addLine(to: CGPoint(x: r.maxX, y: r.minY + l))
        // unten rechts
        p.move(to: CGPoint(x: r.maxX, y: r.maxY - l))
        p.addLine(to: CGPoint(x: r.maxX, y: r.maxY - rd))
        p.addQuadCurve(to: CGPoint(x: r.maxX - rd, y: r.maxY), control: CGPoint(x: r.maxX, y: r.maxY))
        p.addLine(to: CGPoint(x: r.maxX - l, y: r.maxY))
        // unten links
        p.move(to: CGPoint(x: r.minX + l, y: r.maxY))
        p.addLine(to: CGPoint(x: r.minX + rd, y: r.maxY))
        p.addQuadCurve(to: CGPoint(x: r.minX, y: r.maxY - rd), control: CGPoint(x: r.minX, y: r.maxY))
        p.addLine(to: CGPoint(x: r.minX, y: r.maxY - l))
        return p
    }
}

/// Schatten einer Karte im hellen Modus, an der Vorlage in voller Auflösung (3 px/pt, nach sRGB umgerechnet) nachgemessen
/// und angepasst: Farbe #1e2b33, zwei Lagen – 40 % mit 2 pt Weichzeichnung und 2 pt Versatz nach unten, dazu 20 % mit
/// 4 pt Weichzeichnung und 5 pt Versatz. Ergibt seitlich ≈ 26 % direkt an der Kante, nach ≈ 5 pt ausgelaufen; oben nur ein
/// Hauch (≈ 8 %); unten ≈ 34 % bei 2 pt, Ausläufer bis ≈ 12 pt. Vergangene Stunden (Vorlage 671170ed in voller
/// Auflösung): eine kurze Lage (68 %, 0,9 pt, Versatz 1,2 pt). Die Schatten werfen zwei deckende Flächen hinter der Karte – sie addieren sich nicht
/// wie verkettete `.shadow`-Modifikatoren.
struct Kartenschatten: View {
    /// Zusätzliche Zeichenfläche um die Karte für den zwischengespeicherten Schatten
    private static let rand = EdgeInsets(top: 8, leading: 12, bottom: 18, trailing: 12)
    let radius: CGFloat
    /// Künftige Stunde (voller Schatten) statt vergangener (kurzer Schatten)
    let voll: Bool

    var body: some View {
        let form = RoundedRectangle(cornerRadius: radius, style: .continuous)
        ZStack {
            if voll {
                form.fill(Color.white)
                    .shadow(color: Farben.kartenKante.opacity(0.20), radius: 4, x: 0, y: 5)
                form.fill(Color.white)
                    .shadow(color: Farben.kartenKante.opacity(0.40), radius: 2, x: 0, y: 2)
            } else {
                form.fill(Color.white)
                    .shadow(color: Farben.kartenKante.opacity(0.68), radius: 0.9, x: 0, y: 1.2)
            }
        }
        // Leistung: die Weichzeichnungen einmal (Metal) rendern und zwischenspeichern statt in jedem Bild neu – beim Blättern
        // und beim Ein-/Ausfahren der Details liegen sonst Hunderte Schatten übereinander. Der Rand hält die Zeichenfläche so
        // groß, dass nichts vom Schatten abgeschnitten wird (seitlich ≈ 8 pt, oben ≈ 3 pt, unten ≈ 13 pt sichtbar).
        .padding(EdgeInsets(top: Self.rand.top, leading: Self.rand.leading, bottom: Self.rand.bottom, trailing: Self.rand.trailing))
        .drawingGroup()
        .padding(EdgeInsets(top: -Self.rand.top, leading: -Self.rand.leading, bottom: -Self.rand.bottom, trailing: -Self.rand.trailing))
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

/// Zählstreifen (.parcount): Zahl der Stunden hinter der vorderen Kachel – rot bei Entfall, grün bei Vertretung, sonst grau.
struct ZaehlstreifenView: View {
    let streifen: Zaehlstreifen
    @Environment(\.colorScheme) private var schema

    /// Vorlage 178/179 (2,289 px/pt): Streifen 12 pt breit, Ecken ≈ 1,5 pt, Fläche in der Farbe der verdeckten Stunde –
    /// Entfall #df0046, Vertretung #00916d (Rahmenfarbe der grünen Karte), Prüfung #9f532c, jeweils mit weißer Zahl;
    /// sonst wie eine Karte (weiß bzw. vergangen #f3f5f7) mit grauer Zahl (#3f525e); Zahl 11 pt mittig; Kartenschatten.
    /// Ecken der Zählerkarte: wie die Stundenkarten daneben (4 pt kontinuierlich, `Kachelaussehen.radius`), damit Streifen
    /// und Karte oben und unten gleich enden
    static let eckenRadius: CGFloat = 4

    var body: some View {
        let farben = farbe
        let form = RoundedRectangle(cornerRadius: Self.eckenRadius, style: .continuous)
        // Ziffer 12 pt (Versalhöhe 25 px = 8,33 pt), mittig
        Text("\(streifen.kacheln.count)")
            .font(.system(size: 12, weight: .regular))
            .foregroundStyle(farben.text)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(farben.flaeche, in: form)
            // Hell wie in der Vorlage mit demselben Schatten wie die Karten (dunkel ohne)
            .background {
                if schema != .dark { Kartenschatten(radius: Self.eckenRadius, voll: !streifen.vergangen) }
            }
            .accessibilityLabel("\(streifen.kacheln.count) weitere Stunden")
            .accessibilityAddTraits(.isButton)
    }

    /// Vorlagen 178 (hell) und 180 (dunkel, vergangene Woche): farbige Streifen immer in der kräftigen Farbe (auch
    /// vergangen) – hell mit weißer, dunkel mit dunkler Zahl (#f03064 / #1fc0a0 / #ffb728).
    private var farbe: (flaeche: Color, text: Color) {
        let v = streifen.vergangen
        let ziffer = Color(hell: 0xFFFFFF, dunkel: 0x10161D)
        // Farbe der verdeckten Karte; mehrere Arten: grün (Änderung) vor gelb (Prüfung) vor rot (Entfall), sonst normal
        // (Vorlage eb5b4aac dunkel: Prüfung #ffb728, Änderung „mint“ #1fc0a0, Ziffer jeweils #10161d)
        if streifen.aenderung { return (Farben.aenderungRand, ziffer) }
        if streifen.klausur { return (Farben.pruefungRand, ziffer) }
        if streifen.entfall { return (Farben.entfallRand, ziffer) }
        // Dunkel (Vorlagen 6a2e7724/3beee594, 3 px/pt): immer #323c45 mit Ziffer #f3f5f7 – auch an künftigen Tagen
        if schema == .dark { return (Farben.zaehlerFlaeche, Color(hexWert: 0xF3F5F7)) }
        return (v ? Farben.karteVergangen : Farben.karte, v ? Farben.karteTextVergangen : Farben.karteText)
    }
}

/// Online-Zeichen auf der Karte: die Stunde findet online statt (online_lesson.svg, flach und grau, ohne Feld –
/// kein zusätzliches Raum-Label). Steht unten rechts nach derselben Logik wie Info und Hausaufgabe.
struct Onlinezeichen: View {
    var groesse: CGFloat = KachelView.onlineGroesse

    var body: some View {
        Image("KartenOnline")
            .renderingMode(.original)
            .resizable()
            .interpolation(.high)
            .scaledToFit()
            .frame(width: groesse, height: groesse)
            .accessibilityIgnoresInvertColors(true)
            .accessibilityHidden(true)
    }
}

/// Kürzungszeichen (.card__cut): drei Punkte – auf Vertretungen grün. `waagrecht`: „…“ (Vertretung auf der Aufsichtskarte).
struct Kuerzungszeichen: View {
    var gruen = false
    var waagrecht = false
    /// Feldgröße (Vorlage 178: 13,5–14 pt Quadrat; schmale Pille vor der 1. Stunde 14 × 7,9 pt)
    var breite: CGFloat = KachelView.zeichenGroesse
    var hoehe: CGFloat = KachelView.zeichenGroesse
    @Environment(\.colorScheme) private var schema

    var body: some View {
        Group {
            if schema == .dark && !gruen {
                Image(systemName: "ellipsis")
                    .font(.system(size: 8, weight: .medium))
                    .rotationEffect(.degrees(waagrecht ? 0 : 90))
            } else if schema == .dark {
                // Vorlage da72165b (3 px/pt): Punkte Ø 6 px, 9 px von Mitte zu Mitte, #323c45 auf Grün
                let punkt = Circle().frame(width: 1.9, height: 1.9)
                Group {
                    if waagrecht {
                        HStack(spacing: 1.1) { punkt; punkt; punkt }
                    } else {
                        VStack(spacing: 1.1) { punkt; punkt; punkt }
                    }
                }
                .foregroundStyle(Color(hexWert: 0x323C45))
            } else {
                // Hell wie in der Vorlage: drei Punkte (Ø 1,67 pt, Abstand 3 pt von Mitte zu Mitte) in #808e9b
                let punkt = Circle().frame(width: 1.67, height: 1.67)
                if waagrecht {
                    HStack(spacing: 1.33) { punkt; punkt; punkt }
                } else {
                    VStack(spacing: 1.33) { punkt; punkt; punkt }
                }
            }
        }
        .foregroundStyle(gruen ? Farben.gruenSchrift : Farben.infoScheibe)
        .frame(width: breite, height: hoehe)
        .background(gruen ? Farben.gruen : Farben.infoFeld, in: RoundedRectangle(cornerRadius: 2, style: .continuous))
    }
}

/// Hinterlegter Wert (.badge), nachgemessen an den Vorlagen dunkel 567a139b/6d696e75 (3 px/pt): „C103“, „KM“, „LN“,
/// „Online“ – Fläche so hoch wie die Zeile (43 px = 14,33 pt, deckt den Zeilenstreifen genau ab), Fläche #1fc0a0 mit
/// Schrift #10161d, gleiche Schriftgröße und -stärke wie die Zeile, Schrift auf derselben Grundlinie wie ungerahmter Text
/// (kein Versatz); Innenabstand links und rechts je 2 pt (gemessen vom Schriftursprung bzw. Ende der Durchstreichung);
/// die Fläche beginnt 2 pt vor dem Textanfang der übrigen Zeilen (10 pt von der Kartenkante, 2 pt hinter dem Balken);
/// Ecken 2 pt kontinuierlich.
struct Plakettenwert: View {
    /// Innenabstand links und rechts der Schrift in der Fläche (nachgemessen: je 6 px = 2 pt)
    static let innen: CGFloat = 2
    static let innenRechts: CGFloat = 2
    /// Steht das Label vorn, beginnt die Fläche so weit vor dem Textanfang der übrigen Zeilen (nachgemessen: Fläche ab
    /// 30 px = 10 pt von der Kartenkante, Schrift im Label bündig mit den übrigen Zeilen)
    static let vorsprung: CGFloat = 2
    /// Ecken: nachgemessen an „C103“ (alle vier Ecken) und „Online“ – kontinuierliche Rundung 2,0 pt (vorher 2,4 pt)
    static let radius: CGFloat = 2
    let text: String
    var farbe: Color = Farben.gruen
    /// Schrift in der Fläche (Plaketten: hell weiß, dunkel #10161d)
    var schriftFarbe: Color = Farben.gruenSchrift
    var durchgestrichen: Bool = false
    /// Darf der Text innerhalb der Plakette mit „…“ gekürzt werden (sonst volle Breite)?
    var kuerzbar: Bool = false
    /// Zeilenabstand der Karte: die Plakette ist genau so hoch (nachgemessen 14,25–14,33 pt bei 14,33 pt Zeilenabstand)
    var zeilenHoehe: CGFloat = 14

    var body: some View {
        // Schriftstärke wie die Zeile (oben Semibold, sonst Regular). Nachgemessen: „C“ in „C103“ (Label) und in „C007“
        // (ohne Label, gleiche Zeile) liegen auf den Bildpunkt gleich hoch – daher kein senkrechter Versatz mehr (vorher
        // −0,15 pt); Fläche zeilenhoch (vorher 14 pt).
        Text(text)
            .strikethrough(durchgestrichen, color: schriftFarbe)
            .foregroundStyle(schriftFarbe)
            .lineLimit(1)
            .truncationMode(.tail)
            .padding(.leading, Self.innen)
            .padding(.trailing, Self.innenRechts)
            .frame(height: zeilenHoehe)
            .background(farbe, in: RoundedRectangle(cornerRadius: Self.radius, style: .continuous))
            .fixedSize(horizontal: !kuerzbar, vertical: true)
    }
}

/// Info-Zeichen (.card__info) wie im Original nachgemessen: abgerundetes Feld in Kartengrau (hell #f3f5f7, dunkel
/// #323c45, auch auf grünen, roten und gelben Karten), darin eine gefüllte graue Scheibe (dunkel #808e9b) mit ausgespartem
/// Serifen-„i“; flach, ohne Schatten. Nachgemessen (Vorlage dunkel 6d696e75, 3 px/pt): Feld 14 × 14 pt, Ecken 2 pt,
/// 4 pt vom rechten und unteren Kartenrand (außen), Scheibe Ø 10 pt mittig, „i“: Punkt Ø 1,34 pt 2,7 pt über der Mitte,
/// Stamm 0,93 pt breit, Fuß 2,53 × 0,97 pt; Abstand zur „Online“-Plakette links 1 pt. Immer als Originalbild – keine Einfärbung und keine Umkehr durch „Farben umkehren“.
struct Infozeichen: View {
    var groesse: CGFloat = KachelView.infoGroesse

    var body: some View {
        Image("KartenInfo")
            .renderingMode(.original)
            .resizable()
            .interpolation(.high)
            .scaledToFit()
            .frame(width: groesse, height: groesse)
            .accessibilityIgnoresInvertColors(true)
            .accessibilityHidden(true)
    }
}

/// Zeichen „Hausaufgabe fällig“ auf den Karten (tt-homework-icon.svg mit weißem Feld, flach; dunkel eigene Variante).
struct Hausaufgabenzeichen: View {
    var groesse: CGFloat = KachelView.zeichenGroesse

    var body: some View {
        Image("KartenHausaufgabe")
            .resizable()
            .interpolation(.high)
            .scaledToFit()
            .frame(width: groesse, height: groesse)
            .accessibilityHidden(true)
    }
}


extension Kachelzeile {
    /// Liste mehrerer Lehrkräfte (Kopplung, Konferenz): steht in einer Zeile und wird am Kartenrand abgeschnitten statt
    /// gekürzt oder umgebrochen (wie in der Vorlage).
    var abschneiden: Bool { schluessel == "lehrer" && teile.count > 1 }
}
