using System.Globalization;
using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Editing;

public enum EditStatus
{
    /// <summary>Im Editor geändert, noch nicht ins Spiel gespeichert.</summary>
    Pending,

    /// <summary>Mit "Speichern" ins Spiel geschrieben.</summary>
    Saved,

    /// <summary>Zurückgenommen.</summary>
    Undone,

    /// <summary>Mit "Verwerfen" verworfen, nie im Spiel angekommen.</summary>
    Discarded,
}

/// <summary>Ein Eintrag im Änderungsverlauf: wer, welches Feld, alt → neu, Status.</summary>
public sealed class EditJournalEntry
{
    internal EditJournalEntry(int id, string owner, string field, string label, ulong address, byte[] originalBytes,
        string oldText, DateTimeOffset time)
    {
        Id = id;
        Owner = owner;
        Field = field;
        Label = label;
        Address = address;
        OriginalBytes = originalBytes;
        OldText = oldText;
        Time = time;
    }

    public int Id { get; }

    /// <summary>Spieler- oder Vereinsname (aus dem Kontext beim Ändern), sonst der Struct-Name.</summary>
    public string Owner { get; }
    public string Field { get; }
    public string Label { get; }
    public ulong Address { get; }
    public byte[] OriginalBytes { get; }
    public string OldText { get; }
    public string NewText { get; internal set; } = "";
    public byte[] NewBytes { get; internal set; } = [];
    public DateTimeOffset Time { get; internal set; }
    public EditStatus Status { get; internal set; } = EditStatus.Pending;

    /// <summary>Zugehöriger Eintrag in der Undo-Liste der Sitzung (null, wenn nicht mehr aktiv).</summary>
    internal MemoryEdit? Edit { get; set; }

    public bool IsActive => Status is EditStatus.Pending or EditStatus.Saved;

    private static readonly NumberFormatInfo Thousands = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

    /// <summary>Wert als Text: Ganzzahl (mit Anzeigewert bei Attributen) oder Datum.</summary>
    internal static string Describe(FieldDefinition field, ReadOnlySpan<byte> bytes)
    {
        if (field.Type == FieldType.Date)
        {
            return FieldCodec.DecodeDate(bytes, field.DayBase)?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "–";
        }

        if (!FieldCodec.IsInteger(field.Type))
        {
            return Convert.ToHexString(bytes);
        }

        var raw = FieldCodec.DecodeInteger(field.Type, bytes);
        return field.DisplayDivisor is > 1
            ? $"{Players.PlayerParser.ToDisplayValue((int)raw, field.DisplayDivisor)} ({raw.ToString(CultureInfo.InvariantCulture)})"
            : raw.ToString("N0", Thousands);
    }
}
