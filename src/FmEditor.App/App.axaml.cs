using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FmEditor.App.ViewModels;
using FmEditor.App.Views;

namespace FmEditor.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var viewModel = new MainWindowViewModel(AppContext.BaseDirectory);
            desktop.MainWindow = new MainWindow { DataContext = viewModel };

            // Testspieler nur im Entwicklermodus laden; im Alltag startet der Editor leer
            // und wartet auf „Mit FM27 verbinden“.
            if (MainWindowViewModel.WantsDeveloperMode(desktop.Args))
            {
                viewModel.IsDeveloperMode = true;
                viewModel.LoadMockCommand.Execute(null);
            }
            else
            {
                viewModel.StatusText = "Bereit. Starte FM27, lade deinen Spielstand und klicke auf „Mit FM27 verbinden“.";
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
