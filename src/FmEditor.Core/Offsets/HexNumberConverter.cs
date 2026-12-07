using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FmEditor.Core.Offsets;

/// <summary>Liest Zahlen als JSON-Zahl oder als String ("0x1A", "-0x8", "42"). Schreibt Hex-Strings.</summary>
public sealed class HexNumberConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => HexNumber.Read(ref reader);

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(HexNumber.Format(value));
    }
}

public sealed class NullableHexNumberConverter : JsonConverter<long?>
{
    public override bool HandleNull => true;

    public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : HexNumber.Read(ref reader);

    public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(HexNumber.Format(value.Value));
        }
    }
}

public sealed class HexNumberListConverter : JsonConverter<IReadOnlyList<long>>
{
    public override IReadOnlyList<long> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Offset-Liste muss ein Array sein.");
        }

        var values = new List<long>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            values.Add(HexNumber.Read(ref reader));
        }

        return values;
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<long> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartArray();
        foreach (var item in value)
        {
            writer.WriteStringValue(HexNumber.Format(item));
        }

        writer.WriteEndArray();
    }
}

internal static class HexNumber
{
    public static long Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return reader.GetInt64();
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"Zahl oder Hex-String erwartet, gefunden: {reader.TokenType}.");
        }

        var text = reader.GetString()!.Trim();
        if (!TryParse(text, out var value))
        {
            throw new JsonException($"'{text}' ist keine gültige Zahl (erlaubt: 42, 0x2A, -0x8).");
        }

        return value;
    }

    public static bool TryParse(string text, out long value)
    {
        var negative = text.StartsWith('-');
        var body = negative ? text[1..] : text;
        bool ok;
        if (body.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            ok = long.TryParse(body.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }
        else
        {
            ok = long.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        if (negative)
        {
            value = -value;
        }

        return ok;
    }

    public static string Format(long value) =>
        value < 0
            ? "-0x" + (-value).ToString("X", CultureInfo.InvariantCulture)
            : "0x" + value.ToString("X", CultureInfo.InvariantCulture);
}
