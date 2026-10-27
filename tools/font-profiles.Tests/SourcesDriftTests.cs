namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// A profile's two committed records held against each other — <c>FNT009</c>, raised by
/// <c>verify</c>.
/// </summary>
/// <remarks>
/// <para>There is exactly one SHA-256 per file and it is <c>fonts.lock.json</c>'s. That is what
/// makes the join worth checking: <c>sources.lock.json</c> carries coordinates and no second hash,
/// so a row in one file and not the other is a URL whose bytes nothing verifies, or a locked file
/// no machine can obtain. Neither shows up as a bad hash, and both sit in the tree looking
/// correct.</para>
/// <para>Checked before the directory, because it is a fact about the repository rather than about
/// a materialisation — re-fetching does not change it. <c>CommittedProfilesTests</c> asserts the
/// same join over the REAL <c>ofl-only</c> pair; these drive the tool, over drift the tree does not
/// have.</para>
/// </remarks>
public sealed class SourcesDriftTests
{
    private static FontLock Locked(params string[] files) =>
        new(
            FontLock.SupportedSchemaVersion,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito"],
            [.. files.Select(static file => new FontLockEntry("Carlito", file, Sha(file), Bytes(file).Length, []))]);

    /// <summary>
    /// One family, distinct bytes per file: name ID 4 is the full name, which the reader does not
    /// select on, so each face is its own SHA-256 without becoming its own family.
    /// </summary>
    private static byte[] Bytes(string file) => SfntBuilder.Font(
        SfntBuilder.Windows(16, "Carlito"),
        SfntBuilder.Windows(4, file));

    private static string Sha(string file) => FontDirectory.Hash(Bytes(file));

    /// <summary>
    /// A manifest the reader accepts: every row needs a file, a licence, a licence text and exactly
    /// one route to the bytes. Nothing here is fetched, so the URL is deliberately unresolvable.
    /// </summary>
    private static void WriteSources(TestProfile tree, params string[] files)
    {
        string rows = string.Join(",", files.Select(static file =>
            $$"""{"file":"{{file}}","licence":"OFL-1.1","licenceFile":"licenses/OFL.txt","url":"https://example.invalid/{{file}}","upstreamRepo":"r","upstreamCommit":"c","upstreamPath":"p"}"""));

        File.WriteAllText(
            Path.Combine(tree.Spec(FontProfile.OflOnly), FontProfile.SourcesFileName),
            $$"""{"schemaVersion":1,"profile":"ofl-only","archives":[],"files":[{{rows}}]}""");
    }

    private static TestProfile Materialised(params string[] files)
    {
        var tree = TestProfile.Create(FontProfile.OflOnly);
        tree.WriteLock(Locked(files));
        foreach (string file in files)
        {
            tree.Place(FontProfile.OflOnly, file, Bytes(file));
        }

        return tree;
    }

    /// <summary>
    /// The control. Agreeing records must not cost a verified profile its verdict — otherwise every
    /// assertion below would pass for the wrong reason.
    /// </summary>
    [Fact]
    public void Records_that_agree_verify_clean()
    {
        using TestProfile tree = Materialised("Carlito-Regular.ttf", "Carlito-Bold.ttf");
        WriteSources(tree, "Carlito-Regular.ttf", "Carlito-Bold.ttf");

        tree.Run(out string stdout, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitOk, stderr);

        stdout.ShouldContain("2 fonts verified");
    }

    [Fact]
    public void A_fetched_file_that_is_not_locked_is_FNT009()
    {
        using TestProfile tree = Materialised("Carlito-Regular.ttf");
        WriteSources(tree, "Carlito-Regular.ttf", "Carlito-Bold.ttf");

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT009");
        stderr.ShouldContain("Carlito-Bold.ttf");
        stderr.ShouldContain("nothing would check the bytes it places");
    }

    [Fact]
    public void A_locked_file_that_is_not_fetched_is_FNT009()
    {
        using TestProfile tree = Materialised("Carlito-Regular.ttf", "Carlito-Bold.ttf");
        WriteSources(tree, "Carlito-Regular.ttf");

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT009");
        stderr.ShouldContain("Carlito-Bold.ttf");
        stderr.ShouldContain("no machine could obtain it");
    }

    /// <summary>
    /// Drift is reported on its own and before the directory is read. A profile can be drifted and
    /// unmaterialised at once, and the FNT001 that says "fetch it first" would send the reader to
    /// re-run a fetch that cannot fix a manifest.
    /// </summary>
    [Fact]
    public void Drift_is_reported_before_the_directory_is_looked_at()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        tree.WriteLock(Locked("Carlito-Regular.ttf"));
        WriteSources(tree, "Carlito-Bold.ttf");
        Directory.Delete(tree.Materialised(FontProfile.OflOnly));

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT009");
        stderr.ShouldNotContain("FNT001");
    }

    /// <summary>
    /// A manifest that will not read is the manifest's own finding, not silence. The reader's codes
    /// reach the operator through <c>verify</c> because that is the only verb that consults it.
    /// </summary>
    [Fact]
    public void A_manifest_that_does_not_parse_is_reported_rather_than_ignored()
    {
        using TestProfile tree = Materialised("Carlito-Regular.ttf");
        File.WriteAllText(
            Path.Combine(tree.Spec(FontProfile.OflOnly), FontProfile.SourcesFileName),
            "{ not json");

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitInfrastructure);

        stderr.ShouldContain("FNT001");
    }

    /// <summary>
    /// The <c>ms-fonts</c> arrangement: the rig's own installs come from nowhere, so that profile
    /// commits no manifest and the absence of one may never read as drift.
    /// </summary>
    [Fact]
    public void A_profile_with_no_manifest_is_not_drifted()
    {
        using TestProfile tree = Materialised("Carlito-Regular.ttf");

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitOk, stderr);

        File.Exists(Path.Combine(tree.Spec(FontProfile.OflOnly), FontProfile.SourcesFileName)).ShouldBeFalse();
    }
}
