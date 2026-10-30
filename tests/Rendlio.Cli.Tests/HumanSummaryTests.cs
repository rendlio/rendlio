using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §6's one-screen stderr summary — the lines a completed <c>diagnose</c> prints after its
/// run, and the whole of what a reader who never opens the JSON is told about it.
/// </summary>
/// <remarks>
/// <para>
/// Built through <see cref="ReportBuilder"/> rather than by constructing a report, because the
/// shapes worth asserting on are the ones an engine can actually produce: the FS-09 §6 orderings,
/// the aggregation by (id, status) and the font de-duplication all belong to the builder, and a
/// hand-made report would let this file pin a summary of something no run emits.
/// </para>
/// <para>
/// The <see cref="HumanSummary.MaxRows"/> cap is why this file exists. No fixture in the suite
/// carries eleven findings of one kind — <c>PARSE/cli-diagnose</c> has two — so nothing else in
/// the tree reaches the branch that drops the eleventh and says how many it dropped.
/// </para>
/// </remarks>
public sealed class HumanSummaryTests
{
    private const string Sha256 =
        "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    /// <summary>
    /// Eleven registered ids — one more than the cap, so exactly one finding has to be dropped.
    /// </summary>
    /// <remarks>
    /// Distinct ids rather than repeated occurrences of one: <see cref="ReportBuilder.Add"/>
    /// aggregates by (id, status), so eleven occurrences of one feature are one entry and would
    /// not reach the cap at all.
    /// </remarks>
    private static readonly string[] ElevenFeatures =
    [
        Features.F_PARSE_ApiLoad,
        Features.F_PARSE_CellValues,
        Features.F_PARSE_Container,
        Features.F_PARSE_DataValidation,
        Features.F_PARSE_DateSystems,
        Features.F_PARSE_DefinedNames,
        Features.F_PARSE_EmbeddedObjects,
        Features.F_PARSE_Hyperlinks,
        Features.F_PARSE_InlineStrings,
        Features.F_PARSE_Macros,
        Features.F_PARSE_MergedCells,
    ];

    [Fact]
    public void The_first_line_of_a_diagnose_names_the_build_the_input_and_the_sheet_count()
    {
        ReportBuilder report = Builder();
        report.AddSheet(new SheetEntry("Alpha", 0, true));
        report.AddSheet(new SheetEntry("Beta", 1, false));

        Lines(report.Build(Envelope()))[0].ShouldBe(
            $"{EngineInfo.Name} 0.3.1 diagnose invoice.xlsx (2 sheet(s), 262 ms)");
    }

    [Fact]
    public void A_conversions_first_line_counts_pages_where_a_diagnoses_counts_sheets()
    {
        // FS-10 §6's own example line is a conversion's, and two of its components do not exist for
        // a diagnose: it writes no document and paginates nothing. Asserted as the difference
        // between the two modes rather than as §6's exact bytes, because §6 shows the *produced*
        // document after the arrow and a summary may read nothing but the report (FS-09 §7, "both
        // derive purely from this JSON — no side channels"), which carries no output path at all.
        // Nothing reaches this branch today; whoever lands `convert` owns settling it.
        string convert = Lines(Builder().Build(Envelope(ReportMode.Convert, pageCount: 7)))[0];

        convert.ShouldContain("(7 page(s), 262 ms)");
        convert.ShouldNotContain("sheet(s)");
        convert.ShouldStartWith($"{EngineInfo.Name} 0.3.1 -> ");
    }

    [Fact]
    public void An_input_with_no_file_name_reads_as_stdin()
    {
        // FS-09 §2 makes `input.fileName` null for piped bytes. `diagnose` refuses stdin in this
        // build, but the summary is a public renderer of any report and a null there must not
        // print as an empty gap in the headline.
        Lines(Builder().Build(Envelope(fileName: null)))[0].ShouldContain("<stdin>");
    }

    [Fact]
    public void The_last_line_carries_the_exit_code_the_report_path_and_the_docs_link()
    {
        CompatibilityReport report = Builder().Build(Envelope());
        string exit = report.Result.ExitCode.ToString(CultureInfo.InvariantCulture);

        Lines(report, "report.json")[^1].ShouldBe(
            $"  exit {exit} | full report: report.json | docs: {HumanSummary.DocsLink}");

        Lines(report)[^1].ShouldBe(
            $"  exit {exit} | docs: {HumanSummary.DocsLink}",
            "with no --report there is no file to name, and the clause goes with it.");
    }

