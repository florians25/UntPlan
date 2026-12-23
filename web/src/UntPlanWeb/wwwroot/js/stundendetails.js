// Stundendetails wie im Original (Screenshots „Klassenbuch“ und „Details“):
// Kopf „Klassen | Unterricht | Fach“, darunter „Wochentag | Datum | Zeit | Raum | Lehrkraft“, Reiter Klassenbuch und Details.
// Klassenbuch: Schülerkacheln (Foto/Platzhalter, Statuspunkt), Alle auswählen/Auswahl löschen, abwesend/Klassenbucheintrag,
// Lehrstoff mit Stift, Abwesende Schüler*innen als Tabelle im neuen Design (Fußzeile mit Anzahl und „Verlängern“), Hausaufgaben (Liste mit Fälligkeit),
// Klassenbucheinträge mit „+“, Klassendienste mit Besen, „Ticket erstellen“, unten die Statusleiste
// („Lehrstoffeintragung vorhanden“, „Abwesenheiten wurden kontrolliert“).
// Details: nur „Findet online statt“, Lehrstoff und Vertretungstext (wenn vorhanden), Hausaufgaben, Notizen für Schüler*innen
// und für Lehrkräfte; unten „Vorherige Stunde“, „Nächste Stunde“, „Prüfung erstellen“ und „Raum buchen“.
import { e, heuteIso, holen, senden, toast, WOCHENTAGE } from './ui.js';
import { kbDialog, kbBestaetigen as bestaetigen, stufe, fussUebernehmen } from './kbdialog.js';
import * as sitz from './ansichten/sitzplan.js';
import { hausaufgabeDetails, hausaufgabeFormular } from './hausaufgabe.js';
import { raumwahl } from './raumwahl.js';

// Prüfungsarten und Notenschemen aus den Stammdaten (einmal je Sitzung geladen; bis dahin der Grundbestand)
let PRUEFUNGSARTEN = ['Klassenarbeit', 'Klausur', 'Test', 'Abschlussprüfung', 'Präsentation', 'Referat', 'Vergleichsarbeit'].map(name => ({ name, schema: '' }));
let NOTENSCHEMEN = [];
let pruefungsartenGeladen = null;
const pruefungsartenLaden = () => pruefungsartenGeladen ??= Promise.all([holen('/api/app/pruefungsarten'), holen('/api/app/notenschemen')]).then(([a, n]) => {
  if (a.arten?.length) PRUEFUNGSARTEN = a.arten.map(x => ({ name: x.name || x.kurz, schema: x.notenschema }));
  NOTENSCHEMEN = (n.schemen ?? []).filter(x => x.aktiv);
}).catch(() => { pruefungsartenGeladen = null; });
/** Text einer neuen Prüfung: „Art: Text – Notenschema: … – Teilnehmende: …“. */
const pruefungText = (f, teil) => [f('art') ? `${f('art')}${f('text') ? ': ' + f('text') : ''}` : f('text'),
  f('notenschema') ? `Notenschema: ${f('notenschema')}` : '', teil].filter(Boolean).join('. ');
/** Prüfungsart ohne Notenschema: die Lehrkraft wählt ein individuelles Schema (Auswahl nur dann sichtbar). */
function notenschemaBinden(wurzel) {
  const art = wurzel.querySelector('[name=art]');
  const feld = wurzel.querySelectorAll('[data-ns]');
  if (!art || !feld.length) return;
  const zeigen = () => {
    const a = PRUEFUNGSARTEN.find(x => x.name === art.value);
    const ohne = !!a && !a.schema;
    feld.forEach(x => { x.hidden = !ohne; });
    if (!ohne) wurzel.querySelector('[name=notenschema]').value = '';
  };
  art.addEventListener('change', zeigen);
  zeigen();
}
const W = '/img/wu/';

const wochentag = iso => WOCHENTAGE[(new Date(iso + 'T12:00').getDay() + 6) % 7];
const datumDe = iso => { if (!iso) return ''; const [j, m, t] = iso.split('-'); return `${t}.${m}.${j}`; };
const kuerzel = l => (l || []).map(w => w.k || w.alt).filter(Boolean);
const plusTage = (iso, n) => { const d = new Date(iso + 'T12:00'); d.setDate(d.getDate() + n); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; };
const bildIcon = (datei, klasse = '') => `<img class="kb-icon ${klasse}" src="${W}${datei}" alt="" aria-hidden="true">`;
/** Uhrzeit „HH:MM“ in Minuten seit Mitternacht bzw. um n Minuten verschoben. */
const minutenVon = hhmm => { const [h, m] = String(hhmm || '0:0').split(':').map(Number); return (h || 0) * 60 + (m || 0); };
const uhrPlus = (hhmm, n) => { if (!hhmm) return ''; const x = Math.max(0, Math.min(1439, minutenVon(hhmm) + Number(n || 0))); return `${String(Math.floor(x / 60)).padStart(2, '0')}:${String(x % 60).padStart(2, '0')}`; };
/** Link zum Online-Unterricht: nur absolute http-/https-Adressen (wie auf dem Server geprüft). */
const sichererLink = x => { try { const u = new URL(x); return (u.protocol === 'http:' || u.protocol === 'https:') && !!u.hostname && !/\s/.test(x); } catch { return false; } };
const maskeIcon = datei => `<span class="u-sym wu kb-icon" style="--wu:url(${W}${datei})" aria-hidden="true"></span>`;
/** Weiche Linien-Symbole (dünne, abgerundete Striche) für „abwesend“ bzw. „anwesend“ in den Schülerkacheln. */
const KREUZ = '<svg class="sd-linie" viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="6.6"/><path d="M5.9 5.9l4.2 4.2M10.1 5.9l-4.2 4.2"/></svg>';
const HAKEN = '<svg class="sd-linie" viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="6.6"/><path d="M5.3 8.2l1.9 1.9 3.6-3.9"/></svg>';
/**
 * „Aufgestanden“: Bett mit Pfeil nach oben (Vorlage img/wu/legacy/absence-end.png, Gegenstück zu absence-start.png „Bett mit Pfeil nach unten“).
 * Beendet die Abwesenheit jetzt – anwesend ab der aktuellen Uhrzeit, Verspätung von Stundenbeginn bis jetzt.
 */
const BETT_AUF = '<svg class="sd-bett" viewBox="0 0 20 16" aria-hidden="true"><path class="bett" d="M2 4.5v9.5M2 11.6h16M18 8.6v5.4M2 8.6h16"/><rect class="bett" x="3.3" y="6.3" width="3.6" height="2.3" rx="1.1"/><path class="pfeil" d="M12.4 8.6V1.8M9.9 4.3l2.5-2.5 2.5 2.5"/></svg>';
/** Feine Winkel wie im Original: „Vorherige/Nächste Stunde“ (9 × 17 px) und „Zur Ansicht zurück“ oben rechts (16 × 9 px). */
const WINKEL_LINKS = '<svg class="sd-winkel" viewBox="0 0 9 17" width="9" height="17" aria-hidden="true"><path d="M8 1 1 8.5 8 16"/></svg>';
const WINKEL_RECHTS = '<svg class="sd-winkel" viewBox="0 0 9 17" width="9" height="17" aria-hidden="true"><path d="M1 1l7 7.5L1 16"/></svg>';
const WINKEL_RUNTER = '<svg class="sd-winkel" viewBox="0 0 16 9" width="16" height="9" aria-hidden="true"><path d="M1 1l7 7 7-7"/></svg>';
/** Plus als feines Linien-Symbol (runde Enden, genau mittig im runden Knopf). */
const PLUS_SYM = '<svg class="sd-plus-sym" viewBox="0 0 16 16" aria-hidden="true"><path d="M8 3.25v9.5M3.25 8h9.5"/></svg>';

/**
 * Wert im Kopf wie im Original, ohne zusätzliches Label: geänderter Wert „B070 → C197“ mit altem Wert grau durchgestrichen,
 * entfallener Wert durchgestrichen. Mit typ werden Klassen, Lehrkräfte und Räume zu Links auf den Stundenplan.
 */
const KEIN_ELEMENT = /^(-{3}|\?{3}|\+{1,3})$/;
function planLink(typ, kurz) {
  if (!typ || !kurz || KEIN_ELEMENT.test(kurz)) return e(kurz);
  return `<a href="#" class="sd-link" data-plan="${typ}" data-element="${e(kurz)}" data-hover="Im Stundenplan anzeigen" data-hover-art="dunkel" data-hover-pos="unten">${e(kurz)}</a>`;
}
function wertKopf(liste, max = 6, typ = null, lehrkraft = typ === 'lehrer') {
  const l = (liste || []).filter(w => w.k || w.alt);
  const teil = l.length > max + 1 ? l.slice(0, max - 1) : l;
  // Kopf ohne Labels: Änderungen nur als Text – alt durchgestrichen → neu, entfallener Wert (z. B. offene Vertretung) nur durchgestrichen
  // auch der ersetzte (durchgestrichene) Wert – z. B. die abwesende Lehrkraft – führt zu seinem Plan
  const alt = w => typ ? `<s class="sd-alt">${planLink(typ, w.alt)}</s>` : `<s class="sd-alt">${e(w.alt)}</s>`;
  // Wechsel bei Lehrkraft, Raum und Fach einheitlich mit Pfeil: „alt (durchgestrichen) → neu“
  const zwischen = `<span class="sd-pfeil${lehrkraft ? ' sd-pfeil-lehrer' : ''}">→</span>`;
  return teil.map(w => w.alt && !w.k ? alt(w)
    : w.alt ? `${alt(w)} ${zwischen} ${planLink(typ, w.k)}` : planLink(typ, w.k)).join(', ')
    // sehr viele Elemente (z. B. alle Lehrkräfte): gekürzt „… +N“, Hover mit der vollständigen Liste
    + (teil.length < l.length ? ` <span class="sd-mehr" data-hover="${e(l.map(w => w.k || w.alt).join(', '))}" data-hover-art="dunkel" data-hover-pos="unten">… +${l.length - teil.length}</span>` : '');
}

export const LEHRFORMEN = ['Einzelarbeit', 'Partnerarbeit', 'Gruppenarbeit', 'Frontalunterricht', 'Unterrichtsgespräch', 'Projektarbeit', 'Stationenlernen', 'Präsentation', 'Diskussion', 'Distanzunterricht'];
const zeitstempel = s => { const m = String(s || '').match(/^(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2})(?::(\d{2}))?/); return m ? `${m[3]}.${m[2]}.${m[1]} ${m[4]}:${m[5]}:${m[6] ?? '00'}` : ''; };
const WT_KURZ = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'];

