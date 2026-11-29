using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Holds <see cref="CliGrammar"/> against FS-10 itself. The FS text is the requirement, and the
/// surface it describes is a compatibility promise from first public release (FS-10 §9) — so the
/// command list and the option table are asserted against the document rather than against
/// themselves.
/// <para>
/// What this catches that nothing else does: a flag added to FS-10 §2 by another work item and never
/// implemented, a flag implemented under a name §2 does not use, a default advertised in a usage
/// error that the engine does not apply, and a row silently dropped from either side. All four are
/// invisible to a build and to every behavioural test, because a parser that does not know a flag
/// reports it as unknown — which is a correct-looking exit 3.
/// </para>
/// </summary>
public sealed class CliGrammarContractTests
{
    /// <summary>A backticked option token — <c>`--format`</c>, <c>`-o, --output &lt;path&gt;`</c>.</summary>
    private static readonly Regex Option = new(@"--[a-z][a-z0-9-]*", RegexOptions.None);

    /// <summary>A backticked run, whatever is inside it.</summary>
    private static readonly Regex Backticked = new(@"`([^`]+)`", RegexOptions.None);

    [Fact]
    public void The_command_list_is_FS10_section_1s()
    {
        // §1: "Commands: `convert`, `diagnose`, `license`, `fonts`, `version`."
        string line = CliTestPaths.Fs10Lines()
            .First(static line => line.Contains("Commands:", StringComparison.Ordinal));

        string[] documented =
        [
            .. Backticked.Matches(line[line.IndexOf("Commands:", StringComparison.Ordinal)..])
                .Select(static match => match.Groups[1].Value),
        ];

        documented.ShouldBe(
            [.. CliGrammar.CommandTable.Select(static command => command.Name)],
            "FS-10 §1's command list and CliGrammar.CommandTable have to be the same five verbs, in "
            + "the same order — the usage block a user reads on exit 3 is rendered from the table.");
    }

    [Fact]
    public void The_product_segment_and_the_top_level_version_flag_are_FS10_section_1s()
    {
        string section = CliTestPaths.Fs10Section(1);

        section.ShouldContain($"`{CliGrammar.ProductSegment}` product segment");
        section.ShouldContain($"`{CliGrammar.Binary} {CliGrammar.VersionFlag}` stays valid top-level");
        section.ShouldContain(
            $"`{CliGrammar.Binary} {CliGrammar.ProductSegment} <command> [arguments] [options]`");
    }

    [Fact]
    public void The_option_table_carries_exactly_the_options_FS10_section_2_defines()
    {
        string[] documented = [.. Fs10ConvertOptions()];

        // Self-check: §2's table has nineteen rows carrying twenty-one options, so a handful means
        // this is reading the wrong section and a clean comparison would mean nothing.
        documented.Length.ShouldBeGreaterThan(15, $"read only {documented.Length} options out of FS-10 §2.");

        string[] implemented =
            [.. CliGrammar.ConvertOptionTable.Select(static option => option.Name).Order(StringComparer.Ordinal)];

        implemented.ShouldBe(
            [.. documented.Order(StringComparer.Ordinal)],
            "FS-10 §2's option table and CliGrammar.ConvertOptionTable have to agree exactly. A flag "
            + "in §2 with no row here is refused as unknown — a correct-looking exit 3 for an option "
            + "the contract promises — and a row here that §2 does not define is a flag this repo "
            + "invented.");
    }

    [Fact]
    public void The_short_alias_is_the_only_one_FS10_section_2_gives()
    {
        CliTestPaths.Fs10Section(2).ShouldContain(
            $"`{CliGrammar.ShortOutputOption}, {CliGrammar.OutputOption} <path>`");

        CliGrammar.ConvertOptionTable
            .Where(static option => option.ShortName is not null)
            .Select(static option => option.Name)
            .ShouldBe([CliGrammar.OutputOption]);
    }

