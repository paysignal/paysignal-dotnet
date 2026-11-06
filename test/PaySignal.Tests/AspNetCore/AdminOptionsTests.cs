using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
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
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.6")]
    [InlineData("::1")]
    public async Task DevelopmentOnly_allows_an_unforwarded_loopback_request_in_Development(string address)
    {
        var context = RequestTo(Environments.Development, address);

        (await AccessChecks.DevelopmentOnly(context)).Should().BeTrue();
    }

    [Theory]
    [InlineData("Forwarded", "for=203.0.113.7")]
    [InlineData("X-Forwarded-For", "203.0.113.7")]
    [InlineData("X-Forwarded-Host", "app.example")]
    [InlineData("X-Forwarded-Proto", "https")]
    [InlineData("X-Real-IP", "203.0.113.7")]
    public async Task DevelopmentOnly_refuses_a_loopback_proxy_that_says_it_forwarded(string header, string value)
    {
        var context = RequestTo(Environments.Development, "127.0.0.1");
        context.Request.Headers[header] = value;

        (await AccessChecks.DevelopmentOnly(context)).Should().BeFalse();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task DevelopmentOnly_refuses_a_loopback_proxy_with_no_forwarded_header_outside_Development(string environment)
    {
        // nginx's default proxy_pass: loopback, and nothing to say it forwarded the request.
        var context = RequestTo(environment, "127.0.0.1");

        (await AccessChecks.DevelopmentOnly(context)).Should().BeFalse();
    }

    [Fact]
    public async Task DevelopmentOnly_refuses_another_address_in_Development()
    {
        (await AccessChecks.DevelopmentOnly(RequestTo(Environments.Development, "203.0.113.7"))).Should().BeFalse();
    }

    [Fact]
    public async Task DevelopmentOnly_refuses_a_request_with_no_address()
    {
        var context = RequestTo(Environments.Development, null);

        (await AccessChecks.DevelopmentOnly(context)).Should().BeFalse();
    }

    [Fact]
    public async Task DevelopmentOnly_refuses_when_the_app_has_no_environment()
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;

        (await AccessChecks.DevelopmentOnly(context)).Should().BeFalse();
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

    private static DefaultHttpContext RequestTo(string environment, string? address)
    {
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(environment);

        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(host).BuildServiceProvider(),
        };
        if (address is not null)
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);

        return context;
    }
}
