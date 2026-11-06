using System.Text.Json;
using FluentAssertions;

namespace PaySignal.Tests;

/// <summary>
/// <see cref="CheckoutSession"/> serialises to the spec's <c>CheckoutSession</c>, the shape
/// <c>&lt;paysignal-checkout&gt;</c> reads, so an app's checkout route can answer with it as it is: under
/// ASP.NET Core's own JSON defaults, and under a naming policy an app has set for the rest of its API.
/// </summary>
public class CheckoutSessionTests
{
    public static TheoryData<string> Serialisers => new(["no options", "ASP.NET Core's defaults", "snake_case names"]);

    [Theory]
    [MemberData(nameof(Serialisers))]
    public void a_paddle_checkout_serialises_to_the_shape_the_checkout_element_reads(string serialiser)
    {
        var json = JsonSerializer.Serialize(new CheckoutSession("txn_01m6pwkxz4hv5a873wdsdb5j3n", CheckoutUrl: null), Options(serialiser));

        json.Should().Be("""{"transactionId":"txn_01m6pwkxz4hv5a873wdsdb5j3n","checkoutUrl":null}""");
    }

    [Theory]
    [MemberData(nameof(Serialisers))]
    public void a_hosted_checkout_serialises_with_its_url(string serialiser)
    {
        var json = JsonSerializer.Serialize(new CheckoutSession("cs_1", "https://pay.example/cs_1"), Options(serialiser));

        json.Should().Be("""{"transactionId":"cs_1","checkoutUrl":"https://pay.example/cs_1"}""");
    }

    private static JsonSerializerOptions Options(string serialiser) => serialiser switch
    {
        "no options" => JsonSerializerOptions.Default,
        "ASP.NET Core's defaults" => JsonSerializerOptions.Web,
        "snake_case names" => new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower },
        _ => throw new ArgumentOutOfRangeException(nameof(serialiser), serialiser, "No such serialiser in this test."),
    };
}
