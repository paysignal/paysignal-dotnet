using FluentAssertions;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

public class WebhookOutcomeTests
{
    [Fact]
    public void naming_the_event_keeps_the_signal_and_the_detail()
    {
        var signal = Signals.Purchased();
        var at = DateTimeOffset.Parse("2026-09-28T10:00:00Z");

        var outcome = WebhookOutcome.Accepted(signal).WithEvent("evt_1", "transaction.completed", at);

        outcome.Signal.Should().BeSameAs(signal);
        outcome.EventId.Should().Be("evt_1");
        outcome.EventType.Should().Be("transaction.completed");
        outcome.OccurredAt.Should().Be(at);
        WebhookOutcome.Ignored("why").WithEvent("evt_2", null, null).Detail.Should().Be("why");
    }

    [Fact]
    public void a_refusal_names_no_event_since_its_body_is_not_read()
    {
        var act = () => WebhookOutcome.Rejected(WebhookRejection.Mismatch, "wrong secret").WithEvent("evt_1", null, null);

        act.Should().Throw<InvalidOperationException>();
    }
}
