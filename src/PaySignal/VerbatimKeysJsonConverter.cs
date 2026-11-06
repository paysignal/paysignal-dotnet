using System.Text.Json;
using System.Text.Json.Serialization;

namespace PaySignal;

/// <summary>
/// Writes and reads a map of strings with its keys exactly as they are. The serialiser's
/// <see cref="JsonSerializerOptions.DictionaryKeyPolicy"/> renames a dictionary's keys when it writes them and
/// leaves them as written when it reads them back, so <see cref="Purchased.AppData"/>, which the spec returns to
/// the app untouched, would come back from a queue with its keys changed for good.
/// </summary>
/// <remarks>
/// Public so an app's source-generated <see cref="JsonSerializerContext"/> can create it: the generator skips a
/// converter it can't reach, with warning SYSLIB1220, and falls back to the default dictionary converter, which
/// renames the keys again. An app doesn't use it directly.
/// </remarks>
public sealed class VerbatimKeysJsonConverter : JsonConverter<IReadOnlyDictionary<string, string>>
{
    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException($"Expected an object of strings, not {reader.TokenType}.");

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                return map;

            // Inside an object, the reader gives a property name before each value.
            var key = reader.GetString()!;
            reader.Read();
            map[key] = reader.TokenType == JsonTokenType.String
                ? reader.GetString()!
                : throw new JsonException($"Expected a string for \"{key}\", not {reader.TokenType}.");
        }

        throw new JsonException("The object of strings ended before it closed.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();
        foreach (var (key, item) in value)
            writer.WriteString(key, item);
        writer.WriteEndObject();
    }
}
