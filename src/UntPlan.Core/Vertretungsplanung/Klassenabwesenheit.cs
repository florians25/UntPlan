using UntPlan.Core.Model;

namespace UntPlan.Core.Vertretungsplanung;

/// <summary>Abwesende Klasse (Veranstaltung, Klassenabsenz) in ihrem eigenen Stundenplan.</summary>
public static class Klassenabwesenheit
{
    /// <summary>
    /// Eintrag für den Plan der Klasse: Eine Stunde, die nur für andere Klassen weiterläuft (Kopplung, gemeinsamer Unterricht), behält dort und im
    /// Plan der Lehrkraft ihren Status. Im Plan der abwesenden Klasse steht sie als Entfall, denn die Klasse nimmt nicht teil. Veranstaltungen,
    /// Prüfungen und Buchungen bleiben unverändert, ebenso Unterricht, an dem bei Kl-Teil die übrigen Schüler teilnehmen.
    /// </summary>
    public static TagesEintrag Anzeige(Schuldatei d, DateOnly datum, int klasseId, TagesEintrag e)
    {
        if (!e.Findetstatt || (e.Vertretung is { } v && Vertretungen.KeinKlassenunterricht(v.Art))) return e;
        var gruppe = e.Vertretung?.Schuelergruppe is { Length: > 0 } g ? g : e.Regel is { } r ? VeranstaltungsLogik.Schuelergruppe(r) : "";
        if (!Absenzen.KlasseAbwesend(d, klasseId, datum, e.Stunde, gruppe)) return e;
        return new TagesEintrag
        {
            Stunde = e.Stunde, Regel = e.Regel, Vertretung = e.Vertretung, Status = TagesStatus.Entfall, FachId = e.FachId,
            LehrerIds = e.LehrerIds.ToList(), KlassenIds = e.KlassenIds.ToList(), RaumIds = e.RaumIds.ToList(), Kopplungsteile = e.Kopplungsteile,
        };
    }
}
