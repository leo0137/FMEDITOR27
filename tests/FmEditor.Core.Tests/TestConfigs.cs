using FmEditor.Core.Offsets;

namespace FmEditor.Core.Tests;

internal static class TestConfigs
{
    public static OffsetConfig Shipped { get; } =
        OffsetLoader.Load(Path.Combine(AppContext.BaseDirectory, "offsets", "offsets_fm27.json"));

    /// <summary>Kleines Layout für gezielte Tests von Wurzeln, Listen und Feldern.</summary>
    public static OffsetConfig Small(string rootJson = """{ "module": "fm.exe", "baseOffset": "0x100", "offsets": ["0x0"] }""",
                                     string elements = "pointer", string? itemsPointerOffset = "\"0x10\"") =>
        OffsetLoader.Parse($$"""
        {
          "schemaVersion": 1, "game": "Test", "gameVersion": "1",
          "process": { "names": ["fm"], "mainModule": "fm.exe" },
          "strings": { "encoding": "utf8Pointer", "maxLength": 64 },
          "roots": { "things": {{rootJson}} },
          "collections": {
            "things": { "root": "things", "struct": "Thing", "itemsPointerOffset": {{itemsPointerOffset ?? "null"}},
                        "countOffset": "0x18", "firstElementOffset": "0x20", "elements": "{{elements}}", "maxCount": 1000 }
          },
          "structs": {
            "Owner": { "size": "0x10", "fields": { "name": { "offset": "0x0", "type": "string" } } },
            "Thing": { "size": "0x20", "fields": {
              "i8":    { "offset": "0x00", "type": "int8" },
              "u16":   { "offset": "0x02", "type": "uint16" },
              "i32":   { "offset": "0x04", "type": "int32" },
              "flag":  { "offset": "0x08", "type": "bool" },
              "ratio": { "offset": "0x0C", "type": "float" },
              "born":  { "offset": "0x10", "type": "date" },
              "owner": { "offset": "0x18", "type": "pointer", "struct": "Owner" }
            } }
          }
        }
        """);
}
