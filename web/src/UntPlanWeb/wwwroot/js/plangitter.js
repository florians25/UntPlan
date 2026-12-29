// Darstellung der Stundenpläne: Raster nach Unterrichtsstunden, Stundenkarten, Veranstaltungsleiste, Detaildialog mit Klassenbuch.
import { e, minuten, jetztMinuten, heuteIso, datumKurz, WOCHENTAGE_KURZ } from './ui.js';

/**
 * Höhe einer Regelstunde (der im Zeitraster häufigsten Stundenlänge, z. B. 45 Minuten): mindestens 80 px, bei mehr Platz so hoch, dass
 * das Raster bis zum Seitenende reicht (siehe zeileAnpassen). Längere bzw. kürzere Stunden im Verhältnis ihrer Dauer laut Zeitraster.
 */
const ZEILE_MIN = 80;
let ZEILE = ZEILE_MIN;

export const STATUSTEXT = {
  geaendert: 'Änderung', offen: 'Vertretung offen', entfall: 'Entfall', abwesend: 'vertreten', klausur: 'Prüfung',
  bereitschaft: 'Bereitschaft', buchung: 'Raumbuchung', vorgemerkt: 'vorgemerkt', veranstaltung: 'Veranstaltung',
};

/** Allgemeiner Status (die interne Vertretungsart wird im Web bewusst nicht angezeigt). */
export function statusText(k) {
  if (k.zusaetzlich && k.status === 'geaendert') return ZUSATZ_TEXT;
  return STATUSTEXT[k.status] ?? '';
}

/**
 * Zusätzliche Stunde (Marker „+“): laut Server (zusaetzlich – zusätzlicher Unterricht ohne reguläre Stunde zur selben Zeit, jede Stunde
 * mit der Vertretungsart Sondereinsatz), nie bei Verlegungen oder Veranstaltungen. Fach und Lehrkräfte stehen schlicht da (ohne „+“).
 */
const istZusatz = k => k.status === 'geaendert' && !istVerlegung(k) && !!k.zusaetzlich;
/**
 * Verlegte Stunde (Ursprung bzw. Ziel einer Verlegung): eigenes Verlegungssymbol. Der Server liefert verlegung ("von"/"nach", sonst null);
 * nur sehr alte Server ohne Symbolliste (marker): aus der Vertretungsart „Verlegung“ (nie „Statt-Vertretung“ bzw. Raumverlegung).
 */
const istVerlegung = k => k.verlegung === 'von' || k.verlegung === 'nach' || (!Array.isArray(k.marker) && /verleg/i.test(k.art || '') && !/raum/i.test(k.art || ''));
/**
 * Richtung der Verlegung (Server-Feld verlegung): "von" = ursprüngliche Stunde (von hier weg verlegt, Pfeil nach rechts),
 * "nach" = Zielstunde (hierher verlegt, Pfeil nach links). Ältere Server ohne das Feld: Entfall = ursprüngliche Stunde.
 */
const verlegungsRichtung = (k, typ) => k.verlegung === 'von' || k.verlegung === 'nach' ? k.verlegung : istEntfall(k, typ) ? 'von' : 'nach';
/** Online-Unterricht: kein Raumlabel auf der Karte, nur das Symbol unten (nicht bei Entfall bzw. abwesend). */
const istOnline = (k, typ) => !!k.online && !istEntfall(k, typ) && k.status !== 'abwesend';
/** Badge bzw. Hinweis einer zusätzlichen Unterrichtsstunde (kein Vertretungstext). */
export const ZUSATZ_TEXT = 'Zusätzl. Unterrichtsstunde';

/** Hover-Text eines geänderten Werts wie im Original: „B070 → C197“, auch bei Lehrkräften „LAN → ILK“ (erscheint nur beim Überfahren des Labels). */
/** Pfeil im Hover „alt → neu“ wie Vorlage (Bild 290): 9 × 6 px bei 14 px Schrift, Schaft 1 px, Spitze 3 px breit. */
const HOVER_PFEIL = '<svg class="u-hover-pfeil" viewBox="0 0 9 7" aria-hidden="true"><path d="M0 3.5H8.4M5.6 .7L8.4 3.5L5.6 6.3" fill="none" stroke="currentColor" stroke-width="1.1"/></svg><span class="visually-hidden"> → </span>';
const wechsel = (alt, neu) => `${alt} → ${neu}`;
/** Hover-Attribute eines geänderten Werts: „alt → neu“ (ohne Durchstreichung). */
const wechselHover = (alt, neu, lehrkraft = false) => `data-hover="${e(wechsel(alt, neu))}" data-hover-alt="${e(alt)}"`;

/**
 * Werte (Klassen, Lehrkräfte, Räume) wie im Original: neuer Wert als grüne Kürzelbox, bei offener Vertretung der
 * bisherige Wert durchgestrichen in der grünen Box. Der ersetzte alte Wert steht im Detaildialog; bei Entfall erscheinen die ursprünglichen Werte durchgestrichen.
 */
/** Lange Listen kürzen: „BEC, BRA, FIS, …“ – ohne Anzahl „+N“ (vollständig in den Stundendetails). */
/**
 * Trennzeichen in Kartenzeilen mit mehreren Werten („C007, +C101“, „SN, CS, SZ“): Komma als eigenes Element, damit es wie im Original
 * (Vorlage 329) direkt am vorigen Zeichen steht und der Abstand zum nächsten Wert bzw. Label über das Layout (karten.css .kt) festliegt.
 */
export const KOMMA = '<span class="kt">,</span> ';

export function gekuerzt(liste, max = 3, entfall = false, lehrkraft = false) {
  const l = liste || [];
  // gekürzt: „…“ zeigt beim Überfahren die vollständige Liste (grauer Hover)
  return l.length <= max + 1 ? werte(l, entfall, lehrkraft)
    // „…“ im grünen Label nur, wenn unter den ausgeblendeten Werten eine Änderung ist; sonst ohne Label (nie ein weißes Label)
    : `${werte(l.slice(0, max), entfall, lehrkraft)}${KOMMA}<span class="mehr${!entfall && l.slice(max).some(w => w.alt || w.neu) ? ' lbl' : ''}" data-hover="${e(kuerzelListe(l).join(', '))}" data-hover-art="grau">…</span>`;
}

const kuerzelListe = l => (l || []).map(w => w.k || w.alt).filter(Boolean);

export function werte(liste, entfall = false, lehrkraft = false) {
  return (liste || []).map(w => wertHtml(w, entfall, lehrkraft)).join(KOMMA);
}

/** Ein Wert: grünes Label bei Änderung („alt → neu“ im Hover), „+B070“ bei hinzugefügtem Wert, entfernter Wert durchgestrichen. */
function wertHtml(w, entfall = false, lehrkraft = false) {
  if (entfall) return e(w.alt || w.k);
  if (w.alt && !w.k) return `<span class="lbl weg">${e(w.alt)}</span>`;
  if (!w.k && w.neu) return '<span class="lbl">???</span>';
  if (w.alt) return `<span class="lbl" ${wechselHover(w.alt, w.k, lehrkraft)}>${e(w.k)}</span>`;
  // hinzugefügt (z. B. zusätzlicher Raum): „+“ im Label
  if (w.neu) return `<span class="lbl lbl-plus">+${e(w.k)}</span>`;
  return e(w.k);
}

/** Pille eines Werts im Hover einer gekürzten Liste: grau, geändert grün, abwesend/entfernt grün durchgestrichen. */
function wertPille(w, entfall = false) {
  if (entfall) return { t: w.alt || w.k };
  if (w.alt && !w.k) return { t: w.alt, a: 'weg' };
  if (!w.k && w.neu) return { t: '???', a: 'neu' };
  if (w.alt) return { t: w.k, a: 'neu' };
  if (w.neu) return { t: `+${w.k}`, a: 'neu' };
  return { t: w.k };
}

/**
 * Liste von Werten in einer Kartenzeile (mehrere Lehrkräfte bzw. Klassen): alle Werte in einer Zeile, was nicht passt, endet nur mit
 * „…“ – nie mit einer Anzahl „+N“ (die vollständige Liste steht in den Stundendetails). Hover über die gekürzte Zeile: alle Werte
 * als Pillen. html = Inhalt je Wert, pillen = { t, a } je Wert.
 */
function liste(html, pillen) {
  if (html.length < 2) return html.join('');
  return { liste: true, html: `<span class="z-namen">${html.map((h, i) => `<span class="z-w">${h}${i < html.length - 1 ? KOMMA : ''}</span>`).join('')}</span>`,
    inline: html.join(KOMMA), pillen };
}
const werteListe = (l, entfall = false, lehrkraft = false) => liste((l || []).map(w => wertHtml(w, entfall, lehrkraft)), (l || []).map(w => wertPille(w, entfall)));

function titelText(k) {
  k = ohneLehrkraftPlatzhalter(k);
  const w = l => (l || []).map(x => x.alt && x.k ? `${x.k} (statt ${x.alt})` : x.k || (x.alt ? `${x.alt} fehlt` : '???')).join(', ');
  // abwesende Klasse (Stunde läuft für die übrigen weiter): „INF13 fehlt“
  const weg = abwesend(k);
  const klassen = (k.klassen || []).map(x => weg.size && k.status !== 'entfall' && weg.has((x.k || '').toLowerCase()) ? { k: '', alt: x.k } : x);
  const text = k.status === 'klausur' && k.pruefung ? k.pruefung : k.text;
  return [k.fachName || k.fach || text, w([...klassen, ...(k.mitklassen || [])]), w(k.lehrer), k.online ? 'findet online statt' : w(k.raeume),
    k.status !== 'regulaer' ? statusText(k) : '', k.fach && text].filter(Boolean).join(' | ');
}

/**
 * Lehrkraft abwesend: eigene Stunde der angezeigten Lehrkraft wird von anderen gehalten, bzw. die Bereitschaft einer abwesenden
 * Lehrkraft fällt weg (Lehrer- und Tagesansichten) – gestrichelte Karte mit Eck-Klammern statt Entfall. Der Server liefert dafür
 * lehrerAbwesend. Im Raumplan nie: dort erscheint eine Stunde mit abwesender Lehrkraft wie im Klassenplan als grüne Änderungskarte.
 * Ebenso im Plan einer abwesenden Klasse, deren Stunde mit den übrigen Klassen weiterläuft (klasseAbwesend).
 */
