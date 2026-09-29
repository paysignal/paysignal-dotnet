using System.Net;
using System.Text;

namespace PaySignal.Tests.Paddle.TestSupport;

/// <summary>
/// IHttpClientFactory and handler stub for the "paddle" named client, for a check that calls more than
/// one Paddle endpoint (Reconciliation, the test-event sender): each path prefix gets its own queue of
/// scripted replies, taken in order. A path with an empty queue is a test bug, and throws.
/// </summary>
internal sealed class RoutedPaddleHttp(string baseAddress = "https://sandbox-api.paddle.com") : IHttpClientFactory
{
    private readonly RecordingHandler _handler = new();

    public IReadOnlyList<(HttpMethod Method, string Path, string? Body)> Requests => _handler.Requests;

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false) { BaseAddress = new Uri(baseAddress) };

    /// <summary>Queues a reply for the next request whose path starts with <paramref name="pathPrefix"/>.</summary>
    public RoutedPaddleHttp On(string pathPrefix, HttpStatusCode status, string body)
    {
        _handler.Queue(pathPrefix, status, body);
        return this;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Queue<(HttpStatusCode Status, string Body)>> _replies = new(StringComparer.Ordinal);

        public List<(HttpMethod Method, string Path, string? Body)> Requests { get; } = [];

        public void Queue(string prefix, HttpStatusCode status, string body)
        {
            if (!_replies.TryGetValue(prefix, out var queue))
                _replies[prefix] = queue = new Queue<(HttpStatusCode, string)>();

            queue.Enqueue((status, body));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri.PathAndQuery, body));

            var prefix = _replies.Keys
                .Where(candidate => path.StartsWith(candidate, StringComparison.Ordinal))
                .OrderByDescending(candidate => candidate.Length)
                .FirstOrDefault();

            if (prefix is null || _replies[prefix].Count == 0)
                throw new InvalidOperationException($"RoutedPaddleHttp has no scripted reply left for {request.Method} {path}.");

            var (status, replyBody) = _replies[prefix].Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(replyBody, Encoding.UTF8, "application/json") };
        }
    }
}
