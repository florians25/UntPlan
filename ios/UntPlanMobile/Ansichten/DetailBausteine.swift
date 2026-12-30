import SwiftUI
import UIKit

// MARK: - Wisch-Geste zum Zurückgehen

/// Bei verborgener Navigationsleiste (Detail-Unterseiten, Planauswahl) schaltet UIKit die Rand-Wischgeste zum Zurückgehen ab.
/// Mit eigenem Delegate bleibt sie aktiv – aber nur, wenn es eine Seite zum Zurückgehen gibt.
extension UINavigationController: @retroactive UIGestureRecognizerDelegate {
    override open func viewDidLoad() {
        super.viewDidLoad()
        interactivePopGestureRecognizer?.delegate = self
    }

    public func gestureRecognizerShouldBegin(_ gestureRecognizer: UIGestureRecognizer) -> Bool {
        guard gestureRecognizer === interactivePopGestureRecognizer else { return true }
        return viewControllers.count > 1
    }
}

// MARK: - Blatt der Stundendetails

/// Systemblatt mit fester Größe auf dem iPad (iOS 18): unabhängig vom Inhalt und von der Tastatur.
@available(iOS 18.0, *)
struct FestesDetailblatt: PresentationSizing {
    let breite: CGFloat
    let hoehe: CGFloat

    func proposedSize(for root: PresentationSizingRoot, context: PresentationSizingContext) -> ProposedViewSize {
        ProposedViewSize(width: breite, height: hoehe)
    }
}

/// Feste Maße des Detailblatts auf dem iPad (wie in der Vorlage: mittig über dem Plan, breiter als ein Formblatt).
enum Detailblatt {
    /// iPad wie das Originalfenster (Vorlage iPad 13", 1,464 px/pt): 575 × 645 pt, mittig – auf kleinen iPads mit Luft zum Rand
    @MainActor
    static var breite: CGFloat { min(575, UIScreen.main.bounds.width - 40) }
    @MainActor
    static var hoehe: CGFloat { min(645, UIScreen.main.bounds.height - 60) }
    /// iPhone: volle Breite, 85 % der Höhe (Planauswahl, Formulare, Info …; nicht bis ganz oben)
    static let iPhoneAnteil: CGFloat = 0.85
    /// iPhone: Stunden- und Aufsichtsdetails randlos über die volle Breite, 90 % der Bildschirmhöhe
    static let iPhoneDetailAnteil: CGFloat = 0.90
    /// Ecken auf dem iPad (Vorlage: Kreisbogen mit ≈ 45 px = 31 pt)
    static let radius: CGFloat = 31
    /// iPhone: Ecken des randlosen Blatts (Vorlage aeaa377f: Radius ≈ 37,4 pt bei 3 px/pt)
    static let iPhoneRadius: CGFloat = 38
    /// iPhone: ein über einem Blatt geöffnetes Blatt beginnt so viel tiefer (Vorlage 555deb0d: 72 statt 62 pt)
    static let stapelVersatz: CGFloat = 10

    /// Höhe aller Systemblätter auf dem iPhone: volle Höhe wie im Original (Oberkante direkt unter der Statusleiste).
    /// Auf dem iPad (Formblatt) ignoriert das System die Stufe.
    static var iPhoneStufen: Set<PresentationDetent> { [.large] }
}

/// Tastatur schließen (Fokus abgeben) – z. B. beim Schließen eines Blatts, damit keine Einrückung hängen bleibt.
enum Tastatur {
    @MainActor
    static func schliessen() {
        UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
    }
}

extension View {
    /// Blatt auf dem iPhone in voller Höhe (Planauswahl, Formulare, Info …); auf dem iPad bleibt das Formblatt.
    func iPhoneBlatt() -> some View {
        presentationDetents(Detailblatt.iPhoneStufen)
    }

    /// Stundendetails als weißes Blatt mit großen Ecken: auf dem iPad fest 575 × 645 pt mittig (die Größe bleibt beim
    /// Wechsel in Unterseiten und beim Ein-/Ausblenden der Tastatur gleich). Auf dem iPhone zeigt `detailPraesentation`
    /// stattdessen das randlose 90-%-Blatt (`Randblatt`); der Zweig für schmale Breiten bleibt als Rückfall.
    /// Die Tastatur verschiebt bzw. staucht das Blatt selbst nicht; Textfelder in Unterseiten weichen ihr innen aus.
    @ViewBuilder
    func detailBlatt(breit: Bool) -> some View {
        if breit {
            if #available(iOS 18.0, *) {
                // Feste Größe des Systemblatts (nicht aus dem Inhalt ermittelt): sonst wuchs das Blatt bei Textfeldern
                // (Notizen) auf volle Höhe, der Inhalt stand mittig mit Lücke oben und rutschte mit der Tastatur weg
                self
                    .presentationSizing(FestesDetailblatt(breite: Detailblatt.breite, hoehe: Detailblatt.hoehe))
                    .presentationCornerRadius(Detailblatt.radius)
                    .presentationBackground(Farben.blatt)
            } else {
                // iOS 17: Formblatt des Systems (540 × 620 pt), nur die Ecken angleichen
                self
                    .presentationCornerRadius(Detailblatt.radius)
                    .presentationBackground(Farben.blatt)
            }
        } else {
            self
                .presentationDetents(Detailblatt.iPhoneStufen)
                .presentationDragIndicator(.hidden)
                .presentationContentInteraction(.scrolls)
                .presentationCornerRadius(Detailblatt.radius)
                .presentationBackground(Farben.blatt)
        }
    }

}

// MARK: - Randloses Detailblatt (iPhone)

private struct BlattSchliessenSchluessel: EnvironmentKey {
    static let defaultValue: (@MainActor () -> Void)? = nil
}

private struct RandblattEbeneSchluessel: EnvironmentKey {
    static let defaultValue: Int = 0
}

private struct UnterblattSchluessel: EnvironmentKey {
    static let defaultValue: Bool = false
}

private struct RandblattUntenSchluessel: EnvironmentKey {
    static let defaultValue: CGFloat = 0
}

private struct BlattBewegtSchluessel: EnvironmentKey {
    static let defaultValue: Bool? = nil
}

private struct ElternSchrumpfenSchluessel: EnvironmentKey {
    static let defaultValue: (@MainActor (Bool) -> Void)? = nil
}

extension EnvironmentValues {
    /// Schließt das randlose Detailblatt mit seiner Animation (nil = Systemblatt, dann `dismiss`).
    var blattSchliessen: (@MainActor () -> Void)? {
        get { self[BlattSchliessenSchluessel.self] }
        set { self[BlattSchliessenSchluessel.self] = newValue }
    }

    /// Fährt das randlose Blatt gerade ein oder aus? (nil = kein randloses Blatt.) Die Stundendetails zeigen dann
    /// wie im Original nur das leichte Ladebild, damit Öffnen und Schließen flüssig laufen.
    var blattBewegt: Bool? {
        get { self[BlattBewegtSchluessel.self] }
        set { self[BlattBewegtSchluessel.self] = newValue }
    }

    /// Wie viele randlose Blätter schon offen sind (0 = das erste Blatt über dem Plan).
    var randblattEbene: Int {
        get { self[RandblattEbeneSchluessel.self] }
        set { self[RandblattEbeneSchluessel.self] = newValue }
    }

