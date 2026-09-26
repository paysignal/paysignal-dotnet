using FluentAssertions;
using PaySignal.AspNetCore;

namespace PaySignal.Tests.AspNetCore;

public class WebhookStatusExtensionsTests
{
    [Theory]
    [InlineData(WebhookStatus.Accepted, 200)]
    [InlineData(WebhookStatus.Rejected, 401)]
    [InlineData(WebhookStatus.UnknownProvider, 404)]
    [InlineData(WebhookStatus.HandlerFailed, 500)]
    public void each_status_maps_to_the_http_status_the_provider_should_see(WebhookStatus status, int expected)
    {
        status.ToStatusCode().Should().Be(expected);
    }
}
