# UntPlanWeb

**Stundenplan, Vertretungsplan und Rückmeldungen im Browser – der Webbegleiter zu UntPlan.**
UntPlan (Desktop) überträgt Stammdaten, Stundenpläne und Vertretungen an UntPlanWeb. Lehrkräfte, Schulleitung und Klassen sehen dort
ihre Pläne auf PC, Tablet und Smartphone. Abwesenheiten, Raumbuchungen und Klausuren, die im Browser eingetragen werden, holt
UntPlan beim nächsten Datenaustausch ab.

![Stundenplan](docs/bilder/stundenplan.png)

## Oberfläche

Aufbau, Format und Bedienung entsprechen Webportal – Startseite *Heute*, Stundenplan, Klassenbuch und Administration sehen aus und
funktionieren wie dort (abgeglichen mit Screenshots des Originals). Die Icons sind die Original-Icons aus dem Paket des Kollegen
(`wwwroot/img/wu`: Navigation, Klassenbuch, Status, Info, Hausaufgabe, alte Klassenbuch-Symbole wie Stift, Besen, Beginn/Ende);
`wwwroot/js/symbole.js` ordnet sie den Menüpunkten zu und zeichnet sie als Maske (grau, aktiv orange). Kleine Bedienelemente ohne
Original-Icon (Pfeile, Papierkorb) kommen aus Bootstrap Icons. Logo (Uhr mit orangen Zeigern) und Produktname bleiben „UntPlanWeb“
– kein Portal-Schriftzug, kein Fremdlogo. Schrift: **AvenirNextPro**, wenn die Schule die lizenzierten Schriftdateien bereitstellt (siehe [Schrift AvenirNextPro](#schrift-avenirnextpro)), sonst die freie Ersatzschrift **Lato** (SIL OFL, Light/Regular/Bold/Black lokal unter `wwwroot/lib/lato`). Es werden keine Schriften aus dem Internet geladen.

- **Navigation links:** weiße Leiste mit Logo, Schulname und Schuljahr-Pille; Menüpunkte mit den Original-Icons, aktiver Punkt
  orange auf hellorangem, rechts abgerundetem Grund mit orangem Balken links. Bereiche wie *Mitteilungen*, *Stundenplan*, *Unterricht*, *Klassenbuch*, *Melden & Buchen*, *Stammdaten* und
  *Administration* öffnen ein Untermenü mit rundem Zurück-Knopf. Unten Benutzer mit Avatar und Kontomenü (*Profil*, *Konto wechseln*,
  *Weiteres Konto hinzufügen*), *Abmelden* und Einklappen. Auf dem Telefon klappt die Navigation über das Menüsymbol aus.
- **Heute** (Startseite): Datum, letzte Anmeldung und letzte Planaktualisierung, Nachrichten zum Tag (mit RSS-Symbol, wenn aktiviert),
  Hinweis auf offene Stunden und *Mein Unterricht heute* als Tabelle.
- **Stundenplan:** im eigenen Plan Woche „12. 10. - 18. 10. 2026“ mit Pfeilen, in anderen Plänen Elementwahl als Pille mit
  Info-Symbol (Hinweis z. B. „Klassenlehrkraft: KM“) und Datumsbereich als Pille; ein Klick öffnet den Kalender mit Spalte KW,
  gestrichenen Wochenenden und rosa markierter Woche. Weißer *Heute*-Knopf rechts, keine A/B-Woche im Kopf. Zeitspalte mit
  Beginn/Ende und Stundennummer, Jetzt-Linie, schwebende Legende (Entfall ▲, Prüfung ●, Änderung ■ – anklickbar zum Ausblenden)
  mit Menü „⋮“ (*Symbole anzeigen*, *Uhrzeiten anzeigen*, *Abwesenheiten*, *Drucken*, *Öffentlichen Link kopieren*) und Hilfe-Knopf.
  Stundenkarten weiß und leicht abgerundet, ohne Hover-Effekt, Beginn und Ende klein links in der Karte. Stundendetails öffnen sich
  als Bereich rechts neben der Navigation.
- **Listen** (Offene Stunden, Abwesenheiten, Benutzer …) mit weißer Werkzeugleiste oben (Suche mit Element-Pille, Filter, Zeitraum),
  Auswahlkreisen, Pillen-Knöpfen und Sammelaktionen. Alle Farben und Maße als CSS-Variablen (`wwwroot/css/app.css`), Druckansichten bleiben.

| Anmeldung | Stundendetails | Telefon: Menü |
|---|---|---|
| ![Anmeldung](docs/bilder/anmeldung.png) | ![Stundendetails](docs/bilder/stundendetails.png) | ![Menü auf dem Telefon](docs/bilder/menue-telefon.png) |

| Heute | Offene Stunden | Klassenplan |
|---|---|---|
| ![Heute](docs/bilder/heute.png) | ![Offene Stunden](docs/bilder/offene-stunden.png) | ![Klassenplan](docs/bilder/klassenplan.png) |

| Telefon: Heute | Telefon: Stundenplan | Monitor |
|---|---|---|
| ![Heute auf dem Telefon](docs/bilder/heute-telefon.png) | ![Stundenplan auf dem Telefon](docs/bilder/stundenplan-telefon.png) | ![Monitor](docs/bilder/monitor.png) |

### Überarbeitung nach dem Anforderungskatalog (UW-03 … UW-17)

- **Navigation bleibt frei (UW-03):** Stundendetails und Dialoge beginnen rechts der Navigation, ohne Schatten oder Abdunklung
  über der Leiste; die Leiste bleibt bedienbar. Auf dem Telefon liegt das ausgeklappte Menü über den Details.
- **Startseite (UW-05):** *Nachrichten* mit RSS-Symbol und Stift (Bearbeiten für Schulleitung/Administration), formatierte Tagestexte
  (siehe unten), *Mein nächster Unterricht* als alte Liste: Auswahl, Art, Std., Von, Bis, Klasse, Lehrkraft, Fach, Raum, Symbole
  (online, Info, fällige Hausaufgabe), Klassenbuch, Lehrstoff, Hausaufgaben; Entfall grau durchgestrichen, Änderungen lila.
  Ohne Unterricht heute zeigt die Liste den nächsten Unterrichtstag.
- **Schülerverwaltung (UW-06):** *Unterricht → Schüler\*in* (siehe Rollen).
- **Fehlzeiten (UW-07):** *Unterricht → Mein Unterricht* als alte Liste („Mein Unterricht ASL“) mit Aktivitätsart, Zeitraum
  (Aktuelle Woche, Nächste Woche, Monat, Schuljahr) und Symbolen für Termine, Schüler\*innen (Fehlzeitenverwaltung der Klasse),
  Schülergruppen und Berichte; *Klassenbuch → Fehlzeiten* mit Umschalter *Neue Ansicht / Alte Liste*.
- **Prüfungen, Prüfungskalender, Hausaufgaben (UW-08):** Prüfungsliste mit Suche, *Alle/Meine*, Zeitraum und Spalten wie im Original;
  Prüfungskalender als Jahresraster August–Juli mit Prüfungsart, Planung, *Mein Unterricht* und Legende; Hausaufgabenliste
  (Aufgabendatum, Fälligkeitsdatum, Fach, Erstellt von, Hausaufgabe, Anhänge).
- **Klassenbuch (UW-09):** *Übersicht* je Tag (KW, „Donnerstag | 8. Oktober 2026“) mit Lehrstoff, Abwesenheiten
  („offen | entschuldigt“) und Hausaufgaben; „Scrollen um die letzten 7 Tage zu laden“. *Klassendienste* als alte Liste
  (Klasse, Art, Zeitraum; Neu, Löschen, Berichte; „Zur Zeitansicht wechseln“), *Berichte* in Abschnitten mit PDF-, Seiten- und
  Excel-Symbol. Schuljahr-Pille mit Auswahl der Schuljahre und Hinweis „Aktuelles Schuljahr: 2026/2027“; Listen und Kalender
  nehmen das gewählte Schuljahr als Zeitraum.
- **Dialoge (UW-10):** *Lehrstoff* (Klasse, Lehrkraft, Fach, Datum, Lehrstoff, Vorstunden zum Übernehmen, Lehrform, Anmerkung;
  Speichern, Übernehmen, Schließen; „Geändert am … von …“), *Abwesenheit* (Schüler\*in, Von/Bis, Beginn-/Endzeit, Grund, Text;
  Speichern, Löschen, Schließen) und *Klassenbucheintrag* (Datum, Zeit, Schüler\*innen, Klasse, Eintragskategorie, Text mit
  „Noch mögliche Zeichen“) als Fenster über den abgedunkelten Stundendetails.
- **Kopf der Stundendetails (UW-11, UW-12):** Klasse, Gruppe, Lehrkraft und Raum verlinken auf den Stundenplan
  (Hinweis „Im Stundenplan anzeigen“); Änderungen ohne Zusatzlabel („B070 → C197“, alter Wert grau durchgestrichen); Badges
  „ZUSÄTZLICHER UNTERRICHT“ und „VERANSTALTUNG“.
- **Raumbuchung am Desktop (UW-13, UW-14):** Raum-Chip mit Menü *Ersetzen*/*Löschen*, Plus für einen zusätzlichen Raum,
  Auswahlliste mit Suche, *Abteilung* und Raumarten als Pillen und Radio-Auswahl. Danach steht im Kopf „R2a → Ps1“. Eine solche
  reine Raumbuchung ist nur eine Raumänderung der Stunde: kein Vertretungstext, keine Zeile im Vertretungsplan, kein zusätzlicher
  Eintrag im eigenen Stundenplan (Rückmeldung an UntPlan als `raumbuchung` mit `unterrichtNr` und der neuen Raumliste, ohne Titel/Text).
  Raumbuchungen ohne Unterricht (*Melden & Buchen*) erscheinen nur im Raumplan.
- **Eigene Abwesenheit (UW-15):** Karten zeigen die vertretende Lehrkraft als grünes Label (Hover „HOF → BEC“); eine wegfallende
  Bereitschaft ist kein Entfall, sondern Abwesenheit der eingeteilten Lehrkraft (Karte gestrichelt, Kürzel durchgestrichen;
  im Vertretungsplan Art „Abwesenheit“).
- **Karten (UW-16, UW-17):** Ferien leicht abgerundet, keine zusätzliche „abwesend“-Leiste über dem Tag, Aufsichten ohne Trennlinie und
  ohne Aufschrift „Aufsicht“ in der Schriftgröße des obersten Kartenwerts. Hover nur auf Labels und Symbolen unten rechts – grünes
  Label „B070 → C197“ über dem geänderten Wert, nicht auf der ganzen Karte.
- **Stundenplan-Kopf fixiert:** Elementwahl, Zeitraum, *Heute* und der Tageskopf Mo–Fr bleiben beim Scrollen oben stehen (leichter Schatten).
- **Abwesende Klasse:** Die Klasse ist auf der Karte durchgestrichen, mit Label „abwesend …“ (Grund nur fürs Kollegium), die Karte ist
  grün; im Lehrerplan gestrichelt wie bei abwesender Lehrkraft. Nur ein echter Entfall bleibt Entfall.
- **Offene Raumvertretung** (Raum „???“): wie eine offene Lehrervertretung – bisheriger Raum durchgestrichen im Label.
- **Pausenaufsichten** im Legendenmenü (⋮) *Normal*, *Halbiert* (Blöcke laufen über die Pause durch, Aufsicht schmal daneben) oder
  *Ausgeblendet*; neben einer durchgängigen Veranstaltung wird die Aufsicht automatisch schmal.
- **Zusatzstunden ohne Lehrkraft:** Bei zusätzlichem Unterricht ohne Lehrkraft steht „---“ (Karte, Details, Startseite, Vertretungsplan) –
  nur bei Zusatzstunden, nicht bei Entfall oder Veranstaltungen.
- **Formatierte Tagestexte:** Liefert UntPlan zu einem Tagestext zusätzlich `textHtml`, zeigt *Heute* den formatierten Text. Erlaubt sind
  nur `b`, `i`, `u`, `br`, `p` und `span style="color:…"`; alles andere wird als Text angezeigt (Bereinigung auf dem Server, zusätzlich
  im Browser). Monitor und Vertretungsplan zeigen den Klartext.

### Schrift AvenirNextPro

UntPlanWeb bringt AvenirNextPro **nicht** mit (lizenzpflichtig) und lädt keine Schriften aus dem Internet. Die Schule legt ihre
lizenzierten Dateien in den Ordner `wwwroot/fonts/` (im Docker-Container `/app/wwwroot/fonts/`), Dateinamen beginnend mit
`AvenirNextPro` und Endung `.woff2`, `.woff`, `.otf` oder `.ttf`, z. B. `AvenirNextPro-Regular.woff2`, `AvenirNextPro-Medium.woff2`,
`AvenirNextPro-Demi.woff2`, `AvenirNextPro-Bold.woff2`, `AvenirNextPro-It.woff2`. Gewicht und Stil werden aus dem Namen erkannt
(UltraLight/Thin, Light, Regular, Medium, Demi/SemiBold, Bold, Heavy/Black, …It/Italic). `/css/schrift.css` erzeugt daraus beim Aufruf die
`@font-face`-Regeln; alternativ lassen sie sich in der Administration unter *Ansichtseinstellungen*, *Schrift* hochladen (Vorrang).
Die Oberfläche nutzt **Regular** (CSS 100–400), **Medium** (500) und **Demi** (600–900). Mit den Dateien sieht die Schrift auf allen
Geräten gleich aus. Ohne sie nutzen Geräte mit installierter Schrift (iPad, iPhone, Mac) dieselben Schnitte, alle anderen Lato.
Mit Docker z. B.:

```yaml
    volumes:
      - untplanweb-daten:/data
      - ./fonts:/app/wwwroot/fonts:ro
```

## Funktionen

Seiten (je nach Rolle):

| Bereich | Seiten |
|---|---|
| **Heute** | Startseite wie oben; die Startseite kann in der Administration auf *Übersicht* oder *Mein Stundenplan* umgestellt werden |
| **Übersicht** | Kennzahlen, Änderungen dieser und der nächsten Woche im eigenen Plan, anstehende Prüfungen und Hausaufgaben |
| **Mitteilungen** | Posteingang, Gesendet, Entwürfe, Empfängerlisten; neue Mitteilung mit Anhängen, Antworten, Weiterleiten, Drucken |
| **Stundenplan** | Mein Stundenplan, Klasse, Lehrkraft, Raum, Tag - Klassen, Tag - Lehrkräfte, Tag - Räume, Vertretungsplan (Klassenkonten: Mein Stundenplan, Weitere Stundenpläne) |
| **Unterricht** | Meine Unterrichte (Periode, Termine, Räume, CSV), Offene Stunden, Prüfungen |
| **Klassenbuch** | Übersicht, Offene Stunden, Klassenbucheinträge, Hausaufgaben, Klassendienste, Abwesenheiten, Fehlzeiten, Befreiungen, Sitzplan, Berichte |
| **Melden & Buchen** | Abwesenheit melden, Raum buchen, Prüfung eintragen, Meine Meldungen |
| **Unterricht** (Schülerverwaltung) | *Schüler\*in*: anzeigen, anlegen, bearbeiten, löschen je nach Rolle (siehe Rollen) |
| **Stammdaten** (Administration) | Klassen, Lehrkräfte, Fächer, Räume, Schüler*innen (aus UntPlan, lesend), Abwesenheitsgründe, Klassendienste, Versionen (Übertragungsverlauf) |
| **Administration** | Übersicht & Synchronisation, Nachrichten zum Tag, Freie Tage & Ferien, Import, Export, Aktive Benutzer, Rechte und Rollen, Benutzer, Zuordnungsgruppen, Rückmeldungen, Prüfungssperren, Ansichtseinstellungen, Monitore, Protokoll |

Im Einzelnen:

- **Stundenpläne** für Klassen, Lehrkräfte und Räume:
  - Zeitraster mit Beginn/Ende je Stunde und Jetzt-Linie; gleichzeitige Stunden stehen nebeneinander, Aufsichten als schmale Zeilen in den Pausen.
  - Stundenkarten in hellen Statusfarben mit Akzentbalken in der Fachfarbe aus UntPlan: Änderungen grün (geänderte Werte als grüne
    Kürzelbox), Entfall rot und durchgestrichen mit Dreieck, Prüfungen gelb mit Punkt, Veranstaltungen grün mit Plus.
  - **Vertretung ohne Lehrkraft** („+++“ in UntPlan): Änderung, bei der die bisherige Lehrkraft durchgestrichen in der grünen Plakette steht
    (kein „???“ oder „+++“); ohne eigenen Vertretungstext steht „Vertr. o. Lehrkr.“ als Text.
  - **Kopplungen**: gekoppelte Stunden mit unterschiedlichen Fächern (z. B. KR und ER) oder in unterschiedlichen Räumen sind einzelne
    Karten. Nur bei gleichem Fach **und** gleichem Raum stehen mehrere Lehrkräfte bzw. Klassen auf einer Karte – dann mit allen
    beteiligten Klassen und Lehrkräften auf der Karte und in den Details (auch im Lehrerplan der beteiligten Lehrkräfte).
  - **Lehrkraft abwesend**: Im Plan der abwesenden Lehrkraft sind Stunden, die andere übernehmen, grau gestrichelt mit dem eigenen
    Kürzel durchgestrichen in der Plakette (Hinweis „abwesend …“ über dem Tag) – nur ein echter Entfall bleibt rot.
  - **Symbole unten rechts**: Info-Symbol bei Notizen für Schüler*innen/Lehrkräfte oder Vertretungstext (Text als Hinweis), Hausaufgaben-
    Symbol in der Stunde, zu der eine Hausaufgabe fällig ist.
  - **Fachwechsel**: die ursprüngliche Stunde erscheint als Entfall, die neue Stunde als grüne Karte daneben.
  - **Veranstaltungen** als Zusatzkarten mit Klassen, teilnehmenden Lehrkräften (gekürzt „BEC, BRA, FIS +12“, vollständig in den Details)
    und Raum; Veranstaltungen mit Raum stehen auch im Raumplan und in *Tag - Räume*.
  - Ferien, Feiertage und freie Tage (auch die in der Administration angelegten) als Fläche mit Schloss; Elementwahl mit Vor/Zurück (auch Alt+←/→).
  - Stundendetails wie im Original: Kopf „Klassen | Unterricht | Fach“ und „Tag | Datum | Zeit | Raum | Lehrkraft“, Reiter
    *Klassenbuch* und *Details*.
    - *Klassenbuch*: Schülerkacheln mit Foto-Platzhalter und Statuspunkt (Alle auswählen, Auswahl löschen, abwesend, verspätet,
      Klassenbucheintrag), Lehrstoff mit Stift, *Abwesende Schüler*innen* als alte Liste (grau gestreift: Auswahl, Stift, Von,
      Beginnzeit, Bis, Endzeit, Grund, Status, Text) mit *Verlängern* (Fehlen aus der Vorstunde in diese Stunde übernehmen) und
      Symbolen „auf Tagesbeginn“/„bis Stundenende“, Hausaufgaben (Liste mit *Neue Hausaufgabe*, Fälligkeit – vorbelegt eine Woche
      später –, Bemerkung, erledigt, löschen; fällige Hausaufgaben der Stunde), Klassenbucheinträge mit „+“, Klassendienste mit
      Besen, *Ticket erstellen* (Mitteilung an Schulleitung/Administration); unten die Statusleiste „Lehrstoffeintragung vorhanden“ und
      „Abwesenheiten wurden kontrolliert“ (sonst Knöpfe *Lehrstoff eingeben*, *Abwesenheiten kontrollieren*).
    - *Details*: nur „Findet online statt“, Lehrstoff und Vertretungstext (wenn vorhanden), Hausaufgaben, *Notizen für Schüler*innen*
      und *Notizen für Lehrkräfte*; unten *Vorherige Stunde*, *Nächste Stunde*, *Prüfung erstellen* (Prüfungssperren werden beachtet)
      und *Raum buchen*. Gebuchter Raum und Prüfung stehen sofort als Änderung bzw. Prüfung (gelb) im Plan.
  - Bereitschaften, Raumbuchungen und Vormerkungen; Druck, Telefonansicht mit Tagesauswahl.
- **Tagesübersicht** (Kollegium): alle Klassen, Lehrkräfte oder Räume eines Tages auf einen Blick.
- **Vertretungsplan** als Schüler- oder Lehrerversion; die Schülerversion zeigt keine Abwesenheitsgründe, Bereitschaften oder Aufsichten.
  Aufeinanderfolgende Stunden werden zusammengefasst („3–4“).
- **Monitore:** Vertretungsplan für Info-Bildschirme über einen geheimen Link (ohne Anmeldung), mit Uhr, automatischem Bildlauf,
  einstellbarer Aktualisierung, Nachrichten in der Kopfzeile oder als Laufschrift, optional nur öffentliche Nachrichten.
- **Nachrichten zum Tag** mit Betreff, Zeitraum oder Wochentag, Reihenfolge, Zielgruppen, Anzeige auf Startseite, Monitor und Mobil-App,
  „öffentlich“ für den RSS-Feed (`/rss/nachrichten.xml`, in den Ansichtseinstellungen einschaltbar).
- **Melden & Buchen** (Lehrkräfte): Abwesenheit melden, freien Raum buchen (nur Räume „buchbar (Web)“), Prüfung eintragen. Die Meldungen gehen
  als Rückmeldungen an UntPlan; Buchungen erscheinen sofort als „vorgemerkt“.
- **Klassenbuch:**
  - **Übersicht** (erster Punkt, öffnet sich mit „Klassenbuch“): alle Unterrichte des aktuellen Schuljahres je Tag mit Lehrstoff, Abwesenheiten als Tags
    und Hausaufgaben; Scrollen lädt Vergangenheit bzw. Zukunft (bis zum Planfenster der Rolle), Filter „Lehrstoff fehlt“ und „Abwesenheiten nicht
    kontrolliert“, Kalender, Auswahl eigener Unterrichte (Klassenleitung: auch andere Lehrkräfte der Klasse), Suchleiste für die Administration.
    Eine eigene Wochenübersicht gibt es nicht mehr; alte Links führen zur Übersicht.
  - **Offene Stunden:** eigene oder alle Stunden ohne Abwesenheitskontrolle bzw. Lehrstoff (Zeitraum wählbar), *Prüfen* und *Eingeben*
    öffnen die Stundendetails, Mitteilung an die ausgewählten Lehrkräfte, Bericht.
  - Anwesenheit in den Stundendetails (alle anwesend vorbelegt, abwesend/verspätet). Dafür überträgt UntPlan die Schülerliste.
  - **Abwesenheiten:** neu anlegen (mehrere Tage/Stunden, Grund), bearbeiten, löschen, zusammenfassen, entschuldigen, zuletzt verwendete
    Texte; Filter nach Zeitraum, Klasse, Grund und Status, CSV; Reiter *Meine Abwesenheiten*.
  - **Fehlzeiten:** Summen je Schüler (Stunden, Tage, entschuldigt, unentschuldigt, offen, Verspätungen), ganze Fehltage in einem Schritt.
  - **Klassendienste:** Dienste (z. B. Klassenordner, Tafeldienst) je Schüler und Zeitraum, Wochenansicht, automatische Verteilung.
  - **Befreiungen:** Schüler*innen von einem Fach befreien; Befreite sind in den Stundendetails markiert.
  - **Sitzplan** je Klasse (Raster, Schüler per Auswahl setzen).
  - **Klassenbucheinträge**, **Hausaufgaben** wie bisher; Klassenkonten zusätzlich mit Reiter *Lehrstoff*.
  - **Berichte:** 18 Berichte in Gruppen (Fehlzeiten, Abwesenheiten je Schüler/Klasse/Grund, Entschuldigungsschreiben, Lehrstoff,
    Hausaufgaben, Klassenbucheinträge, offene Stunden, Klassendienste, Befreiungen …) – Vorschau, Druck und CSV.
- **Prüfungen:** Klausuren aus UntPlan und in UntPlanWeb vorgemerkte Prüfungen, Filter nach Zeitraum, Klasse und Lehrkraft, CSV.
- **Mitteilungen** zwischen Kollegium, Schulleitung und Klassen (Gruppen, Klassen, einzelne Benutzer, eigene Empfängerlisten),
  Entwürfe und Anhänge (bis 5 Dateien à 10 MB).
- **Profil:** Name, E-Mail, Sprache, Benachrichtigungen, Passwort (Regeln aus *Rechte und Rollen*), Kalenderabo (iCal).
- **Konto wechseln:** mehrere Konten auf einem Gerät merken und ohne neue Anmeldung wechseln (Gerätecookie, 30 Tage).
- **Administration:** Verbindung mit UntPlan (Schul-ID, API-Schlüssel), Paket-Upload, Benutzer (auch automatisch aus den Stammdaten,
  CSV-Import mit Vorschau, Sammelaktionen Sperren/Entsperren/Löschen/E-Mail übernehmen/Inaktive sperren, Bericht), Freie Tage,
  Export (CSV), Aktive Benutzer, Passwortregeln, Zuordnung der Schulleitung, Prüfungssperren, Ansichtseinstellungen (Startseite, RSS),
  Rückmeldungen, Nachrichten zum Tag, Monitore, Protokoll.
- **Mobil-App:** [UntPlanMobile](../mobile/README.md) bringt Stundenplan, Klassenbuch und Mitteilungen als installierbare
  App aufs Telefon. Sie läuft als eigener Container (Port 8081) und holt ihre Daten über die JSON-API von UntPlanWeb.

| Mein Stundenplan | Übersicht | Lehrerplan |
|---|---|---|
| ![Stundenplan](docs/bilder/stundenplan.png) | ![Übersicht](docs/bilder/uebersicht.png) | ![Lehrerplan](docs/bilder/lehrerplan.png) |

| Vertretungsplan | Tag - Räume | Abwesenheiten |
|---|---|---|
| ![Vertretungsplan](docs/bilder/vertretungsplan.png) | ![Tag - Räume](docs/bilder/tagesuebersicht.png) | ![Abwesenheiten](docs/bilder/abwesenheiten.png) |

| Administration: Benutzer |
|---|
| ![Administration](docs/bilder/administration.png) |

### Schulbetrieb simulieren (Administration)

Unter **Administration → Schulbetrieb simulieren** lässt sich ein realistischer Schulbetrieb einschalten (Standard: aus), um mit UntPlanWeb wie im Alltag zu arbeiten.
Simulierte Lehrkräfte, Klassenleitungen und Erziehungsberechtigte tragen im Hintergrund ein:

- **Klassenbuch:** Abwesenheitskontrolle in 80 % der Stunden zu Beginn (sonst später am Tag bzw. beim Nachpflegen), Lehrstoff in 70 % zu Beginn der Stunde, in 5 % im Voraus, sonst nach der Stunde bis abends bzw. später; Hausaufgaben selten und eher in den Hauptfächern, in der Berufsschule (Teilzeit) nie, gelegentlich Klassenbucheinträge. In jeder Vertretungsstunde (aus dem Vertretungsplan des Desktop-Programms, auch bei gekoppelten Lehrkräften) trägt die Vertretungslehrkraft Vertretungsstoff ein (Aufgaben der Fachlehrkraft, Teams, Arbeitsblatt, Stillarbeit), bei einem Fachwechsel „Vertretung im Fach …“ mit Stoff dieses Fachs; die Reihe der Lerngruppe rückt dabei nicht weiter. Selten kommen kurze Lernkontrollen als Lehrstoff hinzu (Vokabeltest, schriftliche Übung). Jede Lehrkraft schreibt den Lehrstoff in einem eigenen, gleichbleibenden Stil: als Stichwort, knapp, normal oder ausführlich (mit Einstieg, Material und Ergebnissicherung), mit oder ohne Seitenangaben und mit oder ohne Abkürzungen wie „AB“, „Wdh.“ und „HA-Kontrolle“; gelegentlich ersetzen ein Exkurs, ein Film oder die Vorbereitung einer Exkursion die Stunde der Reihe. Die Unterrichtsform steht nie als eigener Zusatz im Lehrstoff. Werden Stunden eines Blocks getrennt dargestellt (z. B. Vertretung oder Änderung nur in einer Stunde), erhält jede Karte eine eigene Abwesenheitskontrolle und einen eigenen Lehrstoff. IT-Fächer bleiben auf Grundlagenniveau (Hardware, Betriebssystem und Dateiverwaltung, Office und Tabellenkalkulation, einfache Programmierung, Datenschutz, Medienkompetenz). Der Lehrstoff folgt fortlaufenden Unterrichtsreihen je Fach und Stufe (Sek I, Oberstufe, Bildungsgänge des Berufskollegs mit Lernfeldern) über das ganze Schuljahr, mit Einstieg, Wiederholung nach den Ferien sowie Wiederholung, Prüfung und Rückgabe zu den Prüfungsterminen. Die Fächer werden über Kürzel und Langnamen zugeordnet (z. B. „F“ als Fotografie oder Französisch); Bereitschaften, Besprechungen, Sprechstunden und ähnliche Einträge erhalten keinen Lehrstoff.
- **Abwesenheiten:** Schüler*innen sind meist über mehrere Tage krank (an allgemeinen Schulen fehlen im Schnitt 5 bis 8 % je Tag, in Vollzeit-Bildungsgängen und Ausbildungsvorbereitung des Berufskollegs 10 bis 15 %, in der Berufsschule weniger; im Winter sowie montags, freitags und vor Ferien mehr, gelegentlich eine Grippewelle in einer Klasse; alle Quoten stehen gebündelt in `Fehlquoten`). Wer ganztägig krank ist, wird von der Lehrkraft der ersten kontrollierten Stunde meist gleich bis Tagesende als abwesend erfasst, sodass auch spätere, nicht kontrollierte Stunden die Abwesenheit zeigen; einzelne Stunden fehlen wegen Arztterminen, Verspätungen gibt es nur in der 1. bis 3. Stunde: Zu Stundenbeginn steht die Schülerin bzw. der Schüler als fehlend im Klassenbuch und wird beim Eintreffen (5 bis 30 Minuten nach Beginn) über „anwesend ab jetzt“ zur Verspätung. Ein Teil der Krankheiten wird gemeldet (E-Mail oder Anruf der Eltern, Elternportal, Volljährige selbst, Ausbildungsbetrieb), im Voraus, am Morgen, im Lauf des Tages oder erst Tage später: Die Klassenleitung legt dann den Zeitraum an und entschuldigt sofort, die Lehrkräfte übernehmen die Meldung in ihrer Kontrolle.
- **Entschuldigungen:** Die Klassenleitungen entschuldigen unregelmäßig mit einigen Tagen Verzug, mit Begründung und Nachweis; manches bleibt offen oder unentschuldigt.
- **Krankmeldungen:** Lehrkräfte melden sich bei der Verteilerliste „Vertretung“ im Mitteilungsmodul krank, schreiben meist kurz (ein bis drei Sätze) aus einer zum Grund passenden Vorlage (krankes Kind ohne eigene Genesung oder Krankschreibung, Termin ohne Krankschreibung, Operation bzw. Reha als längere Abwesenheit), nennen die Klassen in der Regel nicht (die Vertretungsplanung sieht sie im Plan), nur selten mit Zweck (Aufgaben für eine Klasse, Aufsicht einer Klausur, Berufsschulklasse früher in den Betrieb), und verweisen manchmal auf Aufgaben in Teams (am Berufskolleg überwiegend Teams, Moodle oder LOGINEO, in Lernfeldern und IT- bzw. Fachunterricht auf Projekt oder Lernsituation, Buchseiten nur selten in allgemeinbildenden Fächern; oft auch gar kein Hinweis). Der Krankheitsverlauf je Lehrkraft bleibt stimmig: Kurz nach einem Ausfall beginnt nur selten ein neuer, dann meist als Rückfall mit gleichem Grund oder als Kontrolltermin nach längerem Ausfall, ganz selten ein anderer Grund mit Bezug auf die vorherige Abwesenheit. Jede Lehrkraft schreibt in einem festen Ton (knapp, locker, sachlich, förmlich oder ausführlich) mit eigener Anrede, Grußformel und Signatur; Gründe sind unter anderem Erkältung, Fieber, Infekt, Magen-Darm, Migräne, Rücken, Corona, krankes Kind, Kita, Pflegefall, Unfall, Dienstunfall, Operation, Reha, Arzt- und Facharzttermine, dazu Teilausfälle (Zahnarzt-Notfall, erst ab der 3. Stunde; Kind abholen, ab Mittag nicht mehr da), Verlängerungen, nachgereichte Bescheinigungen, Zwischenstände und Gesundmeldungen, auch am Wochenende (vor allem Sonntagnachmittag und abends für Montag, gelegentlich Samstag) und am letzten Ferientag für den ersten Schultag; je Schultag kommen gleichmäßig, aber natürlich schwankend neue Krankmeldungen hinzu (mit der Größe des Kollegiums: bei rund 20 Lehrkräften meist eine bis zwei, bei 130 drei bis sechs; montags, nach Ferien und im Winter mehr, freitags weniger; Regler „Krankmeldungen der Lehrkräfte“), meist nachmittags oder abends, manchmal nachts oder früh morgens. Verlängerungen, Nachträge, Zwischenstände und Gesundmeldungen kommen nur, wenn die Krankmeldung zu diesem Ausfall tatsächlich verschickt wurde (auch nach Neustart, längerer Pause, Start mitten im Schuljahr oder geänderten Reglern); verwaiste Meldungen älterer Versionen entfernt das Nachbessern. Ausfälle beginnen und enden nur an Tagen, an denen die Lehrkraft laut Stundenplan Unterricht bzw. eine Aufsicht hat (Teilzeitkräfte mit freien Tagen); ohne eine einzige betroffene Stunde laut aktuellem Plan gibt es keine Meldung, und „wieder da“ nennt den nächsten Tag mit Unterricht. Das genannte Enddatum ist immer der letzte Ausfalltag (meist „bis einschließlich …“, gelegentlich „ab … bin ich voraussichtlich wieder da“ mit dem nächsten Schultag); Meldungen kommen überwiegend am Vortag zwischen 11:00 und 20:30 Uhr, früh morgens nur in akuten Fällen. Bereits in der Vertretungsplanung eingetragene Abwesenheiten von Lehrkräften erhalten passende Meldungen: ohne Grund bzw. bei Krankheit eine Krankmeldung, bei Fortbildung, Exkursion, Klassenfahrt, Kammerprüfung oder Praktikumsbesuch eine Anfrage, bei Urlaub, Konferenz und Ähnlichem nichts; gesendet wird vor Beginn, aber nie vor dem Zeitpunkt, zu dem die Abwesenheit hier bekannt wurde (keine rückdatierten Meldungen), die Betroffen-Liste nennt die Stunden laut aktuellem Plan einschließlich vertretener und entfallender, eine Verlängerung des Eintrags ergibt eine Verlängerungsmeldung, ein gelöschter Eintrag keine weiteren Meldungen, und simulierte Ausfälle derselben Lehrkraft doppeln den Zeitraum nicht. Die Absenz in der Vertretungsplanung tragen Sie selbst ein; kranke Lehrkräfte tragen aber nichts ein, bei Vertretungen trägt die Vertretungslehrkraft ein.
- **Klassenleitungen bearbeiten Abwesenheiten:** Jede Klassenleitung hat einen festen Rhythmus: die meisten täglich (morgens vor dem Unterricht, in der großen Pause oder nachmittags), andere zwei- bis dreimal je Woche, wenige sammeln bis Freitag; gelegentlich fällt ein Durchgang aus, bei Krankheit übernimmt die eingetragene Stellvertretung. Bei jedem Durchgang werden alle offenen simulierten Abwesenheiten der Klasse bearbeitet, für die eine Entschuldigung vorliegt (meist nach null bis zwei Schultagen, Bahn bzw. Bus sofort, bei längerer Krankheit schon während der Krankheit), Unentschuldigtes nach Ablauf der Frist (drei bis vier Schultage, Volljährige am Berufskolleg drei). Älter als drei Schultage sind kaum noch Abwesenheiten offen; das Nachbessern arbeitet Rückstände ab. Einträge anderer Benutzer bleiben unverändert, Regler „Entschuldigungen“ und „Verzug“ wirken weiter.
- **Stimmigkeit über Wochen:** Kurze Erkrankungen (Lehrkräfte und Schüler*innen) enden vor den Ferien, nur Operation und Reha laufen weiter; ein Rückfall bzw. Kontrolltermin folgt nur kurz nach dem letzten Ausfall (nicht über die Ferien hinweg); „komme später“ nur bei Unterricht in den ersten Stunden; Operation und Reha werden als geplante längere Abwesenheit angekündigt. Höchstens eine Anfrage je Lehrkraft und Tag. Lehrstoff ist nie abgeschnitten, die erste Stunde nach den Ferien ist nicht überall eine reine Wiederholung. Vermerke passen zu Fach und Bildungsgang (Sportzeug nur im Sport, Taschenrechner in Mathematik und Naturwissenschaften, keine fehlenden Hausaufgaben in der Berufsschule, Gespräche bei Volljährigen mit ihnen selbst bzw. in der Berufsschule mit dem Ausbildungsbetrieb), Volljährige und Auszubildende entschuldigen Verspätungen selbst. Prüfungen, die vor dem Start hätten eingetragen werden müssen, kommen verteilt auf die ersten Tage nachmittags bzw. abends.
- **Anfragen an die Vertretungsplanung:** Lehrkräfte schicken der Verteilerliste „Vertretung“ gelegentlich weitere Anliegen, meist Tage bis Wochen im Voraus und im eigenen Ton: Exkursion bzw. Unterrichtsgang oder Betriebsbesichtigung (mit Bitte um Vertretung der übrigen Stunden), Fortbildung bzw. Dienstreise, Klassen- oder Studienfahrt, Konferenz am Nachmittag, Arzttermin mit Bitte um Freistellung, Stundentausch mit einer Kollegin bzw. einem Kollegen (beide Stunden konkret), Raumanfrage für Präsentationen, Tausch einer Prüfungsaufsicht (nur bei echter Aufsicht), Projekt- oder Sporttag, Zeiten für den Elternsprechtag; am Berufskolleg zusätzlich Prüfungsausschuss der Kammer (vor allem im Frühjahr) und Betriebs- bzw. Praktikumsbesuche. Die Betroffen-Liste nennt nur Stunden, die die Lehrkraft an dem Tag tatsächlich hat. Menge mit der Größe des Kollegiums (rund 2 je Woche bei 20 Lehrkräften, 5 bis 6 bei 130; vor Ferien mehr Exkursionen), eigener Bereich und Regler „Anfragen an die Vertretungsplanung“. Es sind nur Mitteilungen; Absenzen oder Änderungen tragen Sie selbst ein.
- **Prüfungen:** je Klasse und Prüfungsfach eine Klassenarbeit (Sekundarstufe I) bzw. Klausur (Oberstufe EF, Q1, Q2) im Halbjahr, höchstens eine je Tag und zwei je Woche, einige Wochen im Voraus, gehäuft in den Wochen vor den Ferien und vor dem Halbjahresende, nicht mehr in den letzten Tagen vor der Zeugniskonferenz. Seltene Tests (eine Stunde eines Blocks oder Teil einer Stunde) zählen nicht zur einen Prüfung je Fach und Halbjahr. Prüfung, Wiederholung davor und Rückgabe erscheinen im Lehrstoff nur, wenn die Prüfung im Prüfungsmodul tatsächlich besteht (gelöschte oder nie eingetragene Prüfungen ergeben normalen Stoff, verlegte Prüfungen erscheinen am neuen Termin). Bei einem einstellbaren Anteil (Vorbelegung 30 % in der Oberstufe, in der Sek I ein Drittel davon) legt die Lehrkraft einen eigenen freien Prüfungsraum fest. Die Prüfungsfächer legt die Administration getrennt für die Sek I und für Sek II und Berufskolleg fest (Vorbelegung Sek I: Deutsch, Mathematik, Englisch und zweite Fremdsprache; Sek II und Berufskolleg: alle Unterrichtsfächer einschließlich der allgemeinen und beruflichen Fächer des Berufskollegs, außer Sport, Religion, Kunst, Musik, Klassenleitung, Förderung und Nicht-Unterricht).
- **Lehreraktionen:** gelegentliche Raumänderungen über die Stundendetails (Computerraum, Fachraum, andere Turnhalle, anderer Raum derselben Art bzw. zusätzlicher Raum für Gruppenarbeit), nur mit freien buchbaren Räumen und ein bis zwei Tage bzw. wenige Stunden vorher; Lehrstoff mancher Lehrkräfte schon am Vorabend; Hinweise an die Klasse (Material mitbringen).
- **Sprechtag:** Einladungen der Lehrkräfte und Buchungen der Erziehungsberechtigten in den Anmeldephasen veröffentlichter Sprechtage; gelegentlich sagen Eltern einen gebuchten Termin mit Grund ab und buchen in der freien Anmeldephase teils neu.
- **Antworten auf Mitteilungen:** Schreiben Sie einer simulierten Lehrkraft (z. B. Rückfrage zur Krankmeldung), antwortet sie nach einer realistischen Verzögerung kurz mit „AW: …“ (tagsüber nach Minuten bis Stunden, abends bzw. nachts erst am nächsten Morgen), passend zur Frage: Aufgaben, voraussichtliche Rückkehr, Klausur, Vertretung, sonst eine Bestätigung. Etwa jede zehnte Mitteilung bleibt unbeantwortet, Mitteilungen ohne Antwortmöglichkeit nie.
- **Klassentermine:** Je Schuljahr fest geplant (Startwert): eine Exkursion je Klasse (Oberstufe und Vollzeit-Bildungsgänge teils zwei), Klassenfahrt in Jahrgang 6 und 8, Studienfahrt in der Q1, Betriebspraktikum in Jahrgang 9 (drei Wochen), Praktikumsphase in Berufsfachschule und Ausbildungsvorbereitung, schulweit Wandertag (Sek I), Sportfest und drei Projekttage vor den Sommerferien, dazu gelegentliche Unterrichtsgänge in passenden Fächern. An Fahrt-, Exkursions-, Wandertags- und Praktikumstagen steht der Termin als Lehrstoff im Klassenbuch, die Klasse als abwesend mit Grund Schulveranstaltung bzw. Praktikum (zählt nicht als Fehlzeit), es gibt keine Prüfungen und keine Vermerke; Berufsschulklassen haben keine dieser Termine. Die Textbausteine (Ziele, Orte, Vermerke zu verschobenen Klassenarbeiten, Nachschreibterminen und Abmeldungen, Notizen zu defekter Technik) stehen in `Dienste/Simulation/texte.json`.

**Berufskolleg (NRW):** Die Simulation erkennt den Bildungsgang am Klassennamen bzw. an den Fächern (Berufsschule mit Fachklassen wie ITA25, Ausbildungsvorbereitung, Berufsfachschule, Fachoberschule 11 bis 13, Berufliches Gymnasium, Fachschule z. B. Sozialpädagogik inkl. praxisintegriert, sonst allgemein). Vollzeit-Bildungsgänge haben mehr Fehlzeiten als Teilzeit; in der Berufsschule fehlen Auszubildende gelegentlich aus betrieblichen Gründen, entschuldigen über den Ausbildungsbetrieb bzw. als Volljährige selbst (bei längerer Krankheit mit Arbeitsunfähigkeitsbescheinigung), Verspätungen entstehen oft durch Bus und Bahn, und am Tag der schriftlichen Kammerprüfung (Abschlussprüfung Teil 1 im 2. Jahr, Teil 2 im 3. Jahr, aus dem Jahrgang im Klassennamen) ist die Klasse freigestellt. Berufliche Fächer in Berufsschule und Fachschule führen Lernfeld und Lernsituation im Lehrstoff („LF 3, LS 3.2: …“) mit Präsentation am Ende der Lernsituation und gelegentlichen Projektphasen; die Fachoberschule 12 und 13 schreibt im Frühjahr Abschlussprüfungen in Deutsch, Mathematik und Englisch. Krankmeldungen verweisen auch auf Moodle bzw. LOGINEO und bei Berufsschulklassen gegebenenfalls auf die Betriebe; der Sprechtag läuft in der Berufsschule über die Ausbildungsbetriebe, in den übrigen Bildungsgängen nur für Minderjährige und mit wenigen Buchungen.

Die Seite ist in Abschnitte gegliedert (Simulation, Bereiche, Personen, Prüfungen, Räume, Krankmeldungen, Intensität; darunter getrennt die Wartung), Mehrfachauswahlen sind kompakte Dropdowns mit Suche, Gruppen und „Alle“/„Keine“, der Speichern-Knopf steht fest am unteren Rand. Die einklappbare Karte **Intensität** stellt mit Schiebereglern (Standardwert markiert, „Standard wiederherstellen“) Fehlquote, Verspätungen, vorab gemeldete Krankheiten, Entschuldigungen und deren Verzug, Krankmeldungen der Lehrkräfte und den Anteil längerer Ausfälle, Anfragen an die Vertretungsplanung, Abwesenheitskontrolle und Lehrstoff zu Stundenbeginn bzw. im Voraus, vergessene Einträge, Hausaufgaben, Klassenbucheinträge, Ausführlichkeit des Lehrstoffs, Raumänderungen, Tests und Sprechtagsbuchungen ein (Faktoren 0 bis 300 %, Anteile 0 bis 100 %), dazu Grippewellen ein oder aus. Die Werte gelten sofort für neue Ereignisse und das Nachpflegen; das Nachbessern ändert vorhandene Daten nicht wegen der Intensität.

Auf der Seite lassen sich außerdem die erlaubten Prüfungsräume (leer = Automatik nach Raumart und Größe) und die von simulierten Buchungen ausgeschlossenen Räume (z. B. Aula, Lehrerzimmer, Verwaltung) festlegen; ausgeschlossene Räume werden nie gebucht und nie Prüfungsraum. Ausgenommene Lehrkräfte (Standard: die Konten der Schulleitung und Administration) bleiben unberührt. Alle Einträge stammen von eigenen, gesperrten Konten, die in keiner Liste erscheinen; **Simulationsdaten entfernen** löscht sie vollständig. Nach einem Neustart holt die Simulation nach (höchstens 14 Tage), ohne doppelt einzutragen. Für längere Zeiträume gibt es **Vergangenheit nachpflegen** (Standard: Schuljahresbeginn bis gestern): Als Hintergrundauftrag mit Fortschrittsanzeige tragen die Lehrkräfte fehlende Abwesenheitskontrollen, Lehrstoff und Klassenbucheinträge gesammelt nach (Freitagnachmittag, Wochenende), die Klassenleitungen entschuldigen; ausgenommene und abwesende Lehrkräfte nie, eigene Einträge anderer Benutzer bleiben unverändert, mehrfaches Nachpflegen trägt nichts doppelt ein. **Simulationsdaten nachbessern** (Zeitraum wählbar, Standard: ganzes Schuljahr) bringt vorhandene simulierte Daten als Hintergrundauftrag auf die aktuellen Regeln und Einstellungen (ausgenommene Lehrkräfte, ausgeschlossene Räume, Prüfungsfächer und Prüfungsräume, Vertretungsstoff, keine Hausaufgaben in der Berufsschule) und zeigt am Ende, wie viele Einträge geprüft, korrigiert und entfernt wurden. Es ändert nur simulierte Einträge; bereits an das Desktop-Programm übertragene Meldungen werden über den regulären Weg (Löschung, Verlegung, Raumänderung) korrigiert. Außerdem ergänzt es fehlende Kontrollen und fehlenden Lehrstoff getrennt dargestellter Einzelstunden eines Blocks und bringt älteren Lehrstoff in den Stil der jeweiligen Lehrkraft. Ein zweiter Lauf ändert nichts. Beide Aufträge arbeiten Tag für Tag mit Fortschrittsbalken (bearbeitete Tage, aktueller Tag, Zähler), lassen sich nach dem aktuellen Tag abbrechen (bereits bearbeitete Tage bleiben), laufen nacheinander (der zweite zeigt „Wartet auf …“) und blockieren den minütlichen Simulationslauf nicht; Fehler erscheinen als Meldung, und nach einem Neustart des Servers steht ein unterbrochener Auftrag als abgebrochen da.

In den Stundendetails zeigt die Karte „Schüler\*innen im Unterricht“ auch Abwesenheiten aus einem Zeitraum, für die in dieser Stunde noch keine Zeile besteht (später hinzugekommene, verlegte oder vertretene Stunden); bereits kontrollierte Stunden bleiben unverändert.

### Weitere Endpunkte der App-Schnittstelle

Zusätzlich zu Plan, Vertretungen, Klassenbuch und Mitteilungen (alle unter `/api/app`, Anmeldung per Sitzungscookie):

| Aufruf | Zweck |
|---|---|
| `GET /api/app/unterricht?lehrer=&klasse=` | Unterrichte der gültigen Periode (Kollegium) |
| `GET /api/app/pruefungen?von=&bis=&klasse=&lehrer=` | Prüfungen (Klassenkonten: nur eigene Klasse) |
| `GET /api/app/termine` | „Meine Termine“: eigene Veranstaltungen, Sondereinsätze und Prüfungen bis zum Schuljahresende (`bis`) |
| `GET /api/app/hausaufgaben?von=&bis=&klasse=&lehrer=` | Hausaufgaben nach Fälligkeit |
| `GET /api/app/klassenbucheintraege?von=&bis=&klasse=&art=` | Vermerke über alle oder eine Klasse |
| `GET /api/app/abwesenheiten?von=&bis=&klasse=&status=` | Schülerabwesenheiten, Stunden eines Tages zusammengefasst |
| `POST/PUT /api/app/abwesenheiten`, `POST …/loeschen`, `POST …/zusammenfassen`, `GET …/texte` | Abwesenheiten anlegen, ändern, löschen, zusammenfassen, letzte Texte |
| `GET /api/app/berichte/fehlzeiten?klasse=&von=&bis=&format=csv` | Fehlzeitenbericht (JSON oder CSV) |
| `GET /api/app/berichte/lehrstoff?klasse=&von=&bis=&format=csv` | Lehrstoffbericht (JSON oder CSV) |
| `GET /api/app/berichte/liste`, `GET /api/app/berichte/erstellen/{art}?…&format=csv` | alle Berichtsarten, Bericht erstellen |
| `GET /api/app/klassenbuch/offen?tage=` | eigene Stunden ohne Lehrstoff (Standard 14 Tage) |
| `GET/POST /api/app/klassenbuch/hausaufgabenliste`, `PUT/DELETE …/{id}` | Hausaufgaben einer Stunde (Text, Fälligkeit, Bemerkung, erledigt) und die in der Stunde fälligen |
| `POST /api/app/klassenbuch/abwesenheit/verlaengern` | Abwesenheiten aus der Vorstunde bis Stundenende bzw. bis zum Tagesbeginn verlängern |
| `GET /api/app/start` | Daten der Startseite *Heute* (Nachrichten mit `textHtml`, nächster Unterricht) |
| `GET/POST /api/app/schueler`, `PUT/DELETE …/{id}` | Schülerverwaltung (Rechte siehe Rollen) |
| `POST /api/app/meldungen/raumaenderung` | Raum einer Stunde ersetzen, löschen oder zusätzlichen Raum buchen (`raeume` = neue Raumliste) |
| `GET /api/app/klassenbuch/uebersicht?bis=&tage=&klasse=&lehrer=` | Klassenbuch-Übersicht je Tag |
| `GET /api/app/klassenbuch/lehrstoff/vorstunden?datum=&stunde=&unterricht=` | Lehrstoff der letzten Stunden (Dialog *Lehrstoff*) |
| `GET /css/schrift.css` | `@font-face` für AvenirNextPro aus `wwwroot/fonts` (leer ohne Dateien) |
| `GET /api/app/klassenbuch/stunden?von=&bis=&lehrer=&klasse=` | offene Stunden (Abwesenheitskontrolle/Lehrstoff) |
| `PUT /api/app/klassenbuch/online` | Stunde „findet online statt“ |
| `GET /api/app/abwesenheitsgruende` | Abwesenheitsgründe |
| `GET/POST /api/app/klassendienste`, `POST …/woche`, `POST …/automatisch`, `PUT/DELETE …/{id}` | Klassendienste |
| `GET/POST /api/app/befreiungen`, `PUT/DELETE …/{id}`, `GET /api/app/klassenbuch/befreit` | Befreiungen |
| `GET/PUT /api/app/sitzplan/{klasse}` | Sitzplan |
| `POST /api/app/mitteilungen/entwurf`, `POST …/{id}/senden`, `…/listen`, `…/{id}/anhaenge`, `GET /api/app/mitteilungen/anhang/{id}` | Entwürfe, Empfängerlisten, Anhänge |
| `GET /api/app/konten`, `POST …/{id}/wechseln`, `DELETE …/{id}` | gemerkte Konten auf diesem Gerät |
| `GET /api/app/stammdaten/{art}` | Stammdaten lesend (Administration) |
| `/api/app/admin/gruende`, `…/dienstarten`, `…/freietage`, `…/einstellungen/{bereich}`, `…/benutzer/aktion`, `…/import/pruefen`, `…/import/uebernehmen` | Verwaltung (Administration) |
| `GET /rss/nachrichten.xml` | öffentliche Nachrichten zum Tag als RSS (wenn eingeschaltet) |

### Buchungsmodul (Menü „Buchen“)

Räume, mobile Ressourcen und Aktivitäten buchen – einmalig oder periodisch (Zeitraum, Wiederholung jede/jede 2./… Woche bzw. täglich,
Wochentage, Stunden oder Uhrzeit; unterrichtsfreie Tage werden übersprungen). Mehrere Termine bilden eine Serie (`serie`), die einzeln oder
gesamt (kommende Termine) storniert werden kann. Die Konfliktprüfung auf dem Server berücksichtigt Unterricht laut Plan, Klausuren, Termine
mit Raum, Raumsperren, Vormerkungen und andere Buchungen; bei Ressourcen die Anzahl. „Maximale Belegung %“ zeigt auch Räume, die an höchstens
so vielen Terminen belegt sind – für diese Termine wird ein anderer Raum gewählt. Lehrkräfte, Schulleitung und Administration buchen; die
Administration sieht alle Buchungen, storniert jede und pflegt Ressourcenarten, Ressourcen (fest in einem Raum oder mobil mit Anzahl) und
Raumdaten (Kapazität, Gebäude, Abteilung, Raumgruppe; Raumart und „buchbar“ kommen aus UntPlan). Unter *Unterricht → Neuer Unterricht*
wird Unterricht angelegt, dessen Stunden als *Zusätzliche Stunden* gebucht werden.

| Aufruf (`/api/app/buchen…`) | Zweck |
|---|---|
| `GET /optionen` | Räume mit Stammdaten und festen Ressourcen, Ressourcenarten, Ressourcen, Auswahllisten, Zeitraster |
| `POST /termine` `{ wiederholung, datum \| von, bis, wochentage, stundeVon, stundeBis \| beginn, ende }` | Einzeltermine eines Zeitbereichs |
| `POST /suche/raeume`, `POST /suche/ressourcen` `{ zeit, kriterien }` | freie Räume bzw. Ressourcen; je Termin die freien Räume (`freieRaeume`), je Raum `belegt` (Terminindizes) und `prozent` |
| `POST /hinweise` | Lehrkraft bzw. Klasse hat zur gleichen Zeit schon Unterricht/Aktivität (kein Hindernis) |
| `POST /` `{ art, termine: [{ datum, stundeVon, stundeBis, raum }], ressourcen: [{ id, menge }], klassen, lehrer, fach, titel, text, benachrichtigen, unterrichtId, beginn, ende }` | speichern (`art`: raum, ressource, aktivitaet, unterricht); belegt → HTTP 400 mit allen Konflikten |
| `GET /liste?von=&bis=&alle=`, `GET /{id}`, `DELETE /{id}?serie=true` | Meine Buchungen (alle: nur Administration), Storno |
| `GET /raumuebersicht?datum=&tage=&raumart=&gebaeude=&abteilung=&raumgruppe=&kapazitaet=&ressourcenarten=` | Belegung der buchbaren Räume je Stunde (`art`: unterricht, klausur, termin, buchung, vorgemerkt, gesperrt) |
| `GET /ressourcenuebersicht?datum=&arten=1,2` | Woche – Ressourcen |
| `GET/POST /unterricht`, `DELETE /unterricht/{id}` | in UntPlanWeb angelegter Unterricht |
| `/ressourcenarten`, `/ressourcen` (GET, POST, PUT/DELETE `/{id}`), `PUT /raumdaten/{raum}` | Verwaltung (Administration) |

In den Plänen (Web, `GET /api/app/plan`, `/tag`, `/heute`, `/start` für PWA und iOS) erscheinen Buchungen als zusätzliche Karte ohne
Vertretung: Raumbuchung und zusätzliche Stunde mit `status: "buchung"`, `art: "Raumbuchung"` bzw. `"Raumbuchung (Zusätzlicher Unterricht)"`,
Aktivität mit `status: "veranstaltung"`, `art: "Veranstaltung (Aktivität)"`; `text` = Titel, dazu `fach`, `klassen`, `lehrer`, `raeume`,
`unterricht` und `vertretung` sind `null`. Reine Ressourcenbuchungen erscheinen nur in den Buchungslisten. Nie entsteht ein Vertretungstext
oder Vertretungsstatus. An UntPlan gehen Raumbuchungen, Aktivitäten und zusätzliche Stunden über die bestehende Rückmeldungs-Schnittstelle
als Typ `raumbuchung` (Id `buchung-{Nummer}`, mit `fach` bei Aktivitäten); nach dem Quittieren gelten sie als übertragen und werden nicht
doppelt angezeigt, sobald UntPlan sie im Paket zurückliefert.

## Installation mit Docker

Voraussetzung: ein Server oder NAS mit Docker (Linux, amd64 oder arm64). Standardmäßig liegt die Datenbank (SQLite) im Container-Volume, ein eigener Datenbankserver ist nicht nötig.
Für größere bzw. produktive Installationen kann stattdessen MariaDB oder MySQL verwendet werden (siehe [Installation mit MariaDB/MySQL](#installation-mit-mariadbmysql)).

```bash
mkdir untplanweb && cd untplanweb
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/docker-compose.yml
docker compose up -d
```

Dann im Browser `http://<server>:8080` öffnen. Der Einrichtungsassistent legt die Schule und das Administrationskonto an und zeigt
**Schul-ID** und **API-Schlüssel** für UntPlan an.

**Mit HTTPS** (empfohlen, automatisches Let's-Encrypt-Zertifikat über Caddy). Voraussetzung: ein DNS-Name, der auf den Server zeigt, und die Ports 80 und 443:

```bash
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/docker-compose.https.yml
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/Caddyfile
UNTPLANWEB_DOMAIN=plan.meine-schule.de docker compose -f docker-compose.https.yml up -d
```

**Ausprobieren mit Beispieldaten:**

```bash
docker run --rm -p 8080:8080 -e UNTPLANWEB_DEMO=1 -e UNTPLANWEB_ADMIN_PASSWORT=admin12345 ghcr.io/florians25/untplanweb
```

Anmeldung als `admin` / `admin12345`. Die Beispielwoche wird automatisch auf die aktuelle Woche verschoben.

**Selbst bauen** (Wurzel des UntPlan-Repositorys): `docker build -f web/Dockerfile -t untplanweb .`

### Einstellungen (Umgebungsvariablen)

| Variable | Bedeutung | Standard |
|---|---|---|
| `UNTPLANWEB_DATEN` | Datenordner (Datenbank, Schlüssel) | `/data` |
| `UNTPLANWEB_ZEITZONE` | Zeitzone der Schule | `Europe/Berlin` |
| `UNTPLANWEB_ADMIN_PASSWORT` | legt beim ersten Start den Benutzer `admin` an (statt Assistent) | – |
| `UNTPLANWEB_SCHUL_ID` | feste Schul-ID | aus dem Schulnamen |
| `UNTPLANWEB_API_SCHLUESSEL` | fester API-Schlüssel für UntPlan | wird erzeugt |
| `UNTPLANWEB_DEMO` | `1` = Beispieldaten laden, solange noch keine Daten vorhanden sind | – |
| `UNTPLANWEB_MOBILE_URL` | erlaubte Adresse(n) von UntPlanMobile für die Einmalanmeldung (kommagetrennt) | gleicher Rechnername |
| `UNTPLANWEB_DB` | Datenbank: `sqlite` oder `mysql` (auch `mariadb`) | `sqlite` |
| `UNTPLANWEB_DB_CONNECTION` | Verbindung zu MySQL/MariaDB: `Server=…;Port=3306;Database=…;User ID=…;Password=…` oder `mysql://benutzer:passwort@host:3306/datenbank` | – |
| `UNTPLANWEB_DB_WARTEN` | Sekunden, die beim Start auf den Datenbankserver gewartet wird | `60` |
| `UNTPLANWEB_UPDATE_PRUEFEN` | `0` = nicht nach neuen Versionen suchen | an |
| `UNTPLANWEB_UPDATE_URL` | Quelle der neuesten Version (`ghcr://besitzer/image`, GitHub-API `…/releases/latest`, `…/releases`, `…/tags` oder eigene Adresse mit `{"version":"…"}` bzw. Text) | `ghcr://florians25/untplanweb` |
| `UNTPLANWEB_UPDATE_TAG_PRAEFIX` | nur Tags mit diesem Präfix berücksichtigen (z. B. `web-v`) | – |
| `UNTPLANWEB_UPDATE_MODUS` | „Update installieren“: `aus`, `watchtower` oder `datei` | `watchtower`, wenn eine Watchtower-Adresse gesetzt ist, sonst `aus` |
| `UNTPLANWEB_UPDATE_WATCHTOWER_URL`, `…_TOKEN` | HTTP-API von Watchtower, z. B. `http://watchtower:8080/v1/update`, und deren Token | – |
| `UNTPLANWEB_MOBILE_INTERN_URL` | Adresse von UntPlanMobile aus Sicht des Servers (Versionsanzeige in der Administration), z. B. `http://untplanmobile:8081` | – |

### Installation mit MariaDB/MySQL

SQLite bleibt der Standard (und wird für die Tests verwendet). Für produktive Installationen mit vielen Benutzer*innen oder
vorhandener Datenbank-Infrastruktur kann UntPlanWeb MariaDB (ab 10.5) oder MySQL (ab 8.0.13) verwenden. Die Datei
`docker-compose.mariadb.yml` startet UntPlanWeb zusammen mit einem MariaDB-Dienst (eigenes Volume, Healthcheck; UntPlanWeb
startet erst, wenn die Datenbank bereit ist):

```bash
mkdir untplanweb && cd untplanweb
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/docker-compose.mariadb.yml
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/update.sh && chmod +x update.sh
cat > .env <<'EOF'
MARIADB_PASSWORT=ein-langes-passwort
MARIADB_ROOT_PASSWORT=ein-anderes-langes-passwort
WATCHTOWER_TOKEN=ein-zufaelliger-token
EOF
docker compose -f docker-compose.mariadb.yml up -d
```

Tipp: `export COMPOSE_FILE=docker-compose.mariadb.yml` (oder `COMPOSE_FILE=…` in `.env`) erspart das `-f` bei allen weiteren Befehlen.

Eigener Datenbankserver statt Container: `UNTPLANWEB_DB=mysql` und
`UNTPLANWEB_DB_CONNECTION=Server=db.schule.local;Database=untplanweb;User ID=untplanweb;Password=…` setzen. Die Datenbank
muss existieren (Zeichensatz `utf8mb4`), der Benutzer braucht alle Rechte darauf. Tabellen und Migrationen legt UntPlanWeb beim
Start selbst an. Ein Passwort mit `;` in Anführungszeichen setzen (`Password="a;b"`) oder die Form `mysql://…` mit URL-Kodierung
verwenden. Das Volume `/data` bleibt auch mit MySQL nötig (Schlüssel der Anmelde-Cookies, Sicherungen, Update-Anforderungen).

Technik: Die Befehle und Migrationen sind im SQLite-Dialekt geschrieben; eine schlanke Provider-Abstraktion
(`Daten/Dialekt.cs`, Paket MySqlConnector) übersetzt die Unterschiede zentral – `AUTOINCREMENT`/`AUTO_INCREMENT`,
`ON CONFLICT … DO UPDATE`/`ON DUPLICATE KEY UPDATE`, `INSERT OR REPLACE/IGNORE`, `datetime('now')`, `last_insert_rowid()`,
`COLLATE NOCASE`, Texttypen mit Index (`VARCHAR(255)`) bzw. ohne (`LONGTEXT`), Fremdschlüssel. Booleans werden als 0/1
gespeichert, `LIMIT` ist gleich. Alle Tests laufen mit SQLite; mit `UNTPLANWEB_TEST_MYSQL` zusätzlich gegen MySQL/MariaDB
(siehe [Entwicklung](#entwicklung)).

### Update

Ein Update ist immer ein neues Container-Image. Die Datenbank-Migrationen laufen beim Start automatisch (SQLite und MySQL);
eine Sicherung vorher wird dringend empfohlen – bei MySQL/MariaDB schließen Schemaänderungen Transaktionen implizit ab.

```bash
./update.sh                       # Sicherung, docker compose pull, docker compose up -d
# oder von Hand:
docker compose exec untplanweb dotnet UntPlanWeb.dll --sichern      # SQLite → /data/sicherungen
docker compose pull && docker compose up -d
```

`update.sh` (im Ordner mit der Compose-Datei aufrufen; liegt dort nur `docker-compose.mariadb.yml`, wird sie automatisch verwendet) sichert
SQLite per `--sichern`, MariaDB bzw. MySQL im Container (Dienst `mariadb`, `mysql` oder `db`, sonst `DB_DIENST=…`) per `mariadb-dump`/`mysqldump`
als `./sicherungen/untplanweb-…sql.gz` und einen externen Datenbankserver mit `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_BENUTZER`, `DB_PASSWORT`.
Danach lädt es die neuen Images und startet neu; die letzten 14 Sicherungen bleiben (`SICHERUNGEN_BEHALTEN`).
Für UntPlanMobile gibt es dasselbe als `mobile/update.sh` (aktualisiert UntPlanWeb und UntPlanMobile gemeinsam).

**Updateanzeige:** Unter *Administration → Übersicht* zeigt die Karte *Version & Updates* die laufende Version, die Datenbank
mit Schemastand und die neueste veröffentlichte Version (Standard: Tags des öffentlichen Images `ghcr://florians25/untplanweb` –
gleiche Nummerierung wie die laufende Version –, alle 6 Stunden geprüft; abschaltbar mit `UNTPLANWEB_UPDATE_PRUEFEN=0`, andere
Quelle mit `UNTPLANWEB_UPDATE_URL`). Ist ein Update verfügbar, erscheint einmal je Benutzer und Version ein schließbarer Hinweis
unten rechts. Die GitHub-Releases gehören zum Desktop-Programm (eigene Zählung) und taugen daher nicht als Quelle für UntPlanWeb.

**Update aus der Oberfläche** (nur Administration; Aufruf `POST /api/app/admin/update/installieren` mit Kopf `X-UntPlanWeb: 1`).
Vorher wird SQLite automatisch nach `/data/sicherungen` gesichert (die letzten fünf bleiben). Zwei Wege:

- **Watchtower** (empfohlen): Die Compose-Dateien enthalten einen optionalen Dienst `watchtower` (Profil `updater`), der nur auf
  Anforderung und nur Container mit dem Label `com.centurylinklabs.watchtower.enable=true` aktualisiert (nicht MariaDB):
  `docker compose --profile updater up -d`, Token in `.env` (`WATCHTOWER_TOKEN`), bei UntPlanWeb
  `UNTPLANWEB_UPDATE_WATCHTOWER_URL=http://watchtower:8080/v1/update` und `UNTPLANWEB_UPDATE_WATCHTOWER_TOKEN` setzen
  (in `docker-compose.mariadb.yml` bereits vorbelegt). Watchtower erhält Zugriff auf den Docker-Socket – nur mit eigenem, langem Token betreiben.
- **Anforderungsdatei** (`UNTPLANWEB_UPDATE_MODUS=datei`, ohne Docker-Socket im Container): Der Knopf legt
  `/data/update/angefordert.json` an; ein cron-Eintrag auf dem Server führt dann das Update aus:
  `* * * * * cd /opt/untplanweb && ./update.sh --wenn-angefordert >> update.log 2>&1`.

Ohne Updater zeigt die Karte den Befehl `docker compose pull && docker compose up -d`.

### Datenmigration

Bestehende SQLite-Daten lassen sich nach MySQL/MariaDB übernehmen. Der Befehl migriert beide Datenbanken auf den aktuellen
Schemastand und kopiert alle Tabellen in einer Transaktion (IDs, Passwort-Hashes und Anhänge bleiben erhalten). Die Zieldatenbank
muss leer sein (sonst `--ueberschreiben`); die SQLite-Datei bleibt als Sicherung liegen.

Umstieg einer Docker-Installation (im selben Ordner, damit das Volume `untplanweb-daten` mit der SQLite-Datei weiterverwendet wird):

```bash
docker compose down                                                   # SQLite-Installation stoppen (Volume bleibt)
curl -O https://raw.githubusercontent.com/florians25/UntPlan/main/web/docker-compose.mariadb.yml
# .env mit MARIADB_PASSWORT, MARIADB_ROOT_PASSWORT, WATCHTOWER_TOKEN anlegen (siehe oben)
docker compose -f docker-compose.mariadb.yml run --rm untplanweb --migrieren-nach-mysql
docker compose -f docker-compose.mariadb.yml up -d
```

Ohne Docker: `UNTPLANWEB_DATEN=/pfad/zum/datenordner UNTPLANWEB_DB_CONNECTION="Server=…;Database=…;User ID=…;Password=…" dotnet UntPlanWeb.dll --migrieren-nach-mysql [--quelle datei.db] [--ueberschreiben]`,
danach UntPlanWeb mit `UNTPLANWEB_DB=mysql` starten. Der Ablauf ist durch Tests abgedeckt (`DatenbankTests`: SQLite → SQLite immer,
SQLite → MySQL/MariaDB über den Kommandozeilenbefehl, wenn `UNTPLANWEB_TEST_MYSQL` gesetzt ist).

**Sicherung des Volumes** (z. B. zusätzlich): `docker run --rm -v untplanweb_untplanweb-daten:/data -v $PWD:/b alpine tar czf /b/untplanweb.tgz /data`.

## UntPlan verbinden

1. In UntPlanWeb: *Administration → Übersicht & Synchronisation*. Dort stehen Adresse, Schul-ID und API-Schlüssel (der Schlüssel kann neu erzeugt werden).
2. In UntPlan: *UntPlanWeb → Einstellungen*. Adresse, Schul-ID und API-Schlüssel eintragen und *Verbindung prüfen*.
3. *Exportieren* überträgt Stammdaten, Unterricht und Vertretungen. Das geht auch über den UntPlanWeb-Knopf in der Schnellzugriffsleiste.
4. *Importieren* holt Abwesenheiten, Buchungen und Klausuren ab. Übernommene Meldungen werden in UntPlanWeb als „übernommen“ angezeigt.
5. *Administration → Benutzer → Konten aus Stammdaten* legt Konten für alle Lehrkräfte und Klassen an.

Die Schnittstelle (Schema `untplanweb/1`) ist in `src/UntPlan.Web.Contracts` definiert und wird von UntPlan und UntPlanWeb gemeinsam verwendet:

| Aufruf | Zweck |
|---|---|
| `GET /api/v1/status` | Version, Schema, aktuelle Revision |
| `PUT /api/v1/schulen/{schulId}/untplanweb` | Paket übertragen (ganz oder nur einzelne Teile); veraltete Revision → 409 |
| `GET /api/v1/schulen/{schulId}/rueckmeldungen` | offene Rückmeldungen abholen |
| `POST /api/v1/schulen/{schulId}/rueckmeldungen/quittieren` | übernommene Rückmeldungen quittieren (`["id", …]`) |
| `GET /api/v1/schulen/{schulId}/fehlzeiten?ab=…&bis=…` | im Klassenbuch erfasste Schüler-Fehlzeiten (UntPlan: Import „Studenten*“) |
| `GET /api/v1/schulen/{schulId}/klassenbuch?ab=…&bis=…` | Lehrstoff und Hausaufgaben je Stunde, ohne interne Notizen (UntPlan: Import „Kurse“) |

Die Authentifizierung erfolgt über `Authorization: Bearer <API-Schlüssel>`.

## Rollen

**Schülerverwaltung:** Administration und Schulleitung sehen und bearbeiten alle Schüler\*innen (auch Klassenwechsel und Löschen),
die Klassenleitung bearbeitet die Schüler\*innen ihrer Klassen (inkl. Geburtsdatum, E-Mail, Bemerkung; kein Klassenwechsel, kein Löschen),
andere Lehrkräfte sehen nur Name, Klasse und Geschlecht, Klassenkonten haben keinen Zugriff. Die Liste aus UntPlan bleibt Grundlage;
Änderungen und neu angelegte Schüler\*innen (Ids ab 10.000.000) werden in UntPlanWeb gespeichert und überstehen neue Übertragungen.

| Rolle | sieht | darf |
|---|---|---|
| Administration | alles | Benutzer, Synchronisation, Stammdaten, Einstellungen, Monitore, Nachrichten |
| Schulleitung | alles (Lehrerversion) | Nachrichten zum Tag, Mitteilungen an alle |
| Lehrkraft | alle Pläne, Lehrerversion | melden, buchen, Klassenbuch für eigene Stunden |
| Klasse / Schüler | eigene Klasse, Räume, Schülerversion | Mitteilungen an Klassenleitung und Schulleitung |

**Stundenplan-Zeitraum (Planfenster):** Unter *Administration → Rechte und Rollen* lässt sich je Rolle festlegen, wie viele Wochen
vor bzw. nach der aktuellen Woche der Stundenplan angezeigt wird (*Wochen zurück*, *Wochen voraus*). Leer = unbegrenzt (Standard),
0 = nur die aktuelle Woche, n = n Kalenderwochen (Wochenbeginn Montag). Die Administration ist nie beschränkt. Der Server setzt das
Fenster für Web und Apps durch: `GET /api/app/plan` liefert außerhalb `gesperrt: true`, `sperrhinweis` und leere `karten`
(ebenso `GET /api/app/tag`); `GET /api/app/sitzung` enthält `benutzer.planWochenZurueck` und `benutzer.planWochenVor` (Zahl oder `null`).
Klassenbucheinträge (Lehrstoff, Notizen, „Findet online statt“) sind zeitlich nicht begrenzt.

## Sicherheit

- Passwörter sind mit PBKDF2 gehasht (ASP.NET Core Identity). Nach 5 Fehlversuchen wird die Anmeldung für 5 Minuten gesperrt.
  Mindestlänge und Zeichenregeln für Passwörter sind unter *Administration → Rechte und Rollen* einstellbar.
- Gemerkte Konten („Konto wechseln“) sind an einen zufälligen Gerätecookie gebunden, der nur als Hash gespeichert wird.
- Sitzungscookie mit `HttpOnly` und `SameSite=Strict`. Ändernde Aufrufe brauchen einen eigenen Kopf (Schutz vor CSRF).
- Content-Security-Policy ohne Fremdquellen. Die Seite lädt keine externen Schriften, Skripte oder Tracker.
- Der API-Schlüssel wird nur als SHA-256-Hash gespeichert.
- Für den Betrieb im Internet HTTPS verwenden (siehe oben).

## Entwicklung

```bash
cd web
dotnet run --project src/UntPlanWeb          # http://localhost:5000, Daten in ./daten
UNTPLANWEB_DEMO=1 UNTPLANWEB_ADMIN_PASSWORT=admin12345 dotnet run --project src/UntPlanWeb
dotnet test tests/UntPlanWeb.Tests           # inkl. Ende-zu-Ende-Test mit dem Exportcode von UntPlan
# zusätzlich gegen MySQL/MariaDB (Benutzer mit CREATE/DROP DATABASE); ohne Variable werden diese Tests übersprungen:
UNTPLANWEB_TEST_MYSQL="Server=127.0.0.1;User ID=root;Password=…" dotnet test tests/UntPlanWeb.Tests
# alle Tests gegen MySQL/MariaDB:
UNTPLANWEB_TEST_MYSQL="…" UNTPLANWEB_TEST_ALLE_MIT_MYSQL=1 dotnet test tests/UntPlanWeb.Tests
```

Aufbau:

- `src/UntPlanWeb`: ASP.NET Core 8 (Minimal-APIs) mit SQLite (oder MySQL/MariaDB über `Daten/Dialekt.cs`) und eigenen Migrationen (`Daten/Db.cs`, nur anhängen).
- `wwwroot`: Oberfläche ohne Build-Schritt im Portal-Stil (eigenes `css/app.css` mit CSS-Variablen über Bootstrap 5.3, Original-Icons unter `img/wu` (Zuordnung in `js/symbole.js`), Bootstrap Icons und Lato lokal eingebunden, keine CDN-Abhängigkeit), Vanilla-JS-Module je Seite unter `js/ansichten`.
- `demo/beispiel-paket.json`: Beispielpaket, mit UntPlan.Core aus der Beispielschule erzeugt.

UntPlanWeb gehört nicht zur Desktop-Solution `UntPlan.sln` und hat einen eigenen CI-Ablauf (`.github/workflows/web.yml`).
Dieser testet und veröffentlicht das Image `ghcr.io/florians25/untplanweb`. Der Desktop-Build bleibt davon unberührt.

> Hinweis: Ein neues GHCR-Paket ist zunächst privat. Damit `docker pull` ohne Anmeldung funktioniert, stellen Sie es einmalig auf öffentlich:
> GitHub → Packages → untplanweb → Package settings → Change visibility.
