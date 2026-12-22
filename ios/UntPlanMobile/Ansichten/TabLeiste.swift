import SwiftUI

/// Reiter der unteren Leiste.
enum AppReiter: Hashable, CaseIterable {
    case start
    case stundenplan
    case mitteilungen
    case profil

    var titel: String {
        switch self {
        case .start: return "Start"
        case .stundenplan: return "Stundenplan"
        case .mitteilungen: return "Mitteilungen"
        case .profil: return "Profil"
        }
    }

    /// SF Symbol (Stundenplan zeichnet ein eigenes Kalenderblatt mit Tageszahl).
    var symbol: String {
        switch self {
        case .start: return "building.columns"
        case .stundenplan: return "calendar"
        case .mitteilungen: return "envelope"
        case .profil: return "person"
        }
    }
}

/// Beschriftung der Systemleiste (ab iOS 26) so weit möglich wie in der Vorlage: 12,5 pt kräftig.
enum Leistenaussehen {
    @MainActor
    static func anwenden() {
        let schrift = UIFont.systemFont(ofSize: 12.5, weight: .semibold)
        let eintrag = UITabBarItem.appearance()
        eintrag.setTitleTextAttributes([.font: schrift], for: .normal)
        eintrag.setTitleTextAttributes([.font: schrift], for: .selected)
    }
}

/// Zeichen für die Systemleiste, die sich nicht als SF Symbol finden.
enum Leistensymbole {
    static var heutigerTag: Int {
        Datumsformat.kalender.component(.day, from: Date())
    }

    /// Bereits gezeichnete Kalenderblätter je Tageszahl (ImageRenderer ist teuer; die Leiste fragt bei jedem Zeichnen).
    @MainActor private static var kalenderBilder: [Int: Image] = [:]

    /// Kalenderblatt mit Tageszahl als Vorlagenbild (wird von der Leiste eingefärbt).
    @MainActor
    static func kalender(tag: Int) -> Image {
        if let fertig = kalenderBilder[tag] { return fertig }
        let bild = kalenderZeichnen(tag: tag)
        kalenderBilder[tag] = bild
        return bild
    }

    @MainActor
    private static func kalenderZeichnen(tag: Int) -> Image {
        vorlage(Leistenkalender(tag: tag).padding(.leading, 0.67), ersatz: "calendar")
    }

    /// Schulgebäude mit Fahne, Briefumschlag und Person wie in den Vorlagen (hell, 3 px/pt): Umrisse 1,5 pt, Größe wie
    /// gemessen (Schule 24 × 24 pt, Umschlag 22,57 × 16,5 pt, Person 17,07 × 19,47 pt).
    /// Die kleinen Ränder rücken die Zeichen in der Systemleiste auf den Bildpunkt der Vorlage.
    @MainActor static let schule: Image = vorlage(Leistenschule().padding(.leading, 0.67), ersatz: "building.columns")
    @MainActor static let umschlag: Image = vorlage(Leistenumschlag().padding(.leading, 0.4).padding(.top, 0.67), ersatz: "envelope")
    @MainActor static let person: Image = vorlage(Leistenperson().padding(.trailing, 0.4).padding(.bottom, 0.87), ersatz: "person")

    @MainActor
    private static func vorlage<V: View>(_ ansicht: V, ersatz: String) -> Image {
        let renderer = ImageRenderer(content: ansicht.foregroundStyle(Color.black))
        renderer.scale = 3
        if let bild = renderer.cgImage {
            return Image(decorative: bild, scale: 3).renderingMode(.template)
        }
        return Image(systemName: ersatz)
    }
}

/// Strichstärke der Leistensymbole (Vorlagen hell in voller Auflösung: 4,5 px bei 3 px/pt, runde Enden)
private let leistenStrich: CGFloat = 1.5
private let leistenStil = StrokeStyle(lineWidth: leistenStrich, lineCap: .round, lineJoin: .round)

