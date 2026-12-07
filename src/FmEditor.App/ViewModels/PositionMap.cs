using System.ComponentModel;
using Avalonia.Media;

namespace FmEditor.App.ViewModels;

/// <summary>
/// Die 15 Positionswerte, per Kurzname abrufbar (z. B. <c>Positions[ST]</c> im XAML),
/// damit das Spielfeld jede Position an ihren festen Platz setzen kann.
/// </summary>
public sealed class PositionMap
{
    private static readonly Dictionary<string, string> ShortNames = new()
    {
        ["posGK"] = "TW", ["posSW"] = "LIB", ["posDL"] = "VL", ["posDC"] = "IV", ["posDR"] = "VR",
        ["posDM"] = "DM", ["posML"] = "ML", ["posMC"] = "ZM", ["posMR"] = "MR", ["posAML"] = "OML",
        ["posAMC"] = "OMZ", ["posAMR"] = "OMR", ["posST"] = "ST", ["posWBL"] = "AVL", ["posWBR"] = "AVR",
    };

    private readonly Dictionary<string, PositionCell> _cells;

    public PositionMap(IEnumerable<EditableValue> values) =>
        _cells = values.ToDictionary(v => v.Field.StartsWith("pos", StringComparison.Ordinal) ? v.Field[3..] : v.Field,
            v => new PositionCell(ShortNames.GetValueOrDefault(v.Field, v.Label), v));

    public int Count => _cells.Count;

    /// <summary>Kurzname wie im Layout ohne "pos": GK, SW, DL, DC, DR, DM, ML, MC, MR, AML, AMC, AMR, ST, WBL, WBR.</summary>
    public PositionCell? this[string key] => _cells.GetValueOrDefault(key);
}

/// <summary>Ein Feld auf dem Positions-Spielfeld; die Farbe folgt dem Wert wie im Spiel.</summary>
public sealed class PositionCell : INotifyPropertyChanged
{
    private static readonly IBrush Natural = new SolidColorBrush(Color.Parse("#2E7D32"));
    private static readonly IBrush Accomplished = new SolidColorBrush(Color.Parse("#7CB342"));
    private static readonly IBrush Competent = new SolidColorBrush(Color.Parse("#C0A000"));
    private static readonly IBrush Weak = new SolidColorBrush(Color.Parse("#8D5A2B"));
    private static readonly IBrush None = new SolidColorBrush(Color.Parse("#2A2F37"));

    public PositionCell(string shortName, EditableValue value)
    {
        ShortName = shortName;
        Value = value;
        value.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditableValue.Value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Background)));
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ShortName { get; }
    public EditableValue Value { get; }

    public IBrush Background => (int)(Value.Value ?? 0) switch
    {
        >= 18 => Natural,
        >= 15 => Accomplished,
        >= 10 => Competent,
        >= 5 => Weak,
        _ => None,
    };
}
