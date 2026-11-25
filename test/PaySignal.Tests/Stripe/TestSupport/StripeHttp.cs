using System.Net;
using System.Text;

namespace PaySignal.Tests.Stripe.TestSupport;

/// <summary>
/// IHttpClientFactory and handler stub for the "stripe" named client. Each request, as <c>GET /v1/path?query</c> with
/// its query unescaped, gets its own queue of scripted replies, taken in order; the last one repeats. A reply can also
/// be a failure to reach Stripe at all. A request nothing was scripted for is a test bug, and throws. Every request is
/// recorded, with its form body decoded and its headers.
/// </summary>
internal sealed class StripeHttp : IHttpClientFactory
{
    private readonly Handler _handler = new();

    public IReadOnlyList<Sent> Requests => _handler.Requests;

    /// <summary>Each request as <c>METHOD /path?query</c>, its query unescaped, in the order sent.</summary>
    public IReadOnlyList<string> Lines => _handler.Requests.Select(sent => sent.Line).ToList();

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false) { BaseAddress = new Uri("https://api.stripe.com") };

    /// <summary>Answers a request, such as <c>GET /v1/prices/price_1</c>, with a status and a body.</summary>
    public StripeHttp On(string request, HttpStatusCode status, string body)
    {
        _handler.Queue(request, (status, body, null));
        return this;
    }

    /// <summary>Answers a request with 200 and a body.</summary>
    public StripeHttp On(string request, string body) => On(request, HttpStatusCode.OK, body);

    /// <summary>Has a request throw, the way HttpClient does when Stripe cannot be reached or times out.</summary>
    public StripeHttp Fail(string request, Exception failure)
    {
        _handler.Queue(request, (default, string.Empty, failure));
        return this;
    }

    public sealed record Sent(HttpMethod Method, string Line, IReadOnlyDictionary<string, string> Form, HttpRequestMessage Message)
    {
        public string? Header(string name) =>
            Message.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
    }

    private sealed class Handler : HttpMessageHandler
    {
        private readonly Dictionary<string, List<(HttpStatusCode Status, string Body, Exception? Failure)>> _replies = new(StringComparer.Ordinal);

        public List<Sent> Requests { get; } = [];

        public void Queue(string request, (HttpStatusCode, string, Exception?) reply)
        {
            if (!_replies.TryGetValue(request, out var queue))
                _replies[request] = queue = [];

            queue.Add(reply);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var line = $"{request.Method} {Uri.UnescapeDataString(request.RequestUri!.PathAndQuery)}";
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var form = body.Length == 0
                ? new Dictionary<string, string>()
                : body.Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(
                    pair => Uri.UnescapeDataString(pair[0].Replace('+', ' ')),
                    pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')),
                    StringComparer.Ordinal);
            Requests.Add(new Sent(request.Method, line, form, request));

            if (!_replies.TryGetValue(line, out var queue) || queue.Count == 0)
                throw new InvalidOperationException($"StripeHttp has no reply scripted for {line}.");

            var (status, replyBody, failure) = queue.Count > 1 ? Take(queue) : queue[0];
            if (failure is not null)
                throw failure;

            return new HttpResponseMessage(status) { Content = new StringContent(replyBody, Encoding.UTF8, "application/json") };
        }

        private static (HttpStatusCode, string, Exception?) Take(List<(HttpStatusCode, string, Exception?)> queue)
        {
            var reply = queue[0];
            queue.RemoveAt(0);
            return reply;
        }
    }
}