    [Fact]
    public void Every_declared_default_is_the_default_FS10_section_2_prints_for_that_row()
    {
        string[] rows = [.. Fs10OptionRows()];

        foreach (CliOption option in CliGrammar.ConvertOptionTable.Where(static o => o.Default is not null))
        {
            // -o has no row in §2's table — its default is "none", stated in the prose above it — so
            // the table rows are the whole population here.
            string? row = rows.FirstOrDefault(
                row => FirstCellOptions(row).Contains(option.Name, StringComparer.Ordinal));
            if (row is null)
            {
                continue;
            }

            row.ShouldContain(
                option.Default!,
                Case.Sensitive,
                $"a usage error advertises '{option.Default}' as {option.Name}'s default, and FS-10 "
                + $"§2's row for it does not say so: {row}");
        }
    }

    [Fact]
    public void The_defaults_that_are_asserted_are_worth_asserting()
    {
        // The test above skips rows with no declared default, so on its own it would pass a table
        // that had stopped declaring any. This is the population check.
        CliGrammar.ConvertOptionTable.Count(static option => option.Default is not null)
            .ShouldBeGreaterThanOrEqualTo(8);
    }

    [Fact]
    public void Every_choice_valued_option_lists_the_values_FS10_section_2_accepts()
    {
        string section = CliTestPaths.Fs10Section(2);

        CliOption[] choices = [.. CliGrammar.ConvertOptionTable.Where(static o => o.Value == OptionValue.Choice)];
        choices.ShouldNotBeEmpty();

        foreach (CliOption option in choices)
        {
            option.Choices.ShouldNotBeEmpty(option.Name);
            foreach (string value in option.Choices)
            {
                section.ShouldContain(
                    $"`{value}`",
                    Case.Sensitive,
                    $"{option.Name} accepts '{value}', which FS-10 §2 does not spell.");
            }
        }
    }

    [Fact]
    public void Every_repeatable_row_is_one_FS10_section_2_marks_repeatable()
    {
        string[] repeatable =
            [.. CliGrammar.ConvertOptionTable.Where(static o => o.Repeatable).Select(static o => o.Name)];

        // In §2's own table order, which is this table's: --range is a selection row and sits with
        // --sheets, --fonts-dir is a font row and sits later. Two of them now, and the assertion is
        // the whole set rather than a membership check — a row that quietly gained Repeatable would
        // change how a repeated occurrence is read (TryReadRow keeps the last, TryReadDirectories
        // and TryReadRanges keep them all), and FS-10 OPEN-5 has not settled what a repeat means
        // for any row §2 does not mark.
        repeatable.ShouldBe(["--range", "--fonts-dir"]);

        foreach (string option in repeatable)
        {
            Fs10OptionRows()
                .First(row => FirstCellOptions(row).Contains(option, StringComparer.Ordinal))
                .ShouldContain("repeatable", Case.Sensitive, option);
        }
    }

    [Fact]
    public void Every_row_carries_help_text_and_a_syntax_line()
    {
        // The FS-10 §8 spec is generated from these rows, and a row with no help text is a docs-site
        // page with a blank column.
        foreach (CliOption option in CliGrammar.ConvertOptionTable)
        {
            option.Help.ShouldNotBeNullOrWhiteSpace(option.Name);
            option.Syntax.ShouldStartWith(option.Name);
        }

        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            command.Help.ShouldNotBeNullOrWhiteSpace(command.Name);
            command.Syntax.ShouldStartWith(command.Name);
        }
    }

    /// <summary>Every option FS-10 §2 defines: the table's rows, plus the <c>-o</c> prose bullet.</summary>
    private static IEnumerable<string> Fs10ConvertOptions()
    {
        foreach (string row in Fs10OptionRows())
        {
            foreach (string option in FirstCellOptions(row))
            {
                yield return option;
            }
        }

        // §2 states the output option above the table rather than in it, because it is required
        // rather than optional. It is still one of the options the parser has to know.
        if (CliTestPaths.Fs10Section(2).Contains(
                $"`{CliGrammar.ShortOutputOption}, {CliGrammar.OutputOption} <path>`",
                StringComparison.Ordinal))
        {
            yield return CliGrammar.OutputOption;
        }
    }

    /// <summary>The rows of FS-10 §2's option table, header and separator excluded.</summary>
    private static IEnumerable<string> Fs10OptionRows() => CliTestPaths
        .Fs10Section(2)
        .Split('\n')
        .Where(static line => line.StartsWith('|'))
        .Where(static line => FirstCellOptions(line).Count > 0);

    /// <summary>The options named in a table row's first cell.</summary>
    private static IReadOnlyList<string> FirstCellOptions(string row)
    {
        string[] cells = row.Split('|');
        return cells.Length < 3
            ? []
            : [.. Option.Matches(cells[1]).Select(static match => match.Value)];
    }
}

