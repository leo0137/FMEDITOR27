using FmEditor.Core.Memory;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Loading;

/// <summary>Fortschritt beim Laden: bisher gelesene Einträge von insgesamt.</summary>
public readonly record struct LoadProgress(int Done, int Total);

/// <summary>Ergebnis eines Ladevorgangs: lesbare Spieler, übersprungene Einträge und Datenqualität.</summary>
public sealed record PlayerLoadResult(
    IReadOnlyList<Player> Players,
    int Skipped,
    IReadOnlyList<string> SkipReasons,
    DataQualityReport Quality,
    TimeSpan Duration);

/// <summary>
/// Lädt alle Spieler robust: ein unlesbarer Eintrag wird übersprungen statt den ganzen Vorgang abzubrechen.
/// Liest über einen <see cref="PageCachedMemoryProvider"/>, damit ein Live-Prozess nicht mit
/// zehntausenden Einzelzugriffen gebremst wird. Läuft problemlos in einem Hintergrund-Thread.
/// </summary>
public static class PlayerLoader
{
    /// <summary>So viele Gründe für übersprungene Einträge werden höchstens gesammelt.</summary>
    public const int MaxSkipReasons = 10;

    public static PlayerLoadResult LoadAll(
        GameMemory game,
        PlayerParser parser,
        DateOnly today,
        IProgress<LoadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(parser);
        var started = System.Diagnostics.Stopwatch.StartNew();

        using var cache = new PageCachedMemoryProvider(game.Memory);
        var cachedGame = new GameMemory(cache, game.Config);
        var views = cachedGame.ReadCollection("players");
        var players = new List<Player>(views.Count);
        var reasons = new List<string>();
        var skipped = 0;
        var step = Math.Max(1, views.Count / 100);

        for (var i = 0; i < views.Count; i++)
        {
            if (i % step == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new LoadProgress(i, views.Count));
            }

            if (TryParse(parser, views[i], out var player, out var error))
            {
                players.Add(player);
                continue;
            }

            skipped++;
            if (reasons.Count < MaxSkipReasons)
            {
                reasons.Add($"Eintrag {i} @ 0x{views[i].Address:X}: {error}");
            }
        }

        progress?.Report(new LoadProgress(views.Count, views.Count));
        var quality = DataQualityCheck.Evaluate(players, game.Config.Structs[PlayerParser.StructName], today, skipped);
        return new PlayerLoadResult(players, skipped, reasons, quality, started.Elapsed);
    }

    /// <summary>Liest genau einen Spieler; Lesefehler werden als Text zurückgegeben statt geworfen.</summary>
    public static bool TryParse(PlayerParser parser, StructView view, out Player player, out string error)
    {
        ArgumentNullException.ThrowIfNull(parser);
        try
        {
            player = parser.Parse(view);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is MemoryAccessException or GameMemoryException or OverflowException or InvalidOperationException)
        {
            player = null!;
            error = ex.Message;
            return false;
        }
    }
}