/// Schulgebäude mit Fahne (24 × 24 pt): Mittelbau mit rundem Giebel und Rundfenster, Seitenflügel mit Fenstern, Tür.
struct Leistenschule: View {
    var body: some View {
        Path { p in
            // Fahnenmast und Fahne
            p.move(to: CGPoint(x: 12, y: 6.77))
            p.addLine(to: CGPoint(x: 12, y: 0.75))
            p.addLine(to: CGPoint(x: 16.5, y: 0.75))
            p.addLine(to: CGPoint(x: 16.5, y: 3.77))
            p.addLine(to: CGPoint(x: 12, y: 3.77))
            // Mittelbau mit rundem Giebel
            p.move(to: CGPoint(x: 7.5, y: 23.25))
            p.addLine(to: CGPoint(x: 7.5, y: 11.27))
            p.addArc(center: CGPoint(x: 12, y: 11.27), radius: 4.5, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
            p.addLine(to: CGPoint(x: 16.5, y: 23.25))
            // Seitenflügel
            p.move(to: CGPoint(x: 7.5, y: 13.5))
            p.addLine(to: CGPoint(x: 1.75, y: 13.5))
            p.addQuadCurve(to: CGPoint(x: 0.75, y: 14.5), control: CGPoint(x: 0.75, y: 13.5))
            p.addLine(to: CGPoint(x: 0.75, y: 23.25))
            p.addLine(to: CGPoint(x: 23.25, y: 23.25))
            p.addLine(to: CGPoint(x: 23.25, y: 14.5))
            p.addQuadCurve(to: CGPoint(x: 22.25, y: 13.5), control: CGPoint(x: 23.25, y: 13.5))
            p.addLine(to: CGPoint(x: 16.5, y: 13.5))
            // Tür
            p.move(to: CGPoint(x: 10.5, y: 23.25))
            p.addLine(to: CGPoint(x: 10.5, y: 19.5))
            p.addArc(center: CGPoint(x: 12, y: 19.5), radius: 1.5, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
            p.addLine(to: CGPoint(x: 13.5, y: 23.25))
            // Rundfenster
            p.addEllipse(in: CGRect(x: 10.53, y: 9.83, width: 2.94, height: 2.94))
            // Fenster der Seitenflügel
            for x in [4.13, 19.87] {
                for y in [16.5, 20.23] {
                    p.move(to: CGPoint(x: x - 0.35, y: y))
                    p.addLine(to: CGPoint(x: x + 0.35, y: y))
                }
            }
        }
        .stroke(style: leistenStil)
        .frame(width: 24, height: 24)
    }
}

/// Kalenderblatt mit der heutigen Tageszahl (24 × 24 pt).
struct Leistenkalender: View {
    let tag: Int

    var body: some View {
        ZStack {
            Path { p in
                p.addRoundedRect(in: CGRect(x: 0.75, y: 3.77, width: 22.5, height: 19.48), cornerSize: CGSize(width: 1.6, height: 1.6))
                p.move(to: CGPoint(x: 0.75, y: 9.77))
                p.addLine(to: CGPoint(x: 23.25, y: 9.77))
                for x in [6.73, 17.23] {
                    p.move(to: CGPoint(x: x, y: 0.75))
                    p.addLine(to: CGPoint(x: x, y: 5.92))
                }
            }
            .stroke(style: leistenStil)
            Text("\(tag)")
                .font(.system(size: 10.7, weight: .semibold))
                .monospacedDigit()
                .tracking(-0.4)
                .fixedSize()
                .position(x: 12.2, y: 16.2)
        }
        .frame(width: 24, height: 24)
    }
}

/// Briefumschlag (22,57 × 16,5 pt): Rahmen mit kleinen Ecken, Lasche mit gerundeter Spitze 8,23 pt unter der Oberkante.
struct Leistenumschlag: View {
    var body: some View {
        Path { p in
            p.addRoundedRect(in: CGRect(x: 0.75, y: 0.75, width: 21.07, height: 15), cornerSize: CGSize(width: 1.5, height: 1.5))
            p.move(to: CGPoint(x: 1.4, y: 1.33))
            p.addLine(to: CGPoint(x: 9, y: 7.35))
            p.addQuadCurve(to: CGPoint(x: 13.57, y: 7.35), control: CGPoint(x: 11.28, y: 9.1))
            p.addLine(to: CGPoint(x: 21.17, y: 1.33))
        }
        .stroke(style: leistenStil)
        .frame(width: 22.57, height: 16.5)
    }
}

/// Person (17,07 × 19,47 pt): Kopf (Ring, Radius 4,2 pt) und Schultern als Halbkreis (Radius 7,82 pt) mit runden Enden.
struct Leistenperson: View {
    var body: some View {
        Path { p in
            p.addEllipse(in: CGRect(x: 4.33, y: 0.75, width: 8.4, height: 8.4))
            p.move(to: CGPoint(x: 0.71, y: 18.7))
            p.addArc(center: CGPoint(x: 8.53, y: 18.6), radius: 7.82, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
            p.addLine(to: CGPoint(x: 16.35, y: 18.7))
        }
        .stroke(style: leistenStil)
        .frame(width: 17.07, height: 19.47)
    }
}

/// Schwebende Glaskapsel als untere Leiste (vor iOS 26) genau nach Vorlage (108/116): Glaskapsel 20 pt vom Rand,
/// je Reiter Symbol über Text, der aktive Reiter als hellere Kapsel (ragt etwas in die Nachbarn), Text 12 pt.
struct GlasTabLeiste: View {
    static let hoehe: CGFloat = 60

    @Binding var auswahl: AppReiter
    let ungelesen: Int
    @Namespace private var raum

    var body: some View {
        HStack(spacing: 0) {
            ForEach(AppReiter.allCases, id: \.self) { reiter in
                Button {
                    withAnimation(.spring(response: 0.32, dampingFraction: 0.82)) {
                        auswahl = reiter
                    }
                } label: {
                    eintrag(reiter)
                }
                .buttonStyle(LeistenKnopfStil())
                .accessibilityLabel(reiter.titel)
                .accessibilityAddTraits(auswahl == reiter ? .isSelected : [])
            }
        }
        .padding(.horizontal, 6)
        .frame(height: Self.hoehe)
        .frame(maxWidth: 460)
        .glas(Capsule())
        .padding(.horizontal, 20)
    }

    private func eintrag(_ reiter: AppReiter) -> some View {
        let aktiv = auswahl == reiter
        return VStack(spacing: 3) {
            symbol(reiter)
                .frame(width: 30, height: 25)
                .overlay(alignment: .topTrailing) {
                    if reiter == .mitteilungen && ungelesen > 0 {
                        Text(ungelesen > 99 ? "99+" : "\(ungelesen)")
                            .font(.system(size: 11, weight: .medium))
                            .monospacedDigit()
                            .foregroundStyle(.white)
                            .padding(.horizontal, 4)
                            .frame(minWidth: 18, minHeight: 18)
                            .background(Farben.heute, in: Capsule())
                            .offset(x: 9, y: -6)
                    }
                }
            // Wie in der Vorlage (108/116/s-03): Beschriftung 12,5 pt kräftig
            Text(reiter.titel)
                .font(.system(size: 12.5, weight: .semibold))
                .tracking(-0.15)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
                .padding(.horizontal, 2)
        }
        .foregroundStyle(aktiv ? Farben.leisteAktiv : Farben.leisteText)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background {
            if aktiv {
                Capsule()
                    // Vorlagen (dunkel): der aktive Reiter ist DUNKLER als die Leiste (#0A0A0A über Schwarz)
                    .fill(Color(hell: 0xDCDFE4, dunkel: 0x000000, deckkraftHell: 1, deckkraftDunkel: 0.65))
                    .overlay {
                        Capsule().strokeBorder(Color(hell: 0xFFFFFF, dunkel: 0xFFFFFF, deckkraftHell: 0.7, deckkraftDunkel: 0), lineWidth: 0.5)
                    }
                    .padding(.vertical, 4)
                    .padding(.horizontal, -5)
                    .matchedGeometryEffect(id: "aktiverReiter", in: raum)
            }
        }
        .contentShape(Capsule())
    }

    @ViewBuilder
    private func symbol(_ reiter: AppReiter) -> some View {
        switch reiter {
        case .start: Leistenschule()
        case .stundenplan: Leistenkalender(tag: Leistensymbole.heutigerTag)
        case .mitteilungen: Leistenumschlag()
        case .profil: Leistenperson()
        }
    }
}

/// Leichtes Eindrücken beim Antippen (wie .tab:active { scale(.92) }).
private struct LeistenKnopfStil: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .scaleEffect(configuration.isPressed ? 0.92 : 1)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

/// Schwebende Kapsel oben mittig (iPad vor iOS 26): nur Text, aktiver Reiter orange auf hellem Feld.
struct KopfTabLeiste: View {
    static let hoehe: CGFloat = 40

    @Binding var auswahl: AppReiter
    let ungelesen: Int
    @Namespace private var raum

    var body: some View {
        HStack(spacing: 2) {
            ForEach(AppReiter.allCases, id: \.self) { reiter in
                Button {
                    withAnimation(.spring(response: 0.32, dampingFraction: 0.82)) {
                        auswahl = reiter
                    }
                } label: {
                    eintrag(reiter)
                }
                .buttonStyle(LeistenKnopfStil())
                .accessibilityLabel(reiter == .mitteilungen && ungelesen > 0 ? "\(reiter.titel), \(ungelesen) ungelesen" : reiter.titel)
                .accessibilityAddTraits(auswahl == reiter ? .isSelected : [])
            }
        }
        .padding(3)
        .frame(height: Self.hoehe)
        .glas(Capsule())
    }

    private func eintrag(_ reiter: AppReiter) -> some View {
        let aktiv = auswahl == reiter
        return HStack(spacing: 5) {
            Text(reiter.titel)
                .font(.system(size: 14.5, weight: .medium))
                .lineLimit(1)
            if reiter == .mitteilungen && ungelesen > 0 {
                Text(ungelesen > 99 ? "99+" : "\(ungelesen)")
                    .font(.system(size: 10.5, weight: .medium))
                    .monospacedDigit()
                    .foregroundStyle(.white)
                    .padding(.horizontal, 4)
                    .frame(minWidth: 16, minHeight: 16)
                    .background(Farben.heute, in: Capsule())
            }
        }
        .foregroundStyle(aktiv ? Farben.akzent : Farben.leisteText)
        .padding(.horizontal, 13)
        .frame(maxHeight: .infinity)
        .background {
            if aktiv {
                Capsule()
                    .fill(Farben.reiterAktiv)
                    .matchedGeometryEffect(id: "aktiverKopfReiter", in: raum)
            }
        }
        .contentShape(Capsule())
    }
}
