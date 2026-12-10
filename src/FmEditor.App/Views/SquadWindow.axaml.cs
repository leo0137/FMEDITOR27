using Avalonia.Controls;
using FmEditor.App.ViewModels;

namespace FmEditor.App.Views;

/// <summary>Kader eines Vereins mit Massenaktionen.</summary>
public partial class SquadWindow : Window
{
    public SquadWindow() => InitializeComponent();

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is SquadViewModel squad && sender is DataGrid grid)
        {
            squad.SelectedPlayers = [.. grid.SelectedItems.OfType<PlayerRow>()];
            squad.SelectionChanged();
        }
    }
}
