import SwiftUI

extension Color {
    /// Farbe aus "#RRGGBB" (leer oder ungültig = nil).
    init?(hex: String) {
        var s = hex.trimmingCharacters(in: .whitespacesAndNewlines)
        if s.hasPrefix("#") { s.removeFirst() }
        guard s.count == 6, let wert = UInt32(s, radix: 16) else { return nil }
        self.init(hexWert: wert)
    }

    init(hexWert: UInt32, deckkraft: Double = 1) {
        self.init(.sRGB,
                  red: Double((hexWert >> 16) & 0xFF) / 255,
                  green: Double((hexWert >> 8) & 0xFF) / 255,
                  blue: Double(hexWert & 0xFF) / 255,
                  opacity: deckkraft)
    }

    /// Farbe, die sich nach hellem oder dunklem Erscheinungsbild richtet.
    init(hell: UInt32, dunkel: UInt32, deckkraftHell: Double = 1, deckkraftDunkel: Double = 1) {
        self.init(uiColor: UIColor { merkmale in
            let dunkelModus = merkmale.userInterfaceStyle == .dark
            let wert = dunkelModus ? dunkel : hell
            return UIColor(red: CGFloat((wert >> 16) & 0xFF) / 255,
                           green: CGFloat((wert >> 8) & 0xFF) / 255,
                           blue: CGFloat(wert & 0xFF) / 255,
                           alpha: CGFloat(dunkelModus ? deckkraftDunkel : deckkraftHell))
        })
    }
}

/// Farben wie in UntPlanWeb und UntPlanMobile (PWA, app.css), jeweils hell und dunkel.
enum Farben {
    // Akzente
    static let akzent = Color(hexWert: 0xF56B2A)
    /// Ladebalken: kräftiges Orange
    static let ladebalken = Color(hexWert: 0xFF6A13)
    static let akzentSanft = Color(hell: 0xFFF1E2, dunkel: 0x3A2414)
    static let orange = Color(hexWert: 0xF07C00)
    static let heute = Color(hexWert: 0xFE5F32)
    static let jetztLinie = Color(hexWert: 0xFE5F32)
    static let rot = Color(hexWert: 0xF40041)

