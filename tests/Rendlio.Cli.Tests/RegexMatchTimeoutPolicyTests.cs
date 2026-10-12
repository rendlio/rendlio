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
    /// This file. It carries every banned shape verbatim in the positive control below, so it is
    /// the one source the scan cannot read at face value.
    /// <see cref="The_detector_recognises_every_shape_that_arms_the_hazard"/> is what stops that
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
    public void The_detector_recognises_every_shape_that_arms_the_hazard()
    {
        // The first six were actually in the tree: the wrapped declaration, the one-liner, a static
        // call, the [GeneratedRegex] attribute's named form, a call whose budget sat behind a
        // fully-qualified RegexOptions, and — since a generous budget is still a wall-clock budget
        // — the tempting middle answer. Without this, the exemption this file grants itself would
        // let a detector that matches nothing report a clean tree forever.
        //
        // The rest were never in the tree and are the ways back in. The positional attribute form
        // is the same constructor as the named one with the name dropped, so it is one keystroke
        // away from a copy of tools/zoo-sweep.Tests/ReportTests.cs as it stood before this commit.
        string[] armed =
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
            """new(pattern, RegexOptions.Multiline, TimeSpan.FromMinutes(1));""",

            // The attribute's timeout given positionally, plain and then with a pattern full of
            // parens and digits, which is what a real one looks like.
            """
            [GeneratedRegex("x", RegexOptions.None, 5000)]
            private static partial Regex ShortId();
            """,
            """
            [GeneratedRegex(@"\|\s*(?<index>[0-9]{1,2})\s*\|", RegexOptions.None, 5000)]
            private static partial Regex PaletteCell();
            """,
            """[GeneratedRegex("x", RegexOptions.None, 5000, "en-US")]""",

            // An options expression built with '|' still puts the budget in the same place.
            """new(p, RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));""",

            // One line in one fixture would re-arm every timeout-less regex in the host at once,
            // which makes it the only shape that could silently undo the whole sweep.
            """AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(5));""",
        ];

        foreach (string shape in armed)
        {
            Offends(shape).ShouldBeTrue(shape);
        }

        // Negative controls, because a pin that over-fires reds the gate for a defect that is not
        // there — exactly the harm this file exists to remove. The first two are the only
        // TimeSpan.FromSeconds(5) left in the repo, a real resource limit and the test that pins
        // it. The last three are the boundary the detector rests on, checked in the direction it
        // could go wrong: a regex and an unrelated TimeSpan are not a budget whether a ';', a
        // brace, or nothing at all sits between them.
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

            // The attribute's culture overload takes a string in the same position, and is fine.
            """[GeneratedRegex("x", RegexOptions.None, "en-US")]""",

            // A real pair of budget-free attributes, whose patterns are full of the digits the
            // positional-timeout rule keys on.
            """
            [GeneratedRegex(@"\|\s*(?<id>[0-9]{1,2})\s*\|", RegexOptions.None)]
            private static partial Regex A();

            [GeneratedRegex(@"^W[0-9]{4}$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
            private static partial Regex B();
            """,

            """
            var citation = new Regex("a", RegexOptions.None);
            var cooldown = TimeSpan.FromSeconds(5);
            """,

            // A regex match in a condition, with the duration inside the guarded block.
            // tests/Rendlio.Report.Tests/JsonSchemaValidator.cs is already this shape.
            """
            if (Regex.IsMatch(x, p, RegexOptions.None))
            {
                elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
            }
            """,

            // One statement, so no ';' separates the two at all.
            """Regex.Matches(log, p, RegexOptions.None).Select(m => TimeSpan.Parse(m.Value))""",
        ];

        foreach (string shape in allowed)
        {
            Offends(shape).ShouldBeFalse(shape);
        }
    }

    /// <summary>
    /// The whole pipeline — enumerate, read, detect, report — driven against files on disk.
    /// <para>
    /// The two tests above leave one seam between them.
    /// <see cref="The_detector_recognises_every_shape_that_arms_the_hazard"/> feeds
    /// <see cref="Offends"/> short literals this file owns, and
    /// <see cref="No_test_or_tool_source_puts_a_wall_clock_budget_on_a_regex"/> asserts an empty
    /// offender list — which is what a clean tree produces and equally what a detector that has
    /// stopped detecting produces. So neither demands that a real source, read off disk at its real
    /// size, still comes back armed; a change to <see cref="Offends"/> that only ever fires on the
    /// controls would leave both green and the tree unpoliced.
    /// </para>
    /// <para>
    /// This file is the one place that can demand it without writing a probe into a tree the scan
    /// is walking — a file dropped under <c>tests/</c> or <c>tools/</c> to be found would be left
    /// behind by a crash and break the next build, which is the harm class this pin exists to
    /// remove. It carries every banned shape verbatim, which is exactly why the scan exempts it, so
    /// running the scan with that exemption lifted gives the pipeline precisely one thing to find.
    /// Finding it is the fact the clean-tree assertion cannot state about itself.
    /// </para>
    /// </summary>
    [Fact]
    public void The_scan_still_recognises_the_shapes_in_the_one_real_file_that_carries_them()
    {
        List<string> found =
        [
            .. ScannedTrees
                .SelectMany(static tree => AuthoredSources(tree))
                .Where(static source => Offends(File.ReadAllText(source)))
                .Select(static source => Path.GetRelativePath(RepoRoot(), source)),
        ];

        found.ShouldContain(
            static path => string.Equals(Path.GetFileName(path), ThisFile, StringComparison.Ordinal),
            $"The scan read {ThisFile}, which carries every banned shape verbatim, and came back "
                + "with nothing. The detector no longer bites on a real source at its real size, so "
                + "the empty offender list the test above asserts says nothing about the tree.");

        found.Count.ShouldBe(
            1,
            $"Only {ThisFile} is exempt, so it should be the only source that offends. Found: "
                + string.Join(", ", found));
    }

    /// <summary>
    /// True when <paramref name="source"/> arms a wall-clock budget on a regex. Four shapes, which
    /// is every way the API offers one: the <c>matchTimeout</c> argument (<see cref="TimeSpan"/>) on
    /// a constructor or a static call, the <c>[GeneratedRegex]</c> attribute's
    /// <c>matchTimeoutMilliseconds</c> in either its named or its positional spelling, and the
    /// process-wide <c>REGEX_DEFAULT_MATCH_TIMEOUT</c> app-domain datum, which puts a budget on
    /// every timeout-less regex in the host and so could undo this pin wholesale from one line in a
    /// fixture.
    /// <para>
    /// Textual, so it is bounded by what text can show: a budget held in a named field
    /// (<c>new(pattern, options, Budget)</c>) reads as an ordinary identifier and is not caught, and
    /// neither is one whose regex pattern literal happens to contain a <c>;</c> ahead of the
    /// attribute's third argument. Neither shape has ever been in this tree, and catching them would
    /// need a Roslyn pass over every test project for a hazard nobody has written.
    /// </para>
    /// </summary>
    private static bool Offends(string source) =>
        source.Contains("matchTimeoutMilliseconds", StringComparison.Ordinal)
        || source.Contains("REGEX_DEFAULT_MATCH_TIMEOUT", StringComparison.Ordinal)
        || ConstructorBudget().IsMatch(source)
        || AttributeBudget().IsMatch(source);

    /// <summary>
    /// A <see cref="TimeSpan"/> in the argument position immediately after a
    /// <see cref="RegexOptions"/> expression. Adjacency is what makes it a budget:
    /// <c>matchTimeout</c> follows the options in every overload that takes one, so nothing else
    /// can be there.
    /// <para>
    /// Deliberately not "a <see cref="TimeSpan"/> before the next <c>;</c>", which was this
    /// detector's first shape and false-positived twice over — on a regex match in an <c>if</c>
    /// whose guarded block asserts a duration, and on a single statement that matches text and then
    /// parses durations out of it. A false red on the suite-wide gate, carrying a message about a
    /// timeout the named file does not contain, is the same harm this file exists to remove. Both
    /// shapes are negative controls below.
    /// </para>
    /// </summary>
    [GeneratedRegex(
        @"RegexOptions\.[A-Za-z]+(?:\s*\|\s*RegexOptions\.[A-Za-z]+)*\s*,\s*TimeSpan\.",
        RegexOptions.CultureInvariant)]
    private static partial Regex ConstructorBudget();

    /// <summary>
    /// The <c>[GeneratedRegex]</c> attribute's timeout given positionally, as
    /// <c>[GeneratedRegex(pattern, options, 5000)]</c> — the same constructor two of the swept sites
    /// used with the argument merely named, so nothing but the name distinguishes them.
    /// <para>
    /// The digit after the options is what separates a timeout from the culture overload
    /// (<c>[GeneratedRegex(pattern, options, "en-US")]</c>), which is legitimate and is a negative
    /// control below. Bounded by the statement terminator rather than a closing paren because a
    /// regex pattern is full of parens of its own; an attribute plus the partial declaration it sits
    /// on holds exactly one <c>;</c>, at the end.
    /// </para>
    /// </summary>
    [GeneratedRegex(@"GeneratedRegex\([^;]*RegexOptions\.[A-Za-z|. ]+,\s*[0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex AttributeBudget();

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
