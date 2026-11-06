using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PaySignal.Tests.TestSupport;

/// <summary>
/// A frozen copy: a folder kept in this repo but made in another, with the stamp written when it was copied,
/// <c>frozen-copy.json</c>. The hash is the one the copying scripts compute, <c>scripts/frozen-copy.mjs</c> in
/// paysignal/paysignal and <c>scripts/frozen-copy.js</c> in paysignal-ui: keep the three in step.
/// </summary>
internal static class FrozenCopy
{
    /// <summary>The stamp's file name, in the copy's own folder. It is not part of what it describes.</summary>
    public const string StampName = "frozen-copy.json";

    // Files the operating system leaves in a folder opened in its file browser. Git ignores them, so they are
    // never part of a copy.
    private static readonly HashSet<string> SystemFiles = [".DS_Store", "Thumbs.db"];

    /// <summary>
    /// The hash of a copy's content: the SHA-256 of one line per file, <c>&lt;SHA-256 of its bytes&gt;  &lt;path&gt;</c>,
    /// the format <c>sha256sum</c> prints, in the order of <see cref="FilesIn"/>.
    /// </summary>
    public static string Hash(string folder)
    {
        var lines = new StringBuilder();
        foreach (var path in FilesIn(folder))
            lines.Append(Sha256(File.ReadAllBytes(Path.Combine(folder, path)))).Append("  ").Append(path).Append('\n');
        return Sha256(Encoding.UTF8.GetBytes(lines.ToString()));
    }

    /// <summary>
    /// Every file in a copy but its stamp and the system's own files, as <c>/</c>-separated paths relative to the
    /// folder, in ordinal order.
    /// </summary>
    public static IReadOnlyList<string> FilesIn(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => !SystemFiles.Contains(Path.GetFileName(file)))
            .Select(file => Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(path => path != StampName)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>The stamp written when the copy in <paramref name="folder"/> was made.</summary>
    /// <exception cref="FileNotFoundException">The folder has no stamp.</exception>
    public static FrozenCopyStamp ReadStamp(string folder) =>
        JsonSerializer.Deserialize<FrozenCopyStamp>(File.ReadAllText(Path.Combine(folder, StampName)), JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"{Path.Combine(folder, StampName)} is null, not a stamp.");

    /// <summary>This repo's root, the folder holding <c>PaySignal.sln</c>, found by walking up from the tests.</summary>
    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PaySignal.sln")))
                return dir.FullName;
        }

        throw new DirectoryNotFoundException(
            $"Could not find PaySignal.sln above {AppContext.BaseDirectory}; these tests read the source tree.");
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
