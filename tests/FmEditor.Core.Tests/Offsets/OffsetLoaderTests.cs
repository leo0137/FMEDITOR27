using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;

namespace FmEditor.Core.Tests.Offsets;

public class OffsetLoaderTests
{
    private const string Minimal = """
        {
          "schemaVersion": 1,
          "game": "Test",
          "gameVersion": "1.0",
          "process": { "names": ["fm"], "mainModule": "fm.exe" },
          "roots": {
            "playerList": { "module": "fm.exe", "baseOffset": "0x100", "offsets": ["0x18", "-0x8", 16] }
          },
          "collections": {
            "players": { "root": "playerList", "struct": "Player", "itemsPointerOffset": "0x10",
                         "countOffset": "0x18", "firstElementOffset": "0x20", "elements": "pointer" }
          },
          "structs": {
            "Nation": { "size": "0x20", "fields": { "name": { "offset": "0x10", "type": "string" } } },
            "Player": { "size": "0x40", "fields": {
              "id": { "offset": "0x10", "type": "int32" },
              "nation": { "offset": "0x18", "type": "pointer", "struct": "Nation" },
              "finishing": { "offset": "0x20", "type": "uint8", "min": 1, "max": 100, "displayDivisor": 5, "group": "technical", "label": "Abschluss" }
            } }
          }
        }
        """;

    [Fact]
    public void Parse_reads_hex_decimal_and_negative_numbers()
    {
        var config = OffsetLoader.Parse(Minimal);

        var root = config.Roots["playerList"];
        Assert.Equal("fm.exe", root.Module);
        Assert.Equal(0x100L, root.BaseOffset);
        Assert.Equal([0x18L, -0x8L, 16L], root.Offsets);
    }

    [Fact]
    public void Parse_reads_struct_fields_with_types_and_metadata()
    {
        var config = OffsetLoader.Parse(Minimal);

        var player = config.Structs["Player"];
        Assert.Equal("Player", player.Name);
        Assert.Equal(0x40L, player.Size);
        var finishing = player.Fields["finishing"];
        Assert.Equal("finishing", finishing.Name);
        Assert.Equal(FieldType.UInt8, finishing.Type);
        Assert.Equal(0x20L, finishing.Offset);
        Assert.Equal(5, finishing.DisplayDivisor);
        Assert.Equal("technical", finishing.Group);
        Assert.Equal(1L, finishing.Min);
        Assert.Equal(100L, finishing.Max);
        Assert.Equal("Nation", player.Fields["nation"].Struct);
    }

    [Fact]
    public void Parse_applies_default_string_settings()
    {
        var config = OffsetLoader.Parse(Minimal);

        Assert.Equal(StringEncoding.Il2CppString, config.Strings.Encoding);
        Assert.Equal(256, config.Strings.MaxLength);
    }

    [Fact]
    public void Parse_reads_collection_definition()
    {
        var config = OffsetLoader.Parse(Minimal);

        var players = config.Collections["players"];
        Assert.Equal("playerList", players.Root);
        Assert.Equal("Player", players.Struct);
        Assert.Equal(0x10L, players.ItemsPointerOffset);
        Assert.Equal(0x18L, players.CountOffset);
        Assert.Equal(0x20L, players.FirstElementOffset);
        Assert.Equal(ElementStorage.Pointer, players.Elements);
    }

    [Theory]
    [InlineData("\"offset\": \"0x3E\", \"type\": \"int32\"", "überschreitet")]
    [InlineData("\"offset\": \"0x10\", \"type\": \"pointer\", \"struct\": \"Missing\"", "Missing")]
    [InlineData("\"offset\": \"0x10\", \"type\": \"uint8\", \"min\": 10, \"max\": 5", "min")]
    [InlineData("\"offset\": \"-0x1\", \"type\": \"uint8\"", "negativ")]
    [InlineData("\"offset\": \"0x10\", \"type\": \"string\", \"encoding\": \"utf8Inline\"", "maxLength")]
    public void Parse_rejects_invalid_field_definitions(string fieldJson, string expectedMessagePart)
    {
        var json = Minimal.Replace(
            "\"id\": { \"offset\": \"0x10\", \"type\": \"int32\" }",
            "\"id\": { " + fieldJson + " }",
            StringComparison.Ordinal);

        var ex = Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse(json));

        Assert.Contains(ex.Errors, e => e.Contains("Player.id", StringComparison.Ordinal) && e.Contains(expectedMessagePart, StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_rejects_collection_with_unknown_root_and_struct()
    {
        var json = Minimal.Replace("\"root\": \"playerList\", \"struct\": \"Player\"", "\"root\": \"nope\", \"struct\": \"Nope\"", StringComparison.Ordinal);

        var ex = Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse(json));

        Assert.Contains(ex.Errors, e => e.Contains("nope", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("Nope", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_rejects_root_without_module_or_pattern()
    {
        var json = Minimal.Replace("\"module\": \"fm.exe\", \"baseOffset\": \"0x100\", ", "", StringComparison.Ordinal);

        var ex = Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse(json));

        Assert.Contains(ex.Errors, e => e.Contains("playerList", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_rejects_unsupported_schema_version()
    {
        var json = Minimal.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99", StringComparison.Ordinal);

        var ex = Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse(json));

        Assert.Contains(ex.Errors, e => e.Contains("schemaVersion", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_wraps_malformed_json_in_OffsetConfigException()
    {
        Assert.Throws<OffsetConfigException>(() => OffsetLoader.Parse("{ not json"));
    }

    [Fact]
    public void Parse_reads_pattern_root()
    {
        var json = Minimal.Replace(
            "\"module\": \"fm.exe\", \"baseOffset\": \"0x100\", ",
            "\"pattern\": { \"module\": \"GameAssembly.dll\", \"signature\": \"48 8B 05 ?? ?? ?? ??\", \"resolve\": \"ripRelative\", \"operandOffset\": 3, \"instructionLength\": 7 }, ",
            StringComparison.Ordinal);

        var pattern = OffsetLoader.Parse(json).Roots["playerList"].Pattern;

        Assert.NotNull(pattern);
        Assert.Equal("GameAssembly.dll", pattern.Module);
        Assert.Equal(PatternResolve.RipRelative, pattern.Resolve);
        Assert.Equal(3, pattern.OperandOffset);
        Assert.Equal(7, pattern.InstructionLength);
    }

    [Fact]
    public void Shipped_offsets_file_is_valid()
    {
        var config = OffsetLoader.Load(Path.Combine(AppContext.BaseDirectory, "offsets", "offsets_fm27.json"));

        Assert.Equal("Football Manager 27", config.Game);
        Assert.False(config.Verified);
        Assert.Contains("players", config.Collections.Keys);
        Assert.True(config.Structs["Player"].Fields.Count > 50);
    }
}