    /// Meldet dem darunterliegenden randlosen Blatt, dass darüber ein weiteres Blatt offen ist (es schrumpft dann leicht).
    var elternSchrumpfen: (@MainActor (Bool) -> Void)? {
        get { self[ElternSchrumpfenSchluessel.self] }
        set { self[ElternSchrumpfenSchluessel.self] = newValue }
    }

    /// Unterer Sicherheitsbereich unter einem randlosen Blatt (Home-Indikator bzw. Tastatur); 0 außerhalb.
    var randblattUnten: CGFloat {
        get { self[RandblattUntenSchluessel.self] }
        set { self[RandblattUntenSchluessel.self] = newValue }
    }

    /// Wurzel eines über den Stundendetails geöffneten Unterblatts (Lehrstoff, Hausaufgaben …): X statt Zurück,
    /// schließt das Unterblatt mit seiner Animation.
    var unterblatt: Bool {
        get { self[UnterblattSchluessel.self] }
        set { self[UnterblattSchluessel.self] = newValue }
    }
}

extension View {
    /// Stunden- bzw. Aufsichtsdetails zeigen: auf dem iPad als festes Formblatt (`detailBlatt`), auf dem iPhone als
    /// randloses Blatt über die volle Breite und 90 % der Höhe. Die Systemblätter von iOS 26 schweben bei Teilhöhen mit
    /// Abstand zum Rand – deshalb zeichnet das iPhone-Blatt sich selbst (auf allen iOS-Versionen gleich).
    /// `art`: auf dem iPad das feste Detailblatt (575 × 645 pt) oder ein Formblatt des Systems (Formulare, Auswahl …);
    /// auf dem iPhone sehen beide gleich aus (Randblatt).
    func detailPraesentation<Item: Identifiable, Blatt: View>(item: Binding<Item?>, breit: Bool, art: Blattart = .detail,
                                                              @ViewBuilder blatt: @escaping (Item) -> Blatt) -> some View {
        modifier(DetailPraesentation(item: item, breit: breit, art: art, blatt: blatt))
    }

    /// Wie `detailPraesentation`, aber mit einem Schalter (Planauswahl, Info, Hilfe, Formulare, Kontenauswahl …): auf dem
    /// iPhone dasselbe randlose 90-%-Blatt wie die Stundendetails, auf dem iPad je nach `art`.
    func blattPraesentation<Blatt: View>(isPresented: Binding<Bool>, breit: Bool, art: Blattart = .formular,
                                         @ViewBuilder blatt: @escaping () -> Blatt) -> some View {
        detailPraesentation(item: Binding<Blattschalter?>(get: { isPresented.wrappedValue ? Blattschalter() : nil },
                                                          set: { isPresented.wrappedValue = $0 != nil }),
                            breit: breit, art: art) { _ in
            blatt()
        }
    }

    /// Auf dem iPad: festes Detailblatt bzw. Formblatt des Systems (mit gleichen Ecken und Hintergrund).
    @ViewBuilder
    func iPadBlatt(_ art: Blattart) -> some View {
        switch art {
        case .detail:
            detailBlatt(breit: true)
        case .formular:
            if #available(iOS 18.0, *) {
                self
                    .presentationSizing(.form)
                    .presentationCornerRadius(Detailblatt.radius)
                    .presentationBackground(Farben.blatt)
            } else {
                self
                    .presentationCornerRadius(Detailblatt.radius)
                    .presentationBackground(Farben.blatt)
            }
        }
    }
}

/// Größe eines Blatts auf dem iPad (auf dem iPhone sind alle Blätter gleich: randlos, volle Breite, 90 % hoch).
enum Blattart {
    /// Festes Detailblatt 575 × 645 pt (Stunden-, Aufsichtsdetails, Sprechtag, Planauswahl)
    case detail
    /// Formblatt des Systems (Planauswahl, Info, Formulare, Kontenauswahl …)
    case formular
}

/// Platzhalter-Element für Blätter, die über einen Schalter (Bool) gezeigt werden.
struct Blattschalter: Identifiable {
    var id: Int { 0 }
}

/// Gerät: iPad (auch innerhalb eines Formblatts, wo die Größenklasse kompakt meldet).
enum Geraet {
    @MainActor
    static var istPad: Bool { UIDevice.current.userInterfaceIdiom == .pad }
}

private struct DetailPraesentation<Item: Identifiable, Blatt: View>: ViewModifier {
    @Binding var item: Item?
    let breit: Bool
    let art: Blattart
    let blatt: (Item) -> Blatt
    /// Auf dem iPhone gezeigtes Element: ohne Systemanimation präsentiert, das Blatt fährt selbst ein und aus.
    @State private var randElement: Item? = nil

    func body(content: Content) -> some View {
        content
            .sheet(item: Binding(get: { breit ? item : nil }, set: { item = $0 })) { element in
                blatt(element)
                    // Systemblatt: ein äußeres Randblatt darf hier nicht mitgeschlossen werden
                    .environment(\.blattSchliessen, nil)
                    .iPadBlatt(art)
            }
            .fullScreenCover(item: Binding(get: { randElement }, set: { neu in
                randElement = neu
                if neu == nil { item = nil }
            })) { element in
                Randblatt(schliessen: { item = nil }) {
                    blatt(element)
                }
                .presentationBackground(.clear)
            }
            .onChange(of: item?.id) { _, _ in abgleichen() }
            .onChange(of: breit) { _, _ in abgleichen() }
            .onAppear { abgleichen() }
    }

    /// Blatt auf dem iPhone ohne die Einblendung des Vollbilds zeigen bzw. entfernen.
    private func abgleichen() {
        let neu = breit ? nil : item
        guard neu?.id != randElement?.id else { return }
        var transaktion = Transaction()
        transaktion.disablesAnimations = true
        withTransaction(transaktion) { randElement = neu }
    }
}

/// Randloses Blatt (iPhone): volle Breite ohne seitlichen Abstand, 90 % der Bildschirmhöhe, oben große Ecken; dahinter
/// ein abgedunkelter Plan (Antippen schließt). Am Kopf nach unten ziehen schließt ebenfalls. Bei eingeblendeter Tastatur
/// bleibt die Oberkante stehen und das Blatt endet über der Tastatur (Textfelder bleiben sichtbar).
struct Randblatt<Inhalt: View>: View {
    let schliessen: () -> Void
    @ViewBuilder let inhalt: () -> Inhalt
    @Environment(\.randblattEbene) private var ebene
    @Environment(\.elternSchrumpfen) private var elternSchrumpfen
    @State private var sichtbar = false
    /// Darüber ist ein weiteres Blatt offen: dieses Blatt schrumpft (Vorlage 555deb0d: ≈ 0,97, Oberkante bleibt bei 62 pt
    /// und schaut 10 pt über dem neuen Blatt hervor)
    @State private var kindOffen = false

    /// Größe des Blatts, solange darüber ein weiteres Blatt offen ist.
    static var geschrumpft: CGFloat { 0.97 }
    @State private var zug: CGFloat = 0
    @State private var schliesst = false
    /// Ein- bzw. Ausfahren läuft (Inhalt zeigt währenddessen nur das Ladebild)
    @State private var bewegt = true

    /// Höhe des Bereichs oben, an dem sich das Blatt nach unten ziehen lässt (Kopf mit X, Titel und ⋮).
    private let griffHoehe: CGFloat = 72

