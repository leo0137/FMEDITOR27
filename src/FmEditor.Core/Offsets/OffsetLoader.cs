using System.Text.Json;
using System.Text.Json.Serialization;
using FmEditor.Core.Memory;

namespace FmEditor.Core.Offsets;

/// <summary>Lädt und validiert <c>offsets_*.json</c>. Alle Fehler werden gesammelt gemeldet.</summary>
public static class OffsetLoader
{
    public const int SupportedSchemaVersion = 1;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static OffsetConfig Load(string path) => Parse(File.ReadAllText(path));

    public static OffsetConfig Parse(string json)
    {
        OffsetConfig? raw;
        try
        {
            raw = JsonSerializer.Deserialize<OffsetConfig>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new OffsetConfigException([$"JSON-Fehler: {ex.Message}"]);
        }

        if (raw is null)
        {
            throw new OffsetConfigException(["Datei ist leer."]);
        }

        var config = WithNames(raw);
        var errors = Validate(config);
        return errors.Count == 0 ? config : throw new OffsetConfigException(errors);
    }

    /// <summary>Überträgt die Dictionary-Schlüssel in die Name-Eigenschaften.</summary>
    private static OffsetConfig WithNames(OffsetConfig config) => config with
    {
        Roots = config.Roots.ToDictionary(kv => kv.Key, kv => kv.Value with { Name = kv.Key }),
        Collections = config.Collections.ToDictionary(kv => kv.Key, kv => kv.Value with { Name = kv.Key }),
        Structs = config.Structs.ToDictionary(
            kv => kv.Key,
            kv => kv.Value with
            {
                Name = kv.Key,
                Fields = kv.Value.Fields.ToDictionary(f => f.Key, f => f.Value with { Name = f.Key }),
            }),
    };

    private static List<string> Validate(OffsetConfig config)
    {
        var errors = new List<string>();

        if (config.SchemaVersion != SupportedSchemaVersion)
        {
            errors.Add($"schemaVersion {config.SchemaVersion} wird nicht unterstützt (erwartet {SupportedSchemaVersion}).");
        }

        if (config.Process.Names.Count == 0)
        {
            errors.Add("process.names muss mindestens einen Prozessnamen enthalten.");
        }

        if (config.Strings.MaxLength <= 0)
        {
            errors.Add("strings.maxLength muss > 0 sein.");
        }

        foreach (var root in config.Roots.Values)
        {
            ValidateRoot(root, errors);
        }

        foreach (var collection in config.Collections.Values)
        {
            if (!config.Roots.ContainsKey(collection.Root))
            {
                errors.Add($"Collection '{collection.Name}': Root '{collection.Root}' existiert nicht.");
            }

            if (!config.Structs.ContainsKey(collection.Struct))
            {
                errors.Add($"Collection '{collection.Name}': Struct '{collection.Struct}' existiert nicht.");
            }

            if (collection.MaxCount <= 0)
            {
                errors.Add($"Collection '{collection.Name}': maxCount muss > 0 sein.");
            }
        }

        foreach (var layout in config.Structs.Values)
        {
            if (layout.Size <= 0)
            {
                errors.Add($"Struct '{layout.Name}': size muss > 0 sein.");
            }

            foreach (var variant in layout.Variants)
            {
                if (string.IsNullOrWhiteSpace(variant.Module))
                {
                    errors.Add($"Struct '{layout.Name}', Variante '{variant.Name}': module fehlt.");
                }

                foreach (var (baseName, text) in variant.Bases)
                {
                    if (!HexNumber.TryParse(text, out _))
                    {
                        errors.Add($"Struct '{layout.Name}', Variante '{variant.Name}': Basis '{baseName}' = '{text}' ist keine Zahl.");
                    }
                }
            }

            foreach (var field in layout.Fields.Values)
            {
                ValidateField(config, layout, field, errors);
            }
        }

        return errors;
    }

