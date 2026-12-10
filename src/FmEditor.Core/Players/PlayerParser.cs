using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Players;

/// <summary>Macht aus einer <see cref="StructView"/> des Structs "Player" ein <see cref="Player"/>-Objekt.</summary>
public sealed class PlayerParser
{
    public const string StructName = "Player";
    public static readonly IReadOnlyList<string> RequiredFields = ["id", "firstName", "lastName", "currentAbility", "potentialAbility"];

    private readonly IReadOnlyList<FieldDefinition> _attributeFields;

    public PlayerParser(OffsetConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!config.Structs.TryGetValue(StructName, out var layout))
        {
            throw new OffsetConfigException([$"Struct '{StructName}' fehlt."]);
        }

        var missing = RequiredFields.Where(f => !layout.Fields.ContainsKey(f)).Select(f => $"Pflichtfeld '{StructName}.{f}' fehlt.").ToList();
        if (missing.Count > 0)
        {
            throw new OffsetConfigException(missing);
        }

        _attributeFields = layout.Fields.Values.Where(f => f.Group is not null).OrderBy(f => f.Offset).ToList();
    }

    public Player Parse(StructView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var club = Optional(view, "club", v => v.ReadReference("club"));
        var contract = Optional(view, "contract", v => v.ReadReference("contract"));

        return new Player
        {
            Address = view.Address,
            Id = (int)view.ReadInteger("id"),
            FirstName = view.ReadString("firstName") ?? "",
            LastName = view.ReadString("lastName") ?? "",
            CommonName = Optional(view, "commonName", v => v.ReadString("commonName")),
            DateOfBirth = Optional(view, "dateOfBirth", v => v.ReadDate("dateOfBirth")),
            Nationality = Optional(view, "nation", v => v.ReadReference("nation")?.ReadString("name")),
            ClubId = club is not null && club.HasField("id") ? (int)club.ReadInteger("id") : null,
            ClubName = club is not null && club.HasField("name") ? club.ReadString("name") : null,
            TeamAddress = Optional(view, "team", v => v.ReadPointer("team") is var team and not 0 ? (ulong?)team : null),
            CurrentAbility = (int)view.ReadInteger("currentAbility"),
            PotentialAbility = (int)view.ReadInteger("potentialAbility"),
            Condition = Optional(view, "condition", v => (int?)v.ReadInteger("condition")),
            Morale = Optional(view, "morale", v => (int?)v.ReadInteger("morale")),
            MatchSharpness = Optional(view, "matchSharpness", v => (int?)v.ReadInteger("matchSharpness")),
            Jadedness = Optional(view, "jadedness", v => (int?)v.ReadInteger("jadedness")),
            Wage = contract is not null && contract.HasField("wage") ? (int)contract.ReadInteger("wage") : null,
            ContractEnd = contract is not null && contract.HasField("endDate") ? contract.ReadDate("endDate") : null,
            Attributes = _attributeFields.Select(f => ReadAttribute(view, f)).ToList(),
        };
    }

    /// <summary>Rohwert → 1–20. Mit Divisor wird kaufmännisch gerundet und auf 1–20 begrenzt.</summary>
    public static int ToDisplayValue(int raw, int? divisor) =>
        divisor is > 1 ? Math.Clamp((int)Math.Round(raw / (double)divisor, MidpointRounding.AwayFromZero), 1, 20) : raw;

    private static PlayerAttribute ReadAttribute(StructView view, FieldDefinition field)
    {
        var raw = (int)view.ReadInteger(field.Name);
        return new PlayerAttribute(field.Name, field.Label ?? field.Name, field.Group!, raw, ToDisplayValue(raw, field.DisplayDivisor));
    }

    private static T? Optional<T>(StructView view, string field, Func<StructView, T?> read) =>
        view.HasField(field) ? read(view) : default;
}
