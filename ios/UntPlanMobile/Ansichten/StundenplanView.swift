import SwiftUI

/// Ansicht des Stundenplans (⋮-Menü „Ansicht“): ein Tag, zwei bzw. drei Tage oder die ganze Woche.
enum Planansicht: String, CaseIterable, Identifiable {
    case tag
    case zweiTage
    case dreiTage
    case woche

    var id: String { rawValue }

    var titel: String {
        switch self {
        case .tag: return "Tag"
        case .zweiTage: return "2 Tage"
        case .dreiTage: return "3 Tage"
        case .woche: return "Woche"
        }
    }

    /// Spalten-Symbol (Vektorgrafik in Assets.xcassets)
    var bild: String {
        switch self {
        case .tag: return "AnsichtTag"
        case .zweiTage: return "AnsichtZweiTage"
        case .dreiTage: return "AnsichtDreiTage"
        case .woche: return "AnsichtWoche"
        }
    }

    /// Zahl der Tage je Seite (Woche: alle Tage der Woche)
    var tage: Int {
        switch self {
        case .tag: return 1
        case .zweiTage: return 2
        case .dreiTage: return 3
        case .woche: return 7
        }
    }
}

/// Stundenplan als Wochenraster nach Uhrzeit: oben Konto-Knopf, Planname als Menü, (i) und ⋮,
/// darunter KW/Monat und Tage, links die Zeitspalte. Wischen blättert wie Seiten zur nächsten bzw.
/// vorherigen Woche (bzw. Tagen); die Ansicht folgt dem Finger, gleitet mit Feder-Animation weiter oder zurück.
/// ⋮-Menü wie in der Vorlage: „Gehe zu Datum“ (Kalender als Popover), Ansicht Tag / 2 Tage / 3 Tage / Woche, Optionen,
/// Hilfe (Legende); (i) nur bei Klassenplänen mit den Klassenlehrkräften.
struct StundenplanView: View {
    @EnvironmentObject var zustand: AppZustand
    @EnvironmentObject var favoriten: Favoriten
    @Environment(\.horizontalSizeClass) private var groessenklasse
    @Environment(\.colorScheme) private var schema
    @State private var datum = Datumsformat.planHeute()
    @State private var auswahl: PlanAuswahl? = nil
    /// Geladene Wochen (Schlüssel: Planart|Element|Montag)
    @State private var plaene: [String: Wochenplan] = [:]
    /// Stand je geladener Woche (zählt bei jedem Neuladen hoch) – das Raster rechnet nur bei neuem Stand neu
    @State private var staende: [String: Int] = [:]
    @State private var laedt = false
    /// Zuletzt geladene Woche (beliebiger Plan): Vorlage für das leere Raster, solange ein neu gewählter Plan lädt
    @State private var leerVorlage: Wochenplan? = nil
    @State private var fehler: String? = nil
    /// Geöffnete Stundendetails (mit allen Stunden derselben Zeit als Reiter)
    @State private var detail: Detailauswahl? = nil
    @State private var gewaehlteAufsicht: Aufsicht? = nil
    @State private var zeigeAuswahl = false
    @State private var zeigeHilfe = false
    /// Klassenlehrkräfte je Klasse (Kürzel) aus /api/app/elemente – für das (i) im Kopf von Klassenplänen
    @State private var klassenleitungen: [String: [String]]? = nil
    @State private var zeigeDatum = false

    /// Zwischenspeicher der Rastermaße (Leistung: sonst beim Wischen in jedem Bild alle Karten aller drei Wochen neu gebaut)
    @State private var rahmenSpeicher = Rahmenspeicher()

    // Blättern
    @State private var verschiebung: CGFloat = 0
    @State private var seitenBreite: CGFloat = 0
    @State private var richtung: Wischrichtung? = nil
    /// Waagrechtes Wischen erkannt: senkrechtes Scrollen des Rasters bis zum Ende der Geste gesperrt (Richtungssperre)
    @State private var senkrechtGesperrt = false
    @State private var blaettert = false
    /// Ziel eines Sprungs über mehrere Seiten („Heute“, „Gehe zu Datum“): ersetzt während der Animation die Nachbarseite
    @State private var sprungZiel: Date? = nil
    @GestureState private var zieht = false
    /// Sperrt das Öffnen von Stunden während und kurz nach einer Wisch- bzw. Scrollbewegung (nicht beobachtet)
    @State private var tippsperre = Tippsperre()
    /// Gewählte Ansicht (bleibt gespeichert)
    @AppStorage("planansicht") private var ansicht: Planansicht = .woche
    /// Eigene Abwesenheiten im eigenen Plan als grauer Balken hinter den Stunden (⋮-Menü, bleibt gespeichert)
    @AppStorage("planAbwesenheiten") private var zeigeAbwesenheiten = true
    /// Eigene Abwesenheiten (Schüler*innen bzw. Kind der Eltern) aus „Meine Abwesenheiten“, je Kennung
    @State private var eigeneAbwesenheiten: [String: Abwesenheitszeitraum] = [:]

    private enum Wischrichtung {
        case waagrecht
        case senkrecht
    }

    private let feder = Animation.spring(response: 0.36, dampingFraction: 0.88)

    private var istBreit: Bool { groessenklasse == .regular }

    /// Tagesweise Ansicht (Tag, 2 Tage, 3 Tage) statt der Woche.
    private var tageModus: Bool { ansicht != .woche }

    private var montag: Date { Datumsformat.montag(datum) }

    private var typ: String {
        if let auswahl { return auswahl.typ }
        let t = zustand.benutzer?.typ ?? ""
        return t.isEmpty ? "klasse" : t
    }

    private var element: String {
        auswahl?.element ?? zustand.benutzer?.element ?? ""
    }

    private func schluessel(_ montag: Date) -> String {
        "\(typ)|\(element)|\(Datumsformat.iso(montag))"
    }

    private var ladeSchluessel: String { schluessel(montag) }

    private var aktuellerPlan: Wochenplan? { plaene[schluessel(montag)] }

    /// Erster angezeigter Tag in der tageweisen Ansicht (Wochenende nur, wenn der Plan es enthält).
    private var tag: Date { ersterSchultag(Datumsformat.kalender.startOfDay(for: datum), richtung: 1) }

    /// Mitte der aktuellen Seite: Montag (Wochenansicht) bzw. erster Tag (tageweise Ansicht).
    private var mitte: Date { tageModus ? tag : montag }

    /// Seitenanfang für ein Datum (Montag bzw. Schultag).
    private func seitenanfang(_ d: Date) -> Date {
        tageModus ? ersterSchultag(Datumsformat.kalender.startOfDay(for: d), richtung: 1) : Datumsformat.montag(d)
    }

    /// Seiten: vorherige, aktuelle, nächste Woche bzw. Tage (oder Sprungziel).
    private var seiten: [Date] {
        var links = nachbar(-1)
        var rechts = nachbar(1)
        if let sprungZiel {
            let ziel = seitenanfang(sprungZiel)
            if ziel < mitte { links = ziel } else if ziel > mitte { rechts = ziel }
        }
        return [links, mitte, rechts]
    }

    /// Ist der Tag ein Schultag der Anzeige? Wochenende nur, wenn der geladene Plan den Tag enthält.
    private func istAnzeigetag(_ d: Date) -> Bool {
        let wochentag = Datumsformat.kalender.component(.weekday, from: d) // 1 = Sonntag, 7 = Samstag
        guard wochentag == 1 || wochentag == 7 else { return true }
        let iso = Datumsformat.iso(d)
        return plaene[schluessel(Datumsformat.montag(d))]?.tage.contains(where: { $0.datum == iso }) == true
    }

    /// Der Tag selbst oder der nächste Schultag in der Richtung.
    private func ersterSchultag(_ d: Date, richtung: Int) -> Date {
        var t = d
        for _ in 0..<3 where !istAnzeigetag(t) {
            t = Datumsformat.tage(richtung, nach: t)
        }
        return t
    }

    /// Angezeigte Tage einer Seite ab ihrem ersten Tag (tageweise Ansicht).
    private func tageDerSeite(_ start: Date) -> [Date] {
        var liste: [Date] = []
        var t = ersterSchultag(start, richtung: 1)
        while liste.count < ansicht.tage {
            liste.append(t)
            t = ersterSchultag(Datumsformat.tage(1, nach: t), richtung: 1)
        }
        return liste
    }

    /// Nächste bzw. vorherige Woche oder Tage (Wochenende nur, wenn der Plan es enthält).
    private func nachbar(_ schritt: Int) -> Date {
        guard tageModus else { return Datumsformat.tage(7 * schritt, nach: montag) }
        if schritt > 0 {
            let letzter = tageDerSeite(tag).last ?? tag
            return ersterSchultag(Datumsformat.tage(1, nach: letzter), richtung: 1)
        }
        var t = tag
        for _ in 0..<ansicht.tage {
            t = ersterSchultag(Datumsformat.tage(-1, nach: t), richtung: -1)
        }
        return t
    }

