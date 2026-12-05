import StoreKit
import SwiftUI
import UIKit

/// Unterseiten des Profils.
enum Profilseite: Hashable {
    case kontaktdaten
    case passwort
    case benachrichtigungen
    case neues
    case ueber
}

/// Profil nach Vorlage: großer Titel (Name bzw. Kürzel), Kontokarte mit Konto-Wechsel, Gruppen Kontaktdaten/Passwort,
/// Benachrichtigungen, Neues/Bewerten/Über und Abmelden. Auf dem iPad mittig, höchstens 736 pt breit.
struct ProfilView: View {
    @EnvironmentObject var zustand: AppZustand
    @State private var profil: Profil? = nil
    @State private var fehler: String? = nil
    @State private var bestaetigen = false
    /// Geöffnete Unterseiten (Startargument „-uiAnsicht passwort“ öffnet darüber „Passwort ändern“)
    @State private var pfad: [Profilseite] = []
    @Environment(\.requestReview) private var bewertungAnfragen

    private var login: String { profil?.login ?? zustand.benutzer?.login ?? "" }

    private var name: String {
        if let p = profil, !p.anzeigename.isEmpty { return p.anzeigename }
        return zustand.benutzer?.name ?? login
    }

    /// Großer Titel: Kürzel bzw. eigener Plan, sonst der Anmeldename.
    private var grosserTitel: String {
        let element = profil?.element ?? zustand.benutzer?.element ?? ""
        return element.isEmpty ? login : element
    }

    private var rolle: String {
        let r = zustand.benutzer?.rollenname ?? ""
        return r.isEmpty ? (profil?.rolle ?? "") : r
    }

    /// Großer Titel wie in der Vorlage: Schüler*innen und Eltern mit vollem Namen, Lehrkräfte mit Kürzel bzw. Plan.
    private var titel: String {
        if zustand.istFamilie, !name.isEmpty { return name }
        return grosserTitel
    }

