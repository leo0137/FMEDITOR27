using CommunityToolkit.Mvvm.ComponentModel;
using FmEditor.Core.Players;

namespace FmEditor.App.ViewModels;

/// <summary>Eine Zeile der Spielertabelle. <see cref="Update"/> ersetzt den Snapshot nach einem Schreibvorgang.</summary>
public sealed class PlayerRow(Player player, DateOnly referenceDate) : ObservableObject
{
    public Player Player { get; private set; } = player;
    public string Name => Player.DisplayName;
    public string Nation => Player.Nationality ?? "–";
    public string Club => Player.ClubName ?? "vereinslos";
    public int? Age => Player.AgeOn(referenceDate);
    public int CurrentAbility => Player.CurrentAbility;
    public int PotentialAbility => Player.PotentialAbility;
    public string Address => $"0x{Player.Address:X}";
    public int? Condition => Player.Condition;
    public int? Morale => Player.Morale;
    public int? Wage => Player.Wage;
    public string ContractEnd => Player.ContractEnd is { } end ? end.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.CurrentCulture) : "–";

    public void Update(Player player)
    {
        Player = player;
        OnPropertyChanged(string.Empty);
    }

    public bool Matches(string search) =>
        Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Club.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Nation.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}