    /// Ansicht wechseln (⋮-Menü bzw. Antippen eines Tages): Woche → Tage beginnt mit heute (in der Woche) bzw. Montag.
    private func ansichtWechseln(_ neu: Planansicht, tag neuerTag: Date? = nil) {
        guard !blaettert else { return }
        withAnimation(.easeInOut(duration: 0.25)) {
            if let neuerTag {
                datum = neuerTag
            } else if ansicht == .woche && neu != .woche {
                let heute = Datumsformat.planHeute()
                datum = Datumsformat.montag(heute) == montag ? heute : montag
            }
            ansicht = neu
        }
    }

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                if istBreit {
                    plantitel
                        .padding(.top, 2)
                        .padding(.bottom, 6)
                }
                inhalt
                    // Kräftiger oranger Ladebalken direkt unter der Kopfzeile, solange ein angezeigter Plan neu lädt; beim
                    // ersten Laden eines Plans wie im Original ohne Balken (dort stehen leeres Raster bzw. Ladekreis)
                    .overlay(alignment: .top) {
                        Ladebalken(aktiv: laedt && aktuellerPlan != nil)
                    }
            }
            .background(Farben.leiste.ignoresSafeArea())
            .navigationTitle("")
            .navigationBarTitleDisplayMode(.inline)
            .toolbarBackground(.hidden, for: .navigationBar)
            .toolbar { leiste }
            // Stunden- und Aufsichtsdetails: iPad festes Formblatt, iPhone randlos über die volle Breite und 90 % hoch
            .detailPraesentation(item: $detail, breit: istBreit) { d in
                StundendetailView(karten: d.karten, start: d.start, typ: typ, element: element)
                    .environmentObject(zustand)
            }
            .detailPraesentation(item: $gewaehlteAufsicht, breit: istBreit) { a in
                AufsichtDetailView(aufsicht: a)
                    .environmentObject(zustand)
            }
            // Planauswahl, Info und Hilfe: am iPhone dasselbe randlose 90-%-Blatt wie die Stundendetails.
            // Ein Planwechsel ändert nur `auswahl` – `datum` bleibt, man bleibt also in der angezeigten Woche (bzw. an den
            // angezeigten Tagen) und springt nicht zur heutigen Woche.
            .blattPraesentation(isPresented: $zeigeAuswahl, breit: istBreit, art: .detail) {
                PlanAuswahlView(auswahl: $auswahl)
                    .environmentObject(zustand)
                    .environmentObject(favoriten)
            }
            // „Hilfe“ im ⋮-Menü: „Erklärung zum Stundenplan“ wie im Original als schwarze Ebene über dem Plan (der Kopf
            // mit Planname und ⋮ bleibt darüber sichtbar, die Tab-Leiste ebenfalls)
            .overlay {
                if zeigeHilfe {
                    PlanErklaerungView {
                        withAnimation(.easeOut(duration: 0.2)) { zeigeHilfe = false }
                    }
                    .transition(.opacity)
                }
            }
            .animation(.easeOut(duration: 0.2), value: zeigeHilfe)
            .task(id: ladeSchluessel) { await laden() }
            .task(id: "\(typ)|\(element)") { await klassenleitungenLaden() }
            .onAppear {
                planAnfrageUebernehmen()
                schnellaktionUebernehmen()
                tagAnfrageUebernehmen()
                startsteuerungUebernehmen()
            }
            .task { await startdetailOeffnen() }
            .onChange(of: zustand.tagAnfrage) { _, _ in tagAnfrageUebernehmen() }
            .onChange(of: zustand.planAnfrage) { _, _ in planAnfrageUebernehmen() }
            // Abwesenheiten eingeschaltet: eigene Abwesenheiten (Familienkonto) nachladen
            .onChange(of: zeigeAbwesenheiten) { _, an in
                if an { Task { await eigeneAbwesenheitenLaden(montag: montag) } }
            }
            .onChange(of: zustand.schnellaktion) { _, _ in schnellaktionUebernehmen() }
            // Reiter „Stundenplan“ erneut angetippt: zurück zur heutigen Woche
            .onChange(of: zustand.stundenplanHeute) { _, _ in zurHeutigenWoche() }
            // Plan geändert (z. B. Raumbuchung in den Stundendetails): neu laden
            .onChange(of: zustand.planGeaendert) { _, _ in Task { await laden(neu: true) } }
            // Notiz in den Stundendetails gespeichert: Info-Zeichen sofort zeigen, dann den Plan neu laden
            .onChange(of: zustand.notizAenderung) { _, neu in
                guard let neu else { return }
                notizUebernehmen(neu)
                Task { await laden() }
            }
        }
    }

    /// Gespeicherte Notiz in alle geladenen Wochen übernehmen (Karten derselben Stunde); der neue Stand zeichnet das
    /// Raster mit Info-Zeichen sofort neu.
    private func notizUebernehmen(_ n: NotizAenderung) {
        for (schluessel, plan) in plaene {
            var neu = plan
            var geaendert = false
            for i in neu.karten.indices {
                let k = neu.karten[i]
                guard k.datum == n.datum, k.klassenbuchUnterricht == n.unterricht, k.von <= n.bis, k.bis >= n.von else { continue }
                if let s = n.schueler { neu.karten[i].notizSchueler = s }
                if let l = n.lehrer { neu.karten[i].notizLehrer = l }
                geaendert = true
            }
            if geaendert {
                plaene[schluessel] = neu
                staende[schluessel, default: 0] += 1
            }
        }
    }

    /// Kurzbefehl vom App-Symbol: „Mein Stundenplan“ (aktuelle Woche) bzw. „Plan suchen“ (Planauswahl).
    private func schnellaktionUebernehmen() {
        guard let aktion = zustand.schnellaktion else { return }
        zustand.schnellaktion = nil
        detail = nil
        gewaehlteAufsicht = nil
        switch aktion {
        case .stundenplan:
            auswahl = nil
            ansicht = .woche
            datum = Datumsformat.planHeute()
        case .suche:
            zeigeAuswahl = true
        default:
            break
        }
    }

    /// Angetippte Mitteilung über eine Planänderung: eigener Plan, Tagesansicht des betroffenen Tages.
    private func tagAnfrageUebernehmen() {
        guard let iso = zustand.tagAnfrage else { return }
        zustand.tagAnfrage = nil
        guard let ziel = Datumsformat.datum(iso) else { return }
        detail = nil
        gewaehlteAufsicht = nil
        zeigeAuswahl = false
        auswahl = nil
        ansicht = .tag
        datum = ziel
    }

    /// Nur mit Startargumenten (Debug-Builds, Bildschirmfotos): Plan, Tag und Ansicht übernehmen.
    private func startsteuerungUebernehmen() {
        guard Startsteuerung.aktiv else { return }
        if let p = Startsteuerung.plan { auswahl = p }
        if let d = Startsteuerung.datum { datum = d }
        ansicht = Startsteuerung.ansicht == "tag" ? .tag : .woche
    }

    /// Nur mit Startargumenten „-uiAnsicht details“: nach dem Laden die Stundendetails einer Vertretung (bzw. einer anderen
    /// geänderten Stunde) am angegebenen Tag öffnen.
    private func startdetailOeffnen() async {
        if Startsteuerung.ist("planauswahl") { zeigeAuswahl = true; return }
        guard Startsteuerung.aktiv, ["details", "aufsicht"].contains(Startsteuerung.ansicht ?? "") else { return }
        for _ in 0..<60 {
            if let plan = aktuellerPlan, !plan.karten.isEmpty {
                let tag = Startsteuerung.datum.map { Datumsformat.iso($0) }
                if Startsteuerung.ansicht == "aufsicht" {
                    gewaehlteAufsicht = plan.aufsichten.first { tag == nil || $0.datum == tag }
                    return
                }
                // „-uiStunde n“: die Karte, die in dieser Stunde liegt
                let amTag = plan.karten.filter { tag == nil || $0.datum == tag }
                    .filter { k in Startsteuerung.stunde.map { k.von <= $0 && $0 <= k.bis } ?? true }
                let geaendert = amTag.filter { $0.unterricht != nil && $0.status != "regulaer" }
                if let k = geaendert.first(where: { $0.vertretung != nil && ["vertretung", "vertreten"].contains($0.status) })
                    ?? geaendert.first(where: { $0.vertretung != nil }) ?? geaendert.first ?? amTag.first {
                    detail = Detailauswahl(karten: [k], start: 0)
                }
                return
            }
            try? await Task.sleep(nanoseconds: 250_000_000)
        }
    }

    /// „Im Stundenplan anzeigen“ aus den Stundendetails.
    private func planAnfrageUebernehmen() {
        guard let neu = zustand.planAnfrage else { return }
        zustand.planAnfrage = nil
        detail = nil
        gewaehlteAufsicht = nil
        if neu.typ == "lehrer" && !zustand.darfLehrerplaene { return }
        auswahl = neu
    }

    private var titel: String {
        if let auswahl { return auswahl.anzeige }
        if !element.isEmpty { return element }
        if let name = aktuellerPlan?.name, !name.isEmpty { return name }
        return "Mein Stundenplan"
    }

    // MARK: - Leiste: Konto links, Planname (iPhone) in der Mitte, (i) und ⋮ rechts

    @ToolbarContentBuilder
    private var leiste: some ToolbarContent {
        ToolbarItem(placement: .topBarLeading) {
            KontoKnopf()
        }
        if !istBreit {
            ToolbarItem(placement: .principal) {
                plantitel
            }
        }
        // (i) (nur bei Klassenplänen) und ⋮ wie in der Vorlage nebeneinander. iPhone: Zeichen 44 pt auseinander in einer
        // 88,7 pt breiten Kapsel – als ein Eintrag, denn einzelne Einträge hält das System 52 pt auseinander
        ToolbarItemGroup(placement: .topBarTrailing) {
            if typ == "klasse" && !istBreit {
                HStack(spacing: 0) {
                    infoMenue
                        .padding(.leading, 1.6)
                        .padding(.trailing, 7.1)
                    menue
                        .padding(.leading, 7.1)
                        .padding(.trailing, 5.1)
                }
            } else {
                if typ == "klasse" {
                    infoMenue
                }
                menue
            }
        }
    }

    /// Klassenlehrkräfte des angezeigten Klassenplans.
    private var klassenleitung: [String] {
        guard typ == "klasse", let klassenleitungen else { return [] }
        if let l = klassenleitungen[element] { return l }
        return klassenleitungen.first { $0.key.caseInsensitiveCompare(element) == .orderedSame }?.value ?? []
    }

    /// Vorlage 9f77ed13: (i) öffnet ein Glasmenü „Klassenlehrkraft“ (grauer Titel) mit den Kürzeln der Klassenlehrkräfte
    /// (Lehrkraft-Symbol, nur Anzeige).
    private var infoMenue: some View {
        Menu {
            Section(klassenleitung.count > 1 ? "Klassenlehrkräfte" : "Klassenlehrkraft") {
                if klassenleitung.isEmpty {
                    Button {} label: {
                        Text(klassenleitungen == nil ? "Wird geladen …" : "Keine Angabe")
                    }
                    .disabled(true)
                } else {
                    ForEach(klassenleitung, id: \.self) { kuerzel in
                        Button {} label: {
                            Label(kuerzel, image: "SymbolLehrer")
                        }
                        .disabled(true)
                    }
                }
            }
        } label: {
            Glasknopf(breite: 22) {
                Infokreis()
            }
        }
        .tint(Color.primary)
        .accessibilityLabel(klassenleitung.isEmpty ? "Klassenlehrkraft"
                            : "Klassenlehrkraft: \(klassenleitung.joined(separator: ", "))")
    }

    /// Klassenlehrkräfte einmal laden, sobald ein Klassenplan angezeigt wird.
    private func klassenleitungenLaden() async {
        guard typ == "klasse", klassenleitungen == nil else { return }
        guard let e = try? await zustand.api.elemente() else { return }
        var neu: [String: [String]] = [:]
        for k in e.klassen where !k.kurz.isEmpty { neu[k.kurz] = k.leitung }
        klassenleitungen = neu
    }

    /// Planname mit Pfeil: ein Tipp öffnet direkt die Planauswahl (Mein Stundenplan, Favoriten, Suche, Listen).
    private var plantitel: some View {
        Button {
            zeigeAuswahl = true
        } label: {
            // Nur so breit wie der Name (höchstens 170 bzw. 360 pt): ein fest breiter Knopf würde von den Knöpfen rechts
            // aus der Mitte geschoben – so steht die Planauswahl immer oben mittig
            Hoechstbreite(breite: istBreit ? 360 : 170).callAsFunction {
                HStack(spacing: istBreit ? 4 : 6.7) {
                    Text(titel)
                        // Vorlage iPhone: 17 pt Regular (Versalhöhe 12 pt)
                        .font(.system(size: 17, weight: istBreit ? .medium : .regular))
                        .lineLimit(1)
                        .truncationMode(.tail)
                    if istBreit {
                        Image(systemName: "chevron.down")
                            .font(.system(size: 11, weight: .regular))
                    } else {
                        Titelpfeil()
                    }
                }
            }
            .foregroundStyle(Farben.titelGrau)
            .padding(.vertical, 4)
            .padding(.horizontal, 8)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Stundenplan auswählen, aktuell \(titel)")
    }

    /// ⋮-Menü wie in der Vorlage a40f0be3 (Glasmenü, Abschnitte durch Linien getrennt): „Gehe zu Datum“; Abschnitt
    /// „Ansicht“ (Tag, 2 Tage, 3 Tage, Woche – Häkchen links vor dem Spalten-Symbol); Abschnitt „Optionen“ mit Schalter als
    /// oranger Haken im Kreis; Favoriten bzw. Aktualisieren; ganz unten „Hilfe“ (öffnet die Legende).
    private var menue: some View {
        Menu {
            Button {
                zeigeDatum = true
            } label: {
                Label("Gehe zu Datum", image: "GeheZuDatum")
            }
            Section("Ansicht") {
                Picker("Ansicht", selection: Binding(get: { ansicht }, set: { ansichtWechseln($0) })) {
                    ForEach(Planansicht.allCases) { a in
                        Label(a.titel, image: a.bild)
                            .tag(a)
                    }
                }
                .pickerStyle(.inline)
                .labelsHidden()
            }
            if auswahl == nil {
                Section("Optionen") {
                    // Eigene Abwesenheit als grauer Balken hinter den Stunden ein- bzw. ausblenden
                    Button {
                        zeigeAbwesenheiten.toggle()
                    } label: {
                        Label {
                            Text("Abwesenheiten anzeigen")
                        } icon: {
                            Self.optionsSymbol(an: zeigeAbwesenheiten)
                        }
                    }
                    .accessibilityValue(zeigeAbwesenheiten ? "Ein" : "Aus")
                }
            }
            Section {
                if let auswahl {
                    Button {
                        favoriten.umschalten(auswahl)
                    } label: {
                        Label(favoriten.enthaelt(auswahl) ? "Aus Favoriten entfernen" : "Zu Favoriten hinzufügen",
                              systemImage: favoriten.enthaelt(auswahl) ? "star.slash" : "star")
                    }
                }
                Button {
                    Task { await laden(neu: true) }
                } label: {
                    Label("Aktualisieren", systemImage: "arrow.clockwise")
                }
            }
            Section {
                Button {
                    zeigeHilfe = true
                } label: {
                    Label("Hilfe", systemImage: "questionmark.circle")
                }
            }
        } label: {
            Glasknopf(breite: 22) {
                Image(systemName: "ellipsis")
                    .font(.system(size: 17, weight: .medium))
                    .rotationEffect(.degrees(90))
                    .foregroundStyle(Farben.leistenSymbol)
            }
        }
        // Symbole im Menü schwarz bzw. weiß je nach Modus (nicht orange bzw. grau)
        .tint(Color.primary)
        .accessibilityLabel("Menü")
        .popover(isPresented: $zeigeDatum, arrowEdge: .top) {
            GeheZuDatumView(start: tageModus ? tag : datum) { gewaehlt in
                zeigeDatum = false
                springen(zu: gewaehlt)
            }
            .presentationCompactAdaptation(.popover)
        }
    }

    /// Schalter im ⋮-Menü wie „Fremdvertretungen“ der Vorlage: an = oranger Haken im Kreis (feste Farbe, im Menü nicht
    /// umgefärbt), aus = leerer Kreis.
    private static func optionsSymbol(an: Bool) -> Image {
        let konfiguration = UIImage.SymbolConfiguration(weight: .regular)
        if an, let bild = UIImage(systemName: "checkmark.circle", withConfiguration: konfiguration) {
            return Image(uiImage: bild.withTintColor(UIColor(Farben.akzent), renderingMode: .alwaysOriginal))
        }
        return Image(systemName: "circle")
    }

    // MARK: - Inhalt

    @ViewBuilder
    private var inhalt: some View {
        if let fehler, aktuellerPlan == nil {
            VStack {
                Fehlerhinweis(text: fehler)
                Button("Erneut versuchen") { Task { await laden() } }
                    .padding(.top, 8)
                Spacer()
            }
            .padding(16)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Farben.rasterOben)
        } else if element.isEmpty && auswahl == nil {
            ContentUnavailableView {
                Label("Kein eigener Plan", systemImage: "calendar.badge.exclamationmark")
            } description: {
                Text("Ihrem Konto ist kein Plan zugeordnet. Wählen Sie oben eine Klasse oder einen Raum.")
            } actions: {
                Button("Stundenplan auswählen") { zeigeAuswahl = true }
                    .buttonStyle(.borderedProminent)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(Farben.rasterOben)
        } else {
            // Das Raster läuft wie im Original bis zum unteren Rand hinter der Tab-Leiste weiter; damit auch die letzte
            // Stunde über die Leiste gescrollt werden kann, bekommt das Raster unten den verdeckten Bereich als Abstand.
            GeometryReader { aussen in
                blaetterflaeche(untenFrei: aussen.safeAreaInsets.bottom)
                    .ignoresSafeArea(.container, edges: .bottom)
            }
        }
    }

    /// Blätterraster: Zeitleiste links und „KW / Monat“ stehen fest, nur die Tage (Kopf und Raster) gleiten beim Wischen
    /// mit dem Finger; senkrecht scrollen Zeitleiste und alle drei Seiten gemeinsam in einer Scrollfläche.
    private func blaetterflaeche(untenFrei: CGFloat) -> some View {
        GeometryReader { geo in
            let w = geo.size.width
            let kompakt = groessenklasse == .compact
            let rinne = Rasterrahmen.rinnenBreite(kompakt: kompakt)
            let sw = max(w - rinne, 1)
            let daten = mitLeerraster(seiten.map { seitendaten($0) })
            Group {
                if let rahmen = rahmenSpeicher.rahmen(seiten: daten, typ: typ, element: element, kompakt: kompakt,
                                                      tagesansicht: ansicht == .tag, untenFrei: untenFrei) {
                    blaetterraster(daten, rahmen: rahmen, breite: w, seitenBreite: sw)
                } else {
                    Platzhalterwoche(montag: Datumsformat.montag(mitte))
                }
            }
            .onAppear { seitenBreite = sw }
            .onChange(of: sw) { _, neu in seitenBreite = neu }
        }
        .clipped()
        .contentShape(Rectangle())
        .simultaneousGesture(wischen)
        .onChange(of: zieht) { _, neu in
            // Geste abgebrochen (z. B. vom senkrechten Scrollen übernommen): zurückfedern
            guard !neu else { return }
            richtung = nil
            senkrechtGesperrt = false
            if tippsperre.wischt { tippsperre.bewegungEnde(nachlauf: 0.15) }
            if !blaettert && verschiebung != 0 {
                withAnimation(feder) { verschiebung = 0 }
            }
        }
    }

    /// Kopf (KW/Monat fest, Tageszeile gleitet) und darunter die gemeinsame Scrollfläche mit fester Zeitleiste.
    private func blaetterraster(_ daten: [Rasterseitendaten], rahmen kopfRahmen: Rasterrahmen, breite w: CGFloat, seitenBreite sw: CGFloat) -> some View {
        let rinne = kopfRahmen.rinnenBreite
        return VStack(spacing: 0) {
            // Kopf steht fest über dem scrollenden Raster und wird nie gestaucht; „KW / Monat“ liegt oben auf (fängt
            // auch das Antippen ab, wo die linke Nachbarseite verdeckt darunter liegt)
            ZStack(alignment: .bottomLeading) {
                HStack(spacing: 0) {
                    ForEach(daten) { d in
                        KopfSeite(tage: d.kopftage, kompakt: kopfRahmen.kompakt, breite: sw, rand: d.nurTage == nil ? 0 : 3,
                                  antippbar: d.plan != nil,
                                  tagAntippen: { iso in
                                      if ansicht == .tag {
                                          ansichtWechseln(.woche)
                                      } else if let t = Datumsformat.datum(iso) {
                                          ansichtWechseln(.tag, tag: t)
                                      }
                                  })
                            .equatable()
                            .frame(width: sw)
                    }
                }
                .frame(width: sw * 3, alignment: .leading)
                .offset(x: -sw + verschiebung)
                .frame(width: sw, alignment: .leading)
                .clipped()
                .padding(.leading, rinne)
                KWFeld(montag: Datumsformat.montag(mitte), breite: rinne, kompakt: kopfRahmen.kompakt, tageModus: tageModus) {
                    if tageModus { ansichtWechseln(.woche) } else { heute() }
                }
                .background(Farben.leiste)
            }
            // Vorlage (hell, 3 px/pt) nachgemessen: „KW“ und Wochentage stehen 7 px (≈ 2,33 pt) höher als mit 2 pt Abstand –
            // der Kopf rückt deshalb minimal unter die Navigationsleiste
            .padding(.top, -0.33)
            // Vorlage: Grundlinie von Monat und Tageszahl 7,67 pt über der Unterkante des Kopfs
            .padding(.bottom, kopfRahmen.kompakt ? 3.5 : 8)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Farben.leiste)
            .fixedSize(horizontal: false, vertical: true)
            .layoutPriority(1)
            .zIndex(1)

            GeometryReader { _ in
            // Feste Höhen wie in der Vorlage (keine Pinch-Geste): Minuten maßstäblich nach dem Zeitraster des Plans
            let rahmen = rahmenSpeicher.rahmen(seiten: daten, typ: typ, element: element, kompakt: kopfRahmen.kompakt,
                                               tagesansicht: ansicht == .tag, untenFrei: kopfRahmen.untenFrei) ?? kopfRahmen
            ScrollViewReader { leser in
                ScrollView(.vertical) {
                    ZStack(alignment: .topLeading) {
                        // Anker ganz oben: wie in der Vorlage steht beim Öffnen über der Linie der 1. Stunde der leere
                        // Streifen des Rasters (52,33 pt, Platz auch für Pillen vor der 1. Stunde)
                        VStack(spacing: 0) {
                            Color.clear.frame(width: 1, height: 1).id(Self.ersteStundeAnker)
                            Spacer(minLength: 0)
                        }
                        .accessibilityHidden(true)
                        // Linien der Stunden über die ganze Breite (stehen fest, die Seiten gleiten darüber)
                        Rasterlinien(rahmen: rahmen, breite: w)
                            .equatable()
                        // Die drei Seiten gleiten waagrecht; links davon bleibt die Zeitleiste stehen
                        HStack(spacing: 0) {
                            ForEach(daten) { d in
                                RasterSeite(daten: d, typ: Self.seitenTyp(d, standard: typ),
                                            element: element, rahmen: rahmen, breite: sw, tippsperre: tippsperre,
                                            aufsichtAntippen: { gewaehlteAufsicht = $0 },
                                            antippen: { karten, start in
                                                guard !karten.isEmpty else { return }
                                                detail = Detailauswahl(karten: karten, start: min(max(start, 0), karten.count - 1))
                                            })
                                    .equatable()
                                    .frame(width: sw)
                            }
                        }
                        .frame(width: sw * 3, height: rahmen.hoehe, alignment: .topLeading)
                        .offset(x: -sw + verschiebung)
                        .frame(width: sw, height: rahmen.hoehe, alignment: .topLeading)
                        .clipped()
                        .offset(x: rinne)
                        // Zeitleiste: fest, über den Seiten (fängt das Antippen in ihrem Streifen ab)
                        Zeitleiste(rahmen: rahmen)
                            .equatable()
                    }
                    .frame(width: w, height: rahmen.hoehe, alignment: .topLeading)
                }
                .scrollIndicators(.hidden)
                // Richtungssperre: beim waagrechten Wischen scrollt das Raster nicht mit
                .scrollDisabled(senkrechtGesperrt)
                .modifier(Scrollsperre(sperre: tippsperre))
                .background(
                    LinearGradient(colors: [Farben.rasterOben, Farben.rasterUnten], startPoint: .top, endPoint: .bottom)
                        .ignoresSafeArea(edges: .bottom)
                )
                .onAppear {
                    // Beim Öffnen ganz nach oben (Linie der 1. Stunde 52,33 pt unter dem Kopf wie in der Vorlage)
                    DispatchQueue.main.async {
                        leser.scrollTo(Self.ersteStundeAnker, anchor: .top)
                    }
                }
                // Anderer Plan bzw. andere Ansicht (Woche, Tage): wieder ganz nach oben; beim Blättern bleibt die Lage
                .onChange(of: "\(typ)|\(element)|\(ansicht.rawValue)") { _, _ in
                    DispatchQueue.main.async {
                        leser.scrollTo(Self.ersteStundeAnker, anchor: .top)
                    }
                }
            }
            }
        }
    }

    private static let ersteStundeAnker = "ersteStunde"

    /// Planart einer Seite (aus dem Plan, sonst die gewählte).
    static func seitenTyp(_ d: Rasterseitendaten, standard: String) -> String {
        let t = d.plan?.typ ?? ""
        return t.isEmpty ? standard : t
    }

    /// Daten einer Seite: Plan (bei mehreren Wochen zusammengeführt), angezeigte Tage, Stand und Abwesenheiten.
    private func seitendaten(_ m: Date) -> Rasterseitendaten {
        if tageModus {
            let tage = tageDerSeite(m)
            let wochen = ohneDoppelte(tage.map { Datumsformat.montag($0) })
            let geladen = wochen.compactMap { plaene[schluessel($0)] }
            let p = geladen.count == wochen.count ? zusammengefuehrt(geladen) : nil
            return Rasterseitendaten(anfang: m, montag: Datumsformat.montag(m), plan: p,
                                     nurTage: tage.map { Datumsformat.iso($0) },
                                     stand: wochen.reduce(0) { $0 + (staende[schluessel($1)] ?? 0) },
                                     abwesenheiten: p.map { abwesenheitsbalken($0) } ?? [:])
        }
        let p = plaene[schluessel(m)]
        return Rasterseitendaten(anfang: m, montag: m, plan: p, nurTage: nil, stand: staende[schluessel(m)] ?? 0,
                                 abwesenheiten: p.map { abwesenheitsbalken($0) } ?? [:])
    }

    /// Neu gewählter Plan, von dem noch keine Woche geladen ist: wie im Original steht sofort das Raster (Kopf mit den
    /// Tagen, Zeitleiste, Linien) leer da, bis die Stunden kommen – nach dem Zeitraster der zuletzt geladenen Woche.
    /// Ohne Vorlage (erster Aufbau, Kontowechsel) bleibt es beim Ladekreis.
    private func mitLeerraster(_ daten: [Rasterseitendaten]) -> [Rasterseitendaten] {
        guard daten.count == 3, daten.allSatisfy({ $0.plan == nil }), let vorlage = leerVorlage,
              let mustertag = vorlage.tage.first(where: { !$0.frei }) ?? vorlage.tage.first else { return daten }
        let d = daten[1]
        var leer = vorlage
        leer.typ = typ
        leer.element = element
        leer.montag = Datumsformat.iso(d.montag)
        leer.karten = []
        leer.aufsichten = []
        leer.abwesenheiten = nil
        leer.gesperrt = false
        leer.sperrhinweis = nil
        leer.tage = d.kopftage.map { iso in
            var t = mustertag
            t.datum = iso
            t.frei = false
            t.freiGrund = nil
            t.freiArt = nil
            t.freiVon = nil
            t.freiBis = nil
            t.tagesaktuell = false
            t.hinweise = []
            t.ereignisse = []
            return t
        }
        var ergebnis = daten
        ergebnis[1] = Rasterseitendaten(anfang: d.anfang, montag: d.montag, plan: leer, nurTage: d.nurTage, stand: 0,
                                        abwesenheiten: [:])
        return ergebnis
    }

    /// Wochen zu einem Plan zusammenführen (Ansicht über das Wochenende hinweg, z. B. Fr. und Mo.).
    private func zusammengefuehrt(_ wochen: [Wochenplan]) -> Wochenplan? {
        guard var p = wochen.first else { return nil }
        for w in wochen.dropFirst() {
            p.tage += w.tage
            p.karten += w.karten
            p.aufsichten += w.aufsichten
            if p.abwesenheiten != nil || w.abwesenheiten != nil {
                p.abwesenheiten = (p.abwesenheiten ?? []) + (w.abwesenheiten ?? [])
            }
            if p.zeitraster.isEmpty { p.zeitraster = w.zeitraster }
        }
        // Gesperrt nur, wenn keine der Wochen einsehbar ist (sonst zeigt die freigegebene Woche ihre Stunden)
        p.gesperrt = wochen.allSatisfy(\.gesperrt)
        p.sperrhinweis = wochen.first(where: \.gesperrt)?.sperrhinweis
        return p
    }

    private func ohneDoppelte(_ liste: [Date]) -> [Date] {
        var ergebnis: [Date] = []
        for d in liste where !ergebnis.contains(d) { ergebnis.append(d) }
        return ergebnis
    }

    /// Abwesenheitsbalken je Tag – nur im eigenen Plan und nur, wenn im ⋮-Menü eingeschaltet.
    private func abwesenheitsbalken(_ p: Wochenplan) -> [String: [Abwesenheitsbalken]] {
        guard auswahl == nil, zeigeAbwesenheiten else { return [:] }
        let zeiten = Rasterzeit.aus(p)
        let zeitraeume = Array(eigeneAbwesenheiten.values)
        var ergebnis: [String: [Abwesenheitsbalken]] = [:]
        for tag in p.tage {
            let balken = Kachelbau.abwesenheitsbalken(tag, raster: zeiten, zeitraeume: zeitraeume, eigene: p.abwesenheiten)
            if !balken.isEmpty { ergebnis[tag.datum] = balken }
        }
        return ergebnis
    }

    /// Wischen mit Richtungssperre: Die Richtung wird zu Beginn der Geste festgelegt und gilt bis zum Loslassen.
    /// Waagrecht → Wochen- bzw. Tageswechsel, das senkrechte Scrollen des Rasters ist so lange gesperrt (kein gleichzeitiges
    /// Rauf/Runter); senkrecht → nur Scrollen, kein Blättern.
    private var wischen: some Gesture {
        DragGesture(minimumDistance: 8)
            .updating($zieht) { _, status, _ in status = true }
            .onChanged { wert in
                guard !blaettert else { return }
                if richtung == nil {
                    let dx = abs(wert.translation.width)
                    let dy = abs(wert.translation.height)
                    // erst ab 18 pt eine Wisch- bzw. Scrollbewegung: ein Antippen mit leicht verrutschtem Finger öffnet die Stunde
                    guard dx > 18 || dy > 18 else { return }
                    richtung = dx > dy * 1.2 ? .waagrecht : .senkrecht
                    if richtung == .waagrecht { senkrechtGesperrt = true }
                    // Ab jetzt ist es eine Wisch- bzw. Scrollbewegung: kein Antippen einer Stunde auslösen
                    tippsperre.wischt = true
                }
                tippsperre.bewegt()
                if richtung == .waagrecht {
                    verschiebung = wert.translation.width
                }
            }
            .onEnded { wert in
                let war = richtung
                richtung = nil
                senkrechtGesperrt = false
                // Kurzes Nachlaufen (Senkrecht: Schwung des Scrollens, solange keine Scrollphase gemeldet wird)
                // nur nach einer echten Wisch- bzw. Scrollbewegung kurz sperren – ein Antippen bleibt immer ein Antippen
                if war != nil { tippsperre.bewegungEnde(nachlauf: war == .senkrecht ? 0.35 : 0.15) }
                guard war == .waagrecht, !blaettert else { return }
                let w = max(seitenBreite, 1)
                let dx = wert.translation.width
                let voraus = wert.predictedEndTranslation.width
                if dx < -w * 0.25 || voraus < -w * 0.55 {
                    blaettern(1)
                } else if dx > w * 0.25 || voraus > w * 0.55 {
                    blaettern(-1)
                } else {
                    withAnimation(feder) { verschiebung = 0 }
                }
            }
    }

    /// Eine Woche vor (1) bzw. zurück (-1) oder zu einem Ziel; gleitet mit Feder-Animation zur neuen Seite.
    private func blaettern(_ schritt: Int, ziel: Date? = nil) {
        guard !blaettert, schritt != 0 else { return }
        let neuesDatum = ziel ?? nachbar(schritt)
        let w = seitenBreite
        guard w > 0 else {
            datum = neuesDatum
            return
        }
        blaettert = true
        sprungZiel = ziel
        withAnimation(feder) {
            verschiebung = schritt > 0 ? -w : w
        } completion: {
            var t = Transaction()
            t.disablesAnimations = true
            withTransaction(t) {
                datum = neuesDatum
                sprungZiel = nil
                verschiebung = 0
            }
            blaettert = false
        }
    }

    private func heute() {
        springen(zu: Datumsformat.planHeute())
    }

    /// Zu einem Datum springen (Heute, „Gehe zu Datum“): gleitet zur Seite mit diesem Tag.
    private func springen(zu ziel: Date) {
        let anfang = seitenanfang(ziel)
        guard Datumsformat.iso(anfang) != Datumsformat.iso(mitte) else { return }
        blaettern(anfang > mitte ? 1 : -1, ziel: tageModus ? anfang : ziel)
    }

    /// Erneutes Antippen des Reiters „Stundenplan“: Details schließen, Wochenansicht der aktuellen Woche.
    private func zurHeutigenWoche() {
        detail = nil
        gewaehlteAufsicht = nil
        if tageModus {
            withAnimation(.easeInOut(duration: 0.25)) {
                ansicht = .woche
                datum = Datumsformat.planHeute()
            }
        } else {
            heute()
        }
    }

    private func laden(neu: Bool = false) async {
        let t = typ
        let e = element
        guard !e.isEmpty else { return }
        let m = montag
        func k(_ d: Date) -> String { "\(t)|\(e)|\(Datumsformat.iso(d))" }
        laedt = true
        do {
            let neuerPlan = try await zustand.api.plan(typ: t, element: e, datum: m)
            plaene[k(m)] = neuerPlan
            staende[k(m), default: 0] += 1
            // Details der heutigen und morgigen Stunden im Hintergrund auffrischen (öffnen sofort mit aktuellem Stand)
            let kollegium = zustand.istKollegium
            let karten = neuerPlan.karten
            Task(priority: .utility) { await Stundendaten.vorladen(karten, kollegium: kollegium) }
            if !neuerPlan.gesperrt, !neuerPlan.tage.isEmpty, !neuerPlan.zeitraster.isEmpty { leerVorlage = neuerPlan }
            fehler = nil
        } catch {
            if let text = zustand.fehlertext(error) { fehler = text }
        }
        laedt = false
        await eigeneAbwesenheitenLaden(montag: m)
        // Nachbarwochen vorab und gleichzeitig laden, damit beim Wischen (und in der Ansicht über zwei Wochen) sofort
        // etwas zu sehen ist
        if Task.isCancelled { return }
        let api = zustand.api
        let naechste = Datumsformat.tage(7, nach: m)
        let vorige = Datumsformat.tage(-7, nach: m)
        let holeNaechste = neu || plaene[k(naechste)] == nil
        let holeVorige = neu || plaene[k(vorige)] == nil
        @Sendable func hole(_ datum: Date, _ noetig: Bool) async -> Wochenplan? {
            guard noetig else { return nil }
            return try? await api.plan(typ: t, element: e, datum: datum)
        }
        async let planNaechste = hole(naechste, holeNaechste)
        async let planVorige = hole(vorige, holeVorige)
        let (pn, pv) = await (planNaechste, planVorige)
        if Task.isCancelled { return }
        for (datum, plan) in [(naechste, pn), (vorige, pv)] {
            guard let plan else { continue }
            plaene[k(datum)] = plan
            staende[k(datum), default: 0] += 1
        }
    }
}

