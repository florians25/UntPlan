using System.Runtime.InteropServices;
using UntPlan.App.Fenster;
using UntPlan.Core;
using UntPlan.Core.Model;
using UntPlan.Core.Planung;

namespace UntPlan.App;

/// <summary>
/// Dauerlauf der Stundenplanung (Selbsttest): zufällige Planungsschritte über die echten Wege der Fenster (Ablegen, Entplanen, Tauschkette,
/// Rückgängig, Periodenwechsel, Stammdaten löschen, fehlgeschlagene Änderung) bei mehreren offenen Plänen. Nach jedem Schritt gelten die
/// Planregeln: keine Stunde doppelt, kein Unterricht über sein Soll verplant, keine Stunde ohne Unterricht oder außerhalb des Zeitrasters.
/// </summary>
public sealed partial class HauptFenster
{
    [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr prozess, int art);

    /// <summary>Verletzte Planregeln aller Perioden.</summary>
    internal static HashSet<string> Planregeln(Schuldatei d)
    {
        var res = new HashSet<string>();
        foreach (var per in d.Perioden)
        {
            var unterrichte = (per.Unterrichte ?? new()).ToDictionary(u => u.Id);
            foreach (var g in per.Plan.GroupBy(p => (p.UnterrichtId, p.Tag, p.Stunde)).Where(g => g.Count() > 1))
                res.Add($"{per.Name}: U-Nr. {g.Key.UnterrichtId} liegt in {g.Key.Tag}-{g.Key.Stunde} {g.Count()}-mal");
            foreach (var g in per.Plan.GroupBy(p => p.UnterrichtId))
                if (!unterrichte.TryGetValue(g.Key, out var u)) res.Add($"{per.Name}: Stunde ohne Unterricht {g.Key}");
                else if (g.Count() > u.Wochenstunden) res.Add($"{per.Name}: U-Nr. {u.Id} mit {g.Count()} statt {u.Wochenstunden} Stunden verplant");
            foreach (var p in per.Plan.Where(p => p.Tag < 0 || p.Tag >= d.Zeitraster.TageProWoche || p.Stunde < 1 || p.Stunde > d.Zeitraster.StundenProTag))
                res.Add($"{per.Name}: U-Nr. {p.UnterrichtId} außerhalb des Zeitrasters ({p.Tag}-{p.Stunde})");
        }
        return res;
    }

