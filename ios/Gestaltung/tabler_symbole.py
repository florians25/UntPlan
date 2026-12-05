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

# Rahmen mit Ecken 3 (aus Tabler „photo“)
RAHMEN = "M3 6a3 3 0 0 1 3 -3h12a3 3 0 0 1 3 3v12a3 3 0 0 1 -3 3h-12a3 3 0 0 1 -3 -3v-12z"


def teil(name, transform="", ohne=(), nur=None):
    return dict(name=name, transform=transform, ohne=ohne, nur=nur)


def eigen(d, transform="", quelle=""):
    return dict(d=d, transform=transform, quelle=quelle)


# name: (Teile, Feld (b, h), Umriss (b, h), Strich, Versatz (x, y))
SYMBOLE = {
    # Reiterleiste (Strich 1,67 pt)
    "TablerUmschlag": ([teil("mail")], (23, 17), (23, 16.67), 1.67, (0, 0)),
    # Person mit breiteren Schultern wie im Vorbild
    "TablerPerson": ([eigen("M8 7a4 4 0 1 0 8 0a4 4 0 0 0 -8 0", quelle="user"),
                      eigen("M5 21v-1.5a5 5 0 0 1 5 -5h4a5 5 0 0 1 5 5v1.5", quelle="user")],
                     (17.33, 19.67), (17.33, 19.67), 1.67, (0, 0)),
    # Kalenderblatt ohne die Ziffer (die App schreibt die Tageszahl hinein), etwas breiter wie im Vorbild
    "TablerKalender": ([eigen("M3 7a2 2 0 0 1 2 -2h14a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-12z", quelle="calendar"),
                        eigen("M16.5 3v4"), eigen("M7.5 3v4"), eigen("M3 10.5h18")],
                       (24.33, 24), (24.33, 24), 1.67, (0, 0)),
    # Profil (Feld 24 pt, Strich 1,5 pt)
    "TablerSchlossPfeile": ([teil("lock-up", ohne=(0, 1, 3, 4)),
                             eigen("M11 21h-4a2 2 0 0 1 -2 -2v-6a2 2 0 0 1 2 -2h10a2 2 0 0 1 1.739 1.01", quelle="lock-up"),
                             eigen("M18.5 14v8m-2 -2l2 2l2 -2", quelle="arrows-down-up"),
                             eigen("M14.5 22v-8m-2 2l2 -2l2 2", quelle="arrows-down-up")],
                            (24, 24), (18.67, 24), 1.5, (0, 0)),
    "TablerGlocke": ([teil("bell")], (24, 24), (18, 20), 1.5, (0, 0)),
    "TablerMegafon": ([teil("speakerphone")], (24, 24), (24, 19), 1.5, (0, 0)),
    "TablerSternRahmen": ([eigen(RAHMEN, quelle="photo"), teil("star", "translate(6.6 6.6) scale(0.45)")],
                          (24, 24), (22.4, 22.4), 1.5, (0, 0)),
    "TablerInfo": ([teil("info-circle")], (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerTuerAus": ([teil("door-exit")], (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerEinstellungen": ([teil("settings")], (24, 24), (23, 23), 1.5, (0, 0)),
    # Profil wechseln: Person (Schulter rechts offen) mit Pfeilen ab/auf
    "TablerPersonWechsel": ([eigen("M8 7a4 4 0 1 0 8 0a4 4 0 0 0 -8 0", quelle="user"),
                             eigen("M6 21v-2a4 4 0 0 1 4 -4h3", quelle="user"),
                             teil("arrows-down-up", "translate(10.5 11) scale(0.55)")],
                            (26, 26), (24.33, 24.33), 1.5, (1, 0)),
    # Stundendetails (Feld 24 pt, Strich 1,5 pt)
    "TablerOnline": ([eigen(RAHMEN, quelle="photo"), teil("video", "translate(4.8 4.8) scale(0.6)")],
                     (24, 24), (22.67, 22.67), 1.5, (0, 0)),
    "TablerPruefung": ([teil("copy"), teil("list-check", "translate(10.2 10.4) scale(0.45)")],
                       (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerText": ([teil("file-text")], (24, 24), (22.67, 24), 1.5, (0, 0)),
    "TablerHausaufgabe": ([teil("file-text", ohne=(1, 4)),
                           eigen("M10.5 21h-3.5a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2h7l5 5v3.5", quelle="file-text"),
                           eigen("M9 17h1.5", quelle="file-text"),
                           teil("school", "translate(11.5 12.5) scale(0.5)")],
                          (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerBuch": ([teil("book-2", ohne=(2,))], (24, 24), (20, 24), 1.5, (0, 0)),
    # Schülerzeile
    "TablerKreisHaken": ([teil("circle-check")], (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerUhr": ([teil("clock")], (24, 24), (24, 24), 1.5, (0, 0)),
    "TablerBuchPlus": ([eigen("M19 10.5v-6.5h-12a2 2 0 0 0 -2 2v12a2 2 0 0 0 2 2h3", quelle="book-2"),
                        eigen("M10 16h-3a2 2 0 0 0 -2 2", quelle="book-2"),
                        teil("circle-plus", "translate(9.3 9.8) scale(0.6)")],
                       (24, 24), (22.67, 24), 1.5, (0, 0)),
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
    "TablerWeiter": ([teil("chevron-right")], (9, 16), (7.67, 14), 1.2, (0, 0)),
    "TablerWeiterGross": ([teil("chevron-right")], (10.67, 20.67), (10.67, 20.67), 1.2, (0, 0)),
    "TablerPlus": ([teil("plus")], (20, 20), (18.67, 18.67), 1.6, (0, 0)),
    "TablerSenden": ([teil("send")], (24, 24), (22, 22), 1.5, (0, 0)),
    "TablerTrichter": ([teil("filter")], (24, 24), (22, 22), 1.67, (0, 0)),
    # Gefüllt (Filter aktiv): derselbe Umriss mit Fläche
    "TablerTrichterVoll": ([teil("filter")], (24, 24), (22, 22), 1.67, (0, 0)),
    "TablerSuche": ([teil("search")], (18, 18), (16.67, 16.67), 1.9, (0, 0)),
    "TablerKamera": ([teil("camera")], (22, 22), (20, 16.67), 1.5, (0, 0)),
    # Zwei Bilder übereinander: hinteres Blatt aus „copy“, vorn „photo“ verkleinert
    "TablerFoto": ([teil("copy", nur=(1,)), teil("photo", "translate(4.667 4.667) scale(0.7778)")],
                   (22, 22), (20, 18), 1.5, (0, 0)),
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
