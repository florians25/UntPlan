import SwiftUI
import UIKit

// MARK: - Kontaktdaten

/// Kontaktdaten und Konto (Benutzer, E-Mail, Plan, Anmeldungen) sowie das Kalender-Abo.
struct KontaktdatenView: View {
    let profil: Profil?
    let name: String
    @EnvironmentObject var zustand: AppZustand

    var body: some View {
        List {
            Section("Konto") {
                if !name.isEmpty {
                    LabeledContent("Name", value: name)
                }
                LabeledContent("Benutzer", value: profil?.login ?? zustand.benutzer?.login ?? "")
                let rolle = zustand.benutzer?.rollenname ?? profil?.rolle ?? ""
                if !rolle.isEmpty {
                    LabeledContent("Rolle", value: rolle)
                }
                let element = profil?.element ?? zustand.benutzer?.element ?? ""
                if !element.isEmpty {
                    LabeledContent("Plan", value: element)
                }
                if let email = profil?.email, !email.isEmpty {
                    LabeledContent("E-Mail", value: email)
                }
            }

            if profil?.letzteAnmeldung != nil || profil?.vorherigeAnmeldung != nil {
                Section("Anmeldungen") {
                    if let letzte = profil?.letzteAnmeldung, !letzte.isEmpty {
                        LabeledContent("Letzte Anmeldung", value: Datumsformat.anzeige(letzte, "d.M.yyyy, HH:mm"))
                    }
                    if let vorherige = profil?.vorherigeAnmeldung, !vorherige.isEmpty {
                        LabeledContent("Davor", value: Datumsformat.anzeige(vorherige, "d.M.yyyy, HH:mm"))
                    }
                }
            }

            if let ical = profil?.ical, let url = URL(string: ical) {
                Section {
                    if let abo = URL(string: ical.replacingOccurrences(of: "https://", with: "webcal://").replacingOccurrences(of: "http://", with: "webcal://")) {
                        Link(destination: abo) {
                            Label("Kalender abonnieren", systemImage: "calendar.badge.plus")
                        }
                    }
                    ShareLink(item: url) {
                        Label("Kalenderadresse teilen", systemImage: "square.and.arrow.up")
                    }
                } header: {
                    Text("Kalender")
                } footer: {
                    Text("Die Stunden der nächsten vier Wochen als Kalender-Abo (iCal).")
                }
            }
        }
        .navigationTitle("Kontaktdaten")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar(.visible, for: .navigationBar)
    }
}

// MARK: - Passwort ändern

/// „Passwort ändern“ nach Vorlage (Dunkelmodus, 3 px/pt): Beschriftungen in Großbuchstaben (13 pt, #DCDFE5) über den
/// Feldern; Felder 44 pt hoch, #323D45 gefüllt mit 10 pt Ecken, das aktive mit heller Haarlinie; rechts das Auge zum Anzeigen
/// und bei Inhalt im aktiven Feld ein grauer runder Löschen-Knopf. Darunter die orange Kapsel „Aktualisieren“ (164 pt breit)
/// und „Passwort vergessen?“. Speichert über POST /api/app/passwort.
struct PasswortView: View {
    @EnvironmentObject var zustand: AppZustand
    @Environment(\.dismiss) private var zurueck
    @Environment(\.openURL) private var oeffnen
    @State private var alt = ""
    @State private var neu = ""
    @State private var wiederholung = ""
    @State private var speichert = false
    @State private var fehler: String? = nil
    @State private var erfolg = false
    @FocusState private var fokus: Passwortfeld.Art?

    private var bereit: Bool {
        !alt.isEmpty && !neu.isEmpty && neu == wiederholung && !speichert
    }

    static let orange = Color(hell: 0xF56B2A, dunkel: 0xFF6033)

