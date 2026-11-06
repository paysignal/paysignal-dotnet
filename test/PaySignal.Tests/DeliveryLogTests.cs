using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using PaySignal.AspNetCore;
using PaySignal.Log;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

/// <summary>What the receiver writes to the delivery log, one entry per attempt, whatever the attempt's outcome.</summary>
public class DeliveryLogTests
{
    private static readonly WebhookRequest Anything = new("{}", []);

    private static readonly Purchased PurchaseWithIds = Signals.Purchased() with
    {
        EventId = "evt_7",
        OccurredAt = DateTimeOffset.Parse("2026-09-28T09:59:00Z"),
        Refs = new PaymentRefs(TransactionId: "txn_7", SubscriptionId: "sub_7", CustomerId: "ctm_7"),
    };

    private static ServiceProvider Host(FakePaymentProvider provider, Action<PaySignalBuilder>? handlers = null) =>
        TestHost.Build(builder =>
        {
            builder.WithProviders(provider).AddAdmin(admin => admin.UseInMemoryLog());
            handlers?.Invoke(builder);
        });

    private static async Task<WebhookStatus> ReceiveAsync(
        ServiceProvider host, string provider = "fake", CancellationToken cancellationToken = default)
    {
        await using var scope = host.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IWebhookReceiver>()
            .ReceiveAsync(provider, Anything, cancellationToken);
    }

    private static async Task<IReadOnlyList<WebhookLogEntry>> EntriesAsync(ServiceProvider host) =>
        (await host.GetRequiredService<IWebhookLogReader>().ListAsync(DeliveryFilter.All, null, 25)).Entries;

