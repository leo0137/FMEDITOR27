using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using FmEditor.Core.Memory;

namespace FmEditor.Core.Probing;

/// <summary>Eine 8-Byte-Zeile eines Dumps mit Deutungen (Zahlen, Pointer, String).</summary>
public sealed record InspectedQword(long Offset, ulong Address, byte[] Bytes, string? PointsTo)
{
    public ulong Value => BinaryPrimitives.ReadUInt64LittleEndian(Bytes);

    public override string ToString()
    {
        var hex = string.Join(' ', Bytes.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
        var i32 = $"{BinaryPrimitives.ReadInt32LittleEndian(Bytes),11} {BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(4)),11}";
        var i16 = string.Join(' ', Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt16LittleEndian(Bytes.AsSpan(i * 2)).ToString(CultureInfo.InvariantCulture).PadLeft(6)));
        var u8 = string.Join(' ', Bytes.Select(b => b.ToString(CultureInfo.InvariantCulture).PadLeft(3)));
        return $"+0x{Offset:X3}  {hex}  i32:{i32}  i16:{i16}  u8:{u8}" + (PointsTo is null ? "" : "  " + PointsTo);
    }
}

/// <summary>Liest einen Speicherbereich und deutet jede 8-Byte-Zeile – Grundlage, um Felder eines Structs zu erkennen.</summary>
public static class MemoryInspector
{
    public static IReadOnlyList<InspectedQword> Inspect(IMemoryProvider memory, ulong address, int length)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        var lines = new List<InspectedQword>();
        var buffer = new byte[8];
        for (var offset = 0; offset < length; offset += 8)
        {
            var at = address + (ulong)offset;
            if (!memory.TryRead(at, buffer))
            {
                break;
            }

            var value = BinaryPrimitives.ReadUInt64LittleEndian(buffer);
            lines.Add(new InspectedQword(offset, at, (byte[])buffer.Clone(), DescribePointer(memory, value)));
        }

        return lines;
    }

    /// <summary>"→ 0x… "Text"" wenn der Wert auf lesbaren Speicher zeigt, sonst null.</summary>
    public static string? DescribePointer(IMemoryProvider memory, ulong value)
    {
        ArgumentNullException.ThrowIfNull(memory);
        Span<byte> probe = stackalloc byte[8];
        if (value < 0x10000 || !memory.TryRead(value, probe))
        {
            return null;
        }

        var text = TryIl2CppString(memory, value) ?? TryUtf8(memory, value);
        return text is null ? $"→ 0x{value:X}" : $"→ 0x{value:X} \"{text}\"";
    }

    private static string? TryIl2CppString(IMemoryProvider memory, ulong obj)
    {
        Span<byte> lengthBytes = stackalloc byte[4];
        if (!memory.TryRead(obj + MemoryReader.Il2CppStringLengthOffset, lengthBytes))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
        if (length is < 1 or > 128)
        {
            return null;
        }

        var chars = new byte[length * 2];
        if (!memory.TryRead(obj + MemoryReader.Il2CppStringCharsOffset, chars))
        {
            return null;
        }

        var text = Encoding.Unicode.GetString(chars);
        return IsReadable(text) ? text : null;
    }

    private static string? TryUtf8(IMemoryProvider memory, ulong address)
    {
        var bytes = new byte[64];
        var readable = bytes.Length;
        while (readable >= 2 && !memory.TryRead(address, bytes.AsSpan(0, readable)))
        {
            readable /= 2;
        }

        var span = bytes.AsSpan(0, readable);
        var end = span.IndexOf((byte)0);
        if (end < 2)
        {
            return null;
        }

        var text = Encoding.UTF8.GetString(span[..end]);
        return IsReadable(text) ? text : null;
    }

    private static bool IsReadable(string text) =>
        text.Length > 0 && text.Any(char.IsLetter) && text.All(c => !char.IsControl(c) && c != '�');
}
