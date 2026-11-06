using System.Globalization;
using System.Text.Json;

namespace PaySignal.Paddle;

/// <summary>Reading Paddle's payloads without throwing on a field that is missing, null or the wrong kind.</summary>
internal static class JsonElementExtensions
{
    /// <summary>
    /// The string value of a property, or null when it is missing, null, not a string, or empty.
    /// Paddle sends <c>null</c> for fields that do not apply, and an empty string means the same to us.
    /// </summary>
    public static string? TextOf(this JsonElement element, string property)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.String)
            return null;

        var text = value.GetString();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>A property that is a JSON object, or null when it is missing, null or another kind.</summary>
    public static JsonElement? ObjectOf(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    /// <summary>The elements of a property that is a JSON array, or none when it is missing, null or another kind.</summary>
    public static IEnumerable<JsonElement> ArrayOf(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    /// <summary>
    /// An amount Paddle sent as a string of digits in the currency's lowest unit, such as <c>"32292"</c> for
    /// $322.92, or null when it is absent or is not such a string.
    /// </summary>
    public static long? AmountOf(this JsonElement element, string property) =>
        long.TryParse(element.TextOf(property), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : null;

    /// <summary>A timestamp Paddle sent as an ISO 8601 string, or null when it is absent or unreadable.</summary>
    public static DateTimeOffset? TimeOf(this JsonElement element, string property) =>
        DateTimeOffset.TryParse(
            element.TextOf(property),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var time)
            ? time
            : null;
}