    // Text
    static let tinte = Color(hell: 0x253746, dunkel: 0xF2F4F6)
    static let tinte2 = Color(hell: 0x48606F, dunkel: 0xC9D1D8)
    static let gedaempft = Color(hell: 0x6B7A85, dunkel: 0x8D949C)
    /// Uhrzeiten der Zeitleiste (Vorlage hell, nach sRGB umgerechnet: #5e7382 wie der Wochenkopf)
    static let rinne = Color(hell: 0x5E7382, dunkel: 0xBEC8CF)
    static let titelGrau = Color(hell: 0x5E7382, dunkel: 0xBFC8CF)
    /// Großer Text im Kopfblock der Stundendetails (Original: fast schwarz)
    static let detailText = Color(hell: 0x10161D, dunkel: 0xF3F5F7)
    /// Grauer Text in den Stundendetails (Raum, Lehrkraft, Untertitel) – eine Stufe dunkler als `gedaempft`
    static let detailGrau = Color(hell: 0x3F525E, dunkel: 0xDCDFE5)
    /// Trennstrich „|“ im Kopfblock (Original: hellgrau)
    static let detailTrenner = Color(hell: 0x808E9B, dunkel: 0x818F9C)
    /// Symbole, Pfeile und runde Zahlen der Detailliste (Vorlagen aeaa377f/06697de1)
    static let detailSymbol = Color(hell: 0x808E9B, dunkel: 0x818F9C)
    /// Trennlinie unter dem Kopfblock der Details (1 pt)
    static let detailLinie = Color(hell: 0xDBDFE5, dunkel: 0x323D45)
    /// Zeichen in den runden Glasknöpfen (X, ⋮, Haken)
    static let knopfSymbol = Color(hell: 0x7F8D9A, dunkel: 0x8E9CAA)
    /// (i) und ⋮ oben im Stundenplan (hell wie die Vorlage #7f8d9a)
    static let leistenSymbol = Color(hell: 0x7F8D9A, dunkel: 0xC9D1D8)
    /// Haken im Glasknopf „Sichern“, solange nichts zu sichern ist
    static let knopfSymbolAus = Color(hell: 0xB0B0B1, dunkel: 0x5C5C60)
    /// Oranger Haken im Glasknopf „Sichern“, sobald gesichert werden kann (Vorlagen fbcdb9e9 hell #fe6033, f32d5ffe dunkel #ff6d41)
    static let hakenAktiv = Color(hell: 0xFE6033, dunkel: 0xFF6D41)
    /// Eingeschaltete Schalter (z. B. „Findet online statt“): Orange wie der aktive Haken
    static let schalter = Color(hell: 0xFE6033, dunkel: 0xFF6D41)
    /// Filter-Pills der Hausaufgaben (Vorlagen 4dd89173 hell, ffb86f46 dunkel)
    static let filterFlaeche = Color(hell: 0x323C45, dunkel: 0xDBDEE4)
    static let filterRand = Color(hell: 0x5E7382, dunkel: 0x818F9C)
    static let filterText = Color(hell: 0xFFFFFF, dunkel: 0x10171D)
    /// Trennlinien der Formulare (Hausaufgabe; Vorlagen fbcdb9e9 hell, f32d5ffe dunkel)
    static let formLinie = Color(hell: 0xE7E7E8, dunkel: 0x38383A)
    /// Runder Grund des Symbols im leeren Zustand („Keine Hausaufgaben“, Vorlage ffb86f46: #2c2c2e)
    static let leerKreis = Color(hell: 0xF3F5F7, dunkel: 0x2C2C2E)
    /// Zahl der Abwesenden in der Detailliste: hell blassrot mit roter Ziffer, dunkel dunkelrot mit hellrosa Ziffer
    static let abwesendPlaketteFlaeche = Color(hell: 0xFFF3F3, dunkel: 0x81002E)
    static let abwesendZiffer = Color(hell: 0xDF0046, dunkel: 0xFFE3E3)
    /// Ziffer in den grauen runden Zahlen (hell weiß, dunkel fast schwarz wie in der Vorlage)
    static let plakettenZiffer = Color(hell: 0xFFFFFF, dunkel: 0x10171D)
    /// Nicht gewählter Reiter
    static let reiterText = Color(hell: 0x3F525E, dunkel: 0xDCDFE5)
    static let abschnitt = Color(hexWert: 0x8B9AA5)
    static let pfeil = Color(hell: 0x9AA7B1, dunkel: 0x6E7881)

    // Flächen
    static let leiste = Color(hell: 0xFFFFFF, dunkel: 0x000000)
    static let grund = Color(hell: 0xEEF0F3, dunkel: 0x000000)
    static let flaeche = Color(hell: 0xFFFFFF, dunkel: 0x1C1C1E)
    static let blatt = Color(hell: 0xFFFFFF, dunkel: 0x1C1C1E)
    /// „Meine Abwesenheiten“ (Vorlage 82e54208): Zeilentext #DCDEE4, Symbole #838E9A, Haken grün #5BBDA1, Trennlinien #2A2A2C
    static let abwText = Color(hell: 0x253746, dunkel: 0xDCDEE4)
    static let abwSymbol = Color(hell: 0x6B7A85, dunkel: 0x838E9A)
    static let abwGruen = Color(hell: 0x007D64, dunkel: 0x5BBDA1)
    static let abwLinie = Color(hell: 0xE4E7EA, dunkel: 0x2A2A2C)
    static let knopf = Color(hell: 0xF1F3F5, dunkel: 0x2A2A2E)
    static let suchfeld = Color(hell: 0xF1F3F5, dunkel: 0x1C1C1E)
    static let avatar = Color(hexWert: 0x8B9AA5)
    static let zahlPlakette = Color(hell: 0x7B8A96, dunkel: 0x636B73)

