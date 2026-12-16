import QuickLook
import SwiftUI

/// Mitteilungen nach Vorlage (109/142, nachgemessen bei 2,288 px/pt – iPhone 16 Pro, 402 pt): oben links der runde Glasknopf
/// „Konto wechseln“, mittig der Titel „Mitteilungen“ (18 pt Medium, #CBCFD4), rechts die runden Glasknöpfe Suche und „+“
/// (Menü „An wen soll die Mitteilung gesendet werden?“ mit „Kolleg*innen“ und „Individuell“), 12 pt Abstand; darunter die
/// Reiter „Posteingang | Gesendet | Entwürfe“ (17,5 pt Medium, gewählt weiß, sonst #CCD0D5) und die Liste (Avatar 44 pt mit
/// Initiale, Absender, Betreff, Vorschau, Büroklammer bei Anhängen).
struct MitteilungenView: View {
    enum Ordner: String, CaseIterable, Identifiable {
        case eingang
        case gesendet
        case entwuerfe

        var id: String { rawValue }

        var titel: String {
            switch self {
            case .eingang: return "Posteingang"
            case .gesendet: return "Gesendet"
            case .entwuerfe: return "Entwürfe"
            }
        }

        var symbol: String {
            switch self {
            case .eingang: return "tray"
            case .gesendet: return "paperplane"
            case .entwuerfe: return "doc"
            }
        }

        /// Parameter "ordner" der API (nil = Posteingang)
        var apiWert: String? {
            switch self {
            case .eingang: return nil
            case .gesendet: return "gesendet"
            case .entwuerfe: return "entwuerfe"
            }
        }
    }

    @EnvironmentObject var zustand: AppZustand
    @Environment(\.horizontalSizeClass) private var groessenklasse
    @State private var ordner: Ordner = .eingang
    @State private var liste: [Mitteilung] = []
    @State private var geladen = false
    @State private var fehler: String? = nil
    @State private var suche = ""
    /// Neue Mitteilung bzw. Antwort (Blatt mit Empfängerauswahl und Editor)
    @State private var verfassen: Verfassen? = nil
    /// Geöffnete Mitteilung (Detail)
    @State private var pfad: [Int] = []
    /// Liste wird (neu) geladen – Ladebalken unter der Kopfzeile
    @State private var laedt = false
    /// Wischgeste „Löschen“: Rückfrage vor dem Löschen
    @State private var loeschenFrage: Mitteilung? = nil

    private var gefiltert: [Mitteilung] {
        guard !suche.isEmpty else { return liste }
        return liste.filter {
            $0.betreff.localizedCaseInsensitiveContains(suche) || $0.text.localizedCaseInsensitiveContains(suche) ||
                $0.absender.localizedCaseInsensitiveContains(suche) || $0.empfaenger.contains { $0.localizedCaseInsensitiveContains(suche) }
        }
    }

    private var rand: CGFloat { groessenklasse == .compact ? 16 : 20 }

    /// Farben nach Vorlage (dunkel nachgemessen; hell wie die übrigen Seiten).
    static let titelFarbe = Color(hell: 0x5D727F, dunkel: 0xC0C7CE)
    static let reiterAktiv = Color(hell: 0x253746, dunkel: 0xFFFFFF)
    static let reiterInaktiv = Color(hell: 0x6B7A85, dunkel: 0xC0C7CE)
    static let platzhalterFarbe = Color(hell: 0x8A949C, dunkel: 0x6C6C6C)
    /// Hellmodus nach Vorlage (3 px/pt): Titel und nicht gewählte Reiter #627280, gewählter Reiter und „+“ orange #EC6B43,
    /// Lupe schwarz, Platzhalter neutralgrau #909193, Kontosymbol #7D8995; dunkel unverändert.
    static let titelFarbeListe = Color(hell: 0x627280, dunkel: 0xC0C7CE)
    static let reiterAktivListe = Color(hell: 0xEC6B43, dunkel: 0xFFFFFF)
    static let reiterInaktivListe = Color(hell: 0x627280, dunkel: 0xC0C7CE)
    static let plusFarbe = Color(hell: 0xEC6B43, dunkel: 0xF2F4F6)
    static let lupenFarbe = Color(hell: 0x000000, dunkel: 0xF2F4F6)
    static let platzhalterListe = Color(hell: 0x909193, dunkel: 0x6C6C6C)
    static let kontoFarbe = Color(hell: 0x7D8995, dunkel: 0x8D949C)
    /// Hellmodus: senkrechter Verlauf hinter der ganzen Seite (oben #F3F4F6, unten #DCDEE4)
    static let verlaufOben = Color(hexWert: 0xF3F4F6)
    static let verlaufUnten = Color(hexWert: 0xDCDEE4)

    @Environment(\.colorScheme) private var schema
    private var hell: Bool { schema == .light }

    /// Seitenhintergrund: dunkel schwarz wie bisher, hell der graue Verlauf der Vorlage
    @ViewBuilder
    private var seitengrund: some View {
        if hell {
            LinearGradient(colors: [Self.verlaufOben, Self.verlaufUnten], startPoint: .top, endPoint: .bottom)
        } else {
            Farben.leiste
        }
    }

