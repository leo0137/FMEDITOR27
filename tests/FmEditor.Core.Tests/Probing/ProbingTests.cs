using System.Text;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Probing;

namespace FmEditor.Core.Tests.Probing;

public class ProbingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void FindAll_finds_every_hit_including_across_chunk_borders()
    {
        var data = new byte[MemorySearch.ChunkSize + 64];
        var needle = "FMEDITOR"u8.ToArray();
        needle.CopyTo(data, 10);
        needle.CopyTo(data, MemorySearch.ChunkSize - 3); // überspannt die Blockgrenze
        using var memory = new MockMemoryProvider();
        memory.MapRegion(0x100000, data);

        var hits = MemorySearch.FindAll(memory, needle, cancellationToken: Ct).ToList();

        Assert.Equal([0x100000UL + 10, 0x100000UL + MemorySearch.ChunkSize - 3], hits);
    }

    [Fact]
    public void FindPointersTo_only_returns_aligned_hits()
    {
        var data = new byte[64];
        BitConverter.GetBytes(0x1122334455667788UL).CopyTo(data, 8);
        BitConverter.GetBytes(0x1122334455667788UL).CopyTo(data, 20); // nicht ausgerichtet
        using var memory = new MockMemoryProvider();
        memory.MapRegion(0x1000, data);

        Assert.Equal([0x1008UL], MemorySearch.FindPointersTo(memory, 0x1122334455667788UL, Ct).ToList());
    }

    [Fact]
    public void FindPointersToAny_finds_all_targets_in_one_pass()
    {
        var data = new byte[64];
        BitConverter.GetBytes(0xAAAAUL).CopyTo(data, 0);
        BitConverter.GetBytes(0xBBBBUL).CopyTo(data, 24);
        BitConverter.GetBytes(0xCCCCUL).CopyTo(data, 40);
        using var memory = new MockMemoryProvider();
        memory.MapRegion(0x1000, data);

        var hits = MemorySearch.FindPointersToAny(memory, new HashSet<ulong> { 0xAAAA, 0xBBBB }, Ct).ToList();

        Assert.Equal([(0x1000UL, 0xAAAAUL), (0x1018UL, 0xBBBBUL)], hits);
    }

    [Fact]
    public void FindText_recognises_il2cpp_string_objects_in_the_mock_world()
    {
        using var world = new TestWorld();

        var hit = MemorySearch.FindText(world.Memory, "Brenner", utf8: false, cancellationToken: Ct).First();

        Assert.Equal("utf16", hit.Encoding);
        Assert.Equal(world.Memory.ReadPointer(world.Jonas.FieldAddress("lastName")), hit.StringObject);
    }

    [Fact]
    public void ObjectLocator_finds_the_player_struct_from_first_and_last_name()
    {
        using var world = new TestWorld();

        var best = ObjectLocator.FindObjectsReferencing(world.Memory, "Jonas", "Brenner", cancellationToken: Ct)[0];

        Assert.Equal(world.Jonas.FieldAddress("firstName"), best.FirstField);
        Assert.Equal(world.Jonas.FieldAddress("lastName"), best.SecondField);
        Assert.Equal(8, best.Distance);
    }

    [Fact]
    public void Inspector_resolves_string_pointers()
    {
        using var world = new TestWorld();

        var lines = MemoryInspector.Inspect(world.Memory, world.Jonas.Address, 0x30);

        Assert.Contains(lines, l => l.PointsTo is { } p && p.EndsWith("\"Jonas\"", StringComparison.Ordinal));
        Assert.Contains("+0x018", lines[3].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FindText_recognises_fm27_length_prefixed_utf8()
    {
        var data = new byte[64];
        BitConverter.GetBytes(9).CopyTo(data, 12);
        Encoding.UTF8.GetBytes("Thielmann").CopyTo(data, 16);
        using var memory = new MockMemoryProvider();
        memory.MapRegion(0x1000, data);

        var hit = Assert.Single(MemorySearch.FindText(memory, "Thielmann", utf16: false, cancellationToken: Ct));

        Assert.Equal(0x100CUL, hit.StringObject);
    }

    [Fact]
    public void FileMemoryProvider_maps_a_file_read_only()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fmeditor-test-{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("xxxxMüller\0yyyy"));
        try
        {
            using var file = new FileMemoryProvider(path);

            var hit = Assert.Single(MemorySearch.FindText(file, "Müller", utf16: false, cancellationToken: Ct));
            Assert.Equal(4, file.ToFileOffset(hit.Address));
            Assert.False(file.TryRead(file.BaseAddress + 10, new byte[10]));
            Assert.False(file.TryWrite(file.BaseAddress, new byte[1]));
            Assert.Equal("Müller", file.ReadString(file.BaseAddress + 4, StringEncoding.Utf8Inline, 32));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
