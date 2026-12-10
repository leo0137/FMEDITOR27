using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FmEditor.App.ViewModels;

/// <summary>
/// Entwicklermodus: blendet Werkzeuge für Entwicklung und Tests ein (z. B. „Mock-Daten laden“).
/// Im Alltag aus. Einschalten mit Strg+Umschalt+D oder dem Startparameter <c>--dev</c>.
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>Startparameter, der den Entwicklermodus gleich beim Start einschaltet.</summary>
    public const string DeveloperModeArgument = "--dev";

    [ObservableProperty]
    public partial bool IsDeveloperMode { get; set; }

    /// <summary>True, wenn die Startparameter den Entwicklermodus verlangen.</summary>
    public static bool WantsDeveloperMode(IEnumerable<string>? args) =>
        args?.Any(a => string.Equals(a, DeveloperModeArgument, StringComparison.OrdinalIgnoreCase)) == true;

    [RelayCommand]
    private void ToggleDeveloperMode()
    {
        IsDeveloperMode = !IsDeveloperMode;
        StatusText = IsDeveloperMode
            ? "Entwicklermodus an: „Mock-Daten laden“ ist eingeblendet (Strg+Umschalt+D schaltet ihn wieder aus)."
            : "Entwicklermodus aus.";
    }
}