    private List<string> Planungslauf(int schritte, Action<string> melden)
    {
        var fehler = new List<string>();
        var docVorher = AppZustand.Doc;
        var (frageVorher, infoVorher, protokollVorher) = (Ui.FrageAntwort, Ui.InfoAntwort, Ui.FehlerProtokoll);
        var protokoll = new List<string>();
        var r = new Random(11);
        var ausgefuehrt = new SortedDictionary<string, int>();
        using var waechter = new DialogWaechter();
        try
        {
            AlleSchliessen();
            var d0 = Dokument.Klonen(docVorher.Daten);
            foreach (var p in d0.Perioden) p.Fixiert = false;
            var mutter = d0.AktivePeriode;
            var von = mutter.Von.AddDays(70);
            if (d0.Perioden.All(p => p.Von != von)) Core.Module.Perioden.Neu(d0, mutter, "Planungslauf", von, null);
            AppZustand.Setzen(new Dokument(d0), false);
            Ui.FehlerProtokoll = protokoll;
            Ui.InfoAntwort = (_, _) => { };
            Ui.FrageAntwort = (_, _) => r.Next(3) > 0;
            var bekannt = Planregeln(AppZustand.D);
            var klasse = StundenplanFenster.Neu(ElementTyp.Klasse, AppZustand.D.Klassen.First().Id, false);
            var lehrer = StundenplanFenster.Neu(ElementTyp.Lehrer, AppZustand.D.Lehrer.First().Id, false);
            var raum = StundenplanFenster.Neu(ElementTyp.Raum, AppZustand.D.Raeume.First().Id, false);
            var dialog = PlanungsdialogFenster.Zeigen();
            Pumpen(300);
            var plaene = new[] { klasse, lehrer, raum };
            var handlesFrueh = 0;
            for (var i = 0; i < schritte && fehler.Count < 10; i++)
            {
                var d = AppZustand.D;
                var tag = r.Next(d.Zeitraster.TageProWoche);
                var stunde = 1 + r.Next(d.Zeitraster.StundenProTag);
                var art = "";
                var f = plaene[r.Next(plaene.Length)];
                Planstunde? Zufall() => d.Stundenplan.Count == 0 ? null : d.Stundenplan[r.Next(d.Stundenplan.Count)];
                Unterricht? Offen()
                {
                    var liste = d.Unterrichte.Where(u => !u.Ignorieren && AppZustand.Doc.Index.NichtVerplant(u) > 0).ToList();
                    return liste.Count == 0 ? null : liste[r.Next(liste.Count)];
                }
                try
                {
                    switch (r.Next(14))
                    {
                        case 0 or 1 or 2 when Zufall() is { } p:
                            art = "Stunde ziehen";
                            var idx = d.Stundenplan.IndexOf(p);
                            f.SelbsttestAblegen($"plan:{idx};{idx}", tag, stunde);
                            break;
                        case 3 when Zufall() is { } p:
                            art = "mehrere ziehen";
                            var alle = d.Stundenplan.Select((x, n) => (x, n)).Where(x => x.x.UnterrichtId == p.UnterrichtId || (x.x.Tag == p.Tag && r.Next(12) == 0)).Take(4).Select(x => x.n).ToList();
                            if (!alle.Contains(d.Stundenplan.IndexOf(p))) alle.Add(d.Stundenplan.IndexOf(p));
                            f.SelbsttestAblegen($"plan:{d.Stundenplan.IndexOf(p)};{string.Join(",", alle)}", tag, stunde);
                            break;
                        case 4 or 5 when Offen() is { } u:
                            art = "verplanen";
                            f.SelbsttestAblegen($"unterricht:{u.Id}|{1 + r.Next(2)}", tag, stunde);
                            break;
                        case 6 when Zufall() is { } p:
                            art = "entplanen";
                            f.SelbsttestEntplanen(new List<Planstunde> { p });
                            break;
                        case 7:
                            art = "Rückgängig";
                            if (AppZustand.Doc.KannRueckgaengig) AppZustand.Doc.Rueckgaengig();
                            break;
                        case 8:
                            art = "Wiederholen";
                            AppZustand.Doc.Wiederholen();
                            break;
                        case 9 when r.Next(4) == 0:
                            art = "Periodenwechsel";
                            var ziel = d.Perioden[r.Next(d.Perioden.Count)].Id;
                            AppZustand.Doc.Aendern("Periode aktivieren", AenderungsArt.Alles, x => x.AktivePeriodeId = ziel);
                            break;
                        case 10 when r.Next(6) == 0 && d.Raeume.Count > 5:
                            art = "Raum löschen";
                            var rid = d.Raeume[r.Next(d.Raeume.Count)].Id;
                            AppZustand.Doc.Aendern("Raum löschen", AenderungsArt.Stammdaten, x => Stammdaten.Loeschen(x, x.Raeume.First(e => e.Id == rid)));
                            break;
                        case 11:
                            art = "Änderung schlägt fehl";
                            try { AppZustand.Doc.Aendern("Planungslauf Fehler", AenderungsArt.Stundenplan, x => { x.Stundenplan.Clear(); throw new FormatException("Planungslauf"); }); }
                            catch (FormatException) { }
                            break;
                        case 12 or 13:
                            art = "Tauschkette";
                            dialog.SelbsttestKette(r);
                            break;
                        default: continue;
                    }
                    ausgefuehrt[art] = ausgefuehrt.GetValueOrDefault(art) + 1;
                    Pumpen(0);
                }
                catch (Exception ex) { fehler.Add($"Schritt {i} ({art}): {ex}"); }
                foreach (var t in protokoll.Where(t => !t.Contains("SetCurrentCellAddressCore"))) fehler.Add($"Schritt {i} ({art}): {t}");
                protokoll.Clear();
                foreach (var regel in Planregeln(AppZustand.D).Except(bekannt).ToList()) { fehler.Add($"Schritt {i} ({art}): {regel}"); bekannt.Add(regel); }
                foreach (var w in plaene)
                    if (w.IsDisposed) fehler.Add($"Schritt {i} ({art}): Fenster unerwartet geschlossen");
                if (i == schritte / 4) handlesFrueh = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 1);
            }
            var handles = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 1);
            melden($"INFO  Planungslauf: {string.Join(", ", ausgefuehrt.Select(x => $"{x.Value}× {x.Key}"))}; Fensterhandles {handlesFrueh} → {handles}");
            if (handlesFrueh > 0 && handles > handlesFrueh + 400) fehler.Add($"Fensterhandles wachsen von {handlesFrueh} auf {handles}");
        }
        finally
        {
            (Ui.FrageAntwort, Ui.InfoAntwort, Ui.FehlerProtokoll) = (frageVorher, infoVorher, protokollVorher);
            AlleSchliessen();
            AppZustand.Setzen(docVorher, false);
        }
        foreach (var t in fehler) melden("FEHLER Planungslauf " + t);
        return fehler;
    }
}
