using System.Text.RegularExpressions;

namespace FmEditor.Core.Graphics;

/// <summary>
/// Findet Spielerbilder und Vereinslogos in den Grafikpaketen des FM-Ordners (nur lesend).
/// Grundlage sind die <c>config.xml</c> der Pakete: <c>&lt;record from="face_123" to="graphics/pictures/person/123/portrait"/&gt;</c>.
/// Wie im Spiel wird die Datei <c>from</c> im Ordner der config.xml oder in dessen Unterordnern gesucht.
/// </summary>
public sealed partial class GraphicsIndex
{
    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp"];

    private readonly List<string> _configDirs = [];
    private readonly Dictionary<int, string[]> _searchDirs = [];
    private readonly Dictionary<int, (int Dir, string From)> _portraits = [];
    private readonly Dictionary<int, (int Dir, string From)> _logos = [];
    private readonly Lock _lock = new();

    private GraphicsIndex(string root) => Root = root;

    public string Root { get; }
    public int PortraitCount => _portraits.Count;
    public int LogoCount => _logos.Count;

    /// <summary>Übliche Orte des Grafikordners unter "Dokumente\Sports Interactive". null, wenn keiner existiert.</summary>
    public static string? FindGraphicsFolder(string documentsFolder)
    {
        string[] games = ["Football Manager 27", "Football Manager 2027"];
        return games
            .Select(g => Path.Combine(documentsFolder, "Sports Interactive", g, "graphics"))
            .FirstOrDefault(Directory.Exists);
    }

    /// <summary>Liest alle config.xml unterhalb von <paramref name="root"/>. Kaputte Dateien werden übersprungen.</summary>
    public static GraphicsIndex Build(string root, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        var index = new GraphicsIndex(root);
        if (!Directory.Exists(root))
        {
            return index;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (var config in Directory.EnumerateFiles(root, "config.xml", options).Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string text;
            try
            {
                text = File.ReadAllText(config);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            index.AddConfig(Path.GetDirectoryName(config)!, text);
        }

        return index;
    }

    /// <summary>Pfad zum Spielerbild (FM-Personen-ID) oder null.</summary>
    public string? FindPortrait(int personId) => Resolve(_portraits, personId);

    /// <summary>Pfad zum Vereinslogo (FM-Vereins-ID) oder null.</summary>
    public string? FindClubLogo(int clubId) => Resolve(_logos, clubId);

    private void AddConfig(string directory, string text)
    {
        var dir = -1;
        foreach (Match match in RecordPattern().Matches(text))
        {
            if (!int.TryParse(match.Groups["id"].ValueSpan, out var id))
            {
                continue;
            }

            var target = (match.Groups["kind"].Value.ToLowerInvariant(), match.Groups["variant"].Value.ToLowerInvariant()) switch
            {
                ("person", "portrait") => _portraits,
                ("club", "logo") => _logos,
                _ => null,
            };
            if (target is null)
            {
                continue;
            }

            if (dir < 0)
            {
                _configDirs.Add(directory);
                dir = _configDirs.Count - 1;
            }

            target.TryAdd(id, (dir, match.Groups["from"].Value)); // erstes Paket gewinnt
        }
    }

    private string? Resolve(Dictionary<int, (int Dir, string From)> map, int id)
    {
        if (!map.TryGetValue(id, out var entry) || entry.From.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        foreach (var dir in SearchDirs(entry.Dir))
        {
            foreach (var extension in Extensions)
            {
                var path = Path.Combine(dir, entry.From + extension);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    private string[] SearchDirs(int dir)
    {
        lock (_lock)
        {
            if (!_searchDirs.TryGetValue(dir, out var dirs))
            {
                var root = _configDirs[dir];
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                dirs = [root, .. Directory.Exists(root) ? Directory.EnumerateDirectories(root, "*", options) : []];
                _searchDirs[dir] = dirs;
            }

            return dirs;
        }
    }

    [GeneratedRegex("""<record\s+from="(?<from>[^"]+)"\s+to="graphics/pictures/(?<kind>person|club)/(?<id>\d+)/(?<variant>\w+)"\s*/>""", RegexOptions.IgnoreCase)]
    private static partial Regex RecordPattern();
}
