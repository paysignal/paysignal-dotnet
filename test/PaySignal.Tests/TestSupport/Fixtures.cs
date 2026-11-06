using System.Text.Json.Nodes;

namespace PaySignal.Tests.TestSupport;

/// <summary>
/// The recorded provider payloads in <c>test/fixtures</c>: a frozen copy of the main repo's <c>spec/fixtures</c>,
/// copied into the test output by the project file.
/// </summary>
internal static class Fixtures
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "fixtures");

    /// <summary>
    /// The case names in a folder: each payload's file name without <c>.json</c>. An outcome file beside a payload
    /// has a second suffix, such as <c>.signal.json</c>, so a name with a dot left in it is not a payload.
    /// </summary>
    public static IReadOnlyList<string> Payloads(string folder) =>
        Files(folder)
            .Select(name => name[..^".json".Length])
            .Where(name => !name.Contains('.'))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Every <c>.json</c> file name in a folder.</summary>
    public static IReadOnlyList<string> Files(string folder) =>
        Directory.EnumerateFiles(Path.Combine(Root, folder), "*.json")
            .Select(path => Path.GetFileName(path))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>A fixture file's text, exactly as recorded.</summary>
    public static string Text(string path) => File.ReadAllText(Path.Combine(Root, path));

    /// <summary>A fixture file, parsed.</summary>
    public static JsonNode? Json(string path) => JsonNode.Parse(Text(path));

    /// <summary>
    /// The API reads a webhook case needs, from the <c>.reads.json</c> beside it: each request, as
    /// <c>GET /path?query</c>, with the recorded read in the provider's <c>api</c> folder that answers it. None when
    /// the case has no such file.
    /// </summary>
    /// <param name="casePath">The case's path without <c>.json</c>, such as <c>paddle/webhook/some-case</c>.</param>
    public static IReadOnlyDictionary<string, string> Reads(string casePath)
    {
        var path = Path.Combine(Root, $"{casePath}.reads.json");
        if (!File.Exists(path))
            return new Dictionary<string, string>();

        return JsonNode.Parse(File.ReadAllText(path))!.AsObject()
            .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>(), StringComparer.Ordinal);
    }
}