    // Linien
    static let linie = Color(hell: 0xCCD3D9, dunkel: 0x34343A)
    static let trennlinie = Color(hell: 0xE4E7EA, dunkel: 0x38383A)
    /// Linien der Stunden im Wochenraster (Vorlage hell nachgemessen: #bec8cf, wie der graue Balken)
    static let rasterLinie = Color(hell: 0xBEC8CF, dunkel: 0x323C45)
    /// Wochenkopf: „KW“, Monat, Wochentag und Tageszahl – hell alle im selben Grau (Vorlage #5e7382), dunkel wie bisher
    static let kopfText = Color(hell: 0x5E7382, dunkel: 0xBEC8CF)
    static let kopfText2 = Color(hell: 0x5E7382, dunkel: 0xBEC8CF)
    static let rasterOben = Color(hell: 0xF3F5F7, dunkel: 0x1C1C1E)
    static let rasterUnten = Color(hell: 0xE1E4E8, dunkel: 0x1C1C1E)

    // Karten im Wochenraster (dunkel nachgemessen an 567a139b/6d696e75, Display P3 → sRGB: Fläche #5e7382, Balken
    // #bec8cf, Schrift #f3f5f7; Änderung #005641/Rand #1fc0a0, Entfall #81002e/Rand #f03064 – je 2 pt)
    static let karte = Color(hell: 0xFFFFFF, dunkel: 0x5E7382)
    static let karteVergangen = Color(hell: 0xF3F5F7, dunkel: 0x323C45)
    static let karteBalken = Color(hell: 0xBEC8CF, dunkel: 0xBEC8CF)
    static let karteText = Color(hell: 0x10161D, dunkel: 0xF3F5F7)
    static let kartenSchatten = Color(hell: 0x1F2F3D, dunkel: 0x000000, deckkraftHell: 0.30, deckkraftDunkel: 0)
    static let kartenSchattenWeich = Color(hell: 0x1F2F3D, dunkel: 0x000000, deckkraftHell: 0.22, deckkraftDunkel: 0)
    /// Kante und Schatten der Karten im hellen Modus (Vorlage nachgemessen, siehe `Kartenschatten`)
    static let kartenKante = Color(hexWert: 0x1E2B33)

    // Änderung grün
    static let aenderungHintergrund = Color(hell: 0xE4FFF3, dunkel: 0x005641)
    static let aenderungVergangen = Color(hell: 0xE4FFF3, dunkel: 0x323C45)
    static let aenderungRand = Color(hell: 0x00916D, dunkel: 0x1FC0A0)
    /// Rahmen vergangener grüner Karten (nur dunkel sichtbar; Vorlage 4cc11c37)
    static let aenderungRandVergangen = Color(hell: 0x00916D, dunkel: 0x007D64)
    static let gruen = Color(hell: 0x007D64, dunkel: 0x1FC0A0)
    static let gruenSchrift = Color(hell: 0xFFFFFF, dunkel: 0x10161D)

    // Entfall rot
    static let entfallHintergrund = Color(hell: 0xFFF3F3, dunkel: 0x81002E)
    static let entfallVergangen = Color(hell: 0xFFF4F3, dunkel: 0x323C45)
    static let entfallRand = Color(hell: 0xDF0046, dunkel: 0xF03064)
    /// Rahmen vergangener Entfall-Karten (dunkel #df0046, Vorlage 4cc11c37)
    static let entfallRandVergangen = Color(hell: 0xDF0046, dunkel: 0xDF0046)

