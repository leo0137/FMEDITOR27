using FmEditor.Core.Clubs;

namespace FmEditor.Core.Tests.Clubs;

public class SquadTeamsTests
{
    private sealed record Row(string Name, ulong? Team, int Ability, int? Age);

    private static IReadOnlyList<SquadTeam<Row>> Split(params Row[] rows) =>
        SquadTeams.Split(rows, r => r.Team, r => r.Ability, r => r.Age);

    [Fact]
    public void Splits_by_team_and_names_first_team_u21_and_u18()
    {
        var teams = Split(
            new Row("U18 a", 3, 80, 17), new Row("Salah", 1, 170, 34), new Row("U21 a", 2, 110, 20),
            new Row("U18 b", 3, 90, 16), new Row("Tel", 1, 141, 21), new Row("U21 b", 2, 120, 19),
            new Row("U18 c", 3, 85, 18));

        Assert.Equal(new[] { "Erste Mannschaft", "U21", "U18" }, teams.Select(t => t.Name));
        Assert.Equal(new[] { "Salah", "Tel" }, teams[0].Members.Select(r => r.Name));
        Assert.Equal("U18 (3)", teams[2].Label);
        Assert.Equal((ulong?)3, teams[2].Address);
    }

    [Fact]
    public void Single_team_is_first_team_and_duplicate_names_are_numbered()
    {
        Assert.Equal("Erste Mannschaft", Assert.Single(Split(new Row("A", 1, 100, 30))).Name);

        var teams = Split(new Row("A", 1, 150, 28), new Row("B", 2, 100, 17), new Row("C", 3, 90, 16), new Row("D", null, 50, 25));
        Assert.Equal(new[] { "Erste Mannschaft", "U18", "U18 2", "Ohne Mannschaft" }, teams.Select(t => t.Name));
    }

    [Theory]
    [InlineData(new[] { 16, 17, 18 }, "U18")]
    [InlineData(new[] { 18, 19, 20, 21 }, "U21")]
    [InlineData(new[] { 22, 24, 30 }, "Reserve")]
    [InlineData(new int[0], "Mannschaft")]
    public void NameByAge_uses_the_median(int[] ages, string expected) =>
        Assert.Equal(expected, SquadTeams.NameByAge(ages));
}
