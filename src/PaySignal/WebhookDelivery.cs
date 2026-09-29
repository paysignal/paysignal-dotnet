using Microsoft.Extensions.Logging;
using PaySignal.Log;

namespace PaySignal;

/// <summary>
/// The links the handlers made for the delivery in flight. Scoped, so the handlers and the receiver that
/// writes the log afterwards share one per request.
/// </summary>
internal sealed class WebhookDelivery(ILogger<WebhookDelivery> logger) : IWebhookDelivery
{
    // Each link costs the log two small writes, by type and by record, so a handler that links in a loop
    // cannot turn one delivery into hundreds. Past the cap the link is dropped, not thrown: a throw would
    // fail the handler and have the provider redeliver, over the log's bookkeeping.
    internal const int MaxLinks = 10;

    private readonly List<DeliveryLink> _links = [];

    public IReadOnlyList<DeliveryLink> Links
    {
        get
        {
            lock (_links)
                return _links.ToList();
        }
    }

    public void Link(string type, string id)
    {
        DeliveryLink.ValidateType(type, nameof(type));
        DeliveryLink.ValidateId(id, nameof(id));
        var link = new DeliveryLink(type, id);

        // Locked for a dispatcher of the app's own that runs handlers side by side; the default runs them in turn.
        lock (_links)
        {
            if (_links.Contains(link))
                return;

            if (_links.Count == MaxLinks)
            {
                logger.LogWarning(
                    "A handler linked more than {MaxLinks} records to one delivery; {Type} {Id} is left out of the delivery log.",
                    MaxLinks, type, id);
                return;
            }

            _links.Add(link);
        }
    }
}
