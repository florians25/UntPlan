import SwiftUI

// Erzeugt von ios/Gestaltung/tabler_symbole.py – nicht von Hand ändern.

/// Liniensymbol aus Tabler Icons (MIT, siehe ios/Gestaltung/LIZENZ-Tabler.txt) als Vorlagenbild in der Größe, die im
/// Vorbild gemessen wurde (Feld in pt, Linie schon passend); eingefärbt mit foregroundStyle.
struct Tablersymbol: View {
    let name: String
    /// Vergrößerung gegenüber der gemessenen Größe (1 = wie im Vorbild)
    var faktor: CGFloat = 1

    static let groessen: [String: CGSize] = [
        "TablerKalender": CGSize(width: 24.33, height: 24),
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
        "TablerPlus": CGSize(width: 20, height: 20),
        "TablerSenden": CGSize(width: 24, height: 24),
        "TablerSuche": CGSize(width: 18, height: 18),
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