    // Prüfung
    static let pruefungHintergrund = Color(hell: 0xFFF7D9, dunkel: 0x6C2B0A)
    static let pruefungVergangen = Color(hell: 0xFFF7D9, dunkel: 0x323C45)
    static let pruefungRand = Color(hell: 0x9F532C, dunkel: 0xFFB728)
    /// Rahmen vergangener Prüfungen (dunkel #c57d00, Vorlage 4cc11c37)
    static let pruefungRandVergangen = Color(hell: 0x9F532C, dunkel: 0xC57D00)

    // Veranstaltung, Ferien
    static let veranstaltungHintergrund = Color(hell: 0xDFFEF5, dunkel: 0x054035)
    static let veranstaltungBand = Color(hell: 0xD5EBFE, dunkel: 0x8A9BAF)
    static let ferienHintergrund = Color(hell: 0xD6EBFF, dunkel: 0x6982C0)
    /// Rand der Ferienspalten: nur dunkel sichtbar (#323c45, 0,5 pt), hell gleich der Fläche
    static let ferienRand = Color(hell: 0xD6EBFF, dunkel: 0x323C45)
    static let ferienLinie = Color(hell: 0xB3D6F6, dunkel: 0x6A82BF)
    static let ferienTinte = Color(hexWert: 0x10161D)

    /// Runde Pill „Entschuldigen“ beim Wischen (Schüler- und Abwesenheitslisten)
    static let entschuldigen = Color(hell: 0x2E7BCF, dunkel: 0x3A86D6)
    /// Graue Scheibe hinter dem Raumsymbol in der Raumliste (Vorlage)
    static let raumScheibe = Color(hell: 0xC3CBD2, dunkel: 0x5E6A74)

    // Marker oben rechts auf den Karten (wie im Web: Prüfung gelber Kreis, Entfall rotes Dreieck, Änderung/Zusatz grün)
    static let markerGelb = Color(hell: 0xF7C600, dunkel: 0xF2C200)
    static let markerRot = Color(hell: 0xF03E3E, dunkel: 0xE5484D)
    static let markerGruen = Color(hell: 0x1F9D55, dunkel: 0x22A866)

    // Info-Zeichen auf den Karten (Feld und Scheibe dunkel nachgemessen am Info-Zeichen der Vorlage 6d696e75: #323c45 und
    // #808e9b; gilt auch für das Kürzungszeichen)
    static let infoFeld = Color(hell: 0xF3F5F7, dunkel: 0x323C45)
    static let infoScheibe = Color(hell: 0x808E9B, dunkel: 0x808E9B)
    static let infoZeichen = Color(hell: 0xFFFFFF, dunkel: 0x2B3138)

    // Köpfe der Infokarten
    static let nachrichtKopf = Color(hexWert: 0x4C9BD8)
    static let veranstaltungKopf = Color(hexWert: 0x3FAE6A)
    static let hinweisKopf = Color(hexWert: 0xF07C00)

    // Untere Leiste (Glas)
    static let leisteText = Color(hell: 0x2B333A, dunkel: 0xC9CED3)
    static let leisteAktiv = Color(hell: 0x10161D, dunkel: 0xFFFFFF)
    /// Helles Feld hinter dem aktiven Reiter der oberen Kapsel (iPad)
    static let reiterAktiv = Color(hell: 0xF4ECE7, dunkel: 0xFFFFFF, deckkraftHell: 0.95, deckkraftDunkel: 0.13)

