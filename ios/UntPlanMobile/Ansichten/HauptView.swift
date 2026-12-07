import SwiftUI

/// Wurzelansicht: Anmeldung oder die App mit unterer Tab-Leiste.
@MainActor
struct HauptView: View {
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.scenePhase) private var szene

    var body: some View {
        Group {
            switch zustand.phase {
            case .startet:
                // Wie der Startbildschirm (LaunchScreen.storyboard): nur die Marke auf dem Systemhintergrund
                Startbildschirm()
            case .abgemeldet:
                AnmeldungView()
            case .angemeldet:
                // Neuer Aufbau je Konto: beim Kontowechsel starten alle Reiter frisch (keine Daten des vorigen Kontos)
                AppTabView()
                    .id(zustand.kontoStand)
                    // Kontowechsel (Original): die bisherige Oberfläche samt Tab-Leiste dunkelt ab und nimmt keine
                    // Eingaben an; danach steht das neue Konto mit Ladekreis auf dunkler Fläche da
                    // Nach der Anmeldung: „Daten aktualisieren“ deckt die Oberfläche ab, bis die Stammdaten geladen sind
                    .overlay {
                        if zustand.datenAktualisierung || Startsteuerung.ist("laden") {
                            Datenaktualisierung()
                                .transition(.opacity)
                        }
                    }
                    .animation(.easeOut(duration: 0.25), value: zustand.datenAktualisierung)
                    .overlay {
                        if zustand.kontoWechselLaeuft {
                            Color.black.opacity(0.55)
                                .ignoresSafeArea()
                                .contentShape(Rectangle())
                                .transition(.opacity)
                                .accessibilityLabel("Profil wird gewechselt")
                        }
                    }
            }
        }
        .task {
            if zustand.phase == .startet { await zustand.starten() }
        }
        .onChange(of: szene) { _, neu in
            if neu == .active && zustand.phase == .angemeldet {
                Task {
                    await zustand.aktualisieren()
                    // Lehrkräfte: eigenen Plan auf Änderungen prüfen (Mitteilung bei Entfall, Vertretung, Raumänderung …)
                    await zustand.planPruefen()
                }
            }
            if neu == .background && zustand.darfPlanmitteilungen {
                Planmitteilungen.planen()
            }
        }
        // Eigene Änderung in der App (z. B. Raum in den Stundendetails ersetzt): Stand übernehmen, nicht melden
        // Kontowechsel: Plan des neuen Kontos prüfen (eigener Stand je Konto)
        .onChange(of: zustand.kontoStand) { _, _ in
            guard zustand.phase == .angemeldet else { return }
            Task { await zustand.planPruefen() }
        }
        .onChange(of: zustand.planGeaendert) { _, _ in
            guard zustand.darfPlanmitteilungen else { return }
            Task { _ = await Planpruefer.shared.pruefen(melden: false, erzwingen: true) }
        }
        // Angetippte Mitteilung über eine Planänderung: Tag im eigenen Plan öffnen
        .onReceive(NotificationCenter.default.publisher(for: Planmitteilungen.tippBenachrichtigung)) { _ in
            tagOeffnen()
        }
        // Kurzbefehle am App-Symbol: sofort bzw. nach der Anmeldung ausführen
        .onReceive(NotificationCenter.default.publisher(for: Schnellaktion.benachrichtigung)) { _ in
            schnellaktionAusfuehren()
        }
        .onChange(of: zustand.phase) { _, neu in
            schnellaktionAusfuehren()
            tagOeffnen()
            // Nach der Anmeldung bzw. beim Start einmal den eigenen Plan prüfen (Lehrkräfte) und das Gerät für
            // Push-Mitteilungen beim Server hinterlegen
            if neu == .angemeldet {
                zustand.pushTokenMelden()
                Task { await zustand.planPruefen() }
            }
        }
        .onAppear {
            schnellaktionAusfuehren()
            tagOeffnen()
        }
    }

    private func tagOeffnen() {
        guard zustand.phase == .angemeldet, let tag = Planmitteilungen.ausstehenderTag else { return }
        Planmitteilungen.ausstehenderTag = nil
        zustand.tagAnfrage = tag
        zustand.reiter = .stundenplan
    }

    private func schnellaktionAusfuehren() {
        guard zustand.phase == .angemeldet, let aktion = Schnellaktion.ausstehend else { return }
        Schnellaktion.ausstehend = nil
        switch aktion {
        case .heute:
            zustand.reiter = .start
        case .mitteilungen:
            zustand.reiter = .mitteilungen
        case .stundenplan, .suche:
            zustand.schnellaktion = aktion
            zustand.reiter = .stundenplan
        }
    }
}

