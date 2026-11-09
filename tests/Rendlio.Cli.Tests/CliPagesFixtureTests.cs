using System.Security.Cryptography;
using System.Text;
using Rendlio.Engine;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/cli-pages</c> — FS-10 §2's format-and-selection options, observed on a real
/// workbook.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's README carries the row table and says which rows this tree can serve. The ones it
/// can are exactly the ones that never need a page: a value FS-10 §2 does not admit is refused from
/// argv alone, and <c>--sheets</c>'s "unknown name → exit 3" needs the workbook's sheet list, which
/// is read by the stage this build does have. The four that need a page count are marked
/// **pending** there, and
/// <see cref="The_pending_rows_are_exactly_the_ones_this_build_cannot_paginate"/> holds that claim
/// against the tree.
/// </para>
/// <para>
/// Driven in process through <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter)"/>, like every other usage-error test in
/// this project: what is asserted is the message and the exit code the binary computes, and
/// <c>CliProcessContractTests</c> owns the claim that the process returns it.
/// <c>CliExitCodeLadderTests</c> spawns because its subject <em>is</em> the code the operating
/// system saw.
/// </para>
/// </remarks>
public sealed class CliPagesFixtureTests
{
    /// <summary>The fixture, as FS-00 §7 spells a fixture id.</summary>
    private const string Fixture = "PNG/cli-pages";

    /// <summary>The workbook these bytes were copied from, and share a ledger verdict with.</summary>
    private const string Source = "LAY/paper-orientation";

    /// <summary>FS-10 §4 row 3 — invalid input or invalid usage. No output.</summary>
    private const int InvalidUsage = 3;

    /// <summary>A sheet the fixture workbook has, spelled as <c>workbook.xml</c> spells it.</summary>
    private const string RealSheet = "Default";

    [Fact]
    public void The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        // The fixture's input is a copy of an already-probed workbook, because only a probe run
        // against desktop Excel can write an observed verdict and this repo's automation cannot run one
        // (spec/fixtures/README.md §4). One sha256 stands for two paths in spec/excel-verdicts.json,
        // so the day either file is regenerated the ledger's hash stops describing one of them —
        // and this is the named test that says so rather than XLV032 on a file nobody touched.
        byte[] fixture = File.ReadAllBytes(Input);
        byte[] source = File.ReadAllBytes(FixtureFile(Source, "input.xlsx"));

