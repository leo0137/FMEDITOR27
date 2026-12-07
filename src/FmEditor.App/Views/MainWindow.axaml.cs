using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FmEditor.App.ViewModels;

namespace FmEditor.App.Views;

public partial class MainWindow : Window
{
    private readonly Dictionary<PlayerDetailViewModel, PlayerWindow> _playerWindows = [];
    private MainWindowViewModel? _subscribed;

    public MainWindow() => InitializeComponent();

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null)
        {
            _subscribed.DetailReplaced -= OnDetailReplaced;
        }

        _subscribed = ViewModel;
        if (_subscribed is not null)
        {
            _subscribed.DetailReplaced += OnDetailReplaced;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var window in _playerWindows.Values.ToList())
        {
            window.Close();
        }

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