    // Segment-Schalter und Reiter (Vorlage seite-8, 133)
    static let segmentGrund = Color(hell: 0xEDEFF2, dunkel: 0x313136)
    static let segmentAktiv = Color(hell: 0xFFFFFF, dunkel: 0x69696E)
    static let segmentSchatten = Color(hell: 0x1F2F3D, dunkel: 0x000000, deckkraftHell: 0.16, deckkraftDunkel: 0.35)
    /// Statuspille „Prüfung“/„Veranstaltung“ im Kopf der Stundendetails (Web: #e6e9ed / #4a5662)
    static let pilleFlaeche = Color(hell: 0xE6E9ED, dunkel: 0x3A3F45)
    static let pilleText = Color(hell: 0x4A5662, dunkel: 0xD3D9DF)
    /// Statuspille „PRÜFUNG“/„VERANSTALTUNG“ rechts neben dem Fach (Vorlage 140: graue Kapsel, weiße Großbuchstaben)
    static let statusPilleFlaeche = Color(hell: 0x808E9B, dunkel: 0x818F9C)
    static let statusPilleText = Color(hell: 0xFFFFFF, dunkel: 0x10171D)
    /// Zeile der Reiter (mehrere Stunden zur selben Zeit) in den Stundendetails
    static let reiterGrund = Color(hell: 0xF3F4F6, dunkel: 0x323D45)
    /// Unterstreichung des aktiven Reiters: dunkelgrau im hellen, weiß im dunklen Modus
    static let reiterStrich = Color(hell: 0x11171E, dunkel: 0xF3F5F7)

    // Raumbuchung (gelb-orangener Rand). Raumänderungen erscheinen grün wie eine Änderung (aenderungHintergrund/-Rand).
    static let raumRand = Color(hell: 0xE9A23B, dunkel: 0xF0B04A)
    /// Kopfblock der Stundendetails bei Entfall (Original: hellgrau #dfe1e6) und roter Balken „ENTFÄLLT“
    /// Startseiten-Widget (Original): geänderte Stunde – Fläche, Rand und Plakette des geänderten Werts
    static let widgetAenderungFlaeche = Color(hell: 0xE4FFF3, dunkel: 0x245542)
    static let widgetAenderungRand = Color(hell: 0x00916D, dunkel: 0x5BBDA1)
    static let widgetPlaketteText = Color(hell: 0xFFFFFF, dunkel: 0x1C1C1E)
    /// Original-Widget (dunkel nachgemessen): Wochentag #dddce2, Tageszahl und Monat #fef3ed, Trennstrich der Kopfzeile #3b3e43
    static let widgetWochentag = Color(hell: 0x48606F, dunkel: 0xDDDCE2)
    static let widgetDatum = Color(hell: 0xFE5F32, dunkel: 0xFEF3ED)
    static let widgetTrenner = Color(hell: 0xC9D1D8, dunkel: 0x3B3E43)
    static let detailEntfallFlaeche = Color(hell: 0xDFE1E6, dunkel: 0x3F525F)
    static let detailEntfallBalken = Color(hexWert: 0xFF0000)
    // Abwesenheit auf der Startseite (graue Fläche)
    static let abwesendFlaeche = Color(hell: 0x868F99, dunkel: 0x4A5058)
    /// Zahl der Abwesenden in den Stundendetails (Vorlage: dunkelrote Scheibe)
    static let abwesendRot = Color(hell: 0xB0063A, dunkel: 0x8E0B3A)
    /// Leiste „Abwesenheiten wurden kontrolliert“ (Schüler*innen)
    static let kontrollLeiste = Color(hell: 0xE8EDF1, dunkel: 0x323D47)
    /// Felder im Abwesenheitsdialog (Grund, Text)
    static let eingabeFeld = Color(hell: 0xF1F3F5, dunkel: 0x323D47)

