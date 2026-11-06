using FluentAssertions;
using PaySignal.Log;

namespace PaySignal.Tests.Log;

public class DeliveryFilterTests
{
    private static readonly WebhookLogEntry Entry = new("e1", "paddle", DateTimeOffset.UnixEpoch, DeliveryOutcome.Accepted)
    {
        EventId = "evt_1",
        Refs = new PaymentRefs("txn_1", "sub_1", "ctm_1"),
        Links = [new DeliveryLink("license", "L-1")],
    };

    public static TheoryData<DeliveryFilter, bool> Cases => new()
    {
        { DeliveryFilter.All, true },
        { DeliveryFilter.ByProvider("paddle"), true },
        { DeliveryFilter.ByProvider("stripe"), false },
        { DeliveryFilter.ByEvent("paddle", "evt_1"), true },
        { DeliveryFilter.ByEvent("paddle", "evt_2"), false },
        { DeliveryFilter.ByEvent("stripe", "evt_1"), false },
        { DeliveryFilter.ByTransaction("paddle", "txn_1"), true },
        { DeliveryFilter.ByTransaction("paddle", "txn_2"), false },
        { DeliveryFilter.ByTransaction("stripe", "txn_1"), false },
        { DeliveryFilter.BySubscription("paddle", "sub_1"), true },
        { DeliveryFilter.BySubscription("paddle", "sub_2"), false },
        { DeliveryFilter.BySubscription("stripe", "sub_1"), false },
        { DeliveryFilter.ByCustomer("paddle", "ctm_1"), true },
        { DeliveryFilter.ByCustomer("paddle", "ctm_2"), false },
        { DeliveryFilter.ByCustomer("stripe", "ctm_1"), false },
        { DeliveryFilter.ByLink("license"), true },
        { DeliveryFilter.ByLink("license", "L-1"), true },
        { DeliveryFilter.ByLink("license", "L-2"), false },
        { DeliveryFilter.ByLink("account"), false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void a_filter_matches_the_entries_it_names(DeliveryFilter filter, bool matches)
    {
        filter.Matches(Entry).Should().Be(matches);
    }

    [Fact]
    public void an_entry_with_no_ids_matches_no_id_filter()
    {
        var bare = new WebhookLogEntry("e2", "paddle", DateTimeOffset.UnixEpoch, DeliveryOutcome.Rejected);

        DeliveryFilter.BySubscription("paddle", "sub_1").Matches(bare).Should().BeFalse();
    }

    [Fact]
    public void a_link_filter_takes_only_a_link_type()
    {
        var act = () => DeliveryFilter.ByLink("License");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void an_id_filter_needs_an_id()
    {
        var act = () => DeliveryFilter.ByEvent("paddle", " ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void an_id_filter_needs_its_provider()
    {
        var act = () => DeliveryFilter.ByEvent(" ", "evt_1");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void a_link_filter_matches_whatever_the_provider()
    {
        var stripe = Entry with { Provider = "stripe" };

        DeliveryFilter.ByLink("license", "L-1").Matches(stripe).Should().BeTrue();
    }
}
