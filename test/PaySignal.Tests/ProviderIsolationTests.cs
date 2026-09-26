using System.Text.RegularExpressions;
using FluentAssertions;

namespace PaySignal.Tests;

/// <summary>
/// The core names no provider. Providers sit in folders of their own inside the one package
/// (<c>Paddle/</c>, later <c>Stripe/</c>), so the compiler no longer keeps them apart from the core;
/// this does. It is what lets a second provider be split into its own package later without
/// untangling anything first.
/// </summary>
public class ProviderIsolationTests
{
    private static readonly string[] ProviderFolders = ["Paddle", "Stripe"];

    // A provider's namespace, or one of its types (PaddleProvider, StripeOptions). Deliberately not
    // a bare word: AddPaddle() in an error message names the provider's extension method for the
    // reader and depends on nothing.
    private static readonly Regex ProviderReference =
        new(@"\bPaySignal\.(Paddle|Stripe)\b|\b(Paddle|Stripe)[A-Z]\w*", RegexOptions.Compiled);

    [Fact]
    public void Code_outside_the_provider_folders_names_no_provider()
    {
        var root = SourceRoot();

        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file, root) && !IsInProviderFolder(file, root))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (file, line, number: index + 1)))
            .Where(entry => !entry.line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                            && ProviderReference.IsMatch(entry.line))
            .Select(entry => $"{Path.GetRelativePath(root, entry.file)}:{entry.number}: {entry.line.Trim()}")
            .ToList();

        offenders.Should().BeEmpty("only a provider's own folder may depend on that provider");
    }

    [Fact]
    public void The_provider_folders_this_test_guards_still_exist()
    {
        var root = SourceRoot();

        var present = ProviderFolders.Where(name => Directory.Exists(Path.Combine(root, name))).ToList();

        present.Should().NotBeEmpty("this test is meaningless if the folders it guards were renamed");
    }

    private static bool IsInProviderFolder(string file, string root)
    {
        var first = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)[0];
        return ProviderFolders.Contains(first);
    }

    private static bool IsBuildOutput(string file, string root)
    {
        var first = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)[0];
        return first is "bin" or "obj";
    }

    /// <summary>The <c>src/PaySignal</c> folder, found by walking up from where the tests run.</summary>
    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "PaySignal");
            if (File.Exists(Path.Combine(candidate, "PaySignal.csproj"))) return candidate;
        }

        throw new DirectoryNotFoundException(
            $"Could not find src/PaySignal above {AppContext.BaseDirectory}; these tests read the source tree.");
    }
}
