using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using PaySignal.Setup;
using PaySignal.TestEvents;

namespace PaySignal.Paddle;

/// <summary>
/// Simulates one of PaySignal's mapped events against this app's Paddle destination: creates a
/// notification simulation, runs it, and waits for Paddle to report how the delivery went. The manual
/// end-to-end check from the incident this admin area exists for, automated.
/// </summary>
internal sealed class PaddleTestEventSender : IProviderTestEventSender
{
    internal const string WritePermission = "notification_simulation.write";
    internal const string ReadPermission = "notification_simulation.read";

    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(750);

    // The delivery status for a test event that was sent, but whose result Paddle could not be asked for.
    internal const string UnknownStatus = "unknown";

    private readonly PaddleOptions _options;
    private readonly PaddleApiClient _api;
    private readonly TimeProvider _time;

    public PaddleTestEventSender(IHttpClientFactory httpClientFactory, IOptions<PaddleOptions> options, TimeProvider time)
    {
        _options = options.Value;
        _api = new PaddleApiClient(httpClientFactory, options);
        _time = time;
    }

    public string Provider => PaddleEvents.ProviderName;

    public IReadOnlyList<string> EventTypes => PaddleEvents.MappedEvents;

    public async Task<TestEventResult> SendAsync(
        SetupCheckContext context, string eventType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!PaddleEvents.MappedEvents.Contains(eventType, StringComparer.Ordinal))
            throw new ArgumentException($"“{eventType}” is not one of the events PaySignal maps.", nameof(eventType));

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new TestEventResult(false, "ApiKey is not set.", null, null);

        IReadOnlyList<JsonElement> settings;
        try
        {
            settings = (await _api.ListAsync("/notification-settings", "list the notification destinations", PaddleSetupCheck.ListPermission, cancellationToken)
                .ConfigureAwait(false)).Items;
        }
        catch (Exception exception) when (FailureOf(exception, cancellationToken) is { } failure)
        {
            return new TestEventResult(false, failure, null, null);
        }

        var mine = settings
            .Where(d => d.TextOf("type") == "url" && PaddleDestinationMatch.PointsAt(d, context.WebhookPath) && PaddleDestinationMatch.SignsWith(d, _options.WebhookSecret))
            .ToList();

        if (mine.Count != 1)
        {
            return new TestEventResult(
                false,
                mine.Count == 0
                    ? "No destination signs with this app's WebhookSecret. Fix Setup first."
                    : $"{mine.Count} destinations sign with this app's WebhookSecret; a test event needs exactly one. Fix Setup first.",
                null, null);
        }

        var destinationId = mine[0].TextOf("id") ?? string.Empty;

        JsonElement simulation;
        try
        {
            var body = new JsonObject
            {
                ["notification_setting_id"] = destinationId,
                ["name"] = $"PaySignal admin test — {_time.GetUtcNow():O}",
                ["type"] = eventType,
            };
            simulation = await _api.SendAsync(HttpMethod.Post, "/simulations", body, "create a test event", WritePermission, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (FailureOf(exception, cancellationToken) is { } failure)
        {
            return new TestEventResult(false, failure, null, null);
        }

        var simulationId = simulation.TextOf("id");
        if (simulationId is null)
            return new TestEventResult(false, "Paddle did not return a simulation id.", null, null);

        JsonElement run;
        try
        {
            run = await _api.SendAsync(HttpMethod.Post, $"/simulations/{simulationId}/runs", body: null, "run the test event", WritePermission, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PaySignalException exception)
        {
            return new TestEventResult(false, exception.Message, null, null);
        }
        catch (Exception exception) when (FailureOf(exception, cancellationToken) is { } failure)
        {
            // The request may have reached Paddle, which would then have run it.
            return new TestEventResult(false, $"{failure} It may have been sent all the same: check Deliveries before sending another.", null, null);
        }

        var runId = run.TextOf("id");
        if (runId is null)
            return new TestEventResult(false, "Paddle did not return a run id.", null, null);

        return await PollAsync(simulationId, runId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TestEventResult> PollAsync(string simulationId, string runId, CancellationToken cancellationToken)
    {
        var deadline = _time.GetUtcNow() + PollTimeout;

        while (true)
        {
            IReadOnlyList<JsonElement> events;
            try
            {
                events = (await _api.ListAsync(
                    $"/simulations/{simulationId}/runs/{runId}/events", "check the test event's result", ReadPermission, cancellationToken)
                    .ConfigureAwait(false)).Items;
            }
            catch (Exception exception) when (FailureOf(exception, cancellationToken) is { } failure)
            {
                // Paddle has run it by now, so it was sent. A retry would send another, not ask again.
                return new TestEventResult(
                    true, $"Sent, but its result could not be read. {failure} Check Deliveries rather than sending another.", null, UnknownStatus);
            }

            var runEvent = events.Count > 0 ? events[0] : (JsonElement?)null;
            var status = runEvent?.TextOf("status");

            if (status is not null && status != "pending")
            {
                var eventId = runEvent!.Value.ObjectOf("payload")?.TextOf("event_id");
                var responseCode = ResponseCodeOf(runEvent.Value);

                return new TestEventResult(
                    true,
                    status == "success"
                        ? $"Paddle sent it, and this app answered{(responseCode is null ? " successfully" : $" {responseCode}")}. Check Deliveries."
                        : $"Paddle sent it, but the delivery {status}{(responseCode is null ? string.Empty : $" ({responseCode})")}.",
                    eventId,
                    status);
            }

            if (_time.GetUtcNow() >= deadline)
            {
                return new TestEventResult(
                    true, "Sent, but Paddle had not reported a result within 10 seconds. Check Deliveries, or Setup's Check again.", null, "timed-out");
            }

            await Task.Delay(PollInterval, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Words for a call that failed in a way a person can act on: Paddle refused it, could not be reached, or
    /// did not answer in time. Null for anything else, the request's own cancellation included, which then
    /// propagates.
    /// </summary>
    private static string? FailureOf(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        PaySignalException refused => refused.Message,
        HttpRequestException unreachable => $"Could not reach Paddle: {unreachable.Message}",
        TaskCanceledException when !cancellationToken.IsCancellationRequested => "Paddle did not answer in time.",
        _ => null,
    };

    private static string? ResponseCodeOf(JsonElement runEvent)
    {
        if (runEvent.ObjectOf("response") is not { } response || !response.TryGetProperty("status_code", out var code))
            return null;

        return code.ValueKind == JsonValueKind.Number ? code.GetInt32().ToString() : code.ToString();
    }
}
