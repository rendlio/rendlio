using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Charts;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-exitcodes-ladder</c> — FS-10 §4's exit-code table, observed on the
/// built binary.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's README carries the whole ladder, one row per code 0–4, and every row is driven
/// here. Rows 1, 2 and 3 differ only in what the workbook contains — a metric font substitution, a
/// chart part, or bytes that are not a package at all — and row 4 puts a one-byte memory cap over
/// the same clean workbook row 0 uses. <b>Row 1 is the one row this build does not reach</b>: its
/// input's only warning, W5002, is severity <c>info</c>, which FS-09 §4's floor does not let
/// through to the verdict, so that workbook now exits 0 and the row needs an input that earns the 1.
/// <see cref="The_tables_state_column_says_which_rows_are_live_and_what_row_0_waits_on"/> holds the
/// README's table to that, so the row and its stated reason cannot move apart.
/// </para>
/// <para>
/// Spawned rather than driven in process, for the reason that is the whole point of a ladder
/// fixture: the code asserted has to be the one the operating system saw. The exit-4 row's
/// <c>RENDLIO_MAX_MEMORY</c> goes into the child's own environment, and must: this project sets no
/// <c>CollectionBehavior</c>, so xUnit gives every class its own collection and runs collections in
/// parallel, and <see cref="Environment.SetEnvironmentVariable(string, string?)"/> is process
/// scope. A cap written here would reach <see cref="ConvertUsageErrorTests"/> and
/// <see cref="StreamDisciplineTests"/> — both of which drive <see cref="ConvertCommand.Run"/>
/// through <see cref="ResourceLimits.FromProcessEnvironment"/> — and hand them exit 4 for an
/// expected 3.
/// </para>
/// <para>
/// <see cref="The_process_exit_code_is_the_reports_own_result_exitCode"/> is the one row that has
/// to run in process, and it reaches the same FS-12 §7 cap through <c>--max-memory</c>: argv is
/// per-invocation state, so it cannot be seen by a test running beside it, and FS-10 §7's
/// flag-beats-environment precedence gets asserted for free.
/// </para>
/// </remarks>
public sealed partial class CliExitCodeLadderTests
{
    /// <summary>The fixture, as FS-00 §7 spells a fixture id.</summary>
    private const string Fixture = "PARSE/cli-exitcodes-ladder";

    /// <summary>Row 3's input: 75 bytes of ASCII prose that is not a package (FS-01 §1.1).</summary>
    private const string NonWorkbook = "input.xlsx";

    /// <summary>
    /// Rows 0 and 4's input: a workbook of bare numeric serials and two <c>t="d"</c> cells that
    /// declares no style part, so a run's <c>warnings</c> array is empty and so is its
    /// else and its <c>features</c> array is empty.
    /// </summary>
    /// <remarks>
    /// <b>Two independent halves of the file keep it that way, which is why it is these bytes.</b>
    /// Declaring no style part means nothing on FS-06 §3's substitution table fires; holding no text
    /// cell at all means FS-03 §8's text rules never reach it, and §8.8's first precondition
    /// ("FS-02-classified <b>text</b> — never numbers/dates") excludes every cell it has. Row 0 is
    /// the only place the bottom rung of FS-09 §4's ladder is measured, so a workbook that is clean
    /// by construction is worth more here than one that is clean today. It replaced a copy of
    /// <c>TXT/metrics-default-row-height</c> under RE-1039, which named Carlito directly and was
    /// chosen for that — and which FS-03 <b>OPEN-46</b> then gave an <c>approximated</c> entry for
    /// the three text cells overflowing its column A, taking this row's arithmetic with it.
    /// </remarks>
    private const string CleanWorkbook = "clean.xlsx";

    /// <summary>Row 1's input: styles naming Calibri, so FS-06 §3 records W5002.</summary>
    private const string CalibriWorkbook = "calibri.xlsx";

    /// <summary>Row 2's input: eight ChartML parts, and five text cells so a page exists.</summary>
    private const string ChartsWorkbook = "charts.xlsx";

    /// <summary>
    /// A workbook this engine accepts, for the row that drives the whole pipeline: three empty
    /// worksheets, a chartsheet, a dialogsheet and a macro sheet, so it paginates to nothing.
    /// </summary>
    private const string AcceptedWorkbook = "PARSE/workbook-sheets";

    /// <summary>FS-10 §4 row 1 — output written, and the report has warnings.</summary>
    private const int Warnings = 1;

    /// <summary>FS-10 §4 row 2 — output written, and the report lists unsupported entries.</summary>
    private const int UnsupportedContent = 2;

    /// <summary>FS-10 §4 row 3 — invalid input. No output.</summary>
    private const int InvalidInput = 3;

    /// <summary>FS-10 §4 row 4 — resource limit. Partial outputs deleted.</summary>
    private const int ResourceLimit = 4;

    /// <summary>The last character of ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5).</summary>
    private const byte LastAscii = 0x7F;

    /// <summary>
    /// The one-byte memory cap of the exit-4 row. <c>RENDLIO_MAX_MEMORY</c> counts bytes
    /// (FS-12 §5), so this trips at the first checkpoint of the first stage whatever the box is
    /// doing — the reason the row uses a cap and not a deadline.
    /// </summary>
    private const string OneByteCap = "1";

