using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// One rail over the repository's C# trees: no source asserts the <em>version</em> of a GitHub
/// Action.
/// </summary>
/// <remarks>
/// <para><c>.github/dependabot.yml</c> runs the <c>github-actions</c> ecosystem weekly under a
/// single group — <c>actions-all</c>, patterns <c>"*"</c> — so its pull request rewrites every
/// <c>uses: owner/action@</c>&lt;version&gt; in <c>.github/workflows</c>, and it cannot edit a test
/// in that same pull request. A source that asserts the version therefore turns each bump into a red
/// merge-blocking build, and no gate here can see it coming: this repository has no dependency pull
/// requests to try it on, so the automation's own run is the first one.</para>
/// <para>Which is exactly how RE-1107 happened. An <c>azure/login</c> version literal in
/// <see cref="SmokeWorkflowTests"/> failed the actions group's Test step; the test gate read
/// <c>TRN008</c>, correctly refused to retry a genuine failure, and every step behind the suite —
/// the CLI spec snapshot, the SBOM, veraPDF — was skipped. The shape that holds instead is the
/// step's <em>presence</em>, <c>uses: owner/action@</c>, which
/// <c>tools/licence-gate.Tests/SupplyChainWiringTests.cs</c> and
/// <c>tests/Rendlio.Render.Pdf.Tests/Fs07DoubleRunGateTests.cs</c> already use for
/// <c>actions/upload-artifact</c>. A version that is genuinely required is an <c>ignore:</c> entry
/// in <c>dependabot.yml</c> carrying the reason it is required — not an assertion the automation
/// cannot read, in a file it is not allowed to touch.</para>
/// <para>Shape, as in <c>tests/Rendlio.Cli.Tests/A2RetiredGrammarTests.cs</c>: the sweep, a
/// file-count self-check because a walk that reads nothing passes, and a control on the detector
/// because this file is exempt from its own sweep.</para>
/// </remarks>
public sealed class ActionVersionPinTests
{
    /// <summary>
    /// This file. It carries the forbidden shape verbatim — in the detector's controls and in the
    /// prose above — so it is the one source the sweep cannot read at face value.
    /// <see cref="The_detector_matches_a_version_pin_and_spares_the_version_agnostic_shape"/> is
    /// what stops that exemption from hiding a detector which has stopped detecting.
    /// </summary>
    private const string ThisFile = "ActionVersionPinTests.cs";

    /// <summary>
    /// The repository's four C# trees; every project of either solution sits under one of them.
    /// Named rather than discovered, and each is asserted to have been reached — a walk that finds
    /// nothing passes, so a renamed tree has to redden the row rather than quietly narrow it.
    /// </summary>
    private static readonly string[] CodeRoots = ["src", "tests", "tools", "apps"];

    /// <summary>
    /// An action reference carrying a version: <c>owner/action@v</c> and a digit. Spelt with
    /// <c>\d</c> rather than a digit class so the pattern is not a match for its own source.
    /// </summary>
    private static readonly Regex VersionedAction =
        new(@"[A-Za-z0-9._-]+/[A-Za-z0-9._-]+@v\d", RegexOptions.None);

    [Fact]
    public void No_csharp_source_pins_the_version_of_a_github_action()
    {
        string[] sources = [.. Sources()];

        // A walk that reads nothing passes, and there were some 2,240 C# files in scope the day
        // this was written. Both halves below matter: the count says the walk found the repository,
        // the loop says it found every tree — losing one is how a clean sweep stops meaning anything.
        sources.Length.ShouldBeGreaterThan(
            1000,
            $"the walk read {sources.Length} C# files below {TestCorpus.RepoRoot}, so a clean sweep "
                + "would be a statement about an empty tree rather than about this repository.");

        foreach (string root in CodeRoots)
        {
            sources
                .Any(source => source.StartsWith(root + "/", StringComparison.Ordinal))
                .ShouldBeTrue(
                    $"the walk read no C# file under {root}/, so this row measures less of the "
                        + "repository than it claims. If that tree was renamed, rename it here too; "
                        + "an unreachable root is not the same as a clean one.");
        }

        string[] pinned =
        [
            .. sources
                .Where(source => !string.Equals(
                    Path.GetFileName(source),
                    ThisFile,
                    StringComparison.Ordinal))
                .SelectMany(source => VersionedAction
                    .Matches(File.ReadAllText(Absolute(source)))
                    .Select(match => $"{source}: {match.Value}"))
                .Order(StringComparer.Ordinal),
        ];

        pinned.ShouldBeEmpty(
            "asserting the version of a GitHub Action reddens the merge-blocking build on the next "
                + "weekly bump: dependabot.yml's `actions-all` group moves the literal in the "
                + "workflow and cannot edit the source pinning it. Assert `uses: owner/action@` "
                + "instead, and if a particular version really is required, say so in a dependabot "
                + "`ignore:` entry where the automation can read it. Found: "
                + string.Join(" | ", pinned));
    }

    [Fact]
    public void The_detector_matches_a_version_pin_and_spares_the_version_agnostic_shape()
    {
        // The left-hand side of RE-1107: the literal that was in the tree, and the two spellings
        // dependabot's own pull request writes.
        string[] pins =
        [
            """yaml.ShouldContain("azure/login@v2");""",
            """workflow.ShouldContain("uses: actions/setup-dotnet@v6");""",
            "uses: actions/checkout@v7",
        ];

        foreach (string pin in pins)
        {
            VersionedAction
                .IsMatch(pin)
                .ShouldBeTrue(
                    $"the detector no longer recognises `{pin}`, which is the one shape it exists "
                        + "to keep out of the tree. The sweep beside it skips this file, so a "
                        + "detector that has stopped detecting reports a clean tree forever.");
        }

        // Negative controls. An over-firing detector reddens the suite for a defect that is not
        // there, which is the one way this file could cost more than it saves — every string here
        // is one the repository legitimately carries.
        string[] kept =
        [
            """yaml.ShouldContain("uses: azure/login@");""",
            """upload.ShouldContain("uses: actions/upload-artifact@");""",
            "id-token: write   # mint the GitHub OIDC token that azure/login exchanges",
            "https://api.nuget.org/v3/index.json",
            "docker run ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf",
        ];

        foreach (string shape in kept)
        {
            VersionedAction
                .IsMatch(shape)
                .ShouldBeFalse($"the detector fires on `{shape}`, which the repository keeps.");
        }
    }

    /// <summary>Repo-relative paths of every committed C# source under <see cref="CodeRoots"/>.</summary>
    private static IEnumerable<string> Sources() =>
        CodeRoots
            .Select(Absolute)
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            .Where(IsCommitted)
            .Select(Relative)
            .Order(StringComparer.Ordinal);

    /// <summary>
    /// Build output holds generated sources and copies of committed ones; counting them would
    /// inflate the census and report a path no one can fix.
    /// </summary>
    private static bool IsCommitted(string path) =>
        !path.Contains(
            Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal)
        && !path.Contains(
            Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal);

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static string Relative(string absolutePath) =>
        Path.GetRelativePath(TestCorpus.RepoRoot, absolutePath).Replace(Path.DirectorySeparatorChar, '/');
}