    var body: some View {
        ScrollView {
            VStack(spacing: 16) {
                Passwortfeld(titel: "Aktuelles Passwort", text: $alt, art: .alt, fokus: $fokus, inhaltsart: .password)
                Passwortfeld(titel: "Neues Passwort", text: $neu, art: .neu, fokus: $fokus, inhaltsart: .newPassword)
                Passwortfeld(titel: "Passwort bestätigen", text: $wiederholung, art: .wiederholung, fokus: $fokus, inhaltsart: .newPassword)
                if !wiederholung.isEmpty && neu != wiederholung {
                    Text("Die neuen Passwörter stimmen nicht überein.")
                        .font(.system(size: 13))
                        .foregroundStyle(Farben.entfallRand)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 8.5)
                }
                if let fehler {
                    Text(fehler)
                        .font(.system(size: 13))
                        .foregroundStyle(Farben.entfallRand)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 8.5)
                }
                Button {
                    fokus = nil
                    guard bereit, !speichert else { return }
                    Task { await aendern() }
                } label: {
                    ZStack {
                        Text("Aktualisieren")
                            .font(.system(size: 17, weight: .semibold))
                            .foregroundStyle(.white)
                            .opacity(speichert ? 0 : 1)
                        if speichert {
                            ProgressView().tint(.white)
                        }
                    }
                    // Vorlage: 168 × 44 pt, auch ohne Eingaben voll deckend
                    .frame(width: 168, height: 44)
                    .background(Self.orange, in: Capsule())
                    .contentShape(Capsule())
                }
                .buttonStyle(.plain)
                // nicht .disabled: der schlichte Knopfstil würde ihn abblenden (Vorlage: immer voll orange)
                .accessibilityHint(bereit ? "" : "Bitte alle drei Felder ausfüllen")
                .padding(.top, 14)
                Button {
                    if let url = URL(string: zustand.api.serverAdresse) { oeffnen(url) }
                } label: {
                    Text("Passwort vergessen?")
                        .font(.system(size: 15))
                        .foregroundStyle(Farben.abwText)
                }
                .buttonStyle(.plain)
                .padding(.top, 17)
            }
            .padding(.horizontal, 16)
            .padding(.top, 16)
            .padding(.bottom, 28)
            .zentriert(maxBreite: 736)
        }
        .scrollIndicators(.hidden)
        .scrollDismissesKeyboard(.interactively)
        .background(Farben.grund.ignoresSafeArea())
        .navigationTitle("Passwort ändern")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar(.visible, for: .navigationBar)
        .toolbar {
            ToolbarItem(placement: .principal) {
                Text("Passwort ändern")
                    .font(.system(size: 17, weight: .semibold))
                    .foregroundStyle(Farben.titelGrau)
            }
        }
        .alert("Passwort geändert", isPresented: $erfolg) {
            Button("OK") { zurueck() }
        } message: {
            Text("Ihr neues Passwort gilt ab sofort.")
        }
    }

    private func aendern() async {
        speichert = true
        defer { speichert = false }
        do {
            try await zustand.api.passwortAendern(alt: alt, neu: neu)
            // Gemerktes Passwort im Schlüsselbund nachziehen
            let login = UserDefaults.standard.string(forKey: ApiClient.loginSchluessel) ?? ""
            let konto = Schluesselbund.konto(login: login, server: zustand.api.serverAdresse)
            if !login.isEmpty, Schluesselbund.lesen(konto: konto) != nil {
                Schluesselbund.speichern(neu, konto: konto)
            }
            fehler = nil
            alt = ""
            neu = ""
            wiederholung = ""
            erfolg = true
        } catch {
            fehler = zustand.fehlertext(error)
        }
    }
}

/// Eingabefeld im Stil der Vorlage „Passwort ändern“: Beschriftung in Großbuchstaben darüber, dunkel gefülltes Feld.
struct Vorlagenfeldrahmen<Inhalt: View>: View {
    let titel: String
    var aktiv: Bool = false
    @ViewBuilder let inhalt: () -> Inhalt

    static var flaeche: Color { Color(hell: 0xE9EDF0, dunkel: 0x323D45) }
    static var rand: Color { Color(hell: 0x6B7A85, dunkel: 0x818F9C) }
    static var beschriftung: Color { Color(hell: 0x48606F, dunkel: 0xDCDFE5) }

    var body: some View {
        VStack(alignment: .leading, spacing: 4.6) {
            Text(titel.uppercased())
                .font(.system(size: 13))
                .foregroundStyle(Self.beschriftung)
                .lineLimit(1)
                .padding(.leading, 8.5)
                .accessibilityHidden(true)
            inhalt()
                .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                .background(Self.flaeche, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                .overlay {
                    if aktiv {
                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                            .strokeBorder(Self.rand, lineWidth: 1)
                    }
                }
        }
    }
}

/// Passwortfeld der Vorlage: Auge (durchgestrichen = verborgen) zum Anzeigen, im aktiven Feld mit Inhalt ein Löschen-Knopf.
struct Passwortfeld: View {
    enum Art: Hashable { case alt, neu, wiederholung }

    let titel: String
    @Binding var text: String
    let art: Art
    var fokus: FocusState<Art?>.Binding
    var inhaltsart: UITextContentType = .password
    @State private var sichtbar = false

    private var aktiv: Bool { fokus.wrappedValue == art }