    // Kacheln im Raster (app.css: .card--event, .corners, .card--supervision, .card--standby, Zählkarte)
    static let karteTextVergangen = Color(hell: 0x3F525E, dunkel: 0xDBDFE5)
    static let aenderungText = Color(hell: 0x10161D, dunkel: 0xF3F5F7)
    static let entfallText = Color(hell: 0x10161D, dunkel: 0xF3F5F7)
    static let entfallPlakettenText = Color(hell: 0x48606F, dunkel: 0xFFFFFF)
    static let terminRand = Color(hell: 0x7FD4B6, dunkel: 0x7FD4B6)
    static let terminTitel = Color(hell: 0x00654C, dunkel: 0xF4F6F8)
    static let eckklammer = Color(hell: 0x5F7180, dunkel: 0x808E9B)
    static let aufsichtBalken = Color(hell: 0xD379E9, dunkel: 0xD47AEB)
    static let bereitschaftBalken = Color(hell: 0x01FFFF, dunkel: 0x01FFFF)
    static let bereitschaftRand = Color(hell: 0x5F7180, dunkel: 0xC3CCD4)
    static let bereitschaftRandVergangen = Color(hell: 0xB7C2CB, dunkel: 0x4A5560)
    static let bereitschaftText = Color(hell: 0x5D727F, dunkel: 0xCFD6DC)
    static let veranstaltungFlaeche = Color(hell: 0xE0FDF3, dunkel: 0x22352F)
    static let veranstaltungRand = Color(hell: 0xA9DCCB, dunkel: 0x3D6457)
    static let zaehlerFlaeche = Color(hell: 0xF4F6F7, dunkel: 0x323C45)
    static let zaehlerText = Color(hell: 0x3F5666, dunkel: 0xF2F4F6)
    static let zaehlerAenderungFlaeche = Color(hell: 0xE3FFF2, dunkel: 0x20C0A2)
    static let zaehlerAenderungText = Color(hell: 0x00654C, dunkel: 0xEAFFF7)

    /// Fachfarbe für den Balken, sonst Grau.
    static func fach(_ hex: String) -> Color {
        Color(hex: hex) ?? karteBalken
    }
}

/// Darstellung einer Stundenkarte je nach Status (Werte aus app.css).
struct Kartenstil {
    var hintergrund: Color
    var rand: Color?
    var randBreite: CGFloat
    var schatten: Bool
    var durchgestrichen: Bool
    var plakette: String?
    var plaketteFarbe: Color

    /// Farbe der Plakette für geänderte Werte auf der Karte: grün bei Vertretung und Raumänderung, sonst gelb-orange (Buchung, Prüfung).
    var wertFarbe: Color = Farben.gruen