    var body: some View {
        GeometryReader { geo in
            let gesamt = geo.size.height + geo.safeAreaInsets.top + geo.safeAreaInsets.bottom
            // Wie im Original (Vorlagen aeaa377f/06697de1): Oberkante direkt unter der Statusleiste (62 pt auf dem
            // iPhone 16 Pro), ein darüber geöffnetes Blatt (Lehrstoff …) 10 pt tiefer; unten bis zum Bildschirmrand
            let oben = geo.safeAreaInsets.top + CGFloat(min(ebene, 3)) * Detailblatt.stapelVersatz
            let blattHoehe = max(gesamt - oben, 200)
            // Unten endet der Inhalt am sicheren Bereich (bzw. an der Tastatur)
            let innenHoehe = max(geo.size.height + geo.safeAreaInsets.top - oben, 120)
            ZStack(alignment: .bottom) {
                // Abdunkelung: erstes Blatt 20 % Schwarz (Vorlage: Weiß → #cccccc), weitere Blätter 12 %
                Color.black
                    .opacity(sichtbar ? (ebene == 0 ? 0.2 : 0.12) * Double(1 - min(zug / max(blattHoehe, 1), 1)) : 0)
                    .ignoresSafeArea()
                    .contentShape(Rectangle())
                    .onTapGesture { zuklappen(blattHoehe) }
                    .accessibilityHidden(true)
                inhalt()
                    .environment(\.blattSchliessen, { zuklappen(blattHoehe) })
                    .environment(\.randblattEbene, ebene + 1)
                    .environment(\.blattBewegt, bewegt)
                    .environment(\.elternSchrumpfen, { offen in
                        withAnimation(.spring(response: 0.36, dampingFraction: 0.92)) { kindOffen = offen }
                    })
                    .frame(maxWidth: .infinity)
                    .environment(\.randblattUnten, geo.safeAreaInsets.bottom)
                    .frame(height: innenHoehe, alignment: .top)
                    // Inhalt als geschlossene Einheit: Kopf, Ladebild und Liste übernehmen die Einfahr-Animation nicht für ihre
                    // eigene Lage (sonst hingen Balken kurz fest bzw. zuckten) – es bewegt sich nur das Blatt als Ganzes
                    .geometryGroup()
                    // Die Einfahr-Animation gilt nur dem Blatt (Versatz außen), nie dem Inhalt: was sich im selben Durchlauf
                    // im Inneren ändert (Umgebung, Ladezustand), springt nicht animiert mit
                    .transaction(value: sichtbar) { $0.animation = nil }
                    // Oben die runden Ecken; unten darf Inhalt bis an den Bildschirmrand reichen (Suchfeld der Planauswahl
                    // liegt wie im Original im Bereich über dem Home-Indikator)
                    .mask {
                        UnevenRoundedRectangle(topLeadingRadius: Detailblatt.iPhoneRadius, bottomLeadingRadius: 0,
                                               bottomTrailingRadius: 0, topTrailingRadius: Detailblatt.iPhoneRadius,
                                               style: .continuous)
                            .padding(.bottom, -max(geo.safeAreaInsets.bottom, 0))
                    }
                    .background(alignment: .top) {
                        UnevenRoundedRectangle(topLeadingRadius: Detailblatt.iPhoneRadius, bottomLeadingRadius: 0,
                                               bottomTrailingRadius: 0, topTrailingRadius: Detailblatt.iPhoneRadius,
                                               style: .continuous)
                            .fill(Farben.blatt)
                            .ignoresSafeArea(edges: .bottom)
                            // Schatten über der Oberkante als Verlauf statt weichgezeichnetem Schatten der ganzen Fläche:
                            // sieht gleich aus, kostet beim Ein- und Ausfahren aber keine Weichzeichnung je Bild (ruckelfrei)
                            .background(alignment: .top) {
                                LinearGradient(colors: [.black.opacity(0), .black.opacity(0.10)], startPoint: .top, endPoint: .bottom)
                                    .frame(height: 12)
                                    .padding(.horizontal, Detailblatt.iPhoneRadius * 0.45)
                                    .offset(y: -11)
                                    .allowsHitTesting(false)
                            }
                    }
                    .simultaneousGesture(ziehen(blattHoehe, kopfUnten: geo.size.height - innenHoehe + griffHoehe))
                    .scaleEffect(kindOffen ? Self.geschrumpft : 1, anchor: .top)
                    .offset(y: sichtbar ? zug : blattHoehe + 60)
                    .accessibilityAction(.escape) { zuklappen(blattHoehe) }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottom)
            .coordinateSpace(NamedCoordinateSpace.named(Self.raum))
        }
        .onAppear {
            // Erst nach dem ersten Layout einfahren (nächster Durchlauf der Hauptschleife): Aufbau von Vollbild und Ladebild
            // fällt so nicht in die ersten Bilder der Animation – das Blatt startet ohnehin unsichtbar unter dem Rand
            DispatchQueue.main.async {
                withAnimation(.spring(response: 0.36, dampingFraction: 0.92)) { sichtbar = true } completion: {
                    // Ladebild → Inhalt hart (ohne geerbte Animation)
                    guard !schliesst else { return }
                    var still = Transaction()
                    still.disablesAnimations = true
                    withTransaction(still) { bewegt = false }
                }
                // Ein darunterliegendes Blatt schrumpft mit
                elternSchrumpfen?(true)
            }
        }
        // Auch wenn das Blatt ohne eigene Animation verschwindet: das darunterliegende Blatt wieder in voller Größe
        .onDisappear { elternSchrumpfen?(false) }
    }

    private static var raum: String { "randblatt" }

    /// Nach unten ziehen am Kopf des Blatts (nicht in der Liste, die selbst rollt). Gemessen im festen Koordinatenraum
    /// des Vollbilds, damit das mitwandernde Blatt die Strecke nicht verfälscht.
    private func ziehen(_ hoehe: CGFloat, kopfUnten: CGFloat) -> some Gesture {
        DragGesture(minimumDistance: 10, coordinateSpace: NamedCoordinateSpace.named(Self.raum))
            .onChanged { wert in
                guard !schliesst, wert.startLocation.y <= kopfUnten else { return }
                zug = max(0, wert.translation.height)
            }
            .onEnded { wert in
                guard !schliesst, wert.startLocation.y <= kopfUnten else { return }
                let weit = wert.translation.height > hoehe * 0.25
                let schnell = wert.predictedEndTranslation.height > hoehe * 0.45
                if weit || schnell {
                    zuklappen(hoehe)
                } else {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.9)) { zug = 0 }
                }
            }
    }

    /// Blatt ausfahren, danach die Präsentation ohne weitere Animation beenden.
    private func zuklappen(_ hoehe: CGFloat) {
        guard !schliesst else { return }
        schliesst = true
        // Vor dem Ausfahren auf das leichte Ladebild wechseln (ohne Überblenden)
        var still = Transaction()
        still.disablesAnimations = true
        withTransaction(still) { bewegt = true }
        Tastatur.schliessen()
        elternSchrumpfen?(false)
        withAnimation(.easeIn(duration: 0.22)) {
            sichtbar = false
            zug = 0
        } completion: {
            schliessen()
        }
    }
}

// MARK: - Maße der Stundendetails (Original 117/118, iPhone)