extension StundenplanView {
    /// Eigene Abwesenheiten der Schülerin bzw. des Schülers (Eltern: des Kindes) für die Woche samt Nachbarwochen laden –
    /// nur im eigenen Plan eines Familienkontos und nur bei eingeschalteter Anzeige. Fehler bleiben still (ohne Balken).
    fileprivate func eigeneAbwesenheitenLaden(montag m: Date) async {
        guard auswahl == nil, zeigeAbwesenheiten, zustand.benutzer?.familie == true else { return }
        // Neuere Server liefern die eigenen Abwesenheiten mit dem Plan – dann nichts nachladen
        guard plaene[schluessel(m)]?.abwesenheiten == nil else { return }
        let von = Datumsformat.iso(Datumsformat.tage(-7, nach: m))
        let bis = Datumsformat.iso(Datumsformat.tage(13, nach: m))
        guard let daten = try? await zustand.api.familieAbwesenheiten(schueler: nil, von: von, bis: bis, status: nil) else { return }
        for z in daten.zeilen { eigeneAbwesenheiten[z.id] = z }
    }
}

/// Texte der gesperrten Woche (außerhalb des Plan-Fensters der Rolle). `titel`/`standardHinweis` nutzt die Startseite,
/// `rasterTitel`/`rasterText` die Fläche „Anzeige gesperrt“ im Stundenplan (`AnzeigeGesperrt`).
enum Sperrhinweis {
    static let titel = "Es werden hier keine Termine angezeigt."
    /// Standardhinweis des Servers (`Planfenster.Sperrhinweis` in UntPlanWeb)
    static let standardHinweis = "Die Anzeige des Stundenplans ist durch Ihren Administrator beschränkt"
    static let rasterTitel = "Anzeige gesperrt"
    static let rasterText = "Die Stundenplananzeige wurde von deiner Administration eingeschränkt."

    /// Text unter „Anzeige gesperrt“: ein eigener Hinweis des Servers, sonst (leer oder Standardhinweis) der Standardsatz.
    static func rasterErklaerung(_ hinweis: String?) -> String {
        let text = (hinweis ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty || text == standardHinweis ? rasterText : text
    }
}

/// Gesperrte Woche im Raster nach den Vorlagen b481a959/01ec536e (iPhone dunkel, 1206 × 2622 px, 3 px/pt): Wochenkopf und
/// Zeitleiste bleiben, die Fläche rechts der Zeitleiste ist einheitlich graublau (#343d44, ohne Linien und Karten). Darauf
/// waagrecht mittig in der Rasterfläche (nicht im Bildschirm) der Block – er scrollt mit dem Raster (in beiden Vorlagen
/// liegt er um genau die Scrollstrecke versetzt) und steht senkrecht mittig zwischen Beginn der 1. und Ende der letzten
/// Stunde (wie die Ferienfelder). Nachgemessen: Kreis 60 pt (#1c1c1e) mit Schloss im Umriss (#c0c7ce, siehe
/// `Schlosssymbol`), 16 pt darunter „Anzeige gesperrt“ (22 pt halbfett, #f3f4f6; Versalhöhe 15,67 pt), 15,5 pt darunter
/// der Hinweis (16 pt, #dcdee4, mittig, zwei Zeilen im Abstand von 20 pt, höchstens 270 pt breit).
/// Hell: Fläche #dce1e6, Kreis weiß, Schloss #5e7382, Titel #10161d, Text #3f525e.
struct AnzeigeGesperrt: View {
    let hinweis: String?
    /// Breite der Rasterfläche (ohne Zeitleiste)
    let breite: CGFloat
    /// Höhe der Scrollfläche
    let hoehe: CGFloat
    /// Senkrechte Mitte des Blocks in der Scrollfläche
    let mitte: CGFloat

    static let flaeche = Color(hell: 0xDCE1E6, dunkel: 0x343D44)
    static let kreis = Color(hell: 0xFFFFFF, dunkel: 0x1C1C1E)
    static let schloss = Color(hell: 0x5E7382, dunkel: 0xC0C7CE)
    static let titelFarbe = Color(hell: 0x10161D, dunkel: 0xF3F4F6)
    static let textFarbe = Color(hell: 0x3F525E, dunkel: 0xDCDEE4)