    [Fact]
    public async Task an_accepted_delivery_is_logged_with_its_event_signal_ids_and_handlers()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Accepted(PurchaseWithIds).WithEvent("evt_7", "transaction.completed", PurchaseWithIds.OccurredAt),
        };
        var host = Host(provider, builder => builder.AddHandler<Purchased, RecordingHandler<Purchased>>());

        await ReceiveAsync(host);

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Provider.Should().Be("fake");
        entry.Outcome.Should().Be(DeliveryOutcome.Accepted);
        entry.EventId.Should().Be("evt_7");
        entry.EventType.Should().Be("transaction.completed");
        entry.OccurredAt.Should().Be(PurchaseWithIds.OccurredAt);
        entry.Signal.Should().Be("Purchased");
        entry.Refs.Should().Be(PurchaseWithIds.Refs);
        entry.Handlers.Should().Equal(new HandlerOutcome("RecordingHandler`1", Succeeded: true));
        entry.Rejection.Should().BeNull();
    }

    [Fact]
    public async Task the_event_id_comes_from_the_signal_when_the_provider_named_none()
    {
        var host = Host(new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) });

        await ReceiveAsync(host);

        (await EntriesAsync(host)).Should().ContainSingle().Which.EventId.Should().Be("evt_7");
    }

    [Fact]
    public async Task a_failed_handler_is_logged_by_its_exception_type_and_never_its_message()
    {
        var host = Host(
            new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) },
            builder => builder
                .AddHandler<Purchased, ThrowingHandler<Purchased>>()
                .AddHandler<Purchased, RecordingHandler<Purchased>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.HandlerFailed);

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.Handlers.Should().Equal(
            new HandlerOutcome("ThrowingHandler`1", Succeeded: false, "InvalidOperationException"),
            new HandlerOutcome("RecordingHandler`1", Succeeded: true));
    }

    [Fact]
    public async Task a_handler_that_times_out_is_logged_as_failed_and_the_handlers_after_it_still_run()
    {
        var host = Host(
            new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) },
            builder => builder
                .AddHandler<Purchased, TimingOutHandler<Purchased>>()
                .AddHandler<Purchased, RecordingHandler<Purchased>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.HandlerFailed);

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.Handlers.Should().Equal(
            new HandlerOutcome("TimingOutHandler`1", Succeeded: false, "TaskCanceledException"),
            new HandlerOutcome("RecordingHandler`1", Succeeded: true));
    }

    [Fact]
    public async Task a_read_that_failed_after_naming_its_event_is_logged_under_that_event()
    {
        var at = DateTimeOffset.Parse("2026-11-05T23:10:09Z");
        var host = Host(new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Failed(new HttpRequestException("Answer from 10.0.0.7: 502"))
                .WithEvent("evt_8", "adjustment.updated", at),
        });

        var receive = () => ReceiveAsync(host);

        await receive.Should().ThrowAsync<HttpRequestException>();
        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.EventId.Should().Be("evt_8");
        entry.EventType.Should().Be("adjustment.updated");
        entry.OccurredAt.Should().Be(at);
        entry.Detail.Should().Be(
            "HttpRequestException was thrown while the delivery was read or dispatched, so the provider will deliver it again.");
    }

    [Fact]
    public async Task a_read_that_throws_is_logged_as_failed_by_its_exception_type_and_never_its_message()
    {
        var host = Host(new FakePaymentProvider { ReadFailure = new HttpRequestException("Answer from 10.0.0.7: 502") });

        var receive = () => ReceiveAsync(host);

        await receive.Should().ThrowAsync<HttpRequestException>();
        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Provider.Should().Be("fake");
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.EventId.Should().BeNull();
        entry.Detail.Should().Be(
            "HttpRequestException was thrown while the delivery was read or dispatched, so the provider will deliver it again.");
    }

    [Fact]
    public async Task a_dispatcher_that_throws_is_logged_as_failed_with_the_event_and_the_payments_ids()
    {
        var host = TestHost.Build(
            builder => builder
                .WithProviders(new FakePaymentProvider
                {
                    Outcome = WebhookOutcome.Accepted(PurchaseWithIds).WithEvent("evt_7", "transaction.completed", PurchaseWithIds.OccurredAt),
                })
                .AddAdmin(admin => admin.UseInMemoryLog()),
            services => services.AddScoped<ISignalDispatcher, ThrowingDispatcher>());

        var receive = () => ReceiveAsync(host);

        await receive.Should().ThrowAsync<InvalidOperationException>();
        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.EventId.Should().Be("evt_7");
        entry.EventType.Should().Be("transaction.completed");
        entry.Signal.Should().Be("Purchased");
        entry.Refs.Should().Be(PurchaseWithIds.Refs);
        entry.Detail.Should().StartWith("InvalidOperationException was thrown");
    }

    [Fact]
    public async Task a_request_cancelled_while_the_handlers_run_is_logged_with_the_links_made_before_it()
    {
        var host = Host(
            new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) },
            builder => builder
                .AddHandler<Purchased, LinkingHandler>()
                .AddHandler<Purchased, CancellingHandler<Purchased>>());
        var request = host.GetRequiredService<RequestCancellation>();

        var receive = () => ReceiveAsync(host, cancellationToken: request.Source.Token);

        await receive.Should().ThrowAsync<OperationCanceledException>();
        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.HandlerFailed);
        entry.Detail.Should().Be("The request was cancelled before the delivery finished, so the provider will deliver it again.");
        entry.Links.Should().Equal(new DeliveryLink("license", "L-ABC123"), new DeliveryLink("account", "A-1"));
    }

    [Fact]
    public async Task an_ignored_event_is_logged_with_its_id_and_why_it_raised_nothing()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Ignored("transaction.created evt_9: it is not an event PaySignal maps.")
                .WithEvent("evt_9", "transaction.created", null),
        };
        var host = Host(provider);

        await ReceiveAsync(host);

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.Ignored);
        entry.EventId.Should().Be("evt_9");
        entry.EventType.Should().Be("transaction.created");
        entry.Detail.Should().Be("transaction.created evt_9: it is not an event PaySignal maps.");
        entry.Signal.Should().BeNull();
        entry.Handlers.Should().BeEmpty();
    }

    [Fact]
    public async Task a_rejected_delivery_is_logged_with_its_reason_and_nothing_from_its_body()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Rejected(WebhookRejection.Mismatch, "signature did not match the configured secret"),
        };
        var host = Host(provider);

        await ReceiveAsync(host);

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.Rejected);
        entry.Rejection.Should().Be(WebhookRejection.Mismatch);
        entry.Detail.Should().Be("signature did not match the configured secret");
        entry.EventId.Should().BeNull();
        entry.EventType.Should().BeNull();
    }

    [Fact]
    public async Task a_delivery_to_an_unknown_provider_is_logged_under_the_name_it_was_sent_to()
    {
        var host = Host(new FakePaymentProvider("fake"));

        await ReceiveAsync(host, "padle");

        var entry = (await EntriesAsync(host)).Should().ContainSingle().Subject;
        entry.Outcome.Should().Be(DeliveryOutcome.UnknownProvider);
        entry.Provider.Should().Be("padle");
    }

    [Fact]
    public async Task an_unknown_provider_name_from_the_url_is_cut_short_before_it_is_kept()
    {
        var host = Host(new FakePaymentProvider("fake"));

        await ReceiveAsync(host, new string('x', 500));

        (await EntriesAsync(host)).Should().ContainSingle().Which.Provider.Should().HaveLength(64);
    }

    [Fact]
    public async Task the_records_a_handler_links_are_logged_with_the_delivery()
    {
        var host = Host(
            new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) },
            builder => builder.AddHandler<Purchased, LinkingHandler>());

        await ReceiveAsync(host);

        (await EntriesAsync(host)).Should().ContainSingle().Which.Links.Should().Equal(
            new DeliveryLink("license", "L-ABC123"), new DeliveryLink("account", "A-1"));
    }

    [Fact]
    public async Task each_attempt_is_its_own_entry()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = Host(provider);

        await ReceiveAsync(host);
        await ReceiveAsync(host);

        (await EntriesAsync(host)).Should().HaveCount(2).And.OnlyContain(entry => entry.EventId == "evt_7");
    }

    [Fact]
    public async Task a_log_that_fails_to_write_leaves_the_webhooks_answer_alone_and_says_so()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddAdmin(admin => admin.UseLog(_ => new FailingLog())));

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);

        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle(l => l.Level == LogLevel.Error).Subject;
        line.Message.Should().Be("Could not write the fake delivery of evt_7 to the delivery log. The webhook's answer is unchanged.");
        line.Exception.Should().BeOfType<TimeoutException>();
    }

    // ── A slow store ──────────────────────────────────────────────────────────
    // The write is awaited before the answer, so it gets a time limit of its own.

    private static (ServiceProvider Host, FakeTimeProvider Time, HangingLog Log) HostWithHangingLog()
    {
        var time = new FakeTimeProvider();
        var hanging = new HangingLog();
        var host = TestHost.Build(
            builder => builder
                .WithProviders(new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) })
                .AddAdmin(admin => admin.UseLog(_ => hanging)),
            services => services.AddSingleton<TimeProvider>(time));
        return (host, time, hanging);
    }

    [Fact]
    public async Task a_log_that_hangs_does_not_hold_the_answer_past_two_seconds()
    {
        var (host, time, hanging) = HostWithHangingLog();

        var receiving = ReceiveAsync(host);
        await hanging.WriteStarted;
        time.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromMilliseconds(1));
        receiving.IsCompleted.Should().BeFalse("the store has the rest of its two seconds");
        time.Advance(TimeSpan.FromMilliseconds(1));

        (await receiving.WaitAsync(TimeSpan.FromSeconds(10))).Should().Be(WebhookStatus.Accepted);
    }

    [Fact]
    public async Task a_log_that_hangs_is_told_to_stop_and_logged_as_given_up()
    {
        var (host, time, hanging) = HostWithHangingLog();

        var receiving = ReceiveAsync(host);
        await hanging.WriteStarted;
        time.Advance(TimeSpan.FromSeconds(2));
        await receiving.WaitAsync(TimeSpan.FromSeconds(10));

        hanging.Token.IsCancellationRequested.Should().BeTrue();
        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle(l => l.Level == LogLevel.Error).Subject;
        line.Message.Should().Be(
            "Gave up writing the fake delivery of evt_7 to the delivery log after 2 seconds. The webhook's answer is unchanged.");
    }

    [Fact]
    public async Task without_a_log_a_handler_may_still_link_and_nothing_is_kept()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, LinkingHandler>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);
        host.GetService<IWebhookLogReader>().Should().BeNull();
    }

    private sealed class LinkingHandler(IWebhookDelivery delivery) : IPaymentHandler<Purchased>
    {
        public Task HandleAsync(Purchased signal, CancellationToken cancellationToken)
        {
            delivery.Link("license", "L-ABC123");
            delivery.Link("account", "A-1");
            delivery.Link("license", "L-ABC123");
            return Task.CompletedTask;
        }
    }

    /// <summary>A store that never finishes a write and ignores its token, as a throttled table can seem to.</summary>
    private sealed class HangingLog : IWebhookLog, IWebhookLogReader
    {
        private readonly TaskCompletionSource _writeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task WriteStarted => _writeStarted.Task;

        public CancellationToken Token { get; private set; }

        public Task WriteAsync(WebhookLogEntry entry, CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            _writeStarted.SetResult();
            return new TaskCompletionSource().Task;
        }

        public Task<DeliveryPage> ListAsync(
            DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FailingLog : IWebhookLog, IWebhookLogReader
    {
        public Task WriteAsync(WebhookLogEntry entry, CancellationToken cancellationToken = default) =>
            throw new TimeoutException("The table did not answer.");

        public Task<DeliveryPage> ListAsync(
            DeliveryFilter filter, string? cursor, int pageSize, CancellationToken cancellationToken = default) =>
            throw new TimeoutException("The table did not answer.");
    }
}