/// Maße nach den Vorlagen in voller Auflösung (aeaa377f hell, 06697de1/167f94e6 dunkel; 3 px/pt).
enum Detailmass {
    /// Linker Rand des Kopfblocks (Glyphen ab 16,3–17,7 pt)
    static let rand: CGFloat = 16
    /// Linker Rand der Symbole in der Liste (24-pt-Feld ab 18 pt)
    static let zeilenRand: CGFloat = 18
    /// Zeilenhöhe im Kopfblock (Abstand der Zeilenmitten 32 pt)
    static let zeile: CGFloat = 32
    /// „Klasse | Gruppe“ und Fach (Versalhöhe 14,33 pt)
    static let gross: CGFloat = 20.3
    /// Raum und Lehrkraft (Versalhöhe 11,33 pt)
    static let klein: CGFloat = 16
    /// Durchmesser der runden Glasknöpfe im Kopf
    static let knopf: CGFloat = 44

    /// „07:45“ → „7:45“ (ohne führende Null wie im Original).
    static func uhrzeit(_ text: String) -> String {
        text.count == 5 && text.hasPrefix("0") ? String(text.dropFirst()) : text
    }
}

// MARK: - Kopf des Blatts

/// Runder Glasknopf (44 pt) im Kopf des Blatts: X, Zurück, ⋮ …
/// Ab iOS 26 echtes Liquid Glass (interaktiv), davor ein Milchglas-Kreis mit feinem Rand und weichem Schatten.
struct Rundknopf: View {
    let symbol: String
    var gewicht: Font.Weight = .light
    var groesse: CGFloat = 16
    var drehung: Double = 0

    /// Farbe des Zeichens (Vorlage: hell #7f8d9a, dunkel #8e9caa)
    var farbe: Color = Farben.knopfSymbol

    /// SF-Symbolnamen, für die ein Tabler-Symbol gezeichnet wird
    static let tabler = ["xmark": "TablerX", "chevron.left": "TablerZurueck", "plus": "TablerPlus"]

    var body: some View {
        glas(
            zeichen
                .foregroundStyle(farbe)
                .frame(width: Detailmass.knopf, height: Detailmass.knopf)
        )
        .contentShape(Circle())
    }

    @ViewBuilder
    private var zeichen: some View {
        if symbol == "ellipsis" && drehung == 90 {
            // ⋮ wie in der Vorlage: drei Punkte Ø 4 pt, 8 pt von Mitte zu Mitte (zusammen 20 pt hoch)
            VStack(spacing: 4) {
                Circle().frame(width: 4, height: 4)
                Circle().frame(width: 4, height: 4)
                Circle().frame(width: 4, height: 4)
            }
        } else if let tabler = Self.tabler[symbol] {
            // Tabler-Symbole in der Größe der Vorlage (X 17,33 pt, Zurück 10,67 × 20,67 pt, Plus 18,67 pt)
            Tablersymbol(name: tabler)
        } else {
            Image(systemName: symbol)
                .font(.system(size: groesse, weight: gewicht))
                .rotationEffect(.degrees(drehung))
        }
    }

    private func glas<V: View>(_ inhalt: V) -> some View {
        inhalt.liquidGlas(Circle(), fuellung: Self.fuellung)
    }

    /// Vorlage (Blattköpfe, dunkel): Knopfmitte #3A3A3D auf dem Blatt #1C1C1E; hell reines Glas.
    static let fuellung = Color(hell: 0xFFFFFF, dunkel: 0x3A3A3D, deckkraftHell: 0, deckkraftDunkel: 1)
}

/// Liquid Glass für Knöpfe in Kopfzeilen (Kreis bzw. Kapsel): ab iOS 26 echtes, interaktives Glas, davor ein
/// Milchglas-Feld (ultraThinMaterial) mit feinem hellen Rand und weichem Schatten.
struct Liquidglas<Form: InsettableShape>: ViewModifier {
    let form: Form
    /// Fläche im Glas (Vorlage: Knöpfe der Blattköpfe dunkel #3A3A3D statt durchsichtig); nil = reines Glas
    var fuellung: Color? = nil

    func body(content: Content) -> some View {
        #if compiler(>=6.2)
        if #available(iOS 26.0, *) {
            gefuellt(content).glassEffect(.regular.interactive(), in: form)
        } else {
            milchglas(gefuellt(content))
        }
        #else
        milchglas(gefuellt(content))
        #endif
    }

    @ViewBuilder
    private func gefuellt<V: View>(_ inhalt: V) -> some View {
        if let fuellung {
            inhalt.background(form.fill(fuellung))
        } else {
            inhalt
        }
    }

    private func milchglas<V: View>(_ inhalt: V) -> some View {
        inhalt
            .background {
                form
                    .fill(.ultraThinMaterial)
                    .overlay {
                        form
                            .strokeBorder(Color(hell: 0xFFFFFF, dunkel: 0xFFFFFF, deckkraftHell: 0.8, deckkraftDunkel: 0.16), lineWidth: 0.5)
                    }
                    .shadow(color: Color(hell: 0x141C24, dunkel: 0x000000, deckkraftHell: 0.14, deckkraftDunkel: 0.4), radius: 6, y: 3)
            }
    }
}

extension View {
    /// Liquid Glass (ab iOS 26) bzw. Milchglas mit feinem Rand – wie die runden Knöpfe der Kopfzeilen.
    func liquidGlas<Form: InsettableShape>(_ form: Form, fuellung: Color? = nil) -> some View {
        modifier(Liquidglas(form: form, fuellung: fuellung))
    }
}

/// Kopfzeile des Blatts: links ein runder Knopf, in der Mitte der (zweizeilige) Titel, rechts optional ein Knopf.
/// Der Titel steht immer genau mittig, unabhängig davon, ob rechts etwas steht.
struct Blattkopf<Mitte: View, Rechts: View>: View {
    let symbol: String
    let symbolText: String
    let aktion: () -> Void
    let mitte: Mitte
    let rechts: Rechts
    /// Lädt der Inhalt? Dann läuft unten am Kopf der orange Ladebalken.
    var laedt: Bool = false
    /// Farbe des Zeichens im linken Knopf
    var symbolFarbe: Color = Farben.knopfSymbol

    init(symbol: String, symbolText: String, aktion: @escaping () -> Void, laedt: Bool = false,
         symbolFarbe: Color = Farben.knopfSymbol, @ViewBuilder mitte: () -> Mitte, @ViewBuilder rechts: () -> Rechts) {
        self.symbol = symbol
        self.symbolText = symbolText
        self.aktion = aktion
        self.laedt = laedt
        self.symbolFarbe = symbolFarbe
        self.mitte = mitte()
        self.rechts = rechts()
    }