    var body: some View {
        NavigationStack(path: $pfad) {
            VStack(spacing: 0) {
                kopf
                inhalt
            }
            .background(seitengrund.ignoresSafeArea())
            .toolbar(.hidden, for: .navigationBar)
            .task(id: ordner) { await laden() }
            .task {
                // Nur mit Startargumenten (Bildschirmfotos): gleich das Blatt „Mitteilung verfassen“ öffnen
                guard Startsteuerung.ist("verfassen"), verfassen == nil else { return }
                try? await Task.sleep(nanoseconds: 800_000_000)
                verfassen = Verfassen(typ: .individuell, direktEditor: !zustand.istKollegium)
            }
            .navigationDestination(for: Int.self) { id in
                if let m = liste.first(where: { $0.id == id }) {
                    MitteilungDetailView(mitteilung: m, gesendet: ordner != .eingang, gelesen: { gelesenMarkiert($0) },
                                         antworten: { vorlage in verfassen = vorlage },
                                         geloescht: { entfernt($0) },
                                         ungelesen: { ungelesenMarkiert($0) })
                        .environmentObject(zustand)
                } else {
                    ContentUnavailableView("Mitteilung nicht gefunden", systemImage: "envelope")
                }
            }
            // Am iPhone dasselbe randlose 90-%-Blatt wie die Stundendetails
            .detailPraesentation(item: $verfassen, breit: groessenklasse == .regular, art: .formular) { v in
                MitteilungVerfassenView(start: v) {
                    if ordner != .eingang { Task { await laden() } }
                }
                .environmentObject(zustand)
            }
            .confirmationDialog("Mitteilung löschen?", isPresented: Binding(get: { loeschenFrage != nil }, set: { if !$0 { loeschenFrage = nil } }),
                                titleVisibility: .visible, presenting: loeschenFrage) { m in
                Button(ordner == .entwuerfe ? "Entwurf löschen" : "Löschen", role: .destructive) { Task { await loeschen(m) } }
                Button("Abbrechen", role: .cancel) {}
            } message: { m in
                Text(m.betreff.isEmpty ? "(ohne Betreff)" : m.betreff)
            }
        }
    }

    // MARK: - Kopf (Vorlage, Dunkelmodus 3 px/pt)

    /// Vorlage: Knöpfe 44 pt am oberen sicheren Rand, links „Konto wechseln“, rechts „+“, mittig „Mitteilungen“ (17 pt
    /// halbfett, #C0C7CE); 10 pt darunter das Suchfeld (Kapsel 44 pt), dann die Reiter (Versalhöhe 28,7 pt unter dem
    /// Suchfeld) und 34 pt unter deren Grundlinie die erste Karte.
    private var kopf: some View {
        VStack(alignment: .leading, spacing: 0) {
            ZStack {
                Text("Mitteilungen")
                    .font(.system(size: 17, weight: .semibold))
                    .foregroundStyle(Self.titelFarbeListe)
                    .lineLimit(1)
                    .accessibilityAddTraits(.isHeader)
                HStack(spacing: 12) {
                    KontoMenue {
                        Glasrund {
                            // Hell (Vorlage): Symbol 29,5 pt, Mitte 38 pt vom Rand
                            KontoSymbol(groesse: hell ? 29.5 : 26, farbe: Self.kontoFarbe)
                                .offset(x: hell ? -1.7 : 0, y: hell ? -0.33 : 0)
                        }
                    }
                    Spacer(minLength: 8)
                    neuKnopf
                }
            }
            // Hell (Vorlage): Suchfeld 0,33 pt und Reiter 0,67 pt höher, die Karte bleibt bei 234 pt
            suchfeld
                .padding(.top, hell ? 9.97 : 10.3)
            ordnerReiter
                .padding(.leading, 32 - rand)
                .padding(.top, hell ? 24.17 : 24.5)
        }
        .padding(.horizontal, rand)
        .padding(.top, 0)
        .padding(.bottom, hell ? 24.67 : 24)
        .background(hell ? Color.clear : Farben.leiste)
        .overlay(alignment: .bottom) {
            Ladebalken(aktiv: laedt || !geladen)
        }
    }

    /// Suchfeld immer sichtbar (Vorlage): gläserne Kapsel 44 pt über die ganze Breite (116,7 bis 159,3 pt), filtert beim Tippen.
    private var suchfeld: some View {
        GlasSuchfeld(text: $suche, platzhalter: "Inhalt oder Person suchen", lupenFarbe: Self.lupenFarbe,
                     platzhalterFarbe: Self.platzhalterListe, schrift: hell ? 17.4 : 17,
                     lupeLinks: hell ? 13.33 : 14, lupeAbstand: hell ? 8.3 : 9.3, lupeHoehe: hell ? -0.33 : 0)
    }

