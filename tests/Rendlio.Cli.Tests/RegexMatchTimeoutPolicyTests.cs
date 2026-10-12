using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// No test or tool source may put a wall-clock budget on a regex that scans this repo's own
/// committed text.
/// <para>
/// A regex <c>matchTimeout</c> is wall-clock, not CPU time, so it measures how busy the machine is
/// as much as how hard the match is. Every regex under <c>tests/</c> and <c>tools/</c> reads
/// material this repo committed itself — FS markdown, JSON schemas, workflow YAML, generated
/// reports — at sizes measured in tens of kilobytes, with no adversary anywhere near the input. So
/// the budget guards nothing it could not also guard by simply finishing, and it can only fire for
/// the wrong reason. It has:
/// <c>Fs12OpenDecisionTests.Every_repo_path_the_FS12_decision_record_cites_exists</c> failed a
/// full-suite run with a <see cref="RegexMatchTimeoutException"/> under parallel load — a
/// class that finishes in 162 ms, starved out of a 5 s budget it had a ~30x margin against, on
/// four markdown files it scans linearly.
/// </para>
/// <para>
/// The cost lands on the suite-wide <c>test-gate check</c> verdict, which this repo treats as its
/// contract. A gate that reds from ambient CPU load costs whoever hits it a round of
/// investigation, and invites a reviewer to bounce a work item for a defect that is not in it.
/// </para>
/// <para>
/// So the budget is gone, which is what this repo's newer doc-scanning tests
/// (<c>Fs01ColorTableTests</c>, <c>Fs01ExitMappingTests</c>, <c>ParseWarningsTests</c>) and the
/// engine's only regex (<c>WarningMessageTable</c>) already did. This test is the pin: the shape
/// had been copied to 56 call sites across 14 files before anyone measured it, so a new
/// doc-scanning test modelled on an older neighbour would put it straight back.
/// </para>
/// <para>
/// Scope, deliberately: <c>src/</c> is exempt. Engine code parses hostile workbooks (FS-12), and a
/// regex over attacker-controlled input is the one case a budget — or
/// <see cref="RegexOptions.NonBacktracking"/>, which makes the linear-time guarantee structural —
/// genuinely is for. Nothing here weakens that. A test or tool that acquires the same need should
/// amend this file with the reason rather than route around it.
/// </para>
/// </summary>
public sealed partial class RegexMatchTimeoutPolicyTests
{
    /// <summary>The trees whose regexes only ever read this repo's own committed files.</summary>
    private static readonly string[] ScannedTrees = ["tests", "tools"];

    /// <summary>
    /// This file. It carries both banned shapes verbatim in the positive control below, so it is
    /// the one source the scan cannot read at face value.
    /// <see cref="The_detector_recognises_every_shape_the_sweep_removed"/> is what stops that
    /// exemption from hiding a detector that has stopped detecting.
    /// </summary>
    private const string ThisFile = "RegexMatchTimeoutPolicyTests.cs";

    [Fact]
    public void No_test_or_tool_source_puts_a_wall_clock_budget_on_a_regex()
    {
        var offenders = new List<string>();
        int regexBearing = 0;

        foreach (string tree in ScannedTrees)
        {
            IReadOnlyList<string> sources = AuthoredSources(tree);

            // Self-check: a tree this scan cannot reach would make the assertion below pass over
            // nothing at all.
            sources.ShouldNotBeEmpty(tree);

            int bearing = 0;
            foreach (string source in sources)
            {
                string text = File.ReadAllText(source);

                if (text.Contains("RegexOptions.", StringComparison.Ordinal))
                {
                    bearing++;
                }

                if (!string.Equals(Path.GetFileName(source), ThisFile, StringComparison.Ordinal)
                    && Offends(text))
                {
                    offenders.Add(Path.GetRelativePath(RepoRoot(), source));
                }
            }

            // Self-check, per tree: both hold regexes, so a scan that reads one of them and finds
            // none is reading the wrong place rather than reporting good news.
            bearing.ShouldBeGreaterThan(0, $"{tree}/ declares no regex at all.");
            regexBearing += bearing;
        }

        // Self-check: 38 test and tool sources declare a regex as this was written. A scan that
        // finds a handful has lost most of the tree it is supposed to be policing.
        regexBearing.ShouldBeGreaterThan(25);

        offenders.ShouldBeEmpty(
            "These sources put a wall-clock budget on a regex that reads this repo's own text. "
                + "matchTimeout is wall-clock, so on a loaded machine it fires for a linear match "
                + "over a small committed file and reds the suite-wide gate for a defect that is "
                + "not there. Drop the timeout, as the doc-scanning tests around them do.");
    }

