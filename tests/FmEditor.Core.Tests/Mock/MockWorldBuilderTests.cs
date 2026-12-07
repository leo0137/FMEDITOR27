using FmEditor.Core.Mock;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Mock;

public class MockWorldBuilderTests
{
    private static readonly OffsetConfig Config = TestConfigs.Shipped;

    private const string SmallWorld = """
        {
          "description": "Testwelt",
          "objects": {
            "Nation": [ { "id": 1, "name": "Deutschland", "shortName": "GER" } ],
            "Club": [ { "id": 10, "name": "SV Nordhafen", "nation": 1, "balance": 12500000, "reputation": 5400 } ],
            "Player": [
              { "id": 100, "firstName": "Jonas", "lastName": "Brenner", "dateOfBirth": "2004-05-13", "nation": 1, "club": 10,
                "currentAbility": 142, "potentialAbility": 171, "finishing": 78, "consistency": 14 },
              { "id": 101, "firstName": "Lukas", "lastName": "Vogt", "commonName": "Luki", "nation": 1, "club": null,
                "currentAbility": 90, "potentialAbility": 120 }
            ]
          }
        }
        """;

    private static (GameMemory Game, MockMemoryProvider Memory) Build(string json)
    {
        var memory = MockWorldBuilder.FromJson(json, Config);
        return (new GameMemory(memory, Config), memory);
    }

    [Fact]
    public void Built_world_exposes_players_through_the_configured_root_and_collection()
    {
        var (game, memory) = Build(SmallWorld);
        using var _ = memory;
        var parser = new PlayerParser(Config);

        var players = game.ReadCollection("players").Select(parser.Parse).ToList();

        Assert.Equal([100, 101], players.Select(p => p.Id));
        var jonas = players[0];
        Assert.Equal("Jonas Brenner", jonas.DisplayName);
        Assert.Equal(new DateOnly(2004, 5, 13), jonas.DateOfBirth);
        Assert.Equal("Deutschland", jonas.Nationality);
        Assert.Equal("SV Nordhafen", jonas.ClubName);
        Assert.Equal(142, jonas.CurrentAbility);
        Assert.Equal(16, jonas.Attributes.Single(a => a.Key == "finishing").DisplayValue);
        Assert.Equal("Luki", players[1].DisplayName);
        Assert.Null(players[1].ClubName);
    }

    [Fact]
    public void Built_world_exposes_clubs_with_numeric_fields()
    {
        var (game, memory) = Build(SmallWorld);
        using var _ = memory;

        var club = Assert.Single(game.ReadCollection("clubs"));

        Assert.Equal("SV Nordhafen", club.ReadString("name"));
        Assert.Equal(12_500_000, club.ReadInteger("balance"));
        Assert.Equal("GER", club.ReadReference("nation")!.ReadString("shortName"));
    }

    [Fact]
    public void Unset_fields_are_zero()
    {
        var (game, memory) = Build(SmallWorld);
        using var _ = memory;

        var lukas = game.ReadCollection("players")[1];

        Assert.Equal(0, lukas.ReadInteger("finishing"));
        Assert.Null(lukas.ReadDate("dateOfBirth"));
    }

    [Fact]
    public void Root_resolves_through_a_real_pointer_chain_in_the_main_module()
    {
        var (game, memory) = Build(SmallWorld);
        using var _ = memory;
        var module = memory.FindModule(Config.Process.MainModule);

        Assert.NotNull(module);
        var slot = module.BaseAddress + (ulong)Config.Roots["playerList"].BaseOffset!.Value;
        Assert.True(module.Contains(slot));
        Assert.NotEqual(0UL, game.ResolveRoot("playerList"));
    }

    [Theory]
    [InlineData("\"club\": 99", "99")]                          // unbekannte Referenz
    [InlineData("\"currentAbility\": 70000", "currentAbility")] // passt nicht in int16
    [InlineData("\"shoeSize\": 44", "shoeSize")]                // unbekanntes Feld
    [InlineData("\"dateOfBirth\": \"13.05.2004\"", "dateOfBirth")]
    [InlineData("\"firstName\": 5", "firstName")]
    public void Invalid_values_are_reported_with_field_name(string replacement, string expected)
    {
        var json = SmallWorld.Replace("\"club\": 10,", replacement + ",", StringComparison.Ordinal);

        var ex = Assert.Throws<MockWorldException>(() => MockWorldBuilder.FromJson(json, Config));

        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_struct_in_objects_is_reported()
    {
        var json = SmallWorld.Replace("\"Nation\":", "\"Planet\":", StringComparison.Ordinal);

        var ex = Assert.Throws<MockWorldException>(() => MockWorldBuilder.FromJson(json, Config));

        Assert.Contains("Planet", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Shipped_mock_world_loads_with_shipped_offsets()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "testdata", "mock_world.json");
        using var memory = MockWorldBuilder.FromFile(path, Config);
        var game = new GameMemory(memory, Config);
        var parser = new PlayerParser(Config);

        var players = game.ReadCollection("players").Select(parser.Parse).ToList();

        Assert.True(players.Count >= 200);
        Assert.All(players, p => Assert.InRange(p.CurrentAbility, 1, 200));
        Assert.All(players, p => Assert.True(p.PotentialAbility >= p.CurrentAbility));
        Assert.All(players, p => Assert.NotNull(p.ClubName));
        Assert.Contains("mock_world.json", memory.DisplayName, StringComparison.Ordinal);
    }
}