    /// „Neu“: Menü „An wen soll die Mitteilung gesendet werden?“ – Kolleg*innen bzw. Individuell. Schüler*innen und
    /// Eltern schreiben nur individuell (an die erlaubten Lehrkräfte).
    @ViewBuilder
    private var neuKnopf: some View {
        if zustand.istKollegium {
            Menu {
                Section("An wen soll die Mitteilung gesendet werden?") {
                    Button("Kolleg*innen") { verfassen = Verfassen(typ: .kollegium) }
                    Button("Individuell") { verfassen = Verfassen(typ: .individuell) }
                }
            } label: {
                Glasrund {
                    Tablersymbol(name: "TablerPlus")
                        .foregroundStyle(Self.plusFarbe)
                }
            }
            .tint(Color.primary)
            .accessibilityLabel("Neue Mitteilung")
        } else {
            Button {
                verfassen = Verfassen(typ: .individuell, direktEditor: true)
            } label: {
                Glasrund {
                    Tablersymbol(name: "TablerPlus")
                        .foregroundStyle(Self.plusFarbe)
                }
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Neue Mitteilung")
        }
    }

    /// Reiter „Posteingang  Gesendet  Entwürfe“ nebeneinander (17 pt halbfett, 26,7 pt Abstand); der gewählte weiß.
    private var ordnerReiter: some View {
        // Hell (Vorlage): 24 pt Abstand
        HStack(spacing: hell ? 24 : 26.7) {
            ForEach(Ordner.allCases) { o in
                Button {
                    guard ordner != o else { return }
                    ordner = o
                } label: {
                    Text(o.titel)
                        .font(.system(size: 17, weight: .semibold))
                        .foregroundStyle(ordner == o ? Self.reiterAktivListe : Self.reiterInaktivListe)
                        .lineLimit(1)
                        .fixedSize()
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(ordner == o ? .isSelected : [])
            }
            Spacer(minLength: 0)
        }
    }

    // MARK: - Liste

    private var inhalt: some View {
        List {
            if let fehler {
                Fehlerhinweis(text: fehler)
                    .listRowInsets(EdgeInsets(top: 8, leading: rand, bottom: 8, trailing: rand))
                    .listRowSeparator(.hidden)
                    .listRowBackground(Color.clear)
            }
            // Vorlage: alle Mitteilungen eines Ordners als Zeilen in EINER gemeinsamen Karte (26 pt Ecken, #1C1C1E),
            // getrennt durch feine Linien ab der Textspalte
            let zeilen = gefiltert
            ForEach(Array(zeilen.enumerated()), id: \.element.id) { index, m in
                Button {
                    if ordner == .entwuerfe {
                        verfassen = Verfassen.ausEntwurf(m, kollegium: zustand.istKollegium)
                    } else {
                        pfad.append(m.id)
                    }
                } label: {
                    Mitteilungszeile(mitteilung: m, gesendet: ordner != .eingang, trennlinie: index > 0)
                        .contentShape(Rectangle())
                }
                .buttonStyle(MitteilungskartenStil(oben: index == 0, unten: index == zeilen.count - 1))
                .listRowInsets(EdgeInsets(top: 0, leading: rand, bottom: 0, trailing: rand))
                .listRowBackground(
                    Kartenstueck(oben: index == 0, unten: index == zeilen.count - 1)
                        .padding(.horizontal, rand)
                )
                .listRowSeparator(.hidden)
                .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                    Button {
                        loeschenFrage = m
                    } label: {
                        Label("Löschen", systemImage: "trash")
                    }
                    .tint(Farben.entfallRand)
                }
                .swipeActions(edge: .leading, allowsFullSwipe: true) {
                    if ordner == .eingang {
                        Button {
                            Task { await gelesenUmschalten(m) }
                        } label: {
                            if m.ungelesen {
                                Label("Gelesen", systemImage: "envelope.open")
                            } else {
                                Label("Ungelesen", systemImage: "envelope.badge")
                            }
                        }
                        .tint(Color(hexWert: 0x4E7FA8))
                    }
                }
                .contextMenu {
                    if ordner == .eingang {
                        Button {
                            Task { await gelesenUmschalten(m) }
                        } label: {
                            Label(m.ungelesen ? "Als gelesen markieren" : "Als ungelesen markieren",
                                  systemImage: m.ungelesen ? "envelope.open" : "envelope.badge")
                        }
                    }
                    Button(role: .destructive) {
                        loeschenFrage = m
                    } label: {
                        Label("Löschen", systemImage: "trash")
                    }
                }
            }
        }
        .listStyle(.plain)
        .scrollContentBackground(.hidden)
        .background(hell ? Color.clear : Farben.leiste)
        .environment(\.defaultMinListRowHeight, 0)
        // Vorlage: Oberkante der Karte 234 pt (Bildschirm), unten Luft über der Tab-Leiste
        .contentMargins(.top, 5, for: .scrollContent)
        .overlay {
            if geladen && gefiltert.isEmpty && fehler == nil {
                ContentUnavailableView(suche.isEmpty ? "Keine Mitteilungen" : "Keine Treffer", systemImage: "tray",
                                       description: Text(leertext))
            }
        }
        .refreshable { await laden() }
    }

    private var leertext: String {
        if !suche.isEmpty { return "Keine Mitteilung passt zu „\(suche)“." }
        switch ordner {
        case .eingang: return "Ihr Posteingang ist leer."
        case .gesendet: return "Noch nichts gesendet."
        case .entwuerfe: return "Keine Entwürfe."
        }
    }

    private func laden() async {
        laedt = true
        defer { laedt = false }
        do {
            let neu = try await zustand.api.mitteilungen(ordner: ordner.apiWert)
            liste = neu
            fehler = nil
            if ordner == .eingang {
                zustand.ungelesen = neu.filter(\.ungelesen).count
            }
            // Nur mit Startargumenten (Bildschirmfotos): die Mitteilung mit Anhang (sonst die erste) öffnen
            if Startsteuerung.ist("mitteilung"), pfad.isEmpty, let m = neu.first(where: { !$0.anhaenge.isEmpty }) ?? neu.first {
                pfad = [m.id]
            }
        } catch {
            if let text = zustand.fehlertext(error) { fehler = text }
        }
        geladen = true
    }

    private func gelesenMarkiert(_ id: Int) {
        if let i = liste.firstIndex(where: { $0.id == id }), liste[i].gelesen == nil {
            liste[i].gelesen = Datumsformat.iso(Date())
            zustand.ungelesen = max(0, zustand.ungelesen - 1)
        }
    }

    /// Im Detail als ungelesen markiert: Liste und Zähler anpassen.
    private func ungelesenMarkiert(_ id: Int) {
        if let i = liste.firstIndex(where: { $0.id == id }), liste[i].gelesen != nil {
            liste[i].gelesen = nil
            zustand.ungelesen += 1
        }
    }

    /// Wischgeste: gelesen bzw. ungelesen markieren.
    private func gelesenUmschalten(_ m: Mitteilung) async {
        do {
            if m.ungelesen {
                try await zustand.api.alsGelesenMarkieren(m.id)
                gelesenMarkiert(m.id)
            } else {
                try await zustand.api.alsUngelesenMarkieren(m.id)
                ungelesenMarkiert(m.id)
            }
        } catch {
            if let text = zustand.fehlertext(error) { fehler = text }
        }
    }

    /// Im Detail gelöscht: aus der Liste entfernen und zurück.
    private func entfernt(_ id: Int) {
        if let m = liste.first(where: { $0.id == id }), ordner == .eingang && m.ungelesen {
            zustand.ungelesen = max(0, zustand.ungelesen - 1)
        }
        pfad.removeAll()
        liste.removeAll { $0.id == id }
    }

    private func loeschen(_ m: Mitteilung) async {
        do {
            try await zustand.api.mitteilungLoeschen(m.id)
            liste.removeAll { $0.id == m.id }
            if ordner == .eingang && m.ungelesen {
                zustand.ungelesen = max(0, zustand.ungelesen - 1)
            }
        } catch {
            if let text = zustand.fehlertext(error) { fehler = text }
        }
    }
}

/// Anzeige des Datums in der Liste: heute mit Uhrzeit, sonst Tag und Monat (z. B. „27. Nov.“).
func mitteilungsdatum(_ erstellt: String) -> String {
    guard let d = Datumsformat.datum(erstellt) else { return erstellt }
    if Datumsformat.kalender.isDateInToday(d) && erstellt.count >= 16 {
        return Datumsformat.anzeige(d, "HH:mm")
    }
    return Datumsformat.anzeige(d, "d. MMM")
}

/// „19.01.26 | 07:24“ im Detail (Vorlage 145).
func mitteilungsdatumLang(_ erstellt: String) -> String {
    guard let d = Datumsformat.datum(erstellt) else { return erstellt }
    let tag = Datumsformat.anzeige(d, "dd.MM.yy")
    guard erstellt.count >= 16 else { return tag }
    let zeit = String(erstellt.dropFirst(11).prefix(5))
    return "\(tag) | \(zeit)"
}

/// Zeile der gemeinsamen Mitteilungskarte (Vorlage, Dunkelmodus 3 px/pt): Karte #1C1C1E mit 26 pt Ecken, 16 pt vom Rand;
/// Zeilenabstand 84,3 pt. Grauer Avatar 44 pt (#838E9A, Initiale weiß) 32 pt vom Kartenrand und 12 pt unter der Zeilenoberkante,
/// links davon Platz für den Punkt „ungelesen“; Textspalte 12,3 pt daneben: Absender 17 pt, Betreff und Vorschau 15 pt
/// (#E4E5EA), Grundlinien 20,7 und 20 pt auseinander; rechts in der ersten Zeile das Datum 15 pt, 17,7 pt vom Kartenrand, bei
/// Anhängen davor die Büroklammer (7,3 pt Abstand). Trennlinie 1 pt #383D42 von der Textspalte bis 20,3 pt vor dem Kartenrand.
struct Mitteilungszeile: View {
    let mitteilung: Mitteilung
    let gesendet: Bool
    /// Linie über der Zeile (alle außer der ersten)
    var trennlinie: Bool = false