    var body: some View {
        NavigationStack(path: $pfad) {
            ScrollView {
                // Vorlage (Dunkelmodus, 3 px/pt): Titel 34 pt fett (#BFC8CF), Versalhöhe 21 pt unter der Leiste; Karten 16 pt vom
                // Rand mit 24 pt Ecken, 32 pt auseinander; Zeilen 52 pt hoch
                VStack(alignment: .leading, spacing: 32) {
                    Text(titel)
                        .font(.system(size: 34, weight: .bold))
                        .foregroundStyle(Farben.titelGrau)
                        .lineLimit(1)
                        .minimumScaleFactor(0.5)
                        .padding(.top, 3)
                        .padding(.bottom, -7)
                        .accessibilityAddTraits(.isHeader)

                    if let fehler {
                        Fehlerhinweis(text: fehler)
                    }

                    kontokarte

                    Profilgruppe {
                        NavigationLink(value: Profilseite.kontaktdaten) {
                            Profilzeile(symbol: .kontaktdaten, titel: "Kontaktdaten")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                        Profiltrenner()
                        NavigationLink(value: Profilseite.passwort) {
                            Profilzeile(symbol: .passwort, titel: "Passwort ändern")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                    }

                    Profilgruppe {
                        NavigationLink(value: Profilseite.benachrichtigungen) {
                            Profilzeile(symbol: .glocke, titel: "Benachrichtigungen")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                    }

                    Profilgruppe {
                        NavigationLink(value: Profilseite.neues) {
                            Profilzeile(symbol: .megafon, titel: "Was gibt es Neues")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                        Profiltrenner()
                        Button {
                            bewerten()
                        } label: {
                            Profilzeile(symbol: .stern, titel: "App bewerten")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                        Profiltrenner()
                        NavigationLink(value: Profilseite.ueber) {
                            Profilzeile(symbol: .info, titel: "Über")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                    }

                    Profilgruppe {
                        Button {
                            bestaetigen = true
                        } label: {
                            Profilzeile(symbol: .abmelden, titel: "Abmelden")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                    }
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 28)
                .zentriert(maxBreite: 736)
            }
            .scrollIndicators(.hidden)
            .background(Farben.grund.ignoresSafeArea())
            .navigationTitle("")
            .navigationBarTitleDisplayMode(.inline)
            .toolbarBackground(.hidden, for: .navigationBar)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) { KontoKnopf() }
            }
            .navigationDestination(for: Profilseite.self) { seite in
                switch seite {
                case .kontaktdaten: KontaktdatenView(profil: profil, name: name)
                case .passwort: PasswortView()
                case .benachrichtigungen: BenachrichtigungenView()
                case .neues: NeuigkeitenView()
                case .ueber: UeberView()
                }
            }
            .refreshable { await laden() }
            .task {
                await laden()
                if Startsteuerung.ist("passwort"), pfad.isEmpty { pfad = [.passwort] }
            }
            .confirmationDialog("Wirklich abmelden?", isPresented: $bestaetigen, titleVisibility: .visible) {
                Button("Abmelden", role: .destructive) {
                    Task { await zustand.abmelden() }
                }
                Button("Abbrechen", role: .cancel) {}
            } message: {
                Text(zustand.konten.count > 1
                     ? "Dieses Konto wird vom Gerät entfernt (ein gemerktes Passwort wird gelöscht); die App wechselt in Ihr nächstes Konto."
                     : "Ein gemerktes Passwort wird vom Gerät entfernt.")
            }
        }
    }

    /// „App bewerten“: Bewertungsdialog des Systems.
    private func bewerten() {
        bewertungAnfragen()
    }

    /// Kontokarte wie in der Vorlage: 85 pt hoch, rundes Bild 44 pt (16 pt vom Rand), daneben der Anmeldename (20 pt) und die
    /// Rolle als graue Kapsel (15 pt, #818F9C mit dunkler Schrift), rechts Auf/Ab-Pfeile; öffnet den Kontowechsel.
    private var kontokarte: some View {
        KontoMenue {
            HStack(spacing: 8) {
                Text(String((name.isEmpty ? login : name).prefix(1)).uppercased())
                    .font(.system(size: 19, weight: .medium))
                    .foregroundStyle(.white)
                    .frame(width: 44, height: 44)
                    .background(Farben.avatar, in: Circle())
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(login)
                        .font(.system(size: 20))
                        .foregroundStyle(Farben.tinte)
                        .lineLimit(1)
                        .minimumScaleFactor(0.7)
                    if !rolle.isEmpty {
                        Text(rolle)
                            .font(.system(size: 15))
                            .foregroundStyle(Profilfarben.plaketteText)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 0.5)
                            .background(Profilfarben.symbol, in: Capsule())
                            .lineLimit(1)
                    }
                }
                Spacer(minLength: 4)
                Image(systemName: "chevron.up.chevron.down")
                    .font(.system(size: 17, weight: .light))
                    .foregroundStyle(Profilfarben.symbol)
                    .padding(.trailing, 8)
            }
            .padding(.leading, 16)
            .padding(.trailing, 16)
            .frame(maxWidth: .infinity, minHeight: 85, alignment: .leading)
            .background(Farben.flaeche, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
            .weicherSchatten()
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    static var version: String {
        let info = Bundle.main.infoDictionary
        let v = info?["CFBundleShortVersionString"] as? String ?? "1.0"
        let b = info?["CFBundleVersion"] as? String ?? "1"
        return "\(v) (\(b))"
    }

    private func laden() async {
        do {
            profil = try await zustand.api.profil()
            fehler = nil
        } catch {
            if let text = zustand.fehlertext(error) { fehler = text }
        }
    }
}

/// Schalter „Mitteilungen bei Planänderungen“ (Profil, nur Lehrkräfte): an = beim Öffnen und im Hintergrund den eigenen
/// Plan prüfen und bei Entfall, Vertretung, Raumänderung, neuer Stunde oder Prüfung eine Mitteilung senden.
struct PlanmitteilungenSchalter: View {
    @EnvironmentObject var zustand: AppZustand
    @AppStorage(Planmitteilungen.schalterSchluessel) private var aktiv = true
    /// Mitteilungen in den iOS-Einstellungen ausgeschaltet
    @State private var verweigert = false
    @Environment(\.scenePhase) private var szene

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Toggle(isOn: $aktiv) {
                HStack(spacing: 13) {
                    Image(systemName: "bell.badge")
                        .font(.system(size: 19, weight: .light))
                        .foregroundStyle(Farben.gedaempft)
                        .frame(width: 28)
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Mitteilungen bei Planänderungen")
                            .font(.system(size: 16))
                            .foregroundStyle(Farben.tinte)
                        Text("Entfall, Vertretung, Raumänderung, neue Stunde oder Prüfung im eigenen Plan")
                            .font(.system(size: 13))
                            .foregroundStyle(Farben.tinte2)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            }
            .tint(Farben.schalter)
            .padding(.horizontal, 16)
            .padding(.vertical, 8)
            .frame(minHeight: 50)
            if aktiv && verweigert {
                Button {
                    if let url = URL(string: UIApplication.openNotificationSettingsURLString) {
                        UIApplication.shared.open(url)
                    }
                } label: {
                    Text("Mitteilungen sind in den iOS-Einstellungen ausgeschaltet. Einstellungen öffnen")
                        .font(.system(size: 13))
                        .foregroundStyle(Farben.akzent)
                        .multilineTextAlignment(.leading)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .buttonStyle(.plain)
                .padding(.leading, 57)
                .padding(.trailing, 16)
                .padding(.bottom, 10)
            }
        }
        .task { verweigert = await Planmitteilungen.verweigert() }
        .onChange(of: szene) { _, neu in
            if neu == .active { Task { verweigert = await Planmitteilungen.verweigert() } }
        }
        .onChange(of: aktiv) { _, neu in
            if neu {
                Task {
                    await zustand.planPruefen()
                    verweigert = await Planmitteilungen.verweigert()
                }
            } else {
                Planmitteilungen.abbestellen()
            }
        }
    }
}

/// Farben des Profils nach Vorlage (dunkel nachgemessen): Symbole und Pfeile #818F9C, Linien #3D3D41.
enum Profilfarben {
    static let symbol = Color(hell: 0x6B7A85, dunkel: 0x818F9C)
    static let plaketteText = Color(hell: 0xFFFFFF, dunkel: 0x10171D)
    static let linie = Color(hell: 0xE4E7EA, dunkel: 0x3D3D41)
}

/// Gruppe des Profils: dunkle Fläche mit 24 pt Ecken.
struct Profilgruppe<Inhalt: View>: View {
    @ViewBuilder let inhalt: () -> Inhalt

    var body: some View {
        VStack(spacing: 0) {
            inhalt()
        }
        .clipShape(RoundedRectangle(cornerRadius: 24, style: .continuous))
        .background(Farben.flaeche, in: RoundedRectangle(cornerRadius: 24, style: .continuous))
        .weicherSchatten()
    }
}

/// Zeile des Profils (Vorlage): 52 pt hoch, Liniensymbol 24 pt mittig 28 pt vom Rand, Text 17 pt ab 56 pt, Pfeil rechts.
struct Profilzeile: View {
    let symbol: Profilsymbol.Art
    let titel: String

    var body: some View {
        HStack(spacing: 0) {
            Profilsymbol(art: symbol)
                .frame(width: 40)
                .padding(.leading, 8)
                .accessibilityHidden(true)
            Text(titel)
                .font(.system(size: 17))
                .foregroundStyle(Farben.tinte)
                .lineLimit(1)
                .padding(.leading, 8)
            Spacer(minLength: 8)
            Image(systemName: "chevron.right")
                .font(.system(size: 18, weight: .light))
                .foregroundStyle(Profilfarben.symbol)
                .padding(.trailing, 25)
                .accessibilityHidden(true)
        }
        .frame(maxWidth: .infinity, minHeight: 52, alignment: .leading)
        .contentShape(Rectangle())
    }
}

/// Trennlinie im Profil: Haarlinie ab dem Text (56 pt) bis 12 pt vor den rechten Rand.
struct Profiltrenner: View {
    @Environment(\.displayScale) private var skala

    var body: some View {
        Rectangle()
            .fill(Profilfarben.linie)
            .frame(height: 1 / max(skala, 1))
            .padding(.leading, 56)
            .padding(.trailing, 12)
    }
}

/// Seite „Benachrichtigungen“: Mitteilungen bei Planänderungen (Lehrkräfte) und der Weg in die iOS-Einstellungen.
struct BenachrichtigungenView: View {
    @EnvironmentObject var zustand: AppZustand

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 32) {
                if zustand.darfPlanmitteilungen {
                    Profilgruppe {
                        PlanmitteilungenSchalter()
                    }
                }
                VStack(alignment: .leading, spacing: 8) {
                    Profilgruppe {
                        Button {
                            if let url = URL(string: UIApplication.openNotificationSettingsURLString) {
                                UIApplication.shared.open(url)
                            }
                        } label: {
                            Profilzeile(symbol: .zahnrad, titel: "Mitteilungen in den Einstellungen")
                        }
                        .buttonStyle(ZeilenKnopfStil())
                    }
                    Text("Ob und wie die App Mitteilungen zeigt, legen Sie in den Einstellungen von iOS fest.")
                        .font(.system(size: 13))
                        .foregroundStyle(Farben.gedaempft)
                        .padding(.horizontal, 16)
                }
            }
            .padding(.horizontal, 16)
            .padding(.top, 16)
            .padding(.bottom, 28)
            .zentriert(maxBreite: 736)
        }
        .scrollIndicators(.hidden)
        .background(Farben.grund.ignoresSafeArea())
        .navigationTitle("Benachrichtigungen")
        .navigationBarTitleDisplayMode(.inline)
    }
}

/// Liniensymbole der Profilzeilen (eigene Zeichnung im Stil der Vorlage): Feld 24 × 24 pt, Strich 1,5 pt mit runden
/// Enden, Farbe wie die Pfeile der Zeilen. Gemessen in der Vorlage: Symbole 24 pt breit (Glocke und Schloss 18 pt),
/// 19 bis 23 pt hoch, mittig 28 pt vom Kartenrand.
struct Profilsymbol: View {
    enum Art {
        case kontaktdaten, passwort, glocke, megafon, stern, info, abmelden, zahnrad
    }

    let art: Art
    static let strich: CGFloat = 1.5

    var body: some View {
        ZStack {
            Profilsymbolform(art: art)
                .stroke(Profilfarben.symbol, style: StrokeStyle(lineWidth: Self.strich, lineCap: .round, lineJoin: .round))
            Profilsymbolpunkte(art: art)
                .fill(Profilfarben.symbol)
        }
        .frame(width: 24, height: 24)
        .accessibilityHidden(true)
    }
}

/// Linien eines Profilsymbols im 24-pt-Feld (Ursprung oben links).
struct Profilsymbolform: Shape {
    let art: Profilsymbol.Art

    func path(in rect: CGRect) -> Path {
        let f = min(rect.width, rect.height) / 24
        var p = Path()
        func pt(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: rect.minX + x * f, y: rect.minY + y * f) }
        func linie(_ punkte: [(CGFloat, CGFloat)]) {
            guard let a = punkte.first else { return }
            p.move(to: pt(a.0, a.1))
            for q in punkte.dropFirst() { p.addLine(to: pt(q.0, q.1)) }
        }
        func bogen(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat, _ von: Double, _ bis: Double, _ uhr: Bool) {
            p.addArc(center: pt(x, y), radius: r * f, startAngle: .degrees(von), endAngle: .degrees(bis), clockwise: uhr)
        }
        switch art {
        case .kontaktdaten:
            // Fenster mit Titelleiste, rechts unten offen für die Person
            linie([(21.4, 7.3), (21.4, 2.7)])
            bogen(19.4, 2.7, 2, 0, -90, true)
            p.addLine(to: pt(3.2, 0.7))
            bogen(3.2, 2.7, 2, -90, 180, true)
            p.addLine(to: pt(1.2, 17.4))
            bogen(3.2, 17.4, 2, 180, 90, true)
            p.addLine(to: pt(9.7, 19.4))
            linie([(1.2, 3.9), (21.4, 3.9)])
            // Listenzeilen
            for y: CGFloat in [9.0, 11.8, 14.6] {
                linie([(4.1, y), (4.3, y)])
                linie([(7.4, y), (y == 9 ? 14.6 : 13.2, y)])
            }
            // Person
            p.addEllipse(in: CGRect(origin: pt(18.4 - 2.1, 11.6 - 2.1), size: CGSize(width: 4.2 * f, height: 4.2 * f)))
            p.move(to: pt(13.5, 22.1))
            p.addLine(to: pt(13.5, 20.6))
            p.addQuadCurve(to: pt(18.4, 16.4), control: pt(13.5, 16.4))
            p.addQuadCurve(to: pt(23.3, 20.6), control: pt(23.3, 16.4))
            p.addLine(to: pt(23.3, 22.1))
            p.closeSubpath()
        case .passwort:
            // Bügel
            linie([(6.6, 9.6), (6.6, 5.2)])
            bogen(11.65, 5.2, 5.05, 180, 0, false)
            p.addLine(to: pt(16.7, 9.6))
            // Körper, rechts unten offen für die Pfeile
            linie([(19.4, 12.4), (19.4, 11.6)])
            bogen(17.4, 11.6, 2, 0, -90, true)
            p.addLine(to: pt(5.8, 9.6))
            bogen(5.8, 11.6, 2, -90, 180, true)
            p.addLine(to: pt(3.8, 20.1))
            bogen(5.8, 20.1, 2, 180, 90, true)
            p.addLine(to: pt(8.2, 22.1))
            // Pfeil nach unten und nach oben
            linie([(11.4, 13.6), (11.4, 22.3)])
            linie([(9.2, 20.1), (11.4, 22.3), (13.6, 20.1)])
            linie([(17.6, 22.3), (17.6, 13.6)])
            linie([(15.4, 15.8), (17.6, 13.6), (19.8, 15.8)])
        case .glocke:
            // Nach Vorlage vermessen: Glocke 18 × 20 pt mit Klöppel; Kuppel als Halbkreis (Radius 6,8), Flanken leicht
            // schräg, unten kurz ausgestellt bis zur Bodenlinie; Klöppel als eigener Halbkreis darunter.
            p.move(to: pt(3.75, 18.04))
            p.addQuadCurve(to: pt(4.25, 16.75), control: pt(3.95, 17.6))
            p.addLine(to: pt(5.2, 10.37))
            bogen(12, 10.37, 6.8, 180, 0, false)
            p.addLine(to: pt(19.75, 16.75))
            p.addQuadCurve(to: pt(20.25, 18.04), control: pt(20.05, 17.6))
            p.closeSubpath()
            p.move(to: pt(13.83, 20.44))
            bogen(12, 20.44, 1.83, 0, 180, false)
        case .megafon:
            // Nach Vorlage vermessen: Schallbecher öffnet sich nach rechts bis zum senkrechten Rand (16,5 pt hoch),
            // Kanten leicht durchhängend, links runder Abschluss; innen der Steg, der unten als Griff schräg ausläuft;
            // rechts daneben ein kurzer Schallstrich.
            linie([(20.0, 4.5), (20.0, 21.0)])
            linie([(23.2, 11.45), (23.2, 14.05)])
            p.move(to: pt(20.0, 4.5))
            p.addQuadCurve(to: pt(4.3, 8.9), control: pt(10.3, 10.5))
            p.addCurve(to: pt(0.9, 12.75), control1: pt(2.53, 8.9), control2: pt(0.9, 10.63))
            p.addCurve(to: pt(4.3, 16.6), control1: pt(0.9, 14.87), control2: pt(2.53, 16.6))
            p.addQuadCurve(to: pt(20.0, 21.0), control: pt(10.3, 15.0))
            linie([(6.97, 9.45), (6.97, 16.75)])
            p.addQuadCurve(to: pt(8.9, 21.75), control: pt(7.2, 19.75))
        case .stern:
            p.addRoundedRect(in: CGRect(origin: pt(1.0, 0.1), size: CGSize(width: 21.8 * f, height: 22.4 * f)),
                             cornerSize: CGSize(width: 3.4 * f, height: 3.4 * f), style: .continuous)
            var ecken: [CGPoint] = []
            for i in 0..<10 {
                let r: CGFloat = i % 2 == 0 ? 6.0 : 2.9
                let w = (-90 + Double(i) * 36) * .pi / 180
                ecken.append(pt(11.9 + r * CGFloat(cos(w)), 11.6 + r * CGFloat(sin(w))))
            }
            p.move(to: ecken[0])
            for e in ecken.dropFirst() { p.addLine(to: e) }
            p.closeSubpath()
        case .info:
            p.addEllipse(in: CGRect(origin: pt(11.9 - 11.2, 11.0 - 11.2), size: CGSize(width: 22.4 * f, height: 22.4 * f)))
            linie([(9.8, 9.0), (11.9, 9.0), (11.9, 16.6)])
            linie([(9.8, 16.6), (14.0, 16.6)])
        case .abmelden:
            // Tür (leicht perspektivisch), Rahmen rechts mit Pfeil nach außen
            linie([(1.0, 2.4), (11.9, 0.6), (11.9, 23.4), (1.0, 21.4)])
            p.closeSubpath()
            linie([(14.7, 4.0), (17.0, 4.0)])
            bogen(17.0, 5.6, 1.6, -90, 0, false)
            p.addLine(to: pt(18.6, 7.6))
            linie([(18.6, 16.4), (18.6, 18.0)])
            bogen(17.0, 18.0, 1.6, 0, 90, false)
            p.addLine(to: pt(14.7, 19.6))
            linie([(14.7, 11.8), (23.4, 11.8)])
            linie([(21.2, 9.6), (23.4, 11.8), (21.2, 14.0)])
        case .zahnrad:
            // Zahnrad mit acht Zähnen und Achse
            var umriss: [CGPoint] = []
            for i in 0..<8 {
                let mitte = Double(i) * 45 - 90
                for (versatz, r) in [(-15.0, 7.6), (-9.0, 10.4), (9.0, 10.4), (15.0, 7.6)] as [(Double, CGFloat)] {
                    let w = (mitte + versatz) * .pi / 180
                    umriss.append(pt(12 + r * CGFloat(cos(w)), 12 + r * CGFloat(sin(w))))
                }
            }
            p.move(to: umriss[0])
            for e in umriss.dropFirst() { p.addLine(to: e) }
            p.closeSubpath()
            p.addEllipse(in: CGRect(origin: pt(12 - 3.2, 12 - 3.2), size: CGSize(width: 6.4 * f, height: 6.4 * f)))
        }
        return p
    }
}

/// Gefüllte Punkte eines Profilsymbols (i-Punkt, Türknauf).
struct Profilsymbolpunkte: Shape {
    let art: Profilsymbol.Art

    func path(in rect: CGRect) -> Path {
        let f = min(rect.width, rect.height) / 24
        var p = Path()
        func punkt(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat) {
            p.addEllipse(in: CGRect(x: rect.minX + (x - r) * f, y: rect.minY + (y - r) * f, width: 2 * r * f, height: 2 * r * f))
        }
        switch art {
        case .info: punkt(11.9, 5.6, 1.15)
        case .abmelden: punkt(6.9, 11.8, 0.95)
        default: break
        }
        return p
    }
}
