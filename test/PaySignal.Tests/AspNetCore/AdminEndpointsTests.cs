using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using PaySignal.AspNetCore;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests.AspNetCore;

public class AdminEndpointsTests
{
    // Stands in for the app's own authentication: a request carrying this header is signed in as the
    // address in it, the way the app's JWT or cookie handler would set HttpContext.User.
    private const string UserHeader = "X-Test-User";

    private static readonly Action<AdminOptions> Allowed = admin => admin.AllowAccess(_ => ValueTask.FromResult(true));
    private static readonly Action<AdminOptions> Refused = admin => admin.AllowAccess(_ => ValueTask.FromResult(false));

    private static async Task<HttpClient> ClientAsync(
        Action<AdminOptions>? admin,
        string prefix = "paysignal",
        CapturedLogs? logs = null,
        Action<PaySignalBuilder>? paySignal = null,
        string? pathBase = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        if (logs is not null)
            builder.Logging.AddProvider(logs.Provider);

        var paySignalBuilder = builder.Services.AddPaySignal(builder.Configuration);
        paySignal?.Invoke(paySignalBuilder);
        if (admin is not null)
            paySignalBuilder.AddAdmin(admin);

        var app = builder.Build();
        if (pathBase is not null)
        {
            // Routing must come after it, or it routes on the full path before the base is taken off.
            app.UsePathBase(pathBase);
            app.UseRouting();
        }

        app.Use((context, next) =>
        {
            if (context.Request.Headers.TryGetValue(UserHeader, out var email))
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("email", email.ToString()), new Claim("name", "Test Admin")], authenticationType: "test"));
            }

            return next(context);
        });
        app.MapPaySignal(prefix);
        await app.StartAsync();

        return app.GetTestClient();
    }

    private static Task<HttpResponseMessage> GetAsUserAsync(HttpClient client, string path, string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(UserHeader, email);
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    // ── Whether the area is mapped ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task nothing_is_mapped_without_AddAdmin()
    {
        var client = await ClientAsync(admin: null);

        var response = await client.GetAsync("/paysignal/admin");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task nothing_is_mapped_without_AllowAccess_and_the_log_says_why()
    {
        var logs = new CapturedLogs();
        var client = await ClientAsync(admin: _ => { }, logs: logs);

        var response = await client.GetAsync("/paysignal/admin");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        logs.Should().Contain(line => line.Level == LogLevel.Warning && line.Message.Contains("AllowAccess"));
    }

    [Fact]
    public async Task the_webhook_route_still_works_alongside_the_area()
    {
        var client = await ClientAsync(Allowed, paySignal: builder => builder.WithProviders(new FakePaymentProvider("fake")));

        var response = await client.PostAsync("/paysignal/webhook/fake", new StringContent("{}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── The page ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task the_page_is_served_to_anyone_with_its_placeholders_filled_in()
    {
        // Refused: the page is code with no data, so AllowAccess guards the API, not this.
        var client = await ClientAsync(Refused);

        var response = await client.GetAsync("/paysignal/admin");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("<paysignal-admin-app");
        html.Should().Contain("<base href=\"/paysignal/admin/\">");
        html.Should().NotContain("%ADMIN_");
        html.Should().MatchRegex("assets/[^\"/]+/admin\\.js");
    }

    [Fact]
    public async Task a_deep_link_gets_the_same_page()
    {
        var client = await ClientAsync(Allowed);

        var root = await client.GetStringAsync("/paysignal/admin");
        var deep = await client.GetStringAsync("/paysignal/admin/deliveries/anything");

        deep.Should().Be(root);
    }

    [Fact]
    public async Task the_page_is_never_cached()
    {
        var client = await ClientAsync(Allowed);

        var response = await client.GetAsync("/paysignal/admin");

        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    [Fact]
    public async Task admin_responses_carry_the_security_headers()
    {
        var client = await ClientAsync(Allowed);

        var response = await client.GetAsync("/paysignal/admin");

        response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle()
            .Which.Should().Be("default-src 'self'; frame-ancestors 'none'");
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle().Which.Should().Be("nosniff");
        response.Headers.GetValues("Referrer-Policy").Should().ContainSingle().Which.Should().Be("no-referrer");
    }

    [Fact]
    public async Task the_version_attribute_is_plain_text_with_a_short_commit()
    {
        var client = await ClientAsync(Allowed);

        var html = await client.GetStringAsync("/paysignal/admin");
        var version = Regex.Match(html, "<paysignal-admin-app version=\"([^\"]*)\"").Groups[1].Value;

        version.Should().NotBeEmpty();
        // Plain, not URL-escaped: a person reads it, and the escaped form shows a git build's "+" as "%2B".
        version.Should().NotContain("%");
        var plus = version.IndexOf('+');
        if (plus >= 0)
            (version.Length - plus - 1).Should().BeLessThanOrEqualTo(8);
    }

    [Theory]
    [InlineData("0.1.5", "0.1.5")]
    [InlineData("0.1.5+315e5457a889b2c77c5908157b88c85903fe1cdc", "0.1.5+315e5457")]
    [InlineData("0.1.5+12345678", "0.1.5+12345678")]
    [InlineData("0.1.5+abc", "0.1.5+abc")]
    public void ShortenGitSha_keeps_eight_characters_of_the_commit(string version, string expected)
    {
        AdminEndpoints.ShortenGitSha(version).Should().Be(expected);
    }

    [Fact]
    public async Task TokenFrom_reaches_the_page_html_encoded()
    {
        var client = await ClientAsync(admin => admin
            .AllowAccess(_ => ValueTask.FromResult(true))
            .TokenFrom("/auth/refresh?a=1&b=2", "access_token"));

        var html = await client.GetStringAsync("/paysignal/admin");

        html.Should().Contain("token-url=\"/auth/refresh?a=1&amp;b=2\"");
        html.Should().Contain("token-field=\"access_token\"");
    }

    [Fact]
    public async Task without_TokenFrom_the_page_gets_no_token_url()
    {
        var client = await ClientAsync(Allowed);

        var html = await client.GetStringAsync("/paysignal/admin");

        html.Should().Contain("token-url=\"\"");
        html.Should().Contain("token-field=\"accessToken\"");
    }

    [Fact]
    public async Task the_area_moves_with_the_prefix()
    {
        var client = await ClientAsync(Allowed, prefix: "/api/payments/");

        var html = await client.GetStringAsync("/api/payments/admin");

        html.Should().Contain("<base href=\"/api/payments/admin/\">");
    }

    [Fact]
    public async Task an_empty_prefix_does_not_make_the_base_protocol_relative()
    {
        var client = await ClientAsync(Allowed, prefix: "");

        var html = await client.GetStringAsync("/admin");

        // "//admin/" would send every asset request to a host named "admin".
        html.Should().Contain("<base href=\"/admin/\">");
    }

    [Fact]
    public async Task under_a_path_base_the_base_is_the_areas_root_below_it()
    {
        var client = await ClientAsync(Allowed, pathBase: "/myapp");

        var html = await client.GetStringAsync("/myapp/paysignal/admin/deliveries");

        // The page resolves its API and assets against this, so without the path base it never loads.
        html.Should().Contain("<base href=\"/myapp/paysignal/admin/\">");
        html.Should().Contain("app-root=\"/myapp/\"");
    }

    [Fact]
    public async Task without_a_path_base_the_app_starts_at_the_root()
    {
        var client = await ClientAsync(Allowed);

        var html = await client.GetStringAsync("/paysignal/admin");

        html.Should().Contain("app-root=\"/\"");
    }

    [Fact]
    public async Task the_base_follows_each_requests_path_base()
    {
        var client = await ClientAsync(Allowed, pathBase: "/myapp");

        var under = await client.GetStringAsync("/myapp/paysignal/admin");
        var direct = await client.GetStringAsync("/paysignal/admin");

        under.Should().Contain("<base href=\"/myapp/paysignal/admin/\">");
        direct.Should().Contain("<base href=\"/paysignal/admin/\">");
    }

    [Fact]
    public async Task under_a_path_base_the_api_answers_where_the_page_asks()
    {
        var client = await ClientAsync(Allowed, pathBase: "/myapp");

        var response = await client.GetAsync("/myapp/paysignal/admin/api/self");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── Assets ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task a_versioned_asset_is_served_and_cached_for_a_year()
    {
        var client = await ClientAsync(Allowed);

        var response = await client.GetAsync("/paysignal/admin/assets/any-version/admin.js");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/javascript");
        var cache = response.Headers.CacheControl!;
        cache.Public.Should().BeTrue();
        cache.MaxAge.Should().Be(TimeSpan.FromDays(365));
        cache.ToString().Should().Contain("immutable");
    }

    [Fact]
    public async Task the_version_segment_is_ignored()
    {
        var client = await ClientAsync(Allowed);

        var one = await client.GetByteArrayAsync("/paysignal/admin/assets/0.1.5/admin.css");
        var other = await client.GetByteArrayAsync("/paysignal/admin/assets/9.9.9+abcdef12/admin.css");

        other.Should().Equal(one);
    }

    [Fact]
    public async Task an_unknown_asset_is_not_found_and_not_cached()
    {
        var client = await ClientAsync(Allowed);

        var response = await client.GetAsync("/paysignal/admin/assets/any-version/missing.js");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    // ── The API ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task a_refused_request_that_is_not_signed_in_is_told_to_sign_in()
    {
        var client = await ClientAsync(Refused);

        var response = await client.GetAsync("/paysignal/admin/api/self");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("sign_in_required");
    }

    [Fact]
    public async Task a_refused_request_that_is_signed_in_is_forbidden()
    {
        var client = await ClientAsync(Refused);

        var response = await GetAsUserAsync(client, "/paysignal/admin/api/self", "someone@example.com");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await JsonOf(response)).GetProperty("status").GetString().Should().Be("forbidden");
    }

    [Fact]
    public async Task an_allowed_request_is_told_who_is_signed_in()
    {
        var client = await ClientAsync(Allowed);

        var response = await GetAsUserAsync(client, "/paysignal/admin/api/self", "admin@example.com");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var self = await JsonOf(response);
        self.GetProperty("email").GetString().Should().Be("admin@example.com");
        self.GetProperty("name").GetString().Should().Be("Test Admin");
    }

    [Fact]
    public async Task the_predicate_sees_the_apps_user()
    {
        var client = await ClientAsync(admin => admin.AllowAccess(context =>
            ValueTask.FromResult(context.User.FindFirst("email")?.Value == "admin@example.com")));

        var admin = await GetAsUserAsync(client, "/paysignal/admin/api/self", "admin@example.com");
        var other = await GetAsUserAsync(client, "/paysignal/admin/api/self", "other@example.com");

        admin.StatusCode.Should().Be(HttpStatusCode.OK);
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task the_api_is_never_cached()
    {
        var client = await ClientAsync(Allowed);

        var response = await client.GetAsync("/paysignal/admin/api/self");

        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }
}