    private var name: String {
        if gesendet {
            if !mitteilung.empfaengerText.isEmpty { return "An: " + mitteilung.empfaengerText }
            return mitteilung.empfaenger.isEmpty ? "Ohne Empfänger" : "An: " + mitteilung.empfaenger.joined(separator: ", ")
        }
        return mitteilung.absender.isEmpty ? "Unbekannt" : mitteilung.absenderKuerzel
    }

    private var ungelesen: Bool { !gesendet && mitteilung.ungelesen }

    static let ecken: CGFloat = 26
    static let avatarLinks: CGFloat = 32
    static let avatarGroesse: CGFloat = 44
    static let textAbstand: CGFloat = 12.3
    static let rechts: CGFloat = 17.7
    static let linieRechts: CGFloat = 20.3
    static let hoehe: CGFloat = 84.33
    static let textFarbe = Color(hell: 0x43515E, dunkel: 0xE4E5EA)
    static let klammerFarbe = Color(hell: 0x6B7A85, dunkel: 0xC8C9D0)
    static let linienFarbe = Color(hell: 0xE4E7EA, dunkel: 0x383D42)
    static let avatarFarbe = Color(hexWert: 0x838E9A)

    private var buchstabe: String {
        let quelle = gesendet ? (mitteilung.empfaenger.first ?? "?") : mitteilung.absenderKuerzel
        return quelle.first.map { String($0).uppercased() } ?? "?"
    }

    var body: some View {
        HStack(alignment: .top, spacing: Self.textAbstand) {
            Text(buchstabe)
                .font(.system(size: 17.5))
                .foregroundStyle(.white)
                .frame(width: Self.avatarGroesse, height: Self.avatarGroesse)
                .background(Self.avatarFarbe, in: Circle())
                .overlay(alignment: .leading) {
                    // Ungelesen: oranger Punkt links neben dem Avatar (mittig im Rand vor dem Avatar)
                    if ungelesen {
                        Circle()
                            .fill(Farben.akzent)
                            .frame(width: 10, height: 10)
                            .offset(x: -21)
                    }
                }
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2.2) {
                HStack(alignment: .firstTextBaseline, spacing: 0) {
                    Text(name)
                        .font(.system(size: 17, weight: ungelesen ? .semibold : .regular))
                        .foregroundStyle(Self.textFarbe)
                        .lineLimit(1)
                    Spacer(minLength: 6)
                    if !mitteilung.anhaenge.isEmpty {
                        Image(systemName: "paperclip")
                            .font(.system(size: 17, weight: .regular))
                            .foregroundStyle(Self.klammerFarbe)
                            .padding(.trailing, 7.3)
                            .accessibilityLabel("Mit Anhang")
                    }
                    Text(mitteilungsdatum(mitteilung.erstellt))
                        .font(.system(size: 15))
                        .foregroundStyle(Self.textFarbe)
                        .lineLimit(1)
                        .fixedSize()
                }
                HStack(spacing: 6) {
                    if mitteilung.wichtig {
                        Image(systemName: "exclamationmark.circle.fill")
                            .foregroundStyle(Farben.entfallRand)
                    }
                    Text(mitteilung.betreff.isEmpty ? "(ohne Betreff)" : mitteilung.betreff)
                        .foregroundStyle(Self.textFarbe)
                        .lineLimit(1)
                }
                .font(.system(size: 15))
                Text(mitteilung.text.replacingOccurrences(of: "\n", with: " "))
                    .font(.system(size: 15))
                    .foregroundStyle(Self.textFarbe)
                    .lineLimit(1)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.leading, Self.avatarLinks)
        .padding(.trailing, Self.rechts)
        .padding(.top, 12)
        .padding(.bottom, 11.5)
        .frame(maxWidth: .infinity, minHeight: Self.hoehe, alignment: .topLeading)
        .overlay(alignment: .top) {
            if trennlinie {
                Rectangle()
                    .fill(Self.linienFarbe)
                    .frame(height: 1)
                    .padding(.leading, Self.avatarLinks + Self.avatarGroesse + Self.textAbstand)
                    .padding(.trailing, Self.linieRechts)
                    .offset(y: -0.5)
            }
        }
        .accessibilityElement(children: .combine)
    }
}

/// Abschnitt der gemeinsamen Mitteilungskarte: oben bzw. unten mit 26-pt-Ecken, dazwischen gerade Kanten.
struct Kartenstueck: View {
    let oben: Bool
    let unten: Bool
    var farbe: Color = Farben.flaeche
    /// Hell (Vorlage): weicher Schatten nach unten unter der Karte (Schwarz 11,5 %, Unschärfe 3,7 pt, 8,3 pt versetzt), dunkel keiner
    var schatten: Bool = true
    @Environment(\.colorScheme) private var schema