export const lehrerAbwesend = (k, typ) => k.status === 'abwesend' && (typ === 'lehrer' || (typ !== 'raum' && (!!k.lehrerAbwesend || !!k.klasseAbwesend)));
/** Echter Entfall (rot, durchgestrichen); im Raumplan gilt eine verlegte Stunde weiter als Entfall. */
const istEntfall = (k, typ) => k.status === 'entfall' || (k.status === 'abwesend' && !lehrerAbwesend(k, typ));

/** Ein Wert der Stunde hat sich geändert (Fach, ersetzter, hinzugefügter bzw. entfernter Wert) – wie Karte.WertGeaendert im Server. */
const wertGeaendert = k => !!k.fachAlt || [...(k.klassen || []), ...(k.lehrer || []), ...(k.raeume || []), ...(k.mitklassen || [])].some(w => w.alt || w.neu);
/** Zusätzliche Unterrichtsstunde: alle Lehrkräfte stehen als „+“-Label (hinzugekommen) – das allein ist keine Änderung (Karte.ZusatzWertGeaendert). */
const zusatzWertGeaendert = k => !!k.fachAlt || [...(k.klassen || []), ...(k.zusaetzlich ? [] : k.lehrer || []), ...(k.raeume || []), ...(k.mitklassen || [])].some(w => w.alt || w.neu);

/** „09.10.2026 | 11:30 - 13:00“ – eine Seite einer Verlegung. */
const verlegungsZeit = z => `${datumDe(z.datum)}${z.beginn ? ` | ${z.beginn}${z.ende ? ` - ${z.ende}` : ''}` : ''}`;
/** Hover einer Verlegung: Ursprung → Ziel (ohne Angaben des Servers ein allgemeiner Hinweis). */
const verlegungsText = (k, richtung) => k.verlegungVon && k.verlegungNach ? `${verlegungsZeit(k.verlegungVon)} → ${verlegungsZeit(k.verlegungNach)}`
  : richtung === 'von' ? 'Verlegt (ursprüngliche Stunde)' : 'Verlegung (hierher verlegt)';

/**
 * Symbole oben rechts, untereinander: Verlegung (Ursprung rotes Dreieck, Ziel grünes Quadrat, je mit weißem Pfeil nach rechts; Hover
 * „Ursprung → Ziel“ nur auf dem Symbol), Entfall-Dreieck,
 * Prüfung (gelber Kreis), „+“ (zusätzliche Stunde), Änderung (grünes Quadrat). Prüfung, Zusatzstunde und Zielstunde einer Verlegung
 * zeigen darunter zusätzlich das grüne Quadrat, wenn sich ein Wert geändert hat (wie Karte.Marker im Server).
 */
/** Ein Symbol oben rechts (Name laut Karte.Marker im Server). */
function markerSymbol(name, k, typ) {
  switch (name) {
    case 'verlegungVon':
    case 'verlegungNach': {
      const richtung = name === 'verlegungVon' ? 'von' : 'nach';
      return `<i class="mk-verlegung ${richtung} ${richtung === 'von' ? 'weg' : ''}" data-hover="${e(verlegungsText(k, richtung))}"${richtung === 'von' ? ' data-hover-art="rot"' : ''} data-hover-mitte data-hover-klein></i>`;
    }
    case 'entfall': return '<i class="mk-dreieck"></i>';
    case 'pruefung': return '<i class="mk-kreis"></i>';
    case 'plus': return `<i class="mk-plus"${k.zusaetzlich ? ` data-hover="${ZUSATZ_TEXT}" data-hover-art="dunkel"` : ''}></i>`;
    case 'aenderung': return '<i class="mk-quadrat"></i>';
    case 'unbestaetigt': return '<i class="mk-frage" data-hover="Buchung noch nicht bestätigt" data-hover-art="dunkel"></i>';
    default: return '';
  }
}

function marker(k, typ) {
  // Symbole laut Server (Karte.Marker) – eine Regel für Web und Apps; eigene Ableitung nur für Karten ohne Symbolliste
  if (Array.isArray(k.marker)) {
    const m = k.marker.map(x => markerSymbol(x, k, typ)).filter(Boolean);
    return m.length ? `<span class="mks" aria-hidden="true">${m.join('')}</span>` : '';
  }
  const m = [];
  const verlegt = istVerlegung(k) && ['entfall', 'abwesend', 'geaendert', 'offen'].includes(k.status);
  const richtung = verlegt ? verlegungsRichtung(k, typ) : '';
  if (verlegt) m.push(`<i class="mk-verlegung ${richtung} ${richtung === 'von' ? 'weg' : ''}" data-hover="${e(verlegungsText(k, richtung))}"${richtung === 'von' ? ' data-hover-art="rot"' : ''} data-hover-mitte data-hover-klein></i>`);
  else if (istEntfall(k, typ)) m.push('<i class="mk-dreieck"></i>');
  if (k.status === 'klausur') { m.push('<i class="mk-kreis"></i>'); if (wertGeaendert(k)) m.push('<i class="mk-quadrat"></i>'); }
  else if (verlegt) { if (richtung === 'nach' && (k.status === 'geaendert' || k.status === 'offen') && wertGeaendert(k)) m.push('<i class="mk-quadrat"></i>'); }
  else if (k.status === 'veranstaltung') { m.push('<i class="mk-plus"></i>'); m.push('<i class="mk-quadrat"></i>'); }
  else if (istZusatz(k)) {
    m.push(`<i class="mk-plus"${k.zusaetzlich ? ` data-hover="${ZUSATZ_TEXT}" data-hover-art="dunkel"` : ''}></i>`);
    if (k.status !== 'veranstaltung' && zusatzWertGeaendert(k)) m.push('<i class="mk-quadrat"></i>');
  }
  else if (k.status === 'geaendert' || k.status === 'offen' || k.status === 'buchung') m.push('<i class="mk-quadrat"></i>');
  return m.length ? `<span class="mks" aria-hidden="true">${m.join('')}</span>` : '';
}

/** Text für das Info-Symbol: Vertretungstext und Notizen (wie im Original unten rechts auf der Karte). */
export function infoText(k) {
  const z = [];
  // Zusatzstunden: der Server liefert nur von Hand eingegebene Texte (Standardtexte entfallen) – diese erscheinen wie sonst auch
  // Prüfung: nur ihr Name (Prüfungsart, Notenschema und Teilnehmende stehen in den Stundendetails)
  if (k.status === 'klausur') { if (k.pruefung || k.text) z.push(`Prüfung: ${k.pruefung || k.text}`); }
  // Zusatzstunde (z. B. Sondereinsatz, auch ohne Fach) wie in der Vorlage: „Information zur Stunde:“ und darunter der Text
  else if (istZusatz(k) && k.text && !/^entf(ä|ae|a)llt\.?$/i.test(k.text.trim())) z.push(`Information zur Stunde:\n${k.text}`);
  else if (k.text && k.fach && !/^entf(ä|ae|a)llt\.?$/i.test(k.text.trim())) z.push(`Vertretungstext: ${k.text}`);
  // Veranstaltung (Vorlage): Info-Symbol mit dem Text der Veranstaltung
  else if (k.status === 'veranstaltung' && !k.fach && k.text) z.push(`Information zur Stunde:\n${k.text}`);
  if (k.notizLehrer) z.push(`Notizen für Lehrkräfte: ${k.notizLehrer}`);
  if (k.notizSchueler) z.push(`Notizen für Schüler*innen: ${k.notizSchueler}`);
  return z.join('\n');
}

/** Symbole unten rechts: fällige Hausaufgabe und Info (Original-Icons). */
function eckSymbole(k, typ) {
  const info = infoText(k);
  const hw = k.hausaufgabeFaellig ? '<img class="ecke-hw" src="img/wu/exact/tt-homework-icon.svg" alt="" data-hover="Hausaufgabe fällig" data-hover-art="dunkel">' : '';
  // Hinweis mittig über dem Symbol (wie in der Vorlage)
  const i = info ? `<img class="ecke-info" src="img/wu/exact/info.svg" alt="" data-hover="${e(info)}" data-hover-art="dunkel" data-hover-mitte>` : '';
  // „Findet online statt“: Symbol online_lesson unten auf der Karte (statt eines Raumlabels)
  const online = istOnline(k, typ)
    ? '<img class="ecke-online" src="img/wu/klassenbuch/online_lesson.svg" alt="Findet online statt" data-hover="Findet online statt" data-hover-art="dunkel">' : '';
  return hw || i || online ? `<span class="ecke">${online}${hw}${i}</span>` : '';
}

/**
 * Inhalt einer Karte wie im Original: im Klassenplan Lehrkraft (fett), Fach, Raum; im Lehrerplan Klasse(n) (fett), Fach, Raum;
 * im Raumplan Klasse(n), Lehrkraft, Fach. Bei zusammengefassten Kopplungen (gleiches Fach und gleicher Raum) stehen alle
 * Lehrkräfte und Klassen auf der Karte. Ohne Fach (Veranstaltung, Klausur, Buchung) steht die Bezeichnung oben.
 */
/** Abwesende Klassen einer Karte (Absenz aus UntPlan). */
const abwesend = k => new Set((k.abwesendeKlassen || []).map(x => x.toLowerCase()));
/**
 * Klassen einer Karte: eine abwesende Klasse (die Stunde läuft für die übrigen Klassen weiter) steht wie ein entfernter Wert
 * durchgestrichen im grünen Label – im Plan der übrigen Klassen, der Lehrkraft und des Raums ebenso wie im Plan der Klasse selbst.
 */
function klassenWerte(k, entfall) {
  const weg = abwesend(k);
  if (!weg.size || entfall) return werteListe(k.klassen, entfall);
  // die abwesende Klasse an ihrem Platz in der Reihe (alphabetisch), mit Komma getrennt
  return werteListe(sortiert((k.klassen || []).map(w => weg.has((w.k || '').toLowerCase()) ? { k: '', alt: w.k, neu: true } : w)));
}
/** Werte alphabetisch nach Kürzel (bzw. bisherigem Wert), ohne Groß-/Kleinschreibung – wie der Server. */
const sortiert = l => {
  const n = w => (w.k || w.alt || '').toUpperCase();
  return [...l].sort((a, b) => n(a) < n(b) ? -1 : n(a) > n(b) ? 1 : 0);
};

/**
 * Klassenplan: eigene Klasse(n) (nur mit eigene, abwesende durchgestrichen im grünen Label) und Mitklassen in EINER Reihe, alphabetisch
 * (eine abwesende Klasse steht an ihrem Platz: „ET13, INF13, ING13“), jede Klasse einmal.
 */