/** Öffnet die Stundendetails. kontext.liste = alle Karten des Plans (für Vorherige/Nächste Stunde), kontext.typ = Planart. */
export function karteDialog(karte, kontext = {}) {
  const ich = kontext.ich ?? {};
  const kollegium = !!ich.kollegium;
  /** Eigene Stunde der angemeldeten Lehrkraft: nur dann zeigt der Lehrstoff den Haken „eingetragen“ (fremde Stunden nie). */
  const eigeneStunde = () => kollegium && !!ich.element && (k.lehrer || []).some(w => String(w.k || '').toLowerCase() === String(ich.element).toLowerCase());
  const liste = (kontext.liste ?? [karte]).filter(x => !x.ereignis).slice()
    .sort((a, b) => a.datum.localeCompare(b.datum) || a.von - b.von);

  const el = document.createElement('div');
  el.className = 'modal stundendetails';
  el.tabIndex = -1;
  el.innerHTML = `<div class="modal-dialog modal-xl modal-fullscreen-lg-down modal-dialog-scrollable"><div class="modal-content"></div></div>`;
  document.body.append(el);
  // wie im Original: Fläche rechts der Navigation, Navigation bleibt sichtbar
  const modal = new bootstrap.Modal(el, { backdrop: false });
  document.body.classList.toggle('leiste-zu', !!document.querySelector('.u-app.zu'));
  const box = el.querySelector('.modal-content');
  let geaendert = false;
  // Abmelden bei offenem Dialog: sofort schließen, keine Folgeaktionen (Neuladen, Navigation) und kein Zeichnen nach laufenden Anfragen
  let beendet = false;
  const abmeldung = () => { beendet = true; geaendert = false; try { modal.dispose(); } catch { /* schon weg */ } el.remove(); };
  window.addEventListener('untplan:abmeldung', abmeldung, { once: true });
  el.addEventListener('hidden.bs.modal', () => setTimeout(() => { window.removeEventListener('untplan:abmeldung', abmeldung); if (!beendet) { modal.dispose(); el.remove(); } }));
  el.addEventListener('hide.bs.modal', () => { if (geaendert && !beendet) setTimeout(() => kontext.nachSpeichern ? kontext.nachSpeichern() : kontext.navigieren?.(location.hash)); });

  let k = karte;
  let reiter = null;
  let daten = null;
  let zeiten = [];
  const auswahl = new Set();
  const abwAuswahl = new Set();
  let offen = null;          // geöffneter Editor: 'thema', 'hausaufgaben', 'vermerk', 'ticket', 'abw:<id>'
  let hwBearbeiten = null;   // Id der bearbeiteten Hausaufgabe
  let lehrstoffInline = false; // Lehrstoff direkt auf der Seite bearbeiten (Klick auf den Text bzw. „Klicken Sie hier …“)
  let sortierung = 'name';
  let raumModus = null;      // Raumwahl: { art: 'ersetzen' | 'hinzufuegen', raum, gewaehlt, filter }
  const raumFilter = {};     // Filter der Raumliste (Suche, Gebäude, Abteilung, Kapazität, nur freie) – bleibt für das Fenster erhalten
  // Doppel-/Blockstunden: null = ganzer Block, sonst die gewählte Einzelstunde (Einträge gelten dann nur für sie)
  let einzel = null;

  const istEntfall = () => k.status === 'entfall' || (k.status === 'abwesend' && kontext.typ !== 'lehrer' && (kontext.typ === 'raum' || !(k.lehrerAbwesend || k.klasseAbwesend)));
  // Reiter „Klassenbuch“ nur für Lehrkräfte dieses Unterrichts (bzw. Administration); bei Entfall oder fremdem Unterricht stattdessen
  // „Details“ und „Schüler*innen“ (Schülerliste) wie in der Vorlage
  // Unterricht, unter dem das Klassenbuch geführt wird: der Unterricht der Stunde bzw. bei zusätzlichen Unterrichtsstunden und
  // Veranstaltungen mit Klassen und Lehrkraft (ohne Unterricht) der Klassenbuch-Schlüssel des Servers
  const kbU = () => k.unterricht ?? k.klassenbuchSchluessel ?? null;
  /** Stunde mit Klassenbuch (Lehrstoff, Anwesenheitskontrolle, Hausaufgaben, Notizen). */
  const imKlassenbuch = () => k.klassenbuchSchluessel ? k.status !== 'vorgemerkt' : !!k.unterricht && !['vorgemerkt', 'buchung', 'veranstaltung'].includes(k.status);
  const mitKlassenbuch = () => kollegium && imKlassenbuch() && !['entfall', 'abwesend'].includes(k.status) && !!daten?.darf;
  const mitSchuelerliste = () => kollegium && imKlassenbuch() && !mitKlassenbuch();
  // Prüfung auch in Vertretungs- und Zusatzstunden (ohne eigenen Unterricht), nur nicht in entfallenen Stunden oder Veranstaltungen
  const darfPruefung = () => kollegium && kuerzel(k.klassen).length && k.datum >= heuteIso() && !['entfall', 'abwesend', 'veranstaltung', 'vorgemerkt'].includes(k.status);
  const darfRaum = () => darfPruefung() && k.unterricht && (daten?.darf || ich.admin);
  // gekoppelter Unterricht: auch die anwesenden Mitklassen (z. B. INF13 auf der Karte von INF12) – Klassenbucheinträge, Klassendienste,
  // fällige Hausaufgaben und die Klassenauswahl gelten für alle Klassen der Kopplung
  const klassenListe = () => [...new Set([...kuerzel(k.klassen), ...kuerzel((k.mitklassen || []).filter(w => w.k))])];
  // gekoppelte Karten mit unterschiedlichen Fächern teilen sich den Unterricht: Klassenbuch der Lehrkraft dieser Karte
  /** Block mit mehreren Stunden (Auswahl „Ganzer Block“ / Einzelstunde oben rechts). */
  const istBlock = () => imKlassenbuch() && k.bis > k.von;
  /** Abfrage- bzw. Body-Zusatz für die gewählte Einzelstunde. */
  const ep = () => einzel ? `&einzelstunde=${einzel}` : '';
  const eb = () => einzel ? { einzelstunde: einzel } : {};
  /** Gewählter Bereich: Einzelstunde bzw. ganzer Block mit Zeiten. */
  const bereich = () => {
    if (!einzel) return { von: k.von, bis: k.bis, beginn: k.beginn, ende: k.ende };
    const z = (daten?.einzelstunden ?? []).find(x => x.stunde === einzel) ?? zeiten.find(x => x.nr === einzel) ?? {};
    return { von: einzel, bis: einzel, beginn: z.beginn || k.beginn, ende: z.ende || k.ende };
  };
  /** Einzelstunden des Blocks für das Auswahlmenü (vom Server, sonst aus dem Zeitraster). */
  const einzelstunden = () => daten?.einzelstunden?.length ? daten.einzelstunden
    : Array.from({ length: k.bis - k.von + 1 }, (_, i) => k.von + i).map(n => { const z = zeiten.find(x => x.nr === n) ?? {}; return { stunde: n, beginn: z.beginn || '', ende: z.ende || '', eintrag: false }; });
  const einzigeLehrkraft = () => { const l = kuerzel(k.lehrer); return l.length === 1 && !(k.lehrer[0].alt && !k.lehrer[0].k) ? `&lehrer=${encodeURIComponent(l[0])}` : ''; };

  async function laden() {
    daten = { eintrag: null, blockEintrag: null, einzelstunden: [], einzelEintraege: [], darf: false, darfNotizen: false, anwesenheit: null, vermerke: [], arten: [], befreit: new Set(), hausaufgaben: { liste: [], faellig: [], darf: false }, dienste: [], gruende: [] };
    if (!zeiten.length) try { zeiten = (await kontext.elemente?.())?.stunden ?? []; } catch { /* ohne Zeiten */ }
    if (!imKlassenbuch()) return;
    const kl = klassenListe();
    const [st, hw] = await Promise.all([
      holen(`/api/app/klassenbuch/stunde?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}${einzigeLehrkraft()}${ep()}`).catch(() => null),
      holen(`/api/app/klassenbuch/hausaufgabenliste?datum=${k.datum}&stunde=${k.von}&bis=${k.bis}&unterricht=${kbU()}&fach=${encodeURIComponent(k.fach || '')}&klassen=${encodeURIComponent(kl.join(','))}${ep()}`).catch(() => null),
    ]);
    if (st) {
      daten.eintrag = st.eintrag; daten.darf = st.darf;
      // Notizen auch in der eigenen vertretenen bzw. entfallenen Stunde (abwesende Lehrkraft)
      daten.darfNotizen = !!(st.darf || st.darfNotizen);
      daten.blockEintrag = st.blockEintrag ?? (einzel ? null : st.eintrag);
      daten.einzelstunden = st.einzelstunden ?? []; daten.einzelEintraege = st.einzelEintraege ?? [];
    }
    if (hw) daten.hausaufgaben = hw;
    if (kollegium) pruefungsartenLaden();
    if (mitKlassenbuch()) {
      const [anw, verm, dienste, gruende, befreit] = await Promise.all([
        holen(`/api/app/klassenbuch/anwesenheit?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}${ep()}`).catch(() => null),
        Promise.all(kl.map(x => holen(`/api/app/klassenbuch/vermerke?klasse=${encodeURIComponent(x)}&von=${plusTage(k.datum, -365)}&bis=${k.datum}`).catch(() => null))),
        Promise.all(kl.map(x => holen(`/api/app/klassendienste?klasse=${encodeURIComponent(x)}&von=${k.datum}&bis=${k.datum}`).catch(() => null))),
        holen('/api/app/abwesenheitsgruende?art=abwesenheit').catch(() => []),
        holen(`/api/app/klassenbuch/befreit?datum=${k.datum}&klassen=${encodeURIComponent(kl.join(','))}&fach=${encodeURIComponent(k.fach || '')}&beginn=${encodeURIComponent(k.beginn || '')}`).catch(() => []),
      ]);
      daten.anwesenheit = anw;
      // Klassenbuch-Einstellungen der Hauptseite: Sortierung (Vorgabe), Einträge ab, fällige Hausaufgaben
      const kbe = anw?.einstellungen;
      if (kbe) {
        sitz.schulVorgabeSetzen?.({ sortierung: kbe.sortierung === 'vorname' ? 'vorname' : 'name', richtung: kbe.richtung, nachKlasse: !!kbe.nachKlasse });
        if (kbe.faelligeHausaufgaben === false) daten.hausaufgaben = { ...daten.hausaufgaben, faellig: [] };
      }
      daten.vermerke = verm.filter(Boolean).flatMap(v => v.vermerke ?? []).filter(v => !kbe?.eintraegeAb || v.datum >= kbe.eintraegeAb)
        .sort((a, b) => b.datum.localeCompare(a.datum) || b.id - a.id);
      daten.arten = verm.find(Boolean)?.arten ?? [];
      daten.dienste = dienste.filter(Boolean).flatMap(d => d.zuordnungen ?? []);
      daten.gruende = (gruende ?? []).filter(g => g.aktiv !== false);
      daten.befreit = new Set(befreit ?? []);
      // Sitzplan der Stunde (Unterricht vor Raum vor Klasse) für die Ansicht „Sitzplan“ und den Editor
      sitz.cssLaden();
      daten.sitz = await sitz.stundeLaden(sitz.kontextVon(k)).catch(() => null);
    }
  }

  // ---------------------------------------------------------------- Kopf, Fuß, Aufbau

  /** Lehrkräfte im Kopf; weggefallene Bereitschaft (Lehrkraft abwesend): Kürzel durchgestrichen im grünen Label wie auf der Karte. */
  function lehrerKopf() {
    const typ = kollegium ? 'lehrer' : null;
    if (k.bereitschaft && k.status === 'abwesend' && k.lehrer.length && k.lehrer.every(w => !w.k && w.alt))
      return k.lehrer.map(w => `<span class="sd-lbl-weg">${planLink(typ, w.alt)}</span>`).join(' ');
    // fehlende Lehrkraft („---“) vorerst nicht anzeigen; Veranstaltung: alle Lehrkräfte vollständig ohne Kürzung
    const lehrer = (k.lehrer || []).flatMap(w => w.k !== '---' ? [w] : w.alt ? [{ ...w, k: '' }] : []);
    return wertKopf(lehrer, k.status === 'veranstaltung' ? Infinity : 6, typ, true);
  }

  function kopf() {
    if (k.aufsicht) return aufsichtKopf();
    // Raum ersetzen/hinzufügen wie in der Vorlage: die Raumwahl füllt das ganze Fenster – eigener Kopf „HN011 ersetzen“ mit X
    // (zurück zu den Details), ohne Stundenkopf und Reiter
    if (reiter === 'raum') return `<div class="sd-kopf rv-kopf"><h2>${e(raumModus?.art === 'ersetzen' ? `${raumModus.raum} ersetzen` : 'Räume hinzufügen')}</h2>
      <button type="button" class="rv-x" data-abbrechen title="Schließen" aria-label="Schließen"><i class="bi bi-x-lg"></i></button></div>`;
    // „Klassen | Gruppe | Fach“ – Klassen und Gruppe verlinkt („Im Stundenplan anzeigen“)
    // Mitklassen (gekoppelte Parallelklassen) mit anzeigen; fehlende Mitklasse nur durchgestrichen (ohne Label). Ebenso eine abwesende
    // Klasse, wenn die Stunde für die übrigen Klassen weiterläuft (abwesendeKlassen) – im Plan der Klasse selbst wie überall sonst.
    const weg = new Set(k.status !== 'entfall' ? (k.abwesendeKlassen || []).map(x => x.toLowerCase()) : []);
    const alleKlassen = [...k.klassen.map(w => w.k && weg.has(w.k.toLowerCase()) ? { k: '', alt: w.k, neu: true } : w), ...(k.mitklassen || [])];
    const klassenTeil = alleKlassen.length ? wertKopf(alleKlassen, 6, kollegium || ich.element ? 'klasse' : null) : '';
    const ersteKlasse = kuerzel(k.klassen)[0];
    const gruppe = k.gruppe ? (ersteKlasse ? `<a href="#" class="sd-link" data-plan="klasse" data-element="${e(ersteKlasse)}" data-hover="Im Stundenplan anzeigen" data-hover-art="dunkel" data-hover-pos="unten">${e(k.gruppe)}</a>` : e(k.gruppe))
      : ''; // kein Fach-Langname im Kopf – nur Kürzel
    // Veranstaltung: oben keine Bezeichnung (der Name steht unten unter „Information zur Stunde“) – nur Fach/Klassen, wenn eingetragen
    // keine Fachänderung in den Details: eine Fachänderung sind zwei Blöcke (Entfall mit dem bisherigen, neue Stunde mit dem neuen Fach) –
    // jeder nennt nur sein eigenes Fach
    // Sondereinsatz ohne Fach: oben keine Bezeichnung „Sondereinsatz“
    const sonder = /^sondereins/i.test(k.art || '');
    const fachTeil = k.status === 'veranstaltung' ? e(k.fach || '') : e(k.fach || k.text || (sonder ? '' : k.art || 'Stunde'));
    // nicht bestätigte Buchung (Vorlage): oben keine Bezeichnung – sie steht unter „Buchung (…)“ und „Information zur Stunde“
    const titel = [klassenTeil, gruppe, k.unbestaetigt ? e(k.fach || '') : fachTeil].filter(Boolean);
    const b = bereich();
    const zeile = [wochentag(k.datum), datumDe(k.datum), b.beginn ? `${b.beginn}-${b.ende}` : `${b.von === b.bis ? b.von + '.' : b.von + '.–' + b.bis + '.'} Std.`,
      wertKopf(k.raeume, 6, 'raum'), lehrerKopf()].filter(Boolean);
    // Wie im Original: bei Entfall Kopf hellgrau und darunter roter Balken „ENTFÄLLT“; Prüfung/Veranstaltung als dezente graue Pille,
    // sonst keine Labels (Änderungen stehen als Text: alt durchgestrichen | neu bzw. → beim Raum)
    // zusätzliche Unterrichtsstunde: Badge (ein von Hand eingegebener Vertretungstext steht zusätzlich unter „Details“).
    // Badges in der oberen Zeile bei Klasse/Fach, dunkelgrau
    // Zielstunde einer Verlegung wie im Original ebenfalls als zusätzliche Unterrichtsstunde gekennzeichnet
    const pille = istEntfall() ? '' : k.status === 'klausur' ? 'Prüfung' : k.zusaetzlich || k.verlegung === 'nach' ? 'Zusätzl. Unterrichtsstunde' : '';
    // Veranstaltung: dunkle Pille „VERANSTALTUNG“ in Großbuchstaben
    const veranstaltungPille = !istEntfall() && k.status === 'veranstaltung';
    const leiste = istEntfall();
    const reiterListe = reiter === 'pruefung' ? [['pruefung', 'Prüfung erstellen']] : reiter === 'raum' ? [['raum', raumModus?.art === 'ersetzen' ? `${raumModus.raum} ersetzen` : 'Räume hinzufügen']]
      : mitKlassenbuch() ? [['klassenbuch', 'Klassenbuch'], ['details', 'Details']]
      : [['details', 'Details'], ...(mitSchuelerliste() ? [['schueler', 'Schüler*innen']] : [])];
    // Original: roter Balken „ENTFÄLLT“ ganz oben über dem Titel, darunter Kopf und Reiter grau
    return `${leiste ? '<div class="sd-entfall-leiste" role="status">ENTFÄLLT</div>' : ''}<div class="sd-kopf ${leiste ? 'grau' : ''}">
        <div class="sd-titel"><h2>${titel.map(t => `<span class="sd-tteil">${t}</span>`).join('<span class="trenn">|</span>')}${pille ? `<span class="sd-statuspille">${pille}</span>` : ''}${veranstaltungPille ? '<span class="sd-statuspille sd-veranstaltungpille">Veranstaltung</span>' : ''}${k.unbestaetigt && !istEntfall() ? '<span class="sd-statuspille">Zusätzlicher Unterricht</span>' : ''}${einzel ? `<span class="sd-statuspille sd-einzelpille">${einzel}. Stunde</span>` : ''}</h2>
          <div class="sd-zeile">${zeile.join('<span class="trenn">|</span>')}</div></div>
        <div class="sd-knoepfe">${istBlock() && !reiter?.match(/^(pruefung|raum)$/) ? blockWahl()
          : `<button type="button" data-bs-dismiss="modal" title="Zur Ansicht zurück" aria-label="Zur Ansicht zurück">${WINKEL_RUNTER}</button>`}
          <button type="button" data-bs-dismiss="modal" title="Schließen" aria-label="Schließen"><i class="bi bi-x-lg"></i></button></div>
      </div>
      <ul class="nav sd-reiter${leiste ? ' grau' : ''}">${reiterListe.map(([id, t]) => `<li><button type="button" data-reiter="${id}" class="${reiter === id ? 'aktiv' : ''}">${t}</button></li>`).join('')}</ul>`;
  }

  /**
   * Kopf einer Pausenaufsicht im Aufbau der Stundendetails: Titel Aufsichtsbereich (Kurzname, dazu der Langname, wenn er abweicht),
   * dazu die graue Pille „Pausenaufsicht“; darunter „Wochentag | Datum | Pausenzeit | Lehrkraft“ (Vertretung „alt → neu“, offene bzw.
   * entfallene Aufsicht durchgestrichen); entfallene Aufsicht mit rotem Balken „ENTFÄLLT“ und grauem Kopf wie eine entfallene Stunde.
   */
  function aufsichtKopf() {
    const a = k.aufsicht;
    const titel = [e(k.ort), k.ortName && k.ortName.toLowerCase() !== k.ort.toLowerCase() ? e(k.ortName) : ''].filter(Boolean);
    const zeile = [wochentag(k.datum), datumDe(k.datum), a.beginn ? `${e(a.beginn)}-${e(a.ende)}` : `nach der ${a.nachStunde}. Stunde`, lehrerKopf()].filter(Boolean);
    const leiste = istEntfall();
    return `${leiste ? '<div class="sd-entfall-leiste" role="status">ENTFÄLLT</div>' : ''}<div class="sd-kopf ${leiste ? 'grau' : ''}">
        <div class="sd-titel"><h2>${titel.map(t => `<span class="sd-tteil">${t}</span>`).join('<span class="trenn">|</span>')}<span class="sd-statuspille">Pausenaufsicht</span></h2>
          <div class="sd-zeile">${zeile.join('<span class="trenn">|</span>')}</div></div>
        <div class="sd-knoepfe"><button type="button" data-bs-dismiss="modal" title="Zur Ansicht zurück" aria-label="Zur Ansicht zurück">${WINKEL_RUNTER}</button>
          <button type="button" data-bs-dismiss="modal" title="Schließen" aria-label="Schließen"><i class="bi bi-x-lg"></i></button></div>
      </div>
      <ul class="nav sd-reiter${leiste ? ' grau' : ''}"><li><button type="button" data-reiter="details" class="aktiv">Details</button></li></ul>`;
  }

  /** Pfeil-runter oben rechts: Umschalten zwischen ganzem Block und den Einzelstunden (Einträge gelten dann nur für die gewählte Stunde). */
  function blockWahl() {
    const punkt = x => x ? '<span class="sd-blockwahl-punkt" title="Eigene Einträge vorhanden" aria-label="Eigene Einträge vorhanden"></span>' : '';
    const opt = (wert, text) => `<button type="button" role="menuitemradio" aria-checked="${(einzel ?? 0) === wert}" data-einzel="${wert}" class="${(einzel ?? 0) === wert ? 'an' : ''}">
        <i class="bi bi-check2" aria-hidden="true"></i><span>${text}</span></button>`;
    return `<div class="sd-blockwahl"><button type="button" data-blockwahl aria-haspopup="menu" aria-expanded="false" title="Ganzer Block oder Einzelstunde" aria-label="Ganzer Block oder Einzelstunde">${WINKEL_RUNTER}</button>
      <div class="sd-blockwahl-menue d-none" role="menu">${opt(0, `Ganzer Block (${k.von}.–${k.bis}. Stunde)`)}
        ${einzelstunden().map(z => opt(z.stunde, `${z.stunde}. Stunde${z.beginn ? ` ${e(z.beginn)}–${e(z.ende)}` : ''}${punkt(z.eintrag)}`)).join('')}</div></div>`;
  }

  function fuss() {
    if (reiter === 'pruefung') return `<div class="sd-fuss rechts"><button type="button" class="sd-pille" data-abbrechen>Abbrechen</button>
        <button type="button" class="sd-pille primaer" data-speichern-pruefung>Speichern</button></div>`;
    if (reiter === 'raum') return `<div class="sd-fuss rechts"><button type="button" class="sd-pille" data-abbrechen>Abbrechen</button>
        <button type="button" class="sd-pille primaer" data-raum-speichern ${raumModus?.gewaehlt ? '' : 'disabled'}>Speichern</button></div>`;
    if (reiter === 'klassenbuch') {
      const a = daten.anwesenheit;
      // Lehrstoff des Blocks gilt auch für jede seiner Einzelstunden
      const stoff = !!(daten.eintrag?.thema || (einzel && daten.blockEintrag?.thema));
      const b = bereich();
      const kontrolliert = !!a?.geprueft;
      // Kontrolle erst ab Beginn der Stunde (davor steht – wie im Vorbild – „Abwesenheitskontrolle ab: …“)
      const jetzt = new Date(), jetztMin = jetzt.getHours() * 60 + jetzt.getMinutes();
      const kannKontrolle = a?.darf && (k.datum < heuteIso() || (k.datum === heuteIso() && (!b.beginn || minutenVon(b.beginn) <= jetztMin)));
      // wie im Vorbild: rechts orange Pille(n), daneben „Abwesenheitskontrolle ab: Datum - Uhrzeit“ (Beginn der Stunde)
      const ab = `${datumDe(k.datum)} - ${e(b.beginn || '')}`;
      return `<div class="sd-fuss sd-status">
        ${stoff ? (eigeneStunde() ? '<span class="ok"><i class="bi bi-check-circle-fill"></i> Lehrstoffeintragung vorhanden</span>' : '<span>Lehrstoffeintragung vorhanden</span>')
          : daten.darf ? '<button type="button" class="sd-orange" data-bearbeiten="thema">Lehrstoff eingeben</button>' : '<span><i class="bi bi-circle"></i> Keine Lehrstoffeintragung</span>'}
        ${kontrolliert ? '<span class="ok"><i class="bi bi-check-circle-fill"></i> Abwesenheiten wurden kontrolliert</span>'
          : kannKontrolle ? '<button type="button" class="sd-orange" data-kontrolle>Abwesenheiten kontrollieren</button>'
          : `<span class="sd-kontrolle"><span>Abwesenheitskontrolle ab:</span><span>${ab}</span></span>`}
      </div>`;
    }
    const i = liste.indexOf(k);
    if (k.aufsicht) return `<div class="sd-fuss">
      <button type="button" class="sd-pille gross" data-blaettern="-1" ${i <= 0 ? 'disabled' : ''}>${WINKEL_LINKS} Vorherige Aufsicht</button>
      <button type="button" class="sd-pille gross" data-blaettern="1" ${i < 0 || i >= liste.length - 1 ? 'disabled' : ''}>Nächste Aufsicht ${WINKEL_RECHTS}</button></div>`;
    return `<div class="sd-fuss">
      <button type="button" class="sd-pille gross" data-blaettern="-1" ${i <= 0 ? 'disabled' : ''}>${WINKEL_LINKS} Vorherige Stunde</button>
      <button type="button" class="sd-pille gross" data-blaettern="1" ${i < 0 || i >= liste.length - 1 ? 'disabled' : ''}>Nächste Stunde ${WINKEL_RECHTS}</button>
      ${k.status === 'klausur' && kollegium && k.datum >= heuteIso() ? `<button type="button" class="sd-pille gross" data-pruefung-editieren>Prüfung editieren</button>
        <button type="button" class="sd-pille gross rot" data-pruefung-loeschen>Prüfung löschen</button>`
        : darfPruefung() ? '<button type="button" class="sd-pille gross" data-pruefung>Prüfung erstellen</button>' : ''}
      ${kollegium && k.unterricht && !['vorgemerkt', 'buchung', 'veranstaltung'].includes(k.status) && (ich.rechte ? !!ich.rechte['buchung.stundenplanaenderung'] : true)
        ? `<a class="sd-pille gross" href="#/buchen/zusatz/u${k.unterricht}" data-zusatz-link>Zusätzliche Stunden</a>` : ''}
      </div>`;
  }

  function zeichnen() {
    if (beendet || !el.isConnected) return;
    const scroll = box.querySelector('.sd-rumpf')?.scrollTop ?? 0;
    box.innerHTML = `<div class="modal-header p-0 d-block border-0">${kopf()}</div>
      <div class="modal-body sd-rumpf${reiter === 'details' ? ' sd-rumpf-details' : ''}">${reiter === 'klassenbuch' ? klassenbuchHtml() : reiter === 'schueler' ? schuelerlisteHtml() : reiter === 'pruefung' ? pruefungHtml() : reiter === 'raum' ? '<div data-raumwahl></div>' : detailsHtml()}</div>
      <div class="modal-footer p-0 d-block">${fuss()}</div>`;
    box.querySelector('.sd-rumpf').scrollTop = scroll;
    binden();
    if (reiter === 'raum') raumWahl(box.querySelector('[data-raumwahl]'));
    // Fokus im Dialog halten, damit Esc weiter schließt
    if (!el.contains(document.activeElement)) el.focus();
  }

  // ---------------------------------------------------------------- Klassenbuch

  const fehlzeitVon = id => (daten.anwesenheit?.fehlzeiten ?? []).find(f => f.schuelerId === id);
  /** Die Stunde (bzw. gewählte Einzelstunde) läuft gerade – nur dann gibt es „Aufgestanden“. */
  const laeuftJetzt = () => { const b = bereich(); const j = uhrJetzt(); return k.datum === heuteIso() && !!b.beginn && !!b.ende && j > b.beginn && j < b.ende; };
  const schueler = () => {
    const l = (daten.anwesenheit?.schueler ?? []).slice();
    return sitz.sortieren(l, sitz.einstellungen()); // Klassenbuch-Einstellungen (Zahnrad)
  };
  const schuelerName = id => { const s = daten.anwesenheit?.schueler.find(x => x.id === id); return s ? `${s.name} ${s.vorname}` : ''; };
  const zeitVon = nr => zeiten.find(z => z.nr === nr) ?? {};

  function abschnitt(icon, titel, zahl, rechts, inhalt, klasse = '') {
    return `<section class="sd-abschnitt ${klasse}">
      <div class="sd-abschnitt-kopf">${icon}<span>${titel}</span>${zahl !== null ? `<span class="sd-zahl">${zahl}</span>` : ''}${rechts ? `<span class="ms-auto d-flex gap-3 align-items-center">${rechts}</span>` : ''}</div>
      <div class="sd-abschnitt-rumpf">${inhalt}</div></section>`;
  }

  function klassenbuchHtml() {
    const a = daten.anwesenheit;
    const darf = !!a?.darf;
    const sl = schueler();
    const sitzW = sitz.einstellungen();
    // gekoppelter Unterricht (Schüler*innen mehrerer Klassen): Klasse immer an der Kachel zeigen
    const nameW = new Set(sl.map(x => x.klasse)).size > 1 ? { ...sitzW, klasseZeigen: true } : sitzW;
    const kachel = s => {
      const f = fehlzeitVon(s.id);
      // Kacheln kennen nur anwesend/abwesend – Verspätung bzw. früher gegangen steht nur unten in der Liste (keine Minuten, keine eigene Farbe)
      const st = f && f.art !== 'verspaetet' && f.art !== 'vorzeitig' ? 'weg' : 'da';
      const befreit = daten.befreit?.has(s.id);
      const status = st === 'da' ? bildIcon('exact/status_present.svg', 'sd-statusbild') : `<span class="sd-statusbild weg">${KREUZ}</span>`;
      return `<div class="sd-kachel ${st} ${befreit && st === 'da' ? 'befreit' : ''} ${auswahl.has(s.id) ? 'gewaehlt' : ''}" data-sid="${s.id}" role="button" tabindex="0" aria-pressed="${auswahl.has(s.id)}" title="${befreit ? 'vom Unterricht befreit' : st === 'weg' ? 'abwesend' : 'anwesend'}">
        ${status}
        <span class="sd-avatar"><img src="${W}avatar-default-white.svg" alt=""></span>
        <span class="sd-name">${sitz.nameHtml(s, nameW)}</span>
        ${darf && daten.anwesenheit?.einstellungen?.direkteEingabe !== false ? `<button type="button" class="sd-umschalten" data-umschalten="${s.id}" title="${st === 'da' ? 'Als abwesend markieren' : 'Als anwesend markieren'}" aria-label="${st === 'da' ? 'Als abwesend markieren' : 'Als anwesend markieren'}">${st === 'da' ? KREUZ : HAKEN}</button>` : ''}
      </div>`;
    };
    const kacheln = sl.map(kachel).join('');
    const werkzeuge = `<button type="button" class="sd-werkzeug" data-werkzeug="mail" title="Mitteilung schreiben" aria-label="Mitteilung schreiben"><i class="bi bi-envelope"></i></button>
      <button type="button" class="sd-werkzeug" data-werkzeug="druck" title="Drucken" aria-label="Drucken"><i class="bi bi-printer"></i></button>
      <button type="button" class="sd-werkzeug" data-werkzeug="einst" title="Klassenbuch-Einstellungen" aria-label="Klassenbuch-Einstellungen"><i class="bi bi-gear"></i></button>`;
    const sitzUmschalter = sl.length ? `<span class="sp-seg klein sp-umschalter" role="radiogroup" aria-label="Ansicht der Schüler*innen">${[['liste', 'grid-3x3-gap', 'Liste'], ['sitzplan', 'easel', 'Sitzplan']]
      .map(([v, i, t]) => `<button type="button" role="radio" data-sitz-ansicht="${v}" class="${(sitzW.ansicht === 'sitzplan') === (v === 'sitzplan') ? 'an' : ''}" aria-checked="${(sitzW.ansicht === 'sitzplan') === (v === 'sitzplan')}"><i class="bi bi-${i}"></i>${t}</button>`).join('')}</span>` : '';
    const listeHtml = `<div class="sd-kacheln ${sitzW.richtung === 'spalten' ? 'sp-spalten' : ''}">${kacheln}</div>`;
    const sitzHinweis = `<div class="sp-a-hinweis"><i class="bi bi-easel"></i>Für diese Stunde ist noch kein Sitzplan hinterlegt.${sitz.darfIrgendwas(daten.sitz) ? ' <button type="button" class="sp-knopf primaer" data-sitz-bearbeiten>Sitzplan erstellen</button>' : ''}</div>`;
    const schuelerTeil = !a ? '<p class="small text-body-secondary">Anwesenheit kann nicht geladen werden.</p>'
      : !sl.length ? '<p class="small text-body-secondary mb-0">Für diese Klasse wurde keine Schülerliste aus UntPlan übertragen (UntPlanWeb → Einstellungen → „Schülerliste übertragen“).</p>'
      : `${darf ? '<div class="d-flex flex-wrap gap-2 mb-3"><button type="button" class="sd-pille klein" data-alle>Alle auswählen</button><button type="button" class="sd-pille klein" data-keine>Auswahl löschen</button></div>' : ''}
        ${sitzW.ansicht !== 'sitzplan' ? listeHtml : daten.sitz?.gueltig ? sitz.rasterHtml(daten.sitz, sl, kachel, sitzW) : sitzHinweis + listeHtml}
        ${darf ? `<div class="d-flex flex-wrap gap-2 mt-3">
          <button type="button" class="sd-pille klein grau" data-setzen="fehlt" ${auswahl.size ? '' : 'disabled'}>abwesend</button>
          <button type="button" class="sd-pille klein grau" data-setzen="zeitraum" ${auswahl.size ? '' : 'disabled'} title="Abwesenheit minutengenau erfassen (Verspätung, vorzeitig gegangen, Zeitraum)"><i class="bi bi-clock me-1"></i>Abwesenheit …</button>
          <button type="button" class="sd-pille klein grau" data-vermerk-auswahl ${auswahl.size ? '' : 'disabled'}>Klassenbucheintrag</button></div>` : ''}`;
    return `
      ${abschnitt(maskeIcon('klassenbuch/multiple-man-woman-2.svg'), 'Schüler*innen im Unterricht', sl.length, a ? sitzUmschalter + werkzeuge : '', schuelerTeil, 'kb-schueler')}
      ${lehrstoffHtml()}
      ${abwesendeHtml()}
      ${hausaufgabenHtml()}
      ${vermerkeHtml()}
      ${diensteHtml()}
      <div class="sd-abschnitt">${offen === 'ticket' ? ticketFormular() : '<button type="button" class="sd-pille klein" data-ticket>Ticket erstellen</button>'}</div>`;
  }

  /** Einträge der anderen Ebene: in der Einzelstunde der Blockeintrag (gilt mit), im Block die Einzelstunden-Einträge. */
  function ebenenHinweis(feld) {
    if (einzel) {
      const w = daten.blockEintrag?.[feld];
      return w ? `<p class="sd-text sd-ebene"><span class="sd-ebene-marke">Ganzer Block</span>${e(w)}</p>` : '';
    }
    return (daten.einzelEintraege ?? []).filter(x => x[feld]).map(x => `<p class="sd-text sd-ebene"><span class="sd-ebene-marke">${x.einzelstunde ?? x.stunde}. Stunde</span>${e(x[feld])}</p>`).join('');
  }

  /** Reiter „Schüler*innen“ (Entfall bzw. fremder Unterricht) im neuen Design: Abschnitt mit Anzahl, ruhige Tabelle, E-Mail-Adressen, Berichte. */
  function schuelerlisteHtml() {
    const sl = daten.schuelerliste;
    if (!sl) return '<div class="py-5 text-center text-body-secondary">Wird geladen …</div>';
    const ic = maskeIcon('klassenbuch/chair-1.svg');
    if (sl.fehler) return abschnitt(ic, 'Schüler*innen im Unterricht', null, '', `<p class="sd-text">${e(sl.fehler)}</p>`);
    const g = x => ({ m: 'männlich', w: 'weiblich', d: 'divers' })[String(x || '').toLowerCase()] ?? (x || '');
    const mails = sl.schueler.filter(x => x.email).map(x => x.email);
    const berichte = `<span class="position-relative"><button type="button" class="sd-pille klein" data-sl-berichte aria-haspopup="menu">Berichte <i class="bi bi-chevron-down"></i></button>
      <span class="sl-menue d-none" data-sl-menue role="menu"><button type="button" role="menuitem" data-sl-drucken>Drucken</button><button type="button" role="menuitem" data-sl-csv>CSV-Export</button></span></span>`;
    const inhalt = `<div class="sl-blatt">
        <p class="sl-kopf">Lehrkraft: ${e(sl.lehrer.join(', '))}, Fach: ${e(sl.fach || '')}, Klasse: ${e(sl.klassen.join(', '))}</p>
        <div class="nl-tabelle sl-tabelle"><table><thead><tr><th class="nr">Nr.</th><th>Familienname</th><th>Vorname</th><th>Geschlecht</th><th>Klasse</th></tr></thead>
          <tbody>${sl.schueler.map((x, i) => `<tr><td class="nr">${i + 1}</td><td class="nl-name">${e(x.name)}</td><td>${e(x.vorname)}</td><td>${e(g(x.geschlecht))}</td><td><span class="nl-tag">${e(x.klasse)}</span></td></tr>`).join('')
            || '<tr><td colspan="5" class="text-body-secondary">Keine Schüler*innen</td></tr>'}</tbody></table></div>
        <details class="sl-mails"><summary><i class="bi bi-envelope" aria-hidden="true"></i>E-Mail-Adressen (${mails.length})</summary>${mails.length
          ? `<p>${e(mails.join('; '))}</p><a class="sd-pille klein" href="mailto:?bcc=${encodeURIComponent(mails.join(','))}">E-Mail an alle</a>` : '<p>Keine E-Mail-Adressen hinterlegt.</p>'}</details>
      </div>`;
    return abschnitt(ic, 'Schüler*innen im Unterricht', sl.schueler.length, berichte, inhalt);
  }

  function lehrstoffHtml() {
    const wert = daten.eintrag?.thema;
    const stift = daten.darf ? '<button type="button" class="sd-stift" data-bearbeiten="thema" title="Lehrstoff bearbeiten" aria-label="Lehrstoff bearbeiten"><i class="bi bi-pencil"></i></button>' : '';
    // Die Unterrichtsform (Lehrform) wird im Klassenbuch nicht angezeigt
    const zusatz = daten.eintrag?.anmerkung ? `Anmerkung: ${daten.eintrag.anmerkung}` : '';
    const hinweis = ebenenHinweis('thema');
    // wie in der Vorlage: Lehrstoff direkt auf der Seite eingeben – Klick auf den Text bzw. den Hinweis öffnet ein Eingabefeld mit
    // „Speichern“ (erst nach einer Änderung aktiv) und „Abbrechen“; der Stift öffnet weiterhin den Dialog (Lehrstoff aus Vorwochen, Lehrform)
    const text = daten.darf
      ? (lehrstoffInline
        ? `<div class="sd-lehrstoff-inline"><input class="form-control sd-eingabe" data-lehrstoff-feld maxlength="2000" value="${e(wert ?? '')}" aria-label="Lehrstoff">
            <div class="sd-lehrstoff-knoepfe"><button type="button" class="sd-pille klein primaer" data-lehrstoff-speichern disabled>Speichern</button>
            <button type="button" class="sd-pille klein" data-lehrstoff-abbrechen>Abbrechen</button></div></div>`
        : `<button type="button" class="sd-lehrstoff-klick ${wert ? 'mit-text' : ''}" data-lehrstoff-inline>${wert ? e(wert) : 'Klicken Sie hier, um den Lehrstoff einzugeben.'}</button>`)
      : '';
    const inhalt = (text || (wert ? `<p class="sd-text">${e(wert)}</p>` : einzel && hinweis ? '' : `<p class="sd-text text-body-tertiary">${einzel ? 'Kein Lehrstoff für diese Stunde eingetragen' : 'Kein Lehrstoff eingetragen'}</p>`))
      + (zusatz ? `<p class="sd-text small text-body-secondary mt-1">${e(zusatz)}</p>` : '') + hinweis;
    return abschnitt(maskeIcon('klassenbuch/common-file-text.svg'), 'Lehrstoff', null, stift, inhalt);
  }

  function abwesendeHtml() {
    const a = daten.anwesenheit;
    if (!a) return '';
    const sl = a.schueler ?? [];
    const name = id => { const s = sl.find(x => x.id === id); return s ? `${s.name} ${s.vorname}` : ''; };
    const grundText = g => { const x = daten.gruende.find(y => y.kurz === g); return x ? x.kurz : g; };
    const b = bereich();
    const vonStunde = zeitVon(b.von), bisStunde = zeitVon(b.bis);
    const fruehere = zeiten.some(z => z.nr < b.von);
    const zeilen = [
      ...(a.fehlzeiten ?? []).map(f => ({ f, vor: false })),
      ...(a.vorstunden ?? []).map(f => ({ f, vor: true })),
      // Einstellung „Alle Abwesenheiten des Tages anzeigen“: Abwesenheiten späterer Stunden (nur zur Information)
      ...(a.weitere ?? []).map(f => ({ f, vor: true, spaeter: true })),
    ];
    const reihe = ({ f, vor, spaeter }) => {
      const sv = vor ? zeitVon(f.stunde) : vonStunde;
      // minutengenau: Zeitraum der ganzen Abwesenheit (vom Server), sonst aus der Stunde
      const beginn = !vor && f.vonZeit ? f.vonZeit : (sv.beginn || b.beginn || '');
      const ende = vor ? (zeitVon(f.stunde).ende || '') : f.bisZeit ? f.bisZeit : (bisStunde.ende || b.ende || '');
      const vonD = !vor && f.vonDatum ? f.vonDatum : (f.datum || k.datum), bisD = !vor && f.bisDatum ? f.bisDatum : (f.datum || k.datum);
      const anfang = !vor && f.art === 'fehlt' && fruehere && a.darf
        ? `<button type="button" class="sd-kreisknopf klein" data-tagesbeginn="${f.schuelerId}" title="Abwesenheit auf Tagesbeginn verlängern" aria-label="Abwesenheit auf Tagesbeginn verlängern"><i class="bi bi-arrow-bar-left"></i></button>` : '';
      const schluss = vor && !spaeter && a.darf
        ? `<button type="button" class="sd-kreisknopf klein" data-bisende="${f.schuelerId}" title="Abwesenheit bis Stundenende verlängern" aria-label="Abwesenheit bis Stundenende verlängern"><i class="bi bi-arrow-bar-right"></i></button>` : '';
      const st = { offen: 'offen', entschuldigt: 'entschuldigt', unentschuldigt: 'nicht entschuldigt' }[f.status] ?? '';
      const farbe = { offen: 'gelb', entschuldigt: 'gruen', unentschuldigt: 'rot' }[f.status] ?? 'grau';
      const label = spaeter ? '<span class="nl-chip grau">spätere Stunde</span>' : vor ? '<span class="nl-chip grau">Vorstunde</span>' : st ? `<span class="nl-chip ${farbe}">${st}</span>` : '';
      // hinter dem Status kein Zusatz zu Verspätung bzw. vorzeitigem Gehen (Art und Zeit ergeben sich aus Von und Bis)
      const zusatz = spaeter ? `${f.stunde}. Stunde` : vor ? 'verlängern' : '';
      // Minuten der Verspätung nicht als Text wiederholen, sie ergeben sich aus Von und Bis
      const abwText = (f.text ?? f.bemerkung ?? '').replace(/^(verspätet|vorzeitig gegangen) \d+ min\b[,;.]?\s*/i, '');
      return `<tr class="${vor ? 'vorstunde' : ''} ${abwAuswahl.has(f.schuelerId) ? 'nl-gewaehlt' : ''}">
        <td class="nl-wahl">${spaeter ? '' : `<input type="checkbox" class="nl-rund" data-abw="${f.schuelerId}" ${abwAuswahl.has(f.schuelerId) ? 'checked' : ''} aria-label="${e(name(f.schuelerId))} auswählen">`}</td>
        <td class="sd-abw-name">${e(name(f.schuelerId))}</td>
        <td class="text-nowrap">${anfang}${datumDe(vonD)} <span class="sd-abw-zeit">${e(beginn)}</span></td>
        <td class="text-nowrap">${datumDe(bisD)} <span class="sd-abw-zeit">${e(ende)}</span>${schluss}</td>
        <td>${e(grundText(f.grund) || '–')}</td>
        <td class="text-nowrap">${label}${zusatz ? `<span class="sd-abw-zusatz">${e(zusatz)}</span>` : ''}</td>
        <td class="nl-text sd-abw-text" title="${e(abwText)}">${e(abwText)}</td>
        <td class="text-end text-nowrap">${a.darf && !vor && f.art === 'fehlt' && laeuftJetzt() ? `<button type="button" class="sd-kreisknopf sd-aufgestanden-rund" data-aufgestanden="${f.schuelerId}" title="Aufgestanden" aria-label="Aufgestanden: ${e(name(f.schuelerId))} ab jetzt anwesend">${BETT_AUF}</button>` : ''}${a.darf && !vor ? `<button type="button" class="sd-kreisknopf" data-abw-bearbeiten="${f.schuelerId}" title="Abwesenheit bearbeiten" aria-label="Abwesenheit von ${e(name(f.schuelerId))} bearbeiten"><i class="bi bi-pencil"></i></button>` : ''}</td></tr>`;
    };
    const n = zeilen.length;
    const tabelle = n ? `<div class="nl-tabelle sd-abw"><table>
        <thead><tr><th class="nl-wahl"><input type="checkbox" class="nl-rund" data-abw-alle aria-label="Alle auswählen" title="Alle auswählen" ${abwAuswahl.size && abwAuswahl.size === n ? 'checked' : ''}></th>
          <th>Schüler*in</th><th>Von</th><th>Bis</th><th>Grund</th><th>Status</th><th>Text</th><th class="text-end"><span class="visually-hidden">Bearbeiten</span></th></tr></thead>
        <tbody>${zeilen.map(reihe).join('')}</tbody></table>
        <div class="nl-fuss"><span class="sd-abw-anzahl">${n} ${n === 1 ? 'Element' : 'Elemente'}</span>
          ${a.darf ? `<button type="button" class="nl-knopf ms-auto" data-verlaengern ${abwAuswahl.size ? '' : 'disabled'}><i class="bi bi-arrow-left-right"></i> Verlängern</button>` : ''}</div></div>`
      : '<p class="sd-text small">Keine Abwesenheiten vorhanden</p>';
    return abschnitt(maskeIcon('klassenbuch/chair-1.svg'), 'Abwesende Schüler*innen', (a.fehlzeiten ?? []).length, '', tabelle);
  }

  /** Hausaufgabe als ruhige Zeile; Klick öffnet das Detailfenster (Bearbeiten/Löschen/Erledigt für die Lehrkraft). */
  function hausaufgabeZeile(h) {
    const ebene = istBlock() && h.unterricht === kbU() && h.datum === k.datum
      ? (h.einzelstunde && !einzel ? `<span class="sd-ebene-marke">${h.einzelstunde}. Stunde</span>` : !h.einzelstunde && einzel ? '<span class="sd-ebene-marke">Ganzer Block</span>' : '') : '';
    return `<button type="button" class="kb-hw klickbar ${h.erledigt ? 'erledigt' : ''}" data-hw-details="${h.id}" title="Details anzeigen">${ebene}${h.faellig ? `<span class="faellig">bis ${datumDe(h.faellig)}</span>` : ''}<span class="text">${e(h.text)}</span>${h.bemerkung ? `<small>${e(h.bemerkung)}</small>` : ''}
      ${h.erledigt ? '<i class="bi bi-check-circle-fill kb-hw-ok" title="Erledigt" aria-label="Erledigt"></i>' : ''}<i class="bi bi-chevron-right kb-hw-pfeil" aria-hidden="true"></i></button>`;
  }

  function hausaufgabenHtml() {
    const hw = daten.hausaufgaben;
    const plus = hw.darf ? `<button type="button" class="sd-plus" data-hw-neu title="Neue Hausaufgabe" aria-label="Neue Hausaufgabe">${PLUS_SYM}</button>` : '';
    const liste = hw.liste.length ? hw.liste.map(hausaufgabeZeile).join('') : '<p class="sd-text small">Keine Hausaufgaben vorhanden</p>';
    const faellig = hw.faellig.length ? `<div class="kb-hw-faellig"><div class="small fw-semibold mb-1">Fällige Hausaufgaben</div>${hw.faellig.map(hausaufgabeZeile).join('')}</div>` : '';
    return abschnitt(maskeIcon('klassenbuch/common-file-text-home-kopie.svg'), 'Hausaufgaben', hw.liste.length || null, plus, liste + faellig);
  }

  function vermerkeHtml() {
    const v = daten.vermerke;
    const plus = kollegium ? `<button type="button" class="sd-plus" data-vermerk-neu title="Klassenbucheintrag erfassen" aria-label="Klassenbucheintrag erfassen">${PLUS_SYM}</button>` : '';
    const kurz = (t, n) => t.length > n ? t.slice(0, n - 1) + '…' : t;
    const tabelle = v.length ? `<div class="table-responsive"><table class="alt-liste kb-eintraege"><tbody>${v.map(x => `<tr title="${e(x.text)}">
        <td>${e(x.schuelerId ? schuelerName(x.schuelerId) || '–' : 'Klasse ' + x.klasse)}</td><td>${datumDe(x.datum)}</td><td>${e(x.zeit || (x.erstellt || '').slice(11, 16))}</td>
        <td>${e((x.art || '').slice(0, 3))}</td><td class="text">${e(kurz(x.text, 30))}</td><td>${e(x.lehrer)}</td></tr>`).join('')}</tbody></table></div>`
      : '<p class="sd-text small">Keine Klassenbucheinträge vorhanden</p>';
    return abschnitt(maskeIcon('class_register_entries.svg'), 'Klassenbucheinträge', v.length, plus, tabelle);
  }

  /** Klassendienste der Stunde in der Optik der Seite Klassendienste: je Dienst eine Zeile mit Symbol, Zeitraum und Schüler*innen-Chips. */
  function diensteHtml() {
    const d = daten.dienste;
    const ini = n => String(n || '').split(/[\s,]+/).filter(Boolean).slice(0, 2).map(x => x[0]).join('').toUpperCase();
    const kurz = iso => { const [, m, t] = iso.split('-'); return `${Number(t)}.${Number(m)}.`; };
    const gruppen = [];
    for (const z of d) {
      const g = gruppen.find(x => x.dienstId === z.dienstId && x.von === z.von && x.bis === z.bis && x.klasse === z.klasse);
      if (g) g.eintraege.push(z); else gruppen.push({ dienstId: z.dienstId, dienst: z.dienst, von: z.von, bis: z.bis, klasse: z.klasse, text: z.text, eintraege: [z] });
    }
    const mehrereKlassen = new Set(gruppen.map(g => g.klasse)).size > 1;
    const inhalt = gruppen.length ? `<div class="kb-kd">${gruppen.map(g => `<div class="kb-kd-zeile" title="${e(g.dienst)}${g.text ? ': ' + e(g.text) : ''}">
        <span class="kd-dienst"><span class="kd-symbol"><i class="bi bi-person-gear"></i></span><span><b>${e(g.dienst)}</b><small>${g.von === g.bis ? kurz(g.von) : `${kurz(g.von)} – ${kurz(g.bis)}`}${mehrereKlassen ? `, ${e(g.klasse)}` : ''}${g.text ? `, ${e(g.text)}` : ''}</small></span></span>
        <span class="kd-schueler">${g.eintraege.map(z => `<span class="kd-person"><span class="kd-avatar">${e(ini(z.schueler))}</span>${e(z.schueler)}</span>`).join('')}</span></div>`).join('')}</div>`
      : '<p class="sd-text small mb-0">Für diesen Tag ist niemand eingeteilt.</p>';
    const kl = klassenListe()[0];
    const rechts = kl ? `<a class="sd-link-klein" href="#/dienste/${encodeURIComponent(kl)}/alle/liste" data-dienste-link>Klassendienste</a>` : '';
    return abschnitt(maskeIcon('class_services.svg'), 'Klassendienste', gruppen.length || null, rechts, inhalt);
  }

  function ticketFormular() {
    return `<div class="kb-editor"><div class="kb-editor-titel">Ticket erstellen</div>
      <p class="small text-body-secondary mb-2">Das Ticket geht als Mitteilung an Schulleitung und Administration.</p>
      <textarea class="form-control form-control-sm mb-2" rows="3" data-ticket-text placeholder="Beschreibung der Aufgabe"></textarea>
      <div class="d-flex gap-2"><button type="button" class="sd-pille klein primaer" data-ticket-senden>Senden</button><button type="button" class="sd-pille klein" data-zu>Abbrechen</button></div></div>`;
  }

  // ---------------------------------------------------------------- Details (nur das Nötige wie im Original)

  /** Name der Prüfung (ältere Pakete ohne Termin: Bezeichnung aus Art und Text). */
  function pruefungName() { return k.pruefung || k.pruefungDetails || [k.art, k.text].filter(Boolean).join(': '); }

  /** Blatt „Prüfung“ wie in der Vorlage: NAME, darunter BESCHREIBUNG (leere Felder entfallen). */
  function pruefungDialog() {
    const felder = [['Name', pruefungName()], ['Beschreibung', k.pruefungBeschreibung || '']].filter(([, w]) => w);
    kbDialog({ titel: 'Prüfung', breite: 's', wurzel: el, klasse: 'sd-pruefung-blatt',
      inhalt: felder.map(([n, w]) => `<div class="sd-pruefung-feld"><div class="sd-pruefung-name">${n}</div><div class="sd-pruefung-wert">${e(w)}</div></div>`).join('') });
  }

  function detailsHtml() {
    if (k.aufsicht) return aufsichtDetailsHtml();
    const ein = daten.eintrag;
    const reihe = (ic, titel, inhalt) => `<div class="sd-detail">${ic}<div class="flex-grow-1"><div class="sd-detail-titel">${titel}</div>${inhalt}</div></div>`;
    const datei = maskeIcon('klassenbuch/common-file-text.svg');
    const teile = [];
    const unterricht = imKlassenbuch();
    // wie im Original (Vorlage 325) auch bei entfallenen Stunden: „Findet online statt“ ganz oben
    if (unterricht) teile.push(onlineHtml(ein));
    // Raumbuchung (Räume mit Ersetzen/Löschen/„+“) nur in eigenen Stunden bzw. für die Administration in allen Stunden
    if (darfRaum()) {
      const raeume = kuerzel(k.raeume.filter(w => w.k));
      teile.push(`<div class="sd-detail sd-raeume">${maskeIcon('shared_roomEntity.svg')}<div class="d-flex flex-wrap align-items-center gap-2">
        ${raeume.map(x => `<div class="sd-raumchip"><button type="button" class="sd-chipknopf" data-raum-menue="${e(x)}" aria-haspopup="menu" aria-expanded="false">${e(x)}</button>
          <div class="sd-raummenue d-none" role="menu" data-menue-fuer="${e(x)}"><button type="button" role="menuitem" data-raum-ersetzen="${e(x)}">Ersetzen</button>
          <button type="button" role="menuitem" data-raum-loeschen="${e(x)}">Löschen</button></div></div>`).join('')}
        <button type="button" class="sd-raum-plus" data-raum-plus title="Raum hinzufügen" aria-label="Raum hinzufügen">${PLUS_SYM}</button></div></div>`);
    }
    // nicht bestätigte Buchung (Vorlage): „Buchung (Art)“ mit der Bezeichnung und „Information zur Stunde“
    if (k.unbestaetigt) {
      const art = (k.art || '').replace(/^Raumbuchung\s*/i, '').replace(/^\((.*)\)$/, '$1') || 'Raumbuchung';
      teile.push(reihe(maskeIcon('tasks.svg'), `Buchung (${e(art)})`, `<p class="sd-text">${e(k.text || '')}</p>`));
      if (k.text) teile.push(reihe('<i class="bi bi-info-circle sd-detail-symbol" aria-hidden="true"></i>', 'Information zur Stunde', `<p class="sd-text sd-grau">${e(k.text)}</p>`));
    }
    const vertretung = k.text && !k.unbestaetigt && (k.fach || k.status !== 'veranstaltung') ? k.text : '';
    if (vertretung && k.status !== 'klausur') teile.push(reihe(datei, k.fach ? 'Vertretungstext' : 'Bezeichnung', `<p class="sd-text">${e(vertretung)}</p>`));
    // Fachänderung (zusätzliche Unterrichtsstunde mit neuem Fach) wie in der Vorlage: der Text zusätzlich als Information zur Stunde
    if (vertretung && k.zusaetzlich && k.fachAlt && k.status !== 'klausur') teile.push(reihe('<i class="bi bi-info-circle sd-detail-symbol" aria-hidden="true"></i>', 'Information zur Stunde', `<p class="sd-text">${e(vertretung)}</p>`));
    // Veranstaltung: der Name steht nur hier (oben im Kopf keine Bezeichnung)
    if (k.status === 'veranstaltung' && !k.fach && (k.text || k.art)) teile.push(reihe(datei, 'Information zur Stunde', `<p class="sd-text">${e(k.text || k.art)}</p>`));
    // Prüfung wie in der Vorlage: Zeile mit dem Namen, Klick zeigt Name und Beschreibung; ein vom Planer eingegebener Text steht darunter
    // als Information zur Stunde
    if (k.status === 'klausur') {
      teile.push(reihe(datei, 'Prüfung', `<button type="button" class="sd-pruefung-link" data-pruefung-info aria-haspopup="dialog">
        <span>${e(pruefungName())}</span><i class="bi bi-chevron-right" aria-hidden="true"></i></button>`));
      if (k.pruefung && k.text) teile.push(reihe('<i class="bi bi-info-circle sd-detail-symbol" aria-hidden="true"></i>', 'Information zur Stunde', `<p class="sd-text">${e(k.text)}</p>`));
    }
    const stoffHinweis = ebenenHinweis('thema');
    if (ein?.thema || stoffHinweis) teile.push(reihe(datei, 'Lehrstoff', (ein?.thema ? `<p class="sd-text">${e(ein.thema)}</p>` : '') + stoffHinweis));
    const hw = daten.hausaufgaben;
    if (hw.faellig.length) teile.push(reihe(maskeIcon('exact/homework.svg'), 'Fällige Hausaufgaben', hw.faellig.map(hausaufgabeZeile).join('')));
    if (hw.liste.length) teile.push(reihe(maskeIcon('exact/homework.svg'), 'Hausaufgaben', hw.liste.map(hausaufgabeZeile).join('')));
    if (unterricht) {
      // Einzelstunde: nur ihre eigenen Notizen (die des Blocks stehen als Hinweis darunter); Block: Karte nur ohne Einzelstunden-Einträge als Ersatz
      const ersatz = einzel || daten.einzelEintraege?.length;
      teile.push(notizFeld('notizSchueler', 'Notizen für Schüler*innen', ein ? ein.notizSchueler : ersatz ? '' : k.notizSchueler, ebenenHinweis('notizSchueler')));
      if (kollegium) teile.push(notizFeld('notiz', 'Notizen für Lehrkräfte', ein ? ein.notiz : ersatz ? '' : k.notizLehrer, ebenenHinweis('notiz')));
    }
    const html = teile.filter(Boolean).join('');
    return html || '<div class="sd-leer"><b>Keine weiteren Details</b><span>Zu dieser Stunde gibt es keine zusätzlichen Informationen</span></div>';
  }

  /**
   * Details einer Pausenaufsicht: Vertretungstext der Aufsichtsvertretung, Anlass einer offenen bzw. entfallenen Aufsicht und die
   * Bezeichnung des Aufsichtsbereichs; ohne Angaben der Hinweis „Keine weiteren Details“.
   */
  function aufsichtDetailsHtml() {
    const a = k.aufsicht;
    const reihe = (ic, titel, text) => `<div class="sd-detail">${ic}<div class="flex-grow-1"><div class="sd-detail-titel">${titel}</div><p class="sd-text">${e(text)}</p></div></div>`;
    const datei = maskeIcon('klassenbuch/common-file-text.svg');
    const info = '<i class="bi bi-info-circle sd-detail-symbol" aria-hidden="true"></i>';
    const teile = [];
    if (a.text) teile.push(reihe(datei, 'Vertretungstext', a.text));
    if (a.status === 'offen' || (a.status === 'vertreten' && /^[?]+$/.test(a.lehrer || '')))
      teile.push(reihe(info, 'Vertretung offen', a.grund ? `Anlass: ${a.grund}` : 'Für diese Aufsicht ist noch keine Vertretung eingetragen.'));
    if (a.status === 'entfall') teile.push(reihe(info, 'Aufsicht entfällt', a.grund || 'Diese Pausenaufsicht findet nicht statt.'));
    return teile.join('') || '<div class="sd-leer"><b>Keine weiteren Details</b><span>Zu dieser Pausenaufsicht gibt es keine zusätzlichen Informationen</span></div>';
  }

  /**
   * „Findet online statt“: Lehrkräfte der Stunde (bzw. Administration) schalten um und hinterlegen den Link zur Videokonferenz;
   * alle anderen sehen den Hinweis und – falls hinterlegt – „Online-Unterricht beitreten“ (neuer Tab).
   */
  /** Schalter „Findet online statt“ im Portal-Stil: graue Spur (aus), orange Spur (an), weißer Knopf mit sanftem Schatten. */
  const onlineSchalter = (an, attr = '') => `<label class="sd-schalter" for="sd-online"><span class="sd-detail-titel">Findet online statt</span>
      <input type="checkbox" role="switch" id="sd-online" ${attr} ${an ? 'checked' : ''}><span class="sd-schalter-spur" aria-hidden="true"></span></label>`;

  function onlineHtml(ein) {
    // Findet der ganze Block online statt, gilt das auch für jede Einzelstunde (nur Anzeige)
    const blockOnline = einzel && daten.blockEintrag?.online;
    if (blockOnline) ein = daten.blockEintrag;
    const online = ein ? !!ein.online : !einzel && !!k.online;
    const link = (ein ? ein.onlineLink : einzel ? '' : k.onlineLink) || '';
    const beitreten = online && sichererLink(link)
      ? `<a class="sd-online-link" href="${e(link)}" target="_blank" rel="noopener noreferrer" data-online-beitreten><span class="u-sym wu sd-online-link-sym" style="--wu:url(${W}klassenbuch/online_lesson.svg)" aria-hidden="true"></span>Online-Unterricht beitreten</a>` : '';
    const ic = maskeIcon('klassenbuch/online_lesson.svg');
    if (!kollegium || !daten.darf || blockOnline) {
      if (!online) return kollegium ? `<div class="sd-detail sd-online">${ic}<div class="flex-grow-1">${onlineSchalter(false, 'disabled')}</div></div>` : '';
      return `<div class="sd-detail sd-online">${ic}<div class="flex-grow-1"><div class="sd-detail-titel">Findet online statt${blockOnline ? ' <span class="sd-ebene-marke">Ganzer Block</span>' : ''}</div>
          ${beitreten || '<p class="sd-text sd-online-ohne">Es wurde noch kein Link zum Online-Unterricht hinterlegt.</p>'}</div></div>`;
    }
    return `<div class="sd-detail sd-online">${ic}<div class="flex-grow-1">
        ${onlineSchalter(online, 'data-online')}
        ${online ? `<div class="sd-online-feld">
          <div class="sd-eingabe-huelle"><input type="url" class="form-control sd-notiz sd-eingabe" id="sd-online-link" data-online-link inputmode="url" maxlength="1000" placeholder="Url hier eingeben" value="${e(link)}" aria-label="Link zum Online-Unterricht (Videokonferenz)"><div class="sd-eingabe-knoepfe d-none" data-knoepfe><button type="button" class="sd-pille klein" data-abbrechen-eingabe>Abbrechen</button><button type="button" class="sd-pille klein primaer" data-speichern-eingabe>Speichern</button></div></div>
          <div class="invalid-feedback d-block d-none" data-online-fehler>Bitte einen gültigen Link mit http:// oder https:// angeben.</div>
          ${beitreten ? `<div class="mt-2">${beitreten}</div>` : ''}</div>` : ''}</div></div>`;
  }

  function notizFeld(feld, titel, wert, hinweis = '') {
    const ic = maskeIcon('klassenbuch/common-file-text.svg');
    if (!daten.darf && !daten.darfNotizen) return wert || hinweis ? `<div class="sd-detail">${ic}<div><div class="sd-detail-titel">${titel}</div>${wert ? `<p class="sd-text">${e(wert)}</p>` : ''}${hinweis}</div></div>` : '';
    return `<div class="sd-detail">${ic}<div class="flex-grow-1"><div class="sd-detail-titel">${titel}</div>${hinweis}
      <div class="sd-eingabe-huelle"><textarea class="form-control sd-notiz sd-eingabe" rows="2" data-notiz="${feld}" ${einzel ? `placeholder="Nur für die ${einzel}. Stunde"` : ''} aria-label="${titel}">${e(wert ?? '')}</textarea><div class="sd-eingabe-knoepfe d-none" data-knoepfe><button type="button" class="sd-pille klein" data-abbrechen-eingabe>Abbrechen</button><button type="button" class="sd-pille klein primaer" data-speichern-eingabe>Speichern</button></div></div></div></div>`;
  }

  // ---------------------------------------------------------------- Prüfung erstellen

  let pruefungSchueler = null;
  function pruefungHtml() {
    const sl = daten.anwesenheit?.schueler ?? [];
    if (!pruefungSchueler) pruefungSchueler = new Set(sl.map(s => s.id));
    const max = Math.max(k.bis + 3, 10);
    const std = (n, w) => `<select class="form-select" name="${n}">${Array.from({ length: max }, (_, i) => i + 1).map(x => `<option value="${x}" ${x === w ? 'selected' : ''}>${x}.</option>`).join('')}</select>`;
    return `<div class="sd-formular">
      <label>Name</label><input class="form-control" name="name" value="${e(k.fach || '')}">
      <label>Text</label><input class="form-control" name="text">
      <label>Prüfungsart</label><select class="form-select" name="art"><option value=""></option>${PRUEFUNGSARTEN.map(a => `<option value="${e(a.name)}">${e(a.name)}${a.schema ? ` (${e(a.schema)})` : ''}</option>`).join('')}</select>
      <label data-ns hidden>Notenschema</label><div data-ns hidden><select class="form-select" name="notenschema"><option value="">Individuell (im Text beschreiben)</option>${NOTENSCHEMEN.map(n => `<option value="${e(n.name)}">${e(n.name)}</option>`).join('')}</select>
        <div class="small text-body-secondary mt-1">Für diese Prüfungsart ist kein Notenschema hinterlegt. Bitte wählen Sie ein Notenschema für diese Prüfung.</div></div>
      <label>Datum</label><div class="d-flex flex-wrap gap-2 align-items-center"><input type="date" class="form-control" style="width:auto" name="datum" value="${k.datum}">
        <span class="small">Stunde</span><div style="width:90px">${std('von', k.von)}</div><span>bis</span><div style="width:90px">${std('bis', k.bis)}</div></div>
      <label>Raum</label><input class="form-control" name="raeume" value="${e(kuerzel(k.raeume).join(', '))}">
      <label>Zugewiesene Lehrkraft</label><input class="form-control" name="aufsicht" value="${e(kuerzel(k.lehrer).join(', '))}">
      <label>Schüler*innen</label><div class="sd-chips">${sl.length ? sl.map(s => `<button type="button" class="sd-chip ${pruefungSchueler.has(s.id) ? 'an' : ''}" data-chip="${s.id}">${e(s.name)} ${e(s.vorname)}</button>`).join('')
        : `<span class="small text-body-secondary">Klasse(n) ${e(kuerzel(k.klassen).join(', '))}</span>`}</div>
    </div>`;
  }

  // ---------------------------------------------------------------- Speichern

  async function anwesenheitSpeichern(neu) {
    const eintraege = [...neu].map(([schuelerId, f]) => ({ schuelerId, art: f.art, minuten: f.minuten || 5, bemerkung: f.bemerkung ?? '', grund: f.grund ?? '', restTag: f.restTag ?? null, von: f.von ?? null, bis: f.bis ?? null }));
    try {
      await senden('/api/app/klassenbuch/anwesenheit', { datum: k.datum, stunde: k.von, unterricht: kbU(), eintraege, ...eb() }, 'PUT');
      await anwesenheitNeu();
      geaendert = true;
    } catch (err) { toast(err.message, true); }
    zeichnen();
  }

  async function anwesenheitNeu() {
    daten.anwesenheit = await holen(`/api/app/klassenbuch/anwesenheit?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}${ep()}`);
  }

  // bisherige Abwesenheiten der Stunde mit ihrem minutengenauen Fenster (bleiben beim Speichern anderer Schüler*innen erhalten)
  const fzKarte = () => new Map((daten.anwesenheit?.fehlzeiten ?? []).map(f => [f.schuelerId, { art: f.art, minuten: f.minuten, bemerkung: f.text ?? f.bemerkung, grund: f.grund, von: f.beginn || null, bis: f.ende || null }]));

  async function eintragSpeichern(aenderung) {
    const alt = daten.eintrag ?? {};
    const neu = { thema: alt.thema ?? '', hausaufgabe: alt.hausaufgabe ?? '', faellig: alt.faellig ?? null, notiz: alt.notiz ?? '', notizSchueler: alt.notizSchueler ?? '', ...aenderung };
    try {
      const lk = kuerzel(k.lehrer);
      daten.eintrag = await senden('/api/app/klassenbuch/stunde', { datum: k.datum, stunde: k.von, unterricht: kbU(), ...neu, faellig: neu.faellig || null, lehrer: lk.length === 1 ? lk[0] : null, ...eb() }, 'PUT');
      if (einzel) daten.einzelstunden = (daten.einzelstunden ?? []).map(z => z.stunde === einzel ? { ...z, eintrag: true } : z);
      else daten.blockEintrag = daten.eintrag;
      geaendert = true;
      toast('Gespeichert.');
      return true;
    } catch (err) { toast(err.message, true); return false; }
  }

  async function hausaufgabenNeu() {
    daten.hausaufgaben = await holen(`/api/app/klassenbuch/hausaufgabenliste?datum=${k.datum}&stunde=${k.von}&bis=${k.bis}&unterricht=${kbU()}&fach=${encodeURIComponent(k.fach || '')}&klassen=${encodeURIComponent(klassenListe().join(','))}${ep()}`);
    geaendert = true;
  }

  async function verlaengern(ids, bis) {
    try {
      await senden('/api/app/klassenbuch/abwesenheit/verlaengern', { datum: k.datum, stunde: k.von, unterricht: kbU(), schuelerIds: ids, bis, ...eb() });
      await anwesenheitNeu();
      abwAuswahl.clear();
      geaendert = true;
      toast(bis === 'tagesbeginn' ? 'Abwesenheit auf Tagesbeginn verlängert.' : 'Abwesenheit bis Stundenende verlängert.');
    } catch (err) { toast(err.message, true); }
    zeichnen();
  }

  // ---------------------------------------------------------------- Ereignisse

  // ---------------------------------------------------------------- Sitzplan: Klassenbuch-Einstellungen (Zahnrad) und Editor

  function sitzEditor() {
    if (!daten.sitz) { toast('Der Sitzplan kann nicht geladen werden.', true); return; }
    const kx = sitz.kontextVon(k);
    sitz.editorOeffnen({
      wurzel: el, d: daten.sitz, kontext: { ...kx, klasse: daten.sitz.kontext?.klasse ?? null }, titel: 'Sitzplan',
      untertitel: [kuerzel(k.klassen).join(', '), k.fach, kuerzel(k.lehrer).join(', '), kuerzel(k.raeume).join(', ')].filter(Boolean).join(' | '),
      onGespeichert: async () => {
        daten.sitz = await sitz.stundeLaden(kx).catch(() => null);
        sitz.einstellungenSpeichern({ ...sitz.einstellungen(), ansicht: 'sitzplan' });
        zeichnen();
      },
    });
  }
  function sitzEinstellungen() {
    sitz.einstellungenPanel({ wurzel: el, onAendern: () => zeichnen(), sitzplan: { darf: sitz.darfIrgendwas(daten.sitz), onOeffnen: sitzEditor } });
  }

  function binden() {
    const q = s => box.querySelector(s);
    const alle = (s, f) => box.querySelectorAll(s).forEach(f);
    if (reiter === 'pruefung') { notenschemaBinden(box); raumwahl(box.querySelector('[name=raeume]'), { wurzel: box, unterricht: k.unterricht }); }
    box.onclick = ev => {
      if (!ev.target.closest('.sd-raumchip')) box.querySelectorAll('.sd-raummenue').forEach(x => x.classList.add('d-none'));
      if (!ev.target.closest('.sd-blockwahl')) { box.querySelector('.sd-blockwahl-menue')?.classList.add('d-none'); box.querySelector('[data-blockwahl]')?.setAttribute('aria-expanded', 'false'); }
    };
    // Ganzer Block / Einzelstunde
    const blockKnopf = q('[data-blockwahl]'), blockMenue = q('.sd-blockwahl-menue');
    if (blockKnopf) {
      const menue = auf => { blockMenue.classList.toggle('d-none', !auf); blockKnopf.setAttribute('aria-expanded', String(auf)); if (auf) blockMenue.querySelector('.an')?.focus(); };
      blockKnopf.onclick = ev => { ev.stopPropagation(); menue(blockMenue.classList.contains('d-none')); };
      blockMenue.onkeydown = ev => { if (ev.key === 'Escape') { ev.stopPropagation(); menue(false); blockKnopf.focus(); } };
      alle('[data-einzel]', b => b.onclick = async () => {
        const neu = Number(b.dataset.einzel) || null;
        menue(false);
        if (neu === einzel) return;
        einzel = neu; auswahl.clear(); abwAuswahl.clear(); offen = null; hwBearbeiten = null;
        box.querySelector('.sd-rumpf').innerHTML = '<div class="py-5"></div>';
        await laden();
        zeichnen();
      });
    }
    alle('[data-reiter]', b => b.onclick = async () => {
      if (reiter === 'pruefung' || reiter === 'raum') return;
      reiter = b.dataset.reiter; offen = null;
      if (reiter === 'schueler' && !daten.schuelerliste) {
        zeichnen();
        try { daten.schuelerliste = await holen(`/api/app/klassenbuch/schuelerliste?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}`); }
        catch (err) { daten.schuelerliste = { fehler: err.message, schueler: [], lehrer: [], klassen: [] }; }
      }
      zeichnen();
    });
    q('[data-sl-berichte]')?.addEventListener('click', ev => { ev.stopPropagation(); box.querySelector('[data-sl-menue]')?.classList.toggle('d-none'); });
    q('[data-sl-drucken]')?.addEventListener('click', () => {
      const t = box.querySelector('.sl-blatt');
      const w = window.open('', '_blank');
      if (!w) return;
      w.document.write(`<!doctype html><meta charset="utf-8"><title>Schüler*innen im Unterricht</title><style>body{font:13px sans-serif;margin:24px}table{border-collapse:collapse}th,td{padding:4px 10px;text-align:left;border-bottom:1px solid #ddd}details{display:none}</style><h3>Schüler*innen im Unterricht</h3>${t.innerHTML}`);
      w.document.close(); w.focus(); w.print();
    });
    q('[data-sl-csv]')?.addEventListener('click', () => {
      const sl = daten.schuelerliste;
      const zeilen = [['Nr', 'Familienname', 'Vorname', 'Geschlecht', 'Klasse', 'Eintrittsdatum', 'Austrittsdatum'], ...sl.schueler.map((x, i) => [i + 1, x.name, x.vorname, x.geschlecht, x.klasse, '', ''])];
      const csv = '\ufeff' + zeilen.map(z => z.map(v => `"${String(v).replace(/"/g, '""')}"`).join(';')).join('\r\n');
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
      a.download = `schueler-${klassenListe().join('-')}-${k.datum}.csv`;
      document.body.append(a); a.click(); a.remove();
    });
    alle('[data-blaettern]', b => b.onclick = async () => {
      const x = liste[liste.indexOf(k) + Number(b.dataset.blaettern)];
      if (!x) return;
      k = x; einzel = null; auswahl.clear(); abwAuswahl.clear(); offen = null; hwBearbeiten = null; pruefungSchueler = null; lehrstoffInline = false;
      box.querySelector('.sd-rumpf').innerHTML = '<div class="py-5"></div>';
      await laden();
      if (reiter === 'klassenbuch' && !mitKlassenbuch()) reiter = 'details';
      if (reiter === 'schueler' && !mitSchuelerliste()) reiter = 'details';
      if (reiter === 'schueler') daten.schuelerliste = await holen(`/api/app/klassenbuch/schuelerliste?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}`).catch(err => ({ fehler: err.message, schueler: [], lehrer: [], klassen: [] }));
      zeichnen();
    });
    q('[data-pruefung]')?.addEventListener('click', async () => {
      if (!daten.anwesenheit && kbU()) daten.anwesenheit = await holen(`/api/app/klassenbuch/anwesenheit?datum=${k.datum}&stunde=${k.von}&unterricht=${kbU()}${ep()}`).catch(() => null);
      klausurDialog();
    });
    // Prüfung löschen bzw. editieren (noch nicht übernommene werden zurückgezogen, übernommene gehen als Rückmeldung an UntPlan)
    const pruefungAlt = () => ({ datum: k.datum, stundeVon: k.von, stundeBis: k.bis, klassen: kuerzel(k.klassen), titel: k.pruefung || k.text || null });
    const stdText = (v, b) => v === b ? `${v}.` : `${v}.–${b}.`;
    /** Prüfung löschen (mit Rückfrage; Rechte und Ablauf wie Rueckmeldungsdienst.KlausurLoeschen). Ergebnis: gelöscht? */
    const pruefungLoeschen = async () => {
      if (!await bestaetigen('Prüfung löschen', `Prüfung${k.pruefung || k.text ? ` „${k.pruefung || k.text}“` : ''} am ${datumDe(k.datum)} (${stdText(k.von, k.bis)} Stunde) löschen?`)) return false;
      try {
        await senden('/api/app/meldungen/klausur/loeschen', pruefungAlt());
        toast('Prüfung gelöscht. UntPlan übernimmt die Löschung beim nächsten Import.');
        geaendert = true; modal.hide();
        return true;
      } catch (err) { toast(err.message, true); return false; }
    };
    q('[data-pruefung-loeschen]')?.addEventListener('click', pruefungLoeschen);
    // Prüfung editieren: Name, Datum, Stunden, Räume (Raumwahl mit Belegung), Aufsicht – Speichern verlegt bzw. ändert, Löschen links im Fuß
    q('[data-pruefung-editieren]')?.addEventListener('click', () => {
      const wahl = (sel) => zeiten.map(z => `<option value="${z.nr}" ${z.nr === sel ? 'selected' : ''} data-zweit="${e(z.beginn)}–${e(z.ende)}">${z.nr}. Stunde</option>`).join('');
      altDialog('Prüfung editieren', `
        <div class="ad-info">${e(k.pruefung || k.text || 'Prüfung')}, bisher ${datumDe(k.datum)}, ${stdText(k.von, k.bis)} Stunde</div>
        <label class="ad-feld">Name<input name="titel" maxlength="200" value="${e(k.pruefung || k.text || '')}" placeholder="Prüfung"></label>
        <label class="ad-feld">Datum<input type="date" name="datum" value="${k.datum}" min="${heuteIso()}"></label>
        <div class="ad-reihe"><label class="ad-feld">von Stunde<select name="von">${wahl(k.von)}</select></label>
          <label class="ad-feld">bis Stunde<select name="bis">${wahl(k.bis)}</select></label></div>
        <label class="ad-feld">Räume<input name="raeume" value="${e(kuerzel(k.raeume.filter(w => w.k)).join(', '))}"></label>
        <label class="ad-feld">Aufsicht<input name="aufsicht" value="${e(kuerzel(k.lehrer.filter(w => w.k)).join(', '))}"></label>
        <div class="ad-knoepfe"><button type="button" class="ad-pille rot" data-pe-loeschen><i class="bi bi-trash" aria-hidden="true"></i> Löschen</button>
          <button type="button" class="ad-pille" data-ad-zu>Abbrechen</button><button type="button" class="ad-pille" data-pv-speichern>Speichern</button></div>`, (o, zu) => {
        const f = n => o.querySelector(`[name=${n}]`).value;
        const listeVon = n => f(n).split(/[,;\s]+/).map(x => x.trim()).filter(Boolean);
        o.querySelector('[name=von]').addEventListener('change', () => { if (Number(f('bis')) < Number(f('von'))) o.querySelector('[name=bis]').value = f('von'); });
        raumwahl(o.querySelector('[name=raeume]'), { wurzel: o, unterricht: k.unterricht ?? null });
        o.querySelector('[data-pe-loeschen]').onclick = async () => { if (await pruefungLoeschen()) zu(); };
        o.querySelector('[data-pv-speichern]').onclick = async ev => {
          const knopf = ev.currentTarget;
          const von = Number(f('von')), bis = Math.max(von, Number(f('bis')));
          if (!f('datum')) { toast('Bitte ein Datum wählen.', true); return; }
          knopf.disabled = true;
          try {
            await senden('/api/app/meldungen/klausur/verlegen', { alt: pruefungAlt(), neu: { datum: f('datum'), stundeVon: von, stundeBis: bis,
              klassen: kuerzel(k.klassen), raeume: listeVon('raeume'), aufsicht: listeVon('aufsicht'), titel: f('titel').trim() || k.pruefung || k.text || 'Prüfung', text: k.pruefungBeschreibung || '' } });
            toast(f('datum') !== k.datum || von !== k.von || bis !== k.bis ? 'Prüfung verlegt.' : 'Prüfung gespeichert.');
            zu(); geaendert = true; modal.hide();
          } catch (err) { toast(err.message, true); knopf.disabled = false; }
        };
      }, 480);
    });
    // Kopf: Klasse, Gruppe, Lehrkraft, Raum öffnen den Stundenplan
    alle('[data-plan]', a => a.onclick = ev => {
      ev.preventDefault();
      const ziel = `#/plan/${a.dataset.plan}/${encodeURIComponent(a.dataset.element)}/${k.datum}`;
      modal.hide();
      setTimeout(() => kontext.navigieren ? kontext.navigieren(ziel) : (location.hash = ziel));
    });
    // Raum: Menü am Chip (Ersetzen, Löschen), Plus für einen zusätzlichen Raum
    alle('[data-raum-menue]', b => b.onclick = ev => {
      ev.stopPropagation();
      const m = box.querySelector(`[data-menue-fuer="${CSS.escape(b.dataset.raumMenue)}"]`);
      const auf = m.classList.contains('d-none');
      box.querySelectorAll('.sd-raummenue').forEach(x => x.classList.add('d-none'));
      m.classList.toggle('d-none', !auf);
      b.setAttribute('aria-expanded', String(auf));
    });
    alle('[data-raum-ersetzen]', b => b.onclick = () => { raumModus = { art: 'ersetzen', raum: b.dataset.raumErsetzen, gewaehlt: null, filter: raumFilter }; reiter = 'raum'; zeichnen(); });
    alle('[data-raum-loeschen]', b => b.onclick = () => raumAendern(kuerzel(k.raeume.filter(w => w.k)).filter(x => x !== b.dataset.raumLoeschen), `Raum ${b.dataset.raumLoeschen} entfernt.`));
    q('[data-raum-plus]')?.addEventListener('click', () => { raumModus = { art: 'hinzufuegen', raum: null, gewaehlt: null, filter: raumFilter }; reiter = 'raum'; zeichnen(); });
    q('[data-raum-speichern]')?.addEventListener('click', () => {
      const aktuell = kuerzel(k.raeume.filter(w => w.k));
      const neu = raumModus.art === 'ersetzen' ? aktuell.map(x => x === raumModus.raum ? raumModus.gewaehlt : x) : [...aktuell, raumModus.gewaehlt];
      raumAendern([...new Set(neu)], raumModus.art === 'ersetzen' ? `${raumModus.raum} durch ${raumModus.gewaehlt} ersetzt.` : `Raum ${raumModus.gewaehlt} hinzugefügt.`);
    });
    q('[data-abbrechen]')?.addEventListener('click', () => { reiter = 'details'; raumModus = null; zeichnen(); });
    alle('[data-chip]', c => c.onclick = () => {
      const id = Number(c.dataset.chip);
      pruefungSchueler.has(id) ? pruefungSchueler.delete(id) : pruefungSchueler.add(id);
      c.classList.toggle('an');
    });
    q('[data-speichern-pruefung]')?.addEventListener('click', async ev => {
      const f = n => box.querySelector(`[name=${n}]`).value;
      const listeVon = n => f(n).split(/[,;\s]+/).map(x => x.trim()).filter(Boolean);
      const sl = daten.anwesenheit?.schueler ?? [];
      const teil = sl.length && pruefungSchueler.size < sl.length
        ? `Teilnehmende: ${sl.filter(s => pruefungSchueler.has(s.id)).map(s => `${s.vorname} ${s.name}`).join(', ')}` : '';
      const text = pruefungText(f, teil);
      const knopf = ev.currentTarget;
      knopf.disabled = true;
      try {
        await senden('/api/app/meldungen/klausur', { datum: f('datum'), stundeVon: Number(f('von')), stundeBis: Number(f('bis')), klassen: kuerzel(k.klassen), raeume: listeVon('raeume'), aufsicht: listeVon('aufsicht'), titel: f('name') || 'Prüfung', text });
        toast('Prüfung erstellt. Sie wird im Stundenplan angezeigt.');
        geaendert = true;
        modal.hide();
      } catch (err) { toast(err.message, true); knopf.disabled = false; }
    });

    // Schülerkacheln
    alle('[data-sid]', t => t.onclick = ev => {
      if (ev.target.closest('[data-umschalten]') || !daten.anwesenheit?.darf) return;
      const id = Number(t.dataset.sid);
      auswahl.has(id) ? auswahl.delete(id) : auswahl.add(id);
      zeichnen();
    });
    alle('[data-sid]', t => t.onkeydown = ev => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); t.click(); } });
    // „Aufgestanden“: Abwesenheit endet jetzt (minutengenau), Verspätung von Stundenbeginn bis jetzt
    alle('[data-aufgestanden]', b => b.onclick = async ev => {
      ev.stopPropagation();
      b.disabled = true;
      try {
        const r = await senden('/api/app/klassenbuch/abwesenheit/aufgestanden', { datum: k.datum, stunde: k.von, unterricht: kbU(), schuelerIds: [Number(b.dataset.aufgestanden)], ...eb() });
        await anwesenheitNeu();
        geaendert = true;
        toast(`${schuelerName(Number(b.dataset.aufgestanden))}: anwesend ab ${r.ankunft} (verspätet ${r.minuten} min)`);
      } catch (err) { toast(err.message, true); }
      zeichnen();
    });
    alle('[data-umschalten]', b => b.onclick = () => {
      const id = Number(b.dataset.umschalten);
      const m = fzKarte();
      // abwesend → anwesend: Abwesenheitsdialog mit der aktuellen Uhrzeit als Ankunft (Verspätung bis jetzt) – Speichern trägt die teilweise
      // Abwesenheit ein, „Löschen“ macht die Stunde ganz anwesend
      // Verspätung bzw. früher gegangen gilt auf der Kachel als anwesend: „×“ macht daraus eine Abwesenheit
      const teil = m.get(id);
      if (teil && (teil.art === 'verspaetet' || teil.art === 'vorzeitig')) { m.set(id, { art: 'fehlt', minuten: 0 }); anwesenheitSpeichern(m); return; }
      if (m.has(id)) {
        const f = (daten.anwesenheit?.fehlzeiten ?? []).find(x => x.schuelerId === id);
        if (f) abwesenheitDialog([id], ankunftVorgabe(f), { ankunft: true });
        else abwesenheitEntfernen([id]);
        return;
      }
      m.set(id, { art: 'fehlt', minuten: 0 });
      anwesenheitSpeichern(m);
    });
    q('[data-alle]')?.addEventListener('click', () => { (daten.anwesenheit?.schueler ?? []).forEach(s => auswahl.add(s.id)); zeichnen(); });
    q('[data-keine]')?.addEventListener('click', () => { auswahl.clear(); zeichnen(); });
    alle('[data-setzen]', b => b.onclick = () => {
      if (b.dataset.setzen !== 'fehlt') { abwesenheitDialog([...auswahl]); return; }
      const m = fzKarte();
      for (const id of auswahl) m.set(id, { ...(m.get(id) ?? {}), art: 'fehlt', minuten: 0 });
      auswahl.clear();
      anwesenheitSpeichern(m);
    });
    q('[data-kontrolle]')?.addEventListener('click', () => anwesenheitSpeichern(fzKarte()));
    q('[data-pruefung-info]')?.addEventListener('click', pruefungDialog);
    alle('[data-werkzeug]', b => b.onclick = () => {
      if (b.dataset.werkzeug === 'druck') window.print();
      else if (b.dataset.werkzeug === 'mail') { modal.hide(); kontext.navigieren?.('#/mitteilungen'); }
      else sitzEinstellungen();
    });
    alle('[data-sitz-ansicht]', b => b.onclick = () => { sitz.einstellungenSpeichern({ ...sitz.einstellungen(), ansicht: b.dataset.sitzAnsicht }); zeichnen(); });
    q('[data-sitz-bearbeiten]')?.addEventListener('click', sitzEditor);

    // Editoren schließen
    alle('[data-zu]', b => b.onclick = () => { offen = null; hwBearbeiten = null; zeichnen(); });

    // Lehrstoff direkt auf der Seite
    alle('[data-lehrstoff-inline]', b => b.onclick = () => {
      lehrstoffInline = true; zeichnen();
      const f = box.querySelector('[data-lehrstoff-feld]');
      f?.focus(); f?.setSelectionRange(f.value.length, f.value.length);
    });
    const lf = q('[data-lehrstoff-feld]');
    if (lf) {
      const start = lf.value;
      const sp = box.querySelector('[data-lehrstoff-speichern]');
      const abbrechen = () => { lehrstoffInline = false; zeichnen(); };
      const speichern = async () => {
        if (lf.value === start) return abbrechen();
        sp.disabled = true;
        if (await eintragSpeichern({ thema: lf.value })) { lehrstoffInline = false; zeichnen(); } else sp.disabled = false;
      };
      lf.addEventListener('input', () => { sp.disabled = lf.value === start; });
      lf.addEventListener('keydown', ev => {
        if (ev.key === 'Enter') { ev.preventDefault(); speichern(); }
        if (ev.key === 'Escape') { ev.preventDefault(); ev.stopPropagation(); abbrechen(); }
      });
      sp.onclick = speichern;
      box.querySelector('[data-lehrstoff-abbrechen]').onclick = abbrechen;
    }

    // Lehrstoff (Dialog), Hausaufgaben-Editor öffnen
    alle('[data-bearbeiten]', b => b.onclick = () => {
      if (b.dataset.bearbeiten === 'thema') {
        if (reiter !== 'klassenbuch' && mitKlassenbuch()) { reiter = 'klassenbuch'; zeichnen(); }
        lehrstoffDialog();
        return;
      }
      offen = b.dataset.bearbeiten; hwBearbeiten = null;
      if (offen === 'thema' && reiter !== 'klassenbuch' && mitKlassenbuch()) reiter = 'klassenbuch';
      zeichnen();
      box.querySelector('[data-hw-neu]')?.scrollIntoView({ block: 'center' });
    });

    // Zusätzliche Stunden (Buchungsmodul): Fenster schließen und zur Buchung der zusätzlichen Stunde wechseln
    q('[data-zusatz-link]')?.addEventListener('click', ev => { ev.preventDefault(); const z = ev.currentTarget.getAttribute('href'); modal.hide(); setTimeout(() => kontext.navigieren ? kontext.navigieren(z) : (location.hash = z)); });
    q('[data-dienste-link]')?.addEventListener('click', ev => { ev.preventDefault(); const z = ev.currentTarget.getAttribute('href'); modal.hide(); setTimeout(() => kontext.navigieren ? kontext.navigieren(z) : (location.hash = z)); });
    // Hausaufgaben: Anlegen im Fenster, Klick auf eine Hausaufgabe öffnet die Details
    const hwNeuGeladen = async () => { try { await hausaufgabenNeu(); } catch (err) { toast(err.message, true); } zeichnen(); };
    q('[data-hw-neu]')?.addEventListener('click', () => hausaufgabeFormular({ stunde: { datum: k.datum, von: k.von, unterricht: kbU(), fach: k.fach, klassen: klassenListe(), einzelstunde: einzel }, geaendert: hwNeuGeladen }));
    alle('[data-hw-details]', b => b.onclick = () => {
      const id = Number(b.dataset.hwDetails);
      const eigen = daten.hausaufgaben.liste.find(x => x.id === id);
      const h = eigen ?? daten.hausaufgaben.faellig.find(x => x.id === id);
      if (h) hausaufgabeDetails({ ...h, lehrer: h.lehrer }, { darf: !!eigen && daten.hausaufgaben.darf, geaendert: hwNeuGeladen });
    });

    // Abwesende Schüler*innen
    alle('[data-abw]', c => c.onchange = () => { const id = Number(c.dataset.abw); c.checked ? abwAuswahl.add(id) : abwAuswahl.delete(id); zeichnen(); });
    q('[data-abw-alle]')?.addEventListener('change', ev => {
      abwAuswahl.clear();
      if (ev.target.checked) [...(daten.anwesenheit?.fehlzeiten ?? []), ...(daten.anwesenheit?.vorstunden ?? [])].forEach(f => abwAuswahl.add(f.schuelerId));
      zeichnen();
    });
    q('[data-verlaengern]')?.addEventListener('click', () => {
      const vor = new Set((daten.anwesenheit?.vorstunden ?? []).map(f => f.schuelerId));
      const ids = [...abwAuswahl];
      const ausVor = ids.filter(id => vor.has(id));
      if (ausVor.length) verlaengern(ausVor, 'stunde');
      else if (zeiten.some(z => z.nr < bereich().von)) verlaengern(ids, 'tagesbeginn');
      else toast('Die Abwesenheit reicht bereits bis zum Stundenende.');
    });
    alle('[data-tagesbeginn]', b => b.onclick = () => verlaengern([Number(b.dataset.tagesbeginn)], 'tagesbeginn'));
    alle('[data-bisende]', b => b.onclick = () => verlaengern([Number(b.dataset.bisende)], 'stunde'));
    alle('[data-abw-bearbeiten]', b => b.onclick = () => {
      const f = (daten.anwesenheit?.fehlzeiten ?? []).find(x => x.schuelerId === Number(b.dataset.abwBearbeiten));
      if (f) abwesenheitDialog([f.schuelerId], f);
    });
    q('[data-abw-speichern]')?.addEventListener('click', ev => {
      const id = Number(ev.currentTarget.dataset.abwSpeichern);
      const m = fzKarte();
      m.set(id, { ...(m.get(id) ?? { art: 'fehlt', minuten: 0 }), grund: box.querySelector('[data-abw-grund]').value, bemerkung: box.querySelector('[data-abw-text]').value });
      offen = null;
      anwesenheitSpeichern(m);
    });
    q('[data-abw-loeschen]')?.addEventListener('click', ev => {
      const id = Number(ev.currentTarget.dataset.abwLoeschen);
      const m = fzKarte(); m.delete(id);
      offen = null;
      anwesenheitSpeichern(m);
    });

    // Klassenbucheinträge
    q('[data-vermerk-neu]')?.addEventListener('click', () => eintragDialog([]));
    q('[data-vermerk-auswahl]')?.addEventListener('click', () => eintragDialog([...auswahl]));

    // Ticket
    q('[data-ticket]')?.addEventListener('click', () => { offen = 'ticket'; zeichnen(); box.querySelector('[data-ticket-text]')?.focus(); });
    q('[data-ticket-senden]')?.addEventListener('click', async () => {
      const text = box.querySelector('[data-ticket-text]').value.trim();
      if (!text) return toast('Bitte beschreiben Sie das Anliegen.', true);
      try {
        await senden('/api/app/mitteilungen', { empfaenger: ['gruppe:leitung'], betreff: `Ticket: ${klassenListe().join(', ')} ${k.fach || ''} ${datumDe(k.datum)} ${einzel ?? k.von}. Std.`.trim(), text, wichtig: false });
        offen = null; toast('Ticket gesendet.'); zeichnen();
      } catch (err) { toast(err.message, true); }
    });

    // Details: online, Notizen (Speichern/Abbrechen erscheinen beim Bearbeiten)
    const onlineMerken = (online, link) => {
      daten.eintrag = { ...(daten.eintrag ?? {}), online, ...(link !== undefined ? { onlineLink: link } : {}) };
      if (!einzel) k = { ...k, online, onlineLink: online ? daten.eintrag.onlineLink || '' : '' };
      geaendert = true;
    };
    q('[data-online]')?.addEventListener('change', async ev => {
      try {
        await senden('/api/app/klassenbuch/online', { datum: k.datum, stunde: k.von, unterricht: kbU(), online: ev.target.checked, ...eb() }, 'PUT');
        onlineMerken(ev.target.checked);
        toast(ev.target.checked ? 'Die Stunde findet online statt.' : 'Die Stunde findet im Raum statt.');
        zeichnen();
        if (ev.target.checked && !daten.eintrag.onlineLink) box.querySelector('[data-online-link]')?.focus();
      } catch (err) { ev.target.checked = !ev.target.checked; toast(err.message, true); }
    });
    // Wie in der Vorlage: beim Bearbeiten orange umrandet, darunter rechts „Abbrechen“ und „Speichern“; Esc verwirft, beim Link speichert
    // auch Enter. Verlässt man das Feld ohne Änderung, verschwinden die Knöpfe wieder (mit Änderung bleiben sie stehen).
    const eingabeBinden = (feld, speichern) => {
      const huelle = feld.closest('.sd-eingabe-huelle');
      const knoepfe = huelle.querySelector('[data-knoepfe]');
      let gespeichert = feld.value;
      const zeigen = an => knoepfe.classList.toggle('d-none', !an);
      const abbrechen = () => { feld.value = gespeichert; feld.classList.remove('is-invalid'); box.querySelector('[data-online-fehler]')?.classList.add('d-none'); zeigen(false); feld.blur(); };
      const sichern = async () => {
        if (feld.value === gespeichert) { zeigen(false); feld.blur(); return; }
        if (await speichern(feld.value)) { gespeichert = feld.value; zeigen(false); feld.blur(); }
      };
      feld.addEventListener('focus', () => zeigen(true));
      huelle.addEventListener('focusout', ev => { if (!huelle.contains(ev.relatedTarget) && feld.value === gespeichert) zeigen(false); });
      // Mausklick auf die Knöpfe nimmt dem Feld nicht vorher den Fokus
      knoepfe.addEventListener('mousedown', ev => ev.preventDefault());
      knoepfe.querySelector('[data-speichern-eingabe]').onclick = sichern;
      knoepfe.querySelector('[data-abbrechen-eingabe]').onclick = abbrechen;
      feld.addEventListener('keydown', ev => {
        if (ev.key === 'Escape') { ev.preventDefault(); ev.stopPropagation(); abbrechen(); }
        if (ev.key === 'Enter' && feld.tagName === 'INPUT') { ev.preventDefault(); sichern(); }
      });
    };
    const linkFeld = q('[data-online-link]');
    if (linkFeld) eingabeBinden(linkFeld, async wert => {
      const link = wert.trim();
      const gueltig = !link || sichererLink(link);
      linkFeld.classList.toggle('is-invalid', !gueltig);
      box.querySelector('[data-online-fehler]')?.classList.toggle('d-none', gueltig);
      if (!gueltig) return false;
      try {
        await senden('/api/app/klassenbuch/online', { datum: k.datum, stunde: k.von, unterricht: kbU(), online: true, onlineLink: link, ...eb() }, 'PUT');
        onlineMerken(true, link);
        toast(link ? 'Link zum Online-Unterricht gespeichert.' : 'Link zum Online-Unterricht entfernt.');
        return true;
      } catch (err) { toast(err.message, true); return false; }
    });
    alle('[data-notiz]', t => eingabeBinden(t, async wert => {
      const feld = t.dataset.notiz;
      if (!await eintragSpeichern({ [feld]: wert })) return false;
      if (!einzel) k = { ...k, [feld === 'notiz' ? 'notizLehrer' : 'notizSchueler']: wert };
      return true;
    }));
  }

  // ---------------------------------------------------------------- Raumbuchung am Desktop (Ersetzen, Löschen, zusätzlicher Raum)

  /** Räume nach der Buchung wie auf dem Server: ersetzter Raum „alt → neu“, zusätzlicher Raum neu, entfernter Raum durchgestrichen. */
  function raeumeNach(bisher, neu) {
    // jeder bisherige Raum wird höchstens einmal ersetzt, weitere Räume sind hinzugekommen
    const entfernt = [...new Set(bisher.filter(w => w.k && !neu.includes(w.k)).map(w => w.alt || w.k))];
    let j = 0;
    const res = neu.map(x => bisher.find(w => w.k === x) ?? (() => { const a = entfernt[j++] ?? null; return a === x ? { k: x } : { k: x, alt: a, neu: true }; })());
    for (; j < entfernt.length; j++) res.push({ k: '', alt: entfernt[j], neu: true });
    return res;
  }

  let raumLaeuft = false;
  async function raumAendern(raeume, meldung) {
    // nur eine Änderung gleichzeitig (Doppelklick), Knöpfe währenddessen gesperrt
    if (raumLaeuft) return;
    raumLaeuft = true;
    box.querySelectorAll('[data-raum-loeschen], [data-raum-ersetzen], [data-raum-plus], [data-raum-uebernehmen]').forEach(x => { x.disabled = true; });
    try {
      // bisher = Räume dieses Blocks: bei Kopplungen mit Blöcken in eigenen Räumen bleiben die Räume der übrigen Blöcke erhalten;
      // fach = Fach der Karte: bei Kopplungen verschiedener Fächer (eigene Karten) gilt die Änderung nur für diesen Teil
      const bisher = (k.raeume || []).map(w => w.k).filter(x => x && x !== '???');
      await senden('/api/app/meldungen/raumaenderung', { datum: k.datum, stundeVon: k.von, stundeBis: k.bis, unterricht: k.unterricht, raeume, bisher, fach: k.fach || null });
      const i = liste.indexOf(k);
      k = { ...k, raeume: raeumeNach(k.raeume, raeume), status: k.status === 'regulaer' ? 'geaendert' : k.status };
      if (i >= 0) liste[i] = k;
      geaendert = true;
      toast(meldung);
      reiter = 'details'; raumModus = null;
      zeichnen();
    } catch (err) {
      toast(err.message, true);
      box.querySelectorAll('[data-raum-loeschen], [data-raum-ersetzen], [data-raum-plus], [data-raum-uebernehmen]').forEach(x => { x.disabled = false; });
    } finally { raumLaeuft = false; }
  }

  /**
   * Raumbuchung (Raum ersetzen bzw. hinzufügen): gemeinsame Raumliste (raumwahl.js) mit Suche und Filtern Gebäude, Abteilung, Raumart,
   * Kapazität und „Nur freie“ (einheitliche Auswahl-Pillen); je Raum Kapazität und Status frei/belegt zur Zeit der Stunde – wählbar sind
   * freie buchbare Räume und die ursprünglichen Räume der Stunde.
   */
  /**
   * Raum ersetzen bzw. hinzufügen wie in der Vorlage: graue Suchpille „Suchen Sie einen Raum“, Filter-Chips „Gebäude“ und „Abteilung“
   * (gewählt dunkel gefüllt, Auswahlmenü dunkel), darunter nur die freien Räume – je Zeile graue Scheibe mit Raumsymbol, Kürzel,
   * Gebäude als dunkle Pille und rechts ein Auswahlkreis. Speichern/Abbrechen unten.
   */
  async function raumWahl(ziel) {
    ziel.innerHTML = '<div class="py-2"></div>';
    let raeume;
    try { raeume = await holen(`/api/app/buchen/raumstatus?datum=${k.datum}&von=${k.von}&bis=${k.bis}${k.unterricht ? `&unterricht=${k.unterricht}` : ''}`); }
    catch (err) { ziel.innerHTML = `<p class="small text-danger mt-2">${e(err.message)}</p>`; return; }
    const aktuell = kuerzel(k.raeume.filter(w => w.k));
    raeume = raeume.filter(r => (r.buchbar || r.eigen) && r.frei && !aktuell.includes(r.kurz))
      .sort((x, y) => x.kurz.localeCompare(y.kurz, 'de', { numeric: true }));
    // ohne gepflegte Abteilungen: Abteilung aus dem Kürzel (Buchstaben am Anfang, z. B. „HN“ aus „HN011“) – wie in der übrigen Raumliste
    if (!raeume.some(r => r.abteilung)) raeume = raeume.map(r => ({ ...r, abteilung: (r.kurz.match(/^[A-Za-zÄÖÜäöü]+/)?.[0] ?? '').toUpperCase() }));
    const f = raumModus.filter ??= {};
    f.suche ??= ''; f.gebaeude ??= ''; f.abteilung ??= '';
    const werte = n => [...new Set(raeume.map(r => r[n]).filter(Boolean))].sort((x, y) => x.localeCompare(y, 'de', { numeric: true }));
    const chip = (n, titel) => {
      const liste = werte(n);   // Filter immer sichtbar (wie in der Vorlage), auch ohne Auswahlmöglichkeiten
      return `<span class="rv-chipbox"><button type="button" class="rv-chip ${f[n] ? 'an' : ''}" data-rv-chip="${n}" aria-haspopup="listbox" aria-expanded="false">${e(f[n] || titel)}<i class="bi bi-chevron-down" aria-hidden="true"></i></button>
        <span class="rv-menue d-none" data-rv-menue="${n}" role="listbox"><button type="button" class="rv-menue-kopf" data-rv-wert="" data-rv-n="${n}">${e(f[n] || titel)}<i class="bi bi-chevron-up" aria-hidden="true"></i></button>
          <button type="button" data-rv-wert="" data-rv-n="${n}">${e(titel)}</button>${liste.map(w => `<button type="button" class="${w === f[n] ? 'an' : ''}" data-rv-wert="${e(w)}" data-rv-n="${n}">${e(w)}</button>`).join('')}</span></span>`;
    };
    const zeilen = () => {
      const q = f.suche.toLowerCase();
      const sichtbar = raeume.filter(r => (!q || `${r.kurz} ${r.name ?? ''}`.toLowerCase().includes(q)) && (!f.gebaeude || r.gebaeude === f.gebaeude) && (!f.abteilung || r.abteilung === f.abteilung));
      return sichtbar.map(r => `<button type="button" class="rv-zeile ${r.kurz === raumModus.gewaehlt ? 'an' : ''}" role="radio" aria-checked="${r.kurz === raumModus.gewaehlt}" data-rv-raum="${e(r.kurz)}" title="${e(r.name || r.kurz)}">
          <span class="rv-scheibe" aria-hidden="true"><span class="u-sym wu" style="--wu:url(${W}shared_roomEntity.svg)"></span></span>
          <span class="rv-text"><span class="rv-kurz">${e(r.kurz)}${r.eigen ? ' <span class="sd-ursprung">ursprünglicher Raum</span>' : ''}</span>${r.gebaeude ? `<span class="rv-geb">${e(r.gebaeude)}</span>` : ''}</span>
          <span class="rv-radio" aria-hidden="true"></span></button>`).join('')
        || `<p class="rv-leer">${f.suche || f.gebaeude || f.abteilung ? 'Kein freier Raum passt zur Suche.' : 'In dieser Zeit ist kein passender buchbarer Raum frei.'}</p>`;
    };
    const malen = () => {
      ziel.innerHTML = `<div class="rv">
        <label class="rv-suche"><i class="bi bi-search" aria-hidden="true"></i><input type="search" data-rv-suche value="${e(f.suche)}" placeholder="Suchen Sie einen Raum" aria-label="Suchen Sie einen Raum">
          <button type="button" class="rv-leeren" data-rv-leeren ${f.suche ? '' : 'hidden'} aria-label="Suche leeren"><i class="bi bi-x-circle"></i></button></label>
        <div class="rv-chips">${chip('gebaeude', 'Gebäude')}${chip('abteilung', 'Abteilung')}</div>
        <div class="rv-liste" role="radiogroup" aria-label="Freie Räume" data-rv-liste>${zeilen()}</div></div>`;
      const such = ziel.querySelector('[data-rv-suche]');
      such.oninput = () => { f.suche = such.value.trim(); ziel.querySelector('[data-rv-leeren]').hidden = !f.suche; ziel.querySelector('[data-rv-liste]').innerHTML = zeilen(); };
      ziel.querySelector('[data-rv-leeren]').onclick = () => { f.suche = ''; malen(); ziel.querySelector('[data-rv-suche]').focus(); };
      ziel.querySelectorAll('[data-rv-chip]').forEach(c => c.onclick = ev => {
        ev.stopPropagation();
        const m = ziel.querySelector(`[data-rv-menue="${c.dataset.rvChip}"]`);
        const zu = m.classList.contains('d-none');
        ziel.querySelectorAll('[data-rv-menue]').forEach(x => x.classList.add('d-none'));
        m.classList.toggle('d-none', !zu);
      });
      ziel.querySelectorAll('[data-rv-wert]').forEach(b => b.onclick = ev => {
        ev.stopPropagation();
        if (!b.classList.contains('rv-menue-kopf')) f[b.dataset.rvN] = b.dataset.rvWert;
        malen();
      });
      ziel.querySelector('[data-rv-liste]').onclick = ev => {
        const z = ev.target.closest('[data-rv-raum]');
        if (!z) return;
        raumModus.gewaehlt = z.dataset.rvRaum;
        ziel.querySelectorAll('[data-rv-raum]').forEach(x => { const an = x === z; x.classList.toggle('an', an); x.setAttribute('aria-checked', String(an)); });
        box.querySelector('[data-raum-speichern]').disabled = false;
      };
    };
    ziel.onclick = ev => { if (!ev.target.closest('.rv-chipbox')) ziel.querySelectorAll('[data-rv-menue]').forEach(x => x.classList.add('d-none')); };
    malen();
    ziel.querySelector('[data-rv-suche]')?.focus({ preventScroll: true });
  }

  // ---------------------------------------------------------------- Dialoge wie im alten Klassenbuch (Lehrstoff, Abwesenheit, Klassenbucheintrag)

  /**
   * Klassenbuch-Dialog über den Stundendetails – gemeinsame Modal-Komponente (kbdialog.js): Kopf mit Titel und X, Inhalt, die Knopfleiste
   * des Inhalts („.ad-knoepfe“) im einheitlichen Fuß (Speichern rechts, Abbrechen davor, Löschen links), ESC/Hintergrund schließen.
   */
  function altDialog(titel, inhalt, beimOeffnen, breite = 380) {
    const fenster = kbDialog({ titel, inhalt, breite: stufe(breite), wurzel: el });
    fussUebernehmen(fenster);
    beimOeffnen(fenster, () => fenster.schliessen());
    return fenster;
  }

  /**
   * Klausuranlage als Dialog direkt über den Stundendetails (Knopf „Prüfung erstellen“ unten neben „Nächste Stunde“):
   * Name, Text, Prüfungsart, Datum und Stunden, freie Räume zur Auswahl, Aufsicht, teilnehmende Schüler*innen.
   */
  async function klausurDialog() {
    pruefungSchueler = null;
    altDialog('Prüfung erstellen', `${kopfDl()}${pruefungHtml()}
      <div class="ad-knoepfe justify-content-end"><button type="button" class="ad-pille" data-ad-zu>Abbrechen</button>
        <button type="button" class="sd-orange" data-klausur-speichern>Speichern</button></div>`, (o, zu) => {
      // Raumwahl: Suche nach Kürzel/Name, frei/belegt zur gewählten Zeit (eigene Stunde zählt nicht), Kapazität, buchbare zuerst
      raumwahl(o.querySelector('[name=raeume]'), { wurzel: o, unterricht: k.unterricht });
      notenschemaBinden(o);
      o.querySelectorAll('[data-chip]').forEach(c => c.onclick = () => {
        const id = Number(c.dataset.chip);
        pruefungSchueler.has(id) ? pruefungSchueler.delete(id) : pruefungSchueler.add(id);
        c.classList.toggle('an');
      });
      o.querySelector('[data-klausur-speichern]').onclick = async ev => {
        const f = n => o.querySelector(`[name=${n}]`).value;
        const listeVon = n => f(n).split(/[,;\s]+/).map(x => x.trim()).filter(Boolean);
        const sl = daten.anwesenheit?.schueler ?? [];
        const teil = sl.length && pruefungSchueler.size < sl.length
          ? `Teilnehmende: ${sl.filter(s => pruefungSchueler.has(s.id)).map(s => `${s.vorname} ${s.name}`).join(', ')}` : '';
        const text = pruefungText(f, teil);
        const knopf = ev.currentTarget;
        knopf.disabled = true;
        try {
          await senden('/api/app/meldungen/klausur', { datum: f('datum'), stundeVon: Number(f('von')), stundeBis: Number(f('bis')), klassen: kuerzel(k.klassen), raeume: listeVon('raeume'), aufsicht: listeVon('aufsicht'), titel: f('name') || 'Prüfung', text });
          toast('Prüfung erstellt. Sie wird im Stundenplan angezeigt.');
          geaendert = true;
          zu();
          modal.hide();
        } catch (err) { toast(err.message, true); knopf.disabled = false; }
      };
    }, 640);
  }

  const kopfDl = (zusatz = '') => `<dl class="ad-kopf"><dt>Klasse</dt><dd>${e(kuerzel(k.klassen).join(', '))}</dd><dt>Lehrkraft</dt><dd>${e(kuerzel(k.lehrer).join(', '))}</dd><dt>Fach</dt><dd>${e(k.fach)}</dd>${zusatz}</dl>`;

  async function lehrstoffDialog() {
    const ein = daten.eintrag ?? {};
    let vorstunden = [];
    try { vorstunden = await holen(`/api/app/klassenbuch/lehrstoff/vorstunden?datum=${k.datum}&stunde=${bereich().von}&unterricht=${kbU()}${einzigeLehrkraft()}`); } catch { /* ohne Vorstunden */ }
    const wt = iso => WT_KURZ[(new Date(iso + 'T12:00').getDay() + 6) % 7];
    const b = bereich();
    altDialog('Lehrstoff', `${kopfDl(`<dt>Datum</dt><dd>${datumDe(k.datum)} ${e(b.beginn || '')}${b.ende ? ' - ' + e(b.ende) : ''}${istBlock() ? ` (${einzel ? `nur ${einzel}. Stunde` : `ganzer Block ${k.von}.–${k.bis}. Stunde`})` : ''}</dd>`)}
      <label class="ad-feld">Lehrstoff<textarea rows="4" data-ad-thema maxlength="2000">${e(ein.thema ?? '')}</textarea></label>
      <div class="ad-feld">Lehrstoff aus Vorwochen<table class="ad-liste ad-vorwochen">${vorstunden.length ? vorstunden.map((v, i) => `<tr><td>${wt(v.datum)} ${datumDe(v.datum)}</td><td>${v.stunde}.</td>
        <td class="text" title="${e(v.thema)}">${e(v.thema)}</td><td class="mitte"><button type="button" class="ad-vw-knopf" data-ad-kopie="${i}" title="Lehrstoff übernehmen (ersetzt den Text)">Übernehmen</button>
        <button type="button" class="ad-vw-knopf" data-ad-anhaengen="${i}" title="Lehrstoff an den Text anhängen">Anhängen</button></td></tr>`).join('')
        : '<tr><td class="leer">Kein Lehrstoff aus Vorwochen</td></tr>'}</table></div>
      <label class="ad-feld">Lehrform<select data-ad-lehrform><option value="">&lt;Auswahl&gt;</option>${LEHRFORMEN.map(l => `<option ${l === ein.lehrform ? 'selected' : ''}>${e(l)}</option>`).join('')}</select></label>
      <label class="ad-feld">Anmerkung<input data-ad-anmerkung maxlength="1000" value="${e(ein.anmerkung ?? '')}"></label>
      <div class="ad-knoepfe"><button type="button" class="ad-pille" data-ad-speichern="1">Speichern</button><button type="button" class="ad-pille" data-ad-speichern="0">Übernehmen</button><button type="button" class="ad-pille" data-ad-zu>Schließen</button></div>
      ${ein.geaendert ? `<div class="ad-fuss">Geändert am ${zeitstempel(ein.geaendert)} von ${e(ein.geaendertVon || ein.lehrer || '')}</div>` : ''}`, (o, zu) => {
      const feld = o.querySelector('[data-ad-thema]');
      o.querySelectorAll('[data-ad-kopie]').forEach(b => b.onclick = () => { feld.value = vorstunden[Number(b.dataset.adKopie)].thema; feld.focus(); });
      // anhängen: neue Zeile unter den bisherigen Text
      o.querySelectorAll('[data-ad-anhaengen]').forEach(b => b.onclick = () => {
        const t = vorstunden[Number(b.dataset.adAnhaengen)].thema;
        feld.value = feld.value.trim() ? `${feld.value.replace(/\s+$/, '')}\n${t}` : t; feld.focus();
      });
      o.querySelectorAll('[data-ad-speichern]').forEach(b => b.onclick = async () => {
        const ok = await eintragSpeichern({ thema: o.querySelector('[data-ad-thema]').value, lehrform: o.querySelector('[data-ad-lehrform]').value, anmerkung: o.querySelector('[data-ad-anmerkung]').value });
        if (!ok) return;
        if (b.dataset.adSpeichern === '1') { zu(); zeichnen(); return; }
        const t = `Geändert am ${zeitstempel(daten.eintrag?.geaendert)} von ${daten.eintrag?.geaendertVon ?? ''}`;
        const f = o.querySelector('.ad-fuss');
        if (f) f.textContent = t; else o.querySelector('.kbd-rumpf').insertAdjacentHTML('beforeend', `<div class="ad-fuss">${e(t)}</div>`);
      });
    }, 600);   // etwas breiter (Lehrstoff aus Vorwochen mit Übernehmen/Anhängen)
  }

  async function abwesenheitEntfernen(ids) {
    try {
      await senden('/api/app/klassenbuch/abwesenheit/loeschen', { datum: k.datum, stunde: k.von, unterricht: kbU(), schuelerIds: ids, ...eb() });
      await anwesenheitNeu();
      geaendert = true;
    } catch (err) { toast(err.message, true); }
    zeichnen();
  }

  /**
   * Abwesenheitsdialog wie im Original (ein Dialog für alles): Schüler*in, Von (Datum + Uhrzeit), Bis (Datum + Uhrzeit), Abwesenheitsgrund,
   * Text, Status; Speichern, Abbrechen, Löschen. Minutengenau vorbelegt mit Stundenbeginn und -ende: Verspätung = abwesend von Stundenbeginn
   * bis zur Ankunft, vorzeitig gegangen = abwesend ab der Uhrzeit bis Stundenende bzw. Tagesende. Über den Tag hinaus und den Status
   * ändert nur die Klassenleitung.
   */
  /** Aktuelle Uhrzeit „HH:MM“ (Ankunft beim Umschalten von abwesend auf anwesend). */
  function uhrJetzt() {
    const j = new Date();
    return `${String(j.getHours()).padStart(2, '0')}:${String(j.getMinutes()).padStart(2, '0')}`;
  }

  /** Bestehende Abwesenheit mit der aktuellen Uhrzeit als Ankunft (Ende der Abwesenheit am Tag der Stunde). */
  function ankunftVorgabe(f) {
    return { ...f, bisDatum: k.datum, bisZeit: uhrJetzt(), ankunft: true };
  }

  function abwesenheitDialog(ids, f = null, opt = {}) {
    if (!ids.length) return;
    const a = daten.anwesenheit ?? {};
    const verwalten = !!a.verwalten;
    const b = bereich();
    const start = a.beginn || b.beginn || zeitVon(b.von).beginn || '08:00', ende = a.ende || b.ende || zeitVon(b.bis).ende || '08:45';
    const tagesende = zeiten.length ? zeiten[zeiten.length - 1].ende : ende;
    // „Ganztägig“: ganzer Schultag (bzw. alle Tage von–bis) – z. B. Krankmeldung vor Unterrichtsbeginn; bestehende Abwesenheit über den ganzen Tag: an
    const tagesbeginn = zeiten.length ? zeiten[0].beginn : start;
    const ganzVorgabe = !!f && f.vonZeit <= tagesbeginn && f.bisZeit >= tagesende;
    const namen = ids.map(schuelerName).filter(Boolean);
    // Klassenbuch-Einstellungen: Ende einer neuen Abwesenheit (Stundenende, Tagesende, fixer Zeitpunkt), Standardgrund, Grund/Text gesperrt
    const kbe = a.einstellungen ?? {};
    const endeVorgabe = kbe.abwesenheitEnde === 'tag' ? (tagesende > ende ? tagesende : ende)
      : kbe.abwesenheitEnde === 'zeit' && kbe.abwesenheitEndeZeit > ende ? kbe.abwesenheitEndeZeit : ende;
    const vorgabe = { vonDatum: f?.vonDatum || k.datum, vonZeit: f?.vonZeit || start, bisDatum: f?.bisDatum || k.datum, bisZeit: f?.bisZeit || endeVorgabe };
    const grundGesperrt = !!kbe.grundTextGesperrt && !verwalten;
    const grundVorgabe = f ? f.grund : (a.standardgruende?.abwesend ?? '');
    const status = f?.status || 'offen';
    const jetzt = new Date(), jetztMin = jetzt.getHours() * 60 + jetzt.getMinutes();
    const laeuft = k.datum === heuteIso() && jetztMin > minutenVon(start) && jetztMin < minutenVon(ende);
    const jetztZeit = `${String(jetzt.getHours()).padStart(2, '0')}:${String(jetzt.getMinutes()).padStart(2, '0')}`;
    const gruendeWahl = `<option value="">–</option>${daten.gruende.map(g => `<option value="${e(g.kurz)}" ${g.kurz === grundVorgabe ? 'selected' : ''}>${e(g.name)}</option>`).join('')}`;
    // Status als Segment-Schalter; bei einer bestehenden Abwesenheit entschuldigt die Klassenleitung damit direkt (ohne Speichern)
    const radio = (wert, text) => `<label class="ab-radio ab-seg-${wert}"><input type="radio" name="ab-status" value="${wert}" ${status === wert ? 'checked' : ''} ${verwalten ? '' : 'disabled'}><span>${text}</span></label>`;
    altDialog(opt.ankunft ? 'Abwesenheit: Ankunft' : 'Abwesenheit', `
      ${opt.ankunft ? `<div class="vs-vorschau ab-ankunft" data-ab-ankunft="${e(vorgabe.bisZeit)}"><i class="bi bi-clock"></i> Ankunft um ${e(vorgabe.bisZeit)}. Die Abwesenheit endet zu diesem Zeitpunkt. „Speichern“ erfasst sie als teilweise Abwesenheit (Verspätung), „Löschen“ setzt die gesamte Stunde auf anwesend.</div>` : ''}
      <div class="ab-formular">
        <label>Schüler*in</label><div class="ab-wert">${e(namen.length > 3 ? `${namen.slice(0, 3).join(', ')} und ${namen.length - 3} weitere` : namen.join(', '))}</div>
        <label for="ab-vd">Von</label><div class="ab-zeile"><input type="date" id="ab-vd" data-ab-vd value="${vorgabe.vonDatum}" ${verwalten ? '' : 'disabled'}><input type="time" step="60" data-ab-vz value="${e(vorgabe.vonZeit)}" aria-label="Von Uhrzeit"></div>
        <label for="ab-bd">Bis</label><div class="ab-zeile"><input type="date" id="ab-bd" data-ab-bd value="${vorgabe.bisDatum}" ${verwalten ? '' : 'disabled'}><input type="time" step="60" data-ab-bz value="${e(vorgabe.bisZeit)}" aria-label="Bis Uhrzeit"></div>
        <span></span><label class="ab-ganz"><input type="checkbox" data-ab-ganz ${ganzVorgabe ? 'checked' : ''}> Ganztägig <span class="ab-hinweis">alle Unterrichtsstunden ${verwalten ? 'der gewählten Tage' : 'des Tages'}</span></label>
        <span></span><div class="ab-schnell">
          <button type="button" class="ad-pille klein" data-ab-schnell="stunde" title="${e(start)} – ${e(ende)}">ganze Stunde</button>
          ${laeuft ? '<button type="button" class="ad-pille klein" data-ab-schnell="spaet" title="abwesend von Stundenbeginn bis jetzt">verspätet bis jetzt</button><button type="button" class="ad-pille klein" data-ab-schnell="frueh" title="abwesend ab jetzt bis Stundenende">ab jetzt gegangen</button>' : ''}
          <button type="button" class="ad-pille klein" data-ab-schnell="rest" title="abwesend bis ${e(tagesende)}">Rest des Tages</button></div>
        <span></span><div class="vs-vorschau" data-ab-vorschau></div>
        <label for="ab-grund">Abwesenheitsgrund</label><select id="ab-grund" data-ab-grund ${grundGesperrt ? 'disabled' : ''}>${gruendeWahl}</select>
        <label for="ab-text">Text</label><input id="ab-text" data-ab-text maxlength="500" value="${e(f?.text ?? '')}" ${grundGesperrt ? 'disabled title="Grund und Text trägt die Klassenleitung ein."' : ''}>
        <label>Status</label><div class="ab-status ab-segment ${verwalten ? '' : 'gesperrt'}" role="radiogroup" aria-label="Entschuldigungsstatus">${radio('entschuldigt', 'entschuldigt')}${radio('unentschuldigt', 'nicht entschuldigt')}${radio('offen', 'offen')}
          ${verwalten && f ? '<div class="ab-hinweis">Wird sofort gespeichert.</div>' : ''}</div>
      </div>
      ${f?.erstellt ? `<div class="ad-fuss">Erfasst am ${zeitstempel(f.erstellt)} von ${e(f.lehrer || '')}</div>` : ''}
      <div class="ad-knoepfe ab-knoepfe"><button type="button" class="sd-orange" data-ab-speichern>Speichern</button><button type="button" class="ad-pille" data-ad-zu>Abbrechen</button>
        ${f ? '<button type="button" class="ad-pille rot" data-ab-loeschen>Löschen</button>' : ''}</div>`, (o, zu) => {
      const q = x => o.querySelector(x);
      const vorschau = () => {
        const vd = q('[data-ab-vd]').value, bd = q('[data-ab-bd]').value, vz = q('[data-ab-vz]').value, bz = q('[data-ab-bz]').value;
        const el = q('[data-ab-vorschau]');
        if (!vd || !bd || !vz || !bz || `${bd}T${bz}` <= `${vd}T${vz}`) { el.className = 'vs-vorschau warnung'; el.innerHTML = '<i class="bi bi-exclamation-triangle-fill"></i> Das Ende muss nach dem Beginn liegen.'; return false; }
        const mehrtaegig = vd !== bd || vd !== k.datum;
        if (q('[data-ab-ganz]').checked) {
          el.className = 'vs-vorschau';
          el.innerHTML = `<i class="bi bi-info-circle"></i> Ganztägig abwesend: alle Unterrichtsstunden ${vd === bd ? 'des Tages' : `vom ${e(vd.split('-').reverse().join('.'))} bis ${e(bd.split('-').reverse().join('.'))}`} werden als Fehlstunden eingetragen.`;
          return true;
        }
        const ab = vd === k.datum ? Math.max(minutenVon(vz), minutenVon(start)) : minutenVon(start);
        const bis = bd === k.datum ? Math.min(minutenVon(bz), minutenVon(ende)) : minutenVon(ende);
        const min = Math.max(0, bis - ab);
        let text;
        if (min === 0) text = 'In dieser Stunde anwesend.';
        else if (ab === minutenVon(start) && bis === minutenVon(ende)) text = 'Diese Stunde ganz abwesend.';
        else if (ab === minutenVon(start)) text = `Verspätung: ${min} min (gekommen um ${uhrPlus(start, min)}).`;
        else text = `Vorzeitig gegangen: ${min} min (ab ${uhrPlus(start, ab - minutenVon(start))}).`;
        const regeln = a.regeln ?? {};
        const gewertet = min > 0 && min < minutenVon(ende) - minutenVon(start) && regeln.abwesendAbMinuten > 0 && min >= regeln.abwesendAbMinuten;
        el.className = `vs-vorschau ${gewertet ? 'warnung' : ''}`;
        el.innerHTML = `<i class="bi bi-info-circle"></i> ${e(text)}${gewertet ? ' Zählt als Fehlstunde.' : ''}${mehrtaegig || bz > ende ? ' Weitere Stunden im Zeitraum werden ebenfalls als Fehlzeiten eingetragen.' : ''}`;
        return true;
      };
      o.querySelectorAll('[data-ab-vd], [data-ab-bd], [data-ab-vz], [data-ab-bz]').forEach(x => x.oninput = vorschau);
      const ganz = () => {
        const an = q('[data-ab-ganz]').checked;
        q('[data-ab-vz]').disabled = an; q('[data-ab-bz]').disabled = an;
        if (an) { q('[data-ab-vz]').value = tagesbeginn; q('[data-ab-bz]').value = tagesende; }
        vorschau();
      };
      q('[data-ab-ganz]').onchange = ganz;
      o.querySelectorAll('[data-ab-schnell]').forEach(b => b.onclick = () => {
        const art = b.dataset.abSchnell;
        q('[data-ab-vd]').value = k.datum; q('[data-ab-bd]').value = k.datum;
        q('[data-ab-ganz]').checked = false; q('[data-ab-vz]').disabled = false; q('[data-ab-bz]').disabled = false;
        if (art === 'stunde') { q('[data-ab-vz]').value = start; q('[data-ab-bz]').value = ende; }
        if (art === 'spaet') { q('[data-ab-vz]').value = start; q('[data-ab-bz]').value = jetztZeit; }
        if (art === 'frueh') { q('[data-ab-vz]').value = jetztZeit; q('[data-ab-bz]').value = ende; }
        if (art === 'rest') { if (q('[data-ab-vz]').value >= ende) q('[data-ab-vz]').value = start; q('[data-ab-bz]').value = tagesende > ende ? tagesende : ende; }
        vorschau();
      });
      if (ganzVorgabe) ganz(); else vorschau();
      q('[data-ab-speichern]').onclick = async ev => {
        if (!vorschau()) return;
        const knopf = ev.currentTarget;
        knopf.disabled = true;
        try {
          await senden('/api/app/klassenbuch/abwesenheit', {
            schuelerIds: ids, von: `${q('[data-ab-vd]').value}T${q('[data-ab-vz]').value}`, bis: `${q('[data-ab-bd]').value}T${q('[data-ab-bz]').value}`,
            grund: q('[data-ab-grund]').value, text: q('[data-ab-text]').value, status: verwalten ? o.querySelector('[name=ab-status]:checked')?.value ?? 'offen' : null,
            datum: k.datum, stunde: k.von, unterricht: kbU(), ganztaegig: q('[data-ab-ganz]').checked || null, ...eb(),
          });
          auswahl.clear();
          zu();
          await anwesenheitNeu();
          geaendert = true;
          toast('Abwesenheit gespeichert.');
        } catch (err) { toast(err.message, true); knopf.disabled = false; return; }
        zeichnen();
      };
      q('[data-ab-loeschen]')?.addEventListener('click', () => { zu(); abwesenheitEntfernen(ids); });
      if (f && verwalten) o.querySelectorAll('[name=ab-status]').forEach(r => r.onchange = async () => {
        try {
          await senden('/api/app/klassenbuch/abwesenheit/status', { datum: k.datum, stunde: k.von, unterricht: kbU(), schuelerIds: ids, status: r.value, ...eb() });
          geaendert = true;
          toast({ entschuldigt: 'Als entschuldigt markiert.', unentschuldigt: 'Als nicht entschuldigt markiert.', offen: 'Status auf offen gesetzt.' }[r.value]);
          await anwesenheitNeu();
          zeichnen();
          // Dialog bleibt offen (liegt über den Stundendetails und überdauert das Neuzeichnen)
        } catch (err) { toast(err.message, true); }
      });
    }, 520);
  }

  function eintragDialog(vorauswahl) {
    const sl = daten.anwesenheit?.schueler ?? [];
    const kl = klassenListe();
    const b = bereich();
    const zeitWahl = [...new Set([...zeiten.filter(z => z.nr >= b.von && z.nr <= b.bis).map(z => z.beginn), b.beginn].filter(Boolean))].sort();
    altDialog('Klassenbucheintrag', `${kopfDl()}
      <div class="ad-reihe"><label class="ad-feld">Datum<input type="date" data-ad-datum value="${k.datum}"></label>
        <label class="ad-feld">Zeit<select data-ad-zeit>${zeitWahl.map(z => `<option>${e(z)}</option>`).join('')}</select></label></div>
      <div class="ad-reihe"><label class="ad-feld breit">Schüler*innen<select multiple size="9" data-ad-schueler>${sl.map(x => `<option value="${x.id}" ${vorauswahl.includes(x.id) ? 'selected' : ''}>${e(x.name)} ${e(x.vorname)}</option>`).join('')}</select></label>
        <label class="ad-feld">Klasse<select multiple size="9" data-ad-klassen>${kl.map(x => `<option>${e(x)}</option>`).join('')}</select></label></div>
      <label class="ad-feld">Eintragskategorie<select data-ad-kategorie><option value="">Bitte wählen Sie</option>${(daten.arten?.length ? daten.arten : ['Vermerk']).map(a => `<option>${e(a)}</option>`).join('')}</select></label>
      <label class="ad-feld">Klassenbucheintrag<textarea rows="3" maxlength="1000" data-ad-text></textarea></label>
      <div class="ad-zeichen">Noch mögliche Zeichen: <input readonly data-ad-rest value="1000" aria-label="Noch mögliche Zeichen"></div>
      <div class="ad-knoepfe"><button type="button" class="ad-pille" data-ad-speichern>Speichern</button><button type="button" class="ad-pille" data-ad-zu>Schließen</button></div>`, (o, zu) => {
      const text = o.querySelector('[data-ad-text]');
      text.oninput = () => { o.querySelector('[data-ad-rest]').value = 1000 - text.value.length; };
      o.querySelector('[data-ad-speichern]').onclick = async () => {
        const art = o.querySelector('[data-ad-kategorie]').value;
        if (!art) return toast('Bitte eine Eintragskategorie wählen.', true);
        if (!text.value.trim()) return toast('Bitte einen Text eingeben.', true);
        const datum = o.querySelector('[data-ad-datum]').value, zeit = o.querySelector('[data-ad-zeit]').value;
        const ids = [...o.querySelector('[data-ad-schueler]').selectedOptions].map(x => Number(x.value));
        const klassen = [...o.querySelector('[data-ad-klassen]').selectedOptions].map(x => x.value);
        try {
          if (ids.length) for (const id of ids) daten.vermerke.unshift(await senden('/api/app/klassenbuch/vermerke', { datum, klasse: sl.find(x => x.id === id)?.klasse || kl[0], schuelerId: id, art, text: text.value, zeit }));
          else for (const x of (klassen.length ? klassen : kl.slice(0, 1))) daten.vermerke.unshift(await senden('/api/app/klassenbuch/vermerke', { datum, klasse: x, schuelerId: null, art, text: text.value, zeit }));
          auswahl.clear();
          toast('Klassenbucheintrag gespeichert.');
          zu(); zeichnen();
        } catch (err) { toast(err.message, true); }
      };
    }, 470);
  }

  // Start
  box.innerHTML = '<div class="py-5"></div>';
  modal.show();
  laden().then(() => { reiter = mitKlassenbuch() ? 'klassenbuch' : 'details'; zeichnen(); });
  return box;
}


