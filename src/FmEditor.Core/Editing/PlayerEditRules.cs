using FmEditor.Core.Players;

namespace FmEditor.Core.Editing;

/// <summary>Fachliche Plausibilitätsprüfungen nach einer Änderung (Warnungen, keine Sperren).</summary>
public static class PlayerEditRules
{
    public static IReadOnlyList<string> Check(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        var warnings = new List<string>();
        if (player.CurrentAbility > player.PotentialAbility)
        {
            warnings.Add($"CA ({player.CurrentAbility}) ist größer als PA ({player.PotentialAbility}). FM kann das beim nächsten Update korrigieren.");
        }

        return warnings;
    }
}