function klassenReihe(k, eigene) {
  const weg = abwesend(k);
  const name = w => (w.k || w.alt || '').toLowerCase();
  const alle = [...(eigene ? (k.klassen || []).map(w => weg.has((w.k || '').toLowerCase()) ? { k: '', alt: w.k, neu: true } : w) : []), ...(k.mitklassen || [])]
    .filter(w => name(w));
  const reihe = sortiert(alle.filter((w, i) => alle.findIndex(x => name(x) === name(w)) === i));
  return reihe.length ? werteListe(reihe) : '';
}

/** Kartenzeile: Text bzw. Werteliste ({ liste, html, inline, pillen }); voll = vollständiger Text für den Hover einer gekürzten Zeile. */
function zeileHtml(klasse, x, kompakt = false, voll = '') {
  if (x && typeof x === 'object') {
    if (kompakt) return `<div class="${klasse}${mitText(klasse, x.inline)}">${x.inline}</div>`;
    return `<div class="${klasse} z-liste${mitText(klasse, x.html)}" data-pillen="${e(JSON.stringify(x.pillen))}">${x.html}</div>`;
  }
  return `<div class="${klasse}${mitText(klasse, x)}"${voll ? ` data-voll="${e(voll)}"` : ''}>${x}</div>`;
}
/** Kopfzeile mit Label und weiterem Text (Kopplung „SN, CS, SZ“): Label auf der Grundlinie des übrigen Textes statt oben ausgerichtet. */
function mitText(klasse, html) {
  if ((klasse !== 'z1' && klasse !== 'z2') || typeof html !== 'string' || !html.includes('lbl')) return '';
  const rest = html.replace(/<span[^>]*class="[^"]*\blbl\b[^"]*"[^>]*>.*?<\/span>/g, '').replace(/<[^>]+>/g, '').replace(/&[a-z]+;/g, ' ');
  return /[A-Za-z0-9ÄÖÜäöüß?+]/.test(rest) ? ' mit-text' : '';
}
const zeilenText = x => x && typeof x === 'object' ? x.inline : x;

/** Platzhalter statt einer Lehrkraft (zusätzlicher Unterricht ohne Lehrkraft, offene Vertretung). */
const PLATZHALTER = ['---', '???', '+', '+++'];

/** Fehlende Lehrkraft („---“) wird vorerst nicht angezeigt; eine ersetzte Lehrkraft bleibt durchgestrichen stehen. */
export function ohneLehrkraftPlatzhalter(k) {
  if (!(k?.lehrer || []).some(w => w.k === '---')) return k;
  return { ...k, lehrer: k.lehrer.flatMap(w => w.k !== '---' ? [w] : w.alt ? [{ ...w, k: '' }] : []) };
}

/**
 * Stundenkärtchen nach Stundenplanformat (Administration → Stundenplaneinstellungen): die Elemente in der Reihenfolge des Formats
 * (1. Element fett oben), je mit Kurzname, Langname bzw. „Langname (Kurzname)“; Labels (geändert, entfallen) wie in der Standarddarstellung.
 */
function formatInhalt(k, typ, kompakt, format, namen) {
  const entfall = istEntfall(k, typ);
  const lang = (art, w, form) => {
    const kurz = w.k || w.alt || '';
    const n = namen?.[art]?.[kurz];
    return !n || form === 'kurz' ? kurz : form === 'lang' ? n : `${n} (${kurz})`;
  };
  // Werteliste mit Namensform: Labels bleiben (neuer Wert grün, entfernter durchgestrichen), nur der Text ändert sich
  const benannt = (art, liste, form) => (liste || []).map(w => ({ ...w, k: w.k ? lang(art, w, form) : w.k, alt: w.alt ? lang(art, { k: w.alt }, form) : w.alt }));
  const zeile = x => {
    switch (x.art) {
      case 'klasse': return (k.klassen || []).length ? klassenWerte({ ...k, klassen: benannt('klasse', k.klassen, x.name) }, entfall) : '';
      case 'lehrer': return werteListe(benannt('lehrer', (k.lehrer || []).filter(w => !PLATZHALTER.includes(w.k || '')), x.name), entfall, true);
      case 'raum': return istOnline(k, typ) ? '' : werteListe(benannt('raum', k.raeume, x.name), entfall);
      // ohne Fach: Prüfung bzw. Text; die Vertretungsart nur als Ersatz, nie „Sondereinsatz“ (dann bleibt die Zeile leer)
      case 'fach': return k.fach ? e(lang('fach', { k: k.fach }, x.name)) : e((k.status === 'klausur' && k.pruefung) || k.text || (/^sondereins/i.test(k.art || '') ? '' : k.art || ''));
      case 'notiz': return k.notizSchueler ? e(k.notizSchueler) : '';
      default: return '';
    }
  };
  const zeilen = format.elemente.map(zeile);
  const oben = zeilen[0] || zeilen.find(z => z) || e(k.fach || k.text || '—');
  const rest = zeilen.slice(1).filter(x => x && x !== oben);
  const rumpf = kompakt ? (rest.length ? `<div class="z2">${rest.map(zeilenText).join(KOMMA)}</div>` : '') : rest.map(x => zeileHtml('z2', x)).join('');
  return `${marker(k, typ)}${zeileHtml('z1', oben)}${rumpf}${eckSymbole(k, typ)}`;
}

/**
 * Kopplung bzw. Konferenz im Lehrerplan (wie Vorlage 375): genannt werden nur die übrigen Lehrkräfte („ERL, HAR, KEN, WEE“), nicht die
 * Lehrkraft des Plans selbst. Labels (Vertretung, Abwesenheit) bleiben immer stehen; die Stundendetails nennen weiterhin alle.
 */
export function ohneEigeneLehrkraft(k, typ, element) {
  if (typ !== 'lehrer' || !element || k.status === 'veranstaltung' || k.unbestaetigt || (k.lehrer || []).length < 2) return k;
  const ich = element.toLowerCase();
  const uebrige = k.lehrer.filter(w => w.alt || w.neu || (w.k || '').toLowerCase() !== ich);
  return uebrige.length && uebrige.length < k.lehrer.length ? { ...k, lehrer: uebrige, gekoppelt: true } : k;
}

