using FmEditor.Core.Players;

namespace FmEditor.Core.Loading;

/// <summary>Ergebnis eines Abgleichs: weiter vorhandene Zeilen mit neuem Stand, neue und weggefallene Spieler.</summary>
public sealed record PlayerListMergeResult<TRow>(
    IReadOnlyList<(TRow Row, Player Fresh)> Kept,
    IReadOnlyList<Player> Added,
    IReadOnlyList<TRow> Removed);

/// <summary>
/// Gleicht eine bestehende Spielerliste mit einem frischen Ladevorgang ab. Das Spiel legt laufend neue Spieler an
/// (Regens aus der Jugend-Intake) und entfernt andere (Karriereende). Ein Spieler gilt als derselbe, wenn Adresse
/// und ID übereinstimmen; nur die Adresse reicht nicht, weil das Spiel freigegebenen Speicher neu vergeben kann.
/// </summary>
public static class PlayerListMerge
{
    public static PlayerListMergeResult<TRow> Merge<TRow>(
        IReadOnlyList<TRow> existing,
        Func<TRow, Player> playerOf,
        IReadOnlyList<Player> fresh)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(playerOf);
        ArgumentNullException.ThrowIfNull(fresh);

        var freshByKey = new Dictionary<(ulong Address, int Id), Player>(fresh.Count);
        foreach (var player in fresh)
        {
            freshByKey.TryAdd((player.Address, player.Id), player);
        }

        var kept = new List<(TRow, Player)>(existing.Count);
        var removed = new List<TRow>();
        foreach (var row in existing)
        {
            var old = playerOf(row);
            if (freshByKey.Remove((old.Address, old.Id), out var player))
            {
                kept.Add((row, player));
            }
            else
            {
                removed.Add(row);
            }
        }

        // Was übrig bleibt, ist neu. Reihenfolge wie im frischen Ladevorgang.
        var added = fresh.Where(p => freshByKey.Remove((p.Address, p.Id))).ToList();
        return new PlayerListMergeResult<TRow>(kept, added, removed);
    }
}
