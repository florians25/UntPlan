using UntPlan.Core.Austausch;
using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>
/// Prüfung mit abwesender Aufsicht: Die Prüfung bleibt bestehen, die Aufsicht erscheint als offene Vertretung mit dem Text
/// „Klausuraufsicht …“. Setzt die Planung diese offene Aufsicht auf Entfall, wird die Prüfung abgesagt (<see cref="Absagen"/>): die Prüfung
/// wird gelöscht, und der Unterricht der Prüfungszeit entfällt regulär für alle Klassen bzw. Zeilen der Kopplung.
/// </summary>
public static class Klausurabsage
{
    /// <summary>Präfix im Text der offenen Aufsicht (Vertretungsfenster, Vertretungsliste, Vorschlag, Export).</summary>
    public const string AufsichtText = "Klausuraufsicht";

    /// <summary>Text der Prüfungszeile; bei abwesender Aufsicht eindeutig als offene Klausuraufsicht gekennzeichnet.</summary>
    public static string ZeilenText(Klausur k, bool aufsichtAbwesend)
    {
        var name = string.IsNullOrEmpty(k.Text) ? k.Name : $"{k.Name} {k.Text}".Trim();
        return aufsichtAbwesend ? $"{AufsichtText}: {name}" : name;
    }

    /// <summary>
    /// Vom Programm gesetzter Text einer Zeile, die aus einer Prüfung folgt (Prüfungszeile, „Klausur Name“ am entfallenden Unterricht,
    /// „Klausuraufsicht“ am eigenen Unterricht der Aufsicht)? Solche Texte kennzeichnen die Zeile nur im Desktop; sie sind kein
    /// Vertretungstext und gehen nicht an UntPlanWeb (dort erscheint die Prüfung über ihre eigenen Daten).
    /// </summary>
    public static bool IstAutomatischerText(Schuldatei d, Vertretung v)
    {
        if (v.Quelle != VertretungsQuelle.Klausur && v.KlausurId is null) return false;
        var t = (v.Text ?? "").Trim();
        if (t.Length == 0 || t == AufsichtText || t.StartsWith(AufsichtText + ":", StringComparison.Ordinal)) return true;
        if (v.KlausurId is not int id || d.Klausuren.FirstOrDefault(k => k.Id == id) is not { } k) return t.StartsWith("Klausur ", StringComparison.Ordinal);
        return t == ZeilenText(k, false) || t == ZeilenText(k, true) || t == "Klausur " + k.Name || t == k.Name;
    }

    /// <summary>Text einer Zeile für UntPlanWeb: ohne die automatische Kennzeichnung der Prüfung (nur vom Planer eingegebener Text).</summary>
    public static string WebText(Schuldatei d, Vertretung? v) =>
        v is null ? "" : IstAutomatischerText(d, v) ? "" : StundenplanAenderungen.ExportText(v.Text);

    /// <summary>Offene Klausuraufsicht: Prüfungszeile, deren Aufsicht abwesend und noch nicht vertreten ist.</summary>
    public static bool IstOffeneAufsicht(Vertretung? v) => v is { KlausuraufsichtOffen: true };

    /// <summary>Prüfung, deren offene Aufsicht unter den Zeilen ist (sonst null).</summary>
    public static Klausur? OffeneAufsicht(Schuldatei d, IEnumerable<Vertretung?> zeilen) =>
        zeilen.Where(IstOffeneAufsicht).Select(v => d.Klausuren.FirstOrDefault(k => k.Id == v!.KlausurId)).FirstOrDefault(k => k is { Aktiv: true });

