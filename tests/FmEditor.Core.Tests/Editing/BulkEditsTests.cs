using FmEditor.Core.Editing;

namespace FmEditor.Core.Tests.Editing;

public class BulkEditsTests
{
    [Fact]
    public void Apply_runs_the_edit_for_every_player_and_counts_changes()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);
        session.EnableWrites();

        var result = BulkEdits.Apply([world.Jonas, world.Lukas], p => PlayerPresets.Inspire(session, p).ChangedFields, _ => "x");

        Assert.Equal(2, result.Players);
        Assert.Equal(2, result.ChangedPlayers);
        Assert.Equal(2, result.ChangedFields);
        Assert.Empty(result.Skipped);
        Assert.Equal(100, world.Lukas.ReadInteger("morale"));
    }

    [Fact]
    public void Apply_skips_players_where_the_edit_is_invalid_and_continues()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);
        session.EnableWrites();

        var result = BulkEdits.Apply([world.Jonas, world.Lukas],
            p => p.ReadInteger("id") == 100
                ? BulkEdits.Count(session.SetInteger(p, "currentAbility", 999))
                : BulkEdits.Count(session.SetInteger(p, "currentAbility", 95)),
            p => p.ReadInteger("id") == 100 ? "Jonas" : "Lukas");

        Assert.Equal(1, result.ChangedPlayers);
        Assert.Single(result.Skipped);
        Assert.StartsWith("Jonas:", result.Skipped[0], StringComparison.Ordinal);
        Assert.Equal(95, world.Lukas.ReadInteger("currentAbility"));
    }

    [Fact]
    public void Apply_stops_when_writes_are_disabled()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);

        Assert.Throws<WriteProtectedException>(() =>
            BulkEdits.Apply([world.Jonas, world.Lukas], p => PlayerPresets.Inspire(session, p).ChangedFields, _ => "x"));
    }
}
