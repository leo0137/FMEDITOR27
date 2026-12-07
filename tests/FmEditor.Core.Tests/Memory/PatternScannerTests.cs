using FmEditor.Core.Memory;
using FmEditor.Core.Mock;

namespace FmEditor.Core.Tests.Memory;

public class PatternScannerTests
{
    [Fact]
    public void Parse_reads_hex_bytes_and_wildcards()
    {
        var pattern = BytePattern.Parse("48 8B ?? 05 ?");

        Assert.Equal(5, pattern.Length);
        Assert.True(pattern.Matches([0x48, 0x8B, 0xFF, 0x05, 0x00]));
        Assert.False(pattern.Matches([0x48, 0x8C, 0xFF, 0x05, 0x00]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("48 ZZ")]
    [InlineData("?? ??")]
    [InlineData("488")]
    public void Parse_rejects_invalid_patterns(string text)
    {
        Assert.Throws<FormatException>(() => BytePattern.Parse(text));
    }

    [Fact]
    public void FindFirst_finds_pattern_inside_module()
    {
        var image = new byte[0x100];
        byte[] code = [0x48, 0x8B, 0x05, 0x11, 0x22, 0x33, 0x44];
        code.CopyTo(image, 0x40);
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x400000, image);

        var match = PatternScanner.FindFirst(mem, BytePattern.Parse("48 8B 05 ?? ?? ?? ??"), mem.FindModule("fm.exe"));

        Assert.Equal(0x400040UL, match);
    }

    [Fact]
    public void FindFirst_returns_null_when_pattern_is_absent()
    {
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x400000, new byte[0x100]);

        Assert.Null(PatternScanner.FindFirst(mem, BytePattern.Parse("DE AD BE EF"), mem.FindModule("fm.exe")));
    }

    [Fact]
    public void FindFirst_finds_pattern_spanning_a_chunk_boundary()
    {
        var image = new byte[PatternScanner.ChunkSize * 2];
        int at = PatternScanner.ChunkSize - 2;
        byte[] code = [0xDE, 0xAD, 0xBE, 0xEF];
        code.CopyTo(image, at);
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x400000, image);

        var match = PatternScanner.FindFirst(mem, BytePattern.Parse("DE AD BE EF"), mem.FindModule("fm.exe"));

        Assert.Equal(0x400000UL + (ulong)at, match);
    }

    [Fact]
    public void FindFirst_without_module_scans_all_regions()
    {
        using var mem = new MockMemoryProvider();
        mem.MapRegion(0x1000, new byte[0x10]);
        var heap = new byte[0x10];
        heap[3] = 0xCA;
        heap[4] = 0xFE;
        mem.MapRegion(0x9000, heap);

        Assert.Equal(0x9003UL, PatternScanner.FindFirst(mem, BytePattern.Parse("CA FE"), module: null));
    }

    [Fact]
    public void ResolveRipRelative_computes_target_from_displacement()
    {
        // mov rax, [rip+0x100] @0x400040, Länge 7 -> Ziel = 0x400047 + 0x100
        var image = new byte[0x100];
        byte[] code = [0x48, 0x8B, 0x05, 0x00, 0x01, 0x00, 0x00];
        code.CopyTo(image, 0x40);
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x400000, image);

        var target = PatternScanner.ResolveRipRelative(mem, 0x400040, operandOffset: 3, instructionLength: 7);

        Assert.Equal(0x400147UL, target);
    }

    [Fact]
    public void ResolveRipRelative_handles_negative_displacement()
    {
        var image = new byte[0x100];
        byte[] code = [0x48, 0x8B, 0x05, 0xF0, 0xFF, 0xFF, 0xFF]; // -0x10
        code.CopyTo(image, 0x40);
        using var mem = new MockMemoryProvider();
        mem.AddModule("fm.exe", 0x400000, image);

        Assert.Equal(0x400037UL, PatternScanner.ResolveRipRelative(mem, 0x400040, 3, 7));
    }
}
