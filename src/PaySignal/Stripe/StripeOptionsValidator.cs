using Microsoft.Extensions.Options;

namespace PaySignal.Stripe;

/// <summary>
/// Checks the setting that would otherwise fail only once used: a tolerance that rejects nearly every webhook as
/// stale. Run at startup, so the app doesn't start with it.
/// </summary>
internal sealed class StripeOptionsValidator : IValidateOptions<StripeOptions>
{
    public ValidateOptionsResult Validate(string? name, StripeOptions options) =>
        options.WebhookToleranceSeconds <= 0
            ? ValidateOptionsResult.Fail(
                $"Stripe's WebhookToleranceSeconds is {options.WebhookToleranceSeconds}, but must be above 0: "
                + "nearly every webhook would be rejected as stale.")
            : ValidateOptionsResult.Success;
}
