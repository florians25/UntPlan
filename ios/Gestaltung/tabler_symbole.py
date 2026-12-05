"""Liniensymbole der iOS-App aus Tabler Icons (MIT, https://tabler.io/icons) erzeugen.

Aufruf:
    python3 ios/Gestaltung/tabler_symbole.py TABLER_OUTLINE_ORDNER

TABLER_OUTLINE_ORDNER ist der Ordner icons/outline des npm-Pakets @tabler/icons (Version siehe VERSION), z. B. nach
`npm pack @tabler/icons@3.35.0 && tar xzf tabler-icons-3.35.0.tgz` der Ordner package/icons/outline.

Je Eintrag in SYMBOLE entsteht ein Bildsatz ios/UntPlanMobile/Assets.xcassets/<name>.imageset (Vorlagenbild, Vektor
bleibt erhalten). Die Tabler-Pfade werden unverändert übernommen, nur bei einigen Symbolen zusammengesetzt (Teile
verschoben/verkleinert) oder einzelne Linien gekürzt, damit sie dem Vorbild entsprechen. Größe in pt: Zeichenfläche
(`feld`) und Umriss des Symbols einschließlich Linie (`umriss`, das Symbol wird ohne Verzerrung eingepasst und mittig
gesetzt); `strich` ist die Linienbreite in pt bei dieser Größe. Namen auf „Voll“ werden zusätzlich gefüllt. Benötigt svgelements.
"""
import json
import os
import re
import sys

from svgelements import Matrix, Path

VERSION = "3.35.0"
HIER = os.path.dirname(os.path.abspath(__file__))
ZIEL = os.path.join(HIER, "..", "UntPlanMobile", "Assets.xcassets")

def teil(name, transform="", ohne=(), nur=None):
    return dict(name=name, transform=transform, ohne=ohne, nur=nur)


def eigen(d, transform="", quelle=""):
    return dict(d=d, transform=transform, quelle=quelle)