    var body: some View {
        ZStack {
            Self.flaeche
            block
                .frame(width: breite)
                .position(x: breite / 2, y: mitte)
        }
        .frame(width: breite, height: hoehe)
    }

    private var block: some View {
        VStack(spacing: 0) {
            ZStack {
                Circle()
                    .fill(Self.kreis)
                Schlosssymbol()
                    .stroke(Self.schloss, style: StrokeStyle(lineWidth: 7.0 / 3, lineCap: .round, lineJoin: .round))
                    .frame(width: Schlosssymbol.breite, height: Schlosssymbol.hoehe)
            }
            .frame(width: 60, height: 60)
            .accessibilityHidden(true)
            Text(Sperrhinweis.rasterTitel)
                .font(.system(size: 22, weight: .semibold))
                .foregroundStyle(Self.titelFarbe)
                .multilineTextAlignment(.center)
                .padding(.top, 16)
            Text(Sperrhinweis.rasterErklaerung(hinweis))
                .font(.system(size: 16))
                .lineSpacing(0.9)
                .foregroundStyle(Self.textFarbe)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: 270)
                .padding(.top, 15.5)
        }
        .padding(.horizontal, 16)
        .accessibilityElement(children: .combine)
    }
}

/// Schloss im Umriss (Vorlage 01ec536e, 3 px/pt nachgemessen): 22,5 × 30,33 pt, Strich 2,33 pt; Körper über die ganze
/// Breite ab 11,33 pt (Ecken 2 pt), Bügel 15,33 pt breit (außen), Schlüsselloch als Ring (außen 8 pt) 20,83 pt unter
/// der Oberkante. Mittellinien des Strichs, skaliert auf den Rahmen.
struct Schlosssymbol: Shape {
    static let breite: CGFloat = 22.5
    static let hoehe: CGFloat = 30.33

    func path(in rect: CGRect) -> Path {
        let sx = rect.width / Self.breite
        let sy = rect.height / Self.hoehe
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: rect.minX + x * sx, y: rect.minY + y * sy) }
        let strich: CGFloat = 7.0 / 3
        let halb = strich / 2
        var pfad = Path()
        // Körper
        pfad.addRoundedRect(in: CGRect(x: rect.minX + halb * sx, y: rect.minY + (11.33 + halb) * sy,
                                       width: (Self.breite - strich) * sx, height: (Self.hoehe - 11.33 - strich) * sy),
                            cornerSize: CGSize(width: 2 * sx, height: 2 * sy), style: .continuous)
        // Bügel: zwei Schenkel und ein Halbkreis oben
        let links: CGFloat = 4.58
        let rechts: CGFloat = Self.breite - links
        let radius = (rechts - links) / 2
        pfad.move(to: p(links, 11.33 + halb))
        pfad.addLine(to: p(links, halb + radius))
        pfad.addArc(tangent1End: p(links, halb), tangent2End: p(Self.breite / 2, halb), radius: radius * sx)
        pfad.addArc(tangent1End: p(rechts, halb), tangent2End: p(rechts, halb + radius), radius: radius * sx)
        pfad.addLine(to: p(rechts, 11.33 + halb))
        // Schlüsselloch
        let loch: CGFloat = 4 - halb
        pfad.addEllipse(in: CGRect(x: rect.minX + (Self.breite / 2 - loch) * sx, y: rect.minY + (20.83 - loch) * sy,
                                   width: 2 * loch * sx, height: 2 * loch * sy))
        return pfad
    }
}

/// Erster Aufbau ohne jede geladene Woche (Start, Kontowechsel): wie im Original nur die Fläche der Leiste (dunkel
/// schwarz) mit dem Ladekreis in der Mitte – ohne KW-Zeile und Raster; danach erscheint das Raster mit den Stunden.
struct Platzhalterwoche: View {
    let montag: Date

    var body: some View {
        ZStack {
            Farben.leiste
            ProgressView()
                .controlSize(.regular)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Stundenplan für KW \(Datumsformat.kalenderwoche(montag)) wird geladen")
    }
}

/// Hilfen für den Wochenkopf.
enum Wochenkopf {
    /// Kurzer Monatsname ohne Punkt, z. B. „Okt“.
    static func monat(_ datum: Date) -> String {
        var s = Datumsformat.anzeige(datum, "LLL")
        if s.hasSuffix(".") { s.removeLast() }
        return s
    }
}

/// „Erklärung zum Stundenplan“ (⋮-Menü → Hilfe) nach den Vorlagen 19f05c54/bdd2c306 (dunkel, 3 px/pt): schwarze Ebene über
/// dem Plan; Titel 22 pt fett mittig (#f3f5f7), Untertitel 15 pt (#dbdfe5); Einträge mit Kreis links (52 pt mit 2-pt-Rand in
/// den Kartenfarben bzw. 50 pt grau #1c1c1d, Mitte 49 pt vom Rand), Symbol 24 pt, daneben (15 pt Abstand) Titel 17 pt
/// halbfett und Beschreibung 15 pt (Zeilen 20,67 pt); unten angeheftet „Los geht’s“ (Kapsel 42 pt #fe5f32, 17 pt fett
/// weiß), 35 pt über der Tab-Leiste. Der Inhalt blendet oben unter dem Kopf und unten über dem Knopf aus.
/// „Externe Kalender“ und „Zoom per Pinch-Geste“ fehlen bewusst: Kalender gibt es (noch) nicht, gezoomt wird nicht (feste Höhen).
struct PlanErklaerungView: View {
    let schliessen: () -> Void
    @Environment(\.openURL) private var oeffnen

    private enum Kreis {
        case farbe(flaeche: Color, rand: Color)
        case grau
    }

    private struct Eintrag: Identifiable {
        let id = UUID()
        let kreis: Kreis
        let symbol: AnyView
        let titel: String
        let text: String
        var link = false
    }

    static let hintergrund = Color(hell: 0xFFFFFF, dunkel: 0x000000)
    static let titelFarbe = Color(hell: 0x10161D, dunkel: 0xF3F5F7)
    static let textFarbe = Color(hell: 0x3F525E, dunkel: 0xDBDFE5)
    static let symbolFarbe = Color(hell: 0x3F525E, dunkel: 0xDBDFE5)
    static let grauKreis = Color(hell: 0xF3F5F7, dunkel: 0x1C1C1D)

    private var eintraege: [Eintrag] {
        [
            Eintrag(kreis: .farbe(flaeche: Farben.aenderungHintergrund, rand: Farben.aenderungRand),
                    symbol: AnyView(ZStack(alignment: .bottomTrailing) {
                        Image(systemName: "person")
                            .font(.system(size: 19, weight: .light))
                            .frame(width: 24, height: 24, alignment: .topLeading)
                        Image(systemName: "arrow.triangle.2.circlepath")
                            .font(.system(size: 11, weight: .medium))
                            .offset(x: 2, y: 1)
                    }.frame(width: 26, height: 26)),
                    titel: "Änderung", text: "Grün zeigt eine Änderung an, z.B. eine Vertretung durch eine andere Lehrkraft."),
            Eintrag(kreis: .farbe(flaeche: Farben.pruefungHintergrund, rand: Farben.pruefungRand),
                    symbol: AnyView(Image(systemName: "list.clipboard").font(.system(size: 21, weight: .light))),
                    titel: "Prüfung", text: "Gelb markiert eine Prüfung."),
            Eintrag(kreis: .farbe(flaeche: Farben.entfallHintergrund, rand: Farben.entfallRand),
                    symbol: AnyView(Image(systemName: "xmark.circle").font(.system(size: 22, weight: .light))),
                    titel: "Entfall", text: "Rot signalisiert einen Entfall der Stunde."),
            Eintrag(kreis: .grau,
                    symbol: AnyView(Image(systemName: "info.circle").font(.system(size: 22, weight: .light))),
                    titel: "Icons zu Stunden",
                    text: "Icons zeigen zusätzliche Hinweise zu einer Stunde, z. B. fällige Hausaufgaben, Notizen, Sprechstunden, Remote-Unterricht oder weitere Informationen."),
            Eintrag(kreis: .grau,
                    symbol: AnyView(Image(systemName: "accessibility").font(.system(size: 22, weight: .light))),
                    titel: "Textgröße & Bedienungshilfen",
                    text: "Die Schriftgröße sowie weitere Bedienungshilfen werden direkt über das Betriebssystem gesteuert.",
                    link: true),
        ]
    }

    var body: some View {
        // Die Ebene liegt als Overlay auf dem Inhalt des Plans: ihr Rahmen reicht vom unteren Rand des Kopfs (Planname,
        // Knöpfe) bis zur Oberkante der Tab-Leiste. Daran richten sich Titel und Knopf aus; nur Hintergrund und Rollinhalt
        // reichen darüber hinaus (unter den Kopf, wo der Inhalt ausblendet).
        GeometryReader { geo in
            let kopfUnten = max(geo.frame(in: .global).minY, 0)
            ZStack(alignment: .bottom) {
                Self.hintergrund
                    .ignoresSafeArea()
                ScrollView {
                    VStack(spacing: 0) {
                        Text("Erklärung zum Stundenplan")
                            .font(.system(size: 22, weight: .bold))
                            .foregroundStyle(Self.titelFarbe)
                        Text("Alles Wichtige zum Umgang mit dem Stundenplan auf einen Blick.")
                            .font(.system(size: 15))
                            .foregroundStyle(Self.textFarbe)
                            .padding(.top, 15.5)
                            .padding(.horizontal, 24)
                        VStack(alignment: .leading, spacing: 22.3) {
                            ForEach(eintraege) { eintrag in
                                zeile(eintrag)
                            }
                        }
                        .padding(.top, 26)
                    }
                    .multilineTextAlignment(.center)
                    // Vorlage: Titel-Oberkante 148 pt, Kopf (Knöpfe) endet bei ≈ 106 pt → 42 pt unter dem Kopf
                    .padding(.top, kopfUnten + 42)
                    .padding(.bottom, 35 + 42 + 24)
                }
                .scrollIndicators(.hidden)
                .mask {
                    VStack(spacing: 0) {
                        // oben: unter dem Kopf blendet der Inhalt fast ganz aus
                        LinearGradient(stops: [.init(color: .clear, location: 0), .init(color: .black.opacity(0.12), location: 0.6),
                                               .init(color: .black, location: 1)], startPoint: .top, endPoint: .bottom)
                            .frame(height: kopfUnten + 30)
                        Color.black
                        // unten: knapp über dem Knopf ausblenden
                        LinearGradient(colors: [.black, .clear], startPoint: .top, endPoint: .bottom)
                            .frame(height: 24)
                        Color.clear
                            .frame(height: 35 + 42 + 4)
                    }
                }
                .ignoresSafeArea(.container, edges: .top)
                Button(action: schliessen) {
                    Text("Weiter")
                        .font(.system(size: 17, weight: .bold))
                        .foregroundStyle(.white)
                        .padding(.horizontal, 20.3)
                        .frame(height: 42)
                        .background(Farben.heute, in: Capsule())
                        .contentShape(Capsule())
                }
                .buttonStyle(.plain)
                // 35 pt über der Tab-Leiste (Unterkante dieses Rahmens)
                .padding(.bottom, 35)
            }
        }
    }

    @ViewBuilder
    private func kreis(_ eintrag: Eintrag) -> some View {
        switch eintrag.kreis {
        case let .farbe(flaeche, rand):
            Circle()
                .fill(flaeche)
                .overlay(Circle().strokeBorder(rand, lineWidth: 2))
                .frame(width: 52, height: 52)
        case .grau:
            Circle()
                .fill(Self.grauKreis)
                .frame(width: 50, height: 50)
        }
    }

    private func zeile(_ eintrag: Eintrag) -> some View {
        HStack(alignment: .top, spacing: 15) {
            kreis(eintrag)
                .overlay { eintrag.symbol.foregroundStyle(Self.symbolFarbe) }
                .frame(width: 52, height: 52)
            VStack(alignment: .leading, spacing: 0) {
                Text(eintrag.titel)
                    .font(.system(size: 17, weight: .semibold))
                    .foregroundStyle(Self.textFarbe)
                Text(eintrag.text)
                    .font(.system(size: 15))
                    .lineSpacing(2.7)
                    .foregroundStyle(Self.textFarbe)
                    .padding(.top, 1.6)
                    .fixedSize(horizontal: false, vertical: true)
                if eintrag.link {
                    Button("Mehr Infos") {
                        if let url = URL(string: UIApplication.openSettingsURLString) { oeffnen(url) }
                    }
                    .font(.system(size: 15))
                    .foregroundStyle(Self.titelFarbe)
                    .buttonStyle(.plain)
                    .padding(.top, 14)
                }
            }
            .multilineTextAlignment(.leading)
            .padding(.top, 1)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.leading, 23)
        .padding(.trailing, 20)
        .accessibilityElement(children: .combine)
    }
}

/// Legende (⋮-Menü → Hilfe): Kartenfarben und -zeichen; optional Bedienung (`hilfe`) und Angaben zur Woche (`plan`).
struct PlanInfoView: View {
    let titel: String
    let plan: Wochenplan?
    var hilfe: Bool = false
    @Environment(\.dismiss) private var systemSchliessen
    @Environment(\.blattSchliessen) private var blattSchliessen

    /// Randloses iPhone-Blatt mit eigener Animation schließen, sonst das Systemblatt.
    private func schliessen() {
        if let blattSchliessen { blattSchliessen() } else { systemSchliessen() }
    }

    var body: some View {
        VStack(spacing: 0) {
            // Kopf wie bei den Stundendetails: runder Glasknopf X links, Titel mittig
            Blattkopf(symbol: "xmark", symbolText: "Schließen", aktion: { schliessen() }) {
                Blatttitel(titel: titel)
            }
            List {
                if hilfe {
                    Section("Bedienung") {
                        hilfezeile("hand.draw", "Waagrecht wischen: nächste bzw. vorherige Woche (in der Tagesansicht die nächsten Tage).")
                        hilfezeile("hand.tap", "Stunde antippen: Details mit Lehrstoff, Schüler*innen, Hausaufgaben und Notizen.")
                        hilfezeile("calendar.day.timeline.left", "Tag im Kopf antippen: Tagesansicht; erneut antippen: zurück zur Woche.")
                        hilfezeile("arrow.uturn.backward", "„KW“ links oben bzw. den Reiter „Stundenplan“ erneut antippen: zurück zur heutigen Woche.")
                        hilfezeile("rectangle.split.3x1", "⋮ → Ansicht: Tag, 2 Tage, 3 Tage oder Woche.")
                        hilfezeile("calendar", "⋮ → Gehe zu Datum: Tag im Kalender wählen und „Auswählen“ tippen; „Heute“ springt zum heutigen Tag.")
                        hilfezeile("chevron.down", "Planname oben antippen: anderen Stundenplan (Klasse, Lehrkraft, Raum) wählen.")
                    }
                    Section("Schüler*innen (Lehrkräfte)") {
                        hilfezeile("checkmark.circle", "Von links nach rechts wischen: anwesend.")
                        hilfezeile("clock", "Von rechts nach links wischen: abwesend; „War in Vorstunde abwesend!“ weist auf Fehlzeiten der Vorstunde hin.")
                        hilfezeile("book.closed", "Buch: neuer Klassenbucheintrag; Uhr: Abwesenheiten der Person bearbeiten.")
                    }
                }
                if let plan {
                    Section("Plan") {
                        LabeledContent("Plan", value: plan.name.isEmpty ? titel : plan.name)
                        LabeledContent("Kalenderwoche", value: "\(Datumsformat.kalenderwoche(Datumsformat.datum(plan.montag) ?? Date()))")
                        if !plan.woche.isEmpty {
                            LabeledContent("Woche", value: plan.woche.count == 1 ? "\(plan.woche)-Woche" : plan.woche)
                        }
                    }
                }
                Section("Legende") {
                    legende(Farben.karte, rand: nil, "Unterricht wie geplant")
                    legende(Farben.aenderungHintergrund, rand: Farben.aenderungRand, "Vertretung, Änderung bzw. Raumänderung (grün hinterlegt: geänderter Wert)")
                    legende(Farben.entfallHintergrund, rand: Farben.entfallRand, "Entfall (durchgestrichen)")
                    legende(Farben.pruefungHintergrund, rand: Farben.pruefungRand, "Klausur bzw. Prüfung (nur diese gelb)")
                    legende(Farben.aenderungHintergrund, rand: Farben.aenderungRand, "Veranstaltung (Lehrkräfte, Text, Räume; abwesende Lehrkräfte durchgestrichen)")
                    HStack(spacing: 12) {
                        Eckklammern(laenge: 8, radius: 3)
                            .stroke(Farben.eckklammer, lineWidth: 1.4)
                            .frame(width: 34, height: 22)
                        Text("Stunde läuft ohne die Lehrkraft (abgegeben bzw. abwesend, Kürzel durchgestrichen)")
                    }
                    HStack(spacing: 12) {
                        RoundedRectangle(cornerRadius: 4, style: .continuous)
                            .strokeBorder(Farben.bereitschaftRand, style: StrokeStyle(lineWidth: 1.5, dash: [4, 2]))
                            .frame(width: 34, height: 22)
                        Text("Bereitschaft")
                    }
                    HStack(spacing: 12) {
                        HStack(spacing: 0) {
                            RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                                .fill(Farben.aufsichtBalken)
                                .frame(width: 3, height: 10)
                                .padding(.leading, 3)
                            Spacer(minLength: 0)
                        }
                        .frame(width: 34, height: 14)
                        .background(Farben.karte, in: RoundedRectangle(cornerRadius: 3, style: .continuous))
                        .overlay {
                            RoundedRectangle(cornerRadius: 3, style: .continuous)
                                .strokeBorder(Farben.linie, lineWidth: 0.5)
                        }
                        Text("Pausenaufsicht")
                    }
                    legende(Farben.ferienHintergrund, rand: nil, "Ferien, Feiertag oder unterrichtsfrei")
                    HStack(spacing: 12) {
                        Infozeichen()
                            .frame(width: 34)
                        Text("Hinweis bzw. Notiz zur Stunde")
                    }
                    HStack(spacing: 12) {
                        Hausaufgabenzeichen()
                            .frame(width: 34)
                        Text("Hausaufgabe fällig")
                    }
                    HStack(spacing: 12) {
                        Rectangle()
                            .fill(Farben.jetztLinie)
                            .frame(width: 34, height: 2)
                        Text("Aktuelle Uhrzeit")
                    }
                }
            }
            .listStyle(.insetGrouped)
            .scrollContentBackground(.hidden)
            .background(Farben.grund)
        }
        .background(Farben.blatt.ignoresSafeArea())
    }

