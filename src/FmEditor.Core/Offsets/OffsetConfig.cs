using System.Text.Json.Serialization;
using FmEditor.Core.Memory;

namespace FmEditor.Core.Offsets;

/// <summary>Komplette Offset-Tabelle für eine Spielversion (Inhalt von <c>offsets_*.json</c>).</summary>
public sealed record OffsetConfig
{
    public int SchemaVersion { get; init; }
    public string Game { get; init; } = "";
    public string GameVersion { get; init; } = "";
    /// <summary>False, solange die Werte nicht gegen das echte Spiel geprüft wurden.</summary>
    public bool Verified { get; init; }
    public string? Notes { get; init; }
    public ProcessConfig Process { get; init; } = new();
    public StringDefaults Strings { get; init; } = new();
    public IReadOnlyDictionary<string, RootDefinition> Roots { get; init; } = new Dictionary<string, RootDefinition>();
    public IReadOnlyDictionary<string, CollectionDefinition> Collections { get; init; } = new Dictionary<string, CollectionDefinition>();
    public IReadOnlyDictionary<string, StructLayout> Structs { get; init; } = new Dictionary<string, StructLayout>();
}

public sealed record ProcessConfig
{
    /// <summary>Prozessnamen ohne ".exe", die als FM erkannt werden.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];
    public string MainModule { get; init; } = "fm.exe";
}

public sealed record StringDefaults
{
    public StringEncoding Encoding { get; init; } = StringEncoding.Il2CppString;
    public int MaxLength { get; init; } = 256;
}

/// <summary>Einstiegspunkt in den Speicher: Modul+Offset oder AOB-Pattern, danach optional eine Pointer-Kette.</summary>
public sealed record RootDefinition
{
    public string Name { get; init; } = "";
    public string? Module { get; init; }
    [JsonConverter(typeof(NullableHexNumberConverter))]
    public long? BaseOffset { get; init; }
    public PatternDefinition? Pattern { get; init; }
    [JsonConverter(typeof(HexNumberListConverter))]
    public IReadOnlyList<long> Offsets { get; init; } = [];
}

public enum PatternResolve
{
    /// <summary>Adresse der Fundstelle + <see cref="PatternDefinition.Adjust"/>.</summary>
    Match,
    /// <summary>RIP-relativer Operand: Fundstelle + Instruktionslänge + disp32.</summary>
    RipRelative,
}

public sealed record PatternDefinition
{
    public string? Module { get; init; }
    public string Signature { get; init; } = "";
    public PatternResolve Resolve { get; init; } = PatternResolve.Match;
    public int OperandOffset { get; init; }
    public int InstructionLength { get; init; }
    [JsonConverter(typeof(HexNumberConverter))]
    public long Adjust { get; init; }
}

public enum ElementStorage
{
    /// <summary>Array aus Pointern auf die Objekte (z. B. IL2CPP List&lt;T&gt; mit Referenztypen).</summary>
    Pointer,
    /// <summary>Objekte liegen direkt hintereinander im Array (Stride = Struct-Größe).</summary>
    Inline,
}

/// <summary>
/// Eine Liste von Objekten. Adresse der Liste = aufgelöster Root.
/// Elemente: <c>items = *(liste + itemsPointerOffset)</c>, <c>count = int32 @ liste + countOffset</c>,
/// Element i @ <c>items + firstElementOffset + i * stride</c>.
/// </summary>
public sealed record CollectionDefinition
{
    public string Name { get; init; } = "";
    public string Root { get; init; } = "";
    public string Struct { get; init; } = "";
    /// <summary>Null = die Elemente beginnen direkt in der Liste (kein separates Array).</summary>
    [JsonConverter(typeof(NullableHexNumberConverter))]
    public long? ItemsPointerOffset { get; init; }
    [JsonConverter(typeof(HexNumberConverter))]
    public long CountOffset { get; init; }
    [JsonConverter(typeof(HexNumberConverter))]
    public long FirstElementOffset { get; init; }
    public ElementStorage Elements { get; init; } = ElementStorage.Pointer;
    /// <summary>
    /// Gesetzt bei Vektoren (begin/end-Pointer, z. B. std::vector): Ende-Pointer @ liste + endPointerOffset.
    /// Anzahl = (end - begin) / 8; <see cref="CountOffset"/> wird dann ignoriert.
    /// </summary>
    [JsonConverter(typeof(NullableHexNumberConverter))]
    public long? EndPointerOffset { get; init; }
    /// <summary>Schutz gegen Müll-Zähler.</summary>
    public int MaxCount { get; init; } = 1_000_000;
}

public sealed record StructLayout
{
    public string Name { get; init; } = "";
    [JsonConverter(typeof(HexNumberConverter))]
    public long Size { get; init; }
    public IReadOnlyDictionary<string, FieldDefinition> Fields { get; init; } = new Dictionary<string, FieldDefinition>();
    /// <summary>
    /// Optional: Varianten des Objekts, erkannt am vtable-Pointer. Ein Objekt ohne passende Variante gehört nicht zu diesem Struct
    /// (z. B. Person ohne Spielerdaten). Varianten legen zusätzliche Basisadressen fest (<see cref="FieldDefinition.Base"/>).
    /// </summary>
    public IReadOnlyList<StructVariant> Variants { get; init; } = [];
}

