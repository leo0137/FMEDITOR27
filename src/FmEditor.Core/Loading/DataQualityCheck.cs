using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Loading;

/// <summary>Gesamturteil über geladene Daten.</summary>
public enum DataQualityVerdict
{
    /// <summary>Keine oder fast keine Auffälligkeiten.</summary>
    Good,
    /// <summary>Einzelne Auffälligkeiten – einzelne Felder könnten falsch liegen.</summary>
    Questionable,
    /// <summary>Großteil unplausibel – die Offsets passen sehr wahrscheinlich nicht zur Spielversion.</summary>
    OffsetsLikelyWrong,
    /// <summary>Keine Spieler gelesen.</summary>
    Empty,
}

/// <summary>Ein Prüfpunkt mit Anzahl betroffener Spieler und einem Beispiel.</summary>
public sealed record DataQualityIssue(string Check, int Count, string Example);

/// <summary>Ergebnis der Plausibilitätsprüfung.</summary>
public sealed record DataQualityReport(
    int Total,
    int Plausible,
    DataQualityVerdict Verdict,
    IReadOnlyList<DataQualityIssue> Issues)
{
    public double PlausibleShare => Total == 0 ? 0 : Plausible / (double)Total;

    /// <summary>Kurzer Satz für die Statuszeile.</summary>
    public string Summary => Verdict switch
    {
        DataQualityVerdict.Empty => "Keine Spieler gelesen.",
        DataQualityVerdict.Good => $"Daten plausibel ({Plausible} von {Total}).",
        DataQualityVerdict.Questionable =>
            $"Daten teilweise unplausibel: {Total - Plausible} von {Total} Spielern auffällig ({Issues[0].Check}).",
        _ => $"Daten unplausibel: nur {Plausible} von {Total} Spielern stimmig. Die Offsets passen vermutlich nicht zur Spielversion.",
    };
}

/// <summary>
/// Prüft geladene Spieler auf Plausibilität: Namen, Wertebereiche aus der Offset-Datei, Geburtsjahr, doppelte IDs.
/// Falsche Offsets erkennt man daran, dass ein großer Teil der Spieler gleichzeitig unplausibel ist.
/// </summary>
public static class DataQualityCheck
{
    /// <summary>Ab diesem Anteil plausibler Spieler gilt das Ergebnis als gut.</summary>
    public const double GoodShare = 0.98;

    /// <summary>Unter diesem Anteil gelten die Offsets als falsch.</summary>
    public const double BrokenShare = 0.6;

    public static DataQualityReport Evaluate(IReadOnlyList<Player> players, StructLayout layout, DateOnly today, int skipped = 0)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(layout);

        var total = players.Count + skipped;
        if (total == 0)
        {
            return new DataQualityReport(0, 0, DataQualityVerdict.Empty, []);
        }

        var issues = new Dictionary<string, (int Count, string Example)>(StringComparer.Ordinal);
        if (skipped > 0)
        {
            issues["Eintrag nicht lesbar"] = (skipped, $"{skipped} Einträge");
        }

        var duplicates = players.GroupBy(p => p.Id).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        var plausible = 0;
        foreach (var player in players)
        {
            var problems = Check(player, layout, today);
            if (duplicates.Contains(player))
            {
                problems.Add("Doppelte Spieler-ID");
            }

            if (problems.Count == 0)
            {
                plausible++;
                continue;
            }

            foreach (var problem in problems)
            {
                issues[problem] = issues.TryGetValue(problem, out var known)
                    ? (known.Count + 1, known.Example)
                    : (1, Describe(player));
            }
        }

        var share = plausible / (double)total;
        var verdict = share >= GoodShare ? DataQualityVerdict.Good
            : share < BrokenShare ? DataQualityVerdict.OffsetsLikelyWrong
            : DataQualityVerdict.Questionable;
        var list = issues.Select(i => new DataQualityIssue(i.Key, i.Value.Count, i.Value.Example))
            .OrderByDescending(i => i.Count)
            .ToList();
        return new DataQualityReport(total, plausible, verdict, list);
    }

    /// <summary>Alle Auffälligkeiten eines einzelnen Spielers (leer = plausibel).</summary>
    public static List<string> Check(Player player, StructLayout layout, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(layout);
        var problems = new List<string>();

        if (player.Id <= 0)
        {
            problems.Add("Spieler-ID ≤ 0");
        }

        if (!IsPlausibleName(player.FirstName) && !IsPlausibleName(player.LastName) && !IsPlausibleName(player.CommonName))
        {
            problems.Add("Kein lesbarer Name");
        }

        CheckRange(problems, layout, "currentAbility", player.CurrentAbility);
        CheckRange(problems, layout, "potentialAbility", player.PotentialAbility);
        CheckRange(problems, layout, "condition", player.Condition);
        CheckRange(problems, layout, "morale", player.Morale);

        if (layout.Fields.ContainsKey("dateOfBirth"))
        {
            if (player.DateOfBirth is not { } born)
            {
                problems.Add("Geburtsdatum unlesbar");
            }
            else if (player.AgeOn(today) is not (>= 10 and <= 80))
            {
                problems.Add("Alter außerhalb 10–80");
            }
        }

        foreach (var attribute in player.Attributes)
        {
            if (layout.Fields.TryGetValue(attribute.Key, out var field) && !InRange(field, attribute.RawValue))
            {
                problems.Add("Attribut außerhalb des Wertebereichs");
                break;
            }
        }

        return problems;
    }

    /// <summary>Name aus druckbaren Zeichen, 1–64 lang, mit mindestens einem Buchstaben.</summary>
    public static bool IsPlausibleName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length <= 64
        && name.Any(char.IsLetter)
        && name.All(c => !char.IsControl(c) && c != '�');

    private static void CheckRange(List<string> problems, StructLayout layout, string fieldName, int? value)
    {
        if (value is { } v && layout.Fields.TryGetValue(fieldName, out var field) && !InRange(field, v))
        {
            problems.Add($"{field.Label ?? field.Name} außerhalb {field.Min}–{field.Max}");
        }
    }

    private static bool InRange(FieldDefinition field, long value) =>
        (field.Min is not { } min || value >= min) && (field.Max is not { } max || value <= max);

    private static string Describe(Player player) =>
        $"ID {player.Id} \"{Truncate(player.DisplayName)}\" @ 0x{player.Address:X}";

    private static string Truncate(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
