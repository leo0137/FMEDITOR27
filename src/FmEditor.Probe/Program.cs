using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using FmEditor.Core.Graphics;
using FmEditor.Core.Loading;
using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;
using FmEditor.Core.Players;
using FmEditor.Core.Probing;
using FmEditor.Core.Structs;
using FmEditor.Memory.Windows;

namespace FmEditor.Probe;

/// <summary>
/// fmprobe – liest FM27 (oder eine Datei) ausschließlich lesend und hilft, echte Offsets zu ermitteln.
/// Schreibt nie in den Spielprozess.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var options = Options.Parse(args);
        if (options.Command is null or "hilfe" or "help" or "-h" or "--help")
        {
            PrintHelp();
            return options.Command is null ? 1 : 0;
        }

        try
        {
            if (options.Command == "prozesse")
            {
                return ListProcesses(options);
            }

            using var memory = OpenSource(options);
            Console.WriteLine($"# Quelle: {memory.DisplayName}");
            return options.Command switch
            {
                "text" => FindText(memory, options),
                "zeiger" => FindPointers(memory, options),
                "dump" => Dump(memory, options),
                "spieler" => LocatePlayer(memory, options),
                "pruefen" => CheckOffsets(memory, options),
                "grafik" => ShowGraphics(memory, options),
                _ => Fail($"Unbekannter Befehl '{options.Command}'. 'fmprobe hilfe' zeigt alle Befehle."),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OffsetConfigException or GameMemoryException
                                       or MemoryAccessException or InvalidOperationException or ArgumentException or FormatException
                                       or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return Fail(ex.Message);
        }
    }

    private static void PrintHelp() => Console.WriteLine("""
        fmprobe – Mess-Werkzeug für FMEDITOR27 (nur lesend, schreibt nie in FM)

        Quelle (eine davon, sonst wird der laufende FM-Prozess gesucht):
          --datei <pfad>        Datei lesen, z. B. entpackten Spielstand (Adressen = 0x100000000 + Datei-Offset)
          --pid <nummer>        bestimmten Prozess lesen
          --offsets <pfad>      Offset-Datei (Standard: offsets\offsets_fm27.json neben fmprobe)
          --max <n>             höchstens n Treffer ausgeben (Standard 50)

        Befehle:
          prozesse                          laufende FM-Prozesse anzeigen
          text <Text>                       Text als UTF-16 und UTF-8 suchen (IL2CPP-Strings werden erkannt)
          zeiger <0xAdresse>                Stellen finden, die auf eine Adresse zeigen
          dump <0xAdresse> [Länge]          Bereich anzeigen und deuten (Zahlen, Pointer, Strings)
          spieler <Vorname> <Nachname>      Objekte finden, die auf beide Namen zeigen (Spieler-Struct + Feldabstand)
          pruefen [Name]                    Offset-Datei anwenden: Spieler laden und Datenqualität bewerten;
                                            mit Name: alle Werte der passenden Spieler ausgeben (Abgleich mit FMRTE)
          grafik [Name] [Grafikordner]      Spielerbilder und Vereinslogos aus den FM-Grafikpaketen zuordnen
                                            (Standard: Dokumente\Sports Interactive\Football Manager 27\graphics)

        Beispiele:
          fmprobe spieler Florian Wirtz
          fmprobe dump 0x1F2A3B4C000 0x200
          fmprobe --datei save.dec text "Florian"
        """);

    private static int ListProcesses(Options options)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Fail("Prozesse lassen sich nur unter Windows lesen.");
        }

        var config = OffsetLoader.Load(options.OffsetsPath);
        var processes = GameProcessLocator.FindRunning(config.Process.Names);
        if (processes.Count == 0)
        {
            Console.WriteLine($"Kein FM-Prozess gefunden (gesucht: {string.Join(", ", config.Process.Names)}).");
            return 1;
        }

        foreach (var p in processes)
        {
            Console.WriteLine($"PID {p.ProcessId}  {p.ProcessName}  {p.Store}  {p.ExecutablePath}");
        }

        return 0;
    }

    private static IMemoryProvider OpenSource(Options options)
    {
        if (options.FilePath is { } file)
        {
            return new FileMemoryProvider(file);
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("Ohne --datei braucht fmprobe Windows und ein laufendes FM.");
        }

        return OpenProcess(options);
    }

    [SupportedOSPlatform("windows")]
    private static LiveWindowsMemoryProvider OpenProcess(Options options)
    {
        var pid = options.ProcessId;
        if (pid is null)
        {
            var config = OffsetLoader.Load(options.OffsetsPath);
            var processes = GameProcessLocator.FindRunning(config.Process.Names);
            pid = processes.Count switch
            {
                0 => throw new InvalidOperationException($"Kein FM-Prozess gefunden (gesucht: {string.Join(", ", config.Process.Names)})."),
                1 => processes[0].ProcessId,
                _ => throw new InvalidOperationException("Mehrere FM-Prozesse gefunden. Bitte mit --pid wählen ('fmprobe prozesse')."),
            };
        }

        return LiveWindowsMemoryProvider.Attach(pid.Value, allowWrites: false);
    }

    private static int FindText(IMemoryProvider memory, Options options)
    {
        var text = options.Argument(0, "Text");
        var count = 0;
        foreach (var hit in MemorySearch.FindText(memory, text).Take(options.MaxHits))
        {
            count++;
            var obj = hit.StringObject is { } o ? $"  IL2CPP-String-Objekt 0x{o:X}" : "";
            Console.WriteLine($"{hit.Encoding,-5} 0x{hit.Address:X}{FileOffset(memory, hit.Address)}{obj}");
        }

        Console.WriteLine($"# {count} Treffer");
        return 0;
    }

    private static int FindPointers(IMemoryProvider memory, Options options)
    {
        var target = ParseAddress(options.Argument(0, "Adresse"));
        var count = 0;
        foreach (var field in MemorySearch.FindPointersTo(memory, target).Take(options.MaxHits))
        {
            count++;
            Console.WriteLine($"0x{field:X}{FileOffset(memory, field)}");
        }

        Console.WriteLine($"# {count} Treffer");
        return 0;
    }

    private static int Dump(IMemoryProvider memory, Options options)
    {
        var address = ParseAddress(options.Argument(0, "Adresse"));
        var length = options.Arguments.Count > 1 ? (int)ParseAddress(options.Arguments[1]) : 0x100;
        Console.WriteLine($"# 0x{address:X}{FileOffset(memory, address)}, {length} Bytes");
        foreach (var line in MemoryInspector.Inspect(memory, address, length))
        {
            Console.WriteLine(line);
        }

        return 0;
    }

    private static int LocatePlayer(IMemoryProvider memory, Options options)
    {
        var first = options.Argument(0, "Vorname");
        var last = options.Argument(1, "Nachname");
        Console.WriteLine($"# Suche Objekte mit Pointern auf \"{first}\" und \"{last}\" (kann bei großem Speicher einige Minuten dauern) …");
        var candidates = ObjectLocator.FindObjectsReferencing(memory, first, last);
        if (candidates.Count == 0)
        {
            Console.WriteLine("Keine Kandidaten. Namen prüfen (genau wie im Spiel) oder Spieler im Spiel einmal öffnen.");
            return 1;
        }

        foreach (var c in candidates.Take(options.MaxHits))
        {
            Console.WriteLine($"Vorname-Feld 0x{c.FirstField:X}  Nachname-Feld 0x{c.SecondField:X}  Abstand {c.Distance:+#;-#;0} " +
                              $"({c.FirstText.Encoding}{(c.FirstText.StringObject is null ? "" : ", IL2CPP")})");
        }

        var best = candidates[0];
        var start = Math.Min(best.FirstField, best.SecondField) - 0x40;
        Console.WriteLine();
        Console.WriteLine($"# Umgebung des besten Kandidaten (ab 0x{start:X}):");
        foreach (var line in MemoryInspector.Inspect(memory, start, 0x200))
        {
            Console.WriteLine(line);
        }

        return 0;
    }

    private static int CheckOffsets(IMemoryProvider memory, Options options)
    {
        var config = OffsetLoader.Load(options.OffsetsPath);
        Console.WriteLine($"# Offsets: {config.Game} {config.GameVersion} (verifiziert: {(config.Verified ? "ja" : "nein")})");
        var game = new GameMemory(memory, config);
        var result = PlayerLoader.LoadAll(game, new PlayerParser(config), DateOnly.FromDateTime(DateTime.Today));
        Console.WriteLine($"{result.Players.Count} Spieler gelesen, {result.Skipped} übersprungen, {result.Duration.TotalSeconds:0.0} s.");
        Console.WriteLine(result.Quality.Summary);
        foreach (var issue in result.Quality.Issues.Take(10))
        {
            Console.WriteLine($"  {issue.Count,7}×  {issue.Check}   z. B. {issue.Example}");
        }

        foreach (var reason in result.SkipReasons)
        {
            Console.WriteLine($"  übersprungen: {reason}");
        }

        if (options.Arguments.Count > 0)
        {
            var name = string.Join(' ', options.Arguments);
            foreach (var p in result.Players.Where(p => p.DisplayName.Contains(name, StringComparison.CurrentCultureIgnoreCase)
                                                        || $"{p.FirstName} {p.LastName}".Contains(name, StringComparison.CurrentCultureIgnoreCase))
                         .Take(options.MaxHits))
            {
                Console.WriteLine();
                Console.WriteLine($"# {p.DisplayName}  ID {p.Id}  @ 0x{p.Address:X}");
                Console.WriteLine($"  Nation {p.Nationality ?? "?"}  geb. {p.DateOfBirth?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "?"}  CA {p.CurrentAbility}  PA {p.PotentialAbility}");
                Console.WriteLine($"  Verein {p.ClubName ?? "–"}  Gehalt {p.Wage?.ToString(CultureInfo.InvariantCulture) ?? "–"}  Vertrag bis {p.ContractEnd?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "–"}");
                Console.WriteLine($"  Spielpraxis {p.MatchSharpness?.ToString(CultureInfo.InvariantCulture) ?? "–"}  Frische {p.Jadedness?.ToString(CultureInfo.InvariantCulture) ?? "–"}  Kondition {p.Condition?.ToString(CultureInfo.InvariantCulture) ?? "–"}  Moral {p.Morale?.ToString(CultureInfo.InvariantCulture) ?? "–"}");
                foreach (var group in p.Attributes.GroupBy(a => a.Group))
                {
                    Console.WriteLine($"  {group.Key}: " + string.Join(", ", group.Select(a => $"{a.Label} {a.DisplayValue} ({a.RawValue})")));
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("# Stichprobe (höchste CA):");
        foreach (var p in result.Players.OrderByDescending(p => p.CurrentAbility).Take(15))
        {
            Console.WriteLine($"  {p.DisplayName,-30} {p.ClubName ?? "–",-25} CA {p.CurrentAbility,3}  PA {p.PotentialAbility,3}  " +
                              $"geb. {p.DateOfBirth?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "?"}  @ 0x{p.Address:X}");
        }

        return result.Quality.Verdict == DataQualityVerdict.Good ? 0 : 2;
    }

    private static int ShowGraphics(IMemoryProvider memory, Options options)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var root = options.Arguments.Count > 1 ? options.Arguments[1] : GraphicsIndex.FindGraphicsFolder(documents);
        if (root is null)
        {
            return Fail($"Kein Grafikordner gefunden unter {documents}\\Sports Interactive\\Football Manager 27\\graphics.");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var index = GraphicsIndex.Build(root);
        Console.WriteLine($"# Grafik: {root}");
        Console.WriteLine($"{index.PortraitCount} Spielerbilder und {index.LogoCount} Vereinslogos zugeordnet, {watch.Elapsed.TotalSeconds:0.0} s.");

        var config = OffsetLoader.Load(options.OffsetsPath);
        var result = PlayerLoader.LoadAll(new GameMemory(memory, config), new PlayerParser(config), DateOnly.FromDateTime(DateTime.Today));
        var withPortrait = result.Players.Count(p => index.FindPortrait(p.Id) is not null);
        var clubs = result.Players.Where(p => p.ClubId is not null).Select(p => p.ClubId!.Value).Distinct().ToList();
        var withLogo = clubs.Count(id => index.FindClubLogo(id) is not null);
        Console.WriteLine($"Spieler mit Bild: {withPortrait} von {result.Players.Count}. Vereine mit Logo: {withLogo} von {clubs.Count}.");

        var name = options.Arguments.Count > 0 ? options.Arguments[0] : "";
        foreach (var p in result.Players.Where(p => name.Length > 0 && p.DisplayName.Contains(name, StringComparison.CurrentCultureIgnoreCase)).Take(options.MaxHits))
        {
            Console.WriteLine();
            Console.WriteLine($"# {p.DisplayName}  ID {p.Id}  Verein {p.ClubName ?? "–"} (ID {p.ClubId?.ToString(CultureInfo.InvariantCulture) ?? "–"})");
            Console.WriteLine($"  Bild: {index.FindPortrait(p.Id) ?? "–"}");
            Console.WriteLine($"  Logo: {(p.ClubId is { } club ? index.FindClubLogo(club) : null) ?? "–"}");
        }

        return 0;
    }

    private static string FileOffset(IMemoryProvider memory, ulong address) =>
        memory is FileMemoryProvider file ? $"  (Datei-Offset 0x{file.ToFileOffset(address):X})" : "";

    private static ulong ParseAddress(string text)
    {
        var hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return ulong.TryParse(hex ? text[2..] : text, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"'{text}' ist keine Adresse (z. B. 0x1F2A3B4C000).");
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("Fehler: " + message);
        return 1;
    }
}
