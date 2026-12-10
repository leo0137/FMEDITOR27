using System.Runtime.Versioning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Clubs;
using FmEditor.Core.Editing;
using FmEditor.Core.Graphics;
using FmEditor.Core.Loading;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;
using FmEditor.Memory.Windows;

namespace FmEditor.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    /// <summary>Wartezeit nach dem letzten Tastendruck, bevor die Suche filtert.</summary>
    public static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(200);

    private readonly string _baseDirectory;
    private IMemoryProvider? _memory;
    private GameMemory? _game;
    private PlayerParser? _parser;
    private MemoryEditSession? _session;
    private StagedMemoryProvider? _staged;
    private int? _liveProcessId;
    private List<PlayerRow> _allPlayers = [];
    private IReadOnlyList<ClubSummary> _allClubs = [];
    private bool _suppressWriteToggle;
    private CancellationTokenSource? _searchDelay;
    private DataQualityVerdict _quality = DataQualityVerdict.Empty;
    private readonly List<PlayerDetailViewModel> _openDetails = [];
    private readonly List<SquadViewModel> _openSquads = [];
    private GraphicsIndex? _graphics;

    /// <summary>
    /// Ein offenes Spielerfenster bekommt ein neues ViewModel (z. B. nach Wechsel auf Schreibrechte)
    /// oder muss schließen (neue Quelle geladen: neu ist dann null).
    /// </summary>
    public event Action<PlayerDetailViewModel, PlayerDetailViewModel?>? DetailReplaced;

    /// <summary>Wie <see cref="DetailReplaced"/>, für Kaderfenster.</summary>
    public event Action<SquadViewModel, SquadViewModel?>? SquadReplaced;

    public MainWindowViewModel(string baseDirectory)
    {
        _baseDirectory = baseDirectory;
        History = new HistoryViewModel(results =>
        {
            ReloadRowsTouchedBy(results);
            ReloadDetails();
        });
        _ = LoadGraphicsAsync();
    }

    /// <summary>Grafik-Index (Spielerbilder, Vereinslogos) im Hintergrund bauen und offenen Fenstern nachreichen.</summary>
    private async Task LoadGraphicsAsync()
    {
        try
        {
            _graphics = await Task.Run(() =>
            {
                var root = GraphicsIndex.FindGraphicsFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                return root is null ? null : GraphicsIndex.Build(root);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _graphics = null; // ohne Grafikpaket gibt es Platzhalter
        }

        foreach (var detail in AllDetails())
        {
            detail.SetGraphics(_graphics);
        }
    }

    /// <summary>Gefilterte Spieler. Wird bei jeder Suche als Ganzes ersetzt (eine Änderung statt tausender).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PlayerRow> Players { get; set; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>Änderungsverlauf (eigenes Fenster).</summary>
    public HistoryViewModel History { get; }

    /// <summary>Scout-Suche (Reiter "Scout").</summary>
    public ScoutViewModel Scout { get; } = new();

    /// <summary>Gefilterte Vereine (Reiter "Vereine").</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ClubSummary> Clubs { get; set; } = [];

    [ObservableProperty]
    public partial string ClubSearchText { get; set; } = "";

    [ObservableProperty]
    public partial ClubSummary? SelectedClub { get; set; }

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

    /// <summary>Warnung zur Datenqualität (leer = Daten plausibel).</summary>
    [ObservableProperty]
    public partial string QualityWarning { get; set; } = "";

    /// <summary>Ein Lade- oder Lesevorgang läuft im Hintergrund; Bedienung ist so lange gesperrt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(LoadMockCommand), nameof(AttachLiveCommand), nameof(RefreshCommand))]
    public partial bool IsBusy { get; set; }

    /// <summary>Fortschritt 0–100 des laufenden Vorgangs.</summary>
    [ObservableProperty]
    public partial double Progress { get; set; }

    public bool IsIdle => !IsBusy;

    /// <summary>Schreibmodus an/aus. Standard ist aus (Nur-Lesen).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText))]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(UndoAllCommand), nameof(SaveChangesCommand))]
    public partial bool IsWriteMode { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand), nameof(UndoAllCommand))]
    public partial int ChangeCount { get; set; }

    /// <summary>Gesammelte, noch nicht ins Spiel geschriebene Änderungen.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveChangesCommand), nameof(DiscardChangesCommand))]
    [NotifyPropertyChangedFor(nameof(PendingText), nameof(HasPending))]
    public partial int PendingCount { get; set; }

    public bool HasPending => PendingCount > 0;

    public string PendingText => PendingCount == 0
        ? "Keine ungespeicherten Änderungen"
        : $"{PendingCount} ungespeicherte Änderung(en) – erst „Speichern“ schreibt sie ins Spiel";

    public string ModeText => IsWriteMode ? "SCHREIBMODUS" : "NUR LESEN";

    public static bool CanAttachLive => OperatingSystem.IsWindows();

    /// <summary>Gemessenes Layout des echten FM27 (Live-Verbindung).</summary>
    public string OffsetsPath => Path.Combine(_baseDirectory, "offsets", "offsets_fm27.json");

    /// <summary>Layout der simulierten Mock-Welt.</summary>
    public string MockOffsetsPath => Path.Combine(_baseDirectory, "offsets", "offsets_mock.json");

    public string MockWorldPath => Path.Combine(_baseDirectory, "testdata", "mock_world.json");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task LoadMock()
    {
        _liveProcessId = null;
        return LoadAsync(MockOffsetsPath, config => MockWorldBuilder.FromFile(MockWorldPath, config));
    }

    [RelayCommand(CanExecute = nameof(CanAttachLiveNow))]
    private Task AttachLive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.CompletedTask;
        }

        return LoadAsync(OffsetsPath, LiveOpener());
    }

    [SupportedOSPlatform("windows")]
    private Func<OffsetConfig, IMemoryProvider> LiveOpener() =>
        config => OpenLiveProcess(config, processId: null, allowWrites: false);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task Refresh()
    {
        if (_game is null || _parser is null)
        {
            return;
        }

        var game = _game;
        var parser = _parser;
        var rows = _allPlayers;
        IsBusy = true;
        Progress = 0;
        StatusText = "Lese Spieler neu …";
        var progress = new Progress<LoadProgress>(p => Progress = p.Total == 0 ? 100 : 100.0 * p.Done / p.Total);
        try
        {
            // Die ganze Spielerliste neu einlesen: Das Spiel legt laufend Spieler an (Regens) und entfernt andere.
            var today = DateOnly.FromDateTime(DateTime.Today);
            var (result, merge) = await Task.Run(() =>
            {
                var loaded = PlayerLoader.LoadAll(game, parser, today, progress);
                return (loaded, PlayerListMerge.Merge(rows, r => r.Player, loaded.Players));
            });

            foreach (var (row, player) in merge.Kept)
            {
                row.Update(player);
            }

            CloseDetailsOf(merge.Removed);
            _allPlayers = merge.Kept.Select(k => k.Row)
                .Concat(merge.Added.Select(p => new PlayerRow(p, today)))
                .OrderByDescending(r => r.CurrentAbility)
                .ToList();
            if (SelectedPlayer is { } selected && merge.Removed.Contains(selected))
            {
                SelectedPlayer = null;
            }

            ApplyFilter();
            RebuildClubs();
            ReloadDetails();
            SetQuality(result.Quality);
            StatusText = $"{_allPlayers.Count} Spieler neu gelesen: {merge.Added.Count} neu, {merge.Removed.Count} entfernt."
                + (result.Skipped > 0 ? $" {result.Skipped} Einträge übersprungen (nicht lesbar)." : "");
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            StatusText = "Neu lesen fehlgeschlagen: " + ex.Message + " (Spiel beendet oder Spielstand gewechselt? Dann neu verbinden.)";
        }
        finally
        {
            Progress = 100;
            IsBusy = false;
        }
    }

    /// <summary>Schließt die Spielerfenster von Spielern, die es im Spiel nicht mehr gibt.</summary>
    private void CloseDetailsOf(IReadOnlyList<PlayerRow> removed)
    {
        if (removed.Count == 0)
        {
            return;
        }

        var gone = removed.ToHashSet();
        foreach (var detail in _openDetails.Where(d => gone.Contains(d.Row)).ToList())
        {
            _openDetails.Remove(detail);
            DetailReplaced?.Invoke(detail, null);
        }
    }

    private void SetQuality(DataQualityReport quality)
    {
        _quality = quality.Verdict;
        QualityWarning = quality.Verdict is DataQualityVerdict.Good or DataQualityVerdict.Empty
            ? ""
            : quality.Summary + (quality.Issues.Count > 0 ? $" Häufigster Befund: {quality.Issues[0].Check}." : "");
    }

    /// <summary>Alle gesammelten Änderungen auf einmal ins Spiel schreiben.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void SaveChanges()
    {
        if (_staged is null || _session is null)
        {
            return;
        }

        var result = _staged.Save();
        if (result.Failed == 0)
        {
            _session.MarkSaved();
        }

        ReloadDetails();
        StatusText = result.Failed == 0
            ? $"Gespeichert: {result.Written} Änderung(en) ins Spiel geschrieben."
            : $"{result.Written} gespeichert, {result.Failed} konnten nicht geschrieben werden (bleiben vorgemerkt).";
    }

    /// <summary>Alle gesammelten Änderungen verwerfen; im Spiel ändert sich nichts.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveOrDiscard))]
    private void DiscardChanges()
    {
        if (_staged is null || _session is null)
        {
            return;
        }

        var touched = _staged.PendingAddresses;
        var count = _staged.PendingCount;
        _staged.Discard();
        _session.DiscardPending();
        ReloadRowsAt(touched);
        ReloadDetails();
        StatusText = $"{count} ungespeicherte Änderung(en) verworfen.";
    }

    private bool CanSaveOrDiscard() => PendingCount > 0;

    private bool CanSave() => IsWriteMode && PendingCount > 0;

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

    /// <summary>Erzeugt das ViewModel für ein eigenes Spielerfenster (Doppelklick). null, wenn nicht lesbar.</summary>
    public PlayerDetailViewModel? OpenDetail(PlayerRow row)
    {
        var detail = CreateDetail(row);
        if (detail is not null)
        {
            _openDetails.Add(detail);
        }

        return detail;
    }

    /// <summary>Das Fenster wurde geschlossen.</summary>
    public void CloseDetail(PlayerDetailViewModel detail) => _openDetails.Remove(detail);

    /// <summary>Kaderfenster für den Verein des Spielers. null, wenn der Spieler vereinslos ist.</summary>
    public SquadViewModel? OpenSquad(PlayerRow row)
    {
        if (row.Player.ClubId is null)
        {
            StatusText = $"{row.Name} ist vereinslos – kein Kader.";
            return null;
        }

        return OpenSquad(row.Player.ClubId.Value, row.Player.ClubName);
    }

    /// <summary>Vereinsfenster (Kader mit Massenaktionen) für einen Verein aus dem Reiter "Vereine".</summary>
    public SquadViewModel? OpenSquad(int clubId, string? clubName)
    {
        var squad = CreateSquad(clubId, clubName);
        if (squad is not null)
        {
            _openSquads.Add(squad);
        }

        return squad;
    }

    public void CloseSquad(SquadViewModel squad) => _openSquads.Remove(squad);

    private SquadViewModel? CreateSquad(int? clubId, string? clubName)
    {
        if (clubId is not { } id || _game is null || _parser is null || _session is null)
        {
            return null;
        }

        var players = _allPlayers.Where(r => r.Player.ClubId == id).OrderByDescending(r => r.CurrentAbility).ToList();
        return new SquadViewModel(clubName ?? $"Verein {id}", id, players, _game, _parser, _session, message =>
        {
            StatusText = message;
            ReloadDetails();
        }) { CanEdit = IsWriteMode };
    }

    public void Dispose()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        _memory?.Dispose();
    }

    private bool CanAttachLiveNow() => CanAttachLive && IsIdle;

    private bool CanUndo() => IsWriteMode && ChangeCount > 0;

    partial void OnSearchTextChanged(string value) => _ = ApplyFilterDelayedAsync();

    partial void OnClubSearchTextChanged(string value) => ApplyClubFilter();

    /// <summary>Vereinsliste aus den aktuell geladenen Spielern neu aufbauen.</summary>
    private void RebuildClubs()
    {
        _allClubs = ClubSummary.FromPlayers(_allPlayers.Select(r => r.Player));
        ApplyClubFilter();
        Scout.SetPlayers(_allPlayers, DateOnly.FromDateTime(DateTime.Today));
    }

    private void ApplyClubFilter()
    {
        var search = ClubSearchText.Trim();
        Clubs = search.Length == 0 ? _allClubs : [.. _allClubs.Where(c => c.Matches(search))];
        if (SelectedClub is { } selected && !Clubs.Contains(selected))
        {
            SelectedClub = null;
        }
    }

    partial void OnSelectedPlayerChanged(PlayerRow? value)
    {
        if (value is null || _game is null || _parser is null || _session is null)
        {
            Detail = null;
            return;
        }

        Detail = CreateDetail(value);
    }

    private PlayerDetailViewModel? CreateDetail(PlayerRow row)
    {
        if (_game is null || _parser is null || _session is null)
        {
            return null;
        }

        try
        {
            PlayerDetailViewModel? created = null;
            created = new PlayerDetailViewModel(row, _game, _parser, _session, message =>
            {
                StatusText = message;
                SyncOtherViewsOf(row, created);
            }, _graphics) { CanEdit = IsWriteMode };
            return created;
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            StatusText = $"{row.Name} konnte nicht gelesen werden: {ex.Message}";
            return null;
        }
    }

    private IEnumerable<PlayerDetailViewModel> AllDetails() =>
        Detail is null ? _openDetails : _openDetails.Prepend(Detail);

    /// <summary>Nach einer Änderung in einem Fenster die anderen Ansichten desselben Spielers nachziehen.</summary>
    private void SyncOtherViewsOf(PlayerRow row, PlayerDetailViewModel? source)
    {
        foreach (var detail in AllDetails().Where(d => d.Row == row && d != source).ToList())
        {
            detail.Reload();
        }
    }

    private void ReloadDetails()
    {
        foreach (var detail in AllDetails())
        {
            detail.Reload();
        }

        foreach (var squad in _openSquads)
        {
            squad.Reload();
        }
    }

    partial void OnIsWriteModeChanged(bool value)
    {
        foreach (var detail in AllDetails())
        {
            detail.CanEdit = value;
        }

        foreach (var squad in _openSquads)
        {
            squad.CanEdit = value;
        }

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

            if (_quality == DataQualityVerdict.OffsetsLikelyWrong)
            {
                // Mit falschen Offsets würde in fremde Daten geschrieben – das kann den Spielstand beschädigen.
                StatusText = "Schreiben gesperrt: Die gelesenen Daten sind unplausibel, die Offsets passen vermutlich nicht zur Spielversion.";
                SetWriteModeSilently(false);
                return;
            }

            if (!_session.Game.Memory.CanWrite && _liveProcessId is { } pid && OperatingSystem.IsWindows())
            {
                // Live-Prozess wurde nur lesend geöffnet: mit Schreibrechten neu öffnen. Die Spielerliste bleibt gültig,
                // weil sich nur das Prozess-Handle ändert, nicht der Speicher des Spiels.
                ReopenLive(pid);
                SetWriteModeSilently(true); // UseSource() setzt den Schalter zurück
            }

            _session!.EnableWrites();
            StatusText = "Bearbeiten aktiv: Änderungen werden gesammelt und erst mit „Speichern“ ins Spiel geschrieben. Spielstand vorher sichern!";
        }
        catch (Exception ex) when (ex is WriteProtectedException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            StatusText = "Schreibmodus nicht möglich: " + ex.Message;
            SetWriteModeSilently(false);
        }
    }

    [SupportedOSPlatform("windows")]
    private void ReopenLive(int processId)
    {
        var config = _game!.Config;
        var provider = OpenLiveProcess(config, processId, allowWrites: true);
        _memory?.Dispose();
        UseSource(provider, config);
        OnSelectedPlayerChanged(SelectedPlayer);
        foreach (var old in _openDetails.ToList())
        {
            var fresh = CreateDetail(old.Row);
            _openDetails.Remove(old);
            if (fresh is not null)
            {
                _openDetails.Add(fresh);
            }

            DetailReplaced?.Invoke(old, fresh);
        }

        foreach (var old in _openSquads.ToList())
        {
            var fresh = CreateSquad(old.ClubId, old.ClubName);
            _openSquads.Remove(old);
            if (fresh is not null)
            {
                _openSquads.Add(fresh);
            }

            SquadReplaced?.Invoke(old, fresh);
        }
    }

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

    private async Task LoadAsync(string offsetsPath, Func<OffsetConfig, IMemoryProvider> open)
    {
        IsBusy = true;
        Progress = 0;
        StatusText = "Lade Spieler …";
        var progress = new Progress<LoadProgress>(p => Progress = p.Total == 0 ? 100 : 100.0 * p.Done / p.Total);
        IMemoryProvider? memory = null;
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var (config, opened, result) = await Task.Run(() =>
            {
                var config = OffsetLoader.Load(offsetsPath);
                memory = open(config);
                var game = new GameMemory(memory, config);
                return (config, memory, PlayerLoader.LoadAll(game, new PlayerParser(config), today, progress));
            });

            _memory?.Dispose();
            foreach (var old in _openDetails.ToList())
            {
                DetailReplaced?.Invoke(old, null);
            }

            _openDetails.Clear();
            foreach (var old in _openSquads.ToList())
            {
                SquadReplaced?.Invoke(old, null);
            }

            _openSquads.Clear();
            UseSource(opened, config);
            OffsetInfo = $"{config.Game} · Offsets {config.GameVersion}{(config.Verified ? "" : " (unverifiziert)")}";
            SourceName = opened.DisplayName;

            _allPlayers = result.Players.Select(p => new PlayerRow(p, today)).OrderByDescending(r => r.CurrentAbility).ToList();
            SelectedPlayer = null;
            ApplyFilter();
            RebuildClubs();

            SetQuality(result.Quality);
            StatusText = $"{result.Players.Count} Spieler in {result.Duration.TotalSeconds:0.0} s geladen."
                + (result.Skipped > 0 ? $" {result.Skipped} Einträge übersprungen (nicht lesbar)." : "");
        }
        catch (Exception ex) when (IsReadFailure(ex) || ex is OffsetConfigException or MockWorldException or IOException
                                       or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException)
        {
            if (!ReferenceEquals(memory, _memory))
            {
                memory?.Dispose();
            }

            StatusText = "Fehler: " + ex.Message;
        }
        finally
        {
            Progress = 100;
            IsBusy = false;
        }
    }

    private void UseSource(IMemoryProvider memory, OffsetConfig config)
    {
        _memory = memory;
        _staged = new StagedMemoryProvider(memory);
        _staged.PendingChanged += (_, _) => PendingCount = _staged.PendingCount;
        PendingCount = 0;
        _game = new GameMemory(_staged, config);
        _parser = new PlayerParser(config);
        _session = new MemoryEditSession(_game);
        _session.Changed += (_, _) => ChangeCount = _session.History.Count;
        History.SetSession(_session);
        ChangeCount = 0;
        SetWriteModeSilently(false);
    }

    private static bool IsReadFailure(Exception ex) =>
        ex is MemoryAccessException or GameMemoryException or InvalidOperationException or KeyNotFoundException;

    private void RunUndo(Func<IReadOnlyList<UndoResult>> undo)
    {
        try
        {
            var results = undo();
            ReloadRowsTouchedBy(results);
            ReloadDetails();
            var conflicts = results.Count(r => r.GameChangedValue);
            StatusText = $"{results.Count} Änderung(en) zurückgenommen."
                + (conflicts > 0 ? $" Hinweis: {conflicts} Wert(e) hatte das Spiel inzwischen selbst verändert." : "");
        }
        catch (Exception ex) when (ex is WriteProtectedException or MemoryAccessException)
        {
            StatusText = "Rückgängig nicht möglich: " + ex.Message;
        }
    }

    /// <summary>Liest nur die Zeilen neu, deren Speicher ein Undo verändert hat.</summary>
    private void ReloadRowsTouchedBy(IReadOnlyList<UndoResult> results) => ReloadRowsAt([.. results.Select(r => r.Edit.Address)]);

    /// <summary>Liest nur die Zeilen neu, in deren Speicher eine der Adressen liegt.</summary>
    private void ReloadRowsAt(IReadOnlyList<ulong> addresses)
    {
        if (_game is null || _parser is null || addresses.Count == 0)
        {
            return;
        }

        var size = (ulong)_game.Config.Structs[PlayerParser.StructName].Size;
        foreach (var row in _allPlayers)
        {
            // Spielerdaten liegen vor dem Personen-Objekt (bis zu 0x238 Bytes), daher großzügig nach unten.
            var start = row.Player.Address > 0x400 ? row.Player.Address - 0x400 : 0;
            var end = row.Player.Address + size;
            if (addresses.Any(a => a >= start && a < end)
                && _game.TryView(PlayerParser.StructName, row.Player.Address) is { } view
                && PlayerLoader.TryParse(_parser, view, out var player, out _))
            {
                row.Update(player);
            }
        }
    }

    private void SetWriteModeSilently(bool value)
    {
        _suppressWriteToggle = true;
        IsWriteMode = value;
        _suppressWriteToggle = false;
    }

    private async Task ApplyFilterDelayedAsync()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        var cts = _searchDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(SearchDelay, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        Players = search.Length == 0 ? _allPlayers : _allPlayers.Where(r => r.Matches(search)).ToList();
        SelectedPlayer ??= Players.Count > 0 ? Players[0] : null;
    }
}
