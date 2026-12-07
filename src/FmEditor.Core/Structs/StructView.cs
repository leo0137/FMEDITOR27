using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;

namespace FmEditor.Core.Structs;

/// <summary>Typisierte Sicht auf ein Objekt im Speicher; Felder werden per Name aus dem Layout gelesen.</summary>
public sealed class StructView
{
    private readonly GameMemory _game;
    private readonly IReadOnlyDictionary<string, ulong> _bases;

    internal StructView(GameMemory game, StructLayout layout, ulong address, StructVariant? variant = null)
    {
        _game = game;
        Layout = layout;
        Address = address;
        Variant = variant;
        _bases = variant is null
            ? new Dictionary<string, ulong>()
            : variant.Bases.Keys.ToDictionary(k => k, k => unchecked(address + (ulong)variant.BaseOffset(k)), StringComparer.Ordinal);
    }

    public ulong Address { get; }
    public StructLayout Layout { get; }

    /// <summary>Erkannte Objektvariante (null, wenn das Struct keine Varianten hat).</summary>
    public StructVariant? Variant { get; }

    public bool HasField(string field) => Layout.Fields.ContainsKey(field);

    public FieldDefinition Field(string field) =>
        Layout.Fields.TryGetValue(field, out var definition)
            ? definition
            : throw new KeyNotFoundException($"Feld '{Layout.Name}.{field}' ist in der Offset-Datei nicht definiert.");

    public ulong FieldAddress(string field) => FieldAddress(Field(field));

    /// <summary>Adresse eines Felds unter Berücksichtigung seiner Basis (siehe <see cref="FieldDefinition.Base"/>).</summary>
    public ulong FieldAddress(FieldDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var origin = definition.Base is null
            ? Address
            : _bases.TryGetValue(definition.Base, out var baseAddress)
                ? baseAddress
                : throw new InvalidOperationException($"Feld '{Layout.Name}.{definition.Name}': Basis '{definition.Base}' ist für dieses Objekt nicht bekannt.");
        return unchecked(origin + (ulong)definition.Offset);
    }

    public long ReadInteger(string field)
    {
        var definition = Require(field, FieldCodec.IsInteger, "Ganzzahl");
        return FieldCodec.DecodeInteger(definition.Type, ReadRaw(definition));
    }

    public double ReadNumber(string field)
    {
        var definition = Require(field, FieldCodec.IsNumber, "Zahl");
        return FieldCodec.DecodeNumber(definition.Type, ReadRaw(definition));
    }

    public string? ReadString(string field)
    {
        var definition = Require(field, t => t == FieldType.String, "String");
        var defaults = _game.Config.Strings;
        var address = FieldAddress(definition);
        for (var i = 1; i < definition.Indirection; i++)
        {
            address = _game.Memory.ReadPointer(address);
            if (address == 0)
            {
                return null;
            }
        }

        return _game.Memory.ReadString(
            address,
            definition.Encoding ?? defaults.Encoding,
            definition.MaxLength ?? defaults.MaxLength);
    }

    public DateOnly? ReadDate(string field)
    {
        var definition = Require(field, t => t == FieldType.Date, "Datum");
        return FieldCodec.DecodeDate(ReadRaw(definition), definition.DayBase);
    }

    public ulong ReadPointer(string field)
    {
        var definition = Require(field, t => t == FieldType.Pointer, "Pointer");
        var target = _game.Memory.ReadPointer(FieldAddress(definition));
        foreach (var step in definition.Path)
        {
            if (target == 0)
            {
                return 0;
            }

            target = _game.Memory.ReadPointer(unchecked(target + (ulong)step));
        }

        return target;
    }

    /// <summary>Folgt einem Pointer-Feld mit <c>struct</c>-Angabe. Nullpointer ergibt null.</summary>
    public StructView? ReadReference(string field)
    {
        var definition = Field(field);
        if (definition.Struct is null)
        {
            throw new InvalidOperationException($"Feld '{Layout.Name}.{field}' hat kein Ziel-Struct.");
        }

        var target = ReadPointer(field);
        return target == 0 ? null : _game.TryView(definition.Struct, target);
    }

    private FieldDefinition Require(string field, Func<FieldType, bool> accepts, string expected)
    {
        var definition = Field(field);
        return accepts(definition.Type)
            ? definition
            : throw new InvalidOperationException($"Feld '{Layout.Name}.{field}' ist {definition.Type}, nicht {expected}.");
    }

    private byte[] ReadRaw(FieldDefinition definition) =>
        _game.Memory.ReadBytes(FieldAddress(definition), definition.ByteSize);
}