        Convert.ToHexStringLower(SHA256.HashData(fixture)).ShouldBe(
            Convert.ToHexStringLower(SHA256.HashData(source)),
            $"'{Fixture}/input.xlsx' and '{Source}/input.xlsx' are one file under two names, and "
            + "spec/excel-verdicts.json gives them one hash. One of the two has been regenerated.");
    }

    [Fact]
    public void The_ledger_row_for_the_copy_carries_the_sources_verdict_and_build()
    {
        // The other half: identical bytes are only worth having if the ledger says the same thing
        // about both. A row that drifted to a different verdict would leave the README claiming a
        // provenance the ledger denies.
        string ledger = File.ReadAllText(
            Path.Combine(CliTestPaths.Root, "spec", "excel-verdicts.json"),
            Encoding.UTF8);

        ledger.ShouldContain(
            "spec/fixtures/PNG/cli-pages/input.xlsx",
            Case.Sensitive,
            "every committed workbook under spec/ owes a ledger row (XLV030).");

        ledger.ShouldContain(
            "spec/fixtures/LAY/paper-orientation/input.xlsx",
            Case.Sensitive);
    }

    [Theory]
    [InlineData("601")]
    [InlineData("95")]
    public void A_dpi_outside_FS07_section_10_1s_range_exits_3_and_is_not_clamped(string dpi)
    {
        // Rows 1 and 2. FS-07 §10.1 pins this from the emitter's side too (PNG/dpi-scaling); what
        // this row owns is the command line that never reaches an emitter.
        CliRun run = RunConvert("--format", "png", "--dpi", dpi);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(dpi, Case.Sensitive);
        run.Diagnostics.ShouldContain("clamped");
    }

    [Fact]
    public void An_unknown_sheet_name_exits_3_and_the_message_names_it()
    {
        // Row 3, and the one row here that needs the workbook: a name is unknown only relative to
        // one, so this cannot be answered before the input has been read.
        CliRun run = RunConvert("--sheets", "Nope");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("Nope", Case.Sensitive);
        run.Diagnostics.ShouldContain("case-sensitive");

        run.Diagnostics.ShouldNotContain(
            "not available in this build",
            Case.Sensitive,
            "the workbook is one this engine accepts, so the build's own refusal is true as well — "
            + "and it is not what is wrong. FS-10 §4's exit-3 row wants exactly what is wrong.");
    }

    [Fact]
    public void A_sheet_name_differing_only_in_case_exits_3_and_the_message_names_the_real_one()
    {
        // Row 4. FS-10 §2 makes the match exact and case-sensitive and OPEN-1 keeps globbing out
        // until M3, so this is a refusal — and it is the refusal a user is likeliest to read as a
        // bug, which is why the message names the sheet that differs from it only in case.
        CliRun run = RunConvert("--sheets", RealSheet.ToLowerInvariant());

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain($"'{RealSheet}'", Case.Sensitive);
        run.Diagnostics.ShouldContain("case-sensitive");
    }

    [Theory]
    [InlineData(RealSheet)]
    [InlineData("ExplicitDimensions,Default")]
    [InlineData("A4Landscape")]
    public void A_sheet_filter_the_workbook_satisfies_is_not_a_usage_error(string sheets)
    {
        // Rows 5 and 6, and the control the three refusals above need: without it, a filter that
        // refused *every* name would pass all of them. This build still cannot write a document, so
        // what is asserted is which refusal comes back.
        CliRun run = RunConvert("--sheets", sheets);

        run.Diagnostics.ShouldContain("not available in this build", Case.Sensitive);
        run.Diagnostics.ShouldNotContain("names no sheet", Case.Sensitive);
    }

    [Fact]
    public void An_accepted_selection_is_not_a_usage_error_and_canonicalizes_to_its_set()
    {
        // Row 7. The exit code cannot show this — every run of this build ends at exit 3 — so the
        // echo is asserted where it is produced, and the run is asserted to have got past the
        // option table to the build's own refusal.
        CliRun run = RunConvert("--pages", "4,1-2,2");

        run.Diagnostics.ShouldContain("not available in this build", Case.Sensitive);

        ConvertOptionsReader.TryRead(
            ParseFixtureCommandLine("--pages", "4,1-2,2"),
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeTrue(error?.Message);

        options!.Pages.ShouldBe("1-2,4");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("5-3")]
    [InlineData("")]
    public void A_selection_that_is_not_one_exits_3(string pages)
    {
        // Row 8.
        CliRun run = RunConvert("--pages", pages);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("--pages", Case.Sensitive);
    }

    [Fact]
    public void Png_to_standard_output_exits_3()
    {
        // Row 9 — FS-10 OPEN-9's shipped branch.
        var run = CliRun.Of(
            "sheets", CliGrammar.Convert, Input, CliGrammar.ShortOutputOption, CliGrammar.StreamToken,
            "--format", "png");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("one file per page");
    }

    [Fact]
    public void A_format_token_FS10_section_2_does_not_spell_exits_3()
    {
        // Row 10.
        CliRun run = RunConvert("--format", "PDF");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("'pdfa'", Case.Sensitive);
    }

    [Fact]
    public void A_pattern_and_a_title_reach_the_FS10_section_7_1_echo()
    {
        // Row 11. Both are carried verbatim; the title is carried as the flag's own text and never
        // resolved against the input's name, for the reason FS-10 §7.1's row gives (OPEN-8).
        ConvertOptionsReader.TryRead(
            ParseFixtureCommandLine("--format", "png", "--png-pattern", "p{page}.png", "--title", "Q3"),
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeTrue(error?.Message);

        options!.PngPattern.ShouldBe("p{page}.png");
        options.Title.ShouldBe("Q3");
    }

    [Fact]
    public void A_pattern_without_the_page_token_is_refused_for_a_multi_page_document()
    {
        // The pending row's rule, exercised against the page count it needs rather than against a
        // document nothing can produce. FS-07 §10.4: "A pattern lacking {page} with a multi-page
        // document → invalid input, exit 3".
        var options = new ConvertOptions { Format = OutputFormat.Png, PngPattern = "page.png" };

        ConvertOptionsReader.ForPageCount(options, 4).ShouldNotBeNull()
            .Message.ShouldContain(ConvertOptionsReader.PageToken, Case.Sensitive);

        ConvertOptionsReader.ForPageCount(options, 1).ShouldBeNull(
            "§10.4 makes the token required for a multi-page document and for nothing else — one "
            + "page written to one name is exactly what the pattern asked for.");

        ConvertOptionsReader.ForPageCount(
            options with { PngPattern = ConvertOptions.DefaultPngPattern },
            4).ShouldBeNull("the default pattern carries {page}.");

        ConvertOptionsReader.ForPageCount(
            options with { Format = OutputFormat.Pdf },
            4).ShouldBeNull("a PDF is one file whatever the pattern says, so the rule is PNG's.");
    }

    [Fact]
    public void The_pending_rows_are_exactly_the_ones_this_build_cannot_paginate()
    {
        // The fixture README marks four rows pending because this tree cannot paginate. That is a
        // claim about the tree, so it is checked against the tree: the day a layout stage lands, this
        // reds and the README has to be brought with it rather than quietly outliving its reason. The
        // same shape as PARSE/cli-exitcodes-ladder's own pending check.
        bool noLayoutEngine = !Sources(Path.Combine(CliTestPaths.Root, "src", "Rendlio.Layout"))
            .Any(static file =>
                File.ReadAllText(file, Encoding.UTF8).Contains(": ILayoutEngine", StringComparison.Ordinal));

        // Neither emitter project is in this predicate, and both omissions are the same argument.
        // Read against the four rows one at a time, every one of them needs a page count:
        //
        //   `--pages 1-2,4` renders exactly those          — needs pagination
        //   `--png-pattern` names the written files        — needs pagination AND a write site
        //   a pattern without `{page}` on a multi-page doc — needs a page count
        //   a `--pages` selection past the last page       — needs a page count
        //
        // So pagination is necessary for all four and sufficient to make two of them assertable,
        // which makes it the whole predicate. FS-07 §1's `IPdfEmitter` seam and its IR playback
        // driver landed in `src/Rendlio.Render.Pdf` without making any row assertable, and RE-673's
        // §10/§11 rasteriser landed in `src/Rendlio.Render.Png` the same way: it hands a caller a
        // Skia surface per page and opens no file, because FS-07 §10 and FS-12 §10 make
        // `PartialOutputScope` the single write site. Conjoining either project's source presence
        // therefore claimed something this README never said, and the PNG half went false — this
        // test's own doing — while all four rows stayed genuinely pending. Pinned rather than
        // deleted: a wrong conjunct reds on a day when nothing about the rows has changed, and the
        // next reader has to be told which fact the README is actually resting on.
        //
        // RE-674's FS-07 §10.4 naming rule landed in the same project and is the third row's
        // rule stated a second time, against the page count it is handed. It moves no row
        // either: a pattern expanded into names opens no stream and is handed no display list,
        // so a name is not a written file. Same argument, same omission.
        string readme = File.ReadAllText(FixtureFile(Fixture, "README.md"), Encoding.UTF8);
        int pending = readme.Split("**pending**", StringSplitOptions.None).Length - 1;

        noLayoutEngine.ShouldBe(
            pending == 4,
            "the fixture README marks four rows pending because this tree cannot paginate. That has "
            + "changed or the README has: either a layout stage landed and the rows are now "
            + "assertable, or the README was edited without them being.");
    }

    /// <summary>One <c>convert</c> of the fixture workbook, with the options under test.</summary>
    private static CliRun RunConvert(params string[] options) => CliRun.Of(
    [
        "sheets",
        CliGrammar.Convert,
        Input,
        CliGrammar.ShortOutputOption,
        Unwritten,
        .. options,
    ]);

    /// <summary>The same command line, parsed, for the assertions that are about the echo.</summary>
    private static ParsedCommandLine ParseFixtureCommandLine(params string[] options)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            [Input, CliGrammar.ShortOutputOption, Unwritten, .. options],
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }

    /// <summary>A project's committed C#, without the two build trees the compiler writes into.</summary>
    private static IEnumerable<string> Sources(string project) => Directory
        .EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
        .Where(static file =>
            !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    private static string FixtureFile(string fixture, string name) => Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Path.Combine(fixture.Split('/')),
        name);

    private static string Input { get; } = FixtureFile(Fixture, "input.xlsx");

    /// <summary>
    /// A destination no row here writes to, under the temp directory rather than the worktree so
    /// that a regression writes somewhere harmless rather than into a tree the censuses read.
    /// </summary>
    private static string Unwritten { get; } =
        Path.Combine(Path.GetTempPath(), "rendlio-cli-pages.pdf");
}