    init(_ karte: Karte, vergangen: Bool = false) {
        // Klausuren und Raumbuchungen nie als Vertretung (grün) darstellen
        if karte.istPruefung && karte.status != "entfall" && karte.status != "abwesend" {
            self.init(hintergrund: vergangen ? Farben.pruefungVergangen : Farben.pruefungHintergrund,
                      rand: Farben.pruefungRand, schatten: false, durchgestrichen: false,
                      plakette: "Prüfung", plaketteFarbe: Farben.pruefungRand)
            return
        }
        if karte.istRaumbuchung && ["buchung", "geaendert", "offen", "regulaer"].contains(karte.status) {
            self.init(hintergrund: vergangen ? Farben.karteVergangen : Farben.karte,
                      rand: Farben.raumRand, schatten: true, durchgestrichen: false,
                      plakette: "Raumbuchung", plaketteFarbe: Farben.raumRand)
            return
        }
        // Online-Unterricht: keine eigene Farbe und kein Label (nur das Online-Zeichen)
        if Kachelbau.istBereitschaftAbwesend(karte) {
            self.init(hintergrund: Color.clear, rand: Farben.eckklammer, schatten: false, durchgestrichen: false,
                      plakette: "Lehrkraft abwesend", plaketteFarbe: Farben.gedaempft)
            return
        }
        switch karte.status {
        case "veranstaltung":
            self.init(hintergrund: Farben.veranstaltungFlaeche,
                      rand: vergangen ? nil : Farben.veranstaltungRand, schatten: false, durchgestrichen: false,
                      plakette: "Veranstaltung", plaketteFarbe: Farben.gruen)
            randBreite = vergangen ? 0 : 1
        case "entfall":
            self.init(hintergrund: vergangen ? Farben.entfallVergangen : Farben.entfallHintergrund,
                      rand: Farben.entfallRand, schatten: false, durchgestrichen: true,
                      plakette: "Entfall", plaketteFarbe: Farben.entfallRand)
        case "geaendert" where Kartenstil.nurRaumGeaendert(karte):
            // Raumänderung: grün wie eine Änderung (nie gelb/braun – das bleibt Prüfungen vorbehalten), neuer Raum als grüne Plakette
            self.init(hintergrund: vergangen ? Farben.aenderungVergangen : Farben.aenderungHintergrund,
                      rand: Farben.aenderungRand, schatten: true, durchgestrichen: false,
                      plakette: "Raumänderung", plaketteFarbe: Farben.gruen)
        case "geaendert":
            self.init(hintergrund: vergangen ? Farben.aenderungVergangen : Farben.aenderungHintergrund,
                      rand: Farben.aenderungRand, schatten: true, durchgestrichen: false,
                      plakette: "Änderung", plaketteFarbe: Farben.gruen)
        case "offen":
            self.init(hintergrund: vergangen ? Farben.aenderungVergangen : Farben.aenderungHintergrund,
                      rand: Farben.aenderungRand, schatten: true, durchgestrichen: false,
                      plakette: "Offen", plaketteFarbe: Farben.gruen)
        case "klausur":
            self.init(hintergrund: vergangen ? Farben.pruefungVergangen : Farben.pruefungHintergrund,
                      rand: Farben.pruefungRand, schatten: false, durchgestrichen: false,
                      plakette: "Prüfung", plaketteFarbe: Farben.pruefungRand)
        case "abwesend":
            self.init(hintergrund: Farben.karteVergangen, rand: Farben.gedaempft, schatten: false, durchgestrichen: false,
                      plakette: "Abgegeben", plaketteFarbe: Farben.gedaempft)
        case "vorgemerkt":
            self.init(hintergrund: Farben.akzentSanft, rand: Farben.akzent, schatten: false, durchgestrichen: false,
                      plakette: "Vorgemerkt", plaketteFarbe: Farben.akzent)
        case "buchung":
            self.init(hintergrund: vergangen ? Farben.karteVergangen : Farben.karte, rand: Farben.raumRand, schatten: true, durchgestrichen: false,
                      plakette: "Raumbuchung", plaketteFarbe: Farben.raumRand)
        case "bereitschaft":
            self.init(hintergrund: Color.clear, rand: Farben.karteBalken, schatten: false, durchgestrichen: false,
                      plakette: "Bereitschaft", plaketteFarbe: Farben.gedaempft)
        default:
            self.init(hintergrund: vergangen ? Farben.karteVergangen : Farben.karte, rand: nil, schatten: true, durchgestrichen: false,
                      plakette: nil, plaketteFarbe: Farben.gruen)
        }
    }

    /// Nur der Raum wurde geändert (Lehrkraft, Klasse und Fach wie geplant).
    static func nurRaumGeaendert(_ karte: Karte) -> Bool {
        guard karte.raeume.contains(where: { $0.geaendert }) else { return false }
        if karte.lehrer.contains(where: { $0.geaendert }) || karte.klassen.contains(where: { $0.geaendert }) { return false }
        if let alt = karte.fachAlt, !alt.isEmpty, alt != karte.fach { return false }
        return true
    }

    private init(hintergrund: Color, rand: Color?, schatten: Bool, durchgestrichen: Bool, plakette: String?, plaketteFarbe: Color) {
        self.hintergrund = hintergrund
        self.rand = rand
        self.randBreite = rand == nil ? 0 : 2
        self.schatten = schatten
        self.durchgestrichen = durchgestrichen
        self.plakette = plakette
        self.plaketteFarbe = plaketteFarbe
        self.wertFarbe = ["Raumbuchung", "Prüfung"].contains(plakette ?? "") ? plaketteFarbe : Farben.gruen
    }
}
