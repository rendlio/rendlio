using System.Globalization;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §6's one-screen stderr summary — the lines a completed <c>convert</c> or <c>diagnose</c>
/// prints after its run, and the whole of what a reader who never opens the JSON is told about it.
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
/// the tree reaches the branch that drops the eleventh and says how many it dropped, and nothing
/// else reaches <c>--verbose</c>'s branch that does not.
/// </para>
/// </remarks>
public sealed class HumanSummaryTests
{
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
            $"{EngineInfo.Name} 0.3.1 diagnose invoice.xlsx (2 sheets, 262 ms)");
    }

    [Fact]
    public void A_conversions_first_line_names_what_it_wrote_and_not_what_it_read()
    {
        // FS-10 §6's own example — `Rendlio Sheets 0.3.1 → invoice.pdf (7 pages, 262 ms)` — names
        // the PRODUCED document after the arrow, where FS-09 §2's example report for the same run
        // carries `input.fileName: invoice.xlsx`. The report cannot answer it, so the destination
        // arrives on SummaryContext beside the report path, which §6's last line already needed
        // for the same reason. This is the assertion the earlier form of this test deferred to
        // "whoever lands convert".
        string convert = Lines(
            Builder().Build(Envelope(ReportMode.Convert, pageCount: 7)),
            new SummaryContext { OutputPath = "invoice.pdf" })[0];

        convert.ShouldBe($"{EngineInfo.Name} 0.3.1 -> invoice.pdf (7 pages, 262 ms)");
        convert.ShouldNotContain("invoice.xlsx", Case.Sensitive);

        // Case-sensitive and with the comma, because the product name itself carries "Sheets": what
        // this excludes is the diagnose headline's count clause, not the word.
        convert.ShouldNotContain(" sheets,", Case.Sensitive);
    }

    [Fact]
    public void The_headline_reads_FS10_section_6_bytes_once_the_glyphs_are_section_6_own()
    {
        // The same line in the other glyph form is §6's example verbatim, and asserted against a
        // string read off §6 rather than retyped here — so a documentation edit to that block reds
        // this row instead of leaving the renderer describing a shape the FS no longer states.
        string headline = Lines(
            Builder().Build(Envelope(ReportMode.Convert, pageCount: 7)),
            new SummaryContext { OutputPath = "invoice.pdf", Glyphs = SummaryGlyphs.Unicode })[0];

        headline.ShouldBe($"{EngineInfo.Name} 0.3.1 → invoice.pdf (7 pages, 262 ms)");

        // The envelope above carries §6's own example values — 0.3.1, invoice.pdf, 7 pages, 262 ms
        // — so the rendered line is §6's example line, byte for byte, and this reads it back out of
        // the FS to say so.
        CliTestPaths.Fs10Section(6).ShouldContain(headline, Case.Sensitive);
    }

    [Fact]
    public void A_single_page_is_singular_because_one_pages_is_not_a_sentence()
    {
        // §6 prints one example and its count is 7, so it states no rule for one. English's is the
        // rule: §6's own bytes above one, and the singular where the template would otherwise read
        // "1 pages".
        Lines(
            Builder().Build(Envelope(ReportMode.Convert, pageCount: 1)),
            new SummaryContext { OutputPath = "one.pdf" })[0]
            .ShouldContain("(1 page, ", Case.Sensitive);
    }

    [Fact]
    public void An_input_with_no_file_name_reads_as_stdin_and_the_stream_output_as_stdout()
    {
        // FS-09 §2 makes `input.fileName` null for piped bytes, and FS-10 §2 makes `-o -` a stream
        // rather than a path. Neither may print as an empty gap or as a bare hyphen in the
        // headline, where a reader would take the hyphen for part of the next word.
        Lines(Builder().Build(Envelope(fileName: null)))[0]
            .ShouldContain(HumanSummary.StandardInput, Case.Sensitive);

        Lines(
            Builder().Build(Envelope(ReportMode.Convert, pageCount: 1)),
            new SummaryContext { OutputPath = CliGrammar.StreamToken })[0]
            .ShouldContain(HumanSummary.StandardOutput, Case.Sensitive);
    }

    [Fact]
    public void The_last_line_carries_the_exit_code_the_report_path_and_the_docs_link()
    {
        CompatibilityReport report = Builder().Build(Envelope());
        string exit = report.Result.ExitCode.ToString(CultureInfo.InvariantCulture);

        Lines(report, new SummaryContext { ReportPath = "report.json" })[^1].ShouldBe(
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
        string[] lines = Lines(TwoFindings().Build(Envelope()));

        // §6's `~` and `✘`, in the plain-ASCII form §6 admits as the fallback — the form a
        // redirected consumer on Windows actually receives (RE-281).
        lines.ShouldContain("  ~ 1 approximated: Overlapping ranges dropped. [Alpha!A1]");
        lines.ShouldContain("  x 1 unsupported: Chart sheets are not rendered at M1. [Chart]");
    }

    [Fact]
    public void The_same_findings_in_the_Unicode_form_carry_FS10_section_6_own_glyphs()
    {
        string[] lines = Lines(
            TwoFindings().Build(Envelope()),
            new SummaryContext { Glyphs = SummaryGlyphs.Unicode });

        lines.ShouldContain("  ~ 1 approximated: Overlapping ranges dropped. [Alpha!A1]");
        lines.ShouldContain("  ✘ 1 unsupported: Chart sheets are not rendered at M1. [Chart]");
        lines[^1].ShouldContain(" · docs: ", Case.Sensitive);
    }

    [Fact]
    public void Every_glyph_FS10_section_6_prints_is_one_the_Unicode_form_carries()
    {
        // These five are §6's own, so they are read off §6 rather than trusted to this file's
        // typing — and a glyph the FS drops reds here rather than surviving as a character nobody
        // chose. The form carries a sixth, `Rendered`, which §6 does NOT print; that direction is
        // asserted by The_rendered_marker_is_the_one_glyph_section_6_does_not_print.
        string section = CliTestPaths.Fs10Section(6);

        foreach (string glyph in new[]
        {
            SummaryGlyphs.Unicode.Arrow,
            SummaryGlyphs.Unicode.Approximated,
            SummaryGlyphs.Unicode.Unsupported,
            SummaryGlyphs.Unicode.Attention,
            SummaryGlyphs.Unicode.Separator,
        })
        {
            section.ShouldContain(glyph, Case.Sensitive, $"FS-10 §6 no longer prints '{glyph}'.");
        }
    }

    [Fact]
    public void The_ASCII_form_is_what_a_caller_that_has_not_measured_a_console_gets()
    {
        // §6 admits the fallback "when the console lacks Unicode", so an unmeasured console gets it
        // — the safe direction, because the fallback is legible everywhere and §6's glyphs are not.
        new SummaryContext().Glyphs.ShouldBe(SummaryGlyphs.Ascii);
        SummaryGlyphs.Ascii.IsUnicode.ShouldBeFalse();

        string summary = Summarize(TwoFindings().Build(Envelope()));
        summary.Where(static character => character > 0x7F).ShouldBeEmpty(
            "FS-10 §6's fallback is plain ASCII, and RE-281 measured what a byte above 0x7F does "
            + "to a redirected stderr out of a published apphost on Windows.");
    }

    [Fact]
    public void A_detail_is_cut_at_its_first_sentence_so_the_summary_stays_one_screen()
    {
        Lines(LongDetail().Build(Envelope()))
            .ShouldContain("  x 1 unsupported: The rule that fired. [Alpha]");
    }

    [Fact]
    public void Verbose_keeps_the_whole_detail_the_one_screen_form_cuts()
    {
        Lines(LongDetail().Build(Envelope()), Verbose).ShouldContain(
            "  x 1 unsupported: The rule that fired. A second sentence the report keeps and the "
            + "summary does not. [Alpha]");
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
    public void A_skipped_entry_is_never_listed_because_section_3_says_it_is_not_a_gap()
    {
        // FS-09 §3 defines `skipped` as "intentionally outside conversion semantics (not a fidelity
        // gap)", so it is neither one of §6's gaps nor something the file was found to contain and
        // handle. It is in the report beside the summary, which is where everything is.
        CompatibilityReport built = Statuses().Build(Envelope());

        foreach (SummaryContext context in new[] { new SummaryContext(), Verbose })
        {
            Summarize(built, context).ShouldNotContain("Macro sheets", Case.Sensitive);
        }
    }

    [Fact]
    public void A_diagnose_lists_its_rendered_entries_and_a_conversion_lists_none()
    {
        // FS-09 §3 records `rendered` "only in diagnose mode", and §3/ENG-12 make `diagnose`'s whole
        // purpose "what is in this file and how would it render" — so the mode that can carry them
        // is the mode that prints them. FS-10 §6 illustrates a conversion and states no diagnose
        // rule at all; OPEN-14 (d) carries the gap and this is the reading it records.
        string diagnose = Summarize(Statuses().Build(Envelope(ReportMode.Diagnose)));

        diagnose.ShouldContain(
            $"  ok 1 rendered: {Features.F_PARSE_Workbook}",
            Case.Sensitive,
            "a diagnose that lists only gaps answers half the question it was asked.");

        // The convert side is enforced by the mode and not by the report happening to carry none,
        // so §6's "no features-rendered line in convert mode" holds even against a stage that
        // recorded one in error — which is exactly what this report is.
        string convert = Summarize(
            Statuses().Build(Envelope(ReportMode.Convert, pageCount: 1)),
            new SummaryContext { OutputPath = "out.pdf" });

        convert.ShouldNotContain(Features.F_PARSE_Workbook, Case.Sensitive);
        convert.ShouldNotContain(" rendered:", Case.Sensitive);
    }

    [Fact]
    public void The_rendered_marker_is_the_one_glyph_section_6_does_not_print()
    {
        // Stated so the extension stays visible: §6 enumerates three line kinds and none is this
        // one, so `✓` is this repo's addition under OPEN-14 (d) rather than something read off the
        // FS — and the assertion above would otherwise quietly imply §6 had asked for it.
        CliTestPaths.Fs10Section(6).ShouldNotContain(SummaryGlyphs.Unicode.Rendered, Case.Sensitive);

        Summarize(Statuses().Build(Envelope()), new SummaryContext { Glyphs = SummaryGlyphs.Unicode })
            .ShouldContain($"  ✓ 1 rendered: {Features.F_PARSE_Workbook}", Case.Sensitive);
    }

    [Fact]
    public void Beyond_ten_findings_of_one_kind_the_rest_become_a_count()
    {
        string[] lines = Lines(ElevenApproximations().Build(Envelope()));

        Marked(lines, "  ~ ").ShouldBe(
            HumanSummary.MaxRows,
            "FS-09 §7 calls this one screen; a workbook with hundreds of findings must not scroll "
            + "the exit line off the top.");
        lines.ShouldContain("    + 1 more approximated finding(s) (see report)");
    }

    [Fact]
    public void Verbose_lifts_the_cap_that_makes_the_default_one_screen()
    {
        // FS-10 §2's row for the flag is "more detail on stderr", and the cap is exactly what the
        // one-screen form spends to stay one screen — so the flag that asks for more lifts it.
        string[] lines = Lines(ElevenApproximations().Build(Envelope()), Verbose);

        Marked(lines, "  ~ ").ShouldBe(ElevenFeatures.Length);
        lines.ShouldAllBe(static line => !line.Contains("(see report)", StringComparison.Ordinal));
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
    public void Verbose_prints_every_location_where_the_one_screen_form_prints_the_first()
    {
        // FS-10 OPEN-14 (b)'s ruling for what --verbose adds — the per-location detail the
        // one-screen form truncates. FS-09 §6 caps an entry at 20 locations and records that it
        // did, so the trailing ellipsis is the report's own LocationsTruncated flag rather than a
        // length comparison this file makes up.
        ReportBuilder report = Builder();
        for (int index = 0; index < 25; index++)
        {
            report.Add(
                Features.F_PARSE_MergedCells,
                FeatureStatus.Unsupported,
                ReportLocation.ForCell("Alpha", "A" + index.ToString(CultureInfo.InvariantCulture)),
                "Twenty-five of them.");
        }

        CompatibilityReport built = report.Build(Envelope());
        FeatureEntry entry = built.Features.Single();
        entry.LocationsTruncated.ShouldBeTrue("the fixture is written to reach FS-09 §6's cap.");

        string plain = Lines(built).Single(static line => line.StartsWith("  x ", StringComparison.Ordinal));
        string verbose = Lines(built, Verbose).Single(
            static line => line.StartsWith("  x ", StringComparison.Ordinal));

        plain.ShouldEndWith($"[{Located(entry, 0)}]");
        verbose.ShouldEndWith($"[{string.Join(", ", entry.Locations.Select(Describe))}, ...]");
        verbose.Length.ShouldBeGreaterThan(plain.Length);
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
    public void Quiet_leaves_the_error_warnings_and_the_exit_line_and_nothing_else()
    {
        // FS-10 §6: "--quiet suppresses all but errors", narrowed by §2's own row for the flag —
        // "--quiet still prints errors". The exit line stays because a run reduced to complete
        // silence would leave a script with nothing to log beside the code it read.
        CompatibilityReport built = Mixed().Build(Envelope());
        string[] lines = Lines(built, new SummaryContext { Verbosity = Quiet, ReportPath = "r.json" });

        ReportWarning fatal = built.Warnings.Single(
            static warning => warning.Severity == WarningSeverity.Error);

        lines.ShouldBe(
        [
            $"  ! {fatal.Code} [Alpha] {fatal.Message}",
            $"  exit {built.Result.ExitCode.ToString(CultureInfo.InvariantCulture)} "
                + $"| full report: r.json | docs: {HumanSummary.DocsLink}",
        ]);
    }

    [Fact]
    public void Quiet_drops_the_headline_the_findings_and_the_lesser_warnings()
    {
        string quiet = Summarize(Mixed().Build(Envelope()), new SummaryContext { Verbosity = Quiet });

        quiet.ShouldNotContain(EngineInfo.Name, Case.Sensitive, "the headline is not an error.");
        quiet.ShouldNotContain("Chart sheets", Case.Sensitive, "a finding is not an error.");
        quiet.ShouldNotContain("Carlito", Case.Sensitive, "a font substitution is not an error.");
        quiet.ShouldNotContain(
            ParseWarnings.ExternalLinksPresent,
            Case.Sensitive,
            "FS-09 §4 makes severity a presentation key, and an info warning is not an error.");
    }

    [Fact]
    public void Neither_flag_moves_the_exit_code_the_last_line_prints()
    {
        // FS-09 §4 settles this — severity "is not an input to this ladder" — and the flags are
        // presentation only (FS-10 §7.1 exclusion class 3). Asserted rather than assumed, because a
        // summary that filtered the report and then re-derived a verdict from what it kept would
        // report a different code for the same run.
        CompatibilityReport built = Mixed().Build(Envelope());
        string expected = $"  exit {built.Result.ExitCode.ToString(CultureInfo.InvariantCulture)} "
            + $"| docs: {HumanSummary.DocsLink}";

        foreach (SummaryContext context in new[]
        {
            new SummaryContext(),
            Verbose,
            new SummaryContext { Verbosity = Quiet },
        })
        {
            Lines(built, context)[^1].ShouldBe(expected);
        }
    }

    [Fact]
    public void The_summary_carries_no_ANSI_escape_so_NO_COLOR_has_nothing_to_suppress()
    {
        // FS-10 §7 lists NO_COLOR among the environment variables and §6 specifies no colour, so
        // the variable is accepted-and-inert at M1. Stated here rather than left unread: what makes
        // it inert is that this renderer emits no escape sequence at all, and that is a property a
        // later colouring change would have to break on purpose.
        foreach (SummaryContext context in new[]
        {
            new SummaryContext(),
            Verbose,
            new SummaryContext { Glyphs = SummaryGlyphs.Unicode },
        })
        {
            Summarize(Mixed().Build(Envelope()), context)
                .ShouldNotContain('\u001b', "an ANSI escape reached the FS-10 §6 summary.");
        }
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CompatibilityReport report = Builder().Build(Envelope());
        using var writer = new StringWriter();

        Should.Throw<ArgumentNullException>(() => HumanSummary.Write(null!, report, new SummaryContext()));
        Should.Throw<ArgumentNullException>(() => HumanSummary.Write(writer, null!, new SummaryContext()));
        Should.Throw<ArgumentNullException>(() => HumanSummary.Write(writer, report, null!));
    }

    private static SummaryContext Verbose { get; } =
        new() { Verbosity = new CliVerbosity(Quiet: false, Verbose: true, LogJson: false) };

    private static CliVerbosity Quiet { get; } = new(Quiet: true, Verbose: false, LogJson: false);

    private static ReportBuilder Builder() => HumanSummaryFixtures.Builder();

    /// <summary>One approximated finding and one unsupported one, both located and detailed.</summary>
    private static ReportBuilder TwoFindings() => HumanSummaryFixtures.TwoFindings();

    /// <summary>One entry of each of FS-09 §3's four statuses.</summary>
    private static ReportBuilder Statuses() => HumanSummaryFixtures.EveryStatus();

    /// <summary>One entry whose detail runs past its first sentence.</summary>
    private static ReportBuilder LongDetail()
    {
        ReportBuilder report = Builder();
        report.Add(
            Features.F_PARSE_MergedCells,
            FeatureStatus.Unsupported,
            ReportLocation.ForSheet("Alpha"),
            "The rule that fired. A second sentence the report keeps and the summary does not.");
        return report;
    }

    /// <summary>Eleven approximated findings — one past the cap.</summary>
    private static ReportBuilder ElevenApproximations()
    {
        ReportBuilder report = Builder();
        foreach (string id in ElevenFeatures)
        {
            report.Add(id, FeatureStatus.Approximated, ReportLocation.ForSheet("Alpha"), "Approximated.");
        }

        return report;
    }

    /// <summary>
    /// One of each thing the block prints, and one warning of each severity — the report
    /// <c>--quiet</c> has to reduce to a single line.
    /// </summary>
    private static ReportBuilder Mixed()
    {
        ReportBuilder report = TwoFindings();
        report.AddFontSubstitution(
            new FontSubstitution("Aptos Narrow", "Carlito", FontSubstitutionReason.MissingDefault));
        report.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Error, [], ReportLocation.ForSheet("Alpha"));
        report.Warn(ParseWarnings.ExternalLinksPresent, WarningSeverity.Info, []);
        return report;
    }

    /// <summary>An envelope with fixed values, so the lines below are exact rather than matched.</summary>
    private static ReportEnvelope Envelope(
        ReportMode mode = ReportMode.Diagnose,
        int pageCount = 0,
        string? fileName = "invoice.xlsx") =>
        HumanSummaryFixtures.Envelope(mode, pageCount, fileName);

    private static string Summarize(CompatibilityReport report, SummaryContext? context = null)
    {
        using var diagnostics = new StringWriter();
        HumanSummary.Write(diagnostics, report, context ?? new SummaryContext());

        // Normalised because StringWriter uses the host's line ending and these assertions are read
        // on both platforms this repo gates on — the same reason CliRun does it.
        return diagnostics.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string[] Lines(CompatibilityReport report, SummaryContext? context = null) =>
        Summarize(report, context).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static string Describe(ReportLocation location) =>
        TextWarnings.DescribeLocation(location);

    private static string Located(FeatureEntry entry, int index) => Describe(entry.Locations[index]);

    private static int Marked(string[] lines, string prefix) =>
        lines.Count(line => line.StartsWith(prefix, StringComparison.Ordinal));
}
