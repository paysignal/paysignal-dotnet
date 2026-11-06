using Microsoft.Extensions.Options;

namespace PaySignal.Paddle;

/// <summary>
/// Checks the settings that would otherwise fail only once used: a tolerance that rejects nearly every webhook as
/// stale, and an API address the client can't call. Run at startup, so the app doesn't start with them.
/// </summary>
internal sealed class PaddleOptionsValidator : IValidateOptions<PaddleOptions>
{
    public ValidateOptionsResult Validate(string? name, PaddleOptions options)
    {
        var failures = new List<string>();

        if (options.WebhookToleranceSeconds <= 0)
        {
            failures.Add(
                $"Paddle's WebhookToleranceSeconds is {options.WebhookToleranceSeconds}, but must be above 0: "
                + "nearly every webhook would be rejected as stale.");
        }

        // Blank falls back to the live API; anything else is used as it is.
        if (!string.IsNullOrWhiteSpace(options.ApiUrl) && !IsWebAddress(options.ApiUrl))
        {
            failures.Add(
                $"Paddle's ApiUrl is '{options.ApiUrl}', but must be an absolute http or https address, "
                + $"such as {PaddleOptions.DefaultApiUrl} or https://sandbox-api.paddle.com.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    // Not UriKind.Absolute alone: on Linux and macOS a path such as /paddle parses as an absolute file URI.
    private static bool IsWebAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
