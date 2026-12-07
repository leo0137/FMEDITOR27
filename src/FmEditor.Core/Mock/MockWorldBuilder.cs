using System.Globalization;
using System.Text;
using System.Text.Json;
using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Mock;

/// <summary>
/// Baut aus einer lesbaren Testdatei (<c>mock_world.json</c>) einen simulierten FM-Adressraum,
/// der exakt dem Layout der Offset-Datei folgt – inklusive Modul, Pointer-Kette, Listen und Strings.
/// </summary>
/// <remarks>
/// Format: <c>{ "objects": { "&lt;StructName&gt;": [ { "&lt;feld&gt;": wert, ... } ] } }</c>.
/// Werte sind Rohwerte wie im Speicher; Pointer-Felder mit <c>struct</c> referenzieren das Zielobjekt über dessen <c>id</c>.
/// </remarks>
public static class MockWorldBuilder
{
    public const ulong HeapBase = 0x0000_0200_0000_0000;
    public const ulong FirstModuleBase = 0x0000_7FF6_0000_0000;
    private const ulong ModuleSpacing = 0x1000_0000;
    private const ulong PageSize = 0x1000;

    public static MockMemoryProvider FromFile(string path, OffsetConfig config) =>
        FromJson(File.ReadAllText(path), config, $"Mock: {Path.GetFileName(path)}");

    public static MockMemoryProvider FromJson(string json, OffsetConfig config, string displayName = "Mock")
    {
        ArgumentNullException.ThrowIfNull(config);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new MockWorldException($"Mock-Datei ist kein gültiges JSON: {ex.Message}", ex);
        }