    /// <summary>
    /// The same row reached from argv instead. <c>--max-memory</c> counts <em>megabytes</em> where
    /// the variable counts bytes (FS-10 §2 against FS-12 §5), so one here is 1 MiB — and FS-12 §7's
    /// sampler is <see cref="Environment.WorkingSet"/>, which for a .NET host is tens of MiB before
    /// a checkpoint is reached at all. Load-independent for the same reason the byte cap is: the
    /// margin is a factor, not a race.
    /// </summary>
    private const string OneMegabyteCap = "1";

    /// <summary>
    /// Each copied input beside the already-probed workbook it was copied from.
    /// </summary>
    /// <remarks>
    /// Only a probe run against desktop Excel can write an observed verdict and this repo's automation
    /// cannot run one (<c>spec/fixtures/README.md</c> §4), so the three converting rows reuse bytes
    /// that already carry one. <c>PNG/cli-pages</c> and <c>PARSE/cli-stdin-stdout</c> are the
    /// precedents, and <c>CliPagesFixtureTests</c> the shape the two tests below follow.
    /// </remarks>
    public static TheoryData<string, string> Copies => new()
    {
        { CleanWorkbook, "PARSE/date-1900-serial60" },
        { CalibriWorkbook, "LAY/pagination-basic" },
        { ChartsWorkbook, "CHT/detect-families" },
    };

    [Theory]
    [MemberData(nameof(Copies))]
    public void The_inputs_are_the_byte_for_byte_copies_their_ledger_rows_say_they_are(
        string copy,
        string source)
    {
        // One sha256 stands for two paths in spec/excel-verdicts.json, so the day either file is
        // regenerated the ledger's hash stops describing one of them — and this is the named test
        // that says so rather than XLV032 on a file nobody touched.
        byte[] fixture = File.ReadAllBytes(FixtureFile(copy));
        byte[] original = File.ReadAllBytes(CliTestPaths.FixtureInput(source));

        System.Convert.ToHexStringLower(SHA256.HashData(fixture)).ShouldBe(
            System.Convert.ToHexStringLower(SHA256.HashData(original)),
            $"'{Fixture}/{copy}' and '{source}/input.xlsx' are one file under two names, and "
            + "spec/excel-verdicts.json gives them one hash. One of the two has been regenerated.");
    }

