using FmEditor.Core.Players;

namespace FmEditor.Core.Tests.Players;

public class ScoutFilterTests
{
    private static readonly DateOnly Today = new(2026, 9, 12);

    private static Player Tel => new()
    {
        Address = 1, Id = 2000104850, FirstName = "Mathys", LastName = "Tel", DateOfBirth = new DateOnly(2005, 4, 27),
        Nationality = "Frankreich", ClubId = 10, ClubName = "Liverpool", CurrentAbility = 141, PotentialAbility = 164,
        Wage = 116_730, ContractEnd = new DateOnly(2031, 6, 30),
        Attributes =
        [
            new PlayerAttribute("posST", "Sturm", "positions", 20, 20),
            new PlayerAttribute("posDC", "IV", "positions", 5, 5),
            new PlayerAttribute("pace", "Schnelligkeit", "physical", 75, 15),
            new PlayerAttribute("finishing", "Abschluss", "technical", 65, 13),
        ],
    };

    [Fact]
    public void Empty_filter_matches_everyone() => Assert.True(new ScoutFilter().Matches(Tel, Today));

    [Theory]
    [InlineData(18, 22, true)]
    [InlineData(22, null, false)]
    [InlineData(null, 20, false)]
    public void Age_range(int? min, int? max, bool expected) =>
        Assert.Equal(expected, new ScoutFilter { MinAge = min, MaxAge = max }.Matches(Tel, Today));

    [Fact]
    public void Ability_position_and_attributes()
    {
        Assert.True(new ScoutFilter { MinCurrentAbility = 140, MinPotentialAbility = 160, Position = "posST" }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { Position = "posDC" }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { MinPotentialAbility = 170 }.Matches(Tel, Today));
        Assert.True(new ScoutFilter { MinAttributes = new Dictionary<string, int> { ["pace"] = 15, ["finishing"] = 12 } }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { MinAttributes = new Dictionary<string, int> { ["pace"] = 16 } }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { MinAttributes = new Dictionary<string, int> { ["unknown"] = 1 } }.Matches(Tel, Today));
    }

    [Fact]
    public void Club_nation_contract_and_wage()
    {
        Assert.True(new ScoutFilter { Club = "liver", Nation = "frank" }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { FreeAgentsOnly = true }.Matches(Tel, Today));
        Assert.True(new ScoutFilter { FreeAgentsOnly = true }.Matches(Tel with { ClubId = null, ClubName = null }, Today));
        Assert.False(new ScoutFilter { ContractEndsBy = new DateOnly(2027, 6, 30) }.Matches(Tel, Today));
        Assert.True(new ScoutFilter { ContractEndsBy = new DateOnly(2031, 6, 30) }.Matches(Tel, Today));
        Assert.False(new ScoutFilter { MaxWage = 100_000 }.Matches(Tel, Today));
    }

    [Fact]
    public void Apply_sorts_by_ability_and_limits()
    {
        Player[] players = [Tel with { CurrentAbility = 120 }, Tel, Tel with { CurrentAbility = 130 }];

        var result = new ScoutFilter().Apply(players, p => p, Today, limit: 2);

        Assert.Equal([141, 130], result.Select(p => p.CurrentAbility));
    }
}