    var body: some View {
        Vorlagenfeldrahmen(titel: titel, aktiv: aktiv) {
            HStack(spacing: 0) {
                Group {
                    if sichtbar {
                        TextField("", text: $text)
                    } else {
                        SecureField("", text: $text)
                    }
                }
                .font(.system(size: 17))
                .foregroundStyle(Farben.tinte)
                .tint(PasswortView.orange)
                .textContentType(inhaltsart)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
                .focused(fokus, equals: art)
                .accessibilityLabel(titel)
                Button {
                    sichtbar.toggle()
                } label: {
                    Image(systemName: sichtbar ? "eye" : "eye.slash")
                        .font(.system(size: 18, weight: .light))
                        .foregroundStyle(Color(hell: 0x48606F, dunkel: 0xBFC8CF))
                        .frame(width: 30, height: 44)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(sichtbar ? "Passwort verbergen" : "Passwort anzeigen")
                .padding(.leading, 8)
                if aktiv && !text.isEmpty {
                    Button {
                        text = ""
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundStyle(Color(hexWert: 0x10171D))
                            .frame(width: 17, height: 17)
                            .background(Vorlagenfeldrahmen<EmptyView>.rand, in: Circle())
                            .frame(width: 30, height: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("Eingabe löschen")
                    .padding(.leading, 6)
                }
            }
            .padding(.leading, 12)
            .padding(.trailing, 3)
        }
    }
}

// MARK: - Was gibt es Neues

struct NeuigkeitenView: View {
    private struct Punkt: Identifiable {
        let symbol: String
        let titel: String
        let text: String
        var id: String { titel }
    }

    private let punkte: [Punkt] = [
        Punkt(symbol: "rectangle.split.3x1", titel: "Wochen blättern", text: "Im Stundenplan folgt die Woche dem Finger und gleitet beim Loslassen zur nächsten bzw. vorherigen Woche."),
        Punkt(symbol: "rectangle.portrait", titel: "Tagesansicht", text: "Tippen auf den Tageskopf zeigt den Tag über die volle Breite. Wischen wechselt zum Vor- bzw. Folgetag."),
        Punkt(symbol: "list.bullet.rectangle", titel: "Neue Stundendetails", text: "Lehrstoff, Hausaufgaben, Schüler*innen, Klassenbucheinträge und Notizen direkt aus der Stunde."),
        Punkt(symbol: "door.left.hand.open", titel: "Im Stundenplan anzeigen", text: "Aus den Stundendetails den Plan eines Raums, einer Klasse oder Lehrkraft öffnen."),
        Punkt(symbol: "ipad", titel: "Für das iPad", text: "Leiste oben in der Mitte, Inhalte mittig statt über die ganze Breite."),
    ]

    var body: some View {
        List {
            ForEach(punkte) { punkt in
                HStack(alignment: .top, spacing: 14) {
                    Image(systemName: punkt.symbol)
                        .font(.system(size: 20, weight: .light))
                        .foregroundStyle(Farben.akzent)
                        .frame(width: 30)
                    VStack(alignment: .leading, spacing: 3) {
                        Text(punkt.titel)
                            .font(.system(size: 16, weight: .medium))
                            .foregroundStyle(Farben.tinte)
                        Text(punkt.text)
                            .font(.system(size: 14))
                            .foregroundStyle(Farben.tinte2)
                    }
                }
                .padding(.vertical, 4)
            }
        }
        .navigationTitle("Was gibt es Neues")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar(.visible, for: .navigationBar)
    }
}

// MARK: - Über

/// Schule, Server, Schuljahr, Datenstand und App-Version.
struct UeberView: View {
    @EnvironmentObject var zustand: AppZustand

    var body: some View {
        List {
            Section("Schule") {
                LabeledContent("Name", value: zustand.schulname)
                LabeledContent("Server", value: zustand.api.serverAdresse)
                if let sj = zustand.sitzung?.schuljahr {
                    LabeledContent("Schuljahr", value: "\(Datumsformat.anzeige(sj.von, "d.M.yyyy")) – \(Datumsformat.anzeige(sj.bis, "d.M.yyyy"))")
                }
                if let empfangen = zustand.sitzung?.paket?.empfangen, !empfangen.isEmpty {
                    LabeledContent("Datenstand", value: Datumsformat.anzeige(empfangen, "d.M.yyyy, HH:mm"))
                }
            }
            Section("App") {
                LabeledContent("Version", value: ProfilView.version)
            }
        }
        .navigationTitle("Über")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar(.visible, for: .navigationBar)
    }
}