    [Theory]
    [MemberData(nameof(Copies))]
    public void The_ledger_rows_for_the_copies_carry_their_sources_verdict_and_build(
        string copy,
        string source)
    {
        // The other half: identical bytes are only worth having if the ledger says the same thing
        // about both. A copy's row that drifted to a different verdict — or lost the build that
        // observed it, which is what XLV021 is about — would leave the README claiming a provenance
        // the ledger denies.
        using var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(CliTestPaths.Root, "spec", "excel-verdicts.json"), Encoding.UTF8));

        JsonElement copied = LedgerRow(document.RootElement, $"spec/fixtures/{Fixture}/{copy}");
        JsonElement probed = LedgerRow(document.RootElement, $"spec/fixtures/{source}/input.xlsx");

        foreach (string field in (string[])["sha256", "verdict", "excelBuild", "unsafeToProbe"])
        {
            copied.GetProperty(field).ToString().ShouldBe(
                probed.GetProperty(field).ToString(),
                $"'{field}' differs between the copy's ledger row and its source's — the bytes are "
                + "the same file, so every observation about them is the same observation.");
        }

        copied.GetProperty("verdict").GetString().ShouldBe(
            "opens",
            "a converting row of the ladder needs a workbook desktop Excel opens; a refusal would "
            + "make the copy a claim about a package rather than about the exit code.");
    }

    [Fact]
    public void The_exit_0_row_is_the_clean_run_one_W9001_short_of_success()
    {
        // Row 0, at the value this build can reach. FS-09 §4's ladder ends `elif any warn/error
        // warning OR any approximated → warnings / 1; else → success / 0`, so what separates this
        // run from a 0 is the contents of two arrays — and all three of the absences are asserted,
        // not just the exit code. A run that gained a second `warn`, or an `approximated` font
        // entry, would still be exit 1 and would no longer be one subtraction away from 0. An
        // `info` entry would not: since RE-1148 the floor lets those through, which is why the
        // warnings assertion below is the whole array and not "no warning but W9001".
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, CleanWorkbook, report: true);

        run.ExitCode.ShouldBe(Warnings, output.Describe(run));

        JsonElement report = ReportOf(output, run);
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.Warnings.ToToken());

        WarningCodes(report).ShouldBe(
            [LicenseWarnings.NoLicenceFound],
            "the workbook declares no style part (FS-06 §3 substitutes nothing) and nothing else in "
            + "it is out of contract, so the watermark is the only entry FS-15 §12 leaves between "
            + "this run and `success`.");

        FeatureStatuses(report).ShouldNotContain(
            FeatureStatus.Approximated.ToToken(),
            "FS-09 §4 reads `any warn/error warning OR any approximated`, so an approximated entry "
            + "would be a second reason for the 1 — one the floor cannot remove — and the row would "
            + "stop being arithmetic on one warning.");

        FeatureStatuses(report).ShouldNotContain(FeatureStatus.Unsupported.ToToken());

        output.ShouldBeACompleteDocumentOf(
            1,
            report,
            "FS-10 §4's exit-1 row is `Output written`, and the scripting contract makes `exit <= 2` "
            + "mean the document exists and is complete per the report.");
    }

    [Fact]
    public void The_exit_0_rows_arithmetic_is_the_same_on_the_report_object()
    {
        // The same claim in process, on the CompatibilityReport rather than on the JSON the binary
        // wrote. Both, because the object is where FS-09 §4's ladder is computed and the JSON is
        // what a `--report` consumer reads, and a row asserted on only one of them would let the
        // other move alone.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ConvertOutcome outcome = Run(output, CleanWorkbook, diagnostics);

        outcome.ExitCode.ShouldBe(Warnings, diagnostics.ToString());
        outcome.Report.ShouldNotBeNull();
        outcome.Report.Result.Status.ShouldBe(ReportStatus.Warnings);
        outcome.Report.PageCount.ShouldBe(1, "the workbook is seven numeric cells on one sheet.");

        outcome.Report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([LicenseWarnings.NoLicenceFound]);

        outcome.Report.Features
            .Select(static feature => feature.Status)
            .Distinct()
            .ShouldNotContain(FeatureStatus.Approximated);

        outcome.Report.Features
            .Select(static feature => feature.Status)
            .Distinct()
            .ShouldNotContain(FeatureStatus.Unsupported);
    }

    [Fact]
    public void The_exit_1_row_returns_1_with_a_document_and_exactly_the_substitution_and_the_watermark()
    {
        // Row 1, and the row that says where FS-09 §4's floor sits. W5002 is severity `info`
        // (FS-06 §3, FS-09 §14's table), and since RE-1148 an `info` entry does not earn the 1:
        // a metric-compatible substitution is a fact about the run and not a deviation, so this
        // workbook is a 0 and the row is pending in the README until an input earns the 1. The
        // array is asserted whole rather than by membership: W5002 is all there is.
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, CalibriWorkbook, report: true);

        run.ExitCode.ShouldBe(Warnings, output.Describe(run));

        JsonElement report = ReportOf(output, run);
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.Warnings.ToToken());

        WarningCodes(report).ShouldBe(
            [TextWarnings.MetricCompatibleSubstitution, LicenseWarnings.NoLicenceFound],
            "the workbook names Calibri and nothing else FS-06 §3 substitutes, and the run is "
            + "unlicensed. Ordered by code rather than as FS-09 §6 emits them: the presentation "
            + "order is that section's subject, not this ladder's.");

        FeatureStatuses(report).ShouldBeEmpty(
            "the whole features[] array, not just the absence of an `unsupported` entry: an "
            + "unsupported one would put this run at exit 2 (FS-09 §4 ranks it above `warnings`) "
            + "and an approximated one would earn the 1 beside the warnings, so an empty array is "
            + "what makes this row a statement about severity rather than about occurrences. It is "
            + "empty because FS-06 §3.1 grades Calibri's `metric-substitute` row `rendered` — the "
            + "substitute states Calibri's advances, so nothing on these two pages moved — and the "
            + "convert-mode filter then drops it (FS-09 §3). The substitution is still reported: "
            + "the W5002 above, and the fonts.substitutions[] row below.");

        report.GetProperty("fonts").GetProperty("substitutions").EnumerateArray()
            .Select(static row => (
                row.GetProperty("requested").GetString(),
                row.GetProperty("used").GetString(),
                row.GetProperty("reason").GetString()))
            .ShouldBe(
                [("Calibri", "Carlito", "metric-substitute")],
                "FS-06 §3.1 moves the grade and not the report: the pair that no longer has a "
                + "features[] entry still has this row, in convert mode and under no filter, and a "
                + "re-grade that quietly dropped it would be the silent substitution URS-ENG-FNT-01 "
                + "forbids.");

        run.Diagnostics.ShouldContain(
            TextWarnings.MetricCompatibleSubstitution,
            Case.Sensitive,
            "FS-10 §6 prints the report's warnings, and a 1 whose cause was never named on stderr "
            + "would leave a scripting user with a code and no sentence.");

        output.ShouldBeACompleteDocumentOf(
            2,
            report,
            "FS-10 §4's exit-1 row is `Output written`; the workbook's seven columns overflow A4 "
            + "portrait, so FS-03 §6.3 paginates it to two pages.");
    }

    [Fact]
    public void The_exit_2_row_returns_2_with_a_document_and_every_chart_id_unsupported()
    {
        // Row 2. FS-05 §12 records every F-CHT-* id `unsupported` for a package carrying chart
        // parts, and FS-09 §4 puts one such entry above every warning of any severity — so the
        // W9001 this run also carries changes nothing, which is the ordering half of the row. The
        // floor RE-1148 added is below this disjunct entirely: it is about which warnings reach
        // `warnings / 1`, and `unsupported` is a rung above that.
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, ChartsWorkbook, report: true);

        run.ExitCode.ShouldBe(UnsupportedContent, output.Describe(run));

        JsonElement report = ReportOf(output, run);
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.UnsupportedContent.ToToken());

        // A TABLE rather than "the whole registry at one status", because the registry no longer
        // has one status for this package. RE-1244 landed FS-05 §3.1's two clustered bar families,
        // so `xl/charts/chart2.xml` and `chart3.xml` are DRAWN: their constructs are `rendered`, and
        // FS-09 §6 keeps `rendered` entries out of a convert report — so the four ids no other chart
        // in this package carries leave no row at all. RE-1163's line family then drew `chart4` and
        // `chart7`'s line half and planned `chart5`'s stacked frame, which took three more:
        // `F-CHT-line`, `F-CHT-markers`, and `F-CHT-axis-category`, whose every carrier is now one of
        // the five planned charts. Everything still on §12's sentence keeps its row.
        //
        // The row this test is about is unmoved: exit 2 comes from the thirteen ids that still carry
        // an `unsupported` entry, and a family landing takes ids OFF that list one at a time without
        // ever emptying it while any M4 or M6 id remains.
        IReadOnlyList<string> registered =
            [.. Features.All.Where(static id => id.StartsWith("F-CHT-", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)];

        registered.ShouldNotBeEmpty(
            "an empty registry slice would satisfy the comparison below without measuring "
            + "anything. CliChartFlaggingTests owns the cardinal.");

        // The seven the bar and line families draw and nothing else in this package carries.
        IReadOnlyList<string> drawnOnly =
        [
            Features.F_CHT_BarClustered,
            Features.F_CHT_ColumnClustered,
            Features.F_CHT_AxisNumfmt,
            Features.F_CHT_Gridlines,
            Features.F_CHT_Line,
            Features.F_CHT_Markers,
            Features.F_CHT_AxisCategory,
        ];

        FeatureEntries(report)
            .Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .Select(static entry => entry.Id)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                [.. registered.Except(drawnOnly, StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                Case.Sensitive,
                "every id this package carries that no rendered chart accounts for");

        foreach (string id in drawnOnly)
        {
            FeatureEntries(report)
                .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
                .ShouldBeEmpty(
                    $"{id} is drawn by every chart in this package that carries it, so FS-09 §6 "
                    + "leaves it out of a convert report entirely.");
        }

        FeatureEntries(report)
            .Where(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .Select(static entry => entry.Status)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                [FeatureStatus.Approximated.ToToken(), FeatureStatus.Unsupported.ToToken()],
                Case.Sensitive,
                "the `approximated` is FS-05 §7's own: this package declares no theme, so the accent "
                + "cycle has no base and `F-CHT-series-colors` says so (FS-05 OPEN-32). Exit 2 is "
                + "the `unsupported` band's, which is a rung above it.");

        WarningCodes(report).ShouldContain(
            LicenseWarnings.NoLicenceFound,
            "the run is unlicensed like every other row here, and the exit code is 2 anyway: "
            + "FS-09 §4 ranks `unsupported-content` above `warnings`.");

        run.Diagnostics.ShouldContain(
            ChartWarnings.ChartNotRendered,
            Case.Sensitive,
            "FS-05 W4021 is the sentence a chart part NO FAMILY DRAWS earns, and exit 2 without it "
            + "would leave the user unable to tell which content was not rendered. Three of this "
            + "package's eight parts still earn it; the five the bar and line families plan do not, "
            + "which is what §12 means by being replaced construct by construct.");

        output.ShouldBeACompleteDocumentOf(
            4,
            report,
            "FS-10 §4's exit-2 row is `Output written` — the one stated exception is a "
            + "`--recalculate=strict-v1` refusal, which this row is not. Four pages, and the chart "
            + "frames are what make it four: FS-03 §4.2(e) puts an anchor rectangle in the "
            + "used-range union, and this workbook's eight `twoCellAnchor` frames span columns D "
            + "to AH, which §6.3 cuts into four column strips. Six of the eight frames still render "
            + "empty — their families are not implemented — and the two clustered bar charts now "
            + "draw, so what is under the rest is the five text cells and the blank remainder of "
            + "the extent the file asked for.");
    }

    [Fact]
    public void The_exit_3_row_returns_3_and_says_what_and_the_remedy()
    {
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, NonWorkbook);

        run.ExitCode.ShouldBe(
            InvalidInput,
            $"'{Fixture}/{NonWorkbook}' is not a workbook, so FS-09 §4 resolves 'invalid-input' and "
            + $"FS-10 §4 gives that exit {InvalidInput}. Got: {output.Describe(run)}");

        run.Diagnostics.ShouldContain(
            ParseWarnings.NotAZipArchive,
            Case.Sensitive,
            "FS-10 §4's exit-3 row requires the message to say exactly what is wrong, and what is "
            + "wrong is FS-01 §1.1's file identity — W1001. A blanket refusal would return the "
            + "same 3 for a reason that is not the file's.");

        run.Diagnostics.ShouldContain(
            ".xlsx",
            Case.Sensitive,
            "FS-10 §4's exit-3 row requires the remedy as well as the diagnosis.");
    }

    [Fact]
    public void The_exit_4_row_returns_4_under_the_memory_cap()
    {
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, CleanWorkbook, cap: OneByteCap);

        run.ExitCode.ShouldBe(
            ResourceLimit,
            "a one-byte cap is passed at the first governor checkpoint, so FS-09 §4 resolves "
            + "'resource-limit' — which outranks the 'warnings' the same bytes give without the "
            + $"cap. Got: {output.Describe(run)}");

        run.Diagnostics.ShouldContain(
            SecurityWarnings.MemoryCapExceeded,
            Case.Sensitive,
            "FS-10 §4's exit-4 row requires the message to name the limit, and W8110 is the "
            + "memory cap's code. Without this the row would pass on any exit 4 at all.");

        run.Diagnostics.ShouldContain(
            ResourceLimits.MaxMemoryFlag,
            Case.Sensitive,
            "FS-10 §4's exit-4 row requires the message to name the override env/flag too.");
    }

    [Fact]
    public void The_exit_4_row_leaves_no_output_and_no_partial_file()
    {
        using var output = new LadderOutput();

        _ = Convert(output, CleanWorkbook, cap: OneByteCap);

        File.Exists(output.Path).ShouldBeFalse(
            $"FS-10 §4's exit-4 row deletes partial outputs, and '{output.Path}' is still there.");

        File.Exists(PartialOutputScope.PartialPathFor(output.Path)).ShouldBeFalse(
            "FS-12 §10.3 promises no leftover rather than usually no leftover, so the "
            + $"'{PartialOutputScope.PartialSuffix}' sibling must be gone as well. The deletion "
            + "mechanics are pinned by PartialOutputScopeTests; this is the observable absence.");

        output.ShouldHoldNothing(
            "the same workbook writes a document without the cap, so this is the deletion claim "
            + "over an input that had something to delete — and the two names above are only two "
            + "names somebody thought to check.");
    }

    [Theory]
    [InlineData(NonWorkbook, null)]
    [InlineData(CleanWorkbook, OneByteCap)]
    [InlineData(CleanWorkbook, null)]
    [InlineData(CalibriWorkbook, null)]
    [InlineData(ChartsWorkbook, null)]
    public void No_row_puts_a_byte_on_standard_output_and_stderr_is_ASCII(string input, string? cap)
    {
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, input, cap);

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1 reserves stdout for document bytes under '-o -'. No row here uses it, and a "
            + "byte here corrupts a piped conversion.");

        byte[] outside = [.. run.StandardError.Where(static value => value > LastAscii).Distinct()];
        outside.ShouldBeEmpty(
            $"{outside.Length} non-ASCII byte value(s) on stderr: a published apphost encodes "
            + "redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux "
            + "(docs/DEVELOPMENT.md §6 row 5), so those read as mojibake on one of them.");
    }

    [Theory]
    [InlineData(NonWorkbook, null, InvalidInput, 0)]
    [InlineData(CleanWorkbook, OneMegabyteCap, ResourceLimit, 0)]
    [InlineData(CleanWorkbook, null, Warnings, 1)]
    [InlineData(CalibriWorkbook, null, Warnings, 2)]
    [InlineData(ChartsWorkbook, null, UnsupportedContent, 4)]
    public void The_process_exit_code_is_the_reports_own_result_exitCode(
        string input,
        string? cap,
        int expected,
        int pages)
    {
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        // In process, because the claim is about the report object and not about a stream: FS-09
        // §2's result.exitCode, FS-10 §4's process exit code and FS-09 §4's ladder are one value,
        // and a `--report` consumer reading a code the process did not return is the whole reason
        // that matters. The cap arrives on the command line rather than in the environment — see
        // the class remarks for why that is not a preference.
        ConvertOutcome outcome = Run(output, input, diagnostics, cap);

        outcome.ExitCode.ShouldBe(expected, diagnostics.ToString());
        outcome.Report.ShouldNotBeNull(
            "a run that reached a terminal condition produced a report — FS-12 §10.4 makes that "
            + "unconditional.");
        outcome.Report.Result.ExitCode.ShouldBe(
            outcome.ExitCode,
            "FS-09 §2's result.exitCode and the code the process returns are one value.");
        outcome.Report.PageCount.ShouldBe(
            pages,
            "FS-09 §2's pages.count is zero for a run that wrote no document and the document's own "
            + "page count for one that did — which is what makes exit <= 2 a promise a script can "
            + "act on (FS-10 §4).");
        outcome.Report.Input.FileName.ShouldBe(
            input,
            "FS-09 §2 omits input.fileName for stdin and for nothing else, so a file input carries "
            + "the name it was given.");
    }

    [Fact]
    public void An_unlicensed_run_carries_W9001_with_severity_warn_and_echoes_evaluation()
    {
        // FS-15 §12's half of the ladder, and the reason the exit-0 row cannot be reached literally
        // by an unlicensed run at all: W9001 is severity `warn`, which is exactly the severity
        // FS-09 §4's floor admits, so a watermarked conversion "exits 1 at best, never 0 —
        // deliberate, so pipelines notice they are unlicensed". The severity is load-bearing since
        // RE-1148 rather than incidental: at `info` this warning would stop gating, and FS-15's
        // whole point is that it must not. Asserted on the exit-3 row because
        // the claim is about the resolution rather than about the workbook, and that row reaches it
        // without converting anything.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ConvertOutcome outcome = Run(output, NonWorkbook, diagnostics);

        outcome.Report.ShouldNotBeNull();

        ReportWarning[] watermark =
        [
            .. outcome.Report.Warnings.Where(static warning => string.Equals(
                warning.Code,
                LicenseWarnings.NoLicenceFound,
                StringComparison.Ordinal)),
        ];

        watermark.Length.ShouldBe(
            1,
            "FS-15 §9 item 7 emits W9001 once per conversion, and FS-15 §5 step 1 emits it for a "
            + "run that found no licence at all — which every run in this suite is.");

        watermark[0].Severity.ShouldBe(
            WarningSeverity.Warn,
            "FS-15 §14 gives W9001 severity warn, and FS-15 §12 turns on its being one.");

        outcome.Report.Options[CanonicalOptions.LicenseModeKey]!.GetValue<string>().ShouldBe(
            LicenseModes.Evaluation,
            "FS-15 §12's echo is the outcome and nothing else about the licence (§11).");
    }

    [Fact]
    public void An_accepted_workbook_reaches_the_pipeline_and_takes_the_zero_page_fallback()
    {
        // Not a row of the table, and here because it is the one shape of accepted workbook the
        // table has no row for: `PARSE/workbook-sheets` is three empty worksheets plus a
        // chartsheet, a dialogsheet and a macro sheet, so LAYOUT paginates it to nothing and
        // FS-10 OPEN-19's documented fallback is what answers — exit 3, "no sheet has printable
        // content", and no document. The ladder's own rows all paginate to at least one page, so
        // without this the fallback would be reachable from this command and asserted nowhere.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ParsedCommandLine commandLine = Parse(output, CliTestPaths.FixtureInput(AcceptedWorkbook));

        ConvertOutcome outcome = ConvertCommand.Run(
            diagnostics,
            commandLine,
            Bind(commandLine),
            Unlicensed(),
            CliRun.Host);

        outcome.ExitCode.ShouldBe(InvalidInput, diagnostics.ToString());
        outcome.Report.ShouldNotBeNull(
            "the run reached ConversionEngine, and FS-12 §10.4 gives every such run a report — "
            + "success and terminal condition alike.");
        outcome.Report.Result.ExitCode.ShouldBe(outcome.ExitCode);

        diagnostics.ToString().ShouldContain(
            "no sheet has printable content",
            Case.Sensitive,
            "FS-10 OPEN-19's fallback names the cause. The interim 'not available in this build' "
            + "refusal this replaced said nothing about the workbook.");

        diagnostics.ToString().ShouldNotContain(
            "not available in this build",
            Case.Sensitive,
            "the acceptance-refusal branch is gone: an accepted workbook is converted, and what it "
            + "gets back is FS-09 §4's ladder applied to the run.");

        File.Exists(output.Path).ShouldBeFalse(
            "FS-10 §4's exit-3 row writes no output, and FS-12 §10.3 leaves no partial behind.");
    }

    [Fact]
    public void The_tables_state_column_says_which_rows_are_live_and_what_row_0_waits_on()
    {
        // The README's table is the fixture's public statement of which codes this build returns.
        // Held against the tree so the state and the reason cannot drift apart: the day a fifth row
        // is marked pending this reds, and the day someone marks row 0 live without RE-994 landing
        // it reds too.
        string readme = File.ReadAllText(ReadmePath, Encoding.UTF8);

        (readme.Split("**pending**", StringSplitOptions.None).Length - 1).ShouldBe(
            1,
            "four of the five codes are returned by the built binary today; only the literal 0 is "
            + "not, and it waits on a licence rather than on anything in this tree.");

        Dictionary<int, string> states = LadderStates(readme);
        int[] rows = [.. states.Keys.Order()];

        rows.ShouldBe(
            [0, 1, 2, 3, 4],
            "FS-10 §4 defines codes 0-5 and the README says why 5 is absent; a table missing one of "
            + "the other five would leave this test asserting over whichever rows survived.");

        foreach (int code in (int[])[Warnings, UnsupportedContent, InvalidInput, ResourceLimit])
        {
            states[code].ShouldBe(
                "live",
                $"exit {code} is driven end to end on the built binary by a test in this class.");
        }

        states[0].ShouldContain(
            "RE-994",
            Case.Sensitive,
            "the one pending row names the change that lands it, so a reader of this table can find "
            + "it rather than inferring that nothing is happening.");

        states[0].ShouldContain(
            "[W9001]",
            Case.Sensitive,
            "and it states the value the row IS asserted at, so 'pending' cannot be read as "
            + "'nothing is measured here' — The_exit_0_row_is_the_clean_run_one_W9001_short_of_"
            + "success is exactly that array.");
    }

    /// <summary>Spawns the binary on one row of the ladder.</summary>
    /// <param name="output">The destination directory's paths.</param>
    /// <param name="input">The fixture-local input file name.</param>
    /// <param name="cap">A <c>RENDLIO_MAX_MEMORY</c> value in bytes, or null to set none.</param>
    /// <param name="report">Whether to ask FS-10 §2's <c>--report</c> for the run's own verdict.</param>
    /// <returns>The run.</returns>
    private static BinaryRun Convert(
        LadderOutput output,
        string input,
        string? cap = null,
        bool report = false)
    {
        string[] destination = report
            ? [CliGrammar.ShortOutputOption, output.Path, CliGrammar.ReportOption, output.ReportPath]
            : [CliGrammar.ShortOutputOption, output.Path];

        return CliBinary.Spawn(
            ["sheets", CliGrammar.Convert, FixtureFile(input), .. destination],
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable] = cap,
            });
    }

    /// <summary>Drives the same row in process, through the command the binary calls.</summary>
    /// <param name="output">The destination directory's paths.</param>
    /// <param name="input">The fixture-local input file name.</param>
    /// <param name="diagnostics">Where FS-10 §1's human output goes.</param>
    /// <param name="cap">A <c>--max-memory</c> value in megabytes, or null to pass no flag.</param>
    /// <returns>The outcome.</returns>
    private static ConvertOutcome Run(
        LadderOutput output,
        string input,
        TextWriter diagnostics,
        string? cap = null)
    {
        ParsedCommandLine commandLine = Parse(output, FixtureFile(input), cap);

        return ConvertCommand.Run(
            diagnostics,
            commandLine,
            Bind(commandLine),
            Unlicensed(),
            CliRun.Host);
    }

    /// <summary>The same command line, parsed, for the in-process assertions.</summary>
    /// <param name="output">Where the run is told to write.</param>
    /// <param name="input">The absolute path of the input.</param>
    /// <param name="cap">A <c>--max-memory</c> value in megabytes, or null to pass no flag.</param>
    private static ParsedCommandLine Parse(LadderOutput output, string input, string? cap = null)
    {
        string[] argv = cap is null
            ? [input, CliGrammar.ShortOutputOption, output.Path]
            : [input, CliGrammar.ShortOutputOption, output.Path, ResourceLimits.MaxMemoryFlag, cap];

        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            argv,
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }

    /// <summary>
    /// The FS-10 §2 options a parsed ladder command line resolves to — the same reader
    /// <c>RendlioCli</c> runs before it calls <c>ConvertCommand.Run</c>, so these rows exercise the
    /// options a real invocation would carry rather than a hand-built default.
    /// </summary>
    /// <remarks>
    /// Also a free assertion that every ladder command line above carries values FS-10 §2 admits:
    /// a row that started refusing at the option table would otherwise reach
    /// <see cref="ConvertCommand.Run"/> as a defaulted <see cref="ConvertOptions"/> and look like
    /// the ladder still passing.
    /// </remarks>
    private static ConvertOptions Bind(ParsedCommandLine commandLine)
    {
        ConvertOptionsReader.TryRead(
            commandLine,
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeTrue(error?.Message);

        // FS-15 §12's derived mode, applied here because `RendlioCli.Convert` applies it there and
        // `ConvertOptionsReader` cannot: the value is not a function of argv. FS-10 §7.1 calls a
        // null in a completed conversion's report a defect and the pipeline refuses one as a host
        // fault, so a row that left it out would exercise that refusal instead of the ladder.
        return options! with { LicenseMode = LicenseModes.For(Unlicensed()) };
    }

    /// <summary>
    /// The FS-15 §5 outcome every ladder row runs under: nothing found, so evaluation mode and
    /// W9001 (§4 item 5, §5 step 1).
    /// </summary>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// Through the gate rather than hand-built, because it cannot be hand-built: FS-15 §5 step 9's
    /// outcomes have internal factories and <see cref="LicenseOutcome"/> is the verdict of an
    /// algorithm rather than a value a caller composes. <c>CliRun.Host</c>'s probe reads nothing —
    /// no <c>RENDLIO_LICENSE</c>, no working directory, no user profile — so this is the same
    /// outcome on every host, which is the whole reason that default is empty.
    /// </remarks>
    private static LicenseOutcome Unlicensed() => LicenseGate.Resolve(CliRun.Host, explicitPath: null);

    /// <summary>The report a converting row wrote, parsed and detached from its document.</summary>
    /// <param name="output">The destination the row was given.</param>
    /// <param name="run">The run, for the failure message.</param>
    /// <returns>The report.</returns>
    private static JsonElement ReportOf(LadderOutput output, BinaryRun run)
    {
        File.Exists(output.ReportPath).ShouldBeTrue(
            $"FS-12 §10.4 writes --report for every run that reached the engine. {output.Describe(run)}");

        // Cloned so the document can be disposed and the element still read, as
        // CliChartFlaggingTests does for the same reason.
        using var document = JsonDocument.Parse(File.ReadAllText(output.ReportPath, Encoding.UTF8));
        return document.RootElement.Clone();
    }

    /// <summary>Every <c>warnings[]</c> code the report carries, in ordinal order.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The codes, one per entry — duplicates included, because a code emitted twice is two facts.</returns>
    private static IReadOnlyList<string> WarningCodes(JsonElement report) =>
    [
        .. report.GetProperty("warnings").EnumerateArray()
            .Select(static warning => warning.GetProperty("code").GetString() ?? "")
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Every <c>features[]</c> id and status the report carries.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The entries.</returns>
    private static IReadOnlyList<(string Id, string Status)> FeatureEntries(JsonElement report) =>
    [
        .. report.GetProperty("features").EnumerateArray().Select(static feature => (
            feature.GetProperty("id").GetString() ?? "",
            feature.GetProperty("status").GetString() ?? "")),
    ];

    /// <summary>The distinct <c>features[]</c> statuses the report carries.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The status tokens.</returns>
    private static IReadOnlyList<string> FeatureStatuses(JsonElement report) =>
    [
        .. FeatureEntries(report).Select(static entry => entry.Status).Distinct(StringComparer.Ordinal),
    ];

    /// <summary>One row of <c>spec/excel-verdicts.json</c>, by the path it names.</summary>
    /// <param name="ledger">The parsed ledger.</param>
    /// <param name="path">The repo-relative workbook path.</param>
    /// <returns>The row.</returns>
    private static JsonElement LedgerRow(JsonElement ledger, string path) =>
        ledger.GetProperty("workbooks").EnumerateArray()
            .Where(row => string.Equals(row.GetProperty("path").GetString(), path, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"every committed workbook under spec/ owes exactly one ledger row (XLV030): {path}");

    /// <summary>
    /// The <c>state</c> cell of every exit-code row of the README's ladder table.
    /// </summary>
    /// <param name="readme">The README's text.</param>
    /// <returns>The cells, keyed by exit code.</returns>
    /// <remarks>
    /// Located by shape — a six-column row whose first cell is a bare integer — rather than by a
    /// line number or by counting <c>**pending**</c> alone, so the assertion is about the row a
    /// reader sees rather than about a substring that could sit anywhere in the document. The
    /// README's other table has three columns and no numeric first cell, so it cannot answer here.
    /// </remarks>
    private static Dictionary<int, string> LadderStates(string readme)
    {
        var states = new Dictionary<int, string>();

        foreach (string line in readme.Split('\n'))
        {
            string[] cells = line.Split('|');
            if (cells.Length == 7
                && int.TryParse(cells[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int code))
            {
                states[code] = cells[5].Trim();
            }
        }

        return states;
    }

    /// <summary>A file committed inside this fixture's directory.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The absolute path.</returns>
    private static string FixtureFile(string name) => Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Fixture.Replace('/', Path.DirectorySeparatorChar),
        name);

    /// <summary>The fixture README this suite holds the ladder table of.</summary>
    private static string ReadmePath { get; } = FixtureFile("README.md");

    /// <summary>
    /// A destination directory of one run's own, so that "no output and no partial file" is a
    /// statement about an empty directory rather than about two names somebody remembered to check.
    /// </summary>
    private sealed partial class LadderOutput : IDisposable
    {
        /// <summary>ISO 32000-1's first bytes, which FS-07 §7's <c>Pdf17</c> profile writes.</summary>
        private const string PdfHeader = "%PDF-";

        /// <summary>ISO 32000-1's last bytes.</summary>
        private const string PdfTrailer = "%%EOF\n";

        private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-ladder-").FullName;

        /// <summary>Where the run is told to write the document.</summary>
        internal string Path => System.IO.Path.Combine(_directory, "out.pdf");

        /// <summary>Where the run is told to write FS-09's report.</summary>
        internal string ReportPath => System.IO.Path.Combine(_directory, "report.json");

        /// <summary>A failure message naming the code and what the binary said.</summary>
        internal string Describe(BinaryRun run) =>
            $"exit {run.ExitCode}, stderr: {run.Diagnostics.Trim()}, "
            + $"directory: [{string.Join(", ", Directory.EnumerateFileSystemEntries(_directory).Select(System.IO.Path.GetFileName))}]";

        /// <summary>
        /// Asserts the run wrote a whole document of the stated page count, and that the report
        /// counted the same pages.
        /// </summary>
        /// <param name="pages">How many pages the workbook paginates to.</param>
        /// <param name="report">The report the same run wrote.</param>
        /// <param name="because">Why the row writes one, in the FS's own terms.</param>
        /// <remarks>
        /// The page count is read out of the document's own page tree rather than out of the
        /// report, and then the report is compared against it — FS-10 §4's scripting contract is
        /// that "the document exists and is complete <em>per the report</em>", which is a claim
        /// about two artefacts agreeing and cannot be made by reading either one alone. The header
        /// and the trailer are the emitter's own byte checks, the same pair
        /// <c>CliStdinStdoutFixtureTests</c> uses on a piped document; no PDF reader is added for
        /// this, because ADR-001 contains PdfSharp inside <c>Rendlio.Render.Pdf</c>.
        /// </remarks>
        internal void ShouldBeACompleteDocumentOf(int pages, JsonElement report, string because)
        {
            File.Exists(Path).ShouldBeTrue(because);
            File.Exists(PartialOutputScope.PartialPathFor(Path)).ShouldBeFalse(
                "FS-12 §10.1 renames the '.rendlio-partial' sibling onto the document when the run "
                + "commits, so a successful write leaves no trace of it.");

            byte[] bytes = File.ReadAllBytes(Path);
            bytes.Length.ShouldBeGreaterThan(1024, "a PDF this engine wrote is not a stub.");

            string text = Encoding.Latin1.GetString(bytes);
            text.ShouldStartWith(PdfHeader, Case.Sensitive);
            text.ShouldEndWith(PdfTrailer, Case.Sensitive);

            Match root = PageTree().Matches(text).ToList()
                .ShouldHaveSingleItem("a PdfSharp document has one page-tree root.");

            int.Parse(root.Groups[1].Value, CultureInfo.InvariantCulture).ShouldBe(pages, because);

            report.GetProperty("pages").GetProperty("count").GetInt32().ShouldBe(
                pages,
                "FS-09 §2's pages.count is what the document holds, and a report claiming more "
                + "pages than the file has is exactly what the scripting contract forbids.");
        }

        /// <summary>Asserts the run left the directory exactly as it found it.</summary>
        /// <param name="because">Why it must have, in the FS's own terms.</param>
        internal void ShouldHoldNothing(string because) =>
            Directory.EnumerateFileSystemEntries(_directory)
                .Select(System.IO.Path.GetFileName)
                .ShouldBeEmpty(because);

        /// <inheritdoc/>
        public void Dispose() => Directory.Delete(_directory, recursive: true);

        /// <summary>The page tree's root, as PdfSharp writes it: <c>/Type/Pages</c> then <c>/Count</c>.</summary>
        [GeneratedRegex(@"/Type\s*/Pages\b[^>]*?/Count\s+(\d+)")]
        private static partial Regex PageTree();
    }
}
