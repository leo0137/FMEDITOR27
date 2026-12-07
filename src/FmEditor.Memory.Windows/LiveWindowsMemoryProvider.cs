using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FmEditor.Core.Memory;
using Microsoft.Win32.SafeHandles;

namespace FmEditor.Memory.Windows;

/// <summary>
/// Echter Speicherzugriff auf einen laufenden FM-Prozess über die Win32-API.
/// Standardmäßig wird der Prozess nur mit Leserechten geöffnet (Read-Only-Modus auf Betriebssystem-Ebene).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LiveWindowsMemoryProvider : IMemoryProvider
{
    private const ulong MaxUserAddress = 0x0000_7FFF_FFFF_FFFF;

    private readonly SafeProcessHandle _handle;
    private readonly int _processId;
    private Dictionary<string, MemoryModule>? _modules;

    private LiveWindowsMemoryProvider(SafeProcessHandle handle, int processId, string processName, bool canWrite)
    {
        _handle = handle;
        _processId = processId;
        CanWrite = canWrite;
        DisplayName = $"{processName} (PID {processId}){(canWrite ? "" : " – nur lesen")}";
    }

    public string DisplayName { get; }

    public bool CanWrite { get; }

    /// <summary>Öffnet den Prozess. Ohne <paramref name="allowWrites"/> fehlen dem Handle die Schreibrechte.</summary>
    /// <exception cref="Win32Exception">Prozess nicht gefunden oder Zugriff verweigert (ggf. als Administrator starten).</exception>
    /// <exception cref="NotSupportedException">Zielprozess ist 32-bit.</exception>
    public static LiveWindowsMemoryProvider Attach(int processId, bool allowWrites = false)
    {
        var access = NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_QUERY_INFORMATION;
        if (allowWrites)
        {
            access |= NativeMethods.PROCESS_VM_WRITE | NativeMethods.PROCESS_VM_OPERATION;
        }

        var handle = NativeMethods.OpenProcess(access, inheritHandle: false, processId);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new Win32Exception(error, $"Prozess {processId} konnte nicht geöffnet werden (Fehler {error}).");
        }

        if (NativeMethods.IsWow64Process(handle, out var wow64) && wow64)
        {
            handle.Dispose();
            throw new NotSupportedException("Der Zielprozess ist 32-bit; unterstützt werden nur 64-bit-Versionen von FM.");
        }

        string name;
        try
        {
            using var process = Process.GetProcessById(processId);
            name = process.ProcessName + ".exe";
        }
        catch (ArgumentException)
        {
            name = "Prozess";
        }

        return new LiveWindowsMemoryProvider(handle, processId, name, allowWrites);
    }

    public unsafe bool TryRead(ulong address, Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return true;
        }

        if (address == 0 || address > MaxUserAddress)
        {
            return false;
        }

        fixed (byte* pointer = buffer)
        {
            return NativeMethods.ReadProcessMemory(_handle, (nuint)address, pointer, (nuint)buffer.Length, out var read)
                && read == (nuint)buffer.Length;
        }
    }

    public unsafe bool TryWrite(ulong address, ReadOnlySpan<byte> data)
    {
        if (!CanWrite || address == 0 || address > MaxUserAddress)
        {
            return false;
        }

        fixed (byte* pointer = data)
        {
            return NativeMethods.WriteProcessMemory(_handle, (nuint)address, pointer, (nuint)data.Length, out var written)
                && written == (nuint)data.Length;
        }
    }

    public MemoryModule? FindModule(string moduleName)
    {
        _modules ??= LoadModules();
        return _modules.GetValueOrDefault(moduleName);
    }

    /// <summary>Verwirft den Modul-Cache (z. B. wenn FM nachträglich DLLs lädt).</summary>
    public void RefreshModules() => _modules = null;

    public IReadOnlyList<MemoryRegion> GetReadableRegions()
    {
        var regions = new List<MemoryRegion>();
        var size = (nuint)Marshal.SizeOf<NativeMethods.MemoryBasicInformation>();
        ulong address = 0;
        while (address < MaxUserAddress && NativeMethods.VirtualQueryEx(_handle, (nuint)address, out var info, size) != 0)
        {
            if (info.State == NativeMethods.MEM_COMMIT && IsReadable(info.Protect))
            {
                regions.Add(new MemoryRegion(info.BaseAddress, info.RegionSize, IsWritable(info.Protect)));
            }

            var next = info.BaseAddress + info.RegionSize;
            if (next <= address)
            {
                break;
            }

            address = next;
        }

        return regions;
    }

    public void Dispose() => _handle.Dispose();

    private Dictionary<string, MemoryModule> LoadModules()
    {
        var modules = new Dictionary<string, MemoryModule>(StringComparer.OrdinalIgnoreCase);
        using var process = Process.GetProcessById(_processId);
        foreach (ProcessModule module in process.Modules)
        {
            modules.TryAdd(module.ModuleName, new MemoryModule(module.ModuleName, (ulong)module.BaseAddress, (ulong)module.ModuleMemorySize));
            module.Dispose();
        }

        return modules;
    }

    private static bool IsReadable(uint protect)
    {
        if ((protect & NativeMethods.PAGE_GUARD) != 0 || (protect & NativeMethods.PAGE_NOACCESS) != 0)
        {
            return false;
        }

        const uint readable = NativeMethods.PAGE_READONLY | NativeMethods.PAGE_READWRITE | NativeMethods.PAGE_WRITECOPY
            | NativeMethods.PAGE_EXECUTE_READ | NativeMethods.PAGE_EXECUTE_READWRITE | NativeMethods.PAGE_EXECUTE_WRITECOPY;
        return (protect & readable) != 0;
    }

    private static bool IsWritable(uint protect)
    {
        const uint writable = NativeMethods.PAGE_READWRITE | NativeMethods.PAGE_WRITECOPY
            | NativeMethods.PAGE_EXECUTE_READWRITE | NativeMethods.PAGE_EXECUTE_WRITECOPY;
        return (protect & writable) != 0;
    }
}
