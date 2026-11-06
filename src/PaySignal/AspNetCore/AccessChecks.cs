using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PaySignal.AspNetCore;

/// <summary>Ready-made predicates for <see cref="AdminOptions.AllowAccess"/>.</summary>
public static class AccessChecks
{
    // Each one says a proxy passed the request on. Their absence proves nothing: nginx's default
    // proxy_pass adds none of them, which is why the environment is checked as well.
    private static readonly string[] ForwardedHeaders = ["Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP"];

    /// <summary>
    /// Opens the area on a developer's own machine, for an app with no sign-in of its own: a request from a
    /// loopback address, carrying no forwarded header, to an app running in the Development environment.
    /// The address alone is not enough. A proxy on the same host (nginx, a sidecar, a container adapter)
    /// connects from loopback, so behind one every request from the internet would pass, and a proxy need
    /// not say it forwarded anything. An app deployed in Development is open to that, so never deploy one
    /// that uses this.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>True for a local, unforwarded request to an app in Development.</returns>
    public static ValueTask<bool> DevelopmentOnly(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var environment = context.RequestServices?.GetService<IHostEnvironment>();
        var allowed = environment is not null
            && environment.IsDevelopment()
            && IPAddress.IsLoopback(context.Connection.RemoteIpAddress ?? IPAddress.None)
            && !ForwardedHeaders.Any(context.Request.Headers.ContainsKey);

        return ValueTask.FromResult(allowed);
    }
}
