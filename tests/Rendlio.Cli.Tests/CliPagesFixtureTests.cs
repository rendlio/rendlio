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
/// The fixture's README carries the row table, and every row of it is live. Most are refusals from
/// argv alone — a value FS-10 §2 does not admit, a format token it does not spell, a <c>-o -</c>
/// that collides with "one file per page". The four that needed a page count went live with
/// RE-992: <c>--pages</c> renders exactly what it names, <c>--png-pattern</c>'s three tokens expand
/// over the document, a pattern without <c>{page}</c> is exit 3 for a multi-page one, and a
/// selection past the last page takes FS-10 <b>OPEN-10</b>'s documented fallback.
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

    /// <summary>
    /// FS-10 §4 row 1 — output written, and the report has warnings. What a row gets that
    /// converts the sheet with a paper code FS-03 §5.1 does not tabulate (W3001).
    /// </summary>
    private const int Warnings = 1;

    /// <summary>FS-10 §4 row 0 — output written, and nothing in the report that differs from Excel.</summary>
    private const int Success = 0;

    /// <summary>The temp-directory prefix every destination in this suite is created under.</summary>
    private const string OutputPrefix = "rendlio-cli-pages-";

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

    [Fact]
    public void A_selection_carrying_one_real_name_and_one_unknown_is_refused_rather_than_narrowed()
    {
        // Row 16, and the only row here where FS-10 §2's "unknown name → exit 3" changes the
        // OUTCOME rather than the wording. Rows 3 and 4 name nothing the workbook has, so their
        // selections paginate to nothing and FS-10 OPEN-19's zero-page refusal is waiting behind
        // them — measured, with `RequireKnownSheets` deleted: row 3 still exits 3 and says "no
        // sheet has printable content", so only its message assertion reds. A selection carrying
        // `Default` does paginate (row 5 converts it), so the same deletion is measured here as
        // **exit 1 with a document on disk** — a run FS-10 §2 refuses, silently narrowed to the
        // names that happened to match.
        //
        // Which is why the destination is half the assertion: the exit code and the empty
        // directory are what say "refused", and the message alone cannot.
        using var output = new DocumentOutput(OutputPrefix);
        CliRun run = ConvertToPdf(output, "--sheets", $"{RealSheet},Nope");

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("Nope", Case.Sensitive);
        run.Diagnostics.ShouldContain(
            "case-sensitive",
            Case.Sensitive,
            "the whole list is walked, so the unknown name is reached even when it is not first.");

        run.Diagnostics.ShouldNotContain(
            "printable content",
            Case.Sensitive,
            "FS-10 OPEN-19's refusal is about a workbook that paginates to nothing, and this "
            + $"selection does not: '{RealSheet}' alone converts. That sentence here would mean "
            + "the names were never compared and the run simply found no pages.");

        output.ShouldBeEmpty(
            "FS-10 §4's exit-3 row writes no output, and this refusal is raised before the FS-12 "
            + "§10 scope opens — so neither the document nor a '.rendlio-partial' may exist.");
    }

    [Theory]
    [InlineData(RealSheet)]
    [InlineData("ExplicitDimensions,Default")]
    [InlineData("A4Landscape")]
    public void A_sheet_filter_the_workbook_satisfies_converts(string sheets)
    {
        // Rows 5 and 6, and the control the three refusals above need: without it, a filter that
        // refused *every* name would pass all of them. Now that `convert` writes documents the
        // control is the conversion itself rather than which refusal came back.
        using var output = new DocumentOutput(OutputPrefix);
        CliRun run = ConvertToPdf(output, "--sheets", sheets);

        run.ExitCode.ShouldBe(
            Success,
            $"Calibri becomes Carlito (W5002), a notice and no deviation (FS-09 §4). Got: {run.Diagnostics}");

        run.Diagnostics.ShouldNotContain("names no sheet", Case.Sensitive);
        output.ShouldBeADocument();
    }

    [Fact]
    public void An_accepted_selection_converts_and_canonicalizes_to_its_set()
    {
        // Row 7, both halves: the selection is admitted by the option table and re-rendered from
        // the set it denotes, and the run it belongs to writes a document.
        using var output = new DocumentOutput(OutputPrefix);
        CliRun run = ConvertToPdf(output, "--pages", "4,1-2,2");

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();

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

        // And the run carrying both writes the files the pattern named, which the echo cannot show.
        // A --title on a --format png run reaches no document metadata at all (FS-07 §10.3 writes no
        // chunk for it), so what this half asserts is that carrying it changes nothing about the
        // pages: the flag is admitted and inert, not admitted and destructive.
        using var pages = new PageDirectory(OutputPrefix);
        CliRun run = ConvertToPngs(pages, "--png-pattern", "p{page}.png", "--title", "Q3");

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        pages.Names().ShouldBe(["p1.png", "p2.png", "p3.png", "p4.png"]);
    }

    [Fact]
    public void A_selection_renders_exactly_the_pages_it_names()
    {
        // The first of the four rows that needed a page count. `--pages 1-2,4` over a workbook that
        // paginates to four pages writes three files, and FS-07 §10.4's `{page}` is the *document's*
        // page number under FS-07 OPEN-20's fallback -- so the third file is `input-4.png` and not
        // `input-3.png`, which is the whole difference between the two readings that row records.
        using var pages = new PageDirectory(OutputPrefix);
        CliRun run = ConvertToPngs(pages, "--pages", "1-2,4");

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        pages.Names().ShouldBe(
            ["input-1.png", "input-2.png", "input-4.png"],
            "the selection is a set, applied after pagination, and the names carry the document's "
            + "own page numbers (FS-07 OPEN-20).");

        run.Diagnostics.ShouldContain(
            "(3 pages,",
            Case.Sensitive,
            "FS-09 §2's pages.count is how many files were written, which FS-07 OPEN-20 records as "
            + "the other number: the names say which pages of the workbook, the count how many.");
    }

    [Theory]
    [InlineData("p{page}.png", "p1.png", "p4.png")]
    [InlineData("{stem}-{page}.png", "input-1.png", "input-4.png")]
    [InlineData("{stem}-{page}-of-{pages}.png", "input-1-of-4.png", "input-4-of-4.png")]
    public void The_pattern_names_the_written_files_and_every_token_expands(
        string pattern,
        string first,
        string last)
    {
        // The second row: FS-07 §10.4's three tokens, expanded over a real conversion rather than
        // over a page count handed to the rule. `{pages}` is the document's total and `{stem}` the
        // input file name's, and only a run knows either.
        using var pages = new PageDirectory(OutputPrefix);
        CliRun run = ConvertToPngs(pages, "--png-pattern", pattern);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        string[] written = pages.Names();
        written.Length.ShouldBe(4, string.Join(", ", written));
        written[0].ShouldBe(first);
        written[^1].ShouldBe(last);
    }

    [Fact]
    public void A_pattern_without_the_page_token_is_refused_for_a_multi_page_document()
    {
        // The third row, now against the document it needs. FS-07 §10.4: "A pattern lacking {page}
        // with a multi-page document -> invalid input, exit 3". The refusal is raised before the
        // first page is rasterised, so the directory is left exactly as it was found -- the half a
        // rule tested against a bare page count cannot show.
        using var pages = new PageDirectory(OutputPrefix);
        CliRun run = ConvertToPngs(pages, "--png-pattern", "page.png");

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(ConvertOptionsReader.PageToken, Case.Sensitive);
        pages.ShouldBeEmpty();
    }

    [Fact]
    public void The_page_token_is_required_of_a_multi_page_document_and_of_nothing_else()
    {
        // The rule either side of the row above, which one workbook cannot show: this fixture's
        // input paginates to four pages and always will. `ConvertOptionsReader.ForPageCount` is this
        // front's spelling of §10.4, asserted against the counts directly; the rule that ships is
        // the engine's `PngNamePattern`, and the row above is what holds that one.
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

    [Theory]
    [InlineData("5")]
    [InlineData("1-2,9")]
    public void A_selection_past_the_last_page_takes_the_OPEN_10_fallback(string selection)
    {
        // The fourth row. FS-10 OPEN-10 states no rule, so the documented fallback is what ships:
        // refuse, exit 3, naming the page the selection reaches for and the document's page count,
        // and write nothing. Both spellings are here because the message names the *smallest* page
        // past the end - a range that starts inside the document must not be reported as page 1.
        using var pages = new PageDirectory(OutputPrefix);
        CliRun run = ConvertToPngs(pages, "--pages", selection);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("--pages", Case.Sensitive);
        run.Diagnostics.ShouldContain(
            "4 pages",
            Case.Sensitive,
            "FS-10 OPEN-10's fallback names the document's page count beside the page that is "
            + "missing, so the user can see how far the selection overran.");
        pages.ShouldBeEmpty();
    }

    /// <summary>One <c>convert</c> of the fixture workbook to a PDF, with the options under test.</summary>
    /// <param name="output">Where the document goes.</param>
    /// <param name="options">The options under test.</param>
    private static CliRun ConvertToPdf(DocumentOutput output, params string[] options) => CliRun.Of(
    [
        "sheets",
        CliGrammar.Convert,
        Input,
        CliGrammar.ShortOutputOption,
        output.Path,
        .. options,
    ]);

    /// <summary>
    /// One <c>convert</c> of the fixture workbook to one PNG per printed page, with the options
    /// under test.
    /// </summary>
    /// <param name="pages">The directory FS-10 OPEN-21 makes <c>-o</c> for this format.</param>
    /// <param name="options">The options under test.</param>
    private static CliRun ConvertToPngs(PageDirectory pages, params string[] options) => CliRun.Of(
    [
        "sheets",
        CliGrammar.Convert,
        Input,
        CliGrammar.ShortOutputOption,
        pages.Path,
        CliGrammar.FormatOption,
        "png",
        .. options,
    ]);

    /// <summary>A run refused before anything is opened, so its destination is never written.</summary>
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
