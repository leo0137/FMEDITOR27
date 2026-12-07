using FmEditor.Core.Memory;
using FmEditor.Core.Mock;

namespace FmEditor.Core.Tests.Memory;

public class MockMemoryProviderTests
{
    [Fact]
    public void TryRead_returns_bytes_of_a_mapped_region()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, [1, 2, 3, 4, 5, 6, 7, 8]);

        var buffer = new byte[3];
        Assert.True(mem.TryRead(0x1002, buffer));
        Assert.Equal(new byte[] { 3, 4, 5 }, buffer);
    }

    [Fact]
    public void TryRead_fails_for_unmapped_address()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[16]);

        Assert.False(mem.TryRead(0x5000, new byte[4]));
    }

    [Fact]
    public void TryRead_fails_when_read_runs_past_region_end()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[16]);

        Assert.False(mem.TryRead(0x100E, new byte[4]));
    }

    [Fact]
    public void TryWrite_changes_memory_in_writable_region()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[8]);

        Assert.True(mem.TryWrite(0x1004, [0xAA, 0xBB]));

        var buffer = new byte[8];
        mem.TryRead(0x1000, buffer);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0xAA, 0xBB, 0, 0 }, buffer);
    }

    [Fact]
    public void TryWrite_fails_in_read_only_region()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[8], writable: false);

        Assert.False(mem.TryWrite(0x1000, [1]));
    }

    [Fact]
    public void MapRegion_rejects_overlapping_regions()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[0x100]);

        Assert.Throws<ArgumentException>(() => mem.MapRegion(0x10F0, new byte[0x20]));
    }

    [Fact]
    public void FindModule_is_case_insensitive()
    {
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x7FF600000000, new byte[0x1000]);

        var module = mem.FindModule("FM.EXE");

        Assert.NotNull(module);
        Assert.Equal(0x7FF600000000UL, module.BaseAddress);
        Assert.Equal(0x1000UL, module.Size);
    }

    [Fact]
    public void AddModule_maps_its_bytes_as_readable_memory()
    {
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x7FF600000000, [0x4D, 0x5A]);

        var buffer = new byte[2];
        Assert.True(mem.TryRead(0x7FF600000000, buffer));
        Assert.Equal(new byte[] { 0x4D, 0x5A }, buffer);
    }

    [Fact]
    public void GetReadableRegions_lists_regions_sorted_by_address()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x9000, new byte[16]);
        mem.MapRegion(0x1000, new byte[32], writable: false);

        var regions = mem.GetReadableRegions();

        Assert.Equal(
            [new MemoryRegion(0x1000, 32, false), new MemoryRegion(0x9000, 16, true)],
            regions);
    }
}

public class MockMemoryProviderModuleTests
{
    [Fact]
    public void RegisterModule_makes_module_findable_without_mapping_memory()
    {
        using var mem = new MockMemoryProvider();
        mem.RegisterModule("GameAssembly.dll", 0x7FF800000000, 0x4000000);

        Assert.Equal(new MemoryModule("GameAssembly.dll", 0x7FF800000000, 0x4000000), mem.FindModule("gameassembly.dll"));
        Assert.False(mem.TryRead(0x7FF800000000, new byte[1]));
    }
}

public class MockMemoryProviderWriteAccessTests
{
    [Fact]
    public void Provider_created_without_write_access_refuses_writes()
    {
        using var mem = new MockMemoryProvider("Mock", canWrite: false);
        mem.MapRegion(0x1000, new byte[8]);

        Assert.False(mem.CanWrite);
        Assert.False(mem.TryWrite(0x1000, [1]));
    }
}