    [Fact]
    public void The_detector_recognises_every_shape_the_sweep_removed()
    {
        // One per shape that was actually in the tree: the wrapped declaration, the one-liner, a
        // static call, the [GeneratedRegex] attribute's named form, and a call whose budget sat
        // behind a fully-qualified RegexOptions. Without this, the exemption this file grants
        // itself would let a detector that matches nothing report a clean tree forever.
        string[] removed =
        [
            """
            private static readonly Regex Citation = new(
                @"(?:spec|docs)/[A-Za-z0-9._*/-]+",
                RegexOptions.None,
                TimeSpan.FromSeconds(5));
            """,
            """new("x", RegexOptions.None, TimeSpan.FromSeconds(5));""",
            """Regex.Count(fs02, "cache capacity", RegexOptions.None, TimeSpan.FromSeconds(5))""",
            """[GeneratedRegex("x", RegexOptions.None, matchTimeoutMilliseconds: 5000)]""",
            """.IsMatch(id, System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(2)))""",

            // A generous budget is still a wall-clock budget, so the rule has to reject the
            // tempting middle answer too.
            """new(pattern, RegexOptions.Multiline, TimeSpan.FromMinutes(1));""",
        ];

        foreach (string shape in removed)
        {
            Offends(shape).ShouldBeTrue(shape);
        }

        // Negative controls. The first two are the only TimeSpan.FromSeconds(5) left in the repo —
        // a real resource limit and the test that pins it — and must never read as regex budgets.
        // The last is the boundary the detector rests on: a regex and an unrelated TimeSpan in
        // separate statements are not a budget, and the statement terminator is what says so.
        string[] allowed =
        [
            """limits.Timeout.ShouldBe(TimeSpan.FromSeconds(5));""",
            """public static readonly TimeSpan MemoryCollectCooldown = TimeSpan.FromSeconds(5);""",
            """
            private static readonly Regex Citation = new(
                @"(?:spec|docs)/[A-Za-z0-9._*/-]+",
                RegexOptions.None);
            """,
            """[GeneratedRegex(@"^W[0-9]{4}$", RegexOptions.CultureInvariant)]""",
            """
            var citation = new Regex("a", RegexOptions.None);
            var cooldown = TimeSpan.FromSeconds(5);
            """,
        ];

        foreach (string shape in allowed)
        {
            Offends(shape).ShouldBeFalse(shape);
        }
    }

    /// <summary>
    /// True when <paramref name="source"/> hands a regex a wall-clock budget. Two shapes, one per
    /// way the API takes one: a <see cref="TimeSpan"/> in the same statement as a
    /// <see cref="RegexOptions"/> — <c>matchTimeout</c> is always the last argument, so that is the
    /// only place it can be — and the <c>[GeneratedRegex]</c> attribute's named equivalent.
    /// <para>
    /// Textual, so it is bounded by what text can show: a budget held in a named field
    /// (<c>new(pattern, options, Budget)</c>) reads as an ordinary identifier and is not caught.
    /// That shape has never been in this tree — all 56 sites this pin followed were one of the two
    /// above — and catching it would need a Roslyn pass over every test project for a hazard
    /// nobody has written.
    /// </para>
    /// </summary>
    private static bool Offends(string source) =>
        source.Contains("matchTimeoutMilliseconds", StringComparison.Ordinal)
        || ConstructorBudget().IsMatch(source);

    /// <summary>
    /// A <see cref="TimeSpan"/> reachable from a <see cref="RegexOptions"/> without crossing a
    /// statement terminator. A negated character class matches newlines, so this spans a
    /// declaration wrapped over four lines, and it still cannot run past the <c>;</c> into an
    /// unrelated statement.
    /// </summary>
    [GeneratedRegex(@"RegexOptions\.[^;]*TimeSpan\.", RegexOptions.CultureInvariant)]
    private static partial Regex ConstructorBudget();

    /// <summary>
    /// Authored <c>*.cs</c> under one repo tree. <c>bin/</c> and <c>obj/</c> hold SDK- and
    /// generator-produced sources whose content is not this repo's to keep clean.
    /// </summary>
    private static IReadOnlyList<string> AuthoredSources(string tree) =>
        [
            .. Directory.EnumerateFiles(
                    Path.Combine(RepoRoot(), tree),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(static path => !IsBuildOutput(path)),
        ];

    private static bool IsBuildOutput(string path) =>
        path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])
            .Any(static segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walks up from the test assembly rather
    /// than using a compile-time source path, which CI's deterministic-path rewriting breaks.
    /// </summary>
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
