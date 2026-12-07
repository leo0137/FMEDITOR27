namespace FmEditor.Core.Memory;

/// <summary>
/// Lese-Cache über einem <see cref="IMemoryProvider"/>: liest ganze 4-KB-Seiten und bedient weitere Zugriffe
/// auf dieselbe Seite aus dem Cache. Für Massen-Lesevorgänge (alle Spieler laden) – aus zehntausenden
/// einzelnen <c>ReadProcessMemory</c>-Aufrufen werden wenige Seitenzugriffe.
/// </summary>
/// <remarks>
/// Der Cache ist eine Momentaufnahme: für eine Ladeoperation anlegen und danach verwerfen.
/// Schreibzugriffe gehen direkt an die Quelle und verwerfen die betroffenen Seiten.
/// <see cref="Dispose"/> schließt die Quelle nicht. Nicht threadsicher.
/// </remarks>
public sealed class PageCachedMemoryProvider(IMemoryProvider inner, int maxPages = 16_384) : IMemoryProvider
{
    public const int PageSize = 0x1000;
    private const ulong PageMask = PageSize - 1;

    private readonly IMemoryProvider _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly Dictionary<ulong, byte[]?> _pages = []; // null = Seite nicht als Ganzes lesbar

    public string DisplayName => _inner.DisplayName;
    public bool CanWrite => _inner.CanWrite;

    /// <summary>Zugriffe, die vollständig aus dem Cache bedient wurden.</summary>
    public long Hits { get; private set; }

    /// <summary>Seiten, die von der Quelle gelesen werden mussten.</summary>
    public long PageReads { get; private set; }

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return true;
        }

        var end = address + (ulong)buffer.Length;
        if (end < address)
        {
            return false;
        }

        var missed = false;
        var offset = 0;
        for (var page = address & ~PageMask; page < end; page += PageSize)
        {
            var data = GetPage(page, ref missed);
            if (data is null)
            {
                // Seite liegt am Rand einer Region oder ist teilweise geschützt: direkt lesen.
                return _inner.TryRead(address, buffer);
            }

            var from = (int)(Math.Max(address, page) - page);
            var to = (int)(Math.Min(end, page + PageSize) - page);
            data.AsSpan(from, to - from).CopyTo(buffer[offset..]);
            offset += to - from;
        }

        if (!missed)
        {
            Hits++;
        }

        return true;
    }

    public bool TryWrite(ulong address, ReadOnlySpan<byte> data)
    {
        var ok = _inner.TryWrite(address, data);
        if (!data.IsEmpty)
        {
            for (var page = address & ~PageMask; page < address + (ulong)data.Length; page += PageSize)
            {
                _pages.Remove(page);
            }
        }

        return ok;
    }

    /// <summary>Verwirft alle gecachten Seiten (nächster Zugriff liest frisch).</summary>
    public void Invalidate() => _pages.Clear();

    public MemoryModule? FindModule(string moduleName) => _inner.FindModule(moduleName);

    public IReadOnlyList<MemoryRegion> GetReadableRegions() => _inner.GetReadableRegions();

    public void Dispose() => _pages.Clear();

    private byte[]? GetPage(ulong page, ref bool missed)
    {
        if (_pages.TryGetValue(page, out var cached))
        {
            return cached;
        }

        missed = true;
        if (_pages.Count >= maxPages)
        {
            _pages.Clear();
        }

        var data = new byte[PageSize];
        PageReads++;
        var result = page != 0 && _inner.TryRead(page, data) ? data : null;
        _pages[page] = result;
        return result;
    }
}
