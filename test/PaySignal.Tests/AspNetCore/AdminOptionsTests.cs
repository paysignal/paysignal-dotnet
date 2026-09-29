using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaySignal.AspNetCore;
using PaySignal.Log;

namespace PaySignal.Tests.AspNetCore;

public class AdminOptionsTests
{
    [Theory]
    [InlineData("https://elsewhere.example/refresh")]
    [InlineData("//elsewhere.example/refresh")]
    [InlineData("/\\elsewhere.example/refresh")]
    [InlineData("refresh")]
    public void TokenFrom_refuses_anything_but_a_path_on_the_apps_own_origin(string url)
    {
        var act = () => new AdminOptions().TokenFrom(url);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TokenFrom_takes_a_path_on_the_apps_own_origin()
    {
        var act = () => new AdminOptions().TokenFrom("/authstack/refresh");

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("203.0.113.7", false)]
    public async Task LocalRequestsOnly_allows_the_loopback_address_only(string address, bool allowed)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);

        (await AccessChecks.LocalRequestsOnly(context)).Should().Be(allowed);
    }

    [Fact]
    public async Task LocalRequestsOnly_refuses_a_request_with_no_address()
    {
        (await AccessChecks.LocalRequestsOnly(new DefaultHttpContext())).Should().BeFalse();
    }

    [Theory]
    [InlineData("license", "https://elsewhere.example/licenses/{id}")]
    [InlineData("license", "//elsewhere.example/licenses/{id}")]
    [InlineData("license", "/admin/licenses")]
    [InlineData("License", "/admin/licenses/{id}")]
    public void LinkTo_refuses_a_bad_type_or_anything_but_a_path_here_with_the_id_in_it(string type, string url)
    {
        var act = () => new AdminOptions().LinkTo(type, url);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void LinkTo_takes_a_path_here_with_the_id_in_it()
    {
        new AdminOptions().LinkTo("license", "/admin/licenses/{id}").LinkUrls
            .Should().Equal(new Dictionary<string, string> { ["license"] = "/admin/licenses/{id}" });
    }

    [Fact]
    public void a_log_is_registered_once_as_both_its_write_and_its_read_side()
    {
        var services = new ServiceCollection();
        services.AddPaySignal(new ConfigurationBuilder().Build()).AddAdmin(admin => admin.UseInMemoryLog());
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IWebhookLog>().Should().BeSameAs(provider.GetRequiredService<IWebhookLogReader>());
    }

    [Fact]
    public void without_a_log_nothing_is_registered()
    {
        var services = new ServiceCollection();
        services.AddPaySignal(new ConfigurationBuilder().Build()).AddAdmin(admin => admin.AllowAccess(_ => ValueTask.FromResult(true)));
        using var provider = services.BuildServiceProvider();

        provider.GetService<IWebhookLog>().Should().BeNull();
    }
}
