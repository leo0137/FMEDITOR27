using System.Buffers.Binary;
using System.Text;
using FmEditor.Core.Memory;

namespace FmEditor.Core.Probing;

/// <summary>Fundstelle eines Textes im Speicher.</summary>
/// <param name="Address">Adresse des ersten Zeichens.</param>
/// <param name="Encoding">"utf16" oder "utf8".</param>
/// <param name="StringObject">
/// Adresse des String-Kopfs, falls einer erkannt wurde: IL2CPP-String-Objekt (UTF-16) bzw. int32-Längenfeld direkt vor dem
/// UTF-8-Text (FM27). Sonst null.
/// </param>
public sealed record TextHit(ulong Address, string Encoding, ulong? StringObject)
{
    /// <summary>Adressen, auf die ein Feld zeigen würde, das diesen Text referenziert.</summary>
    public IEnumerable<ulong> Referents => StringObject is { } obj ? [obj, Address] : [Address];
}

/// <summary>Nur lesende Suchfunktionen über den ganzen lesbaren Speicher (für das Ermitteln von Offsets).</summary>
public static class MemorySearch
{
    public const int ChunkSize = 4 << 20;

    /// <summary>Alle Fundstellen einer Bytefolge; <paramref name="alignment"/> filtert z. B. auf 8-Byte-ausgerichtete Pointer.</summary>
    public static IEnumerable<ulong> FindAll(
        IMemoryProvider memory,
        byte[] needle,
        int alignment = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(needle);
        if (needle.Length == 0)
        {
            throw new ArgumentException("Suchmuster ist leer.", nameof(needle));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(alignment);
        return Scan(memory, needle, (ulong)alignment, cancellationToken);
    }

    /// <summary>Alle 8-Byte-ausgerichteten Stellen, die genau auf <paramref name="target"/> zeigen.</summary>
    public static IEnumerable<ulong> FindPointersTo(IMemoryProvider memory, ulong target, CancellationToken cancellationToken = default)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, target);
        return FindAll(memory, bytes, alignment: 8, cancellationToken);
    }

    /// <summary>
    /// Ein einziger Durchlauf über den Speicher: alle 8-Byte-ausgerichteten Stellen, deren Wert in <paramref name="targets"/> liegt.
    /// Viel schneller als <see cref="FindPointersTo"/> je Ziel, wenn viele Ziele gesucht werden.
    /// </summary>
    public static IEnumerable<(ulong Field, ulong Target)> FindPointersToAny(IMemoryProvider memory, IReadOnlySet<ulong> targets,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(targets);
        if (targets.Count == 0)
        {
            yield break;
        }

        var min = targets.Min();
        var max = targets.Max();
        var buffer = new byte[ChunkSize];
        foreach (var region in memory.GetReadableRegions())
        {
            var start = (region.BaseAddress + 7) & ~7UL;
            for (var chunk = start; chunk + 8 <= region.EndAddress; chunk += ChunkSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = (int)Math.Min((ulong)ChunkSize, region.EndAddress - chunk) & ~7;
                if (length < 8 || !memory.TryRead(chunk, buffer.AsSpan(0, length)))
                {
                    continue;
                }

                var hits = new List<(ulong, ulong)>();
                var values = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(buffer.AsSpan(0, length));
                for (var i = 0; i < values.Length; i++)
                {
                    var value = values[i];
                    if (value >= min && value <= max && targets.Contains(value))
                    {
                        hits.Add((chunk + (ulong)i * 8, value));
                    }
                }

                foreach (var hit in hits)
                {
                    yield return hit;
                }
            }
        }
    }

    /// <summary>Sucht einen Text als UTF-16 (IL2CPP/.NET) und als UTF-8.</summary>
    public static IEnumerable<TextHit> FindText(IMemoryProvider memory, string text, bool utf16 = true, bool utf8 = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentException.ThrowIfNullOrEmpty(text);

        if (utf16)
        {
            foreach (var hit in FindAll(memory, Encoding.Unicode.GetBytes(text), alignment: 2, cancellationToken))
            {
                yield return new TextHit(hit, "utf16", Il2CppObjectFor(memory, hit, text.Length));
            }
        }

        if (utf8)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            foreach (var hit in FindAll(memory, bytes, alignment: 1, cancellationToken))
            {
                yield return new TextHit(hit, "utf8", LengthFieldFor(memory, hit, bytes.Length));
            }
        }
    }

    /// <summary>Prüft, ob direkt vor dem UTF-8-Text ein int32-Längenfeld mit der Byte-Länge steht (FM27-Strings).</summary>
    public static ulong? LengthFieldFor(IMemoryProvider memory, ulong textAddress, int byteLength)
    {
        ArgumentNullException.ThrowIfNull(memory);
        if (textAddress < 4)
        {
            return null;
        }

        Span<byte> buffer = stackalloc byte[4];
        return memory.TryRead(textAddress - 4, buffer) && BinaryPrimitives.ReadInt32LittleEndian(buffer) == byteLength
            ? textAddress - 4
            : null;
    }

    /// <summary>Prüft, ob vor den Zeichen ein IL2CPP-String-Kopf mit passender Länge steht.</summary>
    public static ulong? Il2CppObjectFor(IMemoryProvider memory, ulong charsAddress, int length)
    {
        ArgumentNullException.ThrowIfNull(memory);
        if (charsAddress < MemoryReader.Il2CppStringCharsOffset)
        {
            return null;
        }

        var obj = charsAddress - MemoryReader.Il2CppStringCharsOffset;
        Span<byte> buffer = stackalloc byte[4];
        return memory.TryRead(obj + MemoryReader.Il2CppStringLengthOffset, buffer)
               && BinaryPrimitives.ReadInt32LittleEndian(buffer) == length
            ? obj
            : null;
    }

    private static IEnumerable<ulong> Scan(IMemoryProvider memory, byte[] needle, ulong alignment, CancellationToken cancellationToken)
    {
        var overlap = needle.Length - 1;
        var buffer = new byte[ChunkSize + overlap];
        foreach (var region in memory.GetReadableRegions())
        {
            for (var chunk = region.BaseAddress; chunk < region.EndAddress; chunk += ChunkSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = (int)Math.Min((ulong)buffer.Length, region.EndAddress - chunk);
                if (length < needle.Length || !memory.TryRead(chunk, buffer.AsSpan(0, length)))
                {
                    continue;
                }

                foreach (var index in IndexesOf(buffer, length, needle))
                {
                    var address = chunk + (ulong)index;
                    // Treffer im Überlappungsbereich gehören zum nächsten Block.
                    if (index < ChunkSize && address % alignment == 0)
                    {
                        yield return address;
                    }
                }
            }
        }
    }

    private static List<int> IndexesOf(byte[] buffer, int length, byte[] needle)
    {
        var hits = new List<int>();
        var span = buffer.AsSpan(0, length);
        var start = 0;
        while (start <= length - needle.Length)
        {
            var index = span[start..].IndexOf(needle);
            if (index < 0)
            {
                break;
            }

            hits.Add(start + index);
            start += index + 1;
        }

        return hits;
    }
}
