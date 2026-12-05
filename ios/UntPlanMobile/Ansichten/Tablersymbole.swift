import SwiftUI

// Erzeugt von ios/Gestaltung/tabler_symbole.py – nicht von Hand ändern.

/// Liniensymbol aus Tabler Icons (MIT, siehe ios/Gestaltung/LIZENZ-Tabler.txt) als Vorlagenbild in der Größe, die im
/// Vorbild gemessen wurde (Feld in pt, Linie schon passend); eingefärbt mit foregroundStyle.
struct Tablersymbol: View {
    let name: String
    /// Vergrößerung gegenüber der gemessenen Größe (1 = wie im Vorbild)
    var faktor: CGFloat = 1

    static let groessen: [String: CGSize] = [
        "TablerUmschlag": CGSize(width: 23, height: 17),
        "TablerPerson": CGSize(width: 17.33, height: 19.67),
        "TablerKalender": CGSize(width: 24.33, height: 24),
        "TablerSchlossPfeile": CGSize(width: 24, height: 24),
        "TablerGlocke": CGSize(width: 24, height: 24),
        "TablerMegafon": CGSize(width: 24, height: 24),
        "TablerSternRahmen": CGSize(width: 24, height: 24),
        "TablerInfo": CGSize(width: 24, height: 24),
        "TablerTuerAus": CGSize(width: 24, height: 24),
        "TablerEinstellungen": CGSize(width: 24, height: 24),
        "TablerPersonWechsel": CGSize(width: 26, height: 26),
        "TablerOnline": CGSize(width: 24, height: 24),
        "TablerPruefung": CGSize(width: 24, height: 24),
        "TablerText": CGSize(width: 24, height: 24),
        "TablerHausaufgabe": CGSize(width: 24, height: 24),
        "TablerBuch": CGSize(width: 24, height: 24),
        "TablerKreisHaken": CGSize(width: 24, height: 24),
        "TablerUhr": CGSize(width: 24, height: 24),
        "TablerBuchPlus": CGSize(width: 24, height: 24),
        "TablerUhrKlein": CGSize(width: 15, height: 15),
        "TablerInfoKlein": CGSize(width: 15, height: 15),
        "TablerHakenKlein": CGSize(width: 15, height: 15),
        "TablerXKreisKlein": CGSize(width: 15, height: 15),
        "TablerNachrichtKlein": CGSize(width: 15, height: 15),
        "TablerFrageKreisKlein": CGSize(width: 15, height: 15),
        "TablerDatenbank": CGSize(width: 28, height: 32),
        "TablerFrageKreis": CGSize(width: 19, height: 19),
        "TablerX": CGSize(width: 18, height: 18),
        "TablerZurueck": CGSize(width: 12, height: 22),
        "TablerWeiter": CGSize(width: 9, height: 16),
        "TablerWeiterGross": CGSize(width: 10.67, height: 20.67),
        "TablerPlus": CGSize(width: 20, height: 20),
        "TablerSenden": CGSize(width: 24, height: 24),
        "TablerTrichter": CGSize(width: 24, height: 24),
        "TablerTrichterVoll": CGSize(width: 24, height: 24),
        "TablerSuche": CGSize(width: 18, height: 18),
        "TablerKamera": CGSize(width: 22, height: 22),
        "TablerFoto": CGSize(width: 22, height: 22),
        "TablerBueroklammer": CGSize(width: 22, height: 22),
    ]

    static func groesse(_ name: String) -> CGSize {
        groessen[name] ?? CGSize(width: 24, height: 24)
    }

    var body: some View {
        let g = Self.groesse(name)
        Image(name)
            .renderingMode(.template)
            .resizable()
            .frame(width: g.width * faktor, height: g.height * faktor)
            .accessibilityHidden(true)
    }
}
