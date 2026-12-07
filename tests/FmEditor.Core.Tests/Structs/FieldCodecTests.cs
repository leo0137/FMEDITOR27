using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Structs;

public class FieldCodecTests
{
    [Theory]
    [InlineData(FieldType.Int8, -5)]
    [InlineData(FieldType.UInt8, 200)]
    [InlineData(FieldType.Int16, -30000)]
    [InlineData(FieldType.UInt16, 60000)]
    [InlineData(FieldType.Int32, -2_000_000_000)]
    [InlineData(FieldType.UInt32, 4_000_000_000)]
    [InlineData(FieldType.Int64, -9_000_000_000_000)]
    [InlineData(FieldType.Bool, 1)]
    public void Integer_values_roundtrip(FieldType type, long value)
    {
        var bytes = FieldCodec.EncodeInteger(type, value);

        Assert.Equal(value, FieldCodec.DecodeInteger(type, bytes));
    }

    [Theory]
    [InlineData(FieldType.UInt8, -1)]
    [InlineData(FieldType.UInt8, 256)]
    [InlineData(FieldType.Int16, 40000)]
    [InlineData(FieldType.UInt32, -1)]
    [InlineData(FieldType.Bool, 2)]
    public void EncodeInteger_rejects_values_outside_the_type_range(FieldType type, long value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FieldCodec.EncodeInteger(type, value));
    }

    [Fact]
    public void Float_roundtrips()
    {
        Assert.Equal(0.75, FieldCodec.DecodeNumber(FieldType.Float, FieldCodec.EncodeNumber(FieldType.Float, 0.75)));
    }

    [Fact]
    public void Date_encodes_day_of_year_and_year()
    {
        var bytes = FieldCodec.EncodeDate(new DateOnly(2005, 2, 1));

        Assert.Equal(new byte[] { 31, 0, 0xD5, 0x07 }, bytes); // Tag 31 (0-basiert), Jahr 2005
        Assert.Equal(new DateOnly(2005, 2, 1), FieldCodec.DecodeDate(bytes));
    }

    [Fact]
    public void DecodeDate_returns_null_for_implausible_values()
    {
        Assert.Null(FieldCodec.DecodeDate([0, 0, 0, 0]));       // Jahr 0
        Assert.Null(FieldCodec.DecodeDate([0x6E, 1, 0xD5, 7])); // Tag 366 in 2005
    }
}
