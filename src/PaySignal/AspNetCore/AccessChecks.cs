using System.Net;
using Microsoft.AspNetCore.Http;

namespace PaySignal.AspNetCore;

/// <summary>Ready-made predicates for <see cref="AdminOptions.AllowAccess"/>.</summary>
public static class AccessChecks
{
    /// <summary>
    /// Allows requests from the local machine only, for an app with no sign-in of its own. Behind a
    /// proxy or a CDN no request is local, so this only ever opens the area on a developer's machine.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>True when the request came from a loopback address.</returns>
    public static ValueTask<bool> LocalRequestsOnly(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult(IPAddress.IsLoopback(context.Connection.RemoteIpAddress ?? IPAddress.None));
    }
}
