using FmEditor.Core.Loading;
using FmEditor.Core.Players;

namespace FmEditor.Core.Tests.Loading;

public class PlayerListMergeTests
{
    private static Player P(ulong address, int id, string name = "X", int ca = 100) => new()
    {
        Address = address,
        Id = id,
        FirstName = name,
        LastName = "",
        CurrentAbility = ca,
        PotentialAbility = 150,
    };

    private sealed class Row(Player player)
    {
        public Player Player { get; } = player;
    }

    private static PlayerListMergeResult<Row> Merge(IEnumerable<Player> existing, IEnumerable<Player> fresh) =>
        PlayerListMerge.Merge(existing.Select(p => new Row(p)).ToList(), r => r.Player, fresh.ToList());

    [Fact]
    public void A_new_regen_in_the_fresh_load_is_reported_as_added()
    {
        var result = Merge([P(0x1000, 1), P(0x2000, 2)], [P(0x1000, 1), P(0x2000, 2), P(0x3000, 2002175511, "Abdallah")]);

        Assert.Equal(2, result.Kept.Count);
        var added = Assert.Single(result.Added);
        Assert.Equal(2002175511, added.Id);
        Assert.Empty(result.Removed);
    }

    [Fact]
    public void Kept_rows_are_the_same_row_objects_with_the_fresh_snapshot()
    {
        var existing = new List<Row> { new(P(0x1000, 1, ca: 100)) };

        var result = PlayerListMerge.Merge(existing, r => r.Player, [P(0x1000, 1, ca: 120)]);

        var (row, fresh) = Assert.Single(result.Kept);
        Assert.Same(existing[0], row);
        Assert.Equal(120, fresh.CurrentAbility);
    }

    [Fact]
    public void A_player_missing_from_the_fresh_load_is_reported_as_removed()
    {
        var result = Merge([P(0x1000, 1), P(0x2000, 2)], [P(0x1000, 1)]);

        Assert.Equal(2, Assert.Single(result.Removed).Player.Id);
        Assert.Empty(result.Added);
    }

    [Fact]
    public void A_reused_address_with_another_id_counts_as_removed_and_added()
    {
        var result = Merge([P(0x1000, 1, "Alt")], [P(0x1000, 99, "Neu")]);

        Assert.Empty(result.Kept);
        Assert.Equal("Alt", Assert.Single(result.Removed).Player.FirstName);
        Assert.Equal("Neu", Assert.Single(result.Added).FirstName);
    }

    [Fact]
    public void Added_players_keep_the_order_of_the_fresh_load_and_duplicates_count_once()
    {
        var result = Merge([], [P(0x3000, 3), P(0x1000, 1), P(0x3000, 3)]);

        Assert.Equal([3, 1], result.Added.Select(p => p.Id));
    }
}