    private func hilfezeile(_ symbol: String, _ text: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            Image(systemName: symbol)
                .font(.system(size: 16, weight: .regular))
                .foregroundStyle(Farben.akzent)
                .frame(width: 34)
            Text(text)
                .font(.system(size: 15))
        }
    }

    private func legende(_ farbe: Color, rand: Color?, _ text: String) -> some View {
        HStack(spacing: 12) {
            RoundedRectangle(cornerRadius: 3, style: .continuous)
                .fill(farbe)
                .overlay {
                    RoundedRectangle(cornerRadius: 3, style: .continuous)
                        .strokeBorder(rand ?? Farben.linie, lineWidth: rand == nil ? 0.5 : 1.5)
                }
                .frame(width: 34, height: 22)
            Text(text)
        }
    }
}

// MARK: - Wochenraster

/// Auswahl für die Stundendetails: alle Stunden derselben Zeit (Reiter), geöffnet bei `start`.
struct Detailauswahl: Identifiable {
    let id = UUID()
    let karten: [Karte]
    let start: Int
}

/// Höhen im Raster: Abstand oben, Beginn des Rasters, Punkte je Minute.
/// Pausen mit Aufsicht werden bei Bedarf gedehnt, damit die Aufsicht vollständig in die Lücke passt.
struct Rastermass: Equatable {
    /// Zusätzliche Höhe in einer Pause (beginn…ende in Minuten; bei beginn == ende ein Sprung an dieser Stelle).
    struct Dehnung: Equatable {
        let beginn: Int
        let ende: Int
        let extra: CGFloat
    }

    let oben: CGFloat
    let start: Int
    let proMinute: CGFloat
    var dehnungen: [Dehnung] = []

    /// Oberkante bei dieser Minute (was hier beginnt).
    func y(_ minute: Int) -> CGFloat {
        position(minute, ende: false)
    }

    /// Unterkante bei dieser Minute (was hier endet) – unterscheidet sich nur an Sprüngen ohne Pausenlänge.
    func yEnde(_ minute: Int) -> CGFloat {
        position(minute, ende: true)
    }

    private func position(_ minute: Int, ende: Bool) -> CGFloat {
        var wert = oben + CGFloat(minute - start) * proMinute
        for d in dehnungen {
            if d.ende > d.beginn {
                if minute >= d.ende {
                    wert += d.extra
                } else if minute > d.beginn {
                    wert += d.extra * CGFloat(minute - d.beginn) / CGFloat(d.ende - d.beginn)
                }
            } else if minute > d.beginn || (minute == d.beginn && !ende) {
                wert += d.extra
            }
        }
        return wert
    }

    /// Dehnungen für die Pausen der Aufsichten: jede Lücke mindestens `mindestens` Punkte hoch.
    static func dehnungen(_ aufsichten: [Kachel], proMinute: CGFloat, mindestens: CGFloat) -> [Dehnung] {
        var extra: [Int: (ende: Int, extra: CGFloat)] = [:]
        for a in aufsichten {
            let luecke = CGFloat(max(0, a.ende - a.beginn)) * proMinute
            let noetig = mindestens - luecke
            guard noetig > 0.5 else { continue }
            if let alt = extra[a.beginn], alt.extra >= noetig { continue }
            extra[a.beginn] = (max(a.beginn, a.ende), noetig)
        }
        return extra.keys.sorted().map { Dehnung(beginn: $0, ende: extra[$0]?.ende ?? $0, extra: extra[$0]?.extra ?? 0) }
    }
}

/// Zwischenspeicher für `Rasterrahmen`: neu berechnet nur, wenn sich Seiten (Woche, Stand des Plans), Planart, Element oder die
/// Maße ändern – nicht bei jeder Verschiebung während des Wischens (der Rahmen baut alle Karten der drei Seiten).
final class Rahmenspeicher {
    private var speicher: [String: Rasterrahmen] = [:]

    func rahmen(seiten: [Rasterseitendaten], typ: String, element: String, kompakt: Bool, tagesansicht: Bool,
                untenFrei: CGFloat) -> Rasterrahmen? {
        let teile = seiten.map { d in
            "\(d.anfang.timeIntervalSince1970)/\(d.stand)/\(d.nurTage?.joined(separator: ",") ?? "")/\(d.plan?.typ ?? "")/"
                + "\(d.plan?.element ?? "")/\(d.plan?.montag ?? "-")/\(d.plan?.gesperrt ?? false)/\(d.plan?.karten.count ?? -1)"
        }
        let schluessel = teile.joined(separator: "|") + "#\(typ)#\(element)#\(kompakt)#\(tagesansicht)#\(untenFrei)"
        if let r = speicher[schluessel] { return r }
        guard let r = Rasterrahmen(seiten: seiten, mitte: 1, typ: typ, element: element, kompakt: kompakt, tagesansicht: tagesansicht,
                                   untenFrei: untenFrei) else { return nil }
        if speicher.count > 12 { speicher.removeAll() }
        speicher[schluessel] = r
        return r
    }
}

/// Daten einer Seite im Blätterraster (Woche bzw. Tage).
struct Rasterseitendaten: Identifiable, Equatable {
    /// Seitenanfang (Montag bzw. erster Tag)
    let anfang: Date
    let montag: Date
    let plan: Wochenplan?
    /// Tageweise Ansicht: nur diese Tage (yyyy-MM-dd), Spalten über die volle Breite (nil = ganze Woche).
    let nurTage: [String]?
    /// Stand der geladenen Woche(n) (für den Vergleich, ob neu gezeichnet werden muss)
    let stand: Int
    /// Eigene Abwesenheiten je Tag (yyyy-MM-dd): grauer Balken hinter den Stunden (nur „Mein Plan“, abschaltbar)
    let abwesenheiten: [String: [Abwesenheitsbalken]]

    var id: Date { anfang }

    /// Angezeigte Tage des Plans.
    var tage: [Tageskopf] {
        guard let plan else { return [] }
        guard let nurTage else { return plan.tage }
        return nurTage.compactMap { iso in plan.tage.first { $0.datum == iso } }
    }

    /// Tage im Kopf (yyyy-MM-dd): aus dem Plan, solange er lädt die erwarteten Tage (Mo.–Fr. bzw. die Tage der Seite).
    var kopftage: [String] {
        if plan != nil { return tage.map(\.datum) }
        if let nurTage { return nurTage }
        return (0..<5).map { Datumsformat.iso(Datumsformat.tage($0, nach: montag)) }
    }

    static func == (l: Rasterseitendaten, r: Rasterseitendaten) -> Bool {
        l.anfang == r.anfang && l.montag == r.montag && l.nurTage == r.nurTage && l.stand == r.stand
            && (l.plan == nil) == (r.plan == nil) && l.plan?.montag == r.plan?.montag
            && l.plan?.gesperrt == r.plan?.gesperrt && l.abwesenheiten == r.abwesenheiten
    }

    /// Kacheln je Tag aus dem Zwischenspeicher: gleiche Daten (Stand) liefern dieselben Kacheln mit denselben Kennungen –
    /// SwiftUI behält die Kartenansichten, statt sie bei jedem Zeichnen neu aufzubauen.
    func kacheln(typ: String, element: String) -> [String: [Kachel]] {
        guard let plan, !plan.gesperrt else { return [:] }
        let zeiten = Rasterzeit.aus(plan)
        let jetzt = Date()
        let minute = Int(jetzt.timeIntervalSinceReferenceDate / 60)
        let basis = "\(typ)|\(element)|\(plan.montag)|\(stand)|\(nurTage?.joined(separator: ",") ?? "w")|\(minute)"
        return Dictionary(
            tage.map { tag in
                (tag.datum, Kachelspeicher.kacheln(basis + "|" + tag.datum) {
                    Kachelbau.tag(tag, plan: plan, raster: zeiten, typ: typ, element: element, jetzt: jetzt)
                })
            },
            uniquingKeysWith: { erste, _ in erste })
    }
}

/// Gemeinsame Höhen aller drei Seiten des Blätterrasters: Zeitraster (der mittleren Seite), Rastermaß mit den Dehnungen
/// aller Seiten – so stehen Zeitleiste, Linien und Karten beim Wischen auf derselben Höhe.
struct Rasterrahmen: Equatable {
    /// Zeitraster der Zeitleiste
    let zeiten: [Rasterzeit]
    let start: Int
    let ende: Int
    let mass: Rastermass
    /// Gesamthöhe der Scrollfläche
    let hoehe: CGFloat
    /// Pillen vor der ersten Stunde (Aufsicht, ganztägiger Termin) auf einer der Seiten
    let vorErster: Bool
    /// Aufsichten dicht am Plan: Tagesansicht und iPhone (alle Ansichten)
    let dichteAufsicht: Bool
    let tagesansicht: Bool
    /// iPhone (schmale Breite): schmale Zeitspalte und kleinere Schrift
    let kompakt: Bool
    /// Vom unteren Rand verdeckter Bereich (Tab-Leiste): das Raster läuft darunter weiter
    let untenFrei: CGFloat
    /// Stundennummer („1.“) mittig zwischen Beginn und Ende in der Zeitleiste
    let stundenNummern: Bool

    /// Nachbau-Standard: feste Höhe je Minute, keine Pinch-Geste. Nachgemessen an den Vorlagen dunkel (iPhone, 1206 × 2622 px,
    /// 3 px/pt): Linienoberkanten 07:45 bei 514,5 px, 08:30 686, 09:15 857,5, 09:35 933,5 … 15:50 2359,5 px – 485 min auf
    /// 1845 px = 3,804 px/min = 1,268 pt/min (45 min = 171,2 px = 57,06 pt, Pause 20 min = 76 px = 25,36 pt). Die Höhen der
    /// Stunden und Pausen folgen damit maßstäblich dem Zeitraster des Plans. iPad gleich.
    static let proMinuteStandard: CGFloat = 1845.0 / 3 / 485
    static let abstandUnten: CGFloat = 28
    /// Vorlauf des Lehrerplans vor der 1. Stunde (Minuten)
    static let lehrerVorlauf = 30
    /// Leerer Streifen über der Linie der 1. Stunde, hell und dunkel gleich (Vorlage dc1bcf55: Kopf endet bei 468 px,
    /// Linie ab 514,5 px → 15,5 pt).
    static let obenAbstand: CGFloat = 15.5
    /// Aufsicht vor der 1. Stunde: auf Wunsch so hoch wie die Aufsichten in den Pausen (Pause mindestens 24 pt, in der
    /// Tagesansicht 30 pt; Pille = Lücke − 2 pt, höchstens 22 bzw. 26 pt) direkt auf der Linie der 1. Stunde, darüber
    /// mindestens 4 pt Luft (der Streifen über der Linie wächst entsprechend).
    static func pillenHoehe(tage: Bool) -> CGFloat { tage ? 26 : 21 }
    static let pillenLuft: CGFloat = 4
    /// Höhe der Pillen vor der 1. Stunde in diesem Raster
    let pillenHoehe: CGFloat

    /// Breite der Zeitleiste: iPhone 44 pt wie in der Vorlage (Linien ab 132 px bei 3 px/pt, Spalten 71,6 pt), iPad 45 pt.
    static func rinnenBreite(kompakt: Bool) -> CGFloat { kompakt ? 44 : 45 }
    var rinnenBreite: CGFloat { Self.rinnenBreite(kompakt: kompakt) }
    /// Abstand zwischen den Karten benachbarter Tage. iPhone nachgemessen (Vorlagen dunkel, 3 px/pt): Karten 208 px breit,
    /// 7 px = 2,33 pt Abstand, 3 px = 1 pt hinter dem Spaltenbeginn (rechts bleiben 4 px bis zum Bildschirmrand); vorher 2 pt.
    var tagesLuecke: CGFloat { kompakt ? 7.0 / 3 : 3 }
    /// Versatz der Karten gegen den Spaltenbeginn (iPhone nachgemessen 1 pt; iPad mittig)
    var tagesVersatz: CGFloat { kompakt ? 1 : 1.5 }

    /// nil, solange keine der Seiten geladen ist.
    init?(seiten: [Rasterseitendaten], mitte: Int, typ: String, element: String, kompakt: Bool, tagesansicht: Bool,
          untenFrei: CGFloat) {
        let geladen = seiten.compactMap(\.plan)
        let mittelplan = seiten.indices.contains(mitte) ? seiten[mitte].plan : nil
        guard let leitplan = mittelplan ?? geladen.first else { return nil }
        let zeiten = Rasterzeit.aus(leitplan)
        let alleZeiten = geladen.flatMap { Rasterzeit.aus($0) }
        let start = min(zeiten.first?.beginn ?? 480, alleZeiten.map(\.beginn).min() ?? 480)
        let ende = max(zeiten.last?.ende ?? 960, alleZeiten.map(\.ende).max() ?? 960)
        var vorErster = false
        var vorErsterPille = false
        var fruehMinuten = 0
        var pausenAufsichten: [Kachel] = []
        for s in seiten {
            let t = StundenplanView.seitenTyp(s, standard: typ)
            let liste = s.kacheln(typ: t, element: element).values.flatMap { $0 }
            if liste.contains(where: \.vorErsterStunde) { vorErster = true }
            // Pillen fester Größe vor der 1. Stunde (ganztägiger Termin, Frühaufsicht ohne Dauer im Zeitraster)
            if liste.contains(where: { $0.vorErsterStunde && !$0.fruehaufsichtMitZeit }) { vorErsterPille = true }
            // Frühaufsicht mit Dauer laut Zeitraster: so viele Minuten Raster über der Linie der 1. Stunde
            fruehMinuten = max(fruehMinuten, liste.filter(\.fruehaufsichtMitZeit).map { $0.ende - $0.beginn }.max() ?? 0)
            pausenAufsichten += liste.filter { $0.art == .aufsicht && $0.inPause && !$0.vorErsterStunde }
        }
        let dicht = tagesansicht || kompakt
        // Pillen vor der 1. Stunde (Aufsicht, ganztägiger Termin) brauchen über der Linie der 1. Stunde Platz
        let pille = Self.pillenHoehe(tage: seiten.contains { $0.nurTage != nil })
        // Lehrkraft (iPhone): das Raster beginnt 30 Minuten vor der 1. Stunde – der leere Streifen über der ersten Linie ist
        // der Zeitraum der Aufsicht vor der 1. Stunde (Vorlagen 00e27251, 6a2e7724, 3beee594, da72165b, eedec6e2: erste
        // Linie 08:00, Raster ab 07:30, „STD-früh“ direkt über der Linie); Klassen- und Schülerpläne ohne Vorlauf
        // (567a139b, 6d696e75, 0837d301: Linie der 1. Stunde 15,33 pt unter dem Kopf)
        // Frühaufsicht mit Dauer im Zeitraster: das Raster beginnt mindestens mit ihr (maßstäblich wie die Pausen)
        let vorlauf = max(kompakt && typ == "lehrer" ? Self.lehrerVorlauf : 0, fruehMinuten)
        // Feste Höhe je Minute (Nachbau-Standard, unabhängig von Sichthöhe und Gerät)
        let proMinute = Self.proMinuteStandard
        let vorErsterPlatz: CGFloat = vorErsterPille ? pille + Self.pillenLuft : 0
        let oben: CGFloat = max(Self.obenAbstand + CGFloat(vorlauf) * proMinute, vorErsterPlatz)
        let mass = Rastermass(oben: oben, start: start, proMinute: proMinute,
                              dehnungen: Rastermass.dehnungen(pausenAufsichten, proMinute: proMinute,
                                                              mindestens: 19))
        self.zeiten = zeiten
        self.start = start
        self.ende = ende
        self.mass = mass
        self.hoehe = mass.y(ende) + Self.abstandUnten + untenFrei
        self.vorErster = vorErster
        self.pillenHoehe = pille
        self.dichteAufsicht = dicht
        self.tagesansicht = tagesansicht
        self.kompakt = kompakt
        self.untenFrei = untenFrei
        // Stundennummern („1.“) immer (ausdrücklicher Wunsch), wie in den dunklen Vorlagen – außer das Stundenplanformat blendet sie aus
        self.stundenNummern = leitplan.format?.stundennummer ?? true
    }

