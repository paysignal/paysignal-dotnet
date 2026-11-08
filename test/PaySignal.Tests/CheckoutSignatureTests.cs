using FluentAssertions;

namespace PaySignal.Tests;

/// <summary>
/// The signature on a checkout's own data. A checkout can be paid long after it was signed, so the format is
/// pinned: a change to it would drop the purchase of every checkout signed before.
/// </summary>
public class CheckoutSignatureTests
{
    private const string Key = "checkout_signing_key_test";

    private static readonly Dictionary<string, string> AppData = new()
    {
        ["product_id"] = "lpdf",
        ["account_id"] = "acct-1",
        ["context_name"] = "Système é",
    };

    private static string Sign(
        string priceId = "pri_pro",
        string subject = "user-1",
        string item = "professional",
        IReadOnlyDictionary<string, string>? appData = null,
        string key = Key) =>
        CheckoutSignature.Sign(key, priceId, subject, item, appData ?? AppData);

    [Fact]
    public void version_1_signs_known_data_the_same_as_ever()
    {
        // Worked out apart from this code, from the format in CheckoutSignature's remarks.
        Sign().Should().Be("v1:d911e0055bd628308b9cb3da9141548b34086cab8db5ac5ee276d052c8aff824");
    }

    [Fact]
    public void the_order_the_app_data_comes_in_does_not_change_the_signature()
    {
        var reversed = AppData.Reverse().ToDictionary(pair => pair.Key, pair => pair.Value);

        Sign(appData: reversed).Should().Be(Sign());
    }

    public static TheoryData<string, string> EveryField => new()
    {
        { "price", Sign(priceId: "pri_enterprise") },
        { "subject", Sign(subject: "user-2") },
        { "item", Sign(item: "enterprise") },
        { "an app data value", Sign(appData: new Dictionary<string, string>(AppData) { ["account_id"] = "acct-2" }) },
        { "an app data key added", Sign(appData: new Dictionary<string, string>(AppData) { ["license_id"] = "lic-1" }) },
        { "an app data key dropped", Sign(appData: AppData.Where(pair => pair.Key != "account_id").ToDictionary()) },
        { "the key", Sign(key: "another_apps_key") },
    };

    [Theory]
    [MemberData(nameof(EveryField))]
    public void a_change_to_any_field_changes_the_signature(string field, string signature)
    {
        signature.Should().NotBe(Sign(), $"{field} is signed");
    }

    [Fact]
    public void one_field_cannot_run_into_the_next()
    {
        Sign(subject: "user-1|pro", item: "fessional").Should().NotBe(Sign(subject: "user-1|", item: "professional"));
        Sign(subject: "ab", item: "c").Should().NotBe(Sign(subject: "a", item: "bc"));
    }

    [Fact]
    public void a_signature_verifies_for_the_data_it_was_made_for_and_no_other()
    {
        var signature = Sign();

        CheckoutSignature.Verifies(signature, Key, "pri_pro", "user-1", "professional", AppData).Should().BeTrue();
        CheckoutSignature.Verifies(signature, Key, "pri_pro", "user-1", "enterprise", AppData).Should().BeFalse();
        CheckoutSignature.Verifies(signature, "another_apps_key", "pri_pro", "user-1", "professional", AppData).Should().BeFalse();
        CheckoutSignature.Verifies(signature.ToUpperInvariant(), Key, "pri_pro", "user-1", "professional", AppData).Should().BeFalse();
        CheckoutSignature.Verifies("", Key, "pri_pro", "user-1", "professional", AppData).Should().BeFalse();
    }
}