    var body: some View {
        ZStack {
            mitte
                .frame(maxWidth: .infinity)
                .padding(.horizontal, Detailmass.knopf + 12)
            HStack(spacing: 0) {
                Button(action: aktion) {
                    Rundknopf(symbol: symbol, gewicht: .light, groesse: 20, farbe: symbolFarbe)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(symbolText)
                Spacer(minLength: 0)
                rechts
            }
        }
        // Vorlage: Glasknöpfe 16 pt vom linken bzw. rechten und vom oberen Blattrand, Kopf 69 pt hoch; iPad (Originalfenster,
        // 1,464 px/pt): Knöpfe 9,6 pt vom Rand, Kopf entsprechend 62,6 pt hoch
        .padding(.horizontal, Geraet.istPad ? 9.6 : 16)
        .padding(.top, Geraet.istPad ? 9.6 : 16)
        .padding(.bottom, 9)
        .frame(minHeight: Geraet.istPad ? 62.6 : 69)
        .background(Farben.blatt)
        .overlay(alignment: .bottom) {
            Ladebalken(aktiv: laedt)
        }
    }
}

extension Blattkopf where Rechts == EmptyView {
    init(symbol: String, symbolText: String, aktion: @escaping () -> Void, laedt: Bool = false,
         symbolFarbe: Color = Farben.knopfSymbol, @ViewBuilder mitte: () -> Mitte) {
        self.init(symbol: symbol, symbolText: symbolText, aktion: aktion, laedt: laedt, symbolFarbe: symbolFarbe, mitte: mitte, rechts: { EmptyView() })
    }
}

/// Titel in der Mitte des Kopfs wie im Original (Vorlagen aeaa377f/06697de1): „Do. | 08.10.26“ 16 pt grau (Ziffernhöhe
/// 11,33 pt), Pfeil 10,67 × 6,33 pt 7,5 pt rechts davon, darunter die Uhrzeit 11,7 pt (Grundlinien 14 pt auseinander);
/// einzeiliger Titel (Unterseiten) 16,5 pt.
struct Blatttitel: View {
    /// `standard`: Stundendetails und Unterseiten; `fett`: Hausaufgaben (Vorlagen ffb86f46/f32d5ffe) – zweizeilig Titel
    /// 15 pt halbfett (Versalhöhe 10,67 pt) über dem Untertitel 12,7 pt (Ziffernhöhe 9 pt, Grundlinien 15 pt auseinander),
    /// einzeilig 17 pt halbfett (Versalhöhe 12 pt).
    enum Stil { case standard, fett }

    let titel: String
    var untertitel: String? = nil
    var pfeil: Bool = false
    var stil: Stil = .standard

    var body: some View {
        if stil == .fett { fettBody } else { standardBody }
    }

    private var fettBody: some View {
        let zweizeilig = !(untertitel ?? "").isEmpty
        return VStack(spacing: -0.7) {
            Text(titel)
                .font(.system(size: zweizeilig ? 15 : 17, weight: .semibold))
            if let untertitel, zweizeilig {
                Text(untertitel)
                    .font(.system(size: 12.7))
            }
        }
        .foregroundStyle(Farben.titelGrau)
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .accessibilityElement(children: .combine)
    }

    private var standardBody: some View {
        let zweizeilig = !(untertitel ?? "").isEmpty
        return VStack(spacing: -1) {
            HStack(spacing: 7.5) {
                Text(titel)
                    .font(.system(size: zweizeilig || pfeil ? 16 : 16.5, weight: .regular))
                    .foregroundStyle(Farben.titelGrau)
                if pfeil {
                    Image(systemName: "chevron.down")
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundStyle(Farben.titelGrau)
                }
            }
            if let untertitel, !untertitel.isEmpty {
                Text(untertitel)
                    .font(.system(size: 11.7))
                    .foregroundStyle(Farben.titelGrau)
            }
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .accessibilityElement(children: .combine)
    }
}

/// Rahmen einer Unterseite im selben Blatt: Kopf mit Zurück (bzw. X), Titel mittig, darunter der Inhalt.
/// Die Navigationsleiste des Systems bleibt verborgen, damit das Blatt überall gleich aussieht.
struct DetailSeitenRahmen<Inhalt: View, Rechts: View>: View {
    let titel: String
    let untertitel: String?
    let symbol: String
    let zurueck: (() -> Void)?
    let inhalt: Inhalt
    let rechts: Rechts
    /// Lädt die Seite? Dann läuft unter dem Kopf der orange Ladebalken.
    let laedt: Bool
    let titelStil: Blatttitel.Stil
    @Environment(\.dismiss) private var schliessen
    @Environment(\.blattSchliessen) private var blattSchliessen
    @Environment(\.unterblatt) private var unterblatt

    init(titel: String, untertitel: String? = nil, symbol: String = "chevron.left", zurueck: (() -> Void)? = nil,
         laedt: Bool = false, titelStil: Blatttitel.Stil = .standard,
         @ViewBuilder inhalt: () -> Inhalt, @ViewBuilder rechts: () -> Rechts) {
        self.titelStil = titelStil
        self.titel = titel
        self.untertitel = untertitel
        self.symbol = symbol
        self.zurueck = zurueck
        self.laedt = laedt
        self.inhalt = inhalt()
        self.rechts = rechts()
    }

    var body: some View {
        // Wurzel eines Unterblatts (über den Stundendetails geöffnet): X statt Zurück, schließt das Unterblatt
        let zeichen = unterblatt && symbol == "chevron.left" ? "xmark" : symbol
        VStack(spacing: 0) {
            Blattkopf(symbol: zeichen, symbolText: zeichen == "xmark" ? "Schließen" : "Zurück", aktion: {
                if let zurueck {
                    zurueck()
                } else if unterblatt, let blattSchliessen {
                    blattSchliessen()
                } else {
                    schliessen()
                }
            }, laedt: laedt, mitte: {
                Blatttitel(titel: titel, untertitel: untertitel, stil: titelStil)
            }, rechts: {
                rechts
            })
            inhalt
                .environment(\.unterblatt, false)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        }
        .background(Farben.blatt.ignoresSafeArea())
        // Keine eigene Tastatur-Logik: Textfelder weichen der Tastatur über den Sicherheitsbereich aus (System);
        // beim Verlassen der Seite wird der Fokus abgegeben, damit nichts verschoben bleibt
        .onDisappear { Tastatur.schliessen() }
        .toolbar(.hidden, for: .navigationBar)
    }
}

extension DetailSeitenRahmen where Rechts == EmptyView {
    init(titel: String, untertitel: String? = nil, symbol: String = "chevron.left", zurueck: (() -> Void)? = nil,
         laedt: Bool = false, titelStil: Blatttitel.Stil = .standard, @ViewBuilder inhalt: () -> Inhalt) {
        self.init(titel: titel, untertitel: untertitel, symbol: symbol, zurueck: zurueck, laedt: laedt, titelStil: titelStil,
                  inhalt: inhalt, rechts: { EmptyView() })
    }
}

/// Runder Knopf „Sichern“ (Haken) rechts im Kopf einer Unterseite.
struct SichernKnopf: View {
    let speichert: Bool
    let aktiv: Bool
    var symbol: String = "checkmark"
    var beschriftung: String = "Sichern"
    /// Aktiv als Glasknopf mit orangem Haken (Hausaufgaben, Vorlage f32d5ffe) statt weißem Haken auf oranger Fläche.
    var glas: Bool = false
    let aktion: () -> Void

    var body: some View {
        if speichert {
            ProgressView()
                .frame(width: Detailmass.knopf, height: Detailmass.knopf)
        } else {
            Button(action: aktion) {
                if aktiv && glas {
                    Rundknopf(symbol: symbol, gewicht: .light, groesse: 22, farbe: Farben.hakenAktiv)
                } else if aktiv {
                    Image(systemName: symbol)
                        .font(.system(size: 17, weight: .medium))
                        .foregroundStyle(Color.white)
                        .frame(width: Detailmass.knopf, height: Detailmass.knopf)
                        .background(Farben.akzent, in: Circle())
                        .contentShape(Circle())
                } else {
                    // Vorlage 555deb0d: Glasknopf wie X, Haken 21,33 × 15,33 pt in Hellgrau
                    Rundknopf(symbol: symbol, gewicht: .light, groesse: 22, farbe: Farben.knopfSymbolAus)
                }
            }
            .buttonStyle(.plain)
            .disabled(!aktiv)
            .accessibilityLabel(beschriftung)
        }
    }
}

// MARK: - Zeilen der Liste

/// Graue runde Zahl (Original: Kreis 31 pt, schiefergrau) mit weißer Ziffer – auch bei 0.
struct GrauePlakette: View {
    let zahl: Int

