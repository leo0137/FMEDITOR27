using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Players;

namespace FmEditor.App.ViewModels;

/// <summary>Eine Auswahl in einer Liste der Scout-Suche (Key null = egal).</summary>
public sealed record ScoutOption(string? Key, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Ein Attribut-Kriterium: Attribut und Mindestwert 1–20.</summary>
public sealed partial class AttributeCriterion : ObservableObject
{
    [ObservableProperty]
    public partial ScoutOption? Attribute { get; set; }

    [ObservableProperty]
    public partial decimal? MinValue { get; set; } = 15;
}

/// <summary>Scout-Suche über alle geladenen Spieler (Reiter "Scout").</summary>
public sealed partial class ScoutViewModel : ObservableObject
{
    public static readonly ScoutOption Any = new(null, "egal");

    public static IReadOnlyList<ScoutOption> PositionOptions { get; } =
    [
        Any, new("posGK", "TW"), new("posDL", "VL"), new("posDC", "IV"), new("posDR", "VR"), new("posWBL", "AVL"),
        new("posWBR", "AVR"), new("posDM", "DM"), new("posML", "ML"), new("posMC", "ZM"), new("posMR", "MR"),
        new("posAML", "OML"), new("posAMC", "OMZ"), new("posAMR", "OMR"), new("posST", "ST"),
    ];

    private IReadOnlyList<PlayerRow> _players = [];
    private DateOnly _today = DateOnly.FromDateTime(DateTime.Today);

    public ScoutViewModel() => Criteria = [new AttributeCriterion(), new AttributeCriterion(), new AttributeCriterion()];

    [ObservableProperty] public partial decimal? MinAge { get; set; }
    [ObservableProperty] public partial decimal? MaxAge { get; set; }
    [ObservableProperty] public partial decimal? MinCurrentAbility { get; set; }
    [ObservableProperty] public partial decimal? MinPotentialAbility { get; set; }
    [ObservableProperty] public partial ScoutOption SelectedPosition { get; set; } = Any;
    [ObservableProperty] public partial decimal? MinPositionRating { get; set; } = 15;
    [ObservableProperty] public partial string Nation { get; set; } = "";
    [ObservableProperty] public partial string Club { get; set; } = "";
    [ObservableProperty] public partial bool FreeAgentsOnly { get; set; }
    [ObservableProperty] public partial DateTime? ContractEndsBy { get; set; }
    [ObservableProperty] public partial decimal? MaxWage { get; set; }

    /// <summary>Attribute des Layouts (ohne Positionen), für die Kriterien-Auswahl.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ScoutOption> AttributeOptions { get; set; } = [Any];

    public IReadOnlyList<AttributeCriterion> Criteria { get; }

    [ObservableProperty]
    public partial IReadOnlyList<PlayerRow> Results { get; set; } = [];

    [ObservableProperty]
    public partial PlayerRow? SelectedResult { get; set; }

    [ObservableProperty]
    public partial string ResultText { get; set; } = "Filter setzen und „Suchen“ klicken.";

    /// <summary>Neue Spielerliste (nach Laden oder Neu lesen). Bestehende Treffer werden neu gefiltert.</summary>
    public void SetPlayers(IReadOnlyList<PlayerRow> players, DateOnly today)
    {
        _players = players;
        _today = today;
        var attributes = players.FirstOrDefault()?.Player.Attributes
            .Where(a => a.Group != "positions")
            .OrderBy(a => a.Label, StringComparer.CurrentCulture)
            .Select(a => new ScoutOption(a.Key, a.Label)) ?? [];
        AttributeOptions = [Any, .. attributes];
        if (Results.Count > 0)
        {
            Search();
        }
    }

    public ScoutFilter BuildFilter() => new()
    {
        MinAge = ToInt(MinAge),
        MaxAge = ToInt(MaxAge),
        MinCurrentAbility = ToInt(MinCurrentAbility),
        MinPotentialAbility = ToInt(MinPotentialAbility),
        Position = SelectedPosition.Key,
        MinPositionRating = ToInt(MinPositionRating) ?? 15,
        Nation = Nation,
        Club = Club,
        FreeAgentsOnly = FreeAgentsOnly,
        ContractEndsBy = ContractEndsBy is { } d ? DateOnly.FromDateTime(d) : null,
        MaxWage = ToInt(MaxWage),
        MinAttributes = Criteria
            .Where(c => c.Attribute?.Key is not null && c.MinValue is not null)
            .GroupBy(c => c.Attribute!.Key!)
            .ToDictionary(g => g.Key, g => g.Max(c => (int)c.MinValue!.Value)),
    };

    [RelayCommand]
    private void Search()
    {
        const int limit = 5000;
        var filter = BuildFilter();
        Results = filter.Apply(_players, r => r.Player, _today, limit);
        ResultText = Results.Count switch
        {
            0 => "Keine Treffer.",
            >= limit => $"Mehr als {limit} Treffer – die {limit} mit der höchsten CA werden gezeigt. Filter enger setzen.",
            _ => $"{Results.Count} Treffer · Doppelklick öffnet den Spieler.",
        };
    }

    [RelayCommand]
    private void Reset()
    {
        MinAge = MaxAge = MinCurrentAbility = MinPotentialAbility = MaxWage = null;
        SelectedPosition = Any;
        MinPositionRating = 15;
        Nation = Club = "";
        FreeAgentsOnly = false;
        ContractEndsBy = null;
        foreach (var criterion in Criteria)
        {
            criterion.Attribute = Any;
            criterion.MinValue = 15;
        }

        Results = [];
        ResultText = "Filter setzen und „Suchen“ klicken.";
    }

    private static int? ToInt(decimal? value) => value is { } v ? (int)v : null;
}