# name: (Teile, Feld (b, h), Umriss (b, h), Strich, Versatz (x, y))
SYMBOLE = {
    # Kalenderblatt ohne die Ziffer (die App schreibt die Tageszahl hinein), etwas breiter wie im Vorbild
    "TablerKalender": ([eigen("M3 7a2 2 0 0 1 2 -2h14a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-12z", quelle="calendar"),
                        eigen("M16.5 3v4"), eigen("M7.5 3v4"), eigen("M3 10.5h18")],
                       (24.33, 24), (24.33, 24), 1.67, (0, 0)),
    # Meine Abwesenheiten (Karten: 14 pt) und leerer Zustand
    "TablerUhrKlein": ([teil("clock")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerInfoKlein": ([teil("info-circle")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerHakenKlein": ([teil("circle-check")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerXKreisKlein": ([teil("circle-x")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerNachrichtKlein": ([teil("message")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerFrageKreisKlein": ([teil("help-circle")], (15, 15), (14, 14), 1.2, (0, 0)),
    "TablerDatenbank": ([teil("database")], (28, 32), (24, 28), 1.5, (0, 0)),
    "TablerFrageKreis": ([teil("help-circle")], (19, 19), (17, 17), 1.5, (0, 0)),
    # Kopf und Werkzeuge
    "TablerX": ([teil("x")], (18, 18), (17.33, 17.33), 1.4, (0, 0)),
    "TablerZurueck": ([teil("chevron-left")], (12, 22), (10.67, 20.67), 1.4, (0, 0)),
    "TablerPlus": ([teil("plus")], (20, 20), (18.67, 18.67), 1.6, (0, 0)),
    "TablerSenden": ([teil("send")], (24, 24), (23.33, 23.33), 1.5, (0, 0)),
    "TablerSuche": ([teil("search")], (18, 18), (16.67, 16.67), 1.9, (0, 0)),
    "TablerBueroklammer": ([teil("paperclip")], (22, 22), (20.67, 20), 1.5, (0, 0)),
}


def tabler_pfade(ordner, name):
    text = open(os.path.join(ordner, name + ".svg"), encoding="utf-8").read()
    pfade = []
    for el in re.findall(r"<(path|circle|rect|line)\b([^>]*)/?>", text):
        art, attr = el
        a = dict(re.findall(r'([\w-]+)="([^"]*)"', attr))
        if a.get("stroke") == "none":
            continue
        if art != "path":
            raise SystemExit(f"{name}: Element {art} nicht vorgesehen")
        pfade.append(a["d"])
    return pfade


SWIFT = os.path.join(HIER, "..", "UntPlanMobile", "Ansichten", "Tablersymbole.swift")


def swift_schreiben(groessen):
    zeilen = "\n".join(f'        "{n}": CGSize(width: {b}, height: {h}),' for n, (b, h) in groessen.items())
    text = f"""import SwiftUI

// Erzeugt von ios/Gestaltung/tabler_symbole.py – nicht von Hand ändern.

/// Liniensymbol aus Tabler Icons (MIT, siehe ios/Gestaltung/LIZENZ-Tabler.txt) als Vorlagenbild in der Größe, die im
/// Vorbild gemessen wurde (Feld in pt, Linie schon passend); eingefärbt mit foregroundStyle.
struct Tablersymbol: View {{
    let name: String
    /// Vergrößerung gegenüber der gemessenen Größe (1 = wie im Vorbild)
    var faktor: CGFloat = 1

    static let groessen: [String: CGSize] = [
{zeilen}
    ]

    static func groesse(_ name: String) -> CGSize {{
        groessen[name] ?? CGSize(width: 24, height: 24)
    }}

    var body: some View {{
        let g = Self.groesse(name)
        Image(name)
            .renderingMode(.template)
            .resizable()
            .frame(width: g.width * faktor, height: g.height * faktor)
            .accessibilityHidden(true)
    }}
}}
"""
    with open(SWIFT, "w", encoding="utf-8") as f:
        f.write(text)


def erzeugen(ordner):
    groessen = {}
    for name, (teile, feld, umriss, strich, versatz) in SYMBOLE.items():
        stuecke = []  # (d, transform)
        quellen = []
        for t in teile:
            if "d" in t:
                stuecke.append((t["d"], t["transform"]))
                if t["quelle"]:
                    quellen.append(t["quelle"])
                continue
            pfade = tabler_pfade(ordner, t["name"])
            quellen.append(t["name"])
            for i, d in enumerate(pfade):
                if i in t["ohne"] or (t["nur"] is not None and i not in t["nur"]):
                    continue
                stuecke.append((d, t["transform"]))
        x0 = y0 = float("inf")
        x1 = y1 = float("-inf")
        for d, tr in stuecke:
            p = Path(d)
            if tr:
                p = p * Matrix(tr)
            bx = p.bbox()
            x0, y0, x1, y1 = min(x0, bx[0]), min(y0, bx[1]), max(x1, bx[2]), max(y1, bx[3])
        lw, lh = max(x1 - x0, 0.01), max(y1 - y0, 0.01)
        k = min((umriss[0] - strich) / lw, (umriss[1] - strich) / lh)  # pt je Einheit
        s = strich / k
        mx, my = (x0 + x1) / 2 - versatz[0] / k, (y0 + y1) / 2 - versatz[1] / k
        vw, vh = feld[0] / k, feld[1] / k
        vb = f"{mx - vw / 2:.3f} {my - vh / 2:.3f} {vw:.3f} {vh:.3f}"
        # Verschiebung/Verkleinerung in die Pfade einrechnen (ein transform-Attribut würde auch die Linie dünner machen)
        inhalt = "".join(f'<path d="{(Path(d) * Matrix(tr)).d() if tr else d}"/>' for d, tr in stuecke)
        quelle = ", ".join(dict.fromkeys(quellen))
        svg = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{feld[0]}" height="{feld[1]}" viewBox="{vb}">'
               f"<!-- Tabler Icons {VERSION} (MIT): {quelle} -->"
               f'<g fill="{"#000000" if name.endswith("Voll") else "none"}" stroke="#000000" stroke-width="{s:.3f}" stroke-linecap="round" stroke-linejoin="round">'
               f"{inhalt}</g></svg>\n")
        ordner_ziel = os.path.join(ZIEL, name + ".imageset")
        os.makedirs(ordner_ziel, exist_ok=True)
        with open(os.path.join(ordner_ziel, name + ".svg"), "w", encoding="utf-8") as f:
            f.write(svg)
        inhalt_json = {
            "images": [{"filename": name + ".svg", "idiom": "universal"}],
            "info": {"author": "xcode", "version": 1},
            "properties": {"preserves-vector-representation": True, "template-rendering-intent": "template"},
        }
        with open(os.path.join(ordner_ziel, "Contents.json"), "w", encoding="utf-8") as f:
            json.dump(inhalt_json, f, indent=2)
            f.write("\n")
        groessen[name] = feld
        print(f"{name:24s} {quelle:40s} Umriss {lw * k + strich:5.2f} x {lh * k + strich:5.2f} pt, Strich {s:.3f}")


    swift_schreiben(groessen)


if __name__ == "__main__":
    erzeugen(sys.argv[1])
