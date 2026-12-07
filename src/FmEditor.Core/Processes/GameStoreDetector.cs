namespace FmEditor.Core.Processes;

/// <summary>Vertriebsplattform, über die FM installiert wurde (beeinflusst Pfade, Rechte und ggf. Offsets).</summary>
public enum GameStore
{
    Unknown,
    Steam,
    Epic,
    /// <summary>Xbox/PC Game Pass (Microsoft Store): Installation unter WindowsApps oder XboxGames.</summary>
    GamePass,
}

/// <summary>Ein gefundener FM-Prozess.</summary>
public sealed record GameProcessInfo(int ProcessId, string ProcessName, string? ExecutablePath, GameStore Store)
{
    public override string ToString() => $"{ProcessName} (PID {ProcessId}, {Store})";
}

public static class GameStoreDetector
{
    public static GameStore Detect(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return GameStore.Unknown;
        }

        var path = executablePath.Replace('/', '\\');
        if (Contains(path, @"\steamapps\"))
        {
            return GameStore.Steam;
        }

        if (Contains(path, @"\Epic Games\"))
        {
            return GameStore.Epic;
        }

        if (Contains(path, @"\WindowsApps\") || Contains(path, @"\XboxGames\") || Contains(path, @"\ModifiableWindowsApps\"))
        {
            return GameStore.GamePass;
        }

        return GameStore.Unknown;
    }

    /// <summary>Vergleicht einen Prozessnamen (mit oder ohne ".exe") mit den Namen aus <c>process.names</c>.</summary>
    public static bool IsGameProcess(string processName, IReadOnlyList<string> configuredNames)
    {
        ArgumentNullException.ThrowIfNull(processName);
        ArgumentNullException.ThrowIfNull(configuredNames);
        var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName;
        return configuredNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Contains(string path, string part) => path.Contains(part, StringComparison.OrdinalIgnoreCase);
}
