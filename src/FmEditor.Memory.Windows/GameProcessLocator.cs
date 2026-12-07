using System.Diagnostics;
using System.Runtime.Versioning;
using FmEditor.Core.Processes;

namespace FmEditor.Memory.Windows;

/// <summary>Findet laufende FM-Prozesse (Steam, Epic, Game Pass) anhand der Namen aus der Offset-Datei.</summary>
[SupportedOSPlatform("windows")]
public static class GameProcessLocator
{
    public static IReadOnlyList<GameProcessInfo> FindRunning(IReadOnlyList<string> processNames)
    {
        ArgumentNullException.ThrowIfNull(processNames);
        var found = new List<GameProcessInfo>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (!GameStoreDetector.IsGameProcess(process.ProcessName, processNames))
                {
                    continue;
                }

                var path = TryGetExecutablePath(process.Id);
                found.Add(new GameProcessInfo(process.Id, process.ProcessName, path, GameStoreDetector.Detect(path)));
            }
        }

        return found;
    }

    /// <summary>Pfad der EXE; funktioniert mit minimalen Rechten auch bei Game-Pass-Installationen.</summary>
    private static unsafe string? TryGetExecutablePath(int processId)
    {
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, inheritHandle: false, processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = stackalloc char[1024];
        uint size = 1024;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
    }
}
