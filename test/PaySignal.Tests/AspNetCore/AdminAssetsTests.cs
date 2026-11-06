using System.Reflection;
using FluentAssertions;

namespace PaySignal.Tests.AspNetCore;

/// <summary>
/// Checks the frozen copy of @paysignal/ui's dist/admin embedded in this package: the copy landed, under
/// the names AdminEndpoints looks it up by. It does not rebuild the bundle or reach into paysignal-ui:
/// apps serve this copy, not the sibling repo, so this copy is what has to be right.
/// </summary>
public class AdminAssetsTests
{
    private static readonly Assembly PaySignalAssembly = typeof(PaySignalBuilder).Assembly;

    private static Stream Resource(string name)
    {
        var stream = PaySignalAssembly.GetManifestResourceStream(name);
        stream.Should().NotBeNull(
            $"the package should embed {name}; run `npm run build:admin` in paysignal-ui and commit the refreshed Admin/wwwroot");
        return stream!;
    }

    [Theory]
    [InlineData("paysignal-admin/index.html")]
    [InlineData("paysignal-admin/assets/admin.js")]
    [InlineData("paysignal-admin/assets/admin.css")]
    [InlineData("paysignal-admin/assets/relayout.css")]
    [InlineData("paysignal-admin/assets/paysignal-favicon.ico")]
    [InlineData("paysignal-admin/version.txt")]
    public void every_file_the_page_needs_is_embedded(string name)
    {
        using var stream = Resource(name);

        stream.Length.Should().BePositive();
    }

    [Fact]
    public void the_page_carries_every_placeholder_the_server_fills_in()
    {
        using var reader = new StreamReader(Resource("paysignal-admin/index.html"));
        var html = reader.ReadToEnd();

        html.Should().Contain("<base href=\"%ADMIN_BASE%\">");
        html.Should().Contain("assets/%ADMIN_VERSION%/admin.js");
        html.Should().Contain("assets/%ADMIN_VERSION%/admin.css");
        html.Should().Contain("assets/%ADMIN_VERSION%/relayout.css");
        // The plain form in the attribute a person reads, not the URL-escaped %ADMIN_VERSION%.
        html.Should().Contain("version=\"%ADMIN_VERSION_PLAIN%\"");
        html.Should().Contain("token-url=\"%ADMIN_TOKEN_URL%\"");
        html.Should().Contain("token-field=\"%ADMIN_TOKEN_FIELD%\"");
        html.Should().Contain("app-root=\"%ADMIN_APP_ROOT%\"");
    }
}
