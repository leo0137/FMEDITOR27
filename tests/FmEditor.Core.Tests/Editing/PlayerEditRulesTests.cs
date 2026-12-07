using FmEditor.Core.Editing;

namespace FmEditor.Core.Tests.Editing;

public class PlayerEditRulesTests
{
    [Fact]
    public void Warns_when_current_ability_exceeds_potential()
    {
        using var world = new TestWorld();
        var player = world.Parser.Parse(world.Jonas) with { CurrentAbility = 180, PotentialAbility = 170 };

        var warning = Assert.Single(PlayerEditRules.Check(player));

        Assert.Contains("CA", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void No_warnings_for_consistent_player()
    {
        using var world = new TestWorld();

        Assert.Empty(PlayerEditRules.Check(world.Parser.Parse(world.Jonas)));
    }
}