export function karteInhalt(k, typ, kompakt = false, format = null, namen = null, element = '') {
  k = ohneEigeneLehrkraft(ohneLehrkraftPlatzhalter(k), typ, element);
  if (format?.elemente?.length && !k.ereignis) return formatInhalt(k, typ, kompakt, format, namen);
  const entfall = istEntfall(k, typ);
  // online: kein Raumlabel (auch kein künstliches) – nur das Symbol unten auf der Karte
  const raum = istOnline(k, typ) ? '' : werte(k.raeume, entfall);
  // Fachänderung: kein Label auf der Karte (wie in den Apps) – das bisherige Fach nennen Tooltip und Stundendetails
  const fach = e(k.fach || '');
  // gekürzte Fachzeile: Hover mit dem vollständigen Fachnamen
  const fachVoll = k.fachName && k.fachName !== k.fach ? k.fachName : '';
  const ohneFach = !k.fach;
  // Vertretungsart als Ersatz für ein fehlendes Fach – nie „Sondereinsatz“: ohne Fach bleibt die Zeile dann einfach weg
  const artErsatz = /^sondereins/i.test(k.art || '') ? '' : (k.art || '');
  let oben, rest, titel = '';
  if (k.status === 'gesperrt') {
    // Raumsperre (Administration): graue Fläche, mittig „Gesperrt“ (bzw. der Text der Sperre)
    return `<div class="z-gesperrt">${e(k.text || 'Gesperrt')}</div>`;
  } else if (k.unbestaetigt) {
    // nicht bestätigte Buchung (wie in der Vorlage): Lehrkraft fett oben, darunter die Bezeichnung, dann die Klassen
    const lehrer = (k.lehrer || []).filter(w => (w.k || w.alt) && !PLATZHALTER.includes(w.k || ''));
    titel = e(k.text || k.art || '—');
    oben = lehrer.length ? werteListe(lehrer, entfall, true) : titel;
    rest = [lehrer.length ? titel : '', werteListe(k.klassen, entfall)];
  } else if (k.status === 'veranstaltung') {
    // Veranstaltung: mit eingetragenen Lehrkräften oben die Lehrkräfte (lange Listen nur mit „…“ gekürzt), darunter der Text der
    // Veranstaltung (Information zur Stunde), dann der Raum – ein hinzugefügter Wert („+A103“-Label) –, zuletzt die Klassen.
    // Ohne Lehrkräfte (bzw. im eigenen Lehrerplan nur die eigene) steht der Text oben.
    // ohne Lehrkräfte kein Platzhalter („---“, „???“)
    const lehrer = (k.lehrer || []).filter(w => (w.k || w.alt) && !PLATZHALTER.includes(w.k || ''));
    const lehrerZeile = lehrer.length && (typ !== 'lehrer' || lehrer.length > 1) ? werteListe(lehrer, entfall, true) : '';
    titel = e(k.text || k.art || '—');
    oben = lehrerZeile || titel;
    rest = [lehrerZeile ? titel : '', raum, werteListe(k.klassen, entfall)];
  } else if (ohneFach && typ === 'klasse' && istZusatz(k) && (k.lehrer || []).some(w => (w.k || w.alt) && !PLATZHALTER.includes(w.k || ''))) {
    // Zusatzstunde ohne Fach (z. B. Sondereinsatz „Tageslernsituation …“) im Klassenplan wie eine Stunde (Vorlage): Lehrkraft fett oben
    // (schlicht), an Stelle des Fachs die Bezeichnung (gekürzt mit „…“, voll im Hover und im Info-Symbol), dann der Raum („+B003“)
    titel = e(k.text || artErsatz);
    oben = werteListe(k.lehrer.filter(w => (w.k || w.alt) && !PLATZHALTER.includes(w.k || '')), entfall, true);
    rest = [titel, raum, klassenReihe(k, k.klassen.length > 1 || abwesend(k).size)];
  } else if (ohneFach) {
    // Veranstaltung, Klausur, Buchung: Bezeichnung (Prüfung: ihr Name ohne freie Angaben – in jedem Plan gleich), dann Klassen,
    // Lehrkräfte (gekürzt) und Raum
    oben = e((k.status === 'klausur' && k.pruefung) || k.text || artErsatz);
    rest = [werteListe(k.klassen, entfall), typ !== 'lehrer' || k.gekoppelt || k.lehrer.length > 1 ? werteListe(k.lehrer, entfall, true) : '', raum];
    // ohne Bezeichnung (z. B. Sondereinsatz ohne Fach): die nächste Zeile rückt nach oben
    if (!oben) { const i = rest.findIndex(x => x); oben = i >= 0 ? rest.splice(i, 1)[0] : '—'; }
  } else if (typ === 'klasse') {
    const lehrer = werteListe(k.lehrer, entfall, true);
    oben = lehrer || fach;
    // Mitklassen (gekoppelt bzw. parallel identisch, z. B. INF13 auf der Karte von INF12) ganz unten in derselben Reihe wie die
    // eigene Klasse – diese nur, wenn sie fehlt (durchgestrichen im grünen Label) bzw. die Stunde mehrere Klassen hat; eine fehlende
    // Mitklasse steht ebenso durchgestrichen im grünen Label. Alle Klassen in ihrer Reihenfolge (alphabetisch), mit Komma getrennt.
    const eigene = k.klassen.length > 1 || abwesend(k).size;
    rest = [lehrer ? fach : '', raum, entfall ? (eigene ? klassenWerte(k, entfall) : '') : klassenReihe(k, eigene)];
  } else if (typ === 'raum') {
    oben = klassenWerte(k, entfall) || fach;
    // Raumänderung (neuer, hinzugefügter, entfernter bzw. offener Raum): auch im Raumplan steht der Raum als grünes Label
    // („R105 → R109“ im Hover, „+R109“, durchgestrichen) – sonst wäre die Änderung hier nicht zu sehen
    const raumGeaendert = !entfall && raum && (k.raeume || []).some(w => w.alt || w.neu);
    rest = [werteListe(k.lehrer, entfall, true), k.klassen.length ? fach : '', raumGeaendert ? raum : ''];
  } else {
    oben = klassenWerte(k, entfall) || fach;
    // Eigene Abwesenheit: die vertretende Lehrkraft als grünes Label (Hover „HOF → BEC“); ohne Vertretung (Vertretung ohne
    // Lehrkraft, weggefallene Bereitschaft) das eigene Kürzel durchgestrichen. Kopplung: alle Lehrkräfte.
    const abw = k.lehrer.filter(w => w.alt || w.k);
    // Kopplung bzw. Konferenz: die übrigen Lehrkräfte (Kolleg*innen) stehen schlicht daneben.
    const kollege = w => (k.gekoppelt || abw.length > 1) && w.k && !w.alt && !w.neu;
    const lehrerZeile = lehrerAbwesend(k, typ) ? (abw.length ? liste(abw.map(w => kollege(w) ? e(w.k) : w.k && w.alt
        ? `<span class="lbl" ${wechselHover(w.alt, w.k, true)}>${e(w.k)}</span>`
        : `<span class="lbl weg">${e(w.alt || w.k)}</span>`), abw.map(w => kollege(w) ? { t: w.k } : w.k && w.alt ? { t: w.k, a: 'neu' } : { t: w.alt || w.k, a: 'weg' })) : '')
      // Vertretung: die vertretende Lehrkraft als grünes Label – auch im eigenen Plan der vertretenden Lehrkraft (bei reiner
      // Raumänderung liefert der Server die Lehrkraft ohne Änderung, dann kein Label)
      : k.gekoppelt || k.lehrer.length > 1 || k.lehrer.some(w => w.alt || w.neu) ? werteListe(k.lehrer, entfall, true) : '';
    rest = [k.klassen.length ? fach : '', raum, lehrerZeile];
  }
  const zeilen = rest.filter(x => x);
  // Hover einer gekürzten Zeile: jede Zeile für sich (Werteliste als Pillen, Fach mit vollem Namen, sonst der vollständige Text)
  const voll = x => x === fach && fachVoll ? fachVoll : titel && x === titel ? (k.text || k.art || '') : '';
  const rumpf = kompakt ? (zeilen.length ? `<div class="z2">${zeilen.map(zeilenText).join(KOMMA)}</div>` : '') : zeilen.map(x => zeileHtml('z2', x, false, voll(x))).join('');
  return `${marker(k, typ)}${zeileHtml('z1', oben, false, voll(oben))}${rumpf}${eckSymbole(k, typ)}`;
}

/** CSS-Klassen einer Karte (Status, Lehrkraft abwesend, vergangen). */
export function kartenKlasse(k, typ, jetztIso, jetzt) {
  // abwesende Klasse: im Plan der übrigen Klassen, der Lehrkraft und des Raums eine grüne Änderungskarte (Status „geaendert“ vom
  // Server), im Plan der abwesenden Klasse selbst wie „Lehrkraft abwesend“ (klasseAbwesend → lehrer-abwesend)
  return [k.status, k.unbestaetigt ? 'unbestaetigt' : '', lehrerAbwesend(k, typ) ? 'lehrer-abwesend' : '', istEntfall(k, typ) && k.status === 'abwesend' ? 'entfall' : '',
    vergangen(k, jetztIso, jetzt) && k.status === 'regulaer' ? 'vergangen' : ''].filter(Boolean).join(' ');
}

function vergangen(k, jetztIso, jetzt) {
  return k.datum < jetztIso || (k.datum === jetztIso && k.ende && minuten(k.ende) <= jetzt);
}

/** Grüne Karte (Änderung, Vertretung, Raumänderung, Zusatzstunde, offene Vertretung) – hat bei parallelen Blöcken Vorrang. */
export const istGrueneKarte = k => k.status === 'geaendert' || k.status === 'offen';

/**
 * Spuren für gleichzeitige Karten: immer nebeneinander. Gruppen zusammenhängender Karten nach Beginn (längere zuerst);
 * innerhalb einer Gruppe kommen grüne Karten zuerst an die Reihe und stehen damit immer ganz links, danach die übrigen
 * in der bisherigen Reihenfolge. Jede Karte kommt in die erste Spur, in der sie keine andere Karte überlappt (übrige Karten
 * erst rechts neben gleichzeitigen grünen Karten). Ohne grüne Karten ist das genau die bisherige Verteilung.
 */
export function spuren(karten) {
  const sortiert = [...karten].sort((a, b) => a.von - b.von || b.bis - a.bis);
  const gruppen = [];
  let gruppe = null, ende = -1;
  for (const k of sortiert) {
    if (!gruppe || k.von > ende) { gruppe = []; gruppen.push(gruppe); ende = k.bis; }
    gruppe.push(k);
    ende = Math.max(ende, k.bis);
  }
  const res = new Map();
  for (const g of gruppen) {
    const belegt = [];
    const ueber = (a, b) => a.von <= b.bis && b.von <= a.bis;
    for (const k of [...g.filter(istGrueneKarte), ...g.filter(x => !istGrueneKarte(x))]) {
      // übrige Karten erst rechts neben jeder gleichzeitigen grünen Karte
      let ab = 0;
      if (!istGrueneKarte(k)) belegt.forEach((liste, i) => { if (liste.some(o => istGrueneKarte(o) && ueber(o, k))) ab = i + 1; });
      let spur = belegt.findIndex((liste, i) => i >= ab && liste.every(o => !ueber(o, k)));
      if (spur < 0) { spur = belegt.length; belegt.push([]); }
      belegt[spur].push(k);
      res.set(k, { spur, anzahl: 0 });
    }
    for (const k of g) res.get(k).anzahl = belegt.length;
  }
  return res;
}

/** Fachfarbe als CSS-Variable für den Akzentbalken (nur gültige #RRGGBB-Werte). */
export const fachStil = k => /^#[0-9a-f]{6}$/i.test(k.farbe || '') ? `--fach:${k.farbe};` : '';

const hhmm = m => `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`;

/**
 * Pausenzeilen mit Aufsichten im Maßstab ihrer Dauer laut Zeitraster: 1,5 px je Minute (eine 20-Minuten-Pause = 30 px). Die Pausen haben
 * einen eigenen, festen Maßstab – die Stunden wachsen mit der Fensterhöhe (Raster bis zum Seitenende), die Pausen bleiben so knapp, wie
 * sie im Plan stehen; untereinander bleiben Pausen (15, 20, 25 Minuten, Frühaufsicht, Mittagspause) im Verhältnis ihrer Dauer.
 */
const PAUSE_PRO_MINUTE = 1.5;

/** Dauer einer Stunde laut Zeitraster (Minuten, mindestens 1). */
const stundenDauer = z => Math.max(1, minuten(z.ende) - minuten(z.beginn));

/** Länge der Regelstunde: die häufigste Stundenlänge des Zeitrasters (bei Gleichstand die kürzere). */
function regelDauer(zeiten) {
  const anzahl = new Map();
  for (const z of zeiten) anzahl.set(stundenDauer(z), (anzahl.get(stundenDauer(z)) ?? 0) + 1);
  return [...anzahl].sort((x, y) => y[1] - x[1] || x[0] - y[0])[0]?.[0] ?? 45;
}

/**
 * Pausen mit Zeile im Raster: dort, wo im Zeitraster wirklich eine Pause liegt (Ende ≠ nächster Beginn) bzw. vor der ersten und nach der
 * letzten Stunde, und in dieser Woche eine Pausenaufsicht stattfindet. Liefert je Pause (nach Stunde) die Dauer in Minuten: zwischen
 * zwei Stunden aus deren Uhrzeiten, vor der ersten bzw. nach der letzten Stunde aus den Uhrzeiten der Aufsicht (Pausendauer aus UntPlan);
 * ohne Uhrzeiten (ältere Server) die häufigste Pausenlänge des Rasters.
 */
function pausenDauern(zeiten, aufsichten) {
  const pausenNach = new Set((aufsichten || []).map(a => a.nachStunde));
  const luecken = zeiten.slice(1).map((z, i) => minuten(z.beginn) - minuten(zeiten[i].ende)).filter(m => m > 0);
  const haeufig = new Map();
  for (const m of luecken) haeufig.set(m, (haeufig.get(m) ?? 0) + 1);
  const ueblich = [...haeufig].sort((x, y) => y[1] - x[1] || y[0] - x[0])[0]?.[0] ?? 20;
  const ausAufsicht = nach => {
    const a = (aufsichten || []).find(x => x.nachStunde === nach && x.beginn && x.ende && minuten(x.ende) > minuten(x.beginn));
    return a ? minuten(a.ende) - minuten(a.beginn) : ueblich;
  };
  const res = new Map();
  zeiten.forEach((z, i) => {
    const vorher = i === 0 ? z.nr - 1 : zeiten[i - 1].nr;
    if (!pausenNach.has(vorher)) return;
    if (i === 0) res.set(vorher, ausAufsicht(vorher));
    else if (zeiten[i - 1].ende !== z.beginn) res.set(vorher, Math.max(1, minuten(z.beginn) - minuten(zeiten[i - 1].ende)));
  });
  const letzte = zeiten[zeiten.length - 1].nr;
  if (pausenNach.has(letzte)) res.set(letzte, ausAufsicht(letzte));
  return res;
}

