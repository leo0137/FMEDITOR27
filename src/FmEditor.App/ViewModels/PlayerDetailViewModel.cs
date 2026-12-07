using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FmEditor.Core.Editing;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.App.ViewModels;

/// <summary>Editor für den ausgewählten Spieler. Jede Änderung läuft über die <see cref="MemoryEditSession"/>.</summary>
public sealed partial class PlayerDetailViewModel : ObservableObject
{
    private static readonly Dictionary<string, string> GroupTitles = new()
    {
        ["technical"] = "Technik",
        ["mental"] = "Mental",
        ["physical"] = "Physis",
        ["goalkeeping"] = "Torwart",
        ["hidden"] = "Versteckt",
        ["personality"] = "Persönlichkeit",
        ["positions"] = "Positionen",
    };

    private readonly PlayerRow _row;
    private readonly StructView _view;
    private readonly PlayerParser _parser;
    private readonly MemoryEditSession _session;
    private readonly Action<string> _report;
    private bool _suppressDate;

    public PlayerDetailViewModel(PlayerRow row, GameMemory game, PlayerParser parser, MemoryEditSession session, Action<string> report)
    {
        _row = row;
        _parser = parser;
        _session = session;
        _report = report;
        _view = game.View(PlayerParser.StructName, row.Player.Address);
        var layout = _view.Layout;

        CoreValues = new[] { "currentAbility", "potentialAbility", "condition", "matchSharpness", "jadedness", "morale" }
            .Where(layout.Fields.ContainsKey)
            .Select(f => RawEditable(layout.Fields[f]))
            .ToList();

        Groups = row.Player.Attributes
            .GroupBy(a => a.Group)
            .Select(g => new EditableGroup(
                GroupTitles.GetValueOrDefault(g.Key, g.Key),
                g.Select(a => new EditableValue(a.Key, a.Label, a.DisplayValue, MemoryEditSession.DisplayMin,
                    MemoryEditSession.DisplayMax, CommitAttribute, RawHint(a))).ToList()))
            .ToList();

        _suppressDate = true;
        BirthDate = ToDateTime(row.Player.DateOfBirth);
        _suppressDate = false;
        UpdateWarnings();
    }

    public PlayerRow Row => _row;
    public bool HasBirthDate => _view.HasField("dateOfBirth");
    public IReadOnlyList<EditableValue> CoreValues { get; }
    public IReadOnlyList<EditableGroup> Groups { get; }

    [ObservableProperty]
    public partial DateTime? BirthDate { get; set; }

    [ObservableProperty]
    public partial string Warnings { get; set; } = "";

    /// <summary>Liest den Spieler neu aus dem Speicher und aktualisiert alle Werte (nach Undo oder Neu-Lesen).</summary>
    public void Reload()
    {
        var player = _parser.Parse(_view);
        _row.Update(player);
        foreach (var value in CoreValues)
        {
            value.Reset((int)_view.ReadInteger(value.Field));
        }

        var attributes = player.Attributes.ToDictionary(a => a.Key);
        foreach (var value in Groups.SelectMany(g => g.Values))
        {
            var attribute = attributes[value.Field];
            value.Reset(attribute.DisplayValue, RawHint(attribute));
        }

        _suppressDate = true;
        BirthDate = ToDateTime(player.DateOfBirth);
        _suppressDate = false;
        UpdateWarnings();
    }

    partial void OnBirthDateChanged(DateTime? value)
    {
        if (_suppressDate || value is null)
        {
            return;
        }

        if (!Apply("Geburtsdatum", () => _session.SetDate(_view, "dateOfBirth", DateOnly.FromDateTime(value.Value))))
        {
            _suppressDate = true;
            BirthDate = ToDateTime(_row.Player.DateOfBirth);
            _suppressDate = false;
        }
    }

    private EditableValue RawEditable(FieldDefinition field)
    {
        var (typeMin, typeMax) = FieldCodec.RangeOf(field.Type);
        var min = (int)Math.Max(Math.Max(typeMin, field.Min ?? typeMin), int.MinValue);
        var max = (int)Math.Min(Math.Min(typeMax, field.Max ?? typeMax), int.MaxValue);
        return new EditableValue(field.Name, field.Label ?? field.Name, (int)_view.ReadInteger(field.Name), min, max, CommitRaw);
    }

    private bool CommitRaw(EditableValue value, int newValue) =>
        Apply(value.Label, () => _session.SetInteger(_view, value.Field, newValue));

    private bool CommitAttribute(EditableValue value, int newValue)
    {
        var ok = Apply(value.Label, () => _session.SetDisplayValue(_view, value.Field, newValue));
        if (ok)
        {
            value.Hint = RawHint(_row.Player.Attributes.First(a => a.Key == value.Field));
        }

        return ok;
    }

    private bool Apply(string label, Func<MemoryEdit?> write)
    {
        try
        {
            write();
            _row.Update(_parser.Parse(_view));
            UpdateWarnings();
            _report($"{_row.Name}: {label} geändert.");
            return true;
        }
        catch (Exception ex) when (ex is EditValidationException or WriteProtectedException or FmEditor.Core.Memory.MemoryAccessException)
        {
            _report("Nicht geschrieben: " + ex.Message);
            return false;
        }
    }

    private void UpdateWarnings() => Warnings = string.Join(Environment.NewLine, PlayerEditRules.Check(_row.Player));

    private static string RawHint(PlayerAttribute attribute) =>
        "(" + attribute.RawValue.ToString(CultureInfo.CurrentCulture) + ")";

    private static DateTime? ToDateTime(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);
}
