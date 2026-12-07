using System.Text;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Structs;

public class GameMemoryTests
{
    private const ulong ModuleBase = 0x7FF600000000;
    private const ulong Heap = 0x20000000;

    /// <summary>Modul mit Root-Slot @+0x100 -> Liste @Heap; Liste: items-Pointer @+0x10, count @+0x18.</summary>
    private static MockMemoryProvider PointerListWith(params ulong[] elementAddresses)
    {
        var image = new byte[0x1000];
        BitConverter.GetBytes(Heap).CopyTo(image, 0x100); // Root-Slot (Modul-Image ist schreibgeschützt)
        var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", ModuleBase, image);
        mem.MapRegion(Heap, new byte[0x10000]);

        const ulong array = Heap + 0x100;
        mem.Write(Heap + 0x10, array);
        mem.Write(Heap + 0x18, elementAddresses.Length);
        for (var i = 0; i < elementAddresses.Length; i++)
        {
            mem.Write(array + 0x20 + (ulong)(i * 8), elementAddresses[i]);
        }

        return mem;
    }

    [Fact]
    public void ResolveRoot_uses_module_base_plus_offset_and_pointer_chain()
    {
        using var mem = PointerListWith();
        var game = new GameMemory(mem, TestConfigs.Small());

        Assert.Equal(Heap, game.ResolveRoot("things"));
    }

    [Fact]
    public void ResolveRoot_throws_when_module_is_missing()
    {
        using var mem = new MockMemoryProvider();
        var game = new GameMemory(mem, TestConfigs.Small());

        var ex = Assert.Throws<GameMemoryException>(() => game.ResolveRoot("things"));
        Assert.Contains("fm.exe", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveRoot_supports_rip_relative_patterns()
    {
        // Code @+0x40: mov rax,[rip+disp] mit Ziel = Slot @+0x200, Slot zeigt auf Heap.
        var image = new byte[0x1000];
        byte[] code = [0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x85, 0xC0];
        BitConverter.GetBytes(0x200 - (0x40 + 7)).CopyTo(code, 3);
        code.CopyTo(image, 0x40);
        BitConverter.GetBytes(Heap).CopyTo(image, 0x200);
        using var mem = new MockMemoryProvider();
        mem.AddModule("GameAssembly.dll", ModuleBase, image);
        var config = TestConfigs.Small("""
            { "pattern": { "module": "GameAssembly.dll", "signature": "48 8B 05 ?? ?? ?? ?? 48 85 C0",
                           "resolve": "ripRelative", "operandOffset": 3, "instructionLength": 7 },
              "offsets": ["0x0"] }
            """);

        Assert.Equal(Heap, new GameMemory(mem, config).ResolveRoot("things"));
    }

    [Fact]
    public void ResolveRoot_throws_when_pattern_is_not_found()
    {
        using var mem = new MockMemoryProvider();
        mem.AddModule("GameAssembly.dll", ModuleBase, new byte[0x100]);
        var config = TestConfigs.Small("""{ "pattern": { "module": "GameAssembly.dll", "signature": "DE AD BE EF" } }""");

        var ex = Assert.Throws<GameMemoryException>(() => new GameMemory(mem, config).ResolveRoot("things"));
        Assert.Contains("DE AD BE EF", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadCollection_returns_views_for_pointer_elements_and_skips_null_entries()
    {
        using var mem = PointerListWith(Heap + 0x1000, 0, Heap + 0x2000);
        var game = new GameMemory(mem, TestConfigs.Small());

        var items = game.ReadCollection("things");

        Assert.Equal([Heap + 0x1000, Heap + 0x2000], items.Select(v => v.Address));
        Assert.All(items, v => Assert.Equal("Thing", v.Layout.Name));
    }

    [Fact]
    public void ReadCollection_supports_inline_elements_without_items_pointer()
    {
        using var mem = PointerListWith();
        mem.Write(Heap + 0x18, 3);
        var game = new GameMemory(mem, TestConfigs.Small(elements: "inline", itemsPointerOffset: null));

        var items = game.ReadCollection("things");

        Assert.Equal([Heap + 0x20, Heap + 0x40, Heap + 0x60], items.Select(v => v.Address));
    }

    [Fact]
    public void ReadCollection_rejects_implausible_count()
    {
        using var mem = PointerListWith();
        mem.Write(Heap + 0x18, 5000); // maxCount = 1000

        var ex = Assert.Throws<GameMemoryException>(() => new GameMemory(mem, TestConfigs.Small()).ReadCollection("things"));
        Assert.Contains("5000", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StructView_reads_typed_fields()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(Heap, new byte[0x100]);
        const ulong thing = Heap;
        const ulong owner = Heap + 0x40;
        const ulong ownerName = Heap + 0x80;
        mem.Write<sbyte>(thing + 0x00, -7);
        mem.Write<ushort>(thing + 0x02, 65000);
        mem.Write(thing + 0x04, 123456);
        mem.Write<byte>(thing + 0x08, 1);
        mem.Write(thing + 0x0C, 0.5f);
        mem.Write<ushort>(thing + 0x10, 0);
        mem.Write<ushort>(thing + 0x12, 2004);
        mem.Write(thing + 0x18, owner);
        mem.Write(owner, ownerName);
        mem.TryWrite(ownerName, Encoding.UTF8.GetBytes("FC Beispiel\0"));
        var game = new GameMemory(mem, TestConfigs.Small());

        var view = game.View("Thing", thing);

        Assert.Equal(-7, view.ReadInteger("i8"));
        Assert.Equal(65000, view.ReadInteger("u16"));
        Assert.Equal(123456, view.ReadInteger("i32"));
        Assert.Equal(1, view.ReadInteger("flag"));
        Assert.Equal(0.5, view.ReadNumber("ratio"));
        Assert.Equal(new DateOnly(2004, 1, 1), view.ReadDate("born"));
        Assert.Equal("FC Beispiel", view.ReadReference("owner")!.ReadString("name"));
    }

    [Fact]
    public void StructView_ReadReference_returns_null_for_null_pointer()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(Heap, new byte[0x40]);

        Assert.Null(new GameMemory(mem, TestConfigs.Small()).View("Thing", Heap).ReadReference("owner"));
    }

    [Fact]
    public void StructView_reports_unknown_field_by_name()
    {
        using var mem = new MockMemoryProvider();

        var view = new GameMemory(mem, TestConfigs.Small()).View("Thing", Heap);

        var ex = Assert.Throws<KeyNotFoundException>(() => view.ReadInteger("nope"));
        Assert.Contains("Thing.nope", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StructView_rejects_reading_a_string_field_as_integer()
    {
        using var mem = new MockMemoryProvider();

        var view = new GameMemory(mem, TestConfigs.Small()).View("Owner", Heap);

        Assert.Throws<InvalidOperationException>(() => view.ReadInteger("name"));
    }
}