/**
 * Raster bis zum Seitenende: verfügbare Höhe (Fenster abzüglich Kopf mit Tagen und Legende unten sowie der Pausenzeilen) auf die Stunden
 * im Verhältnis ihrer Dauer verteilen, die Regelstunde nie unter 80 px – auf hohen Bildschirmen (z. B. Handy in der Desktop-Ansicht)
 * füllt der Plan so die ganze Seite.
 */
function zeileAnpassen(zeiten, pausen) {
  const RESERVE = 200;
  const regel = regelDauer(zeiten);
  const stunden = zeiten.reduce((s, z) => s + stundenDauer(z) / regel, 0);
  const pausenHoehe = [...pausen.values()].reduce((s, m) => s + m * PAUSE_PRO_MINUTE, 0);
  const hoehe = typeof window === 'undefined' ? 0 : window.innerHeight;
  ZEILE = Math.max(ZEILE_MIN, Math.floor((hoehe - RESERVE - pausenHoehe) / Math.max(1, stunden)));
}

/**
 * Zeilenaufbau aus dem Zeitraster: je Stunde eine Zeile (Höhe im Verhältnis ihrer Dauer zur Regelstunde), dazu je Pause mit Aufsicht
 * eine Pausenzeile im Maßstab ihrer Dauer (siehe pausenDauern). Liefert Ober- und Unterkante jeder Stunde sowie Oberkante und Höhe jeder
 * Pausenzeile (auf ganze Pixel gerundet, ohne dass sich Rundungen aufsummieren).
 */
function zeilenAufbau(zeiten, pausen) {
  const regel = regelDauer(zeiten);
  const oben = [], unten = [], pause = new Map(), pauseHoehe = new Map();
  let y = 0;
  // Aufsicht vor der ersten bzw. nach der letzten Stunde (z. B. Frühaufsicht 15 Minuten) liegt außerhalb der Stunden: im Maßstab der
  // Stunden, damit ihre Dauer laut Zeitraster sichtbar stimmt (15 Minuten = ein Drittel einer 45-Minuten-Stunde); Pausen zwischen
  // den Stunden behalten ihren knappen eigenen Maßstab
  const neuePause = (nach, rand = false) => {
    const y0 = Math.round(y);
    y += pausen.get(nach) * (rand ? ZEILE / regel : PAUSE_PRO_MINUTE);
    pause.set(nach, y0);
    pauseHoehe.set(nach, Math.round(y) - y0);
  };
  zeiten.forEach((z, i) => {
    const vorher = i === 0 ? z.nr - 1 : zeiten[i - 1].nr;
    if (pausen.has(vorher)) neuePause(vorher, i === 0);
    oben.push(Math.round(y));
    y += ZEILE * stundenDauer(z) / regel;
    unten.push(Math.round(y));
  });
  const letzte = zeiten[zeiten.length - 1].nr;
  if (pausen.has(letzte)) neuePause(letzte, true);
  return { oben, unten, pause, pauseHoehe, hoehe: Math.round(y) };
}

/** Position der Jetzt-Linie (null außerhalb des Unterrichts). */
function jetztPosition(zeiten, aufbau, jetzt) {
  for (let i = 0; i < zeiten.length; i++) {
    const b = minuten(zeiten[i].beginn), en = minuten(zeiten[i].ende);
    if (jetzt >= b && jetzt < en) return Math.round(aufbau.oben[i] + (jetzt - b) / Math.max(1, en - b) * (aufbau.unten[i] - aufbau.oben[i]));
    if (i + 1 < zeiten.length && jetzt >= en && jetzt < minuten(zeiten[i + 1].beginn)) {
      const p = aufbau.pause.get(zeiten[i].nr);
      return p === undefined ? aufbau.oben[i + 1] : Math.round(p + (jetzt - en) / Math.max(1, minuten(zeiten[i + 1].beginn) - en) * aufbau.pauseHoehe.get(zeiten[i].nr));
    }
  }
  return null;
}

/** Senkrechte Lage einer Uhrzeit (Minuten) im Raster; vor der ersten bzw. nach der letzten Stunde an deren Rand. */
function zeitY(zeiten, aufbau, m) {
  const n = zeiten.length - 1;
  if (m <= minuten(zeiten[0].beginn)) return aufbau.oben[0];
  if (m >= minuten(zeiten[n].ende)) return aufbau.unten[n];
  return jetztPosition(zeiten, aufbau, m) ?? aufbau.oben[0];
}

const ABW_ART = { verspaetet: 'Verspätet', vorzeitig: 'Vorzeitig gegangen' };

/**
 * Eigene Abwesenheit (Lehrkraft bzw. Schüler*in) als fast deckende graublaue Fläche über den Stunden (Karten scheinen blass durch und
 * bleiben anklickbar), „Abwesend“ bzw. das Kürzel des Grunds steht mittig auf der Fläche.
 * Ein- und ausblendbar über „⋮“ → „Abwesenheiten anzeigen“ (Klasse ohne-abwesenheiten am Raster).
 */
function abwesenheitFlaechen(liste, zeiten, aufbau) {
  return liste.map(a => {
    const y0 = zeitY(zeiten, aufbau, minuten(a.von)), y1 = zeitY(zeiten, aufbau, minuten(a.bis));
    if (y1 - y0 < 4) return '';
    // Fläche: bei Schüler*innen nur das Kürzel des Grunds (z. B. „K“, „?“ = offen), bei Lehrkräften „Abwesend“; ausführlich im Tooltip
    const lang = [ABW_ART[a.art] || 'Abwesend', a.grund].filter(Boolean).join(', ');
    const text = a.kuerzel || 'Abwesend';
    const titel = `${lang} (${a.von}–${a.bis})`;
    // Kürzel bzw. „Abwesend“ mittig auf der Fläche (waagerecht und senkrecht), wie im Vorbild
    const label = `<span class="tt-abw-text" style="top:${Math.round((y1 - y0) / 2)}px">${e(text)}</span>`;
    return `<div class="tt-abw" style="top:${y0}px;height:${y1 - y0}px" title="${e(titel)}" aria-label="${e(titel)}" role="note">${label}</div>`;
  }).join('');
}

/** Block an Pausenzeilen teilen: Aufsichten trennen Doppelstunden. */
function abschnitte(k, aufbau, index, durchgaengig = false) {
  if (durchgaengig) return [[k.von, k.bis]];
  const res = [];
  let start = k.von;
  for (let n = k.von; n < k.bis; n++) if (aufbau.pause.has(n) && index.has(n + 1)) { res.push([start, n]); start = n + 1; }
  res.push([start, k.bis]);
  return res;
}

const FREI = { ferien: 'Ferien', feiertag: 'Feiertag', frei: 'Unterrichtsfrei' };
const datumDe = iso => iso ? iso.split('-').reverse().join('.') : '';

/** automatisch benannter einzelner freier Tag aus UntPlan („19.10.2026“) – kein eigener Name */
const nurDatum = n => /^\d{1,2}\.\d{1,2}\.(\d{2,4})?$/.test((n || '').trim());

/** Ferien, Feiertage und freie Tage wie im Original: hellblaue Fläche je Tag, mittig Schloss + Art, Name und Zeitraum. */
function freiUeberlagerung(t) {
  const titel = FREI[t.freiArt];
  if (!titel) return t.freiGrund ? `<div class="tt-frei">${e(t.freiGrund)}</div>` : '';
  // je Tag eine eigene Fläche mit eigenem Text (Art, Name, Zeitraum) – aufeinanderfolgende freie Tage werden nicht zusammengefasst
  return `<div class="tt-ferien tag">${freiInhalt([t])}</div>`;
}

/** Inhalt einer freien Fläche über einen oder mehrere Tage: Art (Ferien vor Feiertag vor unterrichtsfrei), Namen, Zeitraum. */
function freiInhalt(liste) {
  const art = ['ferien', 'feiertag', 'frei'].find(a => liste.some(x => x.freiArt === a)) ?? liste[0].freiArt;
  const titel = FREI[art];
  const namen = [...new Set(liste.map(x => (x.freiGrund || '').trim()).filter(x => x && !nurDatum(x) && x.toLowerCase() !== titel.toLowerCase()))];
  // Zeitraum: bei einem Eintrag dessen Zeitraum, sonst vom ersten bis zum letzten freien Tag (bzw. Eintrag)
  const vons = liste.map(x => x.freiVon || x.datum).filter(Boolean).sort(), bise = liste.map(x => x.freiBis || x.freiVon || x.datum).filter(Boolean).sort();
  const von = vons[0], bis = bise[bise.length - 1];
  const zeitraum = von ? (bis && bis !== von ? `${datumDe(von)} - ${datumDe(bis)}` : datumDe(von)) : '';
  return `<div class="inhalt"><div class="art"><i class="bi bi-lock-fill" aria-hidden="true"></i> ${titel}</div>${namen.length ? `<div>${e(namen.join(', '))}</div>` : ''}${zeitraum ? `<div>${zeitraum}</div>` : ''}</div>`;
}

const leisteEintrag = (text, art) => `<div class="tt-ereignis ${art}" title="${e(text)}">${e(text)}</div>`;

/** Wochentag und Datum wie im Original: „Mo 12.10.“ */
export const tagKopf = (i, iso) => { const [, m, t] = iso.split('-'); return `${WOCHENTAGE_KURZ[i] ?? ''} ${t}.${m}.`; };

