using FluentAssertions;
using System.Net;
using System.Text;

namespace PaySignal.Tests.Paddle.TestSupport;

/// <summary>
/// IHttpClientFactory and handler stub for the "paddle" named client. Answers every request the
/// same way and records each one, so tests can assert on what was sent to Paddle.
/// </summary>
internal sealed class FakePaddleHttp(
    HttpStatusCode statusCode,
    string responseBody,
    string baseAddress = "https://paddle.test",
    HttpStatusCode? writeStatusCode = null) : IHttpClientFactory
{
    private readonly RecordingHandler _handler = new(statusCode, responseBody, writeStatusCode);

    public IReadOnlyList<RecordedRequest> Requests => _handler.Requests;

    public RecordedRequest Only => Requests.Should().ContainSingle().Which;

    public HttpClient CreateClient(string name) =>
        new(_handler, disposeHandler: false) { BaseAddress = new Uri(baseAddress) };

    public sealed record RecordedRequest(HttpMethod Method, string Path, string? Body);

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody, HttpStatusCode? writeStatusCode)
        : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.PathAndQuery, body));

            // A test can have the reads succeed and the writes fail, as when a key may read but not write.
            var status = request.Method != HttpMethod.Get && writeStatusCode is { } write ? write : statusCode;

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
            };
        }
    }
}
