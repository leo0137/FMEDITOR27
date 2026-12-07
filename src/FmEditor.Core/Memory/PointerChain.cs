namespace FmEditor.Core.Memory;

/// <summary>
/// Löst Multi-Level-Pointer mit Cheat-Engine-Semantik auf:
/// <c>addr = base; für jeden Offset: addr = *(addr) + offset</c>. Die letzte Adresse wird nicht dereferenziert.
/// </summary>
public static class PointerChain
{
    public static ulong Resolve(IMemoryProvider memory, ulong baseAddress, IReadOnlyList<long> offsets)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(offsets);

        var address = baseAddress;
        for (var i = 0; i < offsets.Count; i++)
        {
            var level = i + 1;
            if (!memory.TryRead(address, out ulong pointer))
            {
                throw new PointerChainException($"Ebene {level}: Adresse 0x{address:X} nicht lesbar.", level);
            }

            if (pointer == 0)
            {
                throw new PointerChainException($"Ebene {level}: Nullpointer an 0x{address:X}.", level);
            }

            address = unchecked(pointer + (ulong)offsets[i]);
        }

        return address;
    }

    private static bool TryRead(this IMemoryProvider memory, ulong address, out ulong value)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        var ok = memory.TryRead(address, buffer);
        value = ok ? BitConverter.ToUInt64(buffer) : 0;
        return ok;
    }
}

/// <summary>Ein Pointer in der Kette war ungültig. <see cref="Level"/> ist 1-basiert.</summary>
public sealed class PointerChainException(string message, int level) : Exception(message)
{
    public int Level { get; } = level;
}
