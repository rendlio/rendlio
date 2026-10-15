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
/// README says "No account key exists in this service" in prose, and must go on being able to. Two
/// files are exempt, because both necessarily spell the shapes they are about: this one, which hunts
/// for every pattern below, and the emulator guard's test — see <see cref="ExemptFileNames"/>.</para>
/// <para>The emulator did arrive, with B2-11's <c>PLAY_STORAGE_EMULATOR</c>, and Azurite's
/// well-known development connection string trips these patterns exactly as this file predicted it
/// would. The exemption is here, named one file at a time, the way the licence lane names its
/// own.</para>
/// </remarks>
public sealed class LaneCredentialTests
{
    /// <summary>Extensions worth reading. Everything else in the lane is a build artefact.</summary>
    private static readonly string[] TextExtensions =
        [".cs", ".csproj", ".json", ".md", ".props", ".targets", ".yml", ".yaml", ".sh", ".ps1"];

    /// <summary>Directory names whose contents are output rather than source.</summary>
    private static readonly string[] BuildDirectories = ["bin", "obj"];

    /// <summary>
    /// The exemptions, and why each is one: this file, which necessarily spells every pattern it
    /// hunts for, and the emulator guard's test, which necessarily spells the connection strings the
    /// guard accepts and refuses — including Azurite's development key, which is a published
    /// constant rather than a secret, and a placeholder key on the rows that must be refused.
    /// </summary>
    /// <remarks>
    /// By exact file name, never by directory or by glob. A whole exempt tree would read as "the
    /// tests may carry anything", and the file most likely to acquire a real connection string next
    /// is a test — which is the case this scanner exists for.
    /// </remarks>
    private static readonly string[] ExemptFileNames =
    [
        nameof(LaneCredentialTests) + ".cs",
        nameof(RateLimitSettingsTests) + ".cs",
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
                offenders.Add(Path.GetRelativePath(LaneFiles.LaneRoot, file));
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
    }

    private static IEnumerable<string> LaneTextFiles() =>
        Directory
            .EnumerateFiles(LaneFiles.LaneRoot, "*", SearchOption.AllDirectories)
            .Where(file =>
                TextExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
                && !IsBuildOutput(file)
                && !ExemptFileNames.Contains(Path.GetFileName(file), StringComparer.Ordinal));

    private static bool IsBuildOutput(string file) =>
        Path.GetRelativePath(LaneFiles.LaneRoot, file)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => BuildDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase));
}
