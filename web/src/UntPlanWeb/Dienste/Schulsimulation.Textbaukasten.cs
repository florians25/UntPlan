using System.Text.Json;
using System.Text.RegularExpressions;

namespace UntPlanWeb.Dienste;

/// <summary>Vermerkvorlage: Art, für eine Schülerin bzw. einen Schüler, Gewicht, nur bzw. nicht in Fachgruppen und Bildungsgängen, Vorlagen.</summary>
public sealed record Vermerkvorlage(string Art, bool Schueler, double Gewicht, List<string> Gruppen, List<string> Bg, List<string> NichtBg, List<string> Vorlagen);

/// <summary>
/// Textbaukasten der Schulsimulation (eingebettete Ressource Dienste/Simulation/texte.json): Platzhalter in Vorlagen werden aus benannten
/// Listen gewählt (auch verschachtelt), so entstehen aus wenigen Bausteinen hunderte stimmige Varianten. Die Fakten (wer, wann, welcher Grund)
/// bleiben regelbasiert, nur die Formulierung variiert.
/// </summary>
public sealed class Textbaukasten
{
    private static readonly Regex Platzhalter = new(@"\{([a-zäöü]+)\}", RegexOptions.Compiled);
    public Dictionary<string, List<string>> Slots { get; init; } = new();
    public List<Vermerkvorlage> Vermerke { get; init; } = new();
    public Dictionary<string, List<string>> Entschuldigungen { get; init; } = new();
    public List<string> Krankheiten { get; init; } = new();
    public Dictionary<string, List<string>> Hausaufgaben { get; init; } = new();
    public List<string> Notizen { get; init; } = new();
    /// <summary>Zusätzliche Formulierungen der Krankmeldungen je Ausfallart (saetze, lang, kurz).</summary>
    public Dictionary<string, Dictionary<string, List<string>>> Krankmeldungen { get; init; } = new();

    private static readonly Lazy<Textbaukasten> Laden = new(() =>
    {
        using var strom = typeof(Schulsimulation).Assembly.GetManifestResourceStream("UntPlanWeb.Simulation.texte.json")
                          ?? throw new InvalidOperationException("Textbausteine fehlen.");
        using var doc = JsonDocument.Parse(strom);
        var w = doc.RootElement;
        static List<string> Liste(JsonElement e) => e.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
        static List<string> Opt(JsonElement e, string name) => e.TryGetProperty(name, out var x) ? Liste(x) : new();
        return new Textbaukasten
        {
            Slots = w.GetProperty("slots").EnumerateObject().ToDictionary(p => p.Name, p => Liste(p.Value)),
            Vermerke = w.GetProperty("vermerke").EnumerateArray().Select(v => new Vermerkvorlage(v.GetProperty("art").GetString()!, v.GetProperty("schueler").GetBoolean(),
                v.GetProperty("gewicht").GetDouble(), Opt(v, "gruppen"), Opt(v, "bg"), Opt(v, "nichtBg"), Liste(v.GetProperty("vorlagen")))).ToList(),
            Entschuldigungen = w.GetProperty("entschuldigungen").EnumerateObject().ToDictionary(p => p.Name, p => Liste(p.Value)),
            Krankheiten = Liste(w.GetProperty("krankheiten")),
            Hausaufgaben = w.GetProperty("hausaufgaben").EnumerateObject().ToDictionary(p => p.Name, p => Liste(p.Value)),
            Notizen = Liste(w.GetProperty("notizen")),
            Krankmeldungen = w.TryGetProperty("krankmeldungen", out var km)
                ? km.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateObject().ToDictionary(q => q.Name, q => Liste(q.Value)))
                : new(),
        };
    });

    public static Textbaukasten Standard => Laden.Value;

    /// <summary>Vorlage ausfüllen: bekannte Werte (z. B. n) bzw. eine zufällige Variante des gleichnamigen Bausteins; Zahlen ({s}, {a}, {b}) bleiben.</summary>
    public string Fuellen(string vorlage, Zufall z, IReadOnlyDictionary<string, string>? werte = null, int tiefe = 0) =>
        tiefe > 5 ? vorlage : Platzhalter.Replace(vorlage, m =>
        {
            var name = m.Groups[1].Value;
            if (werte is not null && werte.TryGetValue(name, out var wert)) return wert;
            return Slots.TryGetValue(name, out var liste) && liste.Count > 0 ? Fuellen(z.Wahl(liste), z, werte, tiefe + 1) : m.Value;
        });

    /// <summary>Anzahl der möglichen Ausprägungen einer Vorlage (zur Kennzahl der Vielfalt).</summary>
    public long Varianten(string vorlage, int tiefe = 0)
    {
        if (tiefe > 5) return 1;
        long n = 1;
        foreach (Match m in Platzhalter.Matches(vorlage))
            if (Slots.TryGetValue(m.Groups[1].Value, out var liste)) n *= Math.Max(1, liste.Sum(x => Varianten(x, tiefe + 1)));
        return n;
    }
}
