using System.Globalization;

namespace FmEditor.Core.Memory;

/// <summary>AOB-Signatur wie "48 8B 05 ?? ?? ?? ??" (Wildcards: "?" oder "??").</summary>
public sealed class BytePattern
{
    private readonly byte[] _bytes;
    private readonly bool[] _mask; // true = Byte muss passen

    private BytePattern(byte[] bytes, bool[] mask, string text)
    {
        _bytes = bytes;
        _mask = mask;
        Text = text;
    }

    public int Length => _bytes.Length;

    public string Text { get; }

    public static BytePattern Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            throw new FormatException("AOB-Pattern ist leer.");
        }

        var bytes = new byte[tokens.Length];
        var mask = new bool[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token is "?" or "??")
            {
                continue;
            }

            if (token.Length != 2 || !byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                throw new FormatException($"Ungültiges Byte '{token}' im AOB-Pattern '{text}'.");
            }

            mask[i] = true;
        }

        if (!mask.Contains(true))
        {
            throw new FormatException($"AOB-Pattern '{text}' besteht nur aus Wildcards.");
        }

        return new BytePattern(bytes, mask, text);
    }

    /// <summary>Prüft, ob das Pattern am Anfang von <paramref name="data"/> passt.</summary>
    public bool Matches(ReadOnlySpan<byte> data)
    {
        if (data.Length < _bytes.Length)
        {
            return false;
        }

        for (var i = 0; i < _bytes.Length; i++)
        {
            if (_mask[i] && data[i] != _bytes[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Erste Fundstelle in <paramref name="data"/> oder -1.</summary>
    public int IndexIn(ReadOnlySpan<byte> data)
    {
        var anchor = Array.IndexOf(_mask, true);
        var last = data.Length - _bytes.Length;
        var start = 0;
        while (start <= last)
        {
            // Schneller Vorlauf auf das erste feste Byte, dann vollständiger Vergleich.
            var hit = data.Slice(start + anchor, last - start + 1).IndexOf(_bytes[anchor]);
            if (hit < 0)
            {
                return -1;
            }

            var candidate = start + hit;
            if (Matches(data[candidate..]))
            {
                return candidate;
            }

            start = candidate + 1;
        }

        return -1;
    }
}

/// <summary>Sucht AOB-Signaturen in Modulen oder im gesamten lesbaren Speicher.</summary>
public static class PatternScanner
{
    /// <summary>Größe der gelesenen Blöcke; Blöcke überlappen um Pattern-Länge - 1.</summary>
    public const int ChunkSize = 1 << 20;

    /// <param name="module">Nur dieses Modul durchsuchen; <c>null</c> = alle lesbaren Regionen.</param>
    public static ulong? FindFirst(IMemoryProvider memory, BytePattern pattern, MemoryModule? module)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(pattern);

        var ranges = module is null
            ? memory.GetReadableRegions().Select(r => (r.BaseAddress, r.EndAddress))
            : ClipToModule(memory.GetReadableRegions(), module);

        foreach (var (start, end) in ranges)
        {
            var hit = ScanRange(memory, pattern, start, end);
            if (hit is not null)
            {
                return hit;
            }
        }

        return null;
    }

    /// <summary>
    /// Berechnet das Ziel einer RIP-relativen Instruktion (z. B. <c>mov rax, [rip+disp32]</c>):
    /// Ziel = Instruktionsadresse + Instruktionslänge + disp32.
    /// </summary>
    public static ulong ResolveRipRelative(IMemoryProvider memory, ulong instructionAddress, int operandOffset, int instructionLength)
    {
        var displacement = memory.Read<int>(instructionAddress + (ulong)operandOffset);
        return unchecked(instructionAddress + (ulong)instructionLength + (ulong)(long)displacement);
    }

    private static IEnumerable<(ulong Start, ulong End)> ClipToModule(IReadOnlyList<MemoryRegion> regions, MemoryModule module)
    {
        foreach (var region in regions)
        {
            var start = Math.Max(region.BaseAddress, module.BaseAddress);
            var end = Math.Min(region.EndAddress, module.EndAddress);
            if (start < end)
            {
                yield return (start, end);
            }
        }
    }

    private static ulong? ScanRange(IMemoryProvider memory, BytePattern pattern, ulong start, ulong end)
    {
        var overlap = pattern.Length - 1;
        var buffer = new byte[ChunkSize + overlap];
        for (var chunkStart = start; chunkStart < end; chunkStart += ChunkSize)
        {
            var length = (int)Math.Min((ulong)buffer.Length, end - chunkStart);
            if (length < pattern.Length || !memory.TryRead(chunkStart, buffer.AsSpan(0, length)))
            {
                continue;
            }

            var index = pattern.IndexIn(buffer.AsSpan(0, length));
            if (index >= 0)
            {
                return chunkStart + (ulong)index;
            }
        }

        return null;
    }
}