/**
 * Pausenaufsicht als Eintrag der Detailansicht: Aufsichtsbereich als Titel, Pausenzeit, Lehrkraft (Vertretung „alt → neu“, offene bzw.
 * entfallene Aufsicht durchgestrichen). Platzhalter wie „???“ bzw. „---“ gelten als keine Lehrkraft.
 */
const ohnePlatzhalter = x => (x && !/^[?+-]+$/.test(x) ? x : '');
export function aufsichtKarte(a) {
  const lehrer = ohnePlatzhalter(a.lehrer), alt = ohnePlatzhalter(a.alt);
  const roh = String(a.gang || a.gangName || '').trim();
  const ort = roh.replace(/^(früh(aufsicht)?|fa)[\s:\-–]*/i, '').trim() || roh || 'Aufsicht';
  const liste = a.status === 'entfall' ? [{ k: '', alt: lehrer || alt }]
    : a.status === 'regulaer' ? [{ k: lehrer }]
    : [{ k: lehrer, alt: alt && alt !== lehrer ? alt : undefined }];
  return {
    aufsicht: a, datum: a.datum, von: a.nachStunde + 0.5, bis: a.nachStunde + 0.5, beginn: a.beginn, ende: a.ende,
    status: a.status === 'entfall' ? 'entfall' : 'aufsicht', ort, ortName: String(a.gangName || '').trim(),
    klassen: [], raeume: [], lehrer: liste.filter(w => w.k || w.alt), unterricht: null, fach: '', text: '',
  };
}

/** Öffnet die Details einer Pausenaufsicht; „Vorherige/Nächste Aufsicht“ blättern durch die Aufsichten des Plans. */
export function aufsichtDialog(a, kontext = {}) {
  const karte = aufsichtKarte(a);
  const alle = kontext.aufsichten?.includes(a) ? kontext.aufsichten : [a];
  return karteDialog(karte, { ...kontext, liste: alle.map(x => x === a ? karte : aufsichtKarte(x)) });
}
