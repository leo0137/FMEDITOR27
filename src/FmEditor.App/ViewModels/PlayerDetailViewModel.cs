using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using FmEditor.Core.Editing;
using FmEditor.Core.Graphics;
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
    private GraphicsIndex? _graphics;
    private int? _portraitKey;
    private int? _logoKey;

    public PlayerDetailViewModel(PlayerRow row, GameMemory game, PlayerParser parser, MemoryEditSession session, Action<string> report,
        GraphicsIndex? graphics = null)
    {
        _graphics = graphics;
        _row = row;
        _parser = parser;
        _session = session;
        _report = report;
        _view = game.View(PlayerParser.StructName, row.Player.Address);
        var layout = _view.Layout;

        AbilityValues = RawValues(layout, "currentAbility", "potentialAbility");
        FitnessValues = RawValues(layout, "condition", "jadedness", "matchSharpness", "morale");
        CoreValues = [.. AbilityValues, .. FitnessValues];

        var byGroup = row.Player.Attributes
            .GroupBy(a => a.Group)
            .ToDictionary(g => g.Key, g => new EditableGroup(
                GroupTitles.GetValueOrDefault(g.Key, g.Key),
                g.Select(a => new EditableValue(a.Key, a.Label, a.DisplayValue, MemoryEditSession.DisplayMin,
                    MemoryEditSession.DisplayMax, CommitAttribute, RawHint(a))).ToList()));
        Groups = [.. byGroup.Values];
        Positions = byGroup.TryGetValue("positions", out var positions)
            ? new PositionMap(positions.Values)
            : new PositionMap([]);

        // Wie im Spiel: Torwartwerte nur bei Torhütern neben Technik/Mental/Physis, sonst unter "Weitere".
        var isKeeper = Positions.Count == 0 || (Positions["GK"]?.Value.Value ?? 0) >= 10;
        string[] columns = isKeeper ? ["technical", "mental", "physical", "goalkeeping"] : ["technical", "mental", "physical"];
        string[] others = isKeeper ? ["personality", "hidden"] : ["personality", "hidden", "goalkeeping"];
        AttributeColumns = [.. columns.Where(byGroup.ContainsKey).Select(k => byGroup[k])];
        OtherGroups = [.. others.Where(byGroup.ContainsKey).Select(k => byGroup[k])];

        _suppressDate = true;
        BirthDate = ToDateTime(row.Player.DateOfBirth);
        _suppressDate = false;
        UpdateWarnings();
        UpdatePictures();
    }

    public PlayerRow Row => _row;

    /// <summary>Spielerbild aus den FM-Grafikpaketen (null = Platzhalter mit Initialen).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPortrait))]
    public partial Bitmap? Portrait { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClubLogo))]
    public partial Bitmap? ClubLogo { get; private set; }

    public bool HasPortrait => Portrait is not null;
    public bool HasClubLogo => ClubLogo is not null;

    public string Initials => string.Concat(_row.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(part => char.IsLetter(part[0])).Select(part => char.ToUpperInvariant(part[0])).Take(2).DefaultIfEmpty('?'));

    /// <summary>Der Grafik-Index ist fertig (wird beim Start im Hintergrund gebaut).</summary>
    public void SetGraphics(GraphicsIndex? graphics)
    {
        _graphics = graphics;
        _portraitKey = _logoKey = null;
        UpdatePictures();
    }
    public bool HasBirthDate => _view.HasField("dateOfBirth");
    /// <summary>Alle Einzelwerte (Fähigkeit + Fitness), für Neu-Lesen.</summary>
    public IReadOnlyList<EditableValue> CoreValues { get; }
    public IReadOnlyList<EditableValue> AbilityValues { get; }
    public IReadOnlyList<EditableValue> FitnessValues { get; }
    public bool HasFitness => FitnessValues.Count > 0;

    /// <summary>Alle Attributgruppen, für Neu-Lesen.</summary>
    public IReadOnlyList<EditableGroup> Groups { get; }

    /// <summary>Technik, Mental, Physis (und Torwart) nebeneinander wie im Spiel.</summary>
    public IReadOnlyList<EditableGroup> AttributeColumns { get; }

    /// <summary>Persönlichkeit und versteckte Werte.</summary>
    public IReadOnlyList<EditableGroup> OtherGroups { get; }

    public PositionMap Positions { get; }
    public bool HasPositions => Positions.Count > 0;

    public string Title => $"{_row.Name} – FMEDITOR27";
    public string Subtitle => string.Join(" · ", new[]
    {
        _row.Club, _row.Nation, _row.Age is { } age ? $"{age} Jahre" : null,
    }.Where(s => !string.IsNullOrEmpty(s)));

    public string ContractText => _row.Player switch
    {
        { Wage: { } wage, ContractEnd: { } end } => $"{wage.ToString("N0", CultureInfo.CurrentCulture)} £/Woche bis {end:dd.MM.yyyy}",
        { Wage: { } wage } => $"{wage.ToString("N0", CultureInfo.CurrentCulture)} £/Woche",
        { ContractEnd: { } end } => $"Vertrag bis {end:dd.MM.yyyy}",
        _ => "kein Vertrag",
    };

    /// <summary>Werte dürfen geändert werden (Schreibmodus aktiv). Setzt das Hauptfenster.</summary>
    [ObservableProperty]
    public partial bool CanEdit { get; set; }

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
        UpdatePictures();
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(ContractText));
    }

    /// <summary>Lädt Bild und Logo nur, wenn sich die ID geändert hat (z. B. Vereinswechsel).</summary>
    private void UpdatePictures()
    {
        var player = _row.Player;
        if (_portraitKey != player.Id)
        {
            _portraitKey = player.Id;
            Portrait = LoadPicture(_graphics?.FindPortrait(player.Id), 192);
        }

        if (_logoKey != player.ClubId)
        {
            _logoKey = player.ClubId;
            ClubLogo = LoadPicture(player.ClubId is { } club ? _graphics?.FindClubLogo(club) : null, 96);
        }
    }

    private static Bitmap? LoadPicture(string? path, int width)
    {
        if (path is null)
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
                                       or NotSupportedException)
        {
            return null; // kaputte Datei im Grafikpaket: Platzhalter statt Absturz
        }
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

    private IReadOnlyList<EditableValue> RawValues(StructLayout layout, params string[] fields) =>
        [.. fields.Where(layout.Fields.ContainsKey).Select(f => RawEditable(layout.Fields[f]))];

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