    static func == (l: Rasterrahmen, r: Rasterrahmen) -> Bool {
        l.stundenNummern == r.stundenNummern && l.start == r.start && l.ende == r.ende && l.mass == r.mass && l.hoehe == r.hoehe && l.vorErster == r.vorErster && l.pillenHoehe == r.pillenHoehe
            && l.dichteAufsicht == r.dichteAufsicht && l.tagesansicht == r.tagesansicht && l.kompakt == r.kompakt
            && l.zeiten.map { [$0.nr, $0.beginn, $0.ende] } == r.zeiten.map { [$0.nr, $0.beginn, $0.ende] }
    }
}

/// Maße der Systemschrift, um Text auf eine feste Grundlinie zu setzen.
enum Schriftmass {
    /// Höhe des Kopfs aus KW/Monat bzw. Wochentag/Tageszahl (iPhone)
    static let kopfHoehe: CGFloat = 36.5

    static func unterlaenge(_ schrift: CGFloat) -> CGFloat { schrift * 0.2412 }
}

private extension View {
    /// Text mit der Grundlinie `linie` Punkte unter der Oberkante; das Feld endet an seiner Unterlänge.
    func grundlinie(_ linie: CGFloat, schrift: CGFloat) -> some View {
        frame(height: linie + Schriftmass.unterlaenge(schrift), alignment: .bottom)
    }
}

/// Pfeil neben dem Plannamen (Vorlage: 31,5 × 17,9 px, Strich 4,5 px, runde Enden).
private struct Titelpfeil: View {
    var body: some View {
        Path { p in
            p.move(to: CGPoint(x: 0.75, y: 0.75))
            p.addLine(to: CGPoint(x: 5.25, y: 5.22))
            p.addLine(to: CGPoint(x: 9.75, y: 0.75))
        }
        .stroke(style: StrokeStyle(lineWidth: 1.5, lineCap: .round, lineJoin: .round))
        .frame(width: 10.5, height: 5.97)
    }
}

/// Info-Zeichen oben rechts bei Klassenplänen (Vorlage: Kreis 72 px, Strich 4,5 px, „i“ mit Füßchen).
private struct Infokreis: View {
    var body: some View {
        ZStack {
            Path { p in
                p.addEllipse(in: CGRect(x: 0.75, y: 0.75, width: 22.5, height: 22.5))
                p.move(to: CGPoint(x: 10.2, y: 10.17))
                p.addLine(to: CGPoint(x: 12, y: 10.17))
                p.addLine(to: CGPoint(x: 12, y: 17.5))
                p.move(to: CGPoint(x: 10.27, y: 17.5))
                p.addLine(to: CGPoint(x: 13.73, y: 17.5))
            }
            .stroke(style: StrokeStyle(lineWidth: 1.5, lineCap: .round, lineJoin: .round))
            Circle()
                .frame(width: 2.4, height: 2.4)
                .position(x: 12, y: 6.03)
        }
        .foregroundStyle(Farben.leistenSymbol)
        .frame(width: 24, height: 24)
    }
}

/// „KW / Monat“ links oben – steht beim Wischen fest. Ein Tipp führt zur aktuellen Woche (Tagesansicht: zurück zur Woche).
struct KWFeld: View {
    let montag: Date
    let breite: CGFloat
    let kompakt: Bool
    let tageModus: Bool
    let antippen: () -> Void
    @Environment(\.colorScheme) private var schema

    /// iPhone, Vorlagen hell in voller Auflösung (3 px/pt): passt „KW n“ in die schmale Spalte, steht die Woche größer und der
    /// Monat 14 pt („KW 2“ 12,9 pt, „KW 51“ mit der schmalen 1 11,7 pt); sonst („KW 50“, „KW 52“) 11,25 und 17 pt. Grundlinien
    /// ab Oberkante des Felds.
    private var masse: (kw: CGFloat, monat: CGFloat, kwLinie: CGFloat, monatLinie: CGFloat) {
        let kw = "\(Datumsformat.kalenderwoche(montag))"
        if kw.count == 1 { return (12.9, 14, 13.4, 32.4) }
        if kw.contains("1") { return (11.7, 14, 13.33, 31.05) }
        return (11.25, 17, 11.28, 32.07)
    }

    private var kwText: some View {
        Text("KW \(Datumsformat.kalenderwoche(montag))").foregroundStyle(Farben.kopfText2)
    }

    private var monatText: some View {
        Text(Wochenkopf.monat(montag)).tracking(-0.18).foregroundStyle(Farben.kopfText)
    }

    var body: some View {
        Group {
            if kompakt {
                let m = masse
                VStack(alignment: .leading, spacing: 0) {
                    kwText
                        .font(.system(size: m.kw))
                        .fixedSize()
                        .grundlinie(m.kwLinie, schrift: m.kw)
                    monatText
                        .font(.system(size: m.monat, weight: .semibold))
                        .fixedSize()
                        .grundlinie(m.monatLinie - m.kwLinie - Schriftmass.unterlaenge(m.kw), schrift: m.monat)
                }
                .frame(width: breite, height: Schriftmass.kopfHoehe, alignment: .top)
            } else {
                VStack(alignment: .leading, spacing: 3) {
                    kwText.font(.system(size: 12))
                    monatText.font(.system(size: 18, weight: .medium))
                }
                .padding(.leading, 6)
                .frame(width: breite, alignment: .leading)
            }
        }
        .lineLimit(1)
        .minimumScaleFactor(0.6)
        .contentShape(Rectangle())
        .onTapGesture { antippen() }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isButton)
        .accessibilityHint(tageModus ? "Zurück zur Wochenansicht" : "Zur aktuellen Woche")
    }
}

/// Tageszeile einer Seite (.weekhead): Wochentag und Tageszahl (heute orange) über jeder Spalte; gleitet mit dem Raster.
/// Ein Tipp öffnet die Tagesansicht (in der Tagesansicht zurück zur Woche).
struct KopfSeite: View, Equatable {
    let tage: [String]
    let kompakt: Bool
    let breite: CGFloat
    let rand: CGFloat
    var antippbar: Bool = true
    var tagAntippen: ((String) -> Void)? = nil

    static func == (l: KopfSeite, r: KopfSeite) -> Bool {
        l.tage == r.tage && l.kompakt == r.kompakt && l.breite == r.breite && l.rand == r.rand && l.antippbar == r.antippbar
    }

    var body: some View {
        let spaltenBreite = max(kompakt ? 34 : 40, (breite - rand) / CGFloat(max(tage.count, 1)))
        let einzeln = tage.count == 1
        HStack(alignment: .bottom, spacing: 0) {
            ForEach(tage, id: \.self) { iso in
                let heute = Datumsformat.istHeute(iso)
                // Vorlagen hell (3 px/pt): Wochentag 12,5 pt Regular, Tageszahl 15,7 pt Semibold (Ziffernhöhe 34 px), Grundlinien
                // 12,37 und 32,73 pt unter der Oberkante
                let wochentag = Text(Datumsformat.anzeige(iso, "EE"))
                    .font(.system(size: 12.5, weight: .regular))
                    .foregroundStyle(heute ? Farben.heute : Farben.kopfText2)
                let zahl = Text(Datumsformat.anzeige(iso, "d"))
                    .font(.system(size: kompakt ? 15.7 : 18, weight: kompakt ? .semibold : .medium))
                    .tracking(kompakt ? 0.4 : -0.36)
                    .foregroundStyle(heute ? Farben.heute : Farben.kopfText)
                VStack(spacing: kompakt ? 0 : 3) {
                    if kompakt {
                        wochentag.grundlinie(12.37, schrift: 12.5)
                        zahl
                            // gleicht den Zeichenabstand hinter der letzten Ziffer aus
                            .padding(.leading, 0.6)
                            .grundlinie(32.73 - 12.37 - Schriftmass.unterlaenge(12.5), schrift: 15.7)
                    } else {
                        wochentag
                        zahl
                    }
                }
                .frame(height: kompakt ? Schriftmass.kopfHoehe : nil, alignment: .top)
                .lineLimit(1)
                .frame(width: spaltenBreite)
                .contentShape(Rectangle())
                .onTapGesture { if antippbar { tagAntippen?(iso) } }
                .accessibilityElement(children: .combine)
                .accessibilityLabel(Datumsformat.anzeige(iso, "EEEE, d. MMMM"))
                .accessibilityAddTraits(antippbar ? .isButton : [])
                .accessibilityHint(antippbar ? (einzeln ? "Zurück zur Wochenansicht" : "Tagesansicht öffnen") : "")
            }
            Spacer(minLength: 0)
        }
        .frame(width: breite, alignment: .leading)
    }
}

/// Linien der Stunden (.slotrow) über die Breite rechts der Zeitleiste – stehen beim Wischen fest.
struct Rasterlinien: View, Equatable {
    let rahmen: Rasterrahmen
    let breite: CGFloat

    var body: some View {
        let mass = rahmen.mass
        let zeiten = rahmen.zeiten
        let rinne = rahmen.rinnenBreite
        ZStack(alignment: .topLeading) {
            ForEach(Array(zeiten.enumerated()), id: \.element.id) { eintrag in
                let z = eintrag.element
                let naechste: Rasterzeit? = eintrag.offset + 1 < zeiten.count ? zeiten[eintrag.offset + 1] : nil
                let pauseDanach = naechste == nil || (naechste?.beginn ?? 0) > z.ende
                linie(breite: breite - rinne)
                    .offset(x: rinne, y: mass.y(z.beginn))
                if pauseDanach {
                    linie(breite: breite - rinne)
                        .offset(x: rinne, y: mass.yEnde(z.ende))
                }
            }
        }
        .frame(width: breite, height: rahmen.hoehe, alignment: .topLeading)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }

    private func linie(breite: CGFloat) -> some View {
        Rectangle()
            .fill(Farben.rasterLinie)
            .frame(width: max(breite, 0), height: 1)
    }
}

/// Zeitleiste links (Beginn und Ende der Stunden, bei hohen Stunden die Nummer): steht beim Wischen fest und scrollt
/// senkrecht mit dem Raster. Der Streifen fängt das Antippen ab (darunter liegt verdeckt die linke Nachbarseite).
struct Zeitleiste: View, Equatable {
    let rahmen: Rasterrahmen

    /// Uhrzeiten auf dem iPhone (nachgemessen 11 pt Regular, proportionale Ziffern)
    static let zeitSchrift: CGFloat = 11
    /// Beginn: Grundlinie nachgemessen 10,78 pt unter der Linienoberkante, die Oberlänge (0,952 em) liefert 10,47 pt
    static let beginnVersatz: CGFloat = 0.3

    var body: some View {
        let mass = rahmen.mass
        let zeiten = rahmen.zeiten
        let kompakt = rahmen.kompakt
        ZStack(alignment: .topLeading) {
            ForEach(Array(zeiten.enumerated()), id: \.element.id) { eintrag in
                let z = eintrag.element
                let oben = mass.y(z.beginn)
                let unten = mass.yEnde(z.ende)
                let naechste: Rasterzeit? = eintrag.offset + 1 < zeiten.count ? zeiten[eintrag.offset + 1] : nil
                let pauseDanach = naechste == nil || (naechste?.beginn ?? 0) > z.ende
                // iPhone nachgemessen (Vorlagen dunkel 567a139b/6d696e75, 3 px/pt): 11 pt Regular (Ziffernhöhe 23,25 px
                // = 7,75 pt gegen 25,36 px bei der 12-pt-Kartenschrift; vorher 11,8 pt), Ziffern proportional („09:15“
                // steht 2,5 px weiter rechts als „09:35“ – keine Tabellenziffern), #bec8cf, mittig in der Zeitleiste
                // (Mitte 21,9 pt); Grundlinie 10,78 pt unter der Oberkante der Linie (Ziffern 3,05 pt darunter)
                Text(Rasterzeit.uhrzeit(z.beginn))
                    .font(kompakt ? .system(size: Self.zeitSchrift, weight: .regular)
                                  : .system(size: 12, weight: .medium).monospacedDigit())
                    .tracking(kompakt ? 0 : 0.12)
                    .foregroundStyle(Farben.rinne)
                    .fixedSize()
                    .frame(width: kompakt ? rahmen.rinnenBreite : nil)
                    .offset(x: kompakt ? 0 : 8, y: kompakt ? oben + Self.beginnVersatz : oben)
                // Stundennummer mittig (nachgemessen: 15 pt Regular, Ziffernhöhe 10,57 pt, Stamm 1,31 pt, #bec8cf, mittig in
                // der Zeitleiste; Ziffernmitte 0,6 pt unter der Mitte zwischen den Linienoberkanten – Mittel aus 1.–4.)
                if rahmen.stundenNummern && unten - oben > 36 {
                    Text("\(z.nr).")
                        .font(.system(size: kompakt ? 15 : 16, weight: .regular))
                        .foregroundStyle(kompakt ? Farben.rinne : Farben.tinte2)
                        .fixedSize()
                        .frame(width: kompakt ? rahmen.rinnenBreite : nil, height: 20)
                        .offset(x: kompakt ? 0 : 14, y: oben + (unten - oben) / 2 - 10 + (kompakt ? 0.6 : 0))
                }
                if pauseDanach {
                    // Ende vor der Pause: Grundlinie 2,5 pt über der Oberkante der Linie (nachgemessen 09:15 und 11:05:
                    // 2,41/2,6 pt; Unterlänge 11 pt × 0,241 = 2,65 pt → Textunterkante 0,15 pt unter der Linienoberkante)
                    Text(Rasterzeit.uhrzeit(z.ende))
                        .font(kompakt ? .system(size: Self.zeitSchrift, weight: .regular)
                                      : .system(size: 12, weight: .medium).monospacedDigit())
                        .tracking(kompakt ? 0 : 0.12)
                        .foregroundStyle(Farben.rinne)
                        .fixedSize()
                        .frame(width: kompakt ? rahmen.rinnenBreite : nil, height: 15, alignment: .bottom)
                        .offset(x: kompakt ? 0 : 8, y: kompakt ? unten + 0.15 - 15 : unten - 3 - 15)
                }
            }
        }
        .frame(width: rahmen.rinnenBreite, height: rahmen.hoehe, alignment: .topLeading)
        .contentShape(Rectangle())
        .accessibilityHidden(true)
    }
}