    var body: some View {
        // Vorlage: Kreis 32 pt (#808e9b, dunkel #818f9c), Ziffer 15 pt weiß bzw. dunkel
        Text("\(zahl)")
            .font(.system(size: 15))
            .monospacedDigit()
            .foregroundStyle(Farben.plakettenZiffer)
            .padding(.horizontal, 8)
            .frame(minWidth: 32, minHeight: 32)
            .background(Farben.detailSymbol, in: Capsule())
    }
}

/// Zeile der Detailliste wie im Original (ohne Trennlinien): Symbol links grau in Linienstil (≈ 30 pt), Titel 19 pt,
/// optional grauer Untertitel 17 pt (einzeilig), rechts runde Zahl und dünner grauer Pfeil. Mindesthöhe 56 pt.
struct Detailzeile<Rechts: View>: View {
    let symbol: String
    let titel: String
    var untertitel: String? = nil
    var zahl: Int? = nil
    var pfeil: Bool = true
    let rechts: Rechts

    init(symbol: String, titel: String, untertitel: String? = nil, zahl: Int? = nil, pfeil: Bool = true,
         @ViewBuilder rechts: () -> Rechts) {
        self.symbol = symbol
        self.titel = titel
        self.untertitel = untertitel
        self.zahl = zahl
        self.pfeil = pfeil
        self.rechts = rechts()
    }

    var body: some View {
        // Vorlage (3 px/pt): Symbol 24 pt ab 18 pt, Text ab 61,3 pt, Titel 17 pt (Versalhöhe 36 px = 12 pt, f29923a9 und
        // 099514eb nachgemessen; vorher 18,5 pt), Untertitel 15,5 pt
        // (Grundlinien 22 pt auseinander), Zahl Ø 32 pt 16,7 pt vor dem Pfeil, Pfeil 10,7 × 20 pt 24,7 pt vom Rand;
        // einzeilige Zeilen 56 pt, zweizeilige ≈ 58,5 pt
        HStack(spacing: 18) {
            Listensymbol(name: symbol, groesse: 24, einpassen: true)
                .foregroundStyle(Farben.detailSymbol)
            VStack(alignment: .leading, spacing: 4.5) {
                Text(titel)
                    .font(.system(size: 17, weight: .regular))
                    .foregroundStyle(Farben.detailText)
                    .lineLimit(1)
                if let untertitel, !untertitel.isEmpty {
                    Text(untertitel.replacingOccurrences(of: "\n", with: " "))
                        .font(.system(size: 15.5))
                        .foregroundStyle(Farben.detailGrau)
                        .lineLimit(1)
                        .truncationMode(.tail)
                }
            }
            .padding(.leading, 0.5)
            Spacer(minLength: 6)
            rechts
            if let zahl {
                // Vorlage f29923a9: Zahl 50 px (16,67 pt) vor dem Pfeil
                GrauePlakette(zahl: zahl)
                    .padding(.trailing, -1.33)
            }
            if pfeil {
                Listenpfeil()
                    .foregroundStyle(Farben.detailSymbol)
            }
        }
        .padding(.leading, Detailmass.zeilenRand)
        // Pfeil endet wie in der Vorlage 74 px vor dem rechten Rand
        .padding(.trailing, 24.67)
        .padding(.vertical, 7.5)
        .frame(minHeight: 56)
        .contentShape(Rectangle())
    }
}

extension Detailzeile where Rechts == EmptyView {
    init(symbol: String, titel: String, untertitel: String? = nil, zahl: Int? = nil, pfeil: Bool = true) {
        self.init(symbol: symbol, titel: titel, untertitel: untertitel, zahl: zahl, pfeil: pfeil, rechts: { EmptyView() })
    }
}

// MARK: - Werte im Kopf (Raum, Lehrkraft)

/// Baustein einer Wertzeile im Kopf der Details.
enum Wertbaustein: Hashable {
    case text(String)
    case weg(String)
    case pfeil
    case trenner
    case offen(String)
    /// Neuer Wert (z. B. Vertretung) – im Detail normaler Text
    case neu(String)
    /// Statuspille rechts neben dem Fach („PRÜFUNG“, „VERANSTALTUNG“) wie in Vorlage 140
    case pille(String)
}

/// Wertzeile im Kopf der Details – nur Text, keine Plaketten: Änderungen als „alt → neu“ (alt durchgestrichen),
/// fehlende Werte (abwesende Lehrkraft bzw. Klasse) durchgestrichen. Genau eine Zeile; bei vielen Werten lässt sie sich
/// waagrecht scrollen. Mit `kuerzenAb`: Sind es mehr Werte (z. B. alle Lehrkräfte oder alle Klassen einer
/// Veranstaltung), stehen nur die ersten und dahinter „… +N“; Antippen klappt die ganze Liste umbrechend auf (und
/// wieder zu).
struct Wertzeile: View {
    let bausteine: [Wertbaustein]
    var schrift: CGFloat = 13
    /// Raum und Lehrkraft eine Stufe dunkler als zuvor (Vorlage 140)
    var farbe: Color = Farben.detailGrau
    /// Ab mehr als so vielen Werten kürzen (nil = nie)
    var kuerzenAb: Int? = nil
    @State private var aufgeklappt = false

    /// Übliche Grenze im Kopf der Stundendetails: mehr als 6 Werte werden gekürzt.
    static let kuerzungsgrenze = 6

    /// Werte der Zeile: Bausteine zwischen den Trennstrichen (ohne Pille).
    private var gruppen: [[Wertbaustein]] {
        var ergebnis: [[Wertbaustein]] = [[]]
        for b in bausteine {
            switch b {
            case .trenner:
                ergebnis.append([])
            case .pille:
                continue
            default:
                ergebnis[ergebnis.count - 1].append(b)
            }
        }
        return ergebnis.filter { !$0.isEmpty }
    }

    private var pille: String? {
        for b in bausteine { if case .pille(let t) = b { return t } }
        return nil
    }

    private var gekuerzt: Bool {
        guard let grenze = kuerzenAb else { return false }
        return gruppen.count > grenze
    }

