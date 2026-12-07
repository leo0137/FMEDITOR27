using System.Buffers.Binary;
using FmEditor.Core.Offsets;

namespace FmEditor.Core.Structs;

/// <summary>Wandelt Feldwerte zwischen Rohbytes (Little Endian) und .NET-Werten um – inkl. Bereichsprüfung.</summary>
public static class FieldCodec
{
    public static bool IsInteger(FieldType type) => type is FieldType.Int8 or FieldType.UInt8 or FieldType.Int16
        or FieldType.UInt16 or FieldType.Int32 or FieldType.UInt32 or FieldType.Int64 or FieldType.UInt64 or FieldType.Bool;

    public static bool IsNumber(FieldType type) => IsInteger(type) || type is FieldType.Float or FieldType.Double;

    /// <summary>Gültiger Wertebereich des Datentyps (uint64 wird auf long.MaxValue begrenzt).</summary>
    public static (long Min, long Max) RangeOf(FieldType type) => type switch
    {
        FieldType.Int8 => (sbyte.MinValue, sbyte.MaxValue),
        FieldType.UInt8 => (byte.MinValue, byte.MaxValue),
        FieldType.Int16 => (short.MinValue, short.MaxValue),
        FieldType.UInt16 => (ushort.MinValue, ushort.MaxValue),
        FieldType.Int32 => (int.MinValue, int.MaxValue),
        FieldType.UInt32 => (uint.MinValue, uint.MaxValue),
        FieldType.Int64 => (long.MinValue, long.MaxValue),
        FieldType.UInt64 => (0, long.MaxValue),
        FieldType.Bool => (0, 1),
        _ => throw new InvalidOperationException($"{type} ist kein Ganzzahltyp."),
    };

    public static long DecodeInteger(FieldType type, ReadOnlySpan<byte> bytes) => type switch
    {
        FieldType.Int8 => (sbyte)bytes[0],
        FieldType.UInt8 => bytes[0],
        FieldType.Bool => bytes[0] != 0 ? 1 : 0,
        FieldType.Int16 => BinaryPrimitives.ReadInt16LittleEndian(bytes),
        FieldType.UInt16 => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
        FieldType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(bytes),
        FieldType.UInt32 => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
        FieldType.Int64 => BinaryPrimitives.ReadInt64LittleEndian(bytes),
        FieldType.UInt64 => checked((long)BinaryPrimitives.ReadUInt64LittleEndian(bytes)),
        _ => throw new InvalidOperationException($"{type} ist kein Ganzzahltyp."),
    };

    public static byte[] EncodeInteger(FieldType type, long value)
    {
        var (min, max) = RangeOf(type);
        if (value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"Wert passt nicht in {type} ({min}..{max}).");
        }

        var bytes = new byte[type switch
        {
            FieldType.Int8 or FieldType.UInt8 or FieldType.Bool => 1,
            FieldType.Int16 or FieldType.UInt16 => 2,
            FieldType.Int32 or FieldType.UInt32 => 4,
            _ => 8,
        }];
        Span<byte> full = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(full, value);
        full[..bytes.Length].CopyTo(bytes);
        return bytes;
    }

    public static double DecodeNumber(FieldType type, ReadOnlySpan<byte> bytes) => type switch
    {
        FieldType.Float => BinaryPrimitives.ReadSingleLittleEndian(bytes),
        FieldType.Double => BinaryPrimitives.ReadDoubleLittleEndian(bytes),
        _ => DecodeInteger(type, bytes),
    };

    public static byte[] EncodeNumber(FieldType type, double value)
    {
        switch (type)
        {
            case FieldType.Float:
                var f = new byte[4];
                BinaryPrimitives.WriteSingleLittleEndian(f, (float)value);
                return f;
            case FieldType.Double:
                var d = new byte[8];
                BinaryPrimitives.WriteDoubleLittleEndian(d, value);
                return d;
            default:
                if (value != Math.Floor(value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, $"{type} erwartet eine Ganzzahl.");
                }

                return EncodeInteger(type, (long)value);
        }
    }

    /// <summary>
    /// FM-Datum: uint16 Tag im Jahr, uint16 Jahr. <paramref name="dayBase"/> = 0: Tag 0 ist der 1. Januar (Platzhalter-Layout),
    /// 1: Tag 1 ist der 1. Januar (FM27). Unplausible Werte und das FM-Leerdatum (Jahr 1900) ergeben null.
    /// </summary>
    public static DateOnly? DecodeDate(ReadOnlySpan<byte> bytes, int dayBase = 0)
    {
        var day = BinaryPrimitives.ReadUInt16LittleEndian(bytes) - dayBase;
        var year = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        if (year is <= 1900 or > 2300 || day < 0 || day >= (DateTime.IsLeapYear(year) ? 366 : 365))
        {
            return null;
        }

        return new DateOnly(year, 1, 1).AddDays(day);
    }

    public static byte[] EncodeDate(DateOnly date, int dayBase = 0)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)(date.DayOfYear - 1 + dayBase));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)date.Year);
        return bytes;
    }
}
