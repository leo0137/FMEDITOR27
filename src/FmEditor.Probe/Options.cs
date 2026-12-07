using System.Globalization;

namespace FmEditor.Probe;

/// <summary>Einfache Kommandozeilen-Auswertung: Optionen mit "--name wert", danach Befehl und Argumente.</summary>
internal sealed class Options
{
    public string? Command { get; private set; }
    public List<string> Arguments { get; } = [];
    public string? FilePath { get; private set; }
    public int? ProcessId { get; private set; }
    public string OffsetsPath { get; private set; } = Path.Combine(AppContext.BaseDirectory, "offsets", "offsets_fm27.json");
    public int MaxHits { get; private set; } = 50;

    public static Options Parse(IReadOnlyList<string> args)
    {
        var options = new Options();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string Next() => i + 1 < args.Count ? args[++i] : throw new ArgumentException($"Wert für {arg} fehlt.");
            switch (arg)
            {
                case "--datei":
                    options.FilePath = Next();
                    break;
                case "--pid":
                    options.ProcessId = int.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                case "--offsets":
                    options.OffsetsPath = Next();
                    break;
                case "--max":
                    options.MaxHits = int.Parse(Next(), CultureInfo.InvariantCulture);
                    break;
                default:
                    if (options.Command is null)
                    {
                        options.Command = arg.ToLowerInvariant();
                    }
                    else
                    {
                        options.Arguments.Add(arg);
                    }

                    break;
            }
        }

        return options;
    }

    public string Argument(int index, string name) =>
        index < Arguments.Count ? Arguments[index] : throw new ArgumentException($"{name} fehlt.");
}
