using Microsoft.AspNetCore.Http;

namespace PaySignal.AspNetCore;

/// <summary>Maps how a webhook was received to the HTTP status the provider should see.</summary>
public static class WebhookStatusExtensions
{
    /// <summary>
    /// 200 for a webhook that was accepted, 401 for one that failed verification, 404 for an
    /// unregistered provider, and 500 when a handler failed, so the provider redelivers the event.
    /// </summary>
    public static int ToStatusCode(this WebhookStatus status) => status switch
    {
        WebhookStatus.Accepted => StatusCodes.Status200OK,
        WebhookStatus.Rejected => StatusCodes.Status401Unauthorized,
        WebhookStatus.UnknownProvider => StatusCodes.Status404NotFound,
        WebhookStatus.HandlerFailed => StatusCodes.Status500InternalServerError,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown webhook status."),
    };
}
