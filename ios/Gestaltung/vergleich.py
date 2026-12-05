"""Bildschirmfotos aus dem Simulator mit Vorlagen vergleichen (nachmessen in Punkten).

Aufruf:
    python3 ios/Gestaltung/vergleich.py VORLAGEN_ORDNER FOTO_ORDNER AUSGABE_ORDNER [--massstab 1.5] [--nur 2_mitteilungen ...]

VORLAGEN_ORDNER enthält die Vorlagen (z. B. 2_mitteilungen.png oder .jpg; nicht im Repository), FOTO_ORDNER die Fotos aus dem Artefakt
„Bildschirmfotos-iOS“ des Workflows ios.yml (z. B. 14_Mitteilungen.png). Beide werden auf dieselbe Breite in Punkten
gebracht (iPhone 16 Pro und 17 Pro: 402 × 874 pt, 3 px/pt) und je Paar entstehen in AUSGABE_ORDNER:
    <vorlage>_nebeneinander.png  Vorlage | App | Differenz (hell = Abweichung)
    <vorlage>_ueberlagert.png    Vorlage rot, App türkis (deckungsgleiche Kanten werden grau)
Auf der Konsole stehen je Paar:
    Kanten   waagrechte Kanten (Helligkeitssprünge) in einigen Spalten, Vorlage gegen App in pt
    Flächen  gleichfarbige Abschnitte je Spalte (Karten, Kopf, Leisten) mit Höhe und Farbe
    Zeilen   Textzeilen und andere Inhalte (Bereiche mit Abweichung vom Hintergrund) über die ganze Breite
    Farben   Mittelwerte benannter Bereiche (Tabelle BEREICHE)
Benötigt Pillow und numpy.
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFont

BREITE_PT = 402.0

# Vorlage -> Foto des Workflows (ohne Endung)
ZUORDNUNG = {
    "1_verfassen": "15_Mitteilung_verfassen",
    "2_mitteilungen": "14_Mitteilungen",
    "3_abwesenheiten": "07_Meine_Abwesenheiten_Eltern",
    "4_filter": "16_Abwesenheiten_Filter",
    "5_profil": "19_Profil",
    "6_passwort": "20_Passwort_aendern",
    "7_schueler_kontrolle": "22_Schueler_Kontrolle",
    "8_schueler_kontrolliert": "23_Schueler_kontrolliert",
    "9_abwesenheiten_leer": "18_Meine_Abwesenheiten_leer",
    "10_filter_startzeitraum": "17_Startzeitraum",
    "11_meine_termine": "05_Meine_Termine",
    "12_pruefung_sheet": "25_Pruefung",
    "13_stundendetail_pruefung": "24_Stundendetails_Pruefung",
    "14_mitteilungen_mehrere": "26_Mitteilungen_mehrere",
}

# Benannte Bereiche (x0, y0, x1, y1 in pt) für Farbmittelwerte; „*“ gilt für alle Paare
BEREICHE = {
    "*": {
        "Hintergrund oben": (2, 125, 12, 135),
        "Hintergrund unten": (2, 700, 12, 720),
    },
    "1_verfassen": {"Blatt": (150, 300, 250, 400), "Linie unter Kopf": (60, 131.6, 340, 132.4), "Knopf X": (20, 90, 24, 94)},
    "2_mitteilungen": {"Suchfeld": (300, 130, 330, 148), "Karte": (24, 295, 40, 310), "Avatar": (52, 255, 56, 259),
                       "Tableiste": (130, 800, 140, 806)},
    "3_abwesenheiten": {"Karte": (300, 150, 360, 160), "Filterknopf": (350, 70, 356, 74)},
    "4_filter": {"Linie": (100, 116.2, 300, 116.8), "Schalter aus": (348, 214, 360, 228)},
    "5_profil": {"Kontokarte": (300, 200, 330, 215), "Gruppe": (300, 340, 330, 345), "Rollenpille": (95, 236, 100, 244)},
    "6_passwort": {"Feld": (100, 160, 250, 185), "Knopf": (130, 400, 145, 425)},
    "7_schueler_kontrolle": {"Blatt": (150, 640, 250, 680), "Segment aktiv": (25, 145, 35, 160),
                             "Segment": (230, 145, 250, 150), "Pille": (75, 790, 90, 815)},
    "8_schueler_kontrolliert": {"Blatt": (150, 700, 250, 760), "Leiste": (20, 180, 60, 188)},
    "9_abwesenheiten_leer": {"Symbolkreis": (178, 165, 184, 170)},
    "10_filter_startzeitraum": {},
    "11_meine_termine": {"Suchfeld": (200, 130, 330, 148), "Karte": (200, 360, 350, 370)},
    "12_pruefung_sheet": {"Blatt": (150, 400, 250, 600), "Linie": (60, 222.2, 340, 222.8)},
    "13_stundendetail_pruefung": {"Blatt": (150, 820, 250, 860), "Linie": (60, 288.3, 340, 288.9), "Pille": (205, 550, 210, 560)},
    "14_mitteilungen_mehrere": {"Suchfeld": (300, 130, 330, 148), "Karte": (24, 300, 40, 310), "Trennlinie": (200, 317.4, 300, 318.0),
                                "Avatar": (52, 255, 56, 259)},
}

# Spalten (pt) für die Kantensuche
SPALTEN = (8, 30, 100, 201, 300, 372, 394)


def laden(pfad, massstab):
    """Bild laden und auf BREITE_PT × massstab Pixel Breite bringen (RGB)."""
    b = Image.open(pfad).convert("RGB")
    breite = round(BREITE_PT * massstab)
    hoehe = round(b.height * breite / b.width)
    return b.resize((breite, hoehe), Image.LANCZOS), b.width / BREITE_PT


def hell(a):
    return a[..., 0] * 0.299 + a[..., 1] * 0.587 + a[..., 2] * 0.114


def kanten(spalte, massstab, schwelle=10.0):
    """Waagrechte Kanten einer Pixelspalte: Stellen mit Helligkeitssprung (pt, Richtung)."""
    h = hell(spalte.astype(float))
    d = np.diff(h)
    ergebnis = []
    i = 0
    while i < len(d):
        if abs(d[i]) >= schwelle:
            j = i
            while j + 1 < len(d) and abs(d[j + 1]) >= schwelle and np.sign(d[j + 1]) == np.sign(d[i]):
                j += 1
            ergebnis.append(((i + j + 2) / 2 / massstab, "+" if d[i] > 0 else "-"))
            i = j + 1
        else:
            i += 1
    return ergebnis


def flaechen(spalte, massstab, min_pt=6.0, toleranz=6):
    """Gleichfarbige Abschnitte einer Spalte, mindestens min_pt hoch: (von, bis, Farbe)."""
    a = spalte.astype(int)
    ergebnis = []
    start = 0
    for i in range(1, len(a) + 1):
        if i == len(a) or np.abs(a[i] - a[start]).max() > toleranz:
            if (i - start) / massstab >= min_pt:
                farbe = tuple(int(x) for x in a[start:i].mean(axis=0))
                ergebnis.append((start / massstab, i / massstab, farbe))
            start = i
    return ergebnis


def zeilen(bild, massstab, x0=0, x1=None):
    """Inhaltszeilen: waagrechte Bänder, in denen Pixel deutlich vom Zeilenhintergrund abweichen (Text, Symbole)."""
    a = bild.astype(float)
    if x1 is None:
        x1 = a.shape[1]
    teil = a[:, int(x0 * massstab):int(x1 * massstab)]
    # Hintergrund je Zeile: Median (Karten und Blätter haben eigene Hintergründe)
    median = np.median(teil, axis=1, keepdims=True)
    abw = np.abs(teil - median).max(axis=2) > 40
    anteil = abw.sum(axis=1)
    belegt = anteil >= 2
    ergebnis = []
    i = 0
    while i < len(belegt):
        if belegt[i]:
            j = i
            while j + 1 < len(belegt) and belegt[j + 1]:
                j += 1
            spalten = np.where(abw[i:j + 1].any(axis=0))[0]
            links = (spalten.min() / massstab + x0) if len(spalten) else 0
            rechts = (spalten.max() / massstab + x0) if len(spalten) else 0
            if (j - i + 1) / massstab >= 2:
                ergebnis.append((i / massstab, (j + 1) / massstab, links, rechts))
            i = j + 1
        else:
            i += 1
    return ergebnis


def mittelwert(bild, massstab, bereich):
    x0, y0, x1, y1 = bereich
    teil = bild[int(y0 * massstab):max(int(y1 * massstab), int(y0 * massstab) + 1),
                int(x0 * massstab):max(int(x1 * massstab), int(x0 * massstab) + 1)]
    if teil.size == 0:
        return None
    return tuple(int(round(x)) for x in teil.reshape(-1, 3).mean(axis=0))


def hexfarbe(f):
    return "#%02X%02X%02X" % f if f else "–"


def paaren(a, b, max_abstand=12.0):
    """Kanten zweier Listen (pt) der Reihe nach paaren: (a, b, b - a); ohne Gegenstück None."""
    ergebnis = []
    j = 0
    for y, r in a:
        kandidaten = [(abs(y2 - y), k) for k, (y2, r2) in enumerate(b) if k >= j and r2 == r and abs(y2 - y) <= max_abstand]
        if kandidaten:
            _, k = min(kandidaten)
            for y_ueber, _ in b[j:k]:
                ergebnis.append((None, y_ueber, None))
            ergebnis.append((y, b[k][0], b[k][0] - y))
            j = k + 1
        else:
            ergebnis.append((y, None, None))
    for y_ueber, _ in b[j:]:
        ergebnis.append((None, y_ueber, None))
    return ergebnis


def zahl(v):
    return "%6.1f" % v if v is not None else "     –"


def beschriften(bild, text):
    d = ImageDraw.Draw(bild)
    try:
        schrift = ImageFont.truetype("DejaVuSans.ttf", 14)
    except OSError:
        schrift = ImageFont.load_default()
    d.rectangle((0, 0, bild.width, 20), fill=(40, 40, 40))
    d.text((6, 2), text, fill=(255, 255, 0), font=schrift)


def raster(bild, massstab, alle=50):
    """Hilfslinien alle 50 pt (dunkelgelb), damit sich Lagen im Bild ablesen lassen."""
    d = ImageDraw.Draw(bild)
    for y in range(alle, int(bild.height / massstab), alle):
        d.line((0, y * massstab, 8, y * massstab), fill=(200, 170, 0))
        d.text((10, y * massstab - 6), str(y), fill=(200, 170, 0))


def vergleichen(vorlage, foto, aus, name, massstab):
    v, v_px = laden(vorlage, massstab)
    f, f_px = laden(foto, massstab)
    hoehe = max(v.height, f.height)
    if v.height != f.height:
        print(f"  Hinweis: Höhen verschieden (Vorlage {v.height / massstab:.0f} pt, App {f.height / massstab:.0f} pt)")
    va = np.asarray(v)
    fa = np.asarray(f)
    print(f"  Auflösung: Vorlage {v_px:.2f} px/pt, App {f_px:.2f} px/pt")

    # Bilder: nebeneinander mit Differenz, überlagert
    diff = ImageChops.difference(v.crop((0, 0, v.width, hoehe)), f.crop((0, 0, f.width, hoehe)))
    diff = Image.eval(diff, lambda x: min(255, x * 3))
    lueck = 12
    neben = Image.new("RGB", (v.width * 3 + lueck * 2, hoehe + 22), (60, 60, 60))
    for i, (b, t) in enumerate(((v, "Vorlage " + name), (f, "App " + os.path.basename(foto)), (diff, "Differenz ×3"))):
        kachel = Image.new("RGB", (b.width, hoehe + 22), (60, 60, 60))
        kachel.paste(b, (0, 22))
        beschriften(kachel, t)
        neben.paste(kachel, (i * (v.width + lueck), 0))
    raster_bild = neben.crop((0, 22, neben.width, neben.height))
    raster(raster_bild, massstab)
    neben.paste(raster_bild, (0, 22))
    neben.save(os.path.join(aus, f"{name}_nebeneinander.png"))

    hv = hell(va.astype(float))
    hf = hell(fa.astype(float))
    h = min(hv.shape[0], hf.shape[0])
    ueber = np.zeros((h, va.shape[1], 3), dtype=np.uint8)
    ueber[..., 0] = np.clip(hv[:h], 0, 255)
    ueber[..., 1] = np.clip(hf[:h], 0, 255)
    ueber[..., 2] = np.clip(hf[:h], 0, 255)
    Image.fromarray(ueber).save(os.path.join(aus, f"{name}_ueberlagert.png"))

    # Kanten je Spalte
    print("  Kanten (pt; + heller, - dunkler nach unten)   Vorlage    App   Abw.")
    for x in SPALTEN:
        sx = min(int(x * massstab), va.shape[1] - 1)
        kv = kanten(va[:, sx], massstab)
        kf = kanten(fa[:, sx], massstab)
        paare = paaren(kv, kf)
        abw = [p[2] for p in paare if p[2] is not None]
        ohne = sum(1 for p in paare if p[2] is None)
        print(f"   x={x:>3} pt: {len(kv)} / {len(kf)} Kanten, gepaart {len(abw)}, ohne Gegenstück {ohne}"
              + (f", mittlere Abw. {np.mean(abw):+.1f} pt" if abw else ""))
        for a, b, dlt in paare:
            markierung = "" if dlt is not None and abs(dlt) < 1.0 else "  <" if dlt is not None else "  ?"
            print(f"      {zahl(a)} {zahl(b)} {zahl(dlt)}{markierung}")

    # Gleichfarbige Flächen (Mittelspalte und Rand)
    for x in (30, 201):
        sx = int(x * massstab)
        print(f"  Flächen x={x} pt (von–bis Höhe Farbe)")
        for titel, a in (("Vorlage", va), ("App", fa)):
            fl = [f"{y0:.1f}–{y1:.1f} ({y1 - y0:.1f}) {hexfarbe(c)}" for y0, y1, c in flaechen(a[:, sx], massstab)]
            for i in range(0, max(len(fl), 1), 4):
                print(f"     {titel if i == 0 else '':8}" + ", ".join(fl[i:i + 4]))

    # Inhaltszeilen
    zv = zeilen(va, massstab)
    zf = zeilen(fa, massstab)
    print("  Zeilen (oben–unten, Höhe, links–rechts in pt)")
    for i in range(max(len(zv), len(zf))):
        a = zv[i] if i < len(zv) else None
        b = zf[i] if i < len(zf) else None
        fa_ = lambda z: f"{z[0]:6.1f}–{z[1]:6.1f} ({z[1] - z[0]:4.1f}) {z[2]:5.1f}–{z[3]:5.1f}" if z else " " * 34
        dy = f"  dy {b[0] - a[0]:+5.1f}  dh {(b[1] - b[0]) - (a[1] - a[0]):+4.1f}" if a and b else ""
        print(f"     {fa_(a)} | {fa_(b)}{dy}")

    # Farben benannter Bereiche
    bereiche = dict(BEREICHE.get("*", {}))
    bereiche.update(BEREICHE.get(name, {}))
    if bereiche:
        print("  Farben (Mittelwert)                Vorlage   App")
        for titel, b in bereiche.items():
            cv = mittelwert(va, massstab, b)
            cf = mittelwert(fa, massstab, b)
            gleich = cv and cf and max(abs(p - q) for p, q in zip(cv, cf)) <= 4
            print(f"     {titel:30} {hexfarbe(cv)}  {hexfarbe(cf)}{'' if gleich else '  <'}")


def main():
    p = argparse.ArgumentParser(description="Simulator-Fotos mit Vorlagen vergleichen")
    p.add_argument("vorlagen")
    p.add_argument("fotos")
    p.add_argument("ausgabe")
    p.add_argument("--massstab", type=float, default=1.5, help="Pixel je pt der Ausgabebilder und Messung (Standard 1,5)")
    p.add_argument("--nur", nargs="*", help="nur diese Vorlagen (Namen ohne Endung)")
    a = p.parse_args()
    os.makedirs(a.ausgabe, exist_ok=True)
    gefunden = 0
    for name, foto in ZUORDNUNG.items():
        if a.nur and name not in a.nur:
            continue
        pv = os.path.join(a.vorlagen, name + ".png")
        if not os.path.exists(pv) and os.path.exists(os.path.join(a.vorlagen, name + ".jpg")):
            pv = os.path.join(a.vorlagen, name + ".jpg")
        pf = os.path.join(a.fotos, foto + ".png")
        if not os.path.exists(pv) or not os.path.exists(pf):
            print(f"{name}: übersprungen (fehlt: {'Vorlage' if not os.path.exists(pv) else foto + '.png'})")
            continue
        gefunden += 1
        print(f"=== {name}  ↔  {foto}")
        vergleichen(pv, pf, a.ausgabe, name, a.massstab)
        print()
    if not gefunden:
        sys.exit("Keine Paare gefunden.")


if __name__ == "__main__":
    main()