/** Wochenraster als HTML. plan: Antwort von /api/app/plan; gewaehlterTag: Index für die Mobilansicht. */
export function wochenGitter(plan, { gewaehlterTag = null, kartenZeiten = false, ecke = '' } = {}) {
  // Tagesansicht (Tag - Klassen/Lehrkräfte/Räume): je Element eine Spalte (t.spalte, Beschriftung t.titel); Karten über k.spalte
  const alle = plan.zeitraster.filter(z => z.beginn && z.ende);
  if (!alle.length) return '<div class="alert alert-secondary">Kein Zeitraster übertragen.</div>';
  // Raster immer vollständig (alle Stunden des Zeitrasters), wie im Original
  const zeiten = alle;
  const index = new Map(zeiten.map((z, i) => [z.nr, i]));
  const letzte = zeiten[zeiten.length - 1].nr;
  const pausen = pausenDauern(zeiten, plan.aufsichten);
  zeileAnpassen(zeiten, pausen);
  const aufbau = zeilenAufbau(zeiten, pausen);
  const heute = heuteIso();
  const jetzt = jetztMinuten();
  const tage = plan.tage;
  const ausgewaehlt = gewaehlterTag ?? Math.max(0, tage.findIndex(t => t.datum === heute));
  const jetztY = tage.some(t => t.datum === heute) ? jetztPosition(zeiten, aufbau, jetzt) : null;
  // „abwesend …“ steht nicht zusätzlich über dem Tag – die Karten zeigen die Abwesenheit bereits
  // ebenso keine „Raum gesperrt …“ bzw. „Klasse abwesend …“ über dem Tag (die Karten zeigen das)
  const hinweise = t => t.hinweise.filter(h => !/^(abwesend|raum gesperrt|klasse abwesend)\b/i.test(h));
  const mitLeiste = tage.some(t => hinweise(t).length);

  const spaltenModus = tage.some(t => t.spalte);
  let html = `<div class="tt ${spaltenModus ? 'tt-spalten' : ''}" style="--tage:${tage.length}"><div class="tt-ecke">${ecke}</div>`;
  tage.forEach((t, i) => {
    html += spaltenModus ? `<div class="tt-tag ${i === tage.length - 1 ? 'letzter' : ''}" title="${e(t.name || t.titel)}">${e(t.titel)}</div>`
      : `<div class="tt-tag ${t.datum === heute ? 'heute' : ''} ${i === ausgewaehlt ? 'gewaehlt' : ''} ${i === plan.tage.length - 1 ? 'letzter' : ''}">${e(tagKopf(i, t.datum))}</div>`;
  });
  if (mitLeiste) {
    html += '<div class="tt-ecke"></div>';
    tage.forEach((t, i) => { html += `<div class="tt-leiste ${i === ausgewaehlt ? 'gewaehlt' : ''}">${hinweise(t).map(h => leisteEintrag(h, 'hinweis')).join('')}</div>`; });
  }

  // Zeitachse wie im Original: Beginn oben an der Stunde, Ende unten (über der Linie), dazwischen die Stundennummer
  html += `<div class="tt-achse" style="height:${aufbau.hoehe}px">`;
  // Uhrzeiten auf den Karten eingeblendet: links nur die Stundennummern (keine Uhrzeiten doppelt)
  // Stundenplanformat: Beginn-/Endzeit bzw. Stundennummer ausblenden
  const mitZeiten = !kartenZeiten && plan.format?.zeiten !== false;
  const mitNummer = plan.format?.stundennummer !== false;
  // Wie Vorlage 295/297: steht an einer Linie nur eine Uhrzeit (erste/letzte Linie, Ende = nächster Beginn), sitzt sie mittig auf der
  // Linie; nur zwei verschiedene Zeiten an derselben Linie (Pause) stehen als Ende darüber und Beginn darunter.
  const anLinie = new Map();
  zeiten.forEach((z, i) => {
    for (const [y, art, zeit] of [[aufbau.oben[i], 'beginn', z.beginn], [aufbau.unten[i], 'ende', z.ende]]) {
      if (!anLinie.has(y)) anLinie.set(y, new Map());
      anLinie.get(y).set(art, zeit);
    }
  });
  const mittig = (y, art) => { const l = anLinie.get(y); return !l.has(art === 'beginn' ? 'ende' : 'beginn') || l.get('beginn') === l.get('ende'); };
  zeiten.forEach((z, i) => {
    const oben = aufbau.oben[i], unten = aufbau.unten[i];
    if (mitZeiten) html += `<div class="tt-zeit beginn${mittig(oben, 'beginn') ? ' mittig' : ''}" style="top:${oben}px">${e(z.beginn)}</div>`;
    if (mitNummer) html += `<div class="tt-nr${mitZeiten ? '' : ' allein'}" style="top:${oben}px;height:${unten - oben}px">${e(z.bezeichnung || z.nr)}.</div>`;
    if (mitZeiten && !(zeiten[i + 1] && aufbau.oben[i + 1] === unten && mittig(unten, 'ende'))) html += `<div class="tt-zeit ende${mittig(unten, 'ende') ? ' mittig' : ''}" style="top:${unten}px">${e(z.ende)}</div>`;
  });
  // Uhrzeiten auf den Karten: auch an der ersten Linie keine Uhrzeit (Vorlage 279 – „07:45“ an der Linie gibt es nur ohne Kartenzeiten)
  if (jetztY !== null) html += `<div class="tt-jetzt-zeit" style="top:${jetztY}px">${hhmm(jetzt)}</div>`;
  html += '</div>';

  const linien = new Set();
  zeiten.forEach((z, j) => { linien.add(aufbau.oben[j]); linien.add(aufbau.unten[j]); });
  tage.forEach((t, i) => {
    html += `<div class="tt-spalte ${t.frei ? 'frei ' + e(t.freiArt || '') : ''} ${i === ausgewaehlt ? 'gewaehlt' : ''}" style="height:${aufbau.hoehe}px">`;
    html += [...linien].map(y => `<div class="tt-linie" style="top:${y}px"></div>`).join('');
    html += [...aufbau.pause].map(([nach, y]) => `<div class="tt-pause" style="top:${y}px;height:${aufbau.pauseHoehe.get(nach)}px"></div>`).join('');
    if (t.frei) html += freiUeberlagerung(t);
    // eigene Abwesenheit: graue Fläche hinter den Stunden (wird nach den Karten berechnet und hier eingefügt)
    const vorKarten = html.length, belegt = [];
    const karten = plan.karten.filter(k => (t.spalte ? k.spalte === t.spalte : k.datum === t.datum) && index.has(k.von));
    // Veranstaltungen, die nicht schon als Karte (Teilnahme) im Plan stehen – als grüne Zusatzkarte
    const ereignisKarten = t.ereignisse.filter(x => index.has(Math.max(x.von, zeiten[0].nr)) && !karten.some(k => k.text === x.titel && k.von <= x.bis && k.bis >= x.von))
      .map(x => ({ ereignis: true, datum: t.datum, von: Math.max(x.von, zeiten[0].nr), bis: Math.min(x.bis, letzte), status: 'veranstaltung', fach: '', text: x.titel, art: 'Veranstaltung', marker: ['plus', 'aenderung'],
        klassen: x.klassen.map(k => ({ k })), lehrer: x.lehrer.map(k => ({ k })), raeume: x.raeume.map(k => ({ k, neu: true })) }));
    const alleKarten = [...karten, ...ereignisKarten];
    // Pausenaufsichten in der Pausenzeile (nach der Stunde nachStunde): für die Spuren zwischen den Stunden (nachStunde + 0,5). Läuft
    // eine Karte (Block, Veranstaltung) über die Pause, stehen Karte und Aufsicht nebeneinander wie parallele Stunden (die Karte halbiert);
    // ohne überlappende Karte teilen sich nur die Aufsichten der Pause die ganze Breite
    const aufsichten = plan.aufsichten.filter(a => a.datum === t.datum && aufbau.pause.has(a.nachStunde))
      .map(a => ({ aufsicht: a, von: a.nachStunde + 0.5, bis: a.nachStunde + 0.5 }));
    const lage = spuren([...alleKarten, ...aufsichten]);
    // Karten und Aufsichten in zeitlicher Reihenfolge (von oben nach unten) ins DOM: bei gleicher Ebene liegt das spätere Element über
    // dem früheren, der Schatten einer Karte fällt so unter die folgende Aufsicht bzw. Karte und nicht auf sie
    const stuecke = [];
    for (const k of alleKarten) {
      const { spur, anzahl } = lage.get(k);
      const breite = 100 / anzahl;
      const nr = k.ereignis || k.status === 'gesperrt' ? '' : `data-karte="${plan.karten.indexOf(k)}"`;
      // Pausenaufsichten immer automatisch: Blöcke laufen über die Pause hinweg durch, die Aufsicht steht dort in eigener Spur daneben (Karte halbiert)
      for (const [von, bis] of abschnitte(k, aufbau, index, true)) {
        const iv = index.get(von), ib = index.get(Math.min(bis, letzte)) ?? iv;
        const oben = aufbau.oben[iv] + 1, h = aufbau.unten[ib] - aufbau.oben[iv] - 1;
        // Beginn und Ende links in der Karte (Einstellung „Uhrzeiten auf den Karten“); bei zwei parallelen Stunden nur in der linken
        const mitZeit = kartenZeiten && k.status !== 'gesperrt' && h >= 60 && (anzahl === 1 || (anzahl === 2 && spur === 0));
        const zeit = mitZeit ? `<span class="zt o">${e(zeiten[iv].beginn)}</span><span class="zt u">${e(zeiten[ib].ende)}</span>` : '';
        belegt.push([oben, oben + h, spur * breite, breite]);
        stuecke.push([oben, `<div class="std ${e(kartenKlasse(k, plan.typ, heute, jetzt))} ${mitZeit ? 'mit-zeit' : ''}" ${nr} tabindex="0" role="button"
          aria-label="${e(titelText(k))}" style="${fachStil(k)}top:${oben}px;height:${h}px;left:calc(${spur * breite}% + 1px);width:calc(${breite}% - 1px)">${zeit}${karteInhalt(k, plan.typ, h < 60, plan.format, plan.langnamen, plan.element)}</div>`]);
      }
    }
    // Karte (Block, Veranstaltung) läuft über diese Pause: Aufsicht in ihrer Spur neben der Karte (kleinere Schrift)
    const ueberPause = nach => alleKarten.some(k => k.von <= nach && k.bis > nach);
    for (const x of aufsichten) {
      const a = x.aufsicht, nach = a.nachStunde;
      const { spur: j, anzahl } = lage.get(x);
      const breite = 100 / anzahl;
      // auf der Karte nur der Aufsichtsbereich (z. B. „Hof“) – nicht „Früh …“ bzw. der lange Name; Details im Tooltip
      // Raumplan eines Aufsichtsorts: statt des Orts, wer dort Aufsicht führt (Vertretung als grünes Label)
      const ort = plan.typ === 'raum' ? aufsichtWer(a) : aufsichtOrt(a);
      const titel = aufsichtTitel(a);
      // Vertretung wie bei den Stundenkarten: abwesendes Kürzel durchgestrichen, Vertretung als grünes Label (ohne Vertretung
      // das abwesende Kürzel durchgestrichen im grünen Label); im Plan der abwesenden Lehrkraft gestrichelt
      const label = aufsichtLabel(a);
      // vorbei, sobald die Pause zu Ende ist – ohne eigene Endzeit gilt der Beginn der nächsten Stunde laut Zeitraster
      const ende = a.ende || plan.zeitraster.find(z => z.nr > nach && z.beginn)?.beginn;
      const vorbei = a.datum < heute || (a.datum === heute && !!ende && minuten(ende) <= jetzt);
      const pOben = aufbau.pause.get(nach), pHoehe = aufbau.pauseHoehe.get(nach);
      belegt.push([pOben, pOben + pHoehe, j * breite, breite]);
      // Label direkt hinter dem Ort (ein Leerzeichen), Hover „ALT → NEU“ wie auf den Stundenkarten – dann ohne Browser-Tooltip.
      // Lage wie die Stundenkarten: von der Linie (1px darunter) bis an die nächste Linie – füllt genau die Pausenzeile, deren Höhe
      // aus der Pausendauer im Zeitraster kommt –, gleiche Breite und Einrückung
      // Klick bzw. Enter öffnet die Details der Aufsicht (wie bei den Stundenkarten)
      stuecke.push([pOben + 1, `<div class="aufsicht u-hover-bereich ${e(aufsichtKlasse(a))} ${ueberPause(nach) ? 'schmal' : ''} ${vorbei ? 'vergangen' : ''}" style="top:${pOben + 1}px;height:${pHoehe - 1}px;left:calc(${j * breite}% + 1px);width:calc(${breite}% - 1px)"
        data-aufsicht="${plan.aufsichten.indexOf(a)}" tabindex="0" role="button" ${label ? '' : `title="${e(titel)}"`} aria-label="${e(titel)}"><span class="auf-text">${[ort ? e(ort) : '', label].filter(Boolean).join(' ')}</span></div>`]);
    }
    html += stuecke.sort((x, y) => x[0] - y[0]).map(x => x[1]).join('');
    const abw = abwesenheitFlaechen((plan.abwesenheiten || []).filter(a => a.datum === t.datum), zeiten, aufbau);
    if (abw) html = html.slice(0, vorKarten) + abw + html.slice(vorKarten);
    if (jetztY !== null) html += `<div class="tt-jetzt" style="top:${jetztY}px"></div>${t.datum === heute ? `<div class="tt-jetzt heute" style="top:${jetztY}px"></div>` : ''}`;
    html += '</div>';
  });
  html += '</div>';
  // Woche außerhalb des Planfensters der Rolle: leeres Raster mit zentrierter Meldung (Wochennavigation bleibt bedienbar)
  return plan.gesperrt ? `<div class="tt-gesperrt">${html}${sperreHtml(plan.sperrhinweis)}</div>` : html;
}

