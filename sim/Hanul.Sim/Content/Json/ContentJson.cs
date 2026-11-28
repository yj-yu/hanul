using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content.Json;

/// <summary>Serializer settings shared by every content reader and the editor tooling.</summary>
public static class ContentJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.General)
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
        };
        options.Converters.Add(new Fix64JsonConverter());
        options.Converters.Add(new ContentIdJsonConverter());
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        return options;
    }
}

/// <summary>
/// Reads <see cref="Fix64"/> from a decimal string ("1.5") or a bare number token. Either way the digits are
/// parsed as text, so no <see cref="double"/> rounding ever reaches the simulation.
/// </summary>
public sealed class Fix64JsonConverter : JsonConverter<Fix64>
{
    public override Fix64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString()!,
            JsonTokenType.Number => reader.HasValueSequence
                ? Encoding.UTF8.GetString(reader.ValueSequence.ToArray())
                : Encoding.UTF8.GetString(reader.ValueSpan),
            _ => throw new JsonException($"Expected a decimal string or number for Fix64, got {reader.TokenType}."),
        };

        if (!Fix64.TryParse(text, out Fix64 value))
        {
            throw new JsonException($"'{text}' is not a valid Fix64 literal.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, Fix64 value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

public sealed class ContentIdJsonConverter : JsonConverter<ContentId>
{
    public override ContentId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? text = reader.GetString();
        if (!ContentId.TryParse(text, out ContentId id))
        {
            throw new JsonException($"'{text}' is not a valid content id (namespace:category/name).");
        }

        return id;
    }

    public override void Write(Utf8JsonWriter writer, ContentId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
