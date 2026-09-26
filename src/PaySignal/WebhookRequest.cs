namespace PaySignal;

/// <summary>
/// A webhook delivery as it arrived: the raw body and the headers. The body is the exact text
/// received, because providers sign it and any re-serialisation breaks the signature.
/// </summary>
public sealed class WebhookRequest
{
    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a request from the raw body and the headers it came with.</summary>
    public WebhookRequest(string body, IEnumerable<KeyValuePair<string, string>> headers)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(headers);

        Body = body;
        foreach (var (name, value) in headers)
            _headers[name] = value;
    }

    /// <summary>The request body, byte for byte as received.</summary>
    public string Body { get; }

    /// <summary>The value of a header, matched without regard to case, or null if it was not sent.</summary>
    public string? Header(string name) => _headers.GetValueOrDefault(name);
}