    var body: some View {
        // Schatten nur am unteren Abschnitt: Jede Zeile ist eine eigene Listenzelle, und nach dem Scrollen ordnet die Liste die Zellen neu
        // übereinander an. Ein Schatten je Zeile fiel dann als grauer Streifen auf die nächste Zeile. Der untere Abschnitt wirft den Schatten
        // der ganzen Karte (8,3 pt nach unten versetzt, reicht also nie über seine eigene Oberkante hinaus)
        form
            .shadow(color: .black.opacity(schatten && unten && schema == .light ? 0.115 : 0), radius: 3.7, y: 8.3)
    }

    private var form: some View {
        UnevenRoundedRectangle(topLeadingRadius: oben ? Mitteilungszeile.ecken : 0,
                               bottomLeadingRadius: unten ? Mitteilungszeile.ecken : 0,
                               bottomTrailingRadius: unten ? Mitteilungszeile.ecken : 0,
                               topTrailingRadius: oben ? Mitteilungszeile.ecken : 0,
                               style: .continuous)
            .fill(farbe)
    }
}

/// Zeile der Mitteilungskarte: beim Drücken leicht aufgehellt.
struct MitteilungskartenStil: ButtonStyle {
    var oben = false
    var unten = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .background {
                Kartenstueck(oben: oben, unten: unten, farbe: Color.white.opacity(configuration.isPressed ? 0.06 : 0), schatten: false)
            }
    }
}

// MARK: - Detail (Vorlage 145)

