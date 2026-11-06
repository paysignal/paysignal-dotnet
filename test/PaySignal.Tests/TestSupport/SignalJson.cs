using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PaySignal.Tests.TestSupport;

/// <summary>
/// Signals written in the spec's <c>Signal</c> schema (<c>spec/openapi.yaml</c> in the main repo), the shape the
/// recorded fixtures state their outcome in, and the canonical text two such documents compare by.
/// </summary>
internal static class SignalJson
{
    private static readonly HashSet<string> TimeKeys = ["occurredAt", "termEndsAt", "periodEndsAt"];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The signal as the spec's JSON names it.</summary>
    public static JsonObject Of(PaymentSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);

        var json = new JsonObject
        {
            ["signal"] = signal.GetType().Name,
            ["provider"] = signal.Provider,
        };

        switch (signal)
        {
            case Purchased purchased:
                json["subject"] = purchased.Subject;
                json["plan"] = purchased.Plan;
                json["appData"] = new JsonObject(
                    purchased.AppData.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value)));
                json["termEndsAt"] = Time(purchased.TermEndsAt);
                json["priceIds"] = new JsonArray(purchased.PriceIds.Select(id => (JsonNode?)id).ToArray());
                break;
            case Renewed renewed:
                json["periodEndsAt"] = Time(renewed.PeriodEndsAt);
                break;
            case RenewalChanged changed:
                json["willRenew"] = changed.WillRenew;
                break;
        }

        json["refs"] = new JsonObject
        {
            ["transactionId"] = signal.Refs.TransactionId,
            ["subscriptionId"] = signal.Refs.SubscriptionId,
            ["customerId"] = signal.Refs.CustomerId,
            ["adjustmentId"] = signal.Refs.AdjustmentId,
        };
        json["eventId"] = signal.EventId;
        json["occurredAt"] = Time(signal.OccurredAt);
        return json;
    }

    /// <summary>
    /// The text a document compares by: object keys in order, and each time in one form, so a fixture's own
    /// spelling of an instant (Paddle writes microseconds) compares by the instant.
    /// </summary>
    public static string Canonical(JsonNode? node) => Normalized(node, key: null)?.ToJsonString(Indented) ?? "null";

    private static JsonNode? Time(DateTimeOffset? time) => time is { } value ? Instant(value) : null;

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
