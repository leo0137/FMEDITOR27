using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Editing;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;
using FmEditor.Memory.Windows;

namespace FmEditor.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly string _baseDirectory;
    private IMemoryProvider? _memory;
    private GameMemory? _game;
    private PlayerParser? _parser;
    private MemoryEditSession? _session;
    private int? _liveProcessId;
    private List<PlayerRow> _allPlayers = [];
    private bool _suppressWriteToggle;

    public MainWindowViewModel(string baseDirectory) => _baseDirectory = baseDirectory;

    public ObservableCollection<PlayerRow> Players { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial PlayerRow? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial PlayerDetailViewModel? Detail { get; set; }

    [ObservableProperty]
    public partial string SourceName { get; set; } = "Keine Quelle";

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Bereit.";

    [ObservableProperty]
    public partial string OffsetInfo { get; set; } = "";

    /// <summary>Schreibmodus an/aus. Standard ist aus (Nur-Lesen).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText))]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(UndoAllCommand))]
    public partial bool IsWriteMode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(UndoAllCommand))]
    public partial int ChangeCount { get; set; }

    public string ModeText => IsWriteMode ? "SCHREIBMODUS" : "NUR LESEN";

    public static bool CanAttachLive => OperatingSystem.IsWindows();

    public string OffsetsPath => Path.Combine(_baseDirectory, "offsets", "offsets_fm27.json");

    public string MockWorldPath => Path.Combine(_baseDirectory, "testdata", "mock_world.json");

    [RelayCommand]
    private void LoadMock()
    {
        _liveProcessId = null;
        Load(config => MockWorldBuilder.FromFile(MockWorldPath, config));
    }

    [RelayCommand(CanExecute = nameof(CanAttachLive))]
    private void AttachLive()
    {
        if (OperatingSystem.IsWindows())
        {
            Load(LiveOpener(processId: null, allowWrites: false));
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        if (_game is null || _parser is null)
        {
            return;
        }

        foreach (var row in _allPlayers)
        {
            row.Update(_parser.Parse(_game.View(PlayerParser.StructName, row.Player.Address)));
        }

        Detail?.Reload();
        StatusText = $"{_allPlayers.Count} Spieler neu gelesen.";
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        RunUndo(() => _session!.Undo() is { } result ? [result] : []);
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void UndoAll()
    {
        RunUndo(() => _session!.UndoAll());
    }

    public void Dispose() => _memory?.Dispose();

    private bool CanUndo() => IsWriteMode && ChangeCount > 0;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedPlayerChanged(PlayerRow? value) =>
        Detail = value is null || _game is null || _parser is null || _session is null
            ? null
            : new PlayerDetailViewModel(value, _game, _parser, _session, message => StatusText = message);

    partial void OnIsWriteModeChanged(bool value)
    {
        if (_suppressWriteToggle || _session is null)
        {
            return;
        }

        try
        {
            if (!value)
            {
                _session.DisableWrites();
                StatusText = "Nur-Lesen-Modus aktiv.";
                return;
            }

            if (!_session.Game.Memory.CanWrite && _liveProcessId is { } pid && OperatingSystem.IsWindows())
            {
                // Live-Prozess wurde nur lesend geöffnet: mit Schreibrechten neu verbinden.
                Load(LiveOpener(pid, allowWrites: true));
                SetWriteModeSilently(true); // Load() setzt den Schalter zurück
            }

            _session!.EnableWrites();
            StatusText = "Achtung: Änderungen werden sofort in den Speicher geschrieben. Spielstand vorher sichern!";
        }
        catch (Exception ex) when (ex is WriteProtectedException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            StatusText = "Schreibmodus nicht möglich: " + ex.Message;
            SetWriteModeSilently(false);
        }
    }

    [SupportedOSPlatform("windows")]
    private Func<OffsetConfig, IMemoryProvider> LiveOpener(int? processId, bool allowWrites) =>
        config => OpenLiveProcess(config, processId, allowWrites);

    [SupportedOSPlatform("windows")]
    private LiveWindowsMemoryProvider OpenLiveProcess(OffsetConfig config, int? processId, bool allowWrites)
    {
        if (processId is null)
        {
            var processes = GameProcessLocator.FindRunning(config.Process.Names);
            if (processes.Count == 0)
            {
                throw new InvalidOperationException($"Kein FM-Prozess gefunden (gesucht: {string.Join(", ", config.Process.Names)}).");
            }

            processId = processes[0].ProcessId;
        }

        var provider = LiveWindowsMemoryProvider.Attach(processId.Value, allowWrites);
        _liveProcessId = processId;
        return provider;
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
            _game = game;
            _parser = parser;
            _session = new MemoryEditSession(game);
            _session.Changed += (_, _) => ChangeCount = _session.History.Count;
            ChangeCount = 0;
            SetWriteModeSilently(false);

            var today = DateOnly.FromDateTime(DateTime.Today);
            _allPlayers = players.Select(p => new PlayerRow(p, today)).OrderByDescending(r => r.CurrentAbility).ToList();
            SourceName = memory.DisplayName;
            SelectedPlayer = null;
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

    private void RunUndo(Func<IReadOnlyList<UndoResult>> undo)
    {
        try
        {
            var results = undo();
            Refresh();
            var conflicts = results.Count(r => r.GameChangedValue);
            StatusText = $"{results.Count} Änderung(en) zurückgenommen."
                + (conflicts > 0 ? $" Hinweis: {conflicts} Wert(e) hatte das Spiel inzwischen selbst verändert." : "");
        }
        catch (Exception ex) when (ex is WriteProtectedException or MemoryAccessException)
        {
            StatusText = "Rückgängig nicht möglich: " + ex.Message;
        }
    }

    private void SetWriteModeSilently(bool value)
    {
        _suppressWriteToggle = true;
        IsWriteMode = value;
        _suppressWriteToggle = false;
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