    var body: some View {
        if gekuerzt, let grenze = kuerzenAb {
            let alle = gruppen
            let sichtbar = max(grenze - 1, 1)
            if aufgeklappt {
                VStack(alignment: .leading, spacing: 4) {
                    Text(Self.fliesstext(alle, trenner: Farben.detailTrenner))
                        .font(.system(size: schrift))
                        .foregroundStyle(farbe)
                        .lineLimit(nil)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    if let pille { Statuspille(text: pille) }
                }
                .padding(.vertical, 3)
                .contentShape(Rectangle())
                .onTapGesture { withAnimation(.easeInOut(duration: 0.2)) { aufgeklappt = false } }
                .accessibilityAddTraits(.isButton)
                .accessibilityHint("Liste einklappen")
            } else {
                EinzeilenScroller {
                    HStack(spacing: 4) {
                        ForEach(Array(Self.verbunden(Array(alle.prefix(sichtbar))).enumerated()), id: \.offset) { eintrag in
                            baustein(eintrag.element)
                        }
                        Button {
                            withAnimation(.easeInOut(duration: 0.2)) { aufgeklappt = true }
                        } label: {
                            Text("… +\(alle.count - sichtbar)")
                                .foregroundStyle(Farben.detailGrau)
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel("\(alle.count - sichtbar) weitere anzeigen")
                        if let pille { baustein(.pille(pille)) }
                    }
                    .font(.system(size: schrift))
                    .foregroundStyle(farbe)
                }
            }
        } else {
            EinzeilenScroller {
                HStack(spacing: 4) {
                    ForEach(Array(bausteine.enumerated()), id: \.offset) { eintrag in
                        baustein(eintrag.element)
                    }
                }
                .font(.system(size: schrift))
                .foregroundStyle(farbe)
            }
        }
    }

    /// Gruppen wieder mit Trennstrichen verbinden.
    private static func verbunden(_ gruppen: [[Wertbaustein]]) -> [Wertbaustein] {
        var ergebnis: [Wertbaustein] = []
        for g in gruppen {
            if !ergebnis.isEmpty { ergebnis.append(.trenner) }
            ergebnis.append(contentsOf: g)
        }
        return ergebnis
    }

    /// Aufgeklappte Liste als ein umbrechender Text (durchgestrichene Werte bleiben durchgestrichen).
    private static func fliesstext(_ gruppen: [[Wertbaustein]], trenner: Color) -> AttributedString {
        var text = AttributedString()
        for (i, g) in gruppen.enumerated() {
            if i > 0 {
                var t = AttributedString(" | ")
                t.foregroundColor = trenner
                text.append(t)
            }
            for (j, b) in g.enumerated() {
                if j > 0 { text.append(AttributedString(" ")) }
                switch b {
                case .text(let w), .neu(let w):
                    text.append(AttributedString(w))
                case .weg(let w), .offen(let w):
                    var t = AttributedString(w)
                    t.strikethroughStyle = .single
                    text.append(t)
                case .pfeil:
                    text.append(AttributedString("→"))
                case .trenner, .pille:
                    break
                }
            }
        }
        return text
    }

    @ViewBuilder
    private func baustein(_ b: Wertbaustein) -> some View {
        switch b {
        case .text(let t), .neu(let t):
            Text(t)
        case .weg(let t), .offen(let t):
            Text(t)
                .strikethrough(true)
        case .pfeil:
            Text("→")
        case .trenner:
            Text("|")
                .foregroundStyle(Farben.detailTrenner)
        case .pille(let t):
            Statuspille(text: t)
                .padding(.leading, 12)
        }
    }

    /// Bausteine aus Werten: geänderte Werte als „alt → neu“ (nur Räume, `pfeil`) bzw. „alt | neu“ (Lehrkräfte, Klassen),
    /// offene Lehrkraft (kein neuer Wert) durchgestrichen.
    static func bausteine(_ werte: [Wert], durchgestrichen: Bool, offenAlsPlakette: Bool, pfeil: Bool = false) -> [Wertbaustein] {
        var ergebnis: [Wertbaustein] = []
        for w in werte {
            var teil: [Wertbaustein] = []
            let alt = w.alt ?? ""
            if durchgestrichen {
                let t = w.k.isEmpty ? alt : w.k
                if !t.isEmpty { teil.append(.weg(t)) }
            } else if w.k.isEmpty && !alt.isEmpty {
                teil.append(offenAlsPlakette ? .offen(alt) : .weg(alt))
            } else if w.k.isEmpty && w.neu && offenAlsPlakette {
                // Offene Vertretung ohne bekannte Lehrkraft
                teil.append(.offen("???"))
            } else {
                if !alt.isEmpty && alt != w.k {
                    teil.append(.weg(alt))
                    teil.append(pfeil ? .pfeil : .trenner)
                }
                // Hinzugekommener Wert (plus): ohne „+“ davor – die App zeigt nie ein „+“
                if !w.k.isEmpty { teil.append(.text(w.k)) }
            }
            guard !teil.isEmpty else { continue }
            if !ergebnis.isEmpty { ergebnis.append(.trenner) }
            ergebnis.append(contentsOf: teil)
        }
        return ergebnis
    }
}

/// Statuspille genau nach Vorlage 140: Großbuchstaben, weiße Schrift auf grauer Kapsel (#8e99a3), rechts neben dem Fach.
struct Statuspille: View {
    let text: String

    var body: some View {
        // Vorlage: Kapsel 20 pt hoch, Großbuchstaben 13,7 pt (Versalhöhe 9,67 pt), 8,2 pt Innenabstand; hell weiß auf
        // #808e9b, dunkel #10171d auf #818f9c
        Text(text.uppercased())
            .font(.system(size: 13.7, weight: .regular))
            .foregroundStyle(Farben.statusPilleText)
            .lineLimit(1)
            .fixedSize()
            .padding(.horizontal, 8.2)
            .frame(height: 20)
            .background(Farben.statusPilleFlaeche, in: Capsule())
            .accessibilityLabel(text)
    }
}

/// Genau eine Zeile: passt der Inhalt nicht in die Breite, lässt er sich waagrecht scrollen (statt umzubrechen).
struct EinzeilenScroller<Inhalt: View>: View {
    let inhalt: Inhalt

    init(@ViewBuilder inhalt: () -> Inhalt) {
        self.inhalt = inhalt()
    }

