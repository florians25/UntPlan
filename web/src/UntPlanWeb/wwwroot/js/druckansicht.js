// Druckansicht der Sprechtag-Terminlisten (Server-Seite plan.html bzw. elternplan.html): Druckdialog beim Öffnen und über den Knopf.
// Eigene Datei, weil die Inhaltsrichtlinie keine eingebetteten Skripte erlaubt.
document.querySelector('[data-drucken]')?.addEventListener('click', () => window.print());
window.addEventListener('load', () => setTimeout(() => window.print(), 300));
