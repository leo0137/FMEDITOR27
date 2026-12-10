using FmEditor.Core.Clubs;
using FmEditor.Core.Players;

namespace FmEditor.Core.Tests.Clubs;

public class ClubSummaryTests
{
    private static Player P(int id, int? clubId, string? club, int ca, int? wage = null) => new()
    {
        Address = (ulong)id, Id = id, FirstName = "A", LastName = id.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ClubId = clubId, ClubName = club, CurrentAbility = ca, PotentialAbility = ca, Wage = wage,
    };

    [Fact]
    public void FromPlayers_groups_by_club_and_computes_figures()
    {
        var clubs = ClubSummary.FromPlayers(
        [
            P(1, 10, "Liverpool", 160, 100_000), P(2, 10, "Liverpool", 141, 116_730), P(3, 10, "Liverpool", 120),
            P(4, 20, "1. FC Köln", 130, 20_000), P(5, null, null, 150, 5_000),
        ]);

        Assert.Equal(2, clubs.Count);
        var liverpool = clubs[0];
        Assert.Equal(10, liverpool.Id);
        Assert.Equal("Liverpool", liverpool.Name);
        Assert.Equal(3, liverpool.PlayerCount);
        Assert.Equal(140, liverpool.AverageAbility);
        Assert.Equal(160, liverpool.BestAbility);
        Assert.Equal(216_730, liverpool.WageSum);
        Assert.Equal("1. FC Köln", clubs[1].Name);
    }

    [Fact]
    public void Club_without_name_gets_a_placeholder_and_search_ignores_case()
    {
        var club = Assert.Single(ClubSummary.FromPlayers([P(1, 77, null, 100)]));

        Assert.Equal("Verein 77", club.Name);
        Assert.True(club.Matches("verein"));
        Assert.False(club.Matches("Köln"));
    }
}
