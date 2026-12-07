using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace FmEditor.Core.Memory;

/// <summary>Wie Strings im Zielprozess abgelegt sind.</summary>
public enum StringEncoding
{
    /// <summary>Feld ist Pointer auf ein IL2CPP/Mono System.String (Länge @0x10, UTF-16 @0x14).</summary>
    Il2CppString,
    /// <summary>Feld ist Pointer auf nullterminiertes UTF-8.</summary>
    Utf8Pointer,
    /// <summary>Feld ist Pointer auf nullterminiertes UTF-16.</summary>
    Utf16Pointer,
    /// <summary>Feld enthält den nullterminierten UTF-8-Text direkt (fester Puffer).</summary>
    Utf8Inline,
    /// <summary>Feld ist Pointer auf ein int32-Längenfeld (Bytes), direkt gefolgt vom UTF-8-Text (FM27, game_plugin.dll).</summary>
    Utf8LengthPrefixed,
}

/// <summary>Typisierte Lese-/Schreibhelfer über <see cref="IMemoryProvider"/> (Little Endian, x64).</summary>
public static class MemoryReader
{
    /// <summary>Layout eines IL2CPP System.String: Objekt-Header (16 Byte), dann int32 Länge, dann UTF-16.</summary>
    public const int Il2CppStringLengthOffset = 0x10;
    public const int Il2CppStringCharsOffset = 0x14;

    public static T Read<T>(this IMemoryProvider memory, ulong address) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(memory);
        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<T>()];
        if (!memory.TryRead(address, buffer))
        {
            throw new MemoryAccessException(address, buffer.Length, "Lesen");
        }

        return MemoryMarshal.Read<T>(buffer);
    }

    public static void Write<T>(this IMemoryProvider memory, ulong address, T value) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(memory);
        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<T>()];
        MemoryMarshal.Write(buffer, in value);
        if (!memory.TryWrite(address, buffer))
        {
            throw new MemoryAccessException(address, buffer.Length, "Schreiben");
        }
    }

    public static ulong ReadPointer(this IMemoryProvider memory, ulong address) => memory.Read<ulong>(address);

    public static byte[] ReadBytes(this IMemoryProvider memory, ulong address, int length)
    {
        ArgumentNullException.ThrowIfNull(memory);
        var buffer = new byte[length];
        if (!memory.TryRead(address, buffer))
        {
            throw new MemoryAccessException(address, length, "Lesen");
        }

        return buffer;
    }

    /// <summary>
    /// Liest einen String, dessen Feld bei <paramref name="address"/> liegt.
    /// Bei Pointer-Varianten liefert ein Nullpointer <c>null</c>.
    /// </summary>
    /// <param name="maxLength">Obergrenze in Zeichen (UTF-16) bzw. Bytes (UTF-8) – schützt vor Müll-Längen.</param>
    public static string? ReadString(this IMemoryProvider memory, ulong address, StringEncoding encoding, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);

        if (encoding == StringEncoding.Utf8Inline)
        {
            return ReadNullTerminated(memory, address, maxLength, Encoding.UTF8, charSize: 1);
        }

        var target = memory.ReadPointer(address);
        if (target == 0)
        {
            return null;
        }

        return encoding switch
        {
            StringEncoding.Il2CppString => ReadIl2CppString(memory, target, maxLength),
            StringEncoding.Utf8Pointer => ReadNullTerminated(memory, target, maxLength, Encoding.UTF8, charSize: 1),
            StringEncoding.Utf16Pointer => ReadNullTerminated(memory, target, maxLength * 2, Encoding.Unicode, charSize: 2),
            StringEncoding.Utf8LengthPrefixed => ReadLengthPrefixedUtf8(memory, target, maxLength),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null),
        };
    }

    private static string ReadLengthPrefixedUtf8(IMemoryProvider memory, ulong lengthAddress, int maxLength)
    {
        var length = memory.Read<int>(lengthAddress);
        if (length < 0 || length > maxLength)
        {
            throw new MemoryAccessException(lengthAddress, length, "String-Länge plausibel lesen");
        }

        return length == 0 ? string.Empty : Encoding.UTF8.GetString(memory.ReadBytes(lengthAddress + 4, length));
    }

    private static string ReadIl2CppString(IMemoryProvider memory, ulong objectAddress, int maxLength)
    {
        var length = memory.Read<int>(objectAddress + Il2CppStringLengthOffset);
        if (length < 0 || length > maxLength)
        {
            throw new MemoryAccessException(objectAddress, length, "String-Länge plausibel lesen");
        }

        return length == 0
            ? string.Empty
            : Encoding.Unicode.GetString(memory.ReadBytes(objectAddress + Il2CppStringCharsOffset, length * 2));
    }

    /// <summary>Liest bis zum Terminator; kürzt den Lesebereich, falls er über ein Regionsende laufen würde.</summary>
    private static string ReadNullTerminated(IMemoryProvider memory, ulong address, int maxBytes, Encoding encoding, int charSize)
    {
        var buffer = new byte[maxBytes];
        var readable = maxBytes;
        while (readable >= charSize && !memory.TryRead(address, buffer.AsSpan(0, readable)))
        {
            readable /= 2;
            readable -= readable % charSize;
        }

        if (readable < charSize)
        {
            throw new MemoryAccessException(address, maxBytes, "String lesen");
        }

        var span = buffer.AsSpan(0, readable);
        var end = charSize == 1
            ? span.IndexOf((byte)0)
            : MemoryMarshal.Cast<byte, char>(span[..(readable - readable % 2)]).IndexOf('\0') * 2;
        if (end < 0)
        {
            end = readable - readable % charSize;
        }

        return encoding.GetString(span[..end]);
    }
}
