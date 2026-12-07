using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;

namespace FmEditor.Core.Structs;

/// <summary>Typisierte Sicht auf ein Objekt im Speicher; Felder werden per Name aus dem Layout gelesen.</summary>
public sealed class StructView
{
    private readonly GameMemory _game;

    internal StructView(GameMemory game, StructLayout layout, ulong address)
    {
        _game = game;
        Layout = layout;
        Address = address;
    }

    public ulong Address { get; }
    public StructLayout Layout { get; }

    public bool HasField(string field) => Layout.Fields.ContainsKey(field);

    public FieldDefinition Field(string field) =>
        Layout.Fields.TryGetValue(field, out var definition)
            ? definition
            : throw new KeyNotFoundException($"Feld '{Layout.Name}.{field}' ist in der Offset-Datei nicht definiert.");

    public ulong FieldAddress(string field) => Address + (ulong)Field(field).Offset;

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
        return _game.Memory.ReadString(
            Address + (ulong)definition.Offset,
            definition.Encoding ?? defaults.Encoding,
            definition.MaxLength ?? defaults.MaxLength);
    }

    public DateOnly? ReadDate(string field)
    {
        var definition = Require(field, t => t == FieldType.Date, "Datum");
        return FieldCodec.DecodeDate(ReadRaw(definition));
    }

    public ulong ReadPointer(string field)
    {
        var definition = Require(field, t => t == FieldType.Pointer, "Pointer");
        return _game.Memory.ReadPointer(Address + (ulong)definition.Offset);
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
        return target == 0 ? null : _game.View(definition.Struct, target);
    }

    private FieldDefinition Require(string field, Func<FieldType, bool> accepts, string expected)
    {
        var definition = Field(field);
        return accepts(definition.Type)
            ? definition
            : throw new InvalidOperationException($"Feld '{Layout.Name}.{field}' ist {definition.Type}, nicht {expected}.");
    }

    private byte[] ReadRaw(FieldDefinition definition) =>
        _game.Memory.ReadBytes(Address + (ulong)definition.Offset, definition.ByteSize);
}
