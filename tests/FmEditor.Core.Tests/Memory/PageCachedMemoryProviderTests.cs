using FmEditor.Core.Memory;
using FmEditor.Core.Mock;

namespace FmEditor.Core.Tests.Memory;

public class PageCachedMemoryProviderTests
{
    private const ulong Base = 0x10000;

    private sealed class CountingProvider(MockMemoryProvider inner) : IMemoryProvider
    {
        public int Reads { get; private set; }
        public string DisplayName => inner.DisplayName;
        public bool CanWrite => inner.CanWrite;
        public bool TryRead(ulong address, Span<byte> buffer)
        {
            Reads++;
            return inner.TryRead(address, buffer);
        }

        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => inner.TryWrite(address, data);
        public MemoryModule? FindModule(string moduleName) => inner.FindModule(moduleName);
        public IReadOnlyList<MemoryRegion> GetReadableRegions() => inner.GetReadableRegions();
        public void Dispose() => inner.Dispose();
    }

    private static (CountingProvider Source, byte[] Data) Source(int pages = 3)
    {
        var data = new byte[pages * PageCachedMemoryProvider.PageSize];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 7);
        }

        var mock = new MockMemoryProvider();
        mock.MapRegion(Base, data);
        return (new CountingProvider(mock), data);
    }

    [Fact]
    public void Repeated_reads_in_one_page_hit_the_source_once()
    {
        var (source, data) = Source();
        using var cache = new PageCachedMemoryProvider(source);

        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(data[i * 8], cache.Read<byte>(Base + (ulong)(i * 8)));
        }

        Assert.Equal(1, source.Reads);
        Assert.Equal(99, cache.Hits);
    }

    [Fact]
    public void Read_across_a_page_boundary_returns_correct_bytes()
    {
        var (source, data) = Source();
        using var cache = new PageCachedMemoryProvider(source);
        var buffer = new byte[16];

        Assert.True(cache.TryRead(Base + 0xFF8, buffer));

        Assert.Equal(data.AsSpan(0xFF8, 16).ToArray(), buffer);
        Assert.Equal(2, source.Reads);
    }

    [Fact]
    public void Unmapped_address_fails_like_the_source()
    {
        var (source, _) = Source();
        using var cache = new PageCachedMemoryProvider(source);

        Assert.False(cache.TryRead(0x900000, new byte[4]));
        Assert.Throws<MemoryAccessException>(() => cache.Read<int>(0x900000));
    }

    [Fact]
    public void Region_smaller_than_a_page_falls_back_to_direct_reads()
    {
        var mock = new MockMemoryProvider();
        mock.MapRegion(Base + 0x100, [1, 2, 3, 4, 5, 6, 7, 8]); // nicht seitenausgerichtet
        using var cache = new PageCachedMemoryProvider(mock);

        Assert.Equal(0x0807060504030201UL, cache.Read<ulong>(Base + 0x100));
    }

    [Fact]
    public void Write_goes_through_and_invalidates_the_page()
    {
        var (source, _) = Source();
        using var cache = new PageCachedMemoryProvider(source);
        _ = cache.Read<int>(Base + 0x20);

        cache.Write(Base + 0x20, 4711);

        Assert.Equal(4711, cache.Read<int>(Base + 0x20));
        Assert.Equal(4711, source.Read<int>(Base + 0x20));
    }

    [Fact]
    public void Dispose_leaves_the_source_open()
    {
        var (source, data) = Source();
        var cache = new PageCachedMemoryProvider(source);
        cache.Dispose();

        Assert.Equal(data[4], source.Read<byte>(Base + 4));
    }
}
