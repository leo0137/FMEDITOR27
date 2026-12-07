using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;
using FmEditor.Memory.Windows;

namespace FmEditor.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private static readonly Dictionary<string, string> GroupTitles = new()
    {
        ["technical"] = "Technik",
        ["mental"] = "Mental",
        ["physical"] = "Physis",
        ["goalkeeping"] = "Torwart",
        ["hidden"] = "Versteckt",
        ["personality"] = "Persönlichkeit",
    };

    private readonly string _baseDirectory;
    private IMemoryProvider? _memory;
    private List<PlayerRow> _allPlayers = [];

    public MainWindowViewModel(string baseDirectory) => _baseDirectory = baseDirectory;

    public ObservableCollection<PlayerRow> Players { get; } = [];

    public ObservableCollection<AttributeGroup> SelectedAttributes { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial PlayerRow? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial string SourceName { get; set; } = "Keine Quelle";

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Bereit.";

    [ObservableProperty]
    public partial string OffsetInfo { get; set; } = "";

    public bool IsReadOnly => true;

    public static bool CanAttachLive => OperatingSystem.IsWindows();

    public string OffsetsPath => Path.Combine(_baseDirectory, "offsets", "offsets_fm27.json");

    public string MockWorldPath => Path.Combine(_baseDirectory, "testdata", "mock_world.json");

    [RelayCommand]
    private void LoadMock()
    {
        Load(config => MockWorldBuilder.FromFile(MockWorldPath, config));
    }

    [RelayCommand(CanExecute = nameof(CanAttachLive))]
    private void AttachLive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Load(OpenLiveProcess);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static LiveWindowsMemoryProvider OpenLiveProcess(OffsetConfig config)
    {
        var processes = GameProcessLocator.FindRunning(config.Process.Names);
        if (processes.Count == 0)
        {
            throw new InvalidOperationException($"Kein FM-Prozess gefunden (gesucht: {string.Join(", ", config.Process.Names)}).");
        }

        // Phase 1: immer nur lesend verbinden.
        return LiveWindowsMemoryProvider.Attach(processes[0].ProcessId, allowWrites: false);
    }

    public void Dispose() => _memory?.Dispose();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedPlayerChanged(PlayerRow? value)
    {
        SelectedAttributes.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var group in value.Player.Attributes.GroupBy(a => a.Group))
        {
            SelectedAttributes.Add(new AttributeGroup(GroupTitles.GetValueOrDefault(group.Key, group.Key), group.ToList()));
        }
    }

    private void Load(Func<OffsetConfig, IMemoryProvider> open)
    {
        try
        {
            var config = OffsetLoader.Load(OffsetsPath);
            OffsetInfo = $"{config.Game} · Offsets {config.GameVersion}{(config.Verified ? "" : " (unverifiziert)")}";

            var memory = open(config);
            var game = new GameMemory(memory, config);
            var parser = new PlayerParser(config);
            var players = game.ReadCollection("players").Select(parser.Parse).ToList();

            _memory?.Dispose();
            _memory = memory;
            var today = DateOnly.FromDateTime(DateTime.Today);
            _allPlayers = players.Select(p => new PlayerRow(p, today)).OrderByDescending(r => r.CurrentAbility).ToList();
            SourceName = memory.DisplayName;
            ApplyFilter();
            StatusText = $"{players.Count} Spieler geladen.";
        }
        catch (Exception ex) when (ex is OffsetConfigException or GameMemoryException or MockWorldException
                                       or InvalidOperationException or IOException or System.ComponentModel.Win32Exception
                                       or NotSupportedException or UnauthorizedAccessException)
        {
            StatusText = "Fehler: " + ex.Message;
        }
    }

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        Players.Clear();
        foreach (var row in _allPlayers.Where(r => search.Length == 0 || r.Matches(search)))
        {
            Players.Add(row);
        }

        SelectedPlayer ??= Players.FirstOrDefault();
    }
}