/** Meldung „keine Termine“ bei beschränkter Anzeige: weißer Kreis mit Schloss, Titel, Hinweis der Administration. */
export function sperreHtml(hinweis) {
  return `<div class="tt-sperre" role="status"><span class="tt-sperre-symbol" aria-hidden="true"><i class="bi bi-lock"></i></span>
    <p class="tt-sperre-titel">Es werden hier keine Termine angezeigt.</p>
    <p class="tt-sperre-text">${e(hinweis || 'Die Anzeige des Stundenplans ist durch Ihren Administrator beschränkt')}</p></div>`;
}

export function tagAuswahl(plan, gewaehlt) {
  return `<div class="tt-tagwahl nicht-drucken" role="group" aria-label="Tag wählen">${plan.tage.map((t, i) =>
    `<button type="button" data-tagwahl="${i}" class="${i === gewaehlt ? 'aktiv' : ''}" aria-pressed="${i === gewaehlt}">${WOCHENTAGE_KURZ[i]}<small>${tagKopf(i, t.datum).split(' ')[1]}</small></button>`).join('')}</div>`;
}

/**
 * Hover wie im Original (nur auf Labels und Symbolen unten rechts, nicht auf der ganzen Karte): grünes Label
 * „B070 → C197“ über dem geänderten Wert bzw. dunkler Hinweis über dem Info-Symbol. Ein schwebendes Element, damit es
 * nicht von der Karte abgeschnitten wird.
 */
let hoverEl = null, hoverZiel = null, hoverTimer = 0;
/**
 * Hover zeigen. ziel = Element mit data-hover (Label, Symbol) oder eine gekürzte Kartenzeile (Pillen bzw. vollständiger Text);
 * anker = Element, über dem der Hover steht (Verlegung beim Zeigen auf die Karte: das Symbol oben rechts).
 */
function hoverZeigen(ziel, anker = ziel) {
  clearTimeout(hoverTimer);
  if (!hoverEl) { hoverEl = document.createElement('div'); hoverEl.className = 'u-hover-label'; hoverEl.setAttribute('role', 'tooltip'); document.body.append(hoverEl); }
  if (hoverZiel === ziel && hoverEl.style.display && hoverEl.style.display !== 'none') return;   // ruhig stehen lassen, kein Flackern beim Bewegen
  hoverZiel?.classList.remove('hover-markiert');
  hoverZiel = ziel;
  const zeile = ziel.classList.contains('z1') || ziel.classList.contains('z2');
  // gekürzter Text mit Hover: während des Hovers leicht hinterlegt (wie in der Vorlage)
  if (zeile) ziel.classList.add('hover-markiert');
  let pillen = null;
  if (zeile && ziel.dataset.pillen) try { pillen = JSON.parse(ziel.dataset.pillen); } catch { pillen = null; }
  if (!pillen && ziel.dataset.hoverPillen) pillen = ziel.dataset.hoverPillen.split(',').map(t => ({ t }));
  const art = zeile ? 'zeile' : ziel.dataset.hoverArt || '';
  if (pillen) hoverEl.innerHTML = pillen.map(p => `<span class="${p.a ? 'p-' + e(p.a) : ''}">${e(p.t)}</span>`).join('');
  // „alt → neu“ ohne Durchstreichung; um den Pfeil etwas mehr Luft wie in der Vorlage (schmale Leerzeichen nur in der Anzeige)
  else if (zeile) hoverEl.textContent = ziel.dataset.voll || ziel.textContent.trim();
  // „alt → neu“ wie im Original: kleiner, feiner Pfeil (gezeichnet statt Schriftzeichen) mit etwas Luft links und rechts
  else hoverEl.innerHTML = (ziel.dataset.hover || '').split(' → ').map(t => e(t)).join(HOVER_PFEIL);
  hoverEl.classList.toggle('dunkel', art === 'dunkel');
  hoverEl.classList.toggle('grau', art === 'grau' && !pillen);
  hoverEl.classList.toggle('zeile', art === 'zeile' && !pillen);
  hoverEl.classList.toggle('rot', art === 'rot');
  hoverEl.classList.toggle('pillen', !!pillen);
  hoverEl.classList.toggle('klein', 'hoverKlein' in ziel.dataset);   // Verlegung: etwas kleiner
  hoverEl.style.display = pillen ? 'flex' : 'block';   // Pillen in Reihen (umbrechend)
  const r = anker.getBoundingClientRect();
  const b = hoverEl.offsetWidth, h = hoverEl.offsetHeight;
  const unten = ziel.dataset.hoverPos === 'unten';
  // grüne bzw. rote Labels und Symbole: genau mittig über dem Element; Info (dunkel): rechtsbündig; Zeilen und Pillen: linksbündig
  const mitte = !zeile && !pillen && !unten && (art === '' || art === 'rot' || 'hoverMitte' in ziel.dataset);
  const x = unten || pillen || zeile ? r.left : mitte ? r.left + r.width / 2 - b / 2 : art === 'dunkel' ? r.right - b : r.left - 4;
  const links = Math.max(6, Math.min(window.innerWidth - b - 6, x));
  hoverEl.style.left = `${Math.round(links)}px`;
  hoverEl.style.top = `${Math.round(unten ? r.bottom + 6 : Math.max(6, r.top - h - 6))}px`;
}
function hoverVerbergen(sofort = false) {
  clearTimeout(hoverTimer);
  const weg = () => { if (hoverEl) hoverEl.style.display = 'none'; hoverZiel?.classList.remove('hover-markiert'); hoverZiel = null; };
  if (sofort) weg(); else hoverTimer = setTimeout(weg, 80);
}
/** Kartenzeile gekürzt (Text bzw. Werteliste endet mit „…“)? */
function zeileGekuerzt(z) {
  const t = z.querySelector(':scope > .z-namen') ?? z;
  return t.scrollWidth > t.clientWidth + 1;
}
document.addEventListener('mouseover', ev => {
  const t = ev.target;
  const z = t.closest?.('[data-hover], [data-hover-pillen]');
  if (z && z.closest('.std, .tt-liste, .tagplan, .sd-kopf, .u-hover-bereich')) { hoverZeigen(z); return; }
  const karte = t.closest?.('.std');
  if (karte) {
    // jede gekürzte Zeile hat ihren eigenen Hover (über der Zeile)
    const zeile = t.closest('.z1, .z2');
    if (zeile && karte.contains(zeile) && zeileGekuerzt(zeile)) { hoverZeigen(zeile); return; }
  }
  if (hoverZiel) hoverVerbergen();
});
document.addEventListener('scroll', () => hoverVerbergen(true), true);
document.addEventListener('click', () => hoverVerbergen(true), true);

/**
 * Wertelisten auf den Karten: alle Werte stehen in einer Zeile; passt die Liste nicht, endet sie nur mit „…“ (text-overflow) – auf der
 * Karte nie eine Anzahl „+N“ der verdeckten Werte, die vollständige Liste zeigen Hover und Stundendetails. Reste einer früheren
 * Anzeige (Element „.mehr“ in einer Werteliste) werden entfernt.
 */
export function listenKuerzen(wurzel) {
  for (const mehr of wurzel.querySelectorAll('.std .z-liste > .mehr')) mehr.remove();
}