/// Raster einer Seite (Tagesspalten mit Kacheln, Ferien, Abwesenheiten, Jetzt-Linie) ohne Zeitleiste – gleitet beim
/// Wischen. Kacheln, Spuren und Zählstreifen kommen aus `Kachelbau` (Logik der PWA). Gesperrte Woche: „Anzeige gesperrt“;
/// noch nicht geladen: Ladekreis.
struct RasterSeite: View, Equatable {
    let daten: Rasterseitendaten
    let typ: String
    var element: String = ""
    let rahmen: Rasterrahmen
    /// Breite der Seite (ohne Zeitleiste)
    let breite: CGFloat
    /// Sperre für das Antippen während bzw. kurz nach Wischen und Scrollen
    var tippsperre: Tippsperre = Tippsperre()
    /// Antippen einer Pausenaufsicht.
    var aufsichtAntippen: ((Aufsicht) -> Void)? = nil
    /// Antippen einer Stunde: alle Stunden derselben Zeit und die angetippte.
    let antippen: ([Karte], Int) -> Void

    @Environment(\.displayScale) private var skala

    /// Raster nur neu zeichnen, wenn sich Seite, Planart, Element, Stand oder die gemeinsamen Höhen ändern
    /// (nicht bei jeder Verschiebung während des Wischens).
    static func == (l: RasterSeite, r: RasterSeite) -> Bool {
        l.daten == r.daten && l.typ == r.typ && l.element == r.element && l.rahmen == r.rahmen && l.breite == r.breite
    }

    private var kompakt: Bool { rahmen.kompakt }
    private var tagesLuecke: CGFloat { rahmen.tagesLuecke }
    private var tagesVersatz: CGFloat { rahmen.tagesVersatz }
    private var nurTage: [String]? { daten.nurTage }
    private var dichteAufsicht: Bool { rahmen.dichteAufsicht }

    var body: some View {
        let mass = rahmen.mass
        let tage = daten.tage
        let spalten = max(tage.count, 1)
        let rand: CGFloat = nurTage == nil ? 0 : 3
        let spaltenBreite = max(kompakt ? 34 : 40, (breite - rand) / CGFloat(spalten))
        ZStack(alignment: .topLeading) {
            if let plan = daten.plan {
                if plan.gesperrt {
                    // Woche außerhalb des Plan-Fensters: graublaue Fläche mit „Anzeige gesperrt“ (Blättern bleibt möglich);
                    // der Block scrollt mit und steht mittig zwischen Beginn der 1. und Ende der letzten Stunde
                    AnzeigeGesperrt(hinweis: plan.sperrhinweis, breite: breite, hoehe: rahmen.hoehe,
                                    mitte: (mass.y(rahmen.start) + mass.yEnde(rahmen.ende)) / 2)
                } else {
                    let kacheln = daten.kacheln(typ: typ, element: element)
                    ForEach(Array(tage.enumerated()), id: \.element.id) { eintrag in
                        tagesspalte(eintrag.element, kacheln: kacheln[eintrag.element.datum] ?? [], mass: mass,
                                    breite: spaltenBreite - tagesLuecke)
                            .offset(x: CGFloat(eintrag.offset) * spaltenBreite + tagesVersatz)
                    }
                    jetztLinie(tage: tage, mass: mass, spaltenBreite: spaltenBreite)
                }
            } else {
                ProgressView()
                    .frame(width: breite)
                    .offset(y: mass.y(rahmen.start) + 60)
            }
        }
        .frame(width: breite, height: rahmen.hoehe, alignment: .topLeading)
    }

    // MARK: Tagesspalte

    private func tagesspalte(_ tag: Tageskopf, kacheln: [Kachel], mass: Rastermass, breite: CGFloat) -> some View {
        let hoehe = rahmen.hoehe
        let zeiten = daten.plan.map { Rasterzeit.aus($0) } ?? rahmen.zeiten
        // Gleichzeitige Stunden (Kopplungen, Vertretung neben Entfall …) nebeneinander in gleich breiten Spuren wie im Web
        let belegung = Anordnungsspeicher.belegung(kacheln, spaltenBreite: breite, tagesansicht: nurTage?.count == 1)
        let vorErste = belegung.lagen.filter { $0.kachel.vorErsterStunde }.map(\.kachel.id)
        // Karten nach einer Pausenaufsicht liegen über ihr: deren Schatten fällt so nur auf den Grund, nie auf die Karte
        // darunter. Über eine Pause laufende Stunden beginnen früher und bleiben unter der Aufsicht. Mit gesperrten Feldern
        // bleibt die feste Reihenfolge.
        let pausenEnden = kacheln.contains(where: \.feld) ? [] : kacheln.filter(\.inPause).map(\.ende)
        let ebene: (Int) -> Double = { beginn in Double(10 * pausenEnden.filter { $0 <= beginn }.count) }
        return ZStack(alignment: .topLeading) {
            if tag.frei {
                // Vorlage 179: oben 15,5 pt unter dem Kopf (auch wenn die erste Linie tiefer liegt) und bis zum unteren
                // Rand (auch hinter der Tab-Leiste); seitlich wie die Karten – immer gleicher Abstand zum Nachbartag
                // Vorlage 2fae4494 (3 px/pt): Oberkante 16 pt unter dem Kopf, Spalten über die ganze Tagesbreite mit nur
                // 1 px Fuge zum Nachbartag; Inhalt mittig zwischen Beginn der 1. und Ende der letzten Stunde
                let feldOben = min(16, mass.y(mass.start) + 1)
                let fuge = 1 / max(skala, 1)
                let mitte = (mass.y(rahmen.start) + mass.yEnde(rahmen.ende)) / 2 - feldOben
                ferienfeld(tag, mitte: mitte)
                    .frame(width: breite + tagesLuecke - fuge, height: max(hoehe - feldOben, 20))
                    .offset(x: -tagesVersatz, y: feldOben)
            } else {
                // Eigene Abwesenheit: grauer Balken hinter den Stunden – die Karten liegen voll lesbar darüber
                ForEach(daten.abwesenheiten[tag.datum] ?? []) { b in
                    abwesenheitsfeld(b, belegung: belegung, mass: mass, breite: breite, vorErste: vorErste)
                        .zIndex(0)
                }
                ForEach(belegung.lagen) { lage in
                    let r = rechteck(lage, mass: mass, breite: breite, vorErste: vorErste)
                    kachelKnopf(lage.kachel, alle: kacheln, breite: r.width, hoehe: r.height)
                        .frame(width: r.width, height: r.height)
                        .offset(x: r.minX, y: r.minY)
                        .zIndex(ebene(lage.kachel.beginn) + (lage.kachel.feld ? 5 : (lage.kachel.inPause ? 6 : 2)))
                }
                ForEach(belegung.streifen) { st in
                    let r = streifenRechteck(st, zeiten: zeiten, mass: mass, breite: breite)
                    Button {
                        guard !tippsperre.gesperrt else { return }
                        // Liegen nur Pausenaufsichten dahinter, öffnen deren Details; sonst die Stunden als Reiter
                        if let stunde = st.kacheln.first(where: { $0.aufsicht == nil }) {
                            oeffnen(stunde, alle: kacheln, vorne: st.vorne)
                        } else if let a = st.kacheln.first?.aufsicht {
                            aufsichtAntippen?(a)
                        } else {
                            oeffnen(st.vorne, alle: kacheln, vorne: st.vorne)
                        }
                    } label: {
                        ZaehlstreifenView(streifen: st)
                    }
                    .buttonStyle(KartenKnopfStil())
                    .frame(width: r.width, height: r.height)
                    .offset(x: r.minX, y: r.minY)
                    .zIndex(ebene(st.beginn) + 3)
                }
            }
        }
        .frame(width: breite, height: hoehe, alignment: .topLeading)
    }

    /// Grauer Abwesenheitsbalken über die ganze Spaltenbreite. „Abwesend“ steht dezent nur in der größten Lücke ohne Karte
    /// (mindestens 18 pt hoch) – liegt überall eine Karte darüber, bleibt der Balken ohne Text.
    private func abwesenheitsfeld(_ b: Abwesenheitsbalken, belegung: Tagesbelegung, mass: Rastermass, breite: CGFloat,
                                  vorErste: [UUID]) -> some View {
        let oben = mass.y(b.beginn) + 1
        let unten = max(oben + 8, mass.yEnde(b.ende) - 1)
        let belegt = belegung.lagen.filter { !$0.kachel.inPause && !$0.kachel.vorErsterStunde }
            .map { rechteck($0, mass: mass, breite: breite, vorErste: vorErste) }
            .filter { $0.maxY > oben && $0.minY < unten }
            .sorted { $0.minY < $1.minY }
        // größte freie Lücke im Balken
        var luecke: (von: CGFloat, bis: CGFloat) = (oben, oben)
        var y = oben
        for r in belegt {
            if r.minY - y > luecke.bis - luecke.von { luecke = (y, r.minY) }
            y = max(y, r.maxY)
        }
        if unten - y > luecke.bis - luecke.von { luecke = (y, unten) }
        let textHoehe = luecke.bis - luecke.von
        return ZStack(alignment: .topLeading) {
            RoundedRectangle(cornerRadius: 6, style: .continuous)
                .fill(Farben.abwesendFlaeche.opacity(0.32))
                .frame(width: breite, height: unten - oben)
                .offset(y: oben)
            if textHoehe >= 18 {
                Text(b.text)
                    .font(.system(size: kompakt ? 11 : 12, weight: .medium))
                    .foregroundStyle(Farben.tinte2)
                    .lineLimit(2)
                    .minimumScaleFactor(0.7)
                    .multilineTextAlignment(.center)
                    .padding(.horizontal, 2)
                    .frame(width: breite, height: textHoehe)
                    .offset(y: luecke.von)
            }
        }
        .allowsHitTesting(false)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(b.text) \(Rasterzeit.uhrzeit(b.beginn))–\(Rasterzeit.uhrzeit(b.ende))")
    }

    @ViewBuilder
    private func kachelKnopf(_ k: Kachel, alle: [Kachel], breite: CGFloat, hoehe: CGFloat) -> some View {
        let ansicht = KachelView(kachel: k, gross: nurTage != nil, breite: breite, hoehe: hoehe)
        if k.antippbar {
            Button {
                // Nur ein echtes Antippen öffnet die Stunde – nicht das Ende einer Wisch- oder Scrollbewegung
                guard !tippsperre.gesperrt else { return }
                if let a = k.aufsicht {
                    aufsichtAntippen?(a)
                } else {
                    oeffnen(k, alle: alle, vorne: nil)
                }
            } label: {
                ansicht
            }
            .buttonStyle(KartenKnopfStil())
        } else {
            ansicht
        }
    }

    /// Stundendetails öffnen: alle Stunden derselben Zeit als Reiter, die angetippte ausgewählt.
    private func oeffnen(_ k: Kachel, alle: [Kachel], vorne: Kachel?) {
        let karten = Kachelbau.parallele(vorne ?? k, in: alle)
        let index = karten.firstIndex { $0.id == k.karte?.id } ?? 0
        antippen(karten, index)
    }

    /// Lage einer Kachel in Punkten.
    private func rechteck(_ lage: Kachellage, mass: Rastermass, breite: CGFloat, vorErste: [UUID]) -> CGRect {
        let k = lage.kachel
        var x = breite * lage.links
        let bereich = breite * lage.breite
        let n = CGFloat(max(1, lage.spuren))
        let spurBreite = (bereich - (n - 1) * lage.luecke) / n
        x += CGFloat(lage.spur) * (spurBreite + lage.luecke)
        // Jede Kachel genau eine Spur breit (wie im Web: width = 100 % / Zahl der Spuren)
        var w = spurBreite
        var y: CGFloat
        var h: CGFloat
        if k.fruehaufsichtMitZeit {
            // Frühaufsicht mit Dauer laut Zeitraster: wie die Aufsichten in den Pausen – füllt ihren Zeitraum bis zur Linie der
            // 1. Stunde (Lücke − 1 pt); mehrere nebeneinander wie die übrigen Pillen vor der 1. Stunde
            let anzahl = CGFloat(max(1, vorErste.count))
            let i = CGFloat(vorErste.firstIndex(of: k.id) ?? 0)
            w = (breite - (anzahl - 1) * 2) / anzahl
            x = i * (w + 2)
            (y, h) = pausenLage(beginn: k.beginn, ende: k.ende, mass: mass)
        } else if k.vorErsterStunde {
            // Pille über dem Raster (Aufsicht vor der ersten Stunde, ganztägiger Termin); mehrere nebeneinander
            let anzahl = CGFloat(max(1, vorErste.count))
            let i = CGFloat(vorErste.firstIndex(of: k.id) ?? 0)
            w = (breite - (anzahl - 1) * 2) / anzahl
            x = i * (w + 2)
            // Direkt auf der Linie der 1. Stunde (Unterkante an der Oberkante der Linie), wie im Original
            // Aufsicht vor der 1. Stunde ohne Dauer im Zeitraster wie in der Vorlage (eedec6e2): 11 pt hoch, 0,67 pt über der Linie
            h = k.art == .aufsicht ? 11 : rahmen.pillenHoehe
            y = bildpunkt(max(0, mass.y(mass.start) - h - (k.art == .aufsicht ? 0.67 : 0)))
        } else if k.inPause {
            // Aufsicht: mittig in der (bei Bedarf gedehnten) Pause, vollständig sichtbar; Breite und Spur wie jede Stunde
            (y, h) = pausenLage(beginn: k.beginn, ende: k.ende, mass: mass)
        } else {
            // Vorlage: Karte 1,5 pt unter der Oberkante der Linie, endet 0,5 pt vor der nächsten Linie
            y = mass.y(k.beginn) + 1.5
            h = max(16, mass.yEnde(k.ende) - mass.y(k.beginn) - 2)
        }
        return CGRect(x: x, y: y, width: max(w, 8), height: h)
    }

    /// Senkrechte Lage einer Pille in der (bei Bedarf gedehnten) Pause: mittig, vollständig sichtbar.
    /// Genau mittig zwischen der Unterkante der Linie davor (Linie 1 pt ab `yEnde(beginn)`) und der Oberkante der Linie
    /// danach (`y(ende)`), auf ganze Bildpunkte gerundet – gleicher Abstand nach oben und unten (auch nach der letzten
    /// Stunde und bei gedehnten Pausen ohne Pausenlänge).
    private func pausenLage(beginn: Int, ende: Int, mass: Rastermass) -> (y: CGFloat, h: CGFloat) {
        let oben = mass.yEnde(beginn) + 1
        let unten = mass.y(ende)
        let luecke = max(0, unten - oben)
        // Vorlagen 2bb77419 und 6a2e7724 (3 px/pt): die Pille füllt die Lücke zwischen den Linien bis auf je 1,5 px oben und
        // unten (Lücke 52 px → Pille 49 px, Lücke 55,5 px → 52,5 px), Abstand oben und unten gleich
        let h = max(12, luecke - 1)
        return (bildpunkt(oben + (luecke - h) / 2), h)
    }

    /// Auf ganze Bildpunkte runden (3x: Drittel-Punkte).
    private func bildpunkt(_ wert: CGFloat) -> CGFloat {
        let s = max(skala, 1)
        return (wert * s).rounded() / s
    }

    /// Zählerkarte: über den Zeitraum der verdeckten Kacheln (Minuten); liegen nur Pausenaufsichten dahinter, so hoch wie deren Pille.
    private func streifenRechteck(_ st: Zaehlstreifen, zeiten: [Rasterzeit], mass: Rastermass, breite: CGFloat) -> CGRect {
        if st.kacheln.allSatisfy({ $0.inPause && !$0.vorErsterStunde }) {
            let (y, h) = pausenLage(beginn: st.beginn, ende: st.ende, mass: mass)
            return CGRect(x: breite - Kachelbau.zaehlerBreite, y: y, width: Kachelbau.zaehlerBreite, height: h)
        }
        // Stunden ohne Pausenaufsichten: Beginn und Ende laut Raster (wie bisher); mit Aufsicht nach Uhrzeit der Kacheln
        let nurStunden = !st.kacheln.contains { $0.inPause }
        let beginn = (nurStunden ? zeiten.first(where: { $0.nr == st.von })?.beginn : nil) ?? st.beginn
        let ende = (nurStunden ? zeiten.first(where: { $0.nr == st.bis })?.ende : nil) ?? st.ende
        let y = mass.y(beginn) + 1.5
        return CGRect(x: breite - Kachelbau.zaehlerBreite, y: y, width: Kachelbau.zaehlerBreite, height: max(16, mass.yEnde(ende) - mass.y(beginn) - 2))
    }

    /// Art des freien Tages als Überschrift („Ferien“, „Feiertag“ …).
    private func freiTitel(_ tag: Tageskopf) -> String {
        switch tag.freiArt {
        case "ferien": return "Ferien"
        case "feiertag": return "Feiertag"
        case "wochenende": return "Wochenende"
        default: return "Unterrichtsfrei"
        }
    }