/// Startbildschirm, solange die App die Verbindung herstellt – deckungsgleich mit `LaunchScreen.storyboard`, damit der
/// Übergang nahtlos ist. Nach der Vorlage a7b2b7cb (iPhone dunkel, 1206 × 2622 px, 3 px/pt = 402 × 874 pt) nachgemessen:
/// Systemhintergrund (dunkel #000000, hell weiß), sonst nur die Marke – waagrecht mittig, ihre Mitte 682 px von 2622 px
/// = 26 % der Bildschirmhöhe (unabhängig von den sicheren Rändern), 80 pt breit. Unsere Marke ist höher als breit:
/// Rahmen 80 × 64 pt, die Marke wird darin seitengerecht eingepasst (derzeit 57,8 × 64 pt).
struct Startbildschirm: View {
    static let breite: CGFloat = 80
    static let hoehe: CGFloat = 64
    /// Mitte der Marke in Bruchteilen der Bildschirmhöhe (Storyboard: centerY = 0,52 × Mitte)
    static let lage: CGFloat = 0.26

    var body: some View {
        GeometryReader { geo in
            Image("Startlogo")
                .resizable()
                .scaledToFit()
                .frame(width: Self.breite, height: Self.hoehe)
                .position(x: geo.size.width / 2, y: geo.size.height * Self.lage)
        }
        .ignoresSafeArea()
        .background(Color(uiColor: .systemBackground).ignoresSafeArea())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Verbindung wird hergestellt …")
    }
}

/// Ladebildschirm „Daten aktualisieren“ (nach der Anmeldung, solange die Stammdaten neu geladen werden). Nach der
/// Vorlage (iPhone 402 × 874 pt) nachgemessen: Systemhintergrund, Marke oben mittig (Mitte bei 170 pt, 62 pt breit),
/// darunter grauer Text 17 pt medium (Mitte bei 220 pt), mittig eine Uhr als Fortschritt (Kreis 76 pt, Kontur 2,5 pt,
/// ein blattförmiger Zeiger, der sich dreht; Mitte bei 333 pt) und darunter der kleine Systemladekreis (Mitte bei 455 pt).
/// Die Lagen sind Bruchteile der Bildschirmhöhe, damit der Aufbau auf anderen Geräten gleich wirkt.
struct Datenaktualisierung: View {
    /// Mitten in Bruchteilen der Bildschirmhöhe (Vorlage: 874 pt)
    private static let lageMarke: CGFloat = 227 / 874
    private static let lageText: CGFloat = 289 / 874
    private static let lageUhr: CGFloat = 437 / 874
    private static let lageLadekreis: CGFloat = 597 / 874
    /// Marke wie im Startbildschirm (Rahmen 80 × 64 pt), auf 100 pt Breite (sichtbare Marke etwa 80 pt wie in der Vorlage)
    private static let markeBreite: CGFloat = 100
    private static let markeHoehe: CGFloat = 100 * Startbildschirm.hoehe / Startbildschirm.breite

    var body: some View {
        GeometryReader { geo in
            let h = geo.size.height
            let mitteX = geo.size.width / 2
            ZStack {
                Image("Startlogo")
                    .resizable()
                    .scaledToFit()
                    .frame(width: Self.markeBreite, height: Self.markeHoehe)
                    .position(x: mitteX, y: h * Self.lageMarke)
                Text("Daten aktualisieren")
                    .font(.system(size: 17, weight: .medium))
                    .foregroundStyle(Color(red: 0x8E / 255, green: 0x8E / 255, blue: 0x93 / 255))
                    .position(x: mitteX, y: h * Self.lageText)
                Ladeuhr()
                    .frame(width: 101, height: 101)
                    .position(x: mitteX, y: h * Self.lageUhr)
                ProgressView()
                    .progressViewStyle(.circular)
                    .controlSize(.large)
                    .tint(Color(uiColor: .systemGray))
                    .position(x: mitteX, y: h * Self.lageLadekreis)
            }
        }
        .ignoresSafeArea()
        .background(Color(uiColor: .systemBackground).ignoresSafeArea())
        .contentShape(Rectangle())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Daten aktualisieren")
    }
}