/// <summary>
/// Eine Objektvariante: passt, wenn <c>*(objekt + vtableFieldOffset) == modul + vtableOffset</c>.
/// <see cref="Bases"/> legt benannte Basisadressen relativ zum Objekt fest (z. B. "data": -0x140).
/// </summary>
public sealed record StructVariant
{
    public string Name { get; init; } = "";
    public string Module { get; init; } = "";
    [JsonConverter(typeof(HexNumberConverter))]
    public long VtableOffset { get; init; }
    [JsonConverter(typeof(HexNumberConverter))]
    public long VtableFieldOffset { get; init; }
    public IReadOnlyDictionary<string, string> Bases { get; init; } = new Dictionary<string, string>();

    /// <summary>Abstand der Basis <paramref name="name"/> zum Objekt (Hex wie "-0x140" erlaubt).</summary>
    public long BaseOffset(string name) =>
        Bases.TryGetValue(name, out var text) && HexNumber.TryParse(text, out var value)
            ? value
            : throw new KeyNotFoundException($"Variante '{Name}' hat keine gültige Basis '{name}'.");
}

public enum FieldType
{
    [JsonStringEnumMemberName("int8")] Int8,
    [JsonStringEnumMemberName("uint8")] UInt8,
    [JsonStringEnumMemberName("int16")] Int16,
    [JsonStringEnumMemberName("uint16")] UInt16,
    [JsonStringEnumMemberName("int32")] Int32,
    [JsonStringEnumMemberName("uint32")] UInt32,
    [JsonStringEnumMemberName("int64")] Int64,
    [JsonStringEnumMemberName("uint64")] UInt64,
    [JsonStringEnumMemberName("float")] Float,
    [JsonStringEnumMemberName("double")] Double,
    [JsonStringEnumMemberName("bool")] Bool,
    [JsonStringEnumMemberName("pointer")] Pointer,
    [JsonStringEnumMemberName("string")] String,
    /// <summary>FM-Datum: uint16 Tag im Jahr (0-basiert) + uint16 Jahr.</summary>
    [JsonStringEnumMemberName("date")] Date,
}

public sealed record FieldDefinition
{
    public string Name { get; init; } = "";
    [JsonConverter(typeof(HexNumberConverter))]
    public long Offset { get; init; }
    public FieldType Type { get; init; }
    /// <summary>Bei <see cref="FieldType.Pointer"/>: Name des Ziel-Structs.</summary>
    public string? Struct { get; init; }
    /// <summary>Bei Strings: überschreibt <see cref="StringDefaults.Encoding"/>.</summary>
    public StringEncoding? Encoding { get; init; }
    /// <summary>Bei Strings: Obergrenze; bei <c>utf8Inline</c> Pflicht (Puffergröße in Bytes).</summary>
    public int? MaxLength { get; init; }
    [JsonConverter(typeof(NullableHexNumberConverter))]
    public long? Min { get; init; }
    [JsonConverter(typeof(NullableHexNumberConverter))]
    public long? Max { get; init; }
    /// <summary>Anzeige = Rohwert / Divisor (z. B. 5 für FM-Attribute 1–100 → 1–20).</summary>
    public int? DisplayDivisor { get; init; }
    /// <summary>Attribut-Gruppe (technical, mental, physical, goalkeeping, hidden, personality).</summary>
    public string? Group { get; init; }
    public string? Label { get; init; }
    /// <summary>Basisadresse, auf die sich <see cref="Offset"/> bezieht (Name aus den Varianten); null = Objektadresse.</summary>
    public string? Base { get; init; }
    /// <summary>Bei Strings: Anzahl Pointer bis zum String (2 = Feld zeigt auf einen Datensatz-Pointer, der auf den String zeigt).</summary>
    public int Indirection { get; init; } = 1;
    /// <summary>
    /// Bei Pointern: weitere Sprünge nach dem ersten Pointer, z. B. ["0x10", "0x30"] für Vertrag → Team → Verein.
    /// Jeder Eintrag: <c>ziel = *(ziel + offset)</c>. Ein Nullpointer unterwegs ergibt 0.
    /// </summary>
    [JsonConverter(typeof(HexNumberListConverter))]
    public IReadOnlyList<long> Path { get; init; } = [];
    /// <summary>Bei Datumsfeldern: Zählung des Tags im Jahr (0 = ab 0, 1 = ab 1; FM27 nutzt 1).</summary>
    public int DayBase { get; init; }

    /// <summary>Anzahl Bytes, die das Feld im Struct belegt.</summary>
    public int ByteSize => Type switch
    {
        FieldType.Int8 or FieldType.UInt8 or FieldType.Bool => 1,
        FieldType.Int16 or FieldType.UInt16 => 2,
        FieldType.Int32 or FieldType.UInt32 or FieldType.Float or FieldType.Date => 4,
        FieldType.Int64 or FieldType.UInt64 or FieldType.Double or FieldType.Pointer => 8,
        FieldType.String => Encoding == StringEncoding.Utf8Inline ? MaxLength ?? 0 : 8,
        _ => throw new InvalidOperationException($"Unbekannter Feldtyp {Type}."),
    };
}
