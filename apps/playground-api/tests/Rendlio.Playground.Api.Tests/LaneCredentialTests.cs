namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The lane's committed files, read for credential material that must never be in them.
/// </summary>
/// <remarks>
/// <para>FS-16 §6 puts both containers behind "per-job read-only 1h SAS minted by
/// <c>playground-api</c>", and the plan fixes the mechanism: a user-delegation SAS signed with a key
/// the app's managed identity asks the account for. The consequence is a property of the repository
/// rather than of any one class — <b>this service holds no storage credential at all</b> — and
/// nothing else asserts it. A reviewer grepping the diff proves it for that diff; this proves it for
/// every later one, which is when it will actually be at risk: the work item that lands the Azure
/// adapter is the one with a connection string within reach.</para>
/// <para>The patterns are the ones that carry key material rather than the ones that mention it. The
/// README says "No account key exists in this service" in prose, and must go on being able to.</para>
/// <para>The emulator did arrive, with B2-11's <c>PLAY_STORAGE_EMULATOR</c>, and Azurite's
/// well-known development connection string trips these patterns exactly as this file predicted it
/// would. The exemption is here, named one file at a time.
/// <see cref="ExemptRelativePaths"/> is that list: three files, each spelled out by path, that
/// necessarily carry the shapes this scan hunts for. Everything else under the root is read — the
/// lane's <c>jobs/</c> trees included, which the cleanup job found out the hard way and which is
/// the right answer.</para>
/// </remarks>
public sealed class LaneCredentialTests
{
    /// <summary>Extensions worth reading. Everything else in the lane is a build artefact.</summary>
    private static readonly string[] TextExtensions =
        [".cs", ".csproj", ".json", ".md", ".props", ".targets", ".yml", ".yaml", ".sh", ".ps1"];

    /// <summary>Directory names whose contents are output rather than source.</summary>
    private static readonly string[] BuildDirectories = ["bin", "obj"];

    /// <summary>
    /// The exemptions, as lane-relative paths, and why each is one: this file, which necessarily
    /// spells every pattern it hunts for; the emulator guard's test, which necessarily spells the
    /// connection strings the guard accepts and refuses — including Azurite's development key, which
    /// is a published constant rather than a secret, and a placeholder key on the rows that must be
    /// refused; and the cleanup job's deliberately-unparsable ones.
    /// </summary>
    /// <remarks>
    /// Paths, never prefixes. <see cref="Every_exemption_names_one_committed_file"/> holds that
    /// line, because an entry that grew into a directory — <c>jobs/</c>, most plausibly, on the day
    /// the second job in this lane trips the same pattern the first one did — would un-guard
    /// everything beneath it and go on passing. Each entry here is one file a reviewer can open. A
    /// whole exempt tree would read as "the tests may carry anything", and the file most likely to
    /// acquire a real connection string next is a test — which is the case this scanner exists for.
    /// </remarks>
    private static readonly string[] ExemptRelativePaths =
    [
        // This file: it spells all six patterns, in the [InlineData] rows below.
        "tests/Rendlio.Playground.Api.Tests/" + nameof(LaneCredentialTests) + ".cs",

        // The emulator guard's test: it spells the connection strings PLAY_STORAGE_EMULATOR accepts
        // and refuses, Azurite's published development key among them.
        "tests/Rendlio.Playground.Api.Tests/" + nameof(RateLimitSettingsTests) + ".cs",

        // The cleanup job's deliberately-unparsable connection strings, gathered into one file for
        // this purpose. The job is nested in this lane, so it is in the walk, and its start-up
        // refusals are refusals about connection strings — it cannot test them without writing some
        // down. Its own test file stays scanned.
        "jobs/playground-cleanup/tests/Rendlio.Playground.Cleanup.Tests/NotCredentials.cs",
    ];

    [Theory]
    [InlineData("AccountKey=")]
    [InlineData("DefaultEndpointsProtocol=")]
    [InlineData("SharedAccessSignature=")]
    [InlineData("BlobEndpoint=")]
    [InlineData("&sig=")]
    [InlineData("?sig=")]
    public void No_file_in_this_lane_carries_storage_credential_material(string pattern)
    {
        // A signature is included alongside the key shapes because a SAS pasted into a README as an
        // "example" is a live grant for as long as its hour lasts — and the README does document
        // this route's response, so a real one is exactly what somebody would reach for.
        List<string> offenders = [];

        foreach (string file in LaneTextFiles())
        {
            if (File.ReadAllText(file).Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                offenders.Add(Relative(file));
            }
        }

        offenders.ShouldBeEmpty(
            $"'{pattern}' is storage credential material and this service holds none: FS-16 §6 mints "
            + "a user-delegation SAS with the app's managed identity");
    }

    [Fact]
    public void The_scan_actually_reads_the_lane()
    {
        // Self-check. Every assertion above passes vacuously if the walk finds nothing — a renamed
        // directory, a changed extension list, or LaneFiles resolving somewhere unexpected would all
        // look like a clean lane.
        string[] files = [.. LaneTextFiles()];

        files.Length.ShouldBeGreaterThan(20);
        files.ShouldContain(LaneFiles.Absolute(LaneFiles.ReadmeRelativePath));
        files.ShouldContain(LaneFiles.Absolute("src/Rendlio.Playground.Api/Jobs/IArtefactSasMinter.cs"));

        // The lane's nested job trees are in the walk and stay in it. This row is the one that goes
        // red if an exemption ever widens from a file into a directory: the cleanup job's suite is
        // the file the credential shapes were lifted out of, not the file the hole was cut around.
        files.ShouldContain(LaneFiles.Absolute(
            "jobs/playground-cleanup/tests/Rendlio.Playground.Cleanup.Tests/CleanupJobTests.cs"));
    }

    [Fact]
    public void Every_exemption_names_one_committed_file()
    {
        // The exemptions are the holes in this guard, so their shape is part of it. A path that
        // resolves to a committed file is one file un-guarded, and a reviewer can see which; a
        // prefix, a wildcard or a directory would un-guard everything under it and go on passing.
        foreach (string relativePath in ExemptRelativePaths)
        {
            relativePath.ShouldEndWith(".cs", Case.Sensitive);
            relativePath.ShouldNotContain("*", Case.Sensitive);

            // File.Exists is false for a directory, so this is both halves at once: the entry names
            // something, and the something is a file.
            File.Exists(LaneFiles.Absolute(relativePath)).ShouldBeTrue(
                $"'{relativePath}' is exempt from the credential scan and names no file — either it"
                + " was renamed, and the exemption is now wider than the file it was cut for, or it"
                + " was never one file to begin with");

            LaneTextFiles().ShouldNotContain(LaneFiles.Absolute(relativePath));
        }
    }

    private static IEnumerable<string> LaneTextFiles() =>
        Directory
            .EnumerateFiles(LaneFiles.LaneRoot, "*", SearchOption.AllDirectories)
            .Where(file =>
                TextExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
                && !IsBuildOutput(file)
                && !ExemptRelativePaths.Contains(Relative(file), StringComparer.Ordinal));

    private static bool IsBuildOutput(string file) =>
        Relative(file)
            .Split('/')
            .Any(segment => BuildDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase));

    /// <summary>The lane-relative path, separators normalised so the constants above read one way.</summary>
    private static string Relative(string file) =>
        Path.GetRelativePath(LaneFiles.LaneRoot, file).Replace('\\', '/');
}