    [Fact]
    public void FS10_section_6_names_the_docs_link_the_last_line_prints()
    {
        // The one string on that line this repo invented rather than derived; read off §6 so a
        // documentation move reds here rather than sending users to a dead page.
        CliTestPaths.Fs10Section(6).ShouldContain(HumanSummary.DocsLink, Case.Sensitive);
    }

    [Fact]
    public void An_approximation_and_an_unsupported_finding_are_marked_counted_and_located()
    {
        ReportBuilder report = Builder();
        report.Add(
            Features.F_PARSE_MergedCells,
            FeatureStatus.Approximated,
            ReportLocation.ForCell("Alpha", "A1"),
            "Overlapping ranges dropped. The rest render.");
        report.Add(
            Features.F_LAY_Chartsheet,
            FeatureStatus.Unsupported,
            ReportLocation.ForSheet("Chart"),
            "Chart sheets are not rendered at M1.");

        string[] lines = Lines(report.Build(Envelope()));

        // §6's `~` and `✘`, in the plain-ASCII form §6 admits as the fallback — the only form this
        // build prints, because a published apphost writes stderr in the console's OEM code page on
        // Windows and UTF-8 on Linux.
        lines.ShouldContain("  ~ 1 approximated: Overlapping ranges dropped. [Alpha!A1]");
        lines.ShouldContain("  x 1 unsupported: Chart sheets are not rendered at M1. [Chart]");
    }

    [Fact]
    public void A_detail_is_cut_at_its_first_sentence_so_the_summary_stays_one_screen()
    {
        ReportBuilder report = Builder();
        report.Add(
            Features.F_PARSE_MergedCells,
            FeatureStatus.Unsupported,
            ReportLocation.ForSheet("Alpha"),
            "The rule that fired. A second sentence the report keeps and the summary does not.");

        Lines(report.Build(Envelope()))
            .ShouldContain("  x 1 unsupported: The rule that fired. [Alpha]");
    }

    [Fact]
    public void An_entry_carrying_no_detail_falls_back_to_its_feature_id()
    {
        // FS-09 §2 lets an entry carry no detail, and the id is then the only thing left to name
        // the finding — an empty `unsupported:` would say a thing was wrong and not which.
        ReportBuilder report = Builder();
        report.Add(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported, ReportLocation.ForSheet("Chart"));

        Lines(report.Build(Envelope()))
            .ShouldContain($"  x 1 unsupported: {Features.F_LAY_Chartsheet} [Chart]");
    }

    [Fact]
    public void Rendered_and_skipped_entries_are_not_listed_because_section_6_lists_gaps()
    {
        // A diagnose report carries `rendered` entries (FS-09 §3) and defines `skipped` as
        // "intentionally outside conversion semantics (not a fidelity gap)" in the same section.
        // §6 summarises the gaps, so neither reaches stderr — both are in the report beside it.
        ReportBuilder report = Builder();
        report.Add(
            Features.F_PARSE_Workbook,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, "xl/workbook.xml"));
        report.Add(
            Features.F_PARSE_Macros,
            FeatureStatus.Skipped,
            ReportLocation.ForSheet("Macro4"),
            "Macro sheets are not part of a conversion.");

        string summary = Summarize(report.Build(Envelope()));

