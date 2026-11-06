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
}
