using System.IO.MemoryMappedFiles;

namespace FmEditor.Core.Memory;

/// <summary>
/// Blendet eine Datei (z. B. einen entpackten Spielstand oder einen Speicher-Dump) schreibgeschützt als Adressraum ein.
/// Datei-Offset 0 liegt bei <see cref="BaseAddress"/>, damit Adresse 0 weiter "Nullpointer" bedeutet.
/// </summary>
public sealed class FileMemoryProvider : IMemoryProvider
{
    public const ulong DefaultBaseAddress = 0x1_0000_0000;

    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;

    public FileMemoryProvider(string path, ulong baseAddress = DefaultBaseAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException($"Datei '{path}' nicht gefunden.", path);
        }

        if (info.Length == 0)
        {
            throw new IOException($"Datei '{path}' ist leer.");
        }

        Length = info.Length;
        BaseAddress = baseAddress;
        DisplayName = $"Datei: {info.Name}";
        _file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, mapName: null, capacity: 0, MemoryMappedFileAccess.Read);
        _view = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
    }

    public string DisplayName { get; }
    public bool CanWrite => false;
    public ulong BaseAddress { get; }
    public long Length { get; }

    /// <summary>Datei-Offset einer Adresse (für Ausgaben).</summary>
    public long ToFileOffset(ulong address) => (long)(address - BaseAddress);

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        if (address < BaseAddress || (ulong)buffer.Length > (ulong)Length || address - BaseAddress > (ulong)Length - (ulong)buffer.Length)
        {
            return false;
        }

        var position = (ulong)(address - BaseAddress) + (ulong)_view.PointerOffset;
        _view.SafeMemoryMappedViewHandle.ReadSpan(position, buffer);
        return true;
    }

    public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => false;

    public MemoryModule? FindModule(string moduleName) => null;

    public IReadOnlyList<MemoryRegion> GetReadableRegions() => [new MemoryRegion(BaseAddress, (ulong)Length, IsWritable: false)];

    public void Dispose()
    {
        _view.Dispose();
        _file.Dispose();
    }
}