    var body: some View {
        ScrollView(.horizontal) {
            inhalt
                .lineLimit(1)
                .fixedSize(horizontal: true, vertical: false)
        }
        .scrollIndicators(.hidden)
        .scrollBounceBehavior(.basedOnSize, axes: .horizontal)
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

// MARK: - Symbole der Liste

/// Symbol links in der Detailliste – alle gleich stark: Vektorgrafiken aus Assets.xcassets (Name beginnt mit „Symbol“,
/// als Vorlage eingefärbt) werden in ihrer Grundgröße gezeichnet, sodass jede Linie 1,5 pt breit ist und die Zeichen
/// gleich groß wirken (≈ 24 pt); SF Symbols ohne Vektorgrafik in leichter Stärke mit gleicher Linienbreite. Grau in
/// einem festen Feld (Standard 30 pt), damit die Titel bündig stehen.
struct Listensymbol: View {
    let name: String
    var groesse: CGFloat = 30
    /// Vektorgrafik in das Feld einpassen (längste Seite = `groesse`, wie die 24-pt-Symbole der Detailliste)
    var einpassen: Bool = false

    /// Grundgröße der Vektorgrafiken in pt (Zeichenfläche × Faktor, damit die Linie 1,5 pt breit wird).
    static func grundgroesse(_ name: String) -> CGSize {
        switch name {
        // 28er-Zeichenfläche mit 1,5er-Linien (Raum, Klasse, Lehrkraft, Schüler*innen, Hausaufgaben)
        case "SymbolRaum", "SymbolKlasse", "SymbolLehrer", "SymbolSchuelerPlan", "SymbolHausaufgaben":
            return CGSize(width: 28, height: 28)
        // Kamera: Zeichenfläche 22 mit 1,35er-Linien
        case "SymbolOnline":
            return CGSize(width: 24.4, height: 24.4)
        default:
            return CGSize(width: 24, height: 24)
        }
    }

    var body: some View {
        // Kleinere Felder (z. B. 26 pt in der Raumliste) verkleinern alles im selben Verhältnis
        let faktor = min(1, groesse / 30)
        Group {
            if name.hasPrefix("Symbol") {
                let roh = Self.grundgroesse(name)
                let g = einpassen ? CGSize(width: roh.width * groesse / max(roh.width, roh.height) / faktor,
                                           height: roh.height * groesse / max(roh.width, roh.height) / faktor) : roh
                Image(name)
                    .renderingMode(.template)
                    .resizable()
                    .scaledToFit()
                    .frame(width: g.width * faktor, height: g.height * faktor)
            } else {
                Image(systemName: name)
                    .font(.system(size: 21 * faktor, weight: .light))
                    .frame(width: 24 * faktor, height: 24 * faktor)
            }
        }
        .foregroundStyle(einpassen ? Farben.detailSymbol : Farben.gedaempft)
        .frame(width: groesse, height: groesse)
        .accessibilityHidden(true)
    }
}

// MARK: - Schüler*innen-Plakette

/// Schüler*innen der Stunde: ohne Abwesende die Zahl der Schüler*innen (graue Scheibe), sonst die Zahl der Abwesenden
/// (dunkelrote Scheibe); oben rechts ein kleines Häkchen, wenn die Abwesenheiten der Stunde kontrolliert wurden.
struct SchuelerPlakette: View {
    let abwesend: Int
    let gesamt: Int
    let kontrolliert: Bool

    private var zahl: Int { abwesend > 0 ? abwesend : gesamt }

    var body: some View {
        // Vorlage: Kreis 32 pt, Ziffer 15 pt; Abwesende hell blassrot (#fff3f3) mit roter Ziffer (#df0046), dunkel
        // #81002e mit #ffe3e3; keine Abwesenden grau. Kontrolliert: grauer Kreis 14 pt mit Haken, 4 pt über die
        // rechte obere Kante hinaus
        Text("\(zahl)")
            .font(.system(size: 15))
            .monospacedDigit()
            .foregroundStyle(abwesend > 0 ? Farben.abwesendZiffer : Farben.plakettenZiffer)
            .padding(.horizontal, 8)
            .frame(minWidth: 32, minHeight: 32)
            .background(abwesend > 0 ? Farben.abwesendPlaketteFlaeche : Farben.detailSymbol, in: Capsule())
            .overlay(alignment: .topTrailing) {
                if kontrolliert {
                    Image(systemName: "checkmark")
                        .font(.system(size: 7, weight: .semibold))
                        .foregroundStyle(Farben.blatt)
                        .frame(width: 14, height: 14)
                        .background(Farben.detailSymbol, in: Circle())
                        .overlay { Circle().strokeBorder(Farben.blatt, lineWidth: 1) }
                        .offset(x: 4, y: -4)
                }
            }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel((abwesend > 0 ? "\(abwesend) abwesend" : "\(gesamt) Schüler*innen") + (kontrolliert ? ", kontrolliert" : ""))
    }
}

// MARK: - Raumbuchung in den Stundendetails

/// Ziel der Raumliste: Raum ersetzen (alt) bzw. zusätzlichen Raum hinzufügen.
struct RaumZiel: Hashable, Identifiable {
    /// ersetzen oder hinzufuegen
    let aktion: String
    let alt: String

    var id: String { "\(aktion)|\(alt)" }
}

/// Raumzeile wie in der PWA: jeder Raum als Chip (Tippen: „Ersetzen“ / „Löschen“), rechts „+“ für einen weiteren Raum.
struct RaumZeile: View {
    let raeume: [Wert]
    @Binding var ziel: RaumZiel?
    @EnvironmentObject var daten: Stundendaten
    @EnvironmentObject var zustand: AppZustand
    @State private var fehler: String? = nil
    @State private var arbeitet = false

    /// Aktuelle Räume (ohne weggefallene).
    private var aktuelle: [String] {
        var liste: [String] = []
        for w in raeume where !w.k.isEmpty && !liste.contains(where: { $0.caseInsensitiveCompare(w.k) == .orderedSame }) {
            liste.append(w.k)
        }
        return liste
    }

    var body: some View {
        HStack(spacing: 18) {
            Listensymbol(name: "SymbolRaum", groesse: 24, einpassen: true)
            EinzeilenScroller {
                HStack(spacing: 8) {
                    if aktuelle.isEmpty {
                        // Stunde ohne Raum: Raum hinzufügen (gleiche Raumliste wie „+“)
                        Button {
                            ziel = RaumZiel(aktion: "hinzufuegen", alt: "")
                        } label: {
                            Label("Raum hinzufügen", systemImage: "plus")
                                .font(.system(size: 17))
                                .foregroundStyle(Farben.detailText)
                                .lineLimit(1)
                                .padding(.horizontal, 14)
                                .padding(.vertical, 7.5)
                                .background(Farben.knopf, in: Capsule())
                                .contentShape(Capsule())
                        }
                        .buttonStyle(OhneTippStil())
                        .accessibilityHint("Öffnet die Liste der freien Räume")
                    }
                    ForEach(aktuelle, id: \.self) { raum in
                        Menu {
                            Button {
                                ziel = RaumZiel(aktion: "ersetzen", alt: raum)
                            } label: {
                                Label("Ersetzen", systemImage: "arrow.left.arrow.right")
                            }
                            Button(role: .destructive) {
                                Task { await loeschen(raum) }
                            } label: {
                                Label("Löschen", systemImage: "trash")
                            }
                            .disabled(aktuelle.count < 2)
                        } label: {
                            // Etwas größer (ausdrücklicher Wunsch): 14 × 7,5 pt Innenabstand statt 12 × 5
                            Text(raum)
                                .font(.system(size: 17))
                                .foregroundStyle(Farben.detailText)
                                .lineLimit(1)
                                .padding(.horizontal, 14)
                                .padding(.vertical, 7.5)
                                .background(Farben.knopf, in: Capsule())
                                .contentShape(Capsule())
                        }
                        .tint(Color.primary)
                        .accessibilityLabel("Raum \(raum)")
                        .accessibilityHint("Ersetzen oder löschen")
                    }
                }
            }
            if arbeitet {
                ProgressView()
                    .frame(width: 36, height: 36)
            } else if !aktuelle.isEmpty {
                Button {
                    ziel = RaumZiel(aktion: "hinzufuegen", alt: "")
                } label: {
                    Image(systemName: "plus")
                        .font(.system(size: 17, weight: .regular))
                        .foregroundStyle(Farben.tinte2)
                        .frame(width: 36, height: 36)
                        .background(Farben.knopf, in: Circle())
                        .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Raum hinzufügen")
            }
        }
        .padding(.leading, Detailmass.zeilenRand)
        .padding(.trailing, 22)
        .padding(.vertical, 10)
        .frame(minHeight: 56)
        .alert("Nicht gespeichert", isPresented: Binding(get: { fehler != nil }, set: { if !$0 { fehler = nil } })) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(fehler ?? "")
        }
    }

    private func loeschen(_ raum: String) async {
        arbeitet = true
        defer { arbeitet = false }
        do {
            let meldung = try await daten.raumAendern(aktion: "loeschen", raum: raum, alt: nil)
            withAnimation { daten.hinweis = meldung }
            zustand.planGeaendert += 1
        } catch {
            fehler = zustand.fehlertext(error)
        }
    }
}

/// Pfeil rechts in den Detailzeilen wie in der Vorlage f29923a9 (3 px/pt): 32 × 62 px, Strich 1,2 pt mit runden Enden.
struct Listenpfeil: View {
    var body: some View {
        Path { p in
            p.move(to: CGPoint(x: 0.6, y: 0.6))
            p.addLine(to: CGPoint(x: 10.07, y: 10.33))
            p.addLine(to: CGPoint(x: 0.6, y: 20.07))
        }
        .stroke(style: StrokeStyle(lineWidth: 1.2, lineCap: .round, lineJoin: .round))
        .frame(width: 10.67, height: 20.67)
        .accessibilityHidden(true)
    }
}
