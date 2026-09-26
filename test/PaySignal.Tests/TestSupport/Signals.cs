namespace PaySignal.Tests.TestSupport;

/// <summary>Signals with just enough filled in for the dispatch tests.</summary>
internal static class Signals
{
    public static Purchased Purchased(string provider = "fake") =>
        new(provider, new PaymentRefs(TransactionId: "txn_1"), "user-1", "pro", new Dictionary<string, string>());

    public static Refunded Refunded(string provider = "fake") =>
        new(provider, new PaymentRefs(TransactionId: "txn_1", AdjustmentId: "adj_1"));
}
