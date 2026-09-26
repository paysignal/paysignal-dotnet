using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class WebhookReceiverTests
{
    private static readonly WebhookRequest Anything = new("{}", []);

    private static async Task<WebhookStatus> ReceiveAsync(
        ServiceProvider host, string provider = "fake")
    {
        await using var scope = host.CreateAsyncScope();
        var receiver = scope.ServiceProvider.GetRequiredService<IWebhookReceiver>();
        return await receiver.ReceiveAsync(provider, Anything, CancellationToken.None);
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
