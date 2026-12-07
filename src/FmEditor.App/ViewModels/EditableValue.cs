using CommunityToolkit.Mvvm.ComponentModel;

namespace FmEditor.App.ViewModels;

/// <summary>
/// Ein editierbarer Zahlenwert. Änderungen gehen sofort an <c>commit</c>; lehnt dieser ab (false),
/// springt der Wert auf den alten Stand zurück.
/// </summary>
public sealed partial class EditableValue : ObservableObject
{
    private readonly Func<EditableValue, int, bool> _commit;
    private bool _suppressCommit;

    public EditableValue(string field, string label, int value, int min, int max, Func<EditableValue, int, bool> commit, string? hint = null)
    {
        Field = field;
        Label = label;
        Minimum = min;
        Maximum = max;
        _commit = commit;
        _suppressCommit = true;
        Value = value;
        Hint = hint;
        _suppressCommit = false;
    }

    public string Field { get; }
    public string Label { get; }
    public decimal Minimum { get; }
    public decimal Maximum { get; }

    [ObservableProperty]
    public partial decimal? Value { get; set; }

    /// <summary>Zusatzinfo, z. B. der Rohwert "(75)".</summary>
    [ObservableProperty]
    public partial string? Hint { get; set; }

    /// <summary>Setzt den Wert ohne zu schreiben (z. B. nach Undo oder Neu-Lesen).</summary>
    public void Reset(int value, string? hint = null)
    {
        _suppressCommit = true;
        Value = value;
        Hint = hint;
        _suppressCommit = false;
    }

    partial void OnValueChanged(decimal? oldValue, decimal? newValue)
    {
        if (_suppressCommit || newValue is null || oldValue is null || newValue == oldValue)
        {
            return;
        }

        if (!_commit(this, (int)newValue.Value))
        {
            Reset((int)oldValue.Value, Hint);
        }
    }
}

/// <summary>Eine Attributgruppe (Technik, Mental, …) im Editor.</summary>
public sealed record EditableGroup(string Title, IReadOnlyList<EditableValue> Values);
