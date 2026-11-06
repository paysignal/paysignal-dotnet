using System.Text.Json;

namespace PaySignal.Paddle;

/// <summary>What a Paddle list call read.</summary>
/// <param name="Items">The entities, in the order Paddle listed them.</param>
/// <param name="Truncated">
/// True when Paddle still had more at the page cap, so the list is incomplete: something missing from it may
/// simply not have been read.
/// </param>
internal sealed record PaddleList(IReadOnlyList<JsonElement> Items, bool Truncated);
