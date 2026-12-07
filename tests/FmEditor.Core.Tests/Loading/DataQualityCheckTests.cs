using FmEditor.Core.Loading;
using FmEditor.Core.Players;

namespace FmEditor.Core.Tests.Loading;

public class DataQualityCheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly FmEditor.Core.Offsets.StructLayout Layout = TestConfigs.Shipped.Structs["Player"];

    private static Player Valid(int id) => new()
    {
        Address = 0x1000 + (ulong)id,
        Id = id,
        FirstName = "Jonas",
        LastName = "Brenner",
        DateOfBirth = new DateOnly(2004, 5, 13),
        CurrentAbility = 140,
        PotentialAbility = 170,
        Condition = 9000,
        Morale = 60,
        Attributes = [new PlayerAttribute("finishing", "Abschluss", "technical", 78, 16)],
    };

    private static Player Garbage(int id) => Valid(id) with
    {
        FirstName = "\u0001\u0002",
        LastName = "",
        CurrentAbility = -3000,
        PotentialAbility = 31000,
        DateOfBirth = null,
    };

    [Fact]
    public void Valid_player_has_no_problems()
    {
        Assert.Empty(DataQualityCheck.Check(Valid(1), Layout, Today));
    }

    [Fact]
    public void Garbage_player_reports_name_range_and_date_problems()
    {
        var problems = DataQualityCheck.Check(Garbage(1), Layout, Today);

        Assert.Contains("Kein lesbarer Name", problems);
        Assert.Contains(problems, p => p.StartsWith("Current Ability", StringComparison.Ordinal));
        Assert.Contains("Geburtsdatum unlesbar", problems);
    }

    [Fact]
    public void Attribute_outside_configured_range_is_reported()
    {
        var player = Valid(1) with { Attributes = [new PlayerAttribute("finishing", "Abschluss", "technical", 250, 20)] };

        Assert.Contains("Attribut außerhalb des Wertebereichs", DataQualityCheck.Check(player, Layout, Today));
    }

    [Fact]
    public void All_valid_players_give_a_good_verdict()
    {
        var report = DataQualityCheck.Evaluate(Enumerable.Range(1, 100).Select(Valid).ToList(), Layout, Today);

        Assert.Equal(DataQualityVerdict.Good, report.Verdict);
        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Mostly_garbage_means_offsets_are_likely_wrong()
    {
        var players = Enumerable.Range(1, 10).Select(Valid).Concat(Enumerable.Range(11, 90).Select(Garbage)).ToList();

        var report = DataQualityCheck.Evaluate(players, Layout, Today);

        Assert.Equal(DataQualityVerdict.OffsetsLikelyWrong, report.Verdict);
        Assert.Equal(10, report.Plausible);
        Assert.Contains("Offsets", report.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_few_problems_are_questionable()
    {
        var players = Enumerable.Range(1, 90).Select(Valid).Concat(Enumerable.Range(91, 10).Select(Garbage)).ToList();

        Assert.Equal(DataQualityVerdict.Questionable, DataQualityCheck.Evaluate(players, Layout, Today).Verdict);
    }

    [Fact]
    public void Duplicate_ids_and_skipped_entries_count_against_quality()
    {
        var players = new List<Player> { Valid(1), Valid(1), Valid(2) };

        var report = DataQualityCheck.Evaluate(players, Layout, Today, skipped: 1);

        Assert.Equal(4, report.Total);
        Assert.Equal(1, report.Plausible);
        Assert.Contains(report.Issues, i => i.Check == "Doppelte Spieler-ID" && i.Count == 2);
        Assert.Contains(report.Issues, i => i.Check == "Eintrag nicht lesbar" && i.Count == 1);
    }

    [Fact]
    public void Empty_input_is_reported_as_empty()
    {
        Assert.Equal(DataQualityVerdict.Empty, DataQualityCheck.Evaluate([], Layout, Today).Verdict);
    }
}
