using System.Buffers.Binary;
using System.Text;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Players;

public class PlayerParserTests
{
    private const ulong Heap = 0x30000000;
    private static readonly OffsetConfig Config = TestConfigs.Shipped;

    /// <summary>Baut per Hand einen Spieler gemäß dem ausgelieferten Layout (unabhängig vom MockWorldBuilder).</summary>
    private sealed class HandBuiltPlayer : IDisposable
    {
        private ulong _next = Heap + 0x1000;
        public MockMemoryProvider Memory { get; } = new();
        public ulong PlayerAddress => Heap;

        public HandBuiltPlayer() => Memory.MapRegion(Heap, new byte[0x10000]);

        public void Set<T>(string field, T value) where T : unmanaged =>
            Memory.Write(Heap + (ulong)Config.Structs["Player"].Fields[field].Offset, value);

        public ulong NewString(string text)
        {
            var address = _next;
            Memory.Write(address + 0x10, text.Length);
            Memory.TryWrite(address + 0x14, Encoding.Unicode.GetBytes(text));
            _next += 0x100;
            return address;
        }

        public ulong NewObject(string structName, int id, string name)
        {
            var address = _next;
            _next += 0x100;
            var fields = Config.Structs[structName].Fields;
            Memory.Write(address + (ulong)fields["id"].Offset, id);
            Memory.Write(address + (ulong)fields["name"].Offset, NewString(name));
            return address;
        }

        public void Dispose() => Memory.Dispose();
    }

    private static HandBuiltPlayer CompletePlayer()
    {
        var p = new HandBuiltPlayer();
        p.Set("id", 4711);
        p.Set("firstName", p.NewString("Jonas"));
        p.Set("lastName", p.NewString("Brenner"));
        var date = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(date, 133);      // Tag 133 (0-basiert) im Schaltjahr 2004 = 13. Mai
        BinaryPrimitives.WriteUInt16LittleEndian(date.AsSpan(2), 2004);
        p.Set("dateOfBirth", BinaryPrimitives.ReadUInt32LittleEndian(date));
        p.Set("nation", p.NewObject("Nation", 1, "Deutschland"));
        p.Set("club", p.NewObject("Club", 10, "SV Nordhafen"));
        p.Set<short>("currentAbility", 142);
        p.Set<short>("potentialAbility", 171);
        p.Set<ushort>("condition", 9500);
        p.Set<byte>("morale", 80);
        p.Set<byte>("finishing", 78);
        p.Set<byte>("pace", 3);
        p.Set<byte>("consistency", 14);
        return p;
    }

    private static Player Parse(HandBuiltPlayer p) =>
        new PlayerParser(Config).Parse(new GameMemory(p.Memory, Config).View("Player", p.PlayerAddress));

    [Fact]
    public void Parse_reads_identity_and_abilities()
    {
        using var p = CompletePlayer();

        var player = Parse(p);

        Assert.Equal(p.PlayerAddress, player.Address);
        Assert.Equal(4711, player.Id);
        Assert.Equal("Jonas", player.FirstName);
        Assert.Equal("Brenner", player.LastName);
        Assert.Equal("Jonas Brenner", player.DisplayName);
        Assert.Equal(new DateOnly(2004, 5, 13), player.DateOfBirth);
        Assert.Equal(142, player.CurrentAbility);
        Assert.Equal(171, player.PotentialAbility);
        Assert.Equal(9500, player.Condition);
        Assert.Equal(80, player.Morale);
    }

    [Fact]
    public void Parse_follows_nation_and_club_pointers()
    {
        using var p = CompletePlayer();

        var player = Parse(p);

        Assert.Equal("Deutschland", player.Nationality);
        Assert.Equal("SV Nordhafen", player.ClubName);
        Assert.Equal(10, player.ClubId);
    }

    [Fact]
    public void Parse_tolerates_missing_club()
    {
        using var p = CompletePlayer();
        p.Set<ulong>("club", 0);

        var player = Parse(p);

        Assert.Null(player.ClubName);
        Assert.Null(player.ClubId);
    }

    [Fact]
    public void DisplayName_prefers_common_name()
    {
        using var p = CompletePlayer();
        p.Set("commonName", p.NewString("Jonny"));

        Assert.Equal("Jonny", Parse(p).DisplayName);
    }

    [Fact]
    public void Parse_converts_attributes_to_1_to_20_scale()
    {
        using var p = CompletePlayer();

        var attributes = Parse(p).Attributes.ToDictionary(a => a.Key);

        Assert.Equal(78, attributes["finishing"].RawValue);
        Assert.Equal(16, attributes["finishing"].DisplayValue);   // 78 / 5 = 15,6 -> 16
        Assert.Equal(1, attributes["pace"].DisplayValue);         // Untergrenze 1
        Assert.Equal(14, attributes["consistency"].DisplayValue); // ohne Divisor bereits 1-20
        Assert.Equal("technical", attributes["finishing"].Group);
        Assert.Equal("Abschluss", attributes["finishing"].Label);
    }

    [Fact]
    public void Parse_includes_every_grouped_field_as_attribute()
    {
        using var p = CompletePlayer();
        var expected = Config.Structs["Player"].Fields.Values.Count(f => f.Group is not null);

        Assert.Equal(expected, Parse(p).Attributes.Count);
    }

    [Fact]
    public void AgeOn_counts_completed_years()
    {
        using var p = CompletePlayer();
        var player = Parse(p);

        Assert.Equal(22, player.AgeOn(new DateOnly(2027, 5, 12)));
        Assert.Equal(23, player.AgeOn(new DateOnly(2027, 5, 13)));
    }

    [Fact]
    public void Constructor_rejects_layout_without_required_fields()
    {
        var broken = Config with
        {
            Structs = new Dictionary<string, StructLayout>(Config.Structs)
            {
                ["Player"] = Config.Structs["Player"] with
                {
                    Fields = Config.Structs["Player"].Fields.Where(f => f.Key != "currentAbility").ToDictionary(),
                },
            },
        };

        var ex = Assert.Throws<OffsetConfigException>(() => new PlayerParser(broken));
        Assert.Contains(ex.Errors, e => e.Contains("currentAbility", StringComparison.Ordinal));
    }
}
