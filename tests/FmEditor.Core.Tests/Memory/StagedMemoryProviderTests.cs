using FmEditor.Core.Editing;
using FmEditor.Core.Memory;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests.Memory;

public class StagedMemoryProviderTests
{
    private sealed class Staged : IDisposable
    {
        public Staged()
        {
            Provider = new StagedMemoryProvider(World.Memory);
            Game = new GameMemory(Provider, TestConfigs.Shipped);
            Session = new MemoryEditSession(Game);
            Session.EnableWrites();
        }

        public TestWorld World { get; } = new();
        public StagedMemoryProvider Provider { get; }
        public GameMemory Game { get; }
        public MemoryEditSession Session { get; }
        public StructView Jonas => Game.ReadCollection("players")[0];

        public void Dispose() => World.Dispose();
    }

    [Fact]
    public void Edits_are_only_staged_until_saved()
    {
        using var s = new Staged();

        s.Session.SetInteger(s.Jonas, "currentAbility", 150);

        Assert.Equal(150, s.Jonas.ReadInteger("currentAbility"));       // Editor sieht den neuen Wert
        Assert.Equal(142, s.World.Jonas.ReadInteger("currentAbility")); // Spiel noch nicht
        Assert.Equal(1, s.Provider.PendingCount);

        var result = s.Provider.Save();

        Assert.Equal(new SaveResult(1, 0), result);
        Assert.Equal(150, s.World.Jonas.ReadInteger("currentAbility"));
        Assert.False(s.Provider.HasPending);
    }

    [Fact]
    public void Discard_restores_the_game_values_in_the_view()
    {
        using var s = new Staged();
        s.Session.SetInteger(s.Jonas, "currentAbility", 150);
        s.Session.SetInteger(s.Jonas, "morale", 90);

        Assert.Equal(2, s.Provider.PendingCount);
        s.Provider.Discard();

        Assert.Equal(142, s.Jonas.ReadInteger("currentAbility"));
        Assert.Equal(60, s.Jonas.ReadInteger("morale"));
        Assert.Equal(142, s.World.Jonas.ReadInteger("currentAbility"));
    }

    [Fact]
    public void Setting_the_original_value_again_removes_the_pending_change()
    {
        using var s = new Staged();
        s.Session.SetInteger(s.Jonas, "currentAbility", 150);

        s.Session.Undo();

        Assert.False(s.Provider.HasPending);
        Assert.Equal(142, s.Jonas.ReadInteger("currentAbility"));
    }

    [Fact]
    public void TruncateHistory_forgets_discarded_edits()
    {
        using var s = new Staged();
        s.Session.SetInteger(s.Jonas, "currentAbility", 150);
        s.Provider.Save();
        s.Session.SetInteger(s.Jonas, "morale", 90);

        s.Provider.Discard();
        s.Session.TruncateHistory(1);

        Assert.Single(s.Session.History);
        Assert.Equal(60, s.Jonas.ReadInteger("morale"));
    }
}
