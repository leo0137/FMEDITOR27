using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Clubs;
using FmEditor.Core.Editing;
using FmEditor.Core.Loading;
using FmEditor.Core.Memory;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.App.ViewModels;

/// <summary>
/// Kader eines Vereins mit Massenaktionen (Presets, Vertrag ±1 Jahr) wie die Kaderliste in FMRTE.
/// Jede Änderung läuft über die <see cref="MemoryEditSession"/> und ist damit rückgängig zu machen.
/// </summary>
public sealed partial class SquadViewModel : ObservableObject
{
    private readonly GameMemory _game;
    private readonly PlayerParser _parser;
    private readonly MemoryEditSession _session;
    private readonly Action<string> _report;

    public SquadViewModel(string clubName, int clubId, IReadOnlyList<PlayerRow> players, GameMemory game, PlayerParser parser,
        MemoryEditSession session, Action<string> report)
    {
        ClubName = clubName;
        ClubId = clubId;
        Players = players;
        _game = game;
        _parser = parser;
        _session = session;
        _report = report;

        var teams = SquadTeams.Split(players, r => r.Player.TeamAddress, r => r.CurrentAbility, r => r.Age)
            .Select(t => new SquadTeamTab(t.Name, t.Members)).ToList();
        Teams = teams.Count > 1 ? [new SquadTeamTab("Alle", players), .. teams] : teams;
        SelectedTeam = Teams.Count > 1 ? Teams[1] : Teams.FirstOrDefault();
    }

    public string ClubName { get; }
    public int ClubId { get; }
    public IReadOnlyList<PlayerRow> Players { get; }
    public string Title => $"{ClubName} – FMEDITOR27";

    /// <summary>Mannschaften des Vereins (Alle, erste Mannschaft, U21, U18 …); bei nur einer Mannschaft ohne Reiter.</summary>
    public IReadOnlyList<SquadTeamTab> Teams { get; }

    public bool HasTeams => Teams.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisiblePlayers))]
    [NotifyPropertyChangedFor(nameof(TargetText))]
    public partial SquadTeamTab? SelectedTeam { get; set; }

    /// <summary>Spieler der gewählten Mannschaft (Tabelle und "Auf alle anwenden").</summary>
    public IReadOnlyList<PlayerRow> VisiblePlayers => SelectedTeam?.Members ?? Players;

    /// <summary>In der Tabelle markierte Spieler (setzt das Fenster).</summary>
    public IReadOnlyList<PlayerRow> SelectedPlayers { get; set; } = [];

    /// <summary>Aktion auf den ganzen Kader statt nur auf die markierten Spieler.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetText))]
    public partial bool ApplyToAll { get; set; } = true;

    [ObservableProperty]
    public partial bool CanEdit { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    public string TargetText => ApplyToAll ? $"gilt für alle {VisiblePlayers.Count} Spieler{(HasTeams && SelectedTeam is { Name: not "Alle" } team ? $" ({team.Name})" : "")}" : "gilt für die markierten Spieler";

    /// <summary>Markierung hat sich geändert (für den Hinweistext).</summary>
    public void SelectionChanged() => OnPropertyChanged(nameof(TargetText));

    [RelayCommand]
    private void Inspire() => Run("Inspire", view => PlayerPresets.Inspire(_session, view).ChangedFields);

    [RelayCommand]
    private void FitUp() => Run("Fit machen", view => PlayerPresets.FitUp(_session, view).ChangedFields);

    [RelayCommand]
    private void ExtendContract(string years)
    {
        if (int.TryParse(years, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var delta))
        {
            Run(delta > 0 ? $"Vertrag +{delta} Jahr(e)" : $"Vertrag {delta} Jahr(e)",
                view => BulkEdits.Count(ContractEdits.ExtendBy(_session, view, delta)));
        }
    }

    /// <summary>Liest alle Kaderspieler neu (nach Undo oder Neu-Lesen im Hauptfenster).</summary>
    public void Reload()
    {
        foreach (var row in Players)
        {
            TryReload(row);
        }
    }

    private void Run(string name, Func<StructView, int> edit)
    {
        var targets = ApplyToAll ? VisiblePlayers : SelectedPlayers;
        if (targets.Count == 0)
        {
            Status = "Keine Spieler markiert.";
            return;
        }

        try
        {
            var byView = targets.ToDictionary(r => _game.View(PlayerParser.StructName, r.Player.Address), r => r);
            var result = BulkEdits.Apply(byView.Keys, view =>
            {
                using var owner = _session.Context(byView[view].Name);
                return edit(view);
            }, view => byView[view].Name);
            Status = $"{name}: {result.ChangedFields} Werte bei {result.ChangedPlayers} von {result.Players} Spielern vorgemerkt („Speichern“ im Hauptfenster schreibt ins Spiel)."
                + (result.Skipped.Count > 0 ? $" {result.Skipped.Count} übersprungen ({result.Skipped[0]}"
                                              + (result.Skipped.Count > 1 ? " …)" : ")") : "");
        }
        catch (WriteProtectedException ex)
        {
            Status = "Nicht geschrieben: " + ex.Message;
        }
        catch (Exception ex) when (ex is MemoryAccessException or GameMemoryException or InvalidOperationException or KeyNotFoundException)
        {
            Status = "Abgebrochen (Speicher nicht lesbar): " + ex.Message;
        }

        foreach (var row in targets)
        {
            TryReload(row);
        }

        _report($"Kader {ClubName}: {Status}");
    }

    private void TryReload(PlayerRow row)
    {
        if (_game.TryView(PlayerParser.StructName, row.Player.Address) is { } view
            && PlayerLoader.TryParse(_parser, view, out var player, out _))
        {
            row.Update(player);
        }
    }
}

/// <summary>Reiter einer Mannschaft im Vereinsfenster.</summary>
public sealed record SquadTeamTab(string Name, IReadOnlyList<PlayerRow> Members)
{
    public string Label => $"{Name} ({Members.Count})";
}