        using (document)
        {
            return new Builder(config, displayName).Build(document.RootElement);
        }
    }

    private sealed class Builder(OffsetConfig config, string displayName)
    {
        private readonly MockHeap _heap = new(HeapBase);
        private readonly Dictionary<string, List<(ulong Address, JsonElement Data)>> _objects = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Struct, long Id), ulong> _byId = [];
        private readonly Dictionary<string, Dictionary<ulong, ulong>> _moduleSlots = new(StringComparer.OrdinalIgnoreCase);

        public MockMemoryProvider Build(JsonElement root)
        {
            if (!root.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object)
            {
                throw new MockWorldException("Mock-Datei braucht ein Objekt 'objects'.");
            }

            AllocateObjects(objects);
            foreach (var (structName, items) in _objects)
            {
                foreach (var (address, data) in items)
                {
                    WriteObject(config.Structs[structName], address, data);
                }
            }

            foreach (var collection in config.Collections.Values)
            {
                if (_objects.TryGetValue(collection.Struct, out var items))
                {
                    var list = BuildList(collection, items.Select(i => i.Address).ToList());
                    BuildRoot(config.Roots[collection.Root], list);
                }
            }

            return CreateProvider();
        }

        private void AllocateObjects(JsonElement objects)
        {
            foreach (var group in objects.EnumerateObject())
            {
                if (!config.Structs.TryGetValue(group.Name, out var layout))
                {
                    throw new MockWorldException($"Struct '{group.Name}' aus der Mock-Datei gibt es in der Offset-Datei nicht.");
                }

                var list = new List<(ulong, JsonElement)>();
                foreach (var item in group.Value.EnumerateArray())
                {
                    var address = _heap.Allocate((int)layout.Size);
                    list.Add((address, item));
                    if (item.TryGetProperty("id", out var id) && id.TryGetInt64(out var idValue))
                    {
                        _byId[(group.Name, idValue)] = address;
                    }
                }

                _objects[group.Name] = list;
            }
        }

        private void WriteObject(StructLayout layout, ulong address, JsonElement data)
        {
            foreach (var property in data.EnumerateObject())
            {
                var where = $"{layout.Name}.{property.Name}";
                if (!layout.Fields.TryGetValue(property.Name, out var field))
                {
                    throw new MockWorldException($"{where}: Feld ist in der Offset-Datei nicht definiert.");
                }

                try
                {
                    var bytes = Encode(field, property.Value);
                    if (bytes is not null)
                    {
                        _heap.Write(address + (ulong)field.Offset, bytes);
                    }
                }
                catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentOutOfRangeException or KeyNotFoundException)
                {
                    throw new MockWorldException($"{where}: {ex.Message}", ex);
                }
            }
        }

        private byte[]? Encode(FieldDefinition field, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                return null; // bleibt 0 / Nullpointer
            }

            switch (field.Type)
            {
                case FieldType.String:
                    return EncodeString(field, value.GetString() ?? "");
                case FieldType.Date:
                    var text = value.GetString() ?? "";
                    return FieldCodec.EncodeDate(DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                case FieldType.Pointer:
                    if (field.Struct is null)
                    {
                        return BitConverter.GetBytes(value.GetUInt64());
                    }

                    var id = value.GetInt64();
                    return _byId.TryGetValue((field.Struct, id), out var target)
                        ? BitConverter.GetBytes(target)
                        : throw new KeyNotFoundException($"Kein {field.Struct} mit id {id}.");
                case FieldType.Bool:
                    return FieldCodec.EncodeInteger(field.Type, value.GetBoolean() ? 1 : 0);
                default:
                    return FieldCodec.EncodeNumber(field.Type, value.GetDouble());
            }
        }

        private byte[] EncodeString(FieldDefinition field, string text)
        {
            var encoding = field.Encoding ?? config.Strings.Encoding;
            switch (encoding)
            {
                case StringEncoding.Utf8Inline:
                    var inline = Encoding.UTF8.GetBytes(text + "\0");
                    return inline.Length <= field.MaxLength
                        ? inline
                        : throw new ArgumentOutOfRangeException(nameof(text), $"Text länger als maxLength {field.MaxLength}.");
                case StringEncoding.Il2CppString:
                    var chars = Encoding.Unicode.GetBytes(text);
                    var obj = _heap.Allocate(MemoryReader.Il2CppStringCharsOffset + chars.Length + 2);
                    _heap.Write(obj + MemoryReader.Il2CppStringLengthOffset, BitConverter.GetBytes(text.Length));
                    _heap.Write(obj + MemoryReader.Il2CppStringCharsOffset, chars);
                    return BitConverter.GetBytes(obj);
                case StringEncoding.Utf8Pointer:
                    return BitConverter.GetBytes(AllocateBytes(Encoding.UTF8.GetBytes(text + "\0")));
                case StringEncoding.Utf16Pointer:
                    return BitConverter.GetBytes(AllocateBytes(Encoding.Unicode.GetBytes(text + "\0")));
                default:
                    throw new InvalidOperationException($"Unbekannte String-Kodierung {encoding}.");
            }
        }

        private ulong AllocateBytes(byte[] bytes)
        {
            var address = _heap.Allocate(bytes.Length);
            _heap.Write(address, bytes);
            return address;
        }

        /// <summary>Legt Listen-Objekt und Element-Array gemäß CollectionDefinition an; liefert die Listen-Adresse.</summary>
        private ulong BuildList(CollectionDefinition collection, List<ulong> elements)
        {
            if (collection.Elements != ElementStorage.Pointer)
            {
                throw new MockWorldException($"Collection '{collection.Name}': der Mock unterstützt nur elements = pointer.");
            }

            var arraySize = (int)collection.FirstElementOffset + elements.Count * sizeof(ulong);
            var headerSize = (int)Math.Max(collection.CountOffset + 4, (collection.ItemsPointerOffset ?? 0) + 8);
            ulong list;
            ulong array;
            if (collection.ItemsPointerOffset is { } itemsOffset)
            {
                list = _heap.Allocate(headerSize);
                array = _heap.Allocate(arraySize);
                _heap.Write(list + (ulong)itemsOffset, BitConverter.GetBytes(array));
            }
            else
            {
                list = array = _heap.Allocate(Math.Max(headerSize, arraySize));
            }

            _heap.Write(list + (ulong)collection.CountOffset, BitConverter.GetBytes(elements.Count));
            for (var i = 0; i < elements.Count; i++)
            {
                _heap.Write(array + (ulong)collection.FirstElementOffset + (ulong)(i * sizeof(ulong)), BitConverter.GetBytes(elements[i]));
            }

            return list;
        }

        /// <summary>
        /// Baut die Pointer-Kette rückwärts: für Offsets [o1..on] und Ziel T gilt
        /// A(n) = T - o(n); für k &lt; n wird ein Slot P mit *P = A(k+1) angelegt und A(k) = P - o(k).
        /// A(1) landet im Modul bei module + baseOffset.
        /// </summary>
        private void BuildRoot(RootDefinition root, ulong target)
        {
            if (root.Pattern is not null)
            {
                throw new MockWorldException($"Root '{root.Name}': AOB-Roots werden vom Mock-Builder (noch) nicht erzeugt.");
            }

            if (root.Offsets.Count == 0)
            {
                throw new MockWorldException($"Root '{root.Name}': der Mock braucht mindestens einen Offset in der Kette.");
            }

            var next = unchecked(target - (ulong)root.Offsets[^1]);
            for (var k = root.Offsets.Count - 2; k >= 0; k--)
            {
                var slot = _heap.Allocate(sizeof(ulong));
                _heap.Write(slot, BitConverter.GetBytes(next));
                next = unchecked(slot - (ulong)root.Offsets[k]);
            }

            if (!_moduleSlots.TryGetValue(root.Module!, out var slots))
            {
                _moduleSlots[root.Module!] = slots = [];
            }

            slots[(ulong)root.BaseOffset!.Value] = next;
        }

        private MockMemoryProvider CreateProvider()
        {
            var memory = new MockMemoryProvider(displayName);
            memory.MapRegion(HeapBase, _heap.ToArray());

            var moduleNames = _moduleSlots.Keys.Append(config.Process.MainModule).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            for (var i = 0; i < moduleNames.Count; i++)
            {
                var name = moduleNames[i];
                var moduleBase = FirstModuleBase + (ulong)i * ModuleSpacing;
                var slots = _moduleSlots.GetValueOrDefault(name) ?? [];
                var end = slots.Count == 0 ? PageSize : AlignUp(slots.Keys.Max() + sizeof(ulong), PageSize);
                memory.RegisterModule(name, moduleBase, end);
                if (slots.Count == 0)
                {
                    continue;
                }

                // Nur den Bereich mit den Root-Slots einblenden (statt eines 40-MB-Images).
                var start = slots.Keys.Min() & ~(PageSize - 1);
                var data = new byte[end - start];
                foreach (var (offset, value) in slots)
                {
                    BitConverter.GetBytes(value).CopyTo(data, (int)(offset - start));
                }

                memory.MapRegion(moduleBase + start, data);
            }

            return memory;
        }

        private static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) & ~(alignment - 1);
    }

    /// <summary>Einfacher Bump-Allocator, der am Ende als eine Region eingeblendet wird.</summary>
    private sealed class MockHeap(ulong baseAddress)
    {
        private byte[] _buffer = new byte[64 * 1024];
        private int _used;

        public ulong Allocate(int size)
        {
            var offset = (_used + 15) & ~15;
            var needed = offset + Math.Max(size, 1);
            if (needed > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Max(needed, _buffer.Length * 2));
            }

            _used = needed;
            return baseAddress + (ulong)offset;
        }

        public void Write(ulong address, ReadOnlySpan<byte> data) => data.CopyTo(_buffer.AsSpan((int)(address - baseAddress)));

        public byte[] ToArray() => _buffer.AsSpan(0, Math.Max(_used, 16)).ToArray();
    }
}

/// <summary>Die Mock-Datei passt nicht zur Offset-Datei oder enthält ungültige Werte.</summary>
public sealed class MockWorldException(string message, Exception? inner = null) : Exception(message, inner);
