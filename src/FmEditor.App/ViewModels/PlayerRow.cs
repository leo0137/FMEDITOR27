using FmEditor.Core.Players;

namespace FmEditor.App.ViewModels;

/// <summary>Eine Zeile der Spielertabelle (nur Anzeige).</summary>
public sealed class PlayerRow(Player player, DateOnly referenceDate)
{
    public Player Player { get; } = player;
    public string Name => Player.DisplayName;
    public string Nation => Player.Nationality ?? "–";
    public string Club => Player.ClubName ?? "vereinslos";
    public int? Age { get; } = player.AgeOn(referenceDate);
    public int CurrentAbility => Player.CurrentAbility;
    public int PotentialAbility => Player.PotentialAbility;
    public string Address => $"0x{Player.Address:X}";

    public bool Matches(string search) =>
        Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Club.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Nation.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>Attribute einer Gruppe für den Detailbereich.</summary>
public sealed record AttributeGroup(string Title, IReadOnlyList<PlayerAttribute> Attributes);
