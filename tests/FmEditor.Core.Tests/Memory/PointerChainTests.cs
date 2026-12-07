using FmEditor.Core.Memory;
using FmEditor.Core.Mock;

namespace FmEditor.Core.Tests.Memory;

public class PointerChainTests
{
    [Fact]
    public void Resolve_follows_offsets_like_cheat_engine()
    {
        // [[base] + 0x10] + 0x20  ->  Adresse 0x3020
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[8]);
        mem.MapRegion(0x2000, new byte[0x20]);
        mem.Write<ulong>(0x1000, 0x2000);
        mem.Write<ulong>(0x2010, 0x3000);

        var address = PointerChain.Resolve(mem, 0x1000, [0x10, 0x20]);

        Assert.Equal(0x3020UL, address);
    }

    [Fact]
    public void Resolve_with_no_offsets_returns_base()
    {
        using var mem = new MockMemoryProvider();

        Assert.Equal(0x1234UL, PointerChain.Resolve(mem, 0x1234, []));
    }

    [Fact]
    public void Resolve_reports_the_failing_level_on_null_pointer()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[8]);
        mem.MapRegion(0x2000, new byte[0x20]);
        mem.Write<ulong>(0x1000, 0x2000);
        // 0x2010 bleibt 0 -> Nullpointer auf Ebene 2

        var ex = Assert.Throws<PointerChainException>(() => PointerChain.Resolve(mem, 0x1000, [0x10, 0x20]));

        Assert.Equal(2, ex.Level);
    }

    [Fact]
    public void Resolve_supports_negative_offsets()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[8]);
        mem.Write<ulong>(0x1000, 0x2000);

        Assert.Equal(0x1FF8UL, PointerChain.Resolve(mem, 0x1000, [-8]));
    }
}
