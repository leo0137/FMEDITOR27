using System.Buffers.Binary;
using System.Text;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;

namespace FmEditor.Core.Tests.Memory;

public class MemoryReaderTests
{
    private static MockMemoryProvider WithRegion(ulong address, byte[] data)
    {
        var mem = new MockMemoryProvider();
        mem.MapRegion(address, data);
        return mem;
    }

    [Fact]
    public void Read_decodes_little_endian_values()
    {
        var data = new byte[16];
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(0), -150);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 4_000_000_000);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8), 1.5f);
        using var mem = WithRegion(0x1000, data);

        Assert.Equal((short)-150, mem.Read<short>(0x1000));
        Assert.Equal(4_000_000_000u, mem.Read<uint>(0x1004));
        Assert.Equal(1.5f, mem.Read<float>(0x1008));
    }

    [Fact]
    public void Read_throws_MemoryAccessException_for_unmapped_address()
    {
        using var mem = WithRegion(0x1000, new byte[4]);

        var ex = Assert.Throws<MemoryAccessException>(() => mem.Read<int>(0x2000));
        Assert.Equal(0x2000UL, ex.Address);
    }

    [Fact]
    public void Write_encodes_little_endian_values()
    {
        using var mem = WithRegion(0x1000, new byte[8]);

        mem.Write(0x1000, 0x11223344);

        Assert.Equal(0x44, mem.Read<byte>(0x1000));
        Assert.Equal(0x11223344, mem.Read<int>(0x1000));
    }

    [Fact]
    public void ReadString_reads_il2cpp_string_object_through_pointer()
    {
        // Feld @0x1000 zeigt auf String-Objekt @0x2000: [klass 8][monitor 8][len int32][UTF-16 chars]
        var field = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(field, 0x2000);
        var obj = new byte[0x14 + 10];
        BinaryPrimitives.WriteInt32LittleEndian(obj.AsSpan(0x10), 5);
        Encoding.Unicode.GetBytes("Müller").AsSpan(0, 10).CopyTo(obj.AsSpan(0x14));
        using var mem = WithRegion(0x1000, field);
        mem.MapRegion(0x2000, obj);

        Assert.Equal("Mülle", mem.ReadString(0x1000, StringEncoding.Il2CppString, maxLength: 64));
    }

    [Fact]
    public void ReadString_returns_null_for_null_pointer()
    {
        using var mem = WithRegion(0x1000, new byte[8]);

        Assert.Null(mem.ReadString(0x1000, StringEncoding.Il2CppString, maxLength: 64));
    }

    [Fact]
    public void ReadString_rejects_il2cpp_length_above_max()
    {
        var field = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(field, 0x2000);
        var obj = new byte[0x40];
        BinaryPrimitives.WriteInt32LittleEndian(obj.AsSpan(0x10), 1_000_000);
        using var mem = WithRegion(0x1000, field);
        mem.MapRegion(0x2000, obj);

        Assert.Throws<MemoryAccessException>(() => mem.ReadString(0x1000, StringEncoding.Il2CppString, maxLength: 64));
    }

    [Fact]
    public void ReadString_reads_inline_null_terminated_utf8()
    {
        var data = new byte[16];
        Encoding.UTF8.GetBytes("Kane").CopyTo(data, 0);
        using var mem = WithRegion(0x1000, data);

        Assert.Equal("Kane", mem.ReadString(0x1000, StringEncoding.Utf8Inline, maxLength: 16));
    }

    [Fact]
    public void ReadString_reads_utf8_through_pointer()
    {
        var field = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(field, 0x2000);
        var text = new byte[32];
        Encoding.UTF8.GetBytes("Großkreutz").CopyTo(text, 0);
        using var mem = WithRegion(0x1000, field);
        mem.MapRegion(0x2000, text);

        Assert.Equal("Großkreutz", mem.ReadString(0x1000, StringEncoding.Utf8Pointer, maxLength: 32));
    }

    [Fact]
    public void ReadString_reads_utf16_through_pointer()
    {
        var field = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(field, 0x2000);
        var text = new byte[32];
        Encoding.Unicode.GetBytes("Özil").CopyTo(text, 0);
        using var mem = WithRegion(0x1000, field);
        mem.MapRegion(0x2000, text);

        Assert.Equal("Özil", mem.ReadString(0x1000, StringEncoding.Utf16Pointer, maxLength: 16));
    }
}
