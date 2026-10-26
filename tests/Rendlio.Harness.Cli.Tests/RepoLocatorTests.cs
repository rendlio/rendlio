namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>RepoLocator.TryResolveInside</c> — the containment half of FS-13 §1.3 rule 4 (<c>OPEN-11</c>).
/// </summary>
/// <remarks>
/// <para>Every case here is <c>docs/DEVELOPMENT.md</c> §6 checklist row 2 — separators, rooting,
/// case — which is the class of defect a Windows-only gate cannot see. They are written so that one
/// input has one verdict on both operating systems this repo builds on, because the alternative is a
/// sidecar that fails the gate here and passes it on the runner.</para>
/// <para>The trap being closed: <c>Path.Combine</c> returns its second operand unchanged when that
/// operand is rooted, on Windows and on Linux both, so "resolve against the repo root" resolves
/// against nothing at all for a rooted input. <c>Path.IsPathRooted</c> is no help on its own either —
/// it calls <c>C:/x</c> rooted here and an ordinary relative name on the runner.</para>
/// </remarks>
public sealed class RepoLocatorTests
{
    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/FS/FS-13-corpus-oracle-harness.md")]
    [InlineData("spec/features.yaml")]
    public void A_repo_relative_path_resolves_to_the_file_the_repo_carries(string relativePath)
    {
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, relativePath, out string? absolute)
            .ShouldBeTrue();

        File.Exists(absolute.ShouldNotBeNull()).ShouldBeTrue(
            relativePath + " is a file every checkout has; if it moved, move this case with it.");
    }

    [Fact]
    public void A_forward_slashed_path_resolves_on_a_host_that_separates_with_backslashes()
    {
        // FS-13 writes `legal/permissions/2026-03-ACME.pdf`. The sidecar is one document read on two
        // operating systems, so the separator in it is the FS's, never the host's.
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, "docs/FS", out string? absolute)
            .ShouldBeTrue();

        absolute.ShouldBe(
            Path.GetFullPath(Path.Combine(TestCorpus.RepoRoot, "docs", "FS")),
            "the separator translation is what makes one sidecar work on both platforms.");
    }

    [Fact]
    public void A_path_that_climbs_and_comes_back_stays_inside()
    {
        // Rejecting every `..` would be a cheaper rule and the wrong one: what rule 4 needs is that
        // the resolved file is in the repo, not that the reference was written tidily.
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, "docs/../README.md", out string? absolute)
            .ShouldBeTrue();

        absolute.ShouldBe(Path.GetFullPath(Path.Combine(TestCorpus.RepoRoot, "README.md")));
    }

    [Theory]
    [InlineData("C:/Windows/win.ini")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("c:relative-to-the-drives-cwd.pdf")]
    [InlineData("/etc/hostname")]
    [InlineData("/Windows/win.ini")]
    [InlineData(@"\Windows\win.ini")]
    [InlineData(@"\\server\share\2026-03-ACME.pdf")]
    public void A_rooted_path_is_rejected_under_either_platforms_reading(string rooted)
    {
        // Judged from the characters, not from Path.IsPathRooted: on Linux the three drive-lettered
        // cases are ordinary relative names, and deferring to the host would accept them there and
        // reject them here. Rooting is a property of what the sidecar says, not of who reads it.
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, rooted, out string? absolute)
            .ShouldBeFalse(rooted + " names a file outside the repo on at least one platform.");

        absolute.ShouldBeNull();
    }

    [Theory]
    [InlineData("../secrets.pdf")]
    [InlineData("../../../../../../../../../Windows/win.ini")]
    [InlineData("docs/../../outside.pdf")]
    public void A_path_that_climbs_out_of_the_repo_is_rejected(string escaping)
    {
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, escaping, out string? absolute)
            .ShouldBeFalse();

        absolute.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void An_empty_reference_is_rejected_rather_than_resolving_to_the_repo_root(string blank)
    {
        // Path.Combine(root, "") is the root, which is a directory that certainly exists — so an
        // empty permissionRef would otherwise satisfy rule 4 by naming the repo itself.
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, blank, out string? absolute).ShouldBeFalse();

        absolute.ShouldBeNull();
    }

    [Fact]
    public void A_path_the_platform_refuses_is_a_rejection_and_not_an_exception()
    {
        // A sidecar is under review here. Whatever it carries has to come back as a finding, because
        // an exception out of a rule is an infrastructure exit (2) for what is a corpus problem (1).
        RepoLocator.TryResolveInside(TestCorpus.RepoRoot, "legal/\0permissions.pdf", out string? absolute)
            .ShouldBeFalse();

        absolute.ShouldBeNull();
    }
}