    /// <summary>Prüfung mit offener Aufsicht in einer Stunde des Unterrichts (Plan, Vertretungsfenster), sonst null.</summary>
    public static Klausur? OffeneAufsicht(Schuldatei d, DateOnly datum, int stunde, int unterrichtId)
    {
        var offen = d.Vertretungen.Where(v => v.Datum == datum && v.Stunde == stunde && IstOffeneAufsicht(v)).ToList();
        if (offen.Count == 0) return null;
        if (OffeneAufsicht(d, offen.Where(v => v.UnterrichtId == unterrichtId)) is { } direkt) return direkt;
        // Prüfungszeile ohne Unterricht: gehört zur Stunde, wenn die Prüfung den Unterricht (bzw. seine Klassen) betrifft
        var klassen = Tagesplan.Regulaer(d, datum).Where(r => r.Unterricht.Id == unterrichtId && r.Stunde == stunde).SelectMany(Vertretungen.KlassenDerZeile).ToHashSet();
        return OffeneAufsicht(d, offen.Where(v => v.UnterrichtId is null && d.Klausuren.Any(k => k.Id == v.KlausurId
            && (k.UnterrichtId == unterrichtId || k.KlassenIds.Any(klassen.Contains)))));
    }

    /// <summary>Rückfrage vor dem Absagen.</summary>
    public static string Rueckfrage(Schuldatei d, Klausur k)
    {
        var ix = new DatenIndex(d);
        var klassen = string.Join(", ", k.KlassenIds.Select(id => ix.K(ElementTyp.Klasse, id)));
        var bis = Math.Max(k.StundeVon, k.StundeBis);
        var stunden = bis > k.StundeVon ? $"{k.StundeVon}. bis {bis}. Stunde" : $"{k.StundeVon}. Stunde";
        return $"Die Klausur „{k.Name}“ der Klassen {klassen} am {k.Datum:dd.MM.yyyy} ({stunden}) wird abgesagt und die Stunde entfällt. Fortfahren?";
    }

    /// <summary>
    /// Prüfung absagen: Prüfung und ihre Zeilen entfernen (zur Prüfung gewordene Buchungen kehren zurück), den Tag neu abgleichen und den
    /// Unterricht, den die Prüfung ersetzt hatte, für alle Zeilen der Kopplung regulär entfallen lassen.
    /// </summary>
    public static void Absagen(Schuldatei d, Klausur k, string benutzer = "")
    {
        // ersetzter Unterricht: Prüfungszeile der Aufsicht bzw. wegen der Prüfung entfallene Zeilen (nicht: übriger Unterricht der Aufsicht)
        var ersetzt = d.Vertretungen.Where(v => v.KlausurId == k.Id && v.Datum == k.Datum && v.UnterrichtId.HasValue && v.Quelle == VertretungsQuelle.Klausur
                && (v.Art == VertretungsArt.Klausur || (v.IstEntfall && v.Text != AufsichtText)))
            .Select(v => (Unterricht: v.UnterrichtId!.Value, v.ZeilenIndex, v.Stunde)).Distinct().ToList();
        // ohne zugeordneten Unterricht (Prüfung ersetzt den Unterricht der Klassen): Unterricht der Klassen in der Prüfungszeit
        var bis = Math.Max(k.StundeVon, k.StundeBis);
        if (ersetzt.Count == 0 && k.UnterrichtEntfaellt)
            ersetzt = Tagesplan.Regulaer(d, k.Datum).Where(r => r.Stunde >= k.StundeVon && r.Stunde <= bis && Vertretungen.KlassenDerZeile(r).Intersect(k.KlassenIds).Any())
                .Select(r => (Unterricht: r.Unterricht.Id, r.ZeilenIndex, r.Stunde)).Distinct().ToList();
        d.Klausuren.Remove(k);
        StundenplanAenderungen.KlausurZeilenEntfernen(d, k);
        Vertretungen.Aktualisieren(d, k.Datum);
        // liegt in derselben Stunde eine weitere Prüfung desselben Unterrichts, bleibt deren Zeile (die Stunde entfällt nicht)
        foreach (var (u, z, s) in ersetzt)
            if (!d.Vertretungen.Any(v => v.Datum == k.Datum && v.Stunde == s && v.UnterrichtId == u && v.ZeilenIndex == z && v.KlausurId.HasValue && v.KlausurId != k.Id))
                Vertretungen.Entfallen(d, u, z, k.Datum, s, benutzer);
    }
}
