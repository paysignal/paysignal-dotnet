using System.Text.Json;

namespace PaySignal.Stripe;

/// <summary>Reading Stripe's payloads without throwing on a field that is missing, null or the wrong kind.</summary>
internal static class StripeJson
{
    /// <summary>
    /// The string value of a property, or null when it is missing, null, not a string, or empty. Stripe sends
    /// <c>null</c> for fields that do not apply, and an empty string means the same to us.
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

    /// <summary>
    /// The id a property holds, whether Stripe sent it as the id itself or, expanded, as the object it names.
    /// </summary>
    public static string? IdOf(this JsonElement element, string property) =>
        element.TextOf(property) ?? element.ObjectOf(property)?.TextOf("id");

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

    /// <summary>The items of a property that is one of Stripe's lists, <c>{ "object": "list", "data": [...] }</c>.</summary>
    public static IEnumerable<JsonElement> ListOf(this JsonElement element, string property) =>
        element.ObjectOf(property) is { } list ? list.ArrayOf("data") : [];

    /// <summary>True only when the property is the JSON value <c>true</c>.</summary>
    public static bool IsTrue(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.True;

    /// <summary>True when the property is missing or the JSON value <c>null</c>.</summary>
    public static bool IsNull(this JsonElement element, string property) =>
        element.ValueKind != JsonValueKind.Object
        || !element.TryGetProperty(property, out var value)
        || value.ValueKind == JsonValueKind.Null;

    /// <summary>A timestamp Stripe sent as Unix seconds, or null when it is absent or not a whole number.</summary>
    public static DateTimeOffset? TimeOf(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
