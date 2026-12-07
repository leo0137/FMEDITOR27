using FmEditor.Core.Memory;

namespace FmEditor.Core.Mock;

/// <summary>Simulierter Adressraum aus Byte-Arrays – für Tests und Entwicklung ohne laufendes FM.</summary>
public sealed class MockMemoryProvider(string displayName = "Mock", bool canWrite = true) : IMemoryProvider
{
    private sealed record Region(ulong BaseAddress, byte[] Data, bool Writable)
    {
        public ulong EndAddress => BaseAddress + (ulong)Data.Length;
    }

    private readonly List<Region> _regions = [];
    private readonly Dictionary<string, MemoryModule> _modules = new(StringComparer.OrdinalIgnoreCase);

    public string DisplayName { get; } = displayName;
    public bool CanWrite { get; } = canWrite;

    /// <summary>Blendet <paramref name="data"/> ab <paramref name="baseAddress"/> in den Adressraum ein (ohne Kopie).</summary>
    public void MapRegion(ulong baseAddress, byte[] data, bool writable = true)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            throw new ArgumentException("Region darf nicht leer sein.", nameof(data));
        }

        var candidate = new Region(baseAddress, data, writable);
        if (_regions.Any(r => r.BaseAddress < candidate.EndAddress && candidate.BaseAddress < r.EndAddress))
        {
            throw new ArgumentException($"Region 0x{baseAddress:X} (+{data.Length}) überlappt eine bestehende Region.", nameof(baseAddress));
        }

        _regions.Add(candidate);
        _regions.Sort((a, b) => a.BaseAddress.CompareTo(b.BaseAddress));
    }

    /// <summary>Registriert ein Modul und blendet sein Image als (schreibgeschützten) Speicher ein.</summary>
    public void AddModule(string name, ulong baseAddress, byte[] image)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        MapRegion(baseAddress, image, writable: false);
        _modules[name] = new MemoryModule(name, baseAddress, (ulong)image.Length);
    }

    /// <summary>Registriert ein Modul ohne Speicher einzublenden (Teile können per <see cref="MapRegion"/> folgen).</summary>
    public void RegisterModule(string name, ulong baseAddress, ulong size)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _modules[name] = new MemoryModule(name, baseAddress, size);
    }

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        var region = FindRegion(address, buffer.Length);
        if (region is null)
        {
            return false;
        }

        region.Data.AsSpan(checked((int)(address - region.BaseAddress)), buffer.Length).CopyTo(buffer);
        return true;
    }

    public bool TryWrite(ulong address, ReadOnlySpan<byte> data)
    {
        var region = FindRegion(address, data.Length);
        if (!CanWrite || region is null || !region.Writable)
        {
            return false;
        }

        data.CopyTo(region.Data.AsSpan(checked((int)(address - region.BaseAddress))));
        return true;
    }

    public MemoryModule? FindModule(string moduleName) => _modules.GetValueOrDefault(moduleName);

    public IReadOnlyList<MemoryRegion> GetReadableRegions() =>
        _regions.Select(r => new MemoryRegion(r.BaseAddress, (ulong)r.Data.Length, r.Writable)).ToList();

    public void Dispose()
    {
    }

    private Region? FindRegion(ulong address, int length)
    {
        foreach (var region in _regions)
        {
            if (address >= region.BaseAddress && address < region.EndAddress)
            {
                return (ulong)length <= region.EndAddress - address ? region : null;
            }
        }

        return null;
    }
}
