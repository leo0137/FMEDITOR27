using FmEditor.Core.Loading;
using FmEditor.Core.Memory;
using FmEditor.Core.Mock;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Loading;

public class PlayerLoaderTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    [Fact]
    public void Loads_all_players_of_the_shipped_mock_world_with_good_quality()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "testdata", "mock_world.json");
        using var memory = MockWorldBuilder.FromFile(path, TestConfigs.Shipped);
        var game = new GameMemory(memory, TestConfigs.Shipped);

        var result = PlayerLoader.LoadAll(game, new PlayerParser(TestConfigs.Shipped), Today, null, TestContext.Current.CancellationToken);

        Assert.Equal(264, result.Players.Count);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(DataQualityVerdict.Good, result.Quality.Verdict);
    }

    [Fact]
    public void An_unreadable_player_is_skipped_instead_of_failing_the_load()
    {
        using var world = new TestWorld();
        world.Memory.Write(world.Lukas.FieldAddress("firstName"), 0xDEAD_0000UL); // Pointer ins Leere

        var result = PlayerLoader.LoadAll(world.Game, world.Parser, Today, null, TestContext.Current.CancellationToken);

        var single = Assert.Single(result.Players);
        Assert.Equal("Brenner", single.LastName);
        Assert.Equal(1, result.Skipped);
        Assert.Contains("0xDEAD00", Assert.Single(result.SkipReasons), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_progress_up_to_the_total()
    {
        using var world = new TestWorld();
        var reports = new List<LoadProgress>();

        PlayerLoader.LoadAll(world.Game, world.Parser, Today, new SyncProgress(reports.Add), TestContext.Current.CancellationToken);

        Assert.Equal(new LoadProgress(2, 2), reports[^1]);
    }

    [Fact]
    public void Cancellation_stops_the_load()
    {
        using var world = new TestWorld();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => PlayerLoader.LoadAll(world.Game, world.Parser, Today, null, cts.Token));
    }

    [Fact]
    public void Loaded_players_keep_their_real_addresses_for_editing()
    {
        using var world = new TestWorld();

        var result = PlayerLoader.LoadAll(world.Game, world.Parser, Today, null, TestContext.Current.CancellationToken);

        Assert.Equal(world.Jonas.Address, result.Players[0].Address);
    }

    private sealed class SyncProgress(Action<LoadProgress> report) : IProgress<LoadProgress>
    {
        public void Report(LoadProgress value) => report(value);
    }
}
