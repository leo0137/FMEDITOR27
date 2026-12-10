using FmEditor.Core.Players;

namespace FmEditor.Core.Clubs;

/// <summary>Ein Verein mit Kennzahlen, abgeleitet aus den geladenen Spielern (Spieler → Vertrag → Team → Verein).</summary>
public sealed record ClubSummary(int Id, string Name, int PlayerCount, int AverageAbility, int BestAbility, long WageSum)
{
    /// <summary>
    /// Fasst die Spieler nach Verein zusammen. Vereinslose Spieler fallen heraus; Vereine ohne Spieler unter Vertrag
    /// tauchen (noch) nicht auf, weil die Vereinsliste des Spiels noch nicht gemessen ist.
    /// </summary>
    public static IReadOnlyList<ClubSummary> FromPlayers(IEnumerable<Player> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        return [.. players
            .Where(p => p.ClubId is not null)
            .GroupBy(p => p.ClubId!.Value)
            .Select(g =>
            {
                var name = g.Select(p => p.ClubName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? $"Verein {g.Key}";
                return new ClubSummary(g.Key, name, g.Count(),
                    (int)Math.Round(g.Average(p => p.CurrentAbility), MidpointRounding.AwayFromZero),
                    g.Max(p => p.CurrentAbility),
                    g.Sum(p => (long)(p.Wage ?? 0)));
            })
            .OrderByDescending(c => c.BestAbility)
            .ThenBy(c => c.Name, StringComparer.CurrentCulture)];
    }

    public bool Matches(string search) => Name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}
