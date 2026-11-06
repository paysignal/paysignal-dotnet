using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaySignal.Tests.TestSupport;

/// <summary>
/// Signals as JSON: what the SDK writes for one, and the canonical text two such documents compare by. The
/// recorded fixtures state their outcome in the spec's <c>Signal</c> schema (<c>spec/openapi.yaml</c> in the main
/// repo), so comparing the SDK's own JSON with them checks both the signal raised and the names it is written in.
/// </summary>
internal static class SignalJson
{
    private static readonly HashSet<string> TimeKeys = ["occurredAt", "termEndsAt", "periodEndsAt"];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// The signal as <see cref="JsonSerializer"/> writes it as a <see cref="PaymentSignal"/>, with no options: the
    /// names are the SDK's own, not a naming policy's.
    /// </summary>
    public static JsonNode Of(PaymentSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);

        return JsonSerializer.SerializeToNode<PaymentSignal>(signal)
            ?? throw new InvalidOperationException($"{signal.GetType().Name} serialised to null.");
    }

    /// <summary>A signal's JSON read back as the signal it names.</summary>
    public static PaymentSignal Read(string json) =>
        JsonSerializer.Deserialize<PaymentSignal>(json)
            ?? throw new InvalidOperationException("The JSON is null, not a signal.");

    /// <summary>
    /// The text a document compares by: object keys in order, and each time in one form, so a fixture's own
    /// spelling of an instant (Paddle writes microseconds, .NET an offset) compares by the instant.
    /// </summary>
    public static string Canonical(JsonNode? node) => Normalized(node, key: null)?.ToJsonString(Indented) ?? "null";

    private static string Instant(DateTimeOffset time) =>
        time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static JsonNode? Normalized(JsonNode? node, string? key) => node switch
    {
        JsonObject obj => new JsonObject(obj
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => KeyValuePair.Create(pair.Key, Normalized(pair.Value, pair.Key)))),
        JsonArray array => new JsonArray(array.Select(item => Normalized(item, key: null)).ToArray()),
        JsonValue value when key is not null && TimeKeys.Contains(key) && value.TryGetValue(out string? text) =>
            Instant(DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)),
        _ => node?.DeepClone(),
    };
}