/// Eine Mitteilung lesen: Kopf mit rundem Zurück-Glasknopf und Trennlinie; „Von NEU“ und rechts „19.01.26 | 07:24“,
/// der Betreff groß, der Text, Anhänge als Kapseln (PDF-Symbol und Dateiname, antippen öffnet die Vorschau); unten rechts
/// über der Tab-Leiste ein schwebender runder Glasknopf mit dem Menü der Aktionen (Antworten, Weiterleiten, Löschen …). Wird beim Öffnen als gelesen markiert.
struct MitteilungDetailView: View {
    let mitteilung: Mitteilung
    let gesendet: Bool
    let gelesen: (Int) -> Void
    let antworten: (Verfassen) -> Void
    let geloescht: (Int) -> Void
    var ungelesen: (Int) -> Void = { _ in }
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.dismiss) private var zurueck
    /// Vollständige Mitteilung aus GET /mitteilungen/{id} (nil = Eintrag der Liste)
    @State private var detail: Mitteilung? = nil
    @State private var laedtAnhang: Int? = nil
    @State private var vorschau: URL? = nil
    @State private var fehler: String? = nil
    @State private var loeschenFragen = false
    @State private var bestaetigt: String? = nil
    @State private var arbeitet = false
    @State private var lesestatusOffen = false

    private var m: Mitteilung { detail ?? mitteilung }

    /// „Allen antworten“ nur bei mehreren Empfänger*innen.
    private var darfAllenAntworten: Bool { darfAntworten && m.empfaenger.count > 1 }

    private var darfAntworten: Bool { !gesendet && m.darfAntworten && m.absenderId != 0 }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Button {
                    zurueck()
                } label: {
                    Rundknopf(symbol: "chevron.left", gewicht: .regular, groesse: 19)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Zurück")
                Spacer()
            }
            .padding(.horizontal, 16)
            .padding(.top, 0)
            .padding(.bottom, 10.5)
            .overlay(alignment: .bottom) {
                Rectangle()
                    .fill(Self.trennFarbe)
                    .frame(height: 1)
            }
            .overlay(alignment: .bottom) {
                Ladebalken(aktiv: arbeitet)
            }
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    kopfzeile
                    Text(m.betreff.isEmpty ? "(ohne Betreff)" : m.betreff)
                        .font(.system(size: 20))
                        .foregroundStyle(Self.weiss)
                        .padding(.top, 8)
                        .textSelection(.enabled)
                    if m.wichtig {
                        Plakette(text: "Wichtig", farbe: Farben.entfallRand)
                            .padding(.top, 8)
                    }
                    Text(m.text)
                        .font(.system(size: 15))
                        .foregroundStyle(Self.weiss)
                        .lineSpacing(2)
                        .textSelection(.enabled)
                        .padding(.top, 17)
                    if !m.anhaenge.isEmpty {
                        VStack(spacing: 10) {
                            ForEach(m.anhaenge) { a in
                                Anhangpille(anhang: a, laedt: laedtAnhang == a.id) {
                                    Task { await oeffnen(a) }
                                }
                            }
                        }
                        .padding(.top, 42)
                    }
                    if !gesendet && m.lesebestaetigung {
                        lesebestaetigung
                            .padding(.top, 24)
                    }
                    if let fehler {
                        Fehlerhinweis(text: fehler)
                            .padding(.top, 20)
                    }
                }
                .padding(.horizontal, 24)
                .padding(.top, 24)
                // Platz unter dem Text, damit der schwebende Antwortknopf unten rechts nichts verdeckt
                .padding(.bottom, Self.aktionsKnopf + Self.aktionsAbstand + 24)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .overlay(alignment: .bottomTrailing) {
            aktionen
                .padding(.trailing, Self.aktionsRand)
                .padding(.bottom, Self.aktionsAbstand)
        }
        .background(Farben.blatt.ignoresSafeArea())
        .toolbar(.hidden, for: .navigationBar)
        .quickLookPreview($vorschau)
        .sheet(isPresented: $lesestatusOffen) {
            LesestatusView(mitteilungId: m.id)
                .environmentObject(zustand)
                .presentationDetents([.medium, .large])
        }
        .confirmationDialog("Mitteilung löschen?", isPresented: $loeschenFragen, titleVisibility: .visible) {
            Button("Löschen", role: .destructive) { Task { await loeschen() } }
            Button("Abbrechen", role: .cancel) {}
        }
        .task {
            if let neu = try? await zustand.api.mitteilung(mitteilung.id) { detail = neu }
            guard !gesendet, mitteilung.ungelesen else { return }
            do {
                try await zustand.api.alsGelesenMarkieren(mitteilung.id)
                gelesen(mitteilung.id)
            } catch {
                _ = zustand.fehlertext(error)
            }
        }
    }

    /// Farben der Detailseite (Vorlage 145, dunkel nachgemessen).
    static let weiss = Color(hell: 0x253746, dunkel: 0xFEFDFF)
    static let grau = Color(hell: 0x6B7A85, dunkel: 0xCACCD0)
    static let trennFarbe = Color(hell: 0xE4E7EA, dunkel: 0x353B42)

    /// „Von  NEU“ links, „19.01.26 | 07:24“ rechts (gesendet: „An …“), 15 pt.
    private var kopfzeile: some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Text(gesendet ? "An" : "Von")
                .foregroundStyle(Self.grau)
            Text(gesendet ? (m.empfaengerText.isEmpty ? m.empfaenger.joined(separator: ", ") : m.empfaengerText) : m.absenderKuerzel)
                .foregroundStyle(Self.weiss)
                .lineLimit(2)
            Spacer(minLength: 8)
            Text(mitteilungsdatumLang(m.erstellt))
                .foregroundStyle(Self.grau)
                .lineLimit(1)
                .fixedSize()
        }
        .font(.system(size: 15))
        .accessibilityElement(children: .combine)
    }

    /// Lesebestätigung angefordert: bestätigen bzw. Zeitpunkt der eigenen Bestätigung.
    @ViewBuilder
    private var lesebestaetigung: some View {
        let zeitpunkt = bestaetigt ?? m.bestaetigt
        if let zeitpunkt, !zeitpunkt.isEmpty {
            Label("Lesen bestätigt am \(mitteilungsdatumLang(zeitpunkt))", systemImage: "checkmark.circle")
                .font(.system(size: 15))
                .foregroundStyle(Farben.gedaempft)
        } else {
            Button {
                Task { await bestaetigen() }
            } label: {
                Label("Lesebestätigung senden", systemImage: "envelope.open")
                    .font(.system(size: 16, weight: .medium))
                    .foregroundStyle(Farben.tinte)
                    .padding(.horizontal, 16)
                    .frame(height: 44)
                    .liquidGlas(Capsule())
                    .contentShape(Capsule())
            }
            .buttonStyle(.plain)
            .accessibilityHint("Der Absender hat eine Lesebestätigung angefordert")
        }
    }

    /// Schwebender runder Glasknopf unten rechts über der Tab-Leiste (Vorlage): 48 pt, Pfeil „Antworten“; Antippen öffnet
    /// das Menü mit Antworten, Allen antworten, Weiterleiten, Als ungelesen markieren bzw. Gelesen von und Löschen.
    static let aktionsKnopf: CGFloat = 48
    /// Abstand zur Tab-Leiste bzw. zum unteren sicheren Rand und zum rechten Rand (bündig mit der Tab-Leiste)
    static let aktionsAbstand: CGFloat = 8
    static let aktionsRand: CGFloat = 21

    private var aktionen: some View {
        Menu {
            if darfAntworten {
                Button {
                    Task { await antworte() }
                } label: {
                    Label("Antworten", systemImage: "arrowshape.turn.up.left")
                }
            }
            if darfAllenAntworten {
                Button {
                    Task { await antworte(alle: true) }
                } label: {
                    Label("Allen antworten", systemImage: "arrowshape.turn.up.left.2")
                }
            }
            Button {
                Task { await weiterleiten() }
            } label: {
                Label("Weiterleiten", systemImage: "arrowshape.turn.up.right")
            }
            if gesendet {
                Button {
                    lesestatusOffen = true
                } label: {
                    Label("Gelesen von", systemImage: "checkmark.circle")
                }
            } else {
                Button {
                    Task { await alsUngelesen() }
                } label: {
                    Label("Als ungelesen markieren", systemImage: "envelope.badge")
                }
            }
            Divider()
            Button(role: .destructive) {
                loeschenFragen = true
            } label: {
                Label("Löschen", systemImage: "trash")
            }
        } label: {
            Image(systemName: darfAntworten ? "arrowshape.turn.up.left" : "ellipsis")
                .font(.system(size: 20, weight: .regular))
                .foregroundStyle(Self.weiss)
                .frame(width: Self.aktionsKnopf, height: Self.aktionsKnopf)
                .liquidGlas(Circle(), fuellung: Rundknopf.fuellung)
                .contentShape(Circle())
        }
        .tint(Color.primary)
        .accessibilityLabel(darfAntworten ? "Antworten und weitere Aktionen" : "Weitere Aktionen")
    }

    /// Weiterleiten: der Server legt einen Entwurf „WG: …“ mit den Anhängen an, der im Editor (erst Empfänger wählen) weitergeht.
    private func weiterleiten() async {
        arbeitet = true
        defer { arbeitet = false }
        do {
            let entwurf = try await zustand.api.weiterleiten(m.id)
            antworten(Verfassen.ausEntwurf(entwurf, kollegium: zustand.istKollegium, weiterleiten: true))
        } catch {
            fehler = zustand.fehlertext(error) ?? "Die Mitteilung konnte nicht weitergeleitet werden."
        }
    }

    private func alsUngelesen() async {
        do {
            try await zustand.api.alsUngelesenMarkieren(m.id)
            ungelesen(m.id)
            zurueck()
        } catch {
            fehler = zustand.fehlertext(error)
        }
    }

    private func antworte(alle: Bool = false) async {
        arbeitet = true
        defer { arbeitet = false }
        var start = Verfassen(typ: .antwort)
        start.antwortAuf = m.id
        if let v = try? await zustand.api.antwortvorlage(m.id, alle: alle) {
            start.empfaenger = v.empfaenger
            start.betreff = v.betreff
            start.text = v.text
            if let id = v.antwortAuf { start.antwortAuf = id }
        }
        if start.empfaenger.isEmpty {
            start.empfaenger = [Empfaenger(id: "benutzer:\(m.absenderId)", name: m.absenderKuerzel)]
        }
        if start.betreff.isEmpty {
            start.betreff = m.betreff.hasPrefix("AW:") ? m.betreff : "AW: " + m.betreff
        }
        antworten(start)
    }

    private func bestaetigen() async {
        do {
            try await zustand.api.lesebestaetigungSenden(m.id)
            bestaetigt = Datumsformat.anzeige(Date(), "yyyy-MM-dd HH:mm")
        } catch {
            fehler = zustand.fehlertext(error)
        }
    }

    private func loeschen() async {
        arbeitet = true
        defer { arbeitet = false }
        do {
            try await zustand.api.mitteilungLoeschen(m.id)
            geloescht(m.id)
        } catch {
            fehler = zustand.fehlertext(error)
        }
    }

    /// Anhang laden, als Datei ablegen und in der Vorschau öffnen (Teilen und Sichern über die Vorschau).
    private func oeffnen(_ a: Anhang) async {
        guard laedtAnhang == nil else { return }
        laedtAnhang = a.id
        defer { laedtAnhang = nil }
        do {
            let daten = try await zustand.api.anhangLaden(a.id)
            let ordner = FileManager.default.temporaryDirectory.appendingPathComponent("Anhaenge/\(a.id)", isDirectory: true)
            try FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
            let name = a.name.isEmpty ? "Anhang" : a.name.replacingOccurrences(of: "/", with: "_")
            let datei = ordner.appendingPathComponent(name)
            try daten.write(to: datei, options: .atomic)
            fehler = nil
            vorschau = datei
        } catch {
            fehler = zustand.fehlertext(error) ?? "Der Anhang konnte nicht geladen werden."
        }
    }
}

