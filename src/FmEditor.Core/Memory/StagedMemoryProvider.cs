namespace FmEditor.Core.Memory;

/// <summary>
/// Sammelt Schreibzugriffe, statt sie sofort an die Quelle zu geben ("Speichern"-Modell): Lesen liefert die
/// gesammelten Werte über den echten Speicher gelegt, <see cref="Save"/> schreibt alles auf einmal ins Spiel,
/// <see cref="Discard"/> verwirft die gesammelten Änderungen. <see cref="Dispose"/> schließt die Quelle nicht.
/// </summary>
public sealed class StagedMemoryProvider(IMemoryProvider inner) : IMemoryProvider
{
    private readonly IMemoryProvider _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly SortedDictionary<ulong, byte> _pending = [];

    public string DisplayName => _inner.DisplayName;
    public bool CanWrite => _inner.CanWrite;
    public IMemoryProvider Inner => _inner;

    /// <summary>Wird ausgelöst, wenn sich die gesammelten Änderungen ändern (Schreiben, Speichern, Verwerfen).</summary>
    public event EventHandler? PendingChanged;

    /// <summary>Anzahl zusammenhängender geänderter Bereiche (≈ geänderte Werte), die noch nicht gespeichert sind.</summary>
    public int PendingCount => Runs().Count();

    public bool HasPending => _pending.Count > 0;

    /// <summary>Startadressen der vorgemerkten Bereiche (z. B. um betroffene Spieler neu zu lesen).</summary>
    public IReadOnlyList<ulong> PendingAddresses => [.. Runs().Select(r => r.Start)];

    public bool TryRead(ulong address, Span<byte> buffer)
    {
        if (!_inner.TryRead(address, buffer))
        {
            return false;
        }

        if (_pending.Count > 0 && !buffer.IsEmpty)
        {
            var end = address + (ulong)buffer.Length;
            foreach (var (at, value) in _pending)
            {
                if (at >= end)
                {
                    break;
                }

                if (at >= address)
                {
                    buffer[(int)(at - address)] = value;
                }
            }
        }

        return true;
    }

    /// <summary>Merkt die Bytes vor. Ist ein Byte wieder gleich dem Spielspeicher, verschwindet es aus der Liste.</summary>
    public bool TryWrite(ulong address, ReadOnlySpan<byte> data)
    {
        if (!_inner.CanWrite)
        {
            return false;
        }

        var current = new byte[data.Length];
        if (!_inner.TryRead(address, current))
        {
            return false;
        }

        for (var i = 0; i < data.Length; i++)
        {
            var at = address + (ulong)i;
            if (data[i] == current[i])
            {
                _pending.Remove(at);
            }
            else
            {
                _pending[at] = data[i];
            }
        }

        PendingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Schreibt alle gesammelten Änderungen ins Spiel und prüft sie per Rücklesen.</summary>
    /// <returns>Anzahl geschriebener Bereiche. Bereiche, die nicht geschrieben werden konnten, bleiben vorgemerkt.</returns>
    public SaveResult Save()
    {
        int written = 0, failed = 0;
        foreach (var (start, bytes) in Runs().ToList())
        {
            var check = new byte[bytes.Length];
            if (_inner.TryWrite(start, bytes) && _inner.TryRead(start, check) && check.AsSpan().SequenceEqual(bytes))
            {
                for (var i = 0; i < bytes.Length; i++)
                {
                    _pending.Remove(start + (ulong)i);
                }

                written++;
            }
            else
            {
                failed++;
            }
        }

        PendingChanged?.Invoke(this, EventArgs.Empty);
        return new SaveResult(written, failed);
    }

    public void Discard()
    {
        _pending.Clear();
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    public MemoryModule? FindModule(string moduleName) => _inner.FindModule(moduleName);

    public IReadOnlyList<MemoryRegion> GetReadableRegions() => _inner.GetReadableRegions();

    public void Dispose()
    {
        // Die Quelle gehört dem Aufrufer.
    }

    private IEnumerable<(ulong Start, byte[] Bytes)> Runs()
    {
        ulong start = 0, last = 0;
        var bytes = new List<byte>();
        foreach (var (at, value) in _pending)
        {
            if (bytes.Count > 0 && at != last + 1)
            {
                yield return (start, bytes.ToArray());
                bytes.Clear();
            }

            if (bytes.Count == 0)
            {
                start = at;
            }

            bytes.Add(value);
            last = at;
        }

        if (bytes.Count > 0)
        {
            yield return (start, bytes.ToArray());
        }
    }
}

/// <param name="Written">Erfolgreich ins Spiel geschriebene Bereiche.</param>
/// <param name="Failed">Bereiche, die nicht geschrieben werden konnten (bleiben vorgemerkt).</param>
public sealed record SaveResult(int Written, int Failed);
