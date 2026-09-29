namespace PaySignal.Log;

/// <summary>
/// One of the app's own records that a delivery touched, as a handler named it with
/// <see cref="IWebhookDelivery.Link"/>. The type and id are kept apart, so no app invents a format for
/// joining them and PaySignal never parses one.
/// </summary>
/// <param name="Type">What kind of record, such as <c>license</c>.</param>
/// <param name="Id">The record's id in the app, such as <c>L-ABC123</c>.</param>
public sealed record DeliveryLink(string Type, string Id)
{
    internal const int MaxTypeLength = 32;
    internal const int MaxIdLength = 128;

    /// <summary>A letter, then letters, digits, "-" or "_", all lowercase ASCII, 32 at most.</summary>
    internal static bool IsValidType(string? type) =>
        !string.IsNullOrEmpty(type)
        && type.Length <= MaxTypeLength
        && char.IsAsciiLetterLower(type[0])
        && type.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_');

    internal static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id)
        && id.Length <= MaxIdLength
        && !id.Any(char.IsControl);

    internal static void ValidateType(string type, string parameter)
    {
        if (!IsValidType(type))
        {
            throw new ArgumentException(
                $"A link type is a short lowercase token such as 'license': a letter, then letters, digits, '-' or '_', "
                + $"{MaxTypeLength} characters at most. '{type}' is not.",
                parameter);
        }
    }

    internal static void ValidateId(string id, string parameter)
    {
        if (!IsValidId(id))
        {
            throw new ArgumentException(
                $"A link id is the record's id in the app: not empty, {MaxIdLength} characters at most, and no control characters.",
                parameter);
        }
    }
}