/** Klick auf eine Karte (bzw. Pausenaufsicht, Liste aufsichten) öffnet den Detaildialog. */
export function kartenBinden(wurzel, karten, kontext, typ = null, format = null, aufsichten = []) {
  // Stundenplanformat ohne „Zugriff auf Stundendetails“: Karten und Aufsichten sind nicht antippbar
  if (format?.details === false) { listenKuerzen(wurzel); wurzel.querySelectorAll('[data-karte], [data-aufsicht]').forEach(el => { el.removeAttribute('tabindex'); el.removeAttribute('role'); el.classList.add('ohne-details'); }); return; }
  // Pausenaufsichten: Details mit „Vorherige/Nächste Aufsicht“ durch die Aufsichten des Plans
  const aufsichtOeffnen = el => { const a = aufsichten[Number(el.dataset.aufsicht)]; if (a) aufsichtDialog(a, { ...kontext, aufsichten, typ }); };
  wurzel.querySelectorAll('[data-aufsicht]').forEach(el => {
    if (!aufsichten[Number(el.dataset.aufsicht)]) { el.removeAttribute('tabindex'); el.removeAttribute('role'); return; }
    el.addEventListener('click', () => aufsichtOeffnen(el));
    el.addEventListener('keydown', ev => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); aufsichtOeffnen(el); } });
  });
  const oeffnen = el => { const k = karten[Number(el.dataset.karte)]; if (k) karteDialog(k, { ...kontext, liste: karten, typ }); };
  listenKuerzen(wurzel);
  if (!wurzel.__kuerzen && typeof ResizeObserver === 'function') {
    let warte = 0;
    wurzel.__kuerzen = new ResizeObserver(() => { cancelAnimationFrame(warte); warte = requestAnimationFrame(() => listenKuerzen(wurzel)); });
    wurzel.__kuerzen.observe(wurzel);
  }
  wurzel.querySelectorAll('[data-karte]').forEach(el => {
    el.addEventListener('click', () => oeffnen(el));
    el.addEventListener('keydown', ev => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); oeffnen(el); } });
  });
}

/** Detailansicht einer Stunde (Aufbau wie im Original) – siehe stundendetails.js. */
export { karteDialog, aufsichtDialog } from './stundendetails.js';
import { karteDialog, aufsichtDialog } from './stundendetails.js';

/** Tagesübersicht (Elemente × Stunden). */
export function tagesGitter(tag) {
  const zeiten = tag.zeitraster;
  const max = Math.max(6, ...tag.zeilen.flatMap(z => z.karten.map(k => k.bis)));
  const spalten = zeiten.filter(z => z.nr <= max);
  let html = `<div class="tagplan"><div class="tagplan-gitter" style="grid-template-columns:130px repeat(${spalten.length}, minmax(104px, 1fr))">`;
  html += '<div class="tagplan-kopf" style="border-left:0"></div>' + spalten.map(z => `<div class="tagplan-kopf"><b>${e(z.bezeichnung)}.</b>${e(z.beginn)}–${e(z.ende)}</div>`).join('');
  const alle = [];
  const jetztIso = heuteIso(), jetzt = jetztMinuten();
  for (const zeile of tag.zeilen) {
    html += `<div class="tagplan-element">${e(zeile.kurz)}<small>${e(zeile.name !== zeile.kurz ? zeile.name : '')}</small></div>`;
    const belegt = new Set();
    const sortiert = [...zeile.karten].sort((a, b) => a.von - b.von);
    for (const z of spalten) {
      if (belegt.has(z.nr)) continue;
      const hier = sortiert.filter(k => k.von === z.nr);
      if (!hier.length) { html += '<div class="tagplan-zelle"></div>'; continue; }
      const bis = Math.min(max, Math.max(...hier.map(k => k.bis)));
      for (let n = z.nr + 1; n <= bis; n++) belegt.add(n);
      html += `<div class="tagplan-zelle" style="grid-column:span ${bis - z.nr + 1}">` + hier.map(k => {
        alle.push(k);
        return `<div class="std ${e(kartenKlasse(k, tag.typ, jetztIso, jetzt))}" data-karte="${alle.length - 1}" tabindex="0" role="button" aria-label="${e(titelText(k))}" style="${fachStil(k)}">${karteInhalt(k, tag.typ, false, null, null, zeile.kurz)}</div>`;
      }).join('') + '</div>';
    }
  }
  html += '</div></div>';
  return { html, karten: alle };
}

/** Aufsichtsbereich einer Pausenaufsicht für die Karte: Kurzname („Hof“), ohne „Früh“/„Frühaufsicht“ davor. */
function aufsichtOrt(a) {
  const roh = String(a.gang || a.gangName || '').trim();
  const ohne = roh.replace(/^(früh(aufsicht)?|fa)[\s:\-–]*/i, '').trim();
  return ohne || roh || 'Aufsicht';
}

/**
 * Raumplan eines Aufsichtsorts: wer die Aufsicht führt – die eingeteilte Lehrkraft (auch bei entfallener Aufsicht); bei Vertretung bzw.
 * offener Aufsicht nichts (das grüne Label nennt die Vertretung bzw. die eingeteilte Lehrkraft durchgestrichen).
 */
export function aufsichtWer(a) {
  if (a.status === 'vertretung' || a.status === 'vertreten' || a.status === 'offen') return '';
  return a.lehrer && !/^[?+-]+$/.test(a.lehrer) ? a.lehrer : '';
}

/**
 * Tooltip bzw. Bezeichnung einer Pausenaufsicht: Ort, Zeit und Zustand – Vertretung, vertreten durch …, Vertretung offen bzw. entfällt
 * (mit Anlass, z. B. „Abwesenheit“ oder der Titel der Veranstaltung).
 */
export function aufsichtTitel(a) {
  const ersatz = a.lehrer && !/^[?+-]+$/.test(a.lehrer) ? a.lehrer : '';
  const zustand = a.status === 'vertretung' ? ` (Vertretung für ${a.alt})`
    : a.status === 'vertreten' ? (ersatz ? ` (vertreten durch ${ersatz})` : ' (Vertretung offen)')
    : a.status === 'offen' ? ` (Vertretung offen${a.grund ? ': ' + a.grund : ''})`
    : a.status === 'entfall' ? ` (entfällt${a.grund ? ': ' + a.grund : ''})` : '';
  return `Pausenaufsicht ${a.gangName || a.gang} ${a.beginn}–${a.ende}${zustand}`;
}

/** CSS-Klasse einer Aufsicht: die offene (noch ungeplante) sieht aus wie eine vertretene mit offener Vertretung (gestrichelt). */
const aufsichtKlasse = a => a.status === 'offen' ? 'vertreten offen' : a.status;

/**
 * Vertretene Pausenaufsicht: die Vertretung als grünes Label wie auf den Stundenkarten (Hover „ALT → NEU“). Die abwesende Lehrkraft
 * steht nicht auf der Karte (nur im Hover). Offene Vertretung (Status „offen“ bzw. „vertreten“ mit „???“): die eingeteilte Lehrkraft
 * durchgestrichen im grünen Label wie bei einer offenen Lehrervertretung, Hover „Vertretung offen“ (mit Anlass).
 */
function aufsichtLabel(a) {
  if (a.status !== 'vertretung' && a.status !== 'vertreten' && a.status !== 'offen') return '';
  const ersatz = a.lehrer && !/^[?+-]+$/.test(a.lehrer) ? a.lehrer : '';
  const alt = a.alt && !/^[?+-]+$/.test(a.alt) ? a.alt : '';
  if (!ersatz && alt && a.status !== 'vertretung')
    return `<span class="lbl lbl-auf weg" data-hover="${e('Vertretung offen' + (a.grund ? ': ' + a.grund : ''))}" data-hover-art="dunkel">${e(alt)}</span>`;
  if (!ersatz) return '';
  return `<span class="lbl lbl-auf" data-hover="${e(alt ? wechsel(alt, ersatz) : '+ ' + ersatz)}"${alt ? ` data-hover-alt="${e(alt)}"` : ''}>${e(ersatz)}</span>`;
}

/** Liste eines Tages (Übersicht) mit denselben Karten, Veranstaltungen und Pausenaufsichten. */
export function tagesListe(karten, aufsichten, typ, ereignisse = [], element = '') {
  const jetztIso = heuteIso(), jetzt = jetztMinuten();
  const eintraege = [
    ...ereignisse.filter(x => x.ganztaegig && !karten.some(k => k.text === x.titel)).map(x => ({ zeit: -1, html: `<div class="eintrag"><div class="zeit">ganztägig</div>
        <div class="std veranstaltung"><div class="z1">${e(x.titel)}</div>
        ${[gekuerzt(x.klassen.map(k => ({ k })), 4), gekuerzt(x.lehrer.map(k => ({ k })), 3), werte(x.raeume.map(k => ({ k, neu: true })))].filter(Boolean).map(z => `<div class="z2">${z}</div>`).join('')}
        <div class="z3">Veranstaltung</div></div></div>` })),
    ...karten.map((k, i) => ({ zeit: minuten(k.beginn), html: `<div class="eintrag ${k.datum === jetztIso && minuten(k.beginn) <= jetzt && jetzt < minuten(k.ende) ? 'jetzt' : ''}">
        <div class="zeit"><b>${k.von === k.bis ? k.von + '.' : k.von + '.–' + k.bis + '.'}</b>${e(k.beginn)}–${e(k.ende)}</div>
        <div class="std ${e(kartenKlasse(k, typ, jetztIso, jetzt))}" data-karte="${i}" tabindex="0" role="button" aria-label="${e(titelText(k))}" style="${fachStil(k)}">${karteInhalt(k, typ, true, null, null, element)}${k.status !== 'regulaer' && k.status !== 'abwesend' && statusText(k) ? `<div class="z3">${e(statusText(k))}</div>` : ''}</div></div>` })),
    ...aufsichten.map(a => ({ zeit: minuten(a.beginn), html: `<div class="eintrag"><div class="zeit">${e(a.beginn)}–${e(a.ende)}</div>
        <div class="aufsicht ${e(aufsichtKlasse(a))}" ${aufsichtLabel(a) ? '' : `title="${e(aufsichtTitel(a))}"`}><span class="auf-text">${[e(a.gangName), typ === 'raum' && aufsichtWer(a) ? e(aufsichtWer(a)) : '', aufsichtLabel(a)].filter(Boolean).join(' ')}</span></div></div>` })),
  ].sort((a, b) => a.zeit - b.zeit);
  return `<div class="tt-liste">${eintraege.map(x => x.html).join('')}</div>`;
}