/// Gesendete Mitteilung: wer hat gelesen bzw. bestätigt (nur für den Absender).
struct LesestatusView: View {
    let mitteilungId: Int
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.dismiss) private var schliessen
    @State private var daten: Lesestatusliste? = nil
    @State private var fehler: String? = nil

    var body: some View {
        NavigationStack {
            List {
                if let fehler {
                    Fehlerhinweis(text: fehler)
                        .listRowBackground(Color.clear)
                }
                if let daten {
                    Section {
                        LabeledContent("Empfänger*innen", value: "\(daten.anzahl)")
                        LabeledContent("Gelesen", value: "\(daten.gelesen)")
                        LabeledContent("Lesen bestätigt", value: "\(daten.bestaetigt)")
                    }
                    Section {
                        ForEach(daten.empfaenger) { e in
                            HStack(alignment: .firstTextBaseline) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(e.name.isEmpty ? "Unbekannt" : e.name)
                                    if !e.rolle.isEmpty {
                                        Text(e.rolle)
                                            .font(.footnote)
                                            .foregroundStyle(Farben.gedaempft)
                                    }
                                }
                                Spacer(minLength: 8)
                                VStack(alignment: .trailing, spacing: 2) {
                                    if let b = e.bestaetigt, !b.isEmpty {
                                        Label("Bestätigt", systemImage: "checkmark.circle.fill")
                                            .foregroundStyle(Color(hexWert: 0x2E9D63))
                                        Text(mitteilungsdatumLang(b))
                                            .font(.footnote)
                                            .foregroundStyle(Farben.gedaempft)
                                    } else if let g = e.gelesen, !g.isEmpty {
                                        Label("Gelesen", systemImage: "envelope.open")
                                        Text(mitteilungsdatumLang(g))
                                            .font(.footnote)
                                            .foregroundStyle(Farben.gedaempft)
                                    } else {
                                        Text("Ungelesen")
                                            .foregroundStyle(Farben.gedaempft)
                                    }
                                }
                                .font(.subheadline)
                            }
                            .accessibilityElement(children: .combine)
                        }
                    }
                } else if fehler == nil {
                    ProgressView()
                        .frame(maxWidth: .infinity)
                        .listRowBackground(Color.clear)
                }
            }
            .navigationTitle("Gelesen von")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Fertig") { schliessen() }
                }
            }
            .refreshable { await laden() }
            .task { await laden() }
        }
    }

    private func laden() async {
        do {
            daten = try await zustand.api.lesestatus(mitteilungId)
            fehler = nil
        } catch {
            fehler = zustand.fehlertext(error) ?? "Der Lesestatus konnte nicht geladen werden."
        }
    }
}

/// Anhang als Kapsel mit feinem Rand (Vorlage 145): 45 pt hoch, Rand 1 pt #82888F, Symbol 18,4 pt vom Rand, Dateiname
/// 15 pt 10,5 pt daneben.
struct Anhangpille: View {
    let anhang: Anhang
    var laedt: Bool = false
    var entfernen: (() -> Void)? = nil
    let antippen: () -> Void

    private var symbol: String {
        if anhang.istPdf { return "doc.richtext" }
        if anhang.istBild { return "photo" }
        return "doc"
    }

    var body: some View {
        HStack(spacing: 12) {
            Button(action: antippen) {
                HStack(spacing: 10.5) {
                    Group {
                        if laedt {
                            ProgressView()
                        } else {
                            Image(systemName: symbol)
                                .font(.system(size: 19, weight: .light))
                                .foregroundStyle(Color(hell: 0x48606F, dunkel: 0xE7E6EB))
                        }
                    }
                    .frame(width: 20, height: 22)
                    Text(anhang.name.isEmpty ? "Anhang" : anhang.name)
                        .font(.system(size: 15))
                        .foregroundStyle(MitteilungDetailView.weiss)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Spacer(minLength: 4)
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            if let entfernen {
                Button(action: entfernen) {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 19))
                        .foregroundStyle(Farben.gedaempft)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Anhang entfernen")
            }
        }
        .padding(.leading, 18.4)
        .padding(.trailing, 14)
        .frame(height: 45)
        .overlay {
            Capsule().strokeBorder(Color(hell: 0xB7C0C7, dunkel: 0x82888F), lineWidth: 1)
        }
        .accessibilityElement(children: .combine)
        .accessibilityLabel("Anhang \(anhang.name)")
    }
}

// MARK: - Glas

/// Suchfeld als Liquid-Glass-Kapsel (Vorlage „Mitteilungen“, auch in den Abwesenheiten): 44 pt hoch, Lupe 19 pt 14 pt vom
/// linken Rand, Platzhalter 17 pt grau ab 41,3 pt; ab iOS 26 echtes Glas (glassEffect), davor Milchglas. X leert die Suche.
struct GlasSuchfeld: View {
    @Binding var text: String
    let platzhalter: String
    /// Fläche im Glas: auf Schwarz #1F1F1F (Vorlage Mitteilungen), auf einem Blatt wie die Kopfknöpfe #3A3A3D
    var fuellung: Color = Glasrund<EmptyView>.fuellung
    var lupenFarbe: Color = Farben.tinte
    var platzhalterFarbe: Color = MitteilungenView.platzhalterFarbe
    var schrift: CGFloat = 17
    var lupeLinks: CGFloat = 14
    var lupeAbstand: CGFloat = 9.3
    var lupeHoehe: CGFloat = 0
    @FocusState private var fokus: Bool

