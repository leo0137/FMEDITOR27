using FmEditor.Core.Editing;

namespace FmEditor.Core.Tests.Editing;

public class PlayerPresetsTests
{
    private static MemoryEditSession WritableSession(TestWorld world)
    {
        var session = new MemoryEditSession(world.Game);
        session.EnableWrites();
        return session;
    }

    [Fact]
    public void Inspire_sets_morale_to_the_field_maximum()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        var result = PlayerPresets.Inspire(session, world.Jonas);

        Assert.Equal(1, result.ChangedFields);
        Assert.Equal(100, world.Jonas.ReadInteger("morale")); // Mock-Layout: Moral 0–100
        Assert.Single(session.History);
    }

    [Fact]
    public void FitUp_maximises_condition_and_skips_fields_missing_in_the_layout()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        var result = PlayerPresets.FitUp(session, world.Jonas);

        Assert.Equal(1, result.ChangedFields); // Mock-Layout kennt weder Spielpraxis noch Frische
        Assert.Equal(10000, world.Jonas.ReadInteger("condition"));
    }

    [Fact]
    public void Running_a_preset_twice_changes_nothing_the_second_time()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        PlayerPresets.Inspire(session, world.Jonas);

        Assert.Equal(0, PlayerPresets.Inspire(session, world.Jonas).ChangedFields);
    }

    [Fact]
    public void SetPlayingAttributes_changes_technical_mental_physical_but_not_hidden_or_personality()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        var consistency = world.Jonas.ReadInteger("consistency");
        var professionalism = world.Jonas.ReadInteger("professionalism");
        var handling = world.Jonas.ReadInteger("handling");

        PlayerPresets.SetPlayingAttributes(session, world.Jonas, 18, includeGoalkeeping: false);

        var player = world.Parser.Parse(world.Jonas);
        Assert.All(player.Attributes.Where(a => PlayerPresets.PlayingGroups.Contains(a.Group)), a => Assert.Equal(18, a.DisplayValue));
        Assert.Equal(consistency, world.Jonas.ReadInteger("consistency"));
        Assert.Equal(professionalism, world.Jonas.ReadInteger("professionalism"));
        Assert.Equal(handling, world.Jonas.ReadInteger("handling"));
    }

    [Fact]
    public void SetPlayingAttributes_includes_goalkeeping_on_request()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        PlayerPresets.SetPlayingAttributes(session, world.Jonas, 15, includeGoalkeeping: true);

        Assert.Equal(15, world.Parser.Parse(world.Jonas).Attributes.Single(a => a.Key == "handling").DisplayValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void SetPlayingAttributes_rejects_values_outside_1_to_20(int value)
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        Assert.Throws<EditValidationException>(() => PlayerPresets.SetPlayingAttributes(session, world.Jonas, value, false));
        Assert.Empty(session.History);
    }

    [Fact]
    public void MakeWonderkid_raises_potential_and_mentality_and_lowers_injury_proneness()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        PlayerPresets.MakeWonderkid(session, world.Jonas);

        var player = world.Parser.Parse(world.Jonas);
        int Display(string key) => player.Attributes.Single(a => a.Key == key).DisplayValue;
        Assert.Equal(200, player.PotentialAbility);
        Assert.Equal(20, Display("determination"));
        Assert.Equal(20, Display("professionalism"));
        Assert.Equal(20, Display("ambition"));
        Assert.Equal(20, Display("consistency"));
        Assert.Equal(20, Display("importantMatches"));
        Assert.Equal(1, Display("injuryProneness"));
    }

    [Fact]
    public void Presets_can_be_undone_completely()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        var before = world.Parser.Parse(world.Jonas);

        PlayerPresets.MakeWonderkid(session, world.Jonas);
        PlayerPresets.Inspire(session, world.Jonas);
        session.UndoAll();

        var after = world.Parser.Parse(world.Jonas);
        Assert.Equal(before.PotentialAbility, after.PotentialAbility);
        Assert.Equal(before.Morale, after.Morale);
        Assert.Equal(before.Attributes.Select(a => a.RawValue), after.Attributes.Select(a => a.RawValue));
    }

    [Fact]
    public void Presets_refuse_to_write_in_read_only_mode()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);

        Assert.Throws<WriteProtectedException>(() => PlayerPresets.Inspire(session, world.Jonas));
    }
}
