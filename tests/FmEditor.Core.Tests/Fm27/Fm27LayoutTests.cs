using System.Buffers.Binary;
using System.Text;
using FmEditor.Core.Editing;
using FmEditor.Core.Loading;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Fm27;

/// <summary>
/// Baut einen Speicher nach dem live gemessenen FM27-Layout nach (game_plugin.dll, Personen-Vektor, UTF-8-Strings mit
/// Längenpräfix, Spielerdaten vor dem Personen-Objekt je nach vtable) und liest ihn mit der ausgelieferten offsets_fm27.json.
/// Werte von Jan Thielmann und Timo Hübers wie in FMRTE.
/// </summary>
public class Fm27LayoutTests
{
    private const ulong Module = 0x7FFF_E2BD_0000;
    private const ulong Heap = 0x1C5_0000_0000;
    private const long PlayerVtable = 0x4EE5B68;
    private const long PlayerWithRoleVtable = 0x5141D78;
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static OffsetConfig Config { get; } =
        OffsetLoader.Load(Path.Combine(AppContext.BaseDirectory, "offsets", "offsets_fm27.json"));

    private sealed class World : IDisposable
    {
        private readonly byte[] _heap = new byte[0x20000];
        private int _next = 0x100;

        public World()
        {
            Memory.RegisterModule("game_plugin.dll", Module, 0x17FCC000);
            var slot = new byte[0x1000];
            Memory.MapRegion(Module + 0x58D8000, slot, writable: false);
            Memory.MapRegion(Heap, _heap);

            var g = Alloc(0x100);
            var vector = Alloc(0x18);
            BinaryPrimitives.WriteUInt64LittleEndian(slot.AsSpan(0x630), g);
            Put(g + 0x80, vector);

            var thielmann = Person(PlayerVtable, 0x140, 91183032, "Jan", "Thielmann", "Jan Uwe Thielmann", 146, 2002,
                ca: 124, pa: 140, finishing: 35, loyalty: 20);
            var huebers = Person(PlayerWithRoleVtable, 0x238, 91153061, "Timo", "Hübers", "Timo Bernd Hübers", 202, 1996,
                ca: 118, pa: 136, finishing: 30, loyalty: 14);
            var trainer = Person(0x1234560, 0x140, 1, "Leo", "Heuser", "Leo Heuser", 1, 1990, ca: 0, pa: 0, finishing: 0, loyalty: 10);
            Thielmann = thielmann;

            var array = Alloc(3 * 8);
            Put(array, thielmann);
            Put(array + 8, trainer);
            Put(array + 16, huebers);
            Put(vector, array);
            Put(vector + 8, array + 24);
            Put(vector + 16, array + 24);
        }

        public MockMemoryProvider Memory { get; } = new("FM27-Nachbau");
        public ulong Thielmann { get; }

        public void Dispose() => Memory.Dispose();

