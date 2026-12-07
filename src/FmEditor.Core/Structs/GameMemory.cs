using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;

namespace FmEditor.Core.Structs;

/// <summary>
/// Verbindet einen <see cref="IMemoryProvider"/> mit einer <see cref="OffsetConfig"/>:
/// löst Roots auf, liest Listen und liefert typisierte Struct-Sichten.
/// </summary>
public sealed class GameMemory(IMemoryProvider memory, OffsetConfig config)
{
    private readonly Dictionary<string, ulong> _patternCache = new(StringComparer.Ordinal);

    public IMemoryProvider Memory { get; } = memory ?? throw new ArgumentNullException(nameof(memory));
    public OffsetConfig Config { get; } = config ?? throw new ArgumentNullException(nameof(config));

    public ulong ResolveRoot(string rootName)
    {
        if (!Config.Roots.TryGetValue(rootName, out var root))
        {
            throw new KeyNotFoundException($"Root '{rootName}' ist in der Offset-Datei nicht definiert.");
        }

        var start = root.Pattern is { } pattern ? LocatePattern(root.Name, pattern) : ModuleAddress(root);
        try
        {
            return PointerChain.Resolve(Memory, start, root.Offsets);
        }
        catch (PointerChainException ex)
        {
            throw new GameMemoryException($"Root '{root.Name}' konnte nicht aufgelöst werden: {ex.Message}", ex);
        }
    }

    public IReadOnlyList<StructView> ReadCollection(string collectionName)
    {
        if (!Config.Collections.TryGetValue(collectionName, out var collection))
        {
            throw new KeyNotFoundException($"Collection '{collectionName}' ist in der Offset-Datei nicht definiert.");
        }

        var layout = Config.Structs[collection.Struct];
        try
        {
            var list = ResolveRoot(collection.Root);
            var count = Memory.Read<int>(Offset(list, collection.CountOffset));
            if (count < 0 || count > collection.MaxCount)
            {
                throw new GameMemoryException(
                    $"Collection '{collection.Name}': unplausible Anzahl {count} (erlaubt 0..{collection.MaxCount}). Offsets veraltet?");
            }

            var items = collection.ItemsPointerOffset is { } itemsOffset
                ? Memory.ReadPointer(Offset(list, itemsOffset))
                : list;
            var first = Offset(items, collection.FirstElementOffset);

            var views = new List<StructView>(count);
            for (var i = 0; i < count; i++)
            {
                if (collection.Elements == ElementStorage.Inline)
                {
                    views.Add(new StructView(this, layout, first + (ulong)i * (ulong)layout.Size));
                    continue;
                }

                var element = Memory.ReadPointer(first + (ulong)i * sizeof(ulong));
                if (element != 0)
                {
                    views.Add(new StructView(this, layout, element));
                }
            }

            return views;
        }
        catch (MemoryAccessException ex)
        {
            throw new GameMemoryException($"Collection '{collection.Name}' konnte nicht gelesen werden: {ex.Message}", ex);
        }
    }

    public StructView View(string structName, ulong address) =>
        Config.Structs.TryGetValue(structName, out var layout)
            ? new StructView(this, layout, address)
            : throw new KeyNotFoundException($"Struct '{structName}' ist in der Offset-Datei nicht definiert.");

    private ulong ModuleAddress(RootDefinition root)
    {
        var module = Memory.FindModule(root.Module!)
            ?? throw new GameMemoryException($"Root '{root.Name}': Modul '{root.Module}' ist nicht geladen.");
        return Offset(module.BaseAddress, root.BaseOffset!.Value);
    }

    private ulong LocatePattern(string rootName, PatternDefinition pattern)
    {
        if (_patternCache.TryGetValue(rootName, out var cached))
        {
            return cached;
        }

        MemoryModule? module = null;
        if (pattern.Module is not null)
        {
            module = Memory.FindModule(pattern.Module)
                ?? throw new GameMemoryException($"Root '{rootName}': Modul '{pattern.Module}' ist nicht geladen.");
        }

        var match = PatternScanner.FindFirst(Memory, BytePattern.Parse(pattern.Signature), module)
            ?? throw new GameMemoryException($"Root '{rootName}': AOB-Pattern '{pattern.Signature}' nicht gefunden. Spielversion geändert?");

        var address = pattern.Resolve == PatternResolve.RipRelative
            ? PatternScanner.ResolveRipRelative(Memory, match, pattern.OperandOffset, pattern.InstructionLength)
            : Offset(match, pattern.Adjust);
        _patternCache[rootName] = address;
        return address;
    }

    private static ulong Offset(ulong address, long offset) => unchecked(address + (ulong)offset);
}

/// <summary>Spielspeicher passt nicht zur Offset-Datei (falsche Version, Spiel nicht geladen, ...).</summary>
public sealed class GameMemoryException(string message, Exception? inner = null) : Exception(message, inner);
