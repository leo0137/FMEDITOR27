using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Editing;

/// <summary>Ergebnis eines Presets: wie viele Felder tatsächlich geändert wurden.</summary>
public sealed record PresetResult(string Name, int ChangedFields);

/// <summary>
/// Vordefinierte Mehrfach-Änderungen wie die Presets in FMRTE. Jedes Feld wird einzeln über die
/// <see cref="MemoryEditSession"/> geschrieben (Bereichsprüfung, Rücklesen, Undo). Fehlt ein Feld im Layout,
/// wird es übersprungen.
/// </summary>
public static class PlayerPresets
{
    /// <summary>Attributgruppen, die "Attribute setzen" verändert (Persönlichkeit und versteckte Werte bleiben).</summary>
    public static readonly IReadOnlyList<string> PlayingGroups = ["technical", "mental", "physical"];

    private static readonly string[] WonderkidMaxFields = ["determination", "professionalism", "ambition", "consistency", "importantMatches"];

    /// <summary>Moral auf den Höchstwert.</summary>
    public static PresetResult Inspire(MemoryEditSession session, StructView player) =>
        Run("Inspire", session, player, edits => edits.Max("morale"));

    /// <summary>Kondition und Spielpraxis auf Maximum, Frische (Jadedness) auf 0, falls der Spieler müde ist.</summary>
    public static PresetResult FitUp(MemoryEditSession session, StructView player) =>
        Run("Fit machen", session, player, edits =>
        {
            edits.Max("condition");
            edits.Max("matchSharpness");
            if (player.HasField("jadedness") && player.ReadInteger("jadedness") > 0)
            {
                edits.Raw("jadedness", 0);
            }
        });

    /// <summary>
    /// Alle Technik-, Mental- und Physis-Attribute auf <paramref name="value"/> (1–20). Torwartwerte nur, wenn
    /// <paramref name="includeGoalkeeping"/> gesetzt ist.
    /// </summary>
    public static PresetResult SetPlayingAttributes(MemoryEditSession session, StructView player, int value, bool includeGoalkeeping)
    {
        if (value is < MemoryEditSession.DisplayMin or > MemoryEditSession.DisplayMax)
        {
            throw new EditValidationException($"Attributwert {value} liegt außerhalb von 1–20.");
        }

        IReadOnlyList<string> groups = includeGoalkeeping ? [.. PlayingGroups, "goalkeeping"] : PlayingGroups;
        return Run($"Attribute auf {value}", session, player, edits =>
        {
            foreach (var field in player.Layout.Fields.Values.Where(f => f.Group is { } g && groups.Contains(g)))
            {
                edits.Display(field.Name, value);
            }
        });
    }

    /// <summary>
    /// "Wunderkind": PA auf Maximum, Entschlossenheit, Professionalität, Ehrgeiz, Beständigkeit und Wichtige Spiele auf 20,
    /// Verletzungsanfälligkeit auf 1.
    /// </summary>
    public static PresetResult MakeWonderkid(MemoryEditSession session, StructView player) =>
        Run("Wunderkind", session, player, edits =>
        {
            edits.Max("potentialAbility");
            foreach (var field in WonderkidMaxFields)
            {
                edits.Display(field, MemoryEditSession.DisplayMax);
            }

            edits.Display("injuryProneness", MemoryEditSession.DisplayMin);
        });

    private static PresetResult Run(string name, MemoryEditSession session, StructView player, Action<Edits> apply)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(player);
        var edits = new Edits(session, player);
        apply(edits);
        return new PresetResult(name, edits.Changed);
    }

    /// <summary>Sammelt die Einzeländerungen eines Presets und zählt, was wirklich geschrieben wurde.</summary>
    private sealed class Edits(MemoryEditSession session, StructView player)
    {
        public int Changed { get; private set; }

        public void Max(string field)
        {
            if (player.HasField(field))
            {
                Raw(field, MaxOf(player.Field(field)));
            }
        }

        public void Raw(string field, long value)
        {
            if (player.HasField(field) && player.ReadInteger(field) != value)
            {
                Count(session.SetInteger(player, field, value));
            }
        }

        public void Display(string field, int value)
        {
            if (player.HasField(field))
            {
                Count(session.SetDisplayValue(player, field, value));
            }
        }

        private void Count(MemoryEdit? edit) => Changed += edit is null ? 0 : 1;

        private static long MaxOf(FieldDefinition field)
        {
            var (_, typeMax) = FieldCodec.RangeOf(field.Type);
            return Math.Min(typeMax, field.Max ?? typeMax);
        }
    }
}