        private ulong Person(long vtable, int dataDistance, uint id, string first, string last, string full, ushort day, ushort year,
            short ca, short pa, byte finishing, byte loyalty)
        {
            var start = Alloc(dataDistance + 0x3C8);
            var p = start + (ulong)dataDistance;
            var d = p - (ulong)dataDistance;
            Put(p, Module + (ulong)vtable);
            Memory.Write(p + 0x0C, id);
            Put(p + 0x40, Utf8(full));
            Put(p + 0x50, Record(first));
            Put(p + 0x58, Record(last));
            var nation = Alloc(0x40);
            Put(nation + 0x18, Utf8("Deutschland"));
            Put(p + 0x68, nation);
            if (ca > 0)
            {
                var club = Alloc(0xC8);
                Put(club + 0xC0, Utf8(last == "Thielmann" ? "FC St. Pauli" : "Cerezo Osaka"));
                Memory.Write(club + 0x0C, last == "Thielmann" ? 946 : 102213);
                var team = Alloc(0x40);
                Put(team + 0x30, club);
                var contract = Alloc(0x50);
                Put(contract + 0x10, team);
                Memory.Write(contract + 0x20, last == "Thielmann" ? 18839 : 12285);
                Memory.Write(contract + 0x48, (ushort)181);
                Memory.Write(contract + 0x4A, (ushort)(last == "Thielmann" ? 2031 : 2030));
                Put(p + 0xA8, contract);
            }
            Memory.Write(p + 0x70 + 2, loyalty);
            Memory.Write(p + 0x88, day);
            Memory.Write(p + 0x8A, year);
            for (var i = 0; i < 54; i++)
            {
                Memory.Write(d + 0x17 + (ulong)i, (byte)50);
            }

            Memory.Write(d + 0x19, finishing);
            Memory.Write(d + 0xE6, (byte)178);
            Memory.Write(d + 0x11C, ca);
            Memory.Write(d + 0x11E, pa);
            byte[] positions = last == "Thielmann"
                ? [1, 1, 1, 1, 15, 1, 10, 12, 15, 12, 15, 20, 14, 1, 16]
                : [1, 1, 10, 20, 10, 12, 1, 8, 1, 1, 1, 1, 1, 8, 8];
            for (var i = 0; i < positions.Length; i++)
            {
                Memory.Write(d + 0x08 + (ulong)i, positions[i]);
            }

            Memory.Write(d + 0x110, (short)10000);
            Memory.Write(d + 0x112, (short)(last == "Thielmann" ? 32 : 334));
            Memory.Write(d + 0x114, (short)(last == "Thielmann" ? 8100 : 8039));
            Memory.Write(d + 0x124, (byte)(last == "Thielmann" ? 12 : 16));
            for (var i = 0; i < 8; i++)
            {
                if (i != 2)
                {
                    Memory.Write(p + 0x70 + (ulong)i, (byte)10);
                }
            }

            return p;
        }

        /// <summary>Namensdatensatz: Feld zeigt auf das Pointer-Feld (+0x10) des Datensatzes.</summary>
        private ulong Record(string text)
        {
            var record = Alloc(0x18);
            Put(record + 0x10, Utf8(text));
            return record + 0x10;
        }

        private ulong Utf8(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var at = Alloc(4 + bytes.Length + 1);
            Memory.Write(at, bytes.Length);
            Memory.TryWrite(at + 4, bytes);
            return at;
        }

        private ulong Alloc(int size)
        {
            var at = Heap + (ulong)_next;
            _next += (size + 15) & ~15;
            return at;
        }

        private void Put(ulong address, ulong value) => Memory.Write(address, value);
    }

    [Fact]
    public void Shipped_fm27_offsets_read_the_measured_layout()
    {
        using var world = new World();
        var game = new GameMemory(world.Memory, Config);

        var result = PlayerLoader.LoadAll(game, new PlayerParser(Config), Today, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Players.Count); // der Trainer hat keine Spielerdaten
        var thielmann = result.Players.Single(p => p.LastName == "Thielmann");
        Assert.Equal("Jan", thielmann.FirstName);
        Assert.Equal(91183032, thielmann.Id);
        Assert.Equal(new DateOnly(2002, 5, 26), thielmann.DateOfBirth);
        Assert.Equal("Deutschland", thielmann.Nationality);
        Assert.Equal(124, thielmann.CurrentAbility);
        Assert.Equal(140, thielmann.PotentialAbility);
        Assert.Equal(7, thielmann.Attributes.Single(a => a.Key == "finishing").DisplayValue);
        Assert.Equal(20, thielmann.Attributes.Single(a => a.Key == "loyalty").DisplayValue);
        Assert.Equal("FC St. Pauli", thielmann.ClubName);
        Assert.Equal(946, thielmann.ClubId);
        Assert.NotNull(thielmann.TeamAddress);
        Assert.Equal(18839, thielmann.Wage);
        Assert.Equal(new DateOnly(2031, 6, 30), thielmann.ContractEnd);
        Assert.Equal(10000, thielmann.MatchSharpness);
        Assert.Equal(32, thielmann.Jadedness);
        Assert.Equal(8100, thielmann.Condition);
        Assert.Equal(12, thielmann.Morale);
        int Pos(Player p, string key) => p.Attributes.Single(a => a.Key == key).DisplayValue;
        Assert.Equal(15, Pos(thielmann, "posDR"));
        Assert.Equal(16, Pos(thielmann, "posWBR"));
        Assert.Equal(20, Pos(thielmann, "posAMR"));
        Assert.Equal(14, Pos(thielmann, "posST"));

        var huebers = result.Players.Single(p => p.LastName == "Hübers");
        Assert.Equal(new DateOnly(1996, 7, 20), huebers.DateOfBirth);
        Assert.Equal(118, huebers.CurrentAbility);
        Assert.Equal(136, huebers.PotentialAbility);
        Assert.Equal("Cerezo Osaka", huebers.ClubName);
        Assert.Equal(334, huebers.Jadedness);
        Assert.Equal(8039, huebers.Condition);
        Assert.Equal(16, huebers.Morale);
        Assert.Equal(20, huebers.Attributes.Single(a => a.Key == "posDC").DisplayValue);
        Assert.Equal(DataQualityVerdict.Good, result.Quality.Verdict);
    }

