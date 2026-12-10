namespace FmEditor.Core.Players;

/// <summary>
/// Suchkriterien für die Scout-Suche (wie die Spielersuche in FMRTE). Jedes Kriterium ist optional;
/// null bedeutet "egal". Attribute und Positionen werden auf der 1–20-Anzeigeskala verglichen.
/// </summary>
public sealed record ScoutFilter
{
    public int? MinAge { get; init; }
    public int? MaxAge { get; init; }
    public int? MinCurrentAbility { get; init; }
    public int? MinPotentialAbility { get; init; }

    /// <summary>Positionsfeld wie im Layout, z. B. "posST"; zusammen mit <see cref="MinPositionRating"/>.</summary>
    public string? Position { get; init; }
    public int MinPositionRating { get; init; } = 15;

    /// <summary>Teil des Nationsnamens.</summary>
    public string? Nation { get; init; }

    /// <summary>Teil des Vereinsnamens.</summary>
    public string? Club { get; init; }
    public bool FreeAgentsOnly { get; init; }

    /// <summary>Vertrag endet spätestens an diesem Tag (vereinslose Spieler zählen nicht).</summary>
    public DateOnly? ContractEndsBy { get; init; }
    public int? MaxWage { get; init; }

    /// <summary>Mindestwerte für Attribute (Schlüssel wie im Layout, Wert 1–20).</summary>
    public IReadOnlyDictionary<string, int> MinAttributes { get; init; } = new Dictionary<string, int>();

    public bool Matches(Player player, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (MinAge is not null || MaxAge is not null)
        {
            if (player.AgeOn(today) is not { } age || age < (MinAge ?? int.MinValue) || age > (MaxAge ?? int.MaxValue))
            {
                return false;
            }
        }

        if (player.CurrentAbility < (MinCurrentAbility ?? int.MinValue) || player.PotentialAbility < (MinPotentialAbility ?? int.MinValue))
        {
            return false;
        }

        if (FreeAgentsOnly ? player.ClubId is not null : !Contains(player.ClubName, Club))
        {
            return false;
        }

        if (!Contains(player.Nationality, Nation))
        {
            return false;
        }

        if (ContractEndsBy is { } by && (player.ContractEnd is not { } end || end > by))
        {
            return false;
        }

        if (MaxWage is { } maxWage && (player.Wage ?? 0) > maxWage)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(Position) && Display(player, Position) < MinPositionRating)
        {
            return false;
        }

        return MinAttributes.All(kv => Display(player, kv.Key) >= kv.Value);
    }

    /// <summary>Alle passenden Spieler, beste CA zuerst, höchstens <paramref name="limit"/>.</summary>
    public IReadOnlyList<T> Apply<T>(IEnumerable<T> items, Func<T, Player> player, DateOnly today, int limit = 5000)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(player);
        return [.. items.Where(i => Matches(player(i), today)).OrderByDescending(i => player(i).CurrentAbility).Take(limit)];
    }

    private static bool Contains(string? value, string? search) =>
        string.IsNullOrWhiteSpace(search) || (value?.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) ?? false);

    /// <summary>Anzeigewert eines Attributs; fehlt es im Layout, zählt es als 0 (Kriterium nicht erfüllt).</summary>
    private static int Display(Player player, string key) =>
        player.Attributes.FirstOrDefault(a => a.Key == key)?.DisplayValue ?? 0;
}
