namespace FmEditor.Core.Players;

/// <summary>Ein Attribut mit Rohwert aus dem Speicher und Anzeigewert (1–20).</summary>
public sealed record PlayerAttribute(string Key, string Label, string Group, int RawValue, int DisplayValue);

/// <summary>Momentaufnahme eines Spielers, gelesen aus dem Speicher.</summary>
public sealed record Player
{
    public required ulong Address { get; init; }
    public required int Id { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public string? CommonName { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    public string? Nationality { get; init; }
    public int? ClubId { get; init; }
    public string? ClubName { get; init; }
    /// <summary>Adresse der Mannschaft (Vertrag → Team), trennt erste Mannschaft, U21, U18 … eines Vereins.</summary>
    public ulong? TeamAddress { get; init; }
    public required int CurrentAbility { get; init; }
    public required int PotentialAbility { get; init; }
    /// <summary>Fitness/Kondition als Rohwert (im Platzhalter-Layout 0–10000).</summary>
    public int? Condition { get; init; }
    public int? Morale { get; init; }
    public int? MatchSharpness { get; init; }
    public int? Jadedness { get; init; }
    /// <summary>Wochengehalt laut Vertrag (null = kein Vertrag bekannt).</summary>
    public int? Wage { get; init; }
    public DateOnly? ContractEnd { get; init; }
    public IReadOnlyList<PlayerAttribute> Attributes { get; init; } = [];

    public string DisplayName => string.IsNullOrWhiteSpace(CommonName) ? $"{FirstName} {LastName}".Trim() : CommonName;

    public int? AgeOn(DateOnly date)
    {
        if (DateOfBirth is not { } born)
        {
            return null;
        }

        var age = date.Year - born.Year;
        return date < born.AddYears(age) ? age - 1 : age;
    }
}