/// Uhr als Fortschrittsanzeige: Kreis mit Kontur und ein einziger, spitz zulaufender Zeiger (blattförmig) von der Mitte
/// aus, der sich gleichmäßig dreht (Ausgangslage nach rechts oben).
struct Ladeuhr: View {
    /// Sekunden je Umdrehung
    var umlauf: Double = 1.6

    var body: some View {
        TimelineView(.animation) { kontext in
            let t = kontext.date.timeIntervalSinceReferenceDate
            let winkel = 45 + (t.truncatingRemainder(dividingBy: umlauf) / umlauf) * 360
            GeometryReader { geo in
                let d = min(geo.size.width, geo.size.height)
                let kontur: CGFloat = 2.5
                ZStack {
                    Circle()
                        .inset(by: kontur / 2)
                        .stroke(Color.primary, lineWidth: kontur)
                    Uhrzeiger()
                        .fill(Color.primary)
                        .frame(width: d * 0.075, height: d * 0.94)
                        .rotationEffect(.degrees(winkel))
                }
                .frame(width: geo.size.width, height: geo.size.height)
            }
        }
    }
}

/// Blattförmiger Zeiger: Die untere Hälfte des Rahmens bleibt leer, die Spitze liegt oben in der Mitte, die Wurzel in der
/// Rahmenmitte (Drehpunkt) – so dreht sich der Zeiger mit `rotationEffect` um den Mittelpunkt der Uhr.
struct Uhrzeiger: Shape {
    func path(in rect: CGRect) -> Path {
        let mx = rect.midX
        let wurzel = CGPoint(x: mx, y: rect.midY)
        let spitze = CGPoint(x: mx, y: rect.minY)
        let laenge = wurzel.y - spitze.y
        let halbeBreite = rect.width / 2
        // Breiteste Stelle bei etwa 60 % der Länge, zur Spitze schlank auslaufend
        let hoeheBauch = wurzel.y - laenge * 0.6
        var p = Path()
        p.move(to: wurzel)
        p.addCurve(to: spitze,
                   control1: CGPoint(x: mx + halbeBreite, y: hoeheBauch + laenge * 0.1),
                   control2: CGPoint(x: mx + halbeBreite * 0.35, y: spitze.y + laenge * 0.2))
        p.addCurve(to: wurzel,
                   control1: CGPoint(x: mx - halbeBreite * 0.35, y: spitze.y + laenge * 0.2),
                   control2: CGPoint(x: mx - halbeBreite, y: hoeheBauch + laenge * 0.1))
        p.closeSubpath()
        return p
    }
}