    var body: some View {
        HStack(spacing: 0) {
            // Tabler „search“, 16,67 pt
            Tablersymbol(name: "TablerSuche")
                .foregroundStyle(lupenFarbe)
                .frame(width: 18)
                .offset(y: lupeHoehe)
                .padding(.trailing, lupeAbstand)
                .accessibilityHidden(true)
            TextField("", text: $text, prompt: Text(platzhalter).foregroundStyle(platzhalterFarbe))
                .font(.system(size: schrift))
                .foregroundStyle(Farben.tinte)
                .tint(Farben.akzent)
                .focused($fokus)
                .submitLabel(.search)
                .autocorrectionDisabled()
                .textInputAutocapitalization(.never)
                .accessibilityLabel(platzhalter)
            if !text.isEmpty {
                Button {
                    text = ""
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 17))
                        .foregroundStyle(platzhalterFarbe)
                        .frame(width: 30, height: Detailmass.knopf)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Suche leeren")
            }
        }
        .padding(.leading, lupeLinks)
        .padding(.trailing, text.isEmpty ? 14 : 6)
        .frame(maxWidth: .infinity, minHeight: Detailmass.knopf, maxHeight: Detailmass.knopf)
        .liquidGlas(Capsule(), fuellung: fuellung)
        .contentShape(Capsule())
        .onTapGesture { fokus = true }
    }
}

/// Runder Glasknopf (44 pt) mit Liquid Glass (ab iOS 26, davor Milchglas) wie die Knöpfe der Blattköpfe.
struct Glasrund<Inhalt: View>: View {
    @ViewBuilder let inhalt: () -> Inhalt

    var body: some View {
        inhalt()
            .foregroundStyle(Farben.tinte2)
            .frame(width: Detailmass.knopf, height: Detailmass.knopf)
            .liquidGlas(Circle(), fuellung: Self.fuellung)
            .contentShape(Circle())
    }

    /// Vorlage (dunkel, auf Schwarz): Knopfmitte #1F1F1F; hell reines Glas.
    static var fuellung: Color { Color(hell: 0xFFFFFF, dunkel: 0x1F1F1F, deckkraftHell: 0, deckkraftDunkel: 1) }
}

/// Mehrere runde Symbolknöpfe in einer gemeinsamen Glas-Kapsel (Vorlagen 144/145): Antworten | Löschen,
/// Kamera | Foto | Datei, Lesebestätigung | Antwort nicht erlaubt. Nachgemessen: 48 pt hoch, je Knopf 54 pt breit,
/// Symbolmitten 58 pt auseinander (zwei Knöpfe 112 pt, drei 170 pt breit), kein zusätzlicher Rand.
struct Glasgruppe<Inhalt: View>: View {
    @ViewBuilder let inhalt: () -> Inhalt

    var body: some View {
        HStack(spacing: 4) {
            inhalt()
        }
        .frame(height: 48)
        .liquidGlas(Capsule(), fuellung: Rundknopf.fuellung)
    }
}

/// Symbolknopf in einer Glasgruppe; `aktiv` hebt ihn orange hervor (Schalter).
struct Glasgruppenknopf: View {
    let symbol: String
    let text: String
    var aktiv: Bool = false
    var zusatz: String? = nil
    /// Symbolfarbe (Vorlage 144: #D6DCE1; Detail 145: weiß)
    var farbe: Color = Color(hell: 0x48606F, dunkel: 0xD6DCE1)
    let aktion: () -> Void

    /// Eigene, nach der Vorlage vermessene Zeichnungen der Werkzeugleiste (Kamera 20 × 16 pt, zwei Bilder 20 × 17,33 pt,
    /// Linie 1,35 pt im 22-pt-Feld)
    static let eigen = ["camera": "SymbolKamera", "photo.on.rectangle": "SymbolBilder"]
    /// Tabler-Symbol der Werkzeugleiste (Büroklammer) in der Größe der Vorlage
    static let tabler = ["paperclip": "TablerBueroklammer"]

    @ViewBuilder
    private var zeichen: some View {
        if let name = Self.eigen[symbol] {
            Image(name)
                .renderingMode(.template)
                .resizable()
                .frame(width: 22, height: 22)
                .accessibilityHidden(true)
        } else if let name = Self.tabler[symbol] {
            Tablersymbol(name: name)
        } else {
            Image(systemName: symbol)
                .font(.system(size: 22, weight: .light))
        }
    }

    var body: some View {
        Button(action: aktion) {
            zeichen
                .foregroundStyle(aktiv ? Farben.akzent : farbe)
                .overlay(alignment: .bottomTrailing) {
                    if let zusatz {
                        Image(systemName: zusatz)
                            .font(.system(size: 11, weight: .medium))
                            .foregroundStyle(aktiv ? Farben.akzent : farbe)
                            .background(Circle().fill(Farben.blatt).padding(1))
                            .offset(x: 5, y: 4)
                    }
                }
                .frame(width: 54, height: 48)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(text)
        .accessibilityAddTraits(aktiv ? .isSelected : [])
    }
}