    [Fact]
    public void Person_without_player_data_is_not_a_player()
    {
        using var world = new World();
        var game = new GameMemory(world.Memory, Config);
        var trainer = game.ReadCollection("players").Count;

        Assert.Equal(2, trainer);
    }

    [Fact]
    public void Edits_go_to_the_player_data_and_dates_use_day_base_one()
    {
        using var world = new World();
        var game = new GameMemory(world.Memory, Config);
        var session = new MemoryEditSession(game);
        session.EnableWrites();
        var view = game.View("Player", world.Thielmann);

        session.SetInteger(view, "currentAbility", 151);
        session.SetDate(view, "dateOfBirth", new DateOnly(2002, 5, 27));

        Assert.Equal((short)151, world.Memory.Read<short>(world.Thielmann - 0x140 + 0x11C));
        Assert.Equal((ushort)147, world.Memory.Read<ushort>(world.Thielmann + 0x88));
        Assert.Equal(2, session.UndoAll().Count);
        Assert.Equal((short)124, world.Memory.Read<short>(world.Thielmann - 0x140 + 0x11C));
    }

    [Fact]
    public void Contract_edits_write_wage_and_end_date_in_the_contract_object()
    {
        using var world = new World();
        var game = new GameMemory(world.Memory, Config);
        var session = new MemoryEditSession(game);
        session.EnableWrites();
        var view = game.View("Player", world.Thielmann);
        var contract = world.Memory.Read<ulong>(world.Thielmann + 0xA8);

        ContractEdits.SetWage(session, view, 25000);
        ContractEdits.ExtendBy(session, view, 2);

        var player = new PlayerParser(Config).Parse(view);
        Assert.Equal(25000, player.Wage);
        Assert.Equal(new DateOnly(2033, 6, 30), player.ContractEnd);
        Assert.Equal(25000, world.Memory.Read<int>(contract + 0x20));
        Assert.Equal((ushort)2033, world.Memory.Read<ushort>(contract + 0x4A));

        ContractEdits.ExtendBy(session, view, -3);
        Assert.Equal(new DateOnly(2030, 6, 30), new PlayerParser(Config).Parse(view).ContractEnd);

        session.UndoAll();
        Assert.Equal(18839, world.Memory.Read<int>(contract + 0x20));
        Assert.Equal((ushort)2031, world.Memory.Read<ushort>(contract + 0x4A));
    }

    [Fact]
    public void Contract_edits_refuse_players_without_contract_and_invalid_wages()
    {
        using var world = new World();
        var game = new GameMemory(world.Memory, Config);
        var session = new MemoryEditSession(game);
        session.EnableWrites();
        var view = game.View("Player", world.Thielmann);

        Assert.Throws<EditValidationException>(() => ContractEdits.SetWage(session, view, -1));
        world.Memory.Write(world.Thielmann + 0xA8, 0UL);

        Assert.Null(ContractEdits.ContractOf(view));
        Assert.Throws<EditValidationException>(() => ContractEdits.SetWage(session, view, 1000));
        Assert.Throws<EditValidationException>(() => ContractEdits.ExtendBy(session, view, 1));
        Assert.Empty(session.History);
    }

    [Fact]
    public void Empty_fm_date_reads_as_null()
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 1900);

        Assert.Null(FieldCodec.DecodeDate(bytes, dayBase: 1));
    }

    [Fact]
    public void Field_base_must_exist_in_every_variant()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "offsets", "offsets_fm27.json"))
            .Replace("\"data\": \"-0x238\"", "\"other\": \"-0x238\"", StringComparison.Ordinal);

        var ex = Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse(json));
        Assert.Contains(ex.Errors, e => e.Contains("Basis 'data'", StringComparison.Ordinal));
    }
}
