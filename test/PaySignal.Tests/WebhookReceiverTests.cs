using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class WebhookReceiverTests
{
    private static readonly WebhookRequest Anything = new("{}", []);

    private static async Task<WebhookStatus> ReceiveAsync(
        ServiceProvider host, string provider = "fake", CancellationToken cancellationToken = default)
    {
        await using var scope = host.CreateAsyncScope();
        var receiver = scope.ServiceProvider.GetRequiredService<IWebhookReceiver>();
        return await receiver.ReceiveAsync(provider, Anything, cancellationToken);
    }

    [Fact]
    public async Task a_provider_that_is_not_registered_is_reported_as_unknown()
    {
        var host = TestHost.Build(builder => builder.WithProviders(new FakePaymentProvider("fake")));

        (await ReceiveAsync(host, "stripe")).Should().Be(WebhookStatus.UnknownProvider);
    }

    [Fact]
    public async Task a_webhook_the_provider_refuses_is_rejected_and_reaches_no_handler()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Rejected(WebhookRejection.Mismatch, "signature did not match"),
        };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, RecordingHandler<Purchased>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Rejected);
        host.GetRequiredService<HandledSignals>().Should().BeEmpty();
    }

    [Fact]
    public async Task a_verified_event_that_maps_to_no_signal_is_accepted()
    {
        var host = TestHost.Build(builder => builder.WithProviders(new FakePaymentProvider()));

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);
    }

    [Fact]
    public async Task the_signal_reaches_every_handler_registered_for_it_in_order()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, RecordingHandler<Purchased>>()
            .AddHandler<Purchased, SecondRecordingHandler>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);
        host.GetRequiredService<HandledSignals>().Should().Equal(
            "RecordingHandler:Purchased", "SecondRecordingHandler:Purchased");
    }

    [Fact]
    public async Task handlers_for_other_signals_do_not_run()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Refunded, RecordingHandler<Refunded>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);
        host.GetRequiredService<HandledSignals>().Should().BeEmpty();
    }

    [Fact]
    public async Task a_failing_handler_makes_the_webhook_fail_but_the_others_still_run()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, ThrowingHandler<Purchased>>()
            .AddHandler<Purchased, RecordingHandler<Purchased>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.HandlerFailed);
        host.GetRequiredService<HandledSignals>().Should().Equal(
            "ThrowingHandler:Purchased", "RecordingHandler:Purchased");
    }

    [Fact]
    public async Task a_handler_whose_own_call_times_out_fails_and_the_handlers_after_it_still_run()
    {
        // HttpClient reports its timeout as a TaskCanceledException, which is not the request being cancelled.
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, TimingOutHandler<Purchased>>()
            .AddHandler<Purchased, RecordingHandler<Purchased>>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.HandlerFailed);
        host.GetRequiredService<HandledSignals>().Should().Equal(
            "TimingOutHandler:Purchased", "RecordingHandler:Purchased");
    }

    [Fact]
    public async Task a_cancelled_request_stops_the_handlers_after_it()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, CancellingHandler<Purchased>>()
            .AddHandler<Purchased, RecordingHandler<Purchased>>());
        var request = host.GetRequiredService<RequestCancellation>();

        var receive = () => ReceiveAsync(host, cancellationToken: request.Source.Token);

        await receive.Should().ThrowAsync<OperationCanceledException>();
        host.GetRequiredService<HandledSignals>().Should().Equal("CancellingHandler:Purchased");
    }

    [Fact]
    public async Task a_dispatcher_registered_by_the_app_replaces_the_default()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(Signals.Purchased()) };
        var host = TestHost.Build(
            builder => builder
                .WithProviders(provider)
                .AddHandler<Purchased, RecordingHandler<Purchased>>(),
            services => services.AddScoped<ISignalDispatcher, QueueingDispatcher>());

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);

        // Queued, not run: the handlers belong to the app's worker now.
        host.GetRequiredService<HandledSignals>().Should().Equal("queued:Purchased");
    }

    // ── The log ───────────────────────────────────────────────────────────────
    // A sandbox run is judged from these lines, so each way a delivery can end has to leave one.

    private static readonly Purchased PurchaseWithIds = Signals.Purchased() with
    {
        EventId = "evt_7",
        Refs = new PaymentRefs(TransactionId: "txn_7", SubscriptionId: "sub_7"),
    };

    [Fact]
    public async Task an_event_that_raises_nothing_says_why_in_the_log()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Ignored("transaction.completed evt_9: its custom_data carries no subject."),
        };
        var host = TestHost.Build(builder => builder.WithProviders(provider));

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);

        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Should().Be(new LogLine(
            LogLevel.Information,
            "fake webhook accepted, no signal raised: transaction.completed evt_9: its custom_data carries no subject.",
            null));
    }

    [Fact]
    public async Task an_accepted_event_from_a_provider_that_gives_no_reason_is_still_logged()
    {
        var host = TestHost.Build(builder => builder.WithProviders(new FakePaymentProvider()));

        await ReceiveAsync(host);

        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Message
            .Should().Be("fake webhook accepted, no signal raised: the event is not one this provider maps.");
    }

    [Fact]
    public async Task a_rejected_webhook_is_logged_as_a_warning_with_the_reason()
    {
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Rejected(WebhookRejection.Mismatch, "signature did not match"),
        };
        var host = TestHost.Build(builder => builder.WithProviders(provider));

        await ReceiveAsync(host);

        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Should().Be(new LogLine(
            LogLevel.Warning, "Rejected fake webhook (Mismatch): signature did not match", null));
    }

    [Fact]
    public async Task a_webhook_for_a_provider_that_is_not_registered_is_logged_as_a_warning()
    {
        var host = TestHost.Build(builder => builder.WithProviders(new FakePaymentProvider("fake")));

        await ReceiveAsync(host, "stripe");

        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Should().Be(new LogLine(
            LogLevel.Warning, "Webhook addressed to stripe, which is not a registered provider.", null));
    }

    [Fact]
    public async Task each_handler_that_ran_is_logged_with_the_signal_and_the_ids_to_find_it_by()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, RecordingHandler<Purchased>>()
            .AddHandler<Purchased, SecondRecordingHandler>());

        await ReceiveAsync(host);

        host.GetRequiredService<CapturedLogs>().Select(l => (l.Level, l.Message)).Should().Equal(
            (LogLevel.Information, "fake Purchased evt_7 txn=txn_7 sub=sub_7: RecordingHandler`1 applied."),
            (LogLevel.Information, "fake Purchased evt_7 txn=txn_7 sub=sub_7: SecondRecordingHandler applied."));
    }

    [Fact]
    public async Task a_handler_that_failed_is_logged_as_an_error_with_its_exception()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, ThrowingHandler<Purchased>>());

        await ReceiveAsync(host);

        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Subject;
        line.Level.Should().Be(LogLevel.Error);
        line.Message.Should().Be("fake Purchased evt_7 txn=txn_7 sub=sub_7: ThrowingHandler`1 failed.");
        line.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task a_handler_that_timed_out_is_logged_as_an_error_with_its_exception()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, TimingOutHandler<Purchased>>());

        await ReceiveAsync(host);

        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Subject;
        line.Level.Should().Be(LogLevel.Error);
        line.Message.Should().Be("fake Purchased evt_7 txn=txn_7 sub=sub_7: TimingOutHandler`1 failed.");
        line.Exception.Should().BeOfType<TaskCanceledException>();
    }

    [Fact]
    public async Task a_read_that_throws_is_logged_as_an_error_and_the_exception_goes_on_to_the_host()
    {
        var provider = new FakePaymentProvider { ReadFailure = new HttpRequestException("The provider did not answer.") };
        var host = TestHost.Build(builder => builder.WithProviders(provider));

        var receive = () => ReceiveAsync(host);

        await receive.Should().ThrowAsync<HttpRequestException>();
        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Subject;
        line.Level.Should().Be(LogLevel.Error);
        line.Message.Should().Be(
            "fake webhook failed: HttpRequestException was thrown while the delivery was read or dispatched, "
            + "so the provider will deliver it again.");
        line.Exception.Should().BeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task a_read_that_failed_is_logged_with_its_event_and_its_exception_goes_on_to_the_host()
    {
        var failure = new HttpRequestException("The provider did not answer.");
        var provider = new FakePaymentProvider
        {
            Outcome = WebhookOutcome.Failed(failure).WithEvent("evt_8", "adjustment.updated", null),
        };
        var host = TestHost.Build(builder => builder.WithProviders(provider));

        var receive = () => ReceiveAsync(host);

        (await receive.Should().ThrowAsync<HttpRequestException>()).Which.Should().BeSameAs(failure);
        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Subject;
        line.Level.Should().Be(LogLevel.Error);
        line.Message.Should().Be(
            "fake webhook evt_8 failed: HttpRequestException was thrown while the delivery was read or dispatched, "
            + "so the provider will deliver it again.");
        line.Exception.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task a_dispatcher_that_throws_is_logged_with_the_event_it_was_dispatching()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(
            builder => builder.WithProviders(provider),
            services => services.AddScoped<ISignalDispatcher, ThrowingDispatcher>());

        var receive = () => ReceiveAsync(host);

        await receive.Should().ThrowAsync<InvalidOperationException>();
        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Message.Should().Be(
            "fake webhook evt_7 failed: InvalidOperationException was thrown while the delivery was read or dispatched, "
            + "so the provider will deliver it again.");
    }

    [Fact]
    public async Task a_request_cancelled_while_the_handlers_run_is_logged_as_a_warning()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder
            .WithProviders(provider)
            .AddHandler<Purchased, CancellingHandler<Purchased>>());
        var request = host.GetRequiredService<RequestCancellation>();

        var receive = () => ReceiveAsync(host, cancellationToken: request.Source.Token);

        await receive.Should().ThrowAsync<OperationCanceledException>();
        var line = host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Subject;
        line.Level.Should().Be(LogLevel.Warning);
        line.Message.Should().Be(
            "fake webhook evt_7 failed: The request was cancelled before the delivery finished, so the provider will deliver it again.");
    }

    [Fact]
    public async Task a_signal_that_no_handler_is_registered_for_is_logged_rather_than_passing_in_silence()
    {
        var provider = new FakePaymentProvider { Outcome = WebhookOutcome.Accepted(PurchaseWithIds) };
        var host = TestHost.Build(builder => builder.WithProviders(provider));

        (await ReceiveAsync(host)).Should().Be(WebhookStatus.Accepted);

        host.GetRequiredService<CapturedLogs>().Should().ContainSingle().Which.Should().Be(new LogLine(
            LogLevel.Information, "fake Purchased evt_7 txn=txn_7 sub=sub_7: no handler is registered for it.", null));
    }

    private sealed class SecondRecordingHandler(HandledSignals handled) : IPaymentHandler<Purchased>
    {
        public Task HandleAsync(Purchased signal, CancellationToken cancellationToken)
        {
            handled.Add("SecondRecordingHandler:Purchased");
            return Task.CompletedTask;
        }
    }

    private sealed class QueueingDispatcher(HandledSignals handled) : ISignalDispatcher
    {
        public Task<DispatchOutcome> DispatchAsync(PaymentSignal signal, CancellationToken cancellationToken)
        {
            handled.Add($"queued:{signal.GetType().Name}");
            return Task.FromResult(new DispatchOutcome(0, 0));
        }
    }
}
