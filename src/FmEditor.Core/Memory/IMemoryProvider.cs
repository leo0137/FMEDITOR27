namespace FmEditor.Core.Memory;

/// <summary>
/// Abstraktion über den Adressraum eines (echten oder simulierten) FM-Prozesses.
/// Adressen sind immer 64-bit (FM läuft nur noch als x64-Prozess).
/// </summary>
public interface IMemoryProvider : IDisposable
{
    /// <summary>Lesbarer Name der Quelle, z. B. "fm.exe (PID 4711)" oder "Mock: mock_world.json".</summary>
    string DisplayName { get; }

    /// <summary>True, wenn Schreibzugriffe grundsätzlich möglich sind (Live: Prozess mit Schreibrechten geöffnet).</summary>
    bool CanWrite { get; }

    /// <summary>Liest exakt <c>buffer.Length</c> Bytes. Liefert false, wenn der Bereich nicht (vollständig) lesbar ist.</summary>
    bool TryRead(ulong address, Span<byte> buffer);

    /// <summary>Schreibt exakt <c>data.Length</c> Bytes. Liefert false, wenn der Bereich nicht beschreibbar ist.</summary>
    bool TryWrite(ulong address, ReadOnlySpan<byte> data);

    /// <summary>Sucht ein geladenes Modul (EXE/DLL) per Name, Groß-/Kleinschreibung egal.</summary>
    MemoryModule? FindModule(string moduleName);

    /// <summary>Alle aktuell lesbaren, committeten Speicherbereiche (für AOB-Scans).</summary>
    IReadOnlyList<MemoryRegion> GetReadableRegions();
}

/// <summary>Ein geladenes Modul (EXE oder DLL) im Zielprozess.</summary>
public sealed record MemoryModule(string Name, ulong BaseAddress, ulong Size)
{
    public ulong EndAddress => BaseAddress + Size;

    public bool Contains(ulong address) => address >= BaseAddress && address < EndAddress;
}

/// <summary>Ein zusammenhängender, lesbarer Speicherbereich.</summary>
public sealed record MemoryRegion(ulong BaseAddress, ulong Size, bool IsWritable)
{
    public ulong EndAddress => BaseAddress + Size;
}

/// <summary>Wird geworfen, wenn eine Adresse nicht gelesen werden kann.</summary>
public sealed class MemoryAccessException(ulong address, int length, string operation)
    : Exception($"{operation} von {length} Byte(s) an 0x{address:X} fehlgeschlagen.")
{
    public ulong Address { get; } = address;
    public int Length { get; } = length;
}
