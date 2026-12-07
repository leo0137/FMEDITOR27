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
            viewModel.LoadMockCommand.Execute(null);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