    private static void ValidateRoot(RootDefinition root, List<string> errors)
    {
        var hasModule = root.Module is not null || root.BaseOffset is not null;
        var hasPattern = root.Pattern is not null;
        if (hasModule == hasPattern)
        {
            errors.Add($"Root '{root.Name}': genau eines von (module + baseOffset) oder pattern angeben.");
            return;
        }

        if (hasModule && (string.IsNullOrWhiteSpace(root.Module) || root.BaseOffset is null))
        {
            errors.Add($"Root '{root.Name}': module und baseOffset müssen beide gesetzt sein.");
        }

        if (root.Pattern is { } pattern)
        {
            try
            {
                BytePattern.Parse(pattern.Signature);
            }
            catch (FormatException ex)
            {
                errors.Add($"Root '{root.Name}': {ex.Message}");
            }

            if (pattern.Resolve == PatternResolve.RipRelative && (pattern.OperandOffset <= 0 || pattern.InstructionLength < pattern.OperandOffset + 4))
            {
                errors.Add($"Root '{root.Name}': ripRelative braucht operandOffset > 0 und instructionLength >= operandOffset + 4.");
            }
        }
    }

    private static void ValidateField(OffsetConfig config, StructLayout layout, FieldDefinition field, List<string> errors)
    {
        var where = $"{layout.Name}.{field.Name}";

        if (field.Offset < 0)
        {
            errors.Add($"{where}: offset darf nicht negativ sein.");
            return;
        }

        if (field.Type == FieldType.String && field.Encoding == StringEncoding.Utf8Inline && field.MaxLength is not > 0)
        {
            errors.Add($"{where}: utf8Inline-Strings brauchen maxLength (Puffergröße in Bytes).");
            return;
        }

        if (field.Indirection < 1 || (field.Indirection > 1 && field.Type != FieldType.String))
        {
            errors.Add($"{where}: indirection muss ≥ 1 sein und ist nur bei Strings erlaubt.");
        }

        if (field.Path.Count > 0 && field.Type != FieldType.Pointer)
        {
            errors.Add($"{where}: path ist nur bei type 'pointer' erlaubt.");
        }

        if (field.DayBase is not (0 or 1))
        {
            errors.Add($"{where}: dayBase muss 0 oder 1 sein.");
        }

        if (field.Base is { } baseName)
        {
            if (layout.Variants.Count == 0 || layout.Variants.Any(v => !v.Bases.ContainsKey(baseName)))
            {
                errors.Add($"{where}: Basis '{baseName}' muss in jeder Variante von '{layout.Name}' definiert sein.");
            }
        }
        else if (field.Offset + field.ByteSize > layout.Size)
        {
            errors.Add($"{where}: Feld (0x{field.Offset:X} + {field.ByteSize} Byte) überschreitet die Struct-Größe 0x{layout.Size:X}.");
        }

        if (field.Struct is not null)
        {
            if (field.Type != FieldType.Pointer)
            {
                errors.Add($"{where}: 'struct' ist nur bei type 'pointer' erlaubt.");
            }
            else if (!config.Structs.ContainsKey(field.Struct))
            {
                errors.Add($"{where}: referenziertes Struct '{field.Struct}' existiert nicht.");
            }
        }

        if (field.Min is { } min && field.Max is { } max && min > max)
        {
            errors.Add($"{where}: min ({min}) ist größer als max ({max}).");
        }

        if (field.DisplayDivisor is <= 0)
        {
            errors.Add($"{where}: displayDivisor muss > 0 sein.");
        }
    }
}

/// <summary>Die Offset-Datei ist ungültig. <see cref="Errors"/> enthält alle gefundenen Probleme.</summary>
public sealed class OffsetConfigException(IReadOnlyList<string> errors)
    : Exception("Offset-Konfiguration ungültig:" + Environment.NewLine + string.Join(Environment.NewLine, errors.Select(e => " - " + e)))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