        summary.ShouldNotContain(Features.F_PARSE_Workbook, Case.Sensitive);
        summary.ShouldNotContain("Macro sheets", Case.Sensitive);
    }

    [Fact]
    public void Beyond_ten_findings_of_one_kind_the_rest_become_a_count()
    {
        ReportBuilder report = Builder();
        foreach (string id in ElevenFeatures)
        {
            report.Add(id, FeatureStatus.Approximated, ReportLocation.ForSheet("Alpha"), "Approximated.");
        }

        string[] lines = Lines(report.Build(Envelope()));

        Marked(lines, "  ~ ").ShouldBe(
            HumanSummary.MaxRows,
            "FS-09 §7 calls this one screen; a workbook with hundreds of findings must not scroll "
            + "the exit line off the top.");
        lines.ShouldContain("    + 1 more approximated finding(s) (see report)");
    }

    [Fact]
    public void Exactly_ten_findings_are_all_listed_and_nothing_is_said_to_be_dropped()
    {
        // The boundary the cap is written at: ten is the last count that fits, so a tail here would
        // be claiming a finding was dropped that was not.
        ReportBuilder report = Builder();
        foreach (string id in ElevenFeatures[..HumanSummary.MaxRows])
        {
            report.Add(id, FeatureStatus.Unsupported, ReportLocation.ForSheet("Alpha"), "Unsupported.");
        }

        string[] lines = Lines(report.Build(Envelope()));

        Marked(lines, "  x ").ShouldBe(HumanSummary.MaxRows);
        lines.ShouldAllBe(static line => !line.Contains("(see report)", StringComparison.Ordinal));
    }

    [Fact]
    public void Beyond_ten_font_substitutions_the_rest_become_a_count()
    {
        ReportBuilder report = Builder();
        for (int index = 0; index <= HumanSummary.MaxRows; index++)
        {
            report.AddFontSubstitution(new FontSubstitution(
                "Requested" + index.ToString(CultureInfo.InvariantCulture),
                "Carlito",
                FontSubstitutionReason.MetricSubstitute));
        }

        string[] lines = Lines(report.Build(Envelope()));

        Marked(lines, "  ! fonts: ").ShouldBe(HumanSummary.MaxRows);
        lines.ShouldContain("    + 1 more font substitution(s) (see report)");
        lines.ShouldContain(
            $"  ! fonts: 'Requested0' -> 'Carlito' ({FontSubstitutionReason.MetricSubstitute.ToToken()})");
    }

    [Fact]
    public void Beyond_ten_warnings_the_rest_become_a_count()
    {
        ReportBuilder report = Builder();
        for (int index = 0; index <= HumanSummary.MaxRows; index++)
        {
            report.Warn(
                ParseWarnings.CommentsPresent,
                WarningSeverity.Warn,
                [],
                ReportLocation.ForSheet("Sheet" + index.ToString(CultureInfo.InvariantCulture)));
        }

        string[] lines = Lines(report.Build(Envelope()));

        Marked(lines, $"  ! {ParseWarnings.CommentsPresent} ").ShouldBe(HumanSummary.MaxRows);
        lines.ShouldContain("    + 1 more warning(s) (see report)");
    }

    [Fact]
    public void A_warning_carries_its_location_as_a_prefix_and_a_workbook_wide_one_does_not()
    {
        ReportBuilder report = Builder();
        report.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Warn, [], ReportLocation.ForSheet("Alpha"));
        report.Warn(ParseWarnings.ExternalLinksPresent, WarningSeverity.Info, []);

        CompatibilityReport built = report.Build(Envelope());
        string[] lines = Lines(built);

        // The messages are read back off the report rather than retyped: FS-09 §6 puts the wording
        // in the code table and never at the call site, so this pins the summary's shape and not
        // one module's prose.
        ReportWarning located = built.Warnings.Single(static warning => warning.Location is not null);
        ReportWarning wide = built.Warnings.Single(static warning => warning.Location is null);

        lines.ShouldContain($"  ! {located.Code} [Alpha] {located.Message}");
        lines.ShouldContain($"  ! {wide.Code} {wide.Message}");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CompatibilityReport report = Builder().Build(Envelope());
        using var writer = new StringWriter();

        Should.Throw<ArgumentNullException>(() => HumanSummary.Write(null!, report, null));
        Should.Throw<ArgumentNullException>(() => HumanSummary.Write(writer, null!, null));
    }

    private static ReportBuilder Builder() => new(ParseWarnings.Messages);

    /// <summary>An envelope with fixed values, so the lines below are exact rather than matched.</summary>
    private static ReportEnvelope Envelope(
        ReportMode mode = ReportMode.Diagnose,
        int pageCount = 0,
        string? fileName = "invoice.xlsx") => new(
        new EngineInfo("0.3.1", "2026-10-02"),
        new InputInfo(Sha256, 183422, fileName),
        new JsonObject(),
        mode,
        pageCount,
        FormulaReport.None,
        new Timings(262, 0, 0, 262));

    private static string Summarize(CompatibilityReport report, string? reportPath = null)
    {
        using var diagnostics = new StringWriter();
        HumanSummary.Write(diagnostics, report, reportPath);

        // Normalised because StringWriter uses the host's line ending and these assertions are read
        // on both platforms this repo gates on — the same reason CliRun does it.
        return diagnostics.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string[] Lines(CompatibilityReport report, string? reportPath = null) =>
        Summarize(report, reportPath).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static int Marked(string[] lines, string prefix) =>
        lines.Count(line => line.StartsWith(prefix, StringComparison.Ordinal));
}
