using FluentAssertions;
using PaySignal.Tests.TestSupport;

namespace PaySignal.Tests;

/// <summary>
/// The two frozen copies this repo keeps of files made elsewhere, the admin page built in paysignal-ui and the
/// recorded fixtures from paysignal/paysignal, are exactly what was copied: each matches the hash in the stamp
/// written with it, so a copy edited here by hand fails. Whether a copy is behind its source is checked where the
/// sources are, by <c>node run.mjs all test</c> in paysignal/paysignal.
/// </summary>
public class FrozenCopyTests
{
    public static TheoryData<string, string> Copies => new()
    {
        { "src/PaySignal/Admin/wwwroot", "run npm run build:admin in paysignal-ui" },
        { "test/fixtures", "run node run.mjs dotnet fixtures in paysignal/paysignal" },
    };

    [Theory]
    [MemberData(nameof(Copies))]
    public void a_frozen_copy_is_exactly_what_was_copied(string folder, string refresh)
    {
        var copy = Path.Combine(FrozenCopy.RepoRoot(), folder);

        FrozenCopy.Hash(copy).Should().Be(FrozenCopy.ReadStamp(copy).Sha256,
            $"{folder} is a frozen copy, and its {FrozenCopy.StampName} says what was copied. Don't edit it here: "
            + $"change its source, {refresh}, and commit the copy");
    }

    [Theory]
    [MemberData(nameof(Copies))]
    public void a_frozen_copy_names_the_commit_it_came_from(string folder, string refresh)
    {
        var stamp = FrozenCopy.ReadStamp(Path.Combine(FrozenCopy.RepoRoot(), folder));

        stamp.Commit.Should().MatchRegex("^[0-9a-f]{40}(-dirty)?$");
        // Locally a copy made from changes not yet committed is how a change is tried out; in CI it is not merged.
        if (Environment.GetEnvironmentVariable("CI") is not null)
        {
            stamp.Commit.Should().NotEndWith("-dirty",
                $"{folder} was copied from changes not committed in its source: commit them there, {refresh}, and commit the copy");
        }
    }

    [Fact]
    public void the_hash_is_the_one_the_copying_scripts_write()
    {
        var folder = Directory.CreateTempSubdirectory("frozen-copy-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            File.WriteAllText(Path.Combine(folder, "a.txt"), "one\n");
            File.WriteAllText(Path.Combine(folder, "sub", "b.json"), "{}\n");
            // Neither counts: the stamp describes the copy, and the system's files are never part of it.
            File.WriteAllText(Path.Combine(folder, FrozenCopy.StampName), "{}\n");
            File.WriteAllText(Path.Combine(folder, ".DS_Store"), "x");

            // What scripts/frozen-copy.mjs, scripts/frozen-copy.js and sha256sum give for the same two files.
            FrozenCopy.Hash(folder).Should().Be("5fb6803dbfeef531ca39b384f4dc3124b471efc0606f2db214db726132964306");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