/// <summary>
/// Reads FS-10 for the tests in this project. Sits beside them for the reason <c>RepoPaths</c> sits
/// beside the engine's determinism tests: it is a fixture, not a subject.
/// </summary>
internal static class CliTestPaths
{
    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    /// <remarks>
    /// Walked up from the test assembly rather than taken from a compile-time source path, which
    /// CI's deterministic-source-path rewriting breaks.
    /// </remarks>
    internal static string Root { get; } = Locate();

    /// <summary>
    /// A staging path of one suite's own for <c>CliHost.StdinStagingPath</c>, when that suite pipes
    /// in process.
    /// </summary>
    /// <param name="stem">A name for the suite, as short as it can be and still say which.</param>
    /// <returns>The absolute path.</returns>
    /// <remarks>
    /// <para>
    /// Two things have to be true of it, and the real
    /// <see cref="CliHost.DefaultStdinStagingPath"/> gives only one of them. The process id keeps
    /// the parallel checkouts this project runs from meeting on a
    /// <see cref="FileShare.None"/> handle; the stem keeps the classes <em>inside</em> one test host
    /// apart, which the default cannot, because a test host is one process running all of them and
    /// xUnit parallelises across classes.
    /// </para>
    /// <para>
    /// A collision does not red a suite — a staging failure is still a diagnostic on stderr, still
    /// ASCII, still non-empty — so what it costs is coverage: the row stops exercising the pipe and
    /// starts exercising <c>Remedy.Staging</c>, silently. Suites needing the stronger claim that the
    /// staging directory is <em>empty</em> afterwards use a scratch directory instead
    /// (<c>CliStdinStdoutFixtureTests</c>); this is for the ones that only need a name nobody else
    /// has.
    /// </para>
    /// </remarks>
    internal static string StagingPath(string stem) => Path.Combine(
        Path.GetTempPath(),
        stem
            + "-"
            + Environment.ProcessId.ToString(CultureInfo.InvariantCulture)
            + StdinStaging.NameSuffix);

    /// <summary>The committed <c>input.xlsx</c> of a fixture.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id, e.g. <c>PARSE/cli-diagnose</c>.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureInput(string fixture) => Path.Combine(
        Root,
        "spec",
        "fixtures",
        fixture.Replace('/', Path.DirectorySeparatorChar),
        "input.xlsx");

    /// <summary>A file inside a fixture directory.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="file">The file name.</param>
    /// <returns>The absolute path.</returns>
    internal static string FixtureFile(string fixture, string file) => Path.Combine(
        Root,
        "spec",
        "fixtures",
        fixture.Replace('/', Path.DirectorySeparatorChar),
        file);

    /// <summary>Every line of FS-10.</summary>
    /// <returns>The lines.</returns>
    internal static string[] Fs10Lines() => File.ReadAllLines(
        Path.Combine(Root, "docs", "FS", "FS-10-cli.md"),
        Encoding.UTF8);

    /// <summary>
    /// The body of a top-level <c>## N.</c> section of FS-10, excluding the heading and stopping at
    /// the next top-level heading.
    /// </summary>
    /// <param name="number">The section number.</param>
    /// <returns>The body, LF-joined.</returns>
    /// <remarks>
    /// A <c>### N.M</c> subsection is part of its parent's body, which is what §7.1 relies on.
    /// </remarks>
    internal static string Fs10Section(int number)
    {
        string[] lines = Fs10Lines();
        string opening = $"## {number}.";

        int start = Array.FindIndex(lines, line => line.StartsWith(opening, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{opening}' heading in FS-10.");

        int end = Array.FindIndex(
            lines,
            start + 1,
            static line => line.StartsWith("## ", StringComparison.Ordinal));

        return string.Join('\n', lines[(start + 1)..(end < 0 ? lines.Length : end)]);
    }

    private static string Locate()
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