    /// Ferien und Feiertage: blaue Spalte über den ganzen Tag (Vorlagen 2fae4494 hell, 3b636036 dunkel, 3 px/pt): Fläche
    /// #d6ebff bzw. #6982c0, oben Ecken
    /// 4,67 pt; mittig Schloss 8,33 × 10 pt, „Ferien“ und der Name der Ferien 12,3 pt fett (Name mit Silbentrennung,
    /// Zeilen 18,67 pt), darunter „19.10.“ / „bis“ / „01.11.“ 11,5 pt normal in drei Zeilen (13 pt), alles #10161d.
    private func ferienfeld(_ tag: Tageskopf, mitte: CGFloat) -> some View {
        let titel = freiTitel(tag)
        let grund = (tag.freiGrund ?? "").trimmingCharacters(in: .whitespaces)
        let form = UnevenRoundedRectangle(topLeadingRadius: 4.67, bottomLeadingRadius: 0, bottomTrailingRadius: 0,
                                          topTrailingRadius: 4.67, style: .circular)
        // Dunkel (Vorlage 3b636036): 0,5 pt Rand #323c45 innen um jede Spalte, dazwischen 1 px Hintergrund
        return form
            .fill(Farben.ferienHintergrund)
            .overlay(form.strokeBorder(Farben.ferienRand, lineWidth: 0.5))
            .overlay(alignment: .top) {
                VStack(spacing: 0) {
                    Image(systemName: "lock.fill")
                        .font(.system(size: 9.5, weight: .semibold))
                        .frame(height: 10)
                    Text(titel)
                        .font(.system(size: 12.3, weight: .bold))
                        .padding(.top, 3)
                    if !grund.isEmpty, grund.lowercased() != titel.lowercased() {
                        Text(Self.silbentrennbar(grund))
                            .font(.system(size: 12.3, weight: .bold))
                            .lineSpacing(4)
                            .accessibilityLabel(grund)
                            .padding(.top, 2.66)
                    }
                    if let von = tag.freiVon, let bis = tag.freiBis, !von.isEmpty, !bis.isEmpty {
                        VStack(spacing: -0.72) {
                            Text(Datumsformat.anzeige(von, "dd.MM."))
                            if von != bis {
                                Text("bis")
                                Text(Datumsformat.anzeige(bis, "dd.MM."))
                            }
                        }
                        .font(.system(size: 11.5))
                        .padding(.top, 4.75)
                    }
                }
                .multilineTextAlignment(.center)
                .lineLimit(nil)
                .fixedSize(horizontal: false, vertical: true)
                .foregroundStyle(Farben.ferienTinte)
                .padding(.horizontal, 2)
                // Mitte des Inhalts auf `mitte` (Rahmen der Höhe 0 zentriert den Inhalt um seine Oberkante)
                .frame(height: 0)
                .offset(y: mitte)
            }
    }

    /// Weiche Trennstriche zwischen allen Buchstaben eines Worts: bricht ein zu langes Wort wie im Original mit
    /// Trennstrich um („Herbstfe-rien“); Leerzeichen bleiben die bevorzugten Umbruchstellen.
    static func silbentrennbar(_ text: String) -> String {
        var ergebnis = ""
        var vorher: Character? = nil
        for zeichen in text {
            if let v = vorher, v.isLetter, zeichen.isLetter { ergebnis.append("\u{00AD}") }
            ergebnis.append(zeichen)
            vorher = zeichen
        }
        return ergebnis
    }

    // MARK: Jetzt-Linie

    private func jetztLinie(tage: [Tageskopf], mass: Rastermass, spaltenBreite: CGFloat) -> some View {
        let ende = rahmen.ende
        return TimelineView(.periodic(from: .now, by: 60)) { kontext in
            let minute = Datumsformat.kalender.component(.hour, from: kontext.date) * 60
                + Datumsformat.kalender.component(.minute, from: kontext.date)
            let heuteIndex = tage.firstIndex(where: { $0.datum == Datumsformat.iso(kontext.date) })
            // Vorlage 2fae4494: Linie 1 pt (#fe5f32) über alle Tage, auf heute 3 pt über die ganze Tagesbreite (bis auf 1 px
            // Fuge); vor der 1. Stunde sichtbar, solange sie noch in den Streifen über der ersten Linie fällt
            let hoehe = mass.y(minute)
            if let heuteIndex, hoehe >= 1.5, minute <= ende {
                let fuge = 1 / max(skala, 1)
                ZStack(alignment: .topLeading) {
                    Rectangle()
                        .fill(Farben.jetztLinie)
                        .frame(width: breite, height: 1)
                        .offset(y: hoehe - 0.5)
                    Rectangle()
                        .fill(Farben.jetztLinie)
                        .frame(width: spaltenBreite - fuge, height: 3)
                        .offset(x: CGFloat(heuteIndex) * spaltenBreite, y: hoehe - 1.5)
                }
                .allowsHitTesting(false)
            }
        }
    }
}

/// Sperre für das Antippen von Stunden: während einer Wisch- bzw. Scrollbewegung und kurz danach (Nachlauf) öffnet ein
/// Antippen keine Details. Referenztyp ohne Beobachtung – Änderungen zeichnen nichts neu.
final class Tippsperre {
    /// Wisch- bzw. Scrollbewegung läuft (mit Zeitpunkt der letzten Meldung – eine abgebrochene Geste meldet kein Ende).
    var wischt = false { didSet { if wischt { zuletzt = Date() } } }
    var scrollt = false { didSet { if scrollt { zuletzt = Date() } } }
    private var zuletzt = Date.distantPast
    private var bis = Date.distantPast

    /// Gesperrt nur während einer gemeldeten Bewegung (höchstens 0,8 s nach der letzten Meldung) und im kurzen Nachlauf –
    /// Stunden bleiben so immer antippbar, auch wenn das System eine Geste ohne Ende-Meldung abbricht.
    var gesperrt: Bool {
        let jetzt = Date()
        if (wischt || scrollt) && jetzt.timeIntervalSince(zuletzt) > 0.8 { wischt = false; scrollt = false }
        return wischt || scrollt || jetzt < bis
    }

    /// Bewegung läuft weiter (jede Änderung der Geste).
    func bewegt() { zuletzt = Date() }

    /// Bewegung beendet: noch `nachlauf` Sekunden gesperrt.
    func bewegungEnde(nachlauf: TimeInterval) {
        wischt = false
        bis = max(bis, Date().addingTimeInterval(nachlauf))
    }

    /// Scrollen beendet (Scrollphase wieder ruhend).
    func scrollEnde() {
        scrollt = false
        bis = max(bis, Date().addingTimeInterval(0.15))
    }
}

/// Meldet ab iOS 18 die Scrollphase des Rasters an die Tippsperre (auch der Schwung nach dem Loslassen zählt).
struct Scrollsperre: ViewModifier {
    let sperre: Tippsperre

    #if compiler(>=6.0)
    func body(content: Content) -> some View {
        if #available(iOS 18.0, *) {
            content.onScrollPhaseChange { _, neu in
                if neu == .idle {
                    sperre.scrollEnde()
                } else {
                    sperre.scrollt = true
                }
            }
        } else {
            content
        }
    }
    #else
    func body(content: Content) -> some View {
        content
    }
    #endif
}

/// Zwischenspeicher der gebauten Kacheln je Tag (Schlüssel: Plan, Stand, angezeigte Tage, Minute). Das Bauen der Kacheln
/// ist teuer und erzeugt neue Kennungen; beim Blättern und erneuten Zeichnen werden die vorhandenen wiederverwendet.
enum Kachelspeicher {
    private static var speicher: [String: [Kachel]] = [:]

    static func kacheln(_ schluessel: String, bauen: () -> [Kachel]) -> [Kachel] {
        if let fertig = speicher[schluessel] { return fertig }
        let neu = bauen()
        if speicher.count > 160 { speicher.removeAll(keepingCapacity: true) }
        speicher[schluessel] = neu
        return neu
    }

    /// Alles verwerfen (z. B. beim Wechsel in ein anderes Konto).
    static func leeren() {
        speicher.removeAll()
        Anordnungsspeicher.leeren()
    }
}

/// Anordnung paralleler Stunden je Tag zwischenspeichern: dieselben Kacheln (Kennungen aus dem Kachelspeicher) bei gleicher
/// Spaltenbreite ergeben dieselbe Belegung – beim Wischen und bei jedem Neuzeichnen nicht jedes Mal neu berechnen.
enum Anordnungsspeicher {
    private static var speicher: [String: Tagesbelegung] = [:]

    static func belegung(_ kacheln: [Kachel], spaltenBreite: CGFloat, tagesansicht: Bool) -> Tagesbelegung {
        var schluessel = "\(Int((spaltenBreite * 4).rounded()))|\(tagesansicht)"
        for k in kacheln { schluessel += "|\(k.id.uuidString)\(k.vergangen ? "v" : "")" }
        if let fertig = speicher[schluessel] { return fertig }
        let neu = Kachelbau.anordnen(kacheln, spaltenBreite: spaltenBreite, tagesansicht: tagesansicht)
        if speicher.count > 200 { speicher.removeAll(keepingCapacity: true) }
        speicher[schluessel] = neu
        return neu
    }

    static func leeren() { speicher.removeAll() }
}

/// Karten reagieren beim Antippen ohne Animation und ohne Hervorhebung.
struct KartenKnopfStil: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
    }
}

/// Details einer Pausenaufsicht im gleichen Aufbau wie alle Stundendetails: Blattkopf mit X, Datum | Zeit und ⋮;
/// Kopfblock mit Ort, „Pausenaufsicht“, Zeitraum und Lehrkraft (nur Text; Vertretung: alt durchgestrichen → neu);
/// darunter nur „Im Stundenplan anzeigen“ für die beteiligten Lehrkräfte.
struct AufsichtDetailView: View {
    let aufsicht: Aufsicht
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.dismiss) private var systemSchliessen
    @Environment(\.blattSchliessen) private var blattSchliessen

    /// Randloses iPhone-Blatt mit eigener Animation schließen, sonst das Systemblatt.
    private func schliessen() {
        if let blattSchliessen { blattSchliessen() } else { systemSchliessen() }
    }

    private var ort: String {
        !aufsicht.gangName.isEmpty ? aufsicht.gangName : (!aufsicht.gang.isEmpty ? aufsicht.gang : "Aufsicht")
    }

    private var zeit: String {
        if aufsicht.beginn.isEmpty { return aufsicht.nachStunde <= 0 ? "vor der 1. Stunde" : "nach der \(aufsicht.nachStunde). Stunde" }
        return aufsicht.ende.isEmpty ? aufsicht.beginn : "\(aufsicht.beginn) - \(aufsicht.ende)"
    }

    private var neueLehrkraft: String {
        aufsicht.lehrer == "???" ? "" : aufsicht.lehrer
    }

    /// Lehrkraft-Zeile (nur Text): regulär das Kürzel; Vertretung „alt | neu“ (alt durchgestrichen); offen alt durchgestrichen.
    private var lehrkraft: [Wertbaustein] {
        let alt = aufsicht.alt ?? ""
        switch aufsicht.status {
        case "vertreten", "vertretung", "offen":
            // Wie bei Stundenkarten: abwesende Lehrkraft durchgestrichen, daneben die Vertretung (offen: nur durchgestrichen)
            var teile: [Wertbaustein] = []
            if neueLehrkraft.isEmpty {
                if !alt.isEmpty { teile.append(.offen(alt)) }
            } else {
                if !alt.isEmpty && alt != neueLehrkraft {
                    teile.append(.weg(alt))
                    teile.append(.trenner)
                }
                teile.append(.neu(neueLehrkraft))
            }
            return teile
        case "entfall":
            // Entfallene Aufsicht: die eingeteilte Lehrkraft durchgestrichen (wie bei einer entfallenen Stunde)
            return neueLehrkraft.isEmpty || neueLehrkraft == "---" ? [] : [.weg(neueLehrkraft)]
        default:
            return neueLehrkraft.isEmpty ? [] : [.text(neueLehrkraft)]
        }
    }

    /// Entfallene Aufsicht (Statuspille „ENTFÄLLT“ neben „Pausenaufsicht“).
    private var entfaellt: Bool { Kachelbau.aufsichtsstand(aufsicht.status) == .entfall }

    private var planziele: [PlanAuswahl] {
        guard zustand.istKollegium && zustand.darfLehrerplaene else { return [] }
        var liste: [PlanAuswahl] = []
        for k in [aufsicht.alt ?? "", neueLehrkraft] where !k.isEmpty {
            let plan = PlanAuswahl(typ: "lehrer", element: k, name: k)
            if !liste.contains(where: { $0.id == plan.id }) { liste.append(plan) }
        }
        return liste
    }

    var body: some View {
        VStack(spacing: 0) {
            Blattkopf(symbol: "xmark", symbolText: "Schließen", aktion: { schliessen() }, mitte: {
                Blatttitel(titel: "\(Datumsformat.anzeige(aufsicht.datum, "EE")) | \(Datumsformat.anzeige(aufsicht.datum, "dd.MM.yy"))",
                           untertitel: zeit)
            }, rechts: {
                if !planziele.isEmpty {
                    Menu {
                        Section("Im Stundenplan anzeigen") {
                            ForEach(planziele) { plan in
                                Button {
                                    zustand.planZeigen(plan)
                                    schliessen()
                                } label: {
                                    Label(plan.anzeige, image: "SymbolLehrer")
                                }
                            }
                        }
                    } label: {
                        Rundknopf(symbol: "ellipsis", gewicht: .medium, groesse: 18, drehung: 90)
                    }
                    .tint(Color.primary)
                    .accessibilityLabel("Weitere Aktionen")
                }
            })
            // Vorlage 7420b3f4 (dunkel, 3 px/pt): „Pausenaufsicht“ 20,3 pt (#f3f5f7, Grundlinie 40 pt unter dem Kopf), darunter
            // Ort und Lehrkraft wie Raum/Lehrkraft der Stundendetails (Zeilen 32 pt), 12 pt darunter die Linie über die
            // volle Breite (#323d45) – sonst nichts
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    VStack(alignment: .leading, spacing: 0) {
                        Wertzeile(bausteine: entfaellt ? [.text("Pausenaufsicht"), .pille("ENTFÄLLT")] : [.text("Pausenaufsicht")],
                                  schrift: Detailmass.gross, farbe: Farben.detailText)
                            .frame(height: Detailmass.zeile)
                        Wertzeile(bausteine: [.text(ort)], schrift: Detailmass.klein)
                            .frame(height: Detailmass.zeile)
                        if !lehrkraft.isEmpty {
                            // Vertretung: abwesende Lehrkraft durchgestrichen | Vertretung; offen: nur durchgestrichen
                            Wertzeile(bausteine: lehrkraft, schrift: Detailmass.klein)
                                .frame(height: Detailmass.zeile)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, Detailmass.rand)
                    .padding(.top, 16.8)
                    .padding(.bottom, 12)
                    .accessibilityElement(children: .combine)
                    Rectangle()
                        .fill(Farben.detailLinie)
                        .frame(height: 1)
                }
            }
            .scrollIndicators(.hidden)
        }
        .background(Farben.blatt.ignoresSafeArea())
    }
}

extension View {
    /// Blatt mit fester Größe: auf dem iPad als Formblatt (feste Größe, ändert sich weder beim Inhalt noch beim Wechsel
    /// in Unterseiten), auf dem iPhone als großes Blatt.
    @ViewBuilder
    func festesBlatt(breit: Bool) -> some View {
        if breit {
            if #available(iOS 18.0, *) {
                self.presentationSizing(.form)
            } else {
                // iOS 17: Blätter erscheinen auf dem iPad als Formblatt mit fester Größe
                self
            }
        } else {
            self.iPhoneBlatt()
        }
    }
}

/// Begrenzt die angebotene Breite, ohne das Kind zu dehnen: es bleibt so schmal wie sein Inhalt (anders als
/// `.frame(maxWidth:)`, das sich bei viel Platz auf die volle Höchstbreite ausdehnt).
struct Hoechstbreite: Layout {
    var breite: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        guard let kind = subviews.first else { return .zero }
        let w = min(proposal.width ?? breite, breite)
        return kind.sizeThatFits(ProposedViewSize(width: w, height: proposal.height))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard let kind = subviews.first else { return }
        kind.place(at: CGPoint(x: bounds.midX, y: bounds.midY), anchor: .center,
                   proposal: ProposedViewSize(width: bounds.width, height: bounds.height))
    }
}
