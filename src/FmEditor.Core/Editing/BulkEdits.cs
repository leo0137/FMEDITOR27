using FmEditor.Core.Memory;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Editing;

/// <summary>Ergebnis einer Massenaktion über mehrere Spieler.</summary>
/// <param name="Players">Anzahl Spieler, auf die die Aktion angewendet wurde.</param>
/// <param name="ChangedPlayers">Spieler, bei denen mindestens ein Wert geändert wurde.</param>
/// <param name="ChangedFields">Geänderte Werte insgesamt.</param>
/// <param name="Skipped">Spieler, bei denen die Aktion nicht möglich war (z. B. kein Vertrag), mit Grund.</param>
public sealed record BulkResult(int Players, int ChangedPlayers, int ChangedFields, IReadOnlyList<string> Skipped);

/// <summary>
/// Wendet eine Änderung auf viele Spieler an (Kader-Massenaktionen wie in FMRTE). Ein Spieler, bei dem die Aktion
/// nicht passt (ungültiger Wert, kein Vertrag, nicht lesbar), wird übersprungen; die anderen laufen weiter.
/// Ist der Schreibmodus aus, bricht die Aktion sofort ab.
/// </summary>
public static class BulkEdits
{
    /// <param name="edit">Änderung für einen Spieler; liefert die Zahl der geänderten Werte.</param>
    /// <param name="nameOf">Name für die Liste der übersprungenen Spieler.</param>
    public static BulkResult Apply(IEnumerable<StructView> players, Func<StructView, int> edit, Func<StructView, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(nameOf);
        int count = 0, changedPlayers = 0, changedFields = 0;
        var skipped = new List<string>();
        foreach (var player in players)
        {
            count++;
            try
            {
                var changed = edit(player);
                changedFields += changed;
                changedPlayers += changed > 0 ? 1 : 0;
            }
            catch (Exception ex) when (ex is EditValidationException or MemoryAccessException)
            {
                skipped.Add($"{nameOf(player)}: {ex.Message}");
            }
        }

        return new BulkResult(count, changedPlayers, changedFields, skipped);
    }

    /// <summary>Für Aktionen, die genau eine Änderung liefern (z. B. Vertrag verlängern).</summary>
    public static int Count(MemoryEdit? edit) => edit is null ? 0 : 1;
}