/// Tab-Leiste: Start, Stundenplan, Mitteilungen, Profil.
/// Ab iOS 26 die Systemleiste (Liquid Glass; auf dem iPad schwebend oben, auf dem iPhone unten),
/// davor eine eigene schwebende Glaskapsel – auf dem iPad oben mittig, auf dem iPhone unten.
@MainActor
struct AppTabView: View {
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.horizontalSizeClass) private var groessenklasse
    /// Bereits geöffnete Reiter (eigene Leiste: erst beim ersten Öffnen laden, danach Zustand behalten)
    @State private var besucht: Set<AppReiter> = []

    private var istBreit: Bool { groessenklasse == .regular }

    init() {
        // Systemleiste (iOS 26): kräftigere Beschriftung – muss vor dem Anlegen der Leiste gesetzt sein
        if #available(iOS 26.0, *) {
            Leistenaussehen.anwenden()
        }
    }

    /// Auswahl des Reiters über AppZustand: erneutes Antippen von „Stundenplan“ führt zur heutigen Woche zurück.
    private var reiterBindung: Binding<AppReiter> {
        Binding(get: { zustand.reiter }, set: { zustand.reiterWaehlen($0) })
    }

    var body: some View {
        if #available(iOS 26.0, *) {
            systemLeiste
        } else {
            eigeneLeiste
        }
    }

    // MARK: - iOS 26: Systemleiste

    private var systemLeiste: some View {
        TabView(selection: reiterBindung) {
            StartView()
                .tint(Farben.akzent)
                .tabItem {
                    // Umrisse wie im Original (die Systemleiste füllt Symbole sonst)
                    Label {
                        Text(AppReiter.start.titel)
                    } icon: {
                        Leistensymbole.schule
                    }
                }
                .tag(AppReiter.start)
            StundenplanView()
                .tint(Farben.akzent)
                .tabItem {
                    Label {
                        Text(AppReiter.stundenplan.titel)
                    } icon: {
                        Leistensymbole.kalender(tag: Leistensymbole.heutigerTag)
                    }
                }
                .tag(AppReiter.stundenplan)
            MitteilungenView()
                .tint(Farben.akzent)
                .tabItem {
                    // Umrisse wie im Original (die Systemleiste füllt Symbole sonst)
                    Label {
                        Text(AppReiter.mitteilungen.titel)
                    } icon: {
                        Leistensymbole.umschlag
                    }
                }
                .badge(zustand.ungelesen)
                .tag(AppReiter.mitteilungen)
            ProfilView()
                .tint(Farben.akzent)
                .tabItem {
                    // Umrisse wie im Original (die Systemleiste füllt Symbole sonst)
                    Label {
                        Text(AppReiter.profil.titel)
                    } icon: {
                        Leistensymbole.person
                    }
                }
                .tag(AppReiter.profil)
        }
        // iPad: aktiver Reiter orange wie in der Vorlage; iPhone: dunkel bzw. weiß
        .tint(istBreit ? Farben.akzent : Farben.leisteAktiv)
    }

    // MARK: - Bis iOS 18: eigene Glaskapsel

    @ViewBuilder
    private func inhalt(_ reiter: AppReiter) -> some View {
        switch reiter {
        case .start: StartView()
        case .stundenplan: StundenplanView()
        case .mitteilungen: MitteilungenView()
        case .profil: ProfilView()
        }
    }

    /// Alle geöffneten Reiter liegen übereinander, sichtbar ist nur der gewählte (Zustand bleibt erhalten).
    private var reiterStapel: some View {
        ZStack {
            ForEach(AppReiter.allCases, id: \.self) { reiter in
                let aktiv = zustand.reiter == reiter
                if aktiv || besucht.contains(reiter) {
                    inhalt(reiter)
                        .opacity(aktiv ? 1 : 0)
                        .allowsHitTesting(aktiv)
                        .accessibilityHidden(!aktiv)
                        .zIndex(aktiv ? 1 : 0)
                }
            }
        }
        .onAppear { besucht.insert(zustand.reiter) }
        .onChange(of: zustand.reiter) { _, neu in besucht.insert(neu) }
    }

    @ViewBuilder
    private var eigeneLeiste: some View {
        if istBreit {
            // iPad: Kapsel oben mittig in der Zeile der Navigationsleiste (links Konto, rechts Knöpfe)
            reiterStapel
                .overlay(alignment: .top) {
                    KopfTabLeiste(auswahl: reiterBindung, ungelesen: zustand.ungelesen)
                        .padding(.top, 5)
                }
        } else {
            untereLeiste
        }
    }

    private var untereLeiste: some View {
        GeometryReader { geo in
            // Bei eingeblendeter Tastatur wächst der Abstand unten stark: dann Leiste ausblenden
            let tastatur = geo.safeAreaInsets.bottom > 120
            let unten = tastatur ? 0 : geo.safeAreaInsets.bottom
            // wie .tabbar: max(10px, Sicherheitsabstand - 14px) über dem Rand
            let abstand = max(10, unten - 14)
            let einzug = tastatur ? 0 : max(0, abstand + GlasTabLeiste.hoehe - unten + 8)
            reiterStapel
                .safeAreaInset(edge: .bottom, spacing: 0) {
                    Color.clear.frame(height: einzug)
                }
                .overlay(alignment: .bottom) {
                    GlasTabLeiste(auswahl: reiterBindung, ungelesen: zustand.ungelesen)
                        .padding(.bottom, abstand)
                        .frame(maxHeight: .infinity, alignment: .bottom)
                        .ignoresSafeArea(.container, edges: .bottom)
                        .opacity(tastatur ? 0 : 1)
                        .allowsHitTesting(!tastatur)
                }
        }
    }
}
