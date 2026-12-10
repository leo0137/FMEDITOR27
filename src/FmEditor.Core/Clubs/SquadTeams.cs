namespace FmEditor.Core.Clubs;

/// <summary>Eine Mannschaft eines Vereins (erste Mannschaft, U21, U18 …) mit ihren Spielern.</summary>
public sealed record SquadTeam<T>(string Name, ulong? Address, IReadOnlyList<T> Members)
{
    public string Label => $"{Name} ({Members.Count})";
}

/// <summary>
/// Teilt einen Kader nach Mannschaft (Vertrag → Team) auf, so wie FMRTE erste Mannschaft, U21 und U18 trennt.
/// Den Mannschaftstyp hat das Spiel zwar gespeichert, er ist aber noch nicht gemessen: Bis dahin heißt die Mannschaft
/// mit der höchsten Durchschnittsstärke "Erste Mannschaft", die anderen werden nach dem Altersmedian benannt.
/// </summary>
public static class SquadTeams
{
    public const string FirstTeam = "Erste Mannschaft";

    public static IReadOnlyList<SquadTeam<T>> Split<T>(IEnumerable<T> players, Func<T, ulong?> team, Func<T, int> ability, Func<T, int?> age)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(ability);
        ArgumentNullException.ThrowIfNull(age);

        var groups = players
            .GroupBy(team)
            .Select(g => (Address: g.Key, Members: g.OrderByDescending(ability).ToList()))
            .OrderByDescending(g => g.Members.Average(ability))
            .ThenByDescending(g => g.Members.Count)
            .ToList();

        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<SquadTeam<T>>(groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            var (address, members) = groups[i];
            var name = address is null ? "Ohne Mannschaft"
                : i == 0 ? FirstTeam
                : NameByAge(members.Select(age).OfType<int>().ToList());
            used[name] = used.GetValueOrDefault(name) + 1;
            result.Add(new SquadTeam<T>(used[name] > 1 ? $"{name} {used[name]}" : name, address, members));
        }

        // Nach dem Benennen sortieren: erste Mannschaft, dann ältere vor jüngeren Mannschaften.
        return [.. result.OrderBy(t => Rank(t.Name)).ThenBy(t => t.Name, StringComparer.Ordinal)];
    }

    /// <summary>Altersmedian ≤ 18 → U18, ≤ 21 → U21, sonst Reserve.</summary>
    public static string NameByAge(IReadOnlyList<int> ages)
    {
        if (ages.Count == 0)
        {
            return "Mannschaft";
        }

        var sorted = ages.Order().ToList();
        var median = sorted.Count % 2 == 1
            ? sorted[sorted.Count / 2]
            : (sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2.0;
        return median <= 18 ? "U18" : median <= 21 ? "U21" : "Reserve";
    }

    private static int Rank(string name) =>
        name.StartsWith(FirstTeam, StringComparison.Ordinal) ? 0
        : name.StartsWith("Reserve", StringComparison.Ordinal) ? 1
        : name.StartsWith("U21", StringComparison.Ordinal) ? 2
        : name.StartsWith("U18", StringComparison.Ordinal) ? 3
        : name.StartsWith("Ohne", StringComparison.Ordinal) ? 5
        : 4;
}
