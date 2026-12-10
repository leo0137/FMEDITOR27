using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FmEditor.App.ViewModels;
using FmEditor.Core.Clubs;

namespace FmEditor.App.Views;

public partial class MainWindow : Window
{
    private readonly Dictionary<PlayerDetailViewModel, PlayerWindow> _playerWindows = [];
    private readonly Dictionary<SquadViewModel, SquadWindow> _squadWindows = [];
    private HistoryWindow? _historyWindow;
    private MainWindowViewModel? _subscribed;

    public MainWindow() => InitializeComponent();

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null)
        {
            _subscribed.DetailReplaced -= OnDetailReplaced;
            _subscribed.SquadReplaced -= OnSquadReplaced;
        }

        _subscribed = ViewModel;
        if (_subscribed is not null)
        {
            _subscribed.DetailReplaced += OnDetailReplaced;
            _subscribed.SquadReplaced += OnSquadReplaced;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var window in _playerWindows.Values.ToList())
        {
            window.Close();
        }

        foreach (var window in _squadWindows.Values.ToList())
        {
            window.Close();
        }

        _historyWindow?.Close();

        base.OnClosed(e);
    }

    private void OnPlayerDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Nur Doppelklicks auf Zeilen, nicht auf Spaltenköpfe (dort wird sortiert).
        if (e.Source is Control { DataContext: PlayerRow row })
        {
            OpenPlayerWindow(row);
        }
    }

    private void OnPlayerGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel?.SelectedPlayer is { } row)
        {
            OpenPlayerWindow(row);
            e.Handled = true;
        }
    }

    private void OnOpenPlayerWindow(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedPlayer is { } row)
        {
            OpenPlayerWindow(row);
        }
    }

    private void OpenPlayerWindow(PlayerRow row)
    {
        // Ist der Spieler schon offen, das Fenster nach vorn holen statt ein zweites zu öffnen.
        var existing = _playerWindows.FirstOrDefault(p => p.Key.Row == row).Value;
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        if (ViewModel?.OpenDetail(row) is not { } detail)
        {
            return;
        }

        var window = new PlayerWindow { DataContext = detail };
        _playerWindows[detail] = window;
        window.Closed += (_, _) =>
        {
            if (window.DataContext is PlayerDetailViewModel current)
            {
                _playerWindows.Remove(current);
                ViewModel?.CloseDetail(current);
            }
        };
        window.Show(this);
    }

    private void OnOpenSquadWindow(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedPlayer is { } row)
        {
            ShowSquadWindow(row.Player.ClubId, () => ViewModel?.OpenSquad(row));
        }
    }

    private void OnOpenHistory(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        if (_historyWindow is not null)
        {
            _historyWindow.Activate();
            return;
        }

        _historyWindow = new HistoryWindow { DataContext = ViewModel.History };
        _historyWindow.Closed += (_, _) => _historyWindow = null;
        _historyWindow.Show(this);
    }

    private void OnScoutGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel?.Scout.SelectedResult is { } row)
        {
            OpenPlayerWindow(row);
            e.Handled = true;
        }
    }

    private void OnClubDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: ClubSummary club })
        {
            OpenClubWindow(club);
        }
    }

    private void OnClubGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel?.SelectedClub is { } club)
        {
            OpenClubWindow(club);
            e.Handled = true;
        }
    }

    private void OpenClubWindow(ClubSummary club) =>
        ShowSquadWindow(club.Id, () => ViewModel?.OpenSquad(club.Id, club.Name));

    /// <summary>Vereinsfenster öffnen oder, wenn schon offen, nach vorn holen.</summary>
    private void ShowSquadWindow(int? clubId, Func<SquadViewModel?> open)
    {
        var existing = _squadWindows.FirstOrDefault(p => p.Key.ClubId == clubId).Value;
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        if (open() is not { } squad)
        {
            return;
        }

        var window = new SquadWindow { DataContext = squad };
        _squadWindows[squad] = window;
        window.Closed += (_, _) =>
        {
            if (window.DataContext is SquadViewModel current)
            {
                _squadWindows.Remove(current);
                ViewModel?.CloseSquad(current);
            }
        };
        window.Show(this);
    }

    private void OnSquadReplaced(SquadViewModel old, SquadViewModel? fresh)
    {
        if (!_squadWindows.Remove(old, out var window))
        {
            return;
        }

        if (fresh is null)
        {
            window.DataContext = null;
            window.Close();
            return;
        }

        _squadWindows[fresh] = window;
        window.DataContext = fresh;
    }

    private void OnDetailReplaced(PlayerDetailViewModel old, PlayerDetailViewModel? fresh)
    {
        if (!_playerWindows.Remove(old, out var window))
        {
            return;
        }

        if (fresh is null)
        {
            window.DataContext = null;
            window.Close();
            return;
        }

        _playerWindows[fresh] = window;
        window.DataContext = fresh;
    }
}
