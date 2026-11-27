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
    public void Quiet_prints_every_error_because_the_cap_would_drop_the_one_thing_it_keeps()
    {
        // FS-10 OPEN-14 (a) states this normatively — the quiet form's error lines are UNCAPPED —
        // and the reason is in the ruling: the cap's tail ("+ N more …") is not itself an error, so
        // a capped quiet run would print one line past the promise BY dropping errors, which are
        // the one thing the flag was asked to keep.
        //
        // It takes MaxRows + 1 of them to see, and no other fixture in this suite has more than one
        // error-severity warning: with a single one the capped and uncapped forms emit the same two
        // lines, so the row above cannot tell them apart. The line COUNT alone cannot either — ten
        // rows plus a tail is also eleven lines — so this asserts the rows themselves and the
        // absence of the tail.
        CompatibilityReport built = ManyErrors().Build(Envelope());
        string[] lines = Lines(built, new SummaryContext { Verbosity = Quiet });

        built.Warnings.Count.ShouldBe(
            HumanSummary.MaxRows + 1,
            "the fixture only makes its point while it is one past the cap.");
        built.Warnings.ShouldAllBe(static warning => warning.Severity == WarningSeverity.Error);

        lines[..^1].ShouldBe(
        [
            .. built.Warnings.Select(warning =>
                $"  ! {warning.Code} [{Describe(warning.Location!)}] {warning.Message}"),
        ]);

        lines.ShouldAllBe(static line => !line.Contains("(see report)", StringComparison.Ordinal));
        lines[^1].ShouldStartWith("  exit ", Case.Sensitive);
    }

    [Fact]
    public void Quiet_outranks_verbose_when_a_command_line_carries_both()
    {
        // FS-10 §2 gives the two flags one row and states no rule for a command line carrying both,
        // which CliVerbosity records by keeping them as two booleans rather than one verbosity. The
        // renderer nonetheless has to do something, and what it does is quiet-wins. Pinned here so
        // the resolution is visible and a later ruling has one row to change rather than a branch to
        // discover — not because the FS states it.
        CompatibilityReport built = ManyErrors().Build(Envelope());

        var both = new CliVerbosity(Quiet: true, Verbose: true, LogJson: false, NoColor: false);

        Lines(built, new SummaryContext { Verbosity = both }).ShouldBe(
            Lines(built, new SummaryContext { Verbosity = Quiet }),
            "--quiet --verbose renders as --quiet today; FS-10 §2 states no rule for the pair.");
    }

    [Fact]
    public void The_warning_lines_come_out_in_the_reports_order_and_are_not_sorted_again()
    {
        // FS-09 §6 is "the engine's single ordering rule, not one module's" — warnings by severity
        // descending, then code ordinal — and this renderer walks the list it is handed. The fixture
        // is built so that the report's order is the only one that passes: it is recorded
        // info-first, and the info warning's code sorts BEFORE the error's, so both the recording
        // order and a re-sort by code would put W1011 on top.
        ReportBuilder report = Builder();
        report.Warn(ParseWarnings.ExternalLinksPresent, WarningSeverity.Info, []);
        report.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Error, [], ReportLocation.ForSheet("Alpha"));

        CompatibilityReport built = report.Build(Envelope());

        string.CompareOrdinal(ParseWarnings.ExternalLinksPresent, ParseWarnings.CommentsPresent)
            .ShouldBeLessThan(0, "the fixture needs the info warning's code to sort first.");
        built.Warnings.Select(static warning => warning.Code)
            .ShouldBe([ParseWarnings.CommentsPresent, ParseWarnings.ExternalLinksPresent]);

        Codes(Lines(built)).ShouldBe(
            [.. built.Warnings.Select(static warning => warning.Code)],
            "FS-09 §6 fixes the order and FS-10 §6 prints it; a second sort here would be a second "
            + "ordering rule.");
    }

    [Fact]
    public void The_findings_of_one_kind_come_out_in_the_reports_id_order()
    {
        // The same claim for the other list. FS-09 §6 sorts features by id, and the entries here are
        // recorded in reverse of it, so a renderer walking recording order would invert these lines.
        // Recorded with no detail, so each line carries its feature id and the three lines differ:
        // a detail would displace the id (Describe) and make three identical lines whose order no
        // assertion could read.
        ReportBuilder report = Builder();
        foreach (string id in ElevenFeatures[..3].Reverse())
        {
            report.Add(id, FeatureStatus.Unsupported, ReportLocation.ForSheet("Alpha"));
        }

        CompatibilityReport built = report.Build(Envelope());
        built.Features.Select(static entry => entry.Id).ShouldBe(ElevenFeatures[..3]);

        Lines(built)
            .Where(static line => line.StartsWith("  x ", StringComparison.Ordinal))
            .ShouldBe([.. ElevenFeatures[..3].Select(static id => $"  x 1 unsupported: {id} [Alpha]")]);
    }

    [Fact]
    public void The_block_is_the_same_bytes_under_a_hostile_culture()
    {
        // Four numbers reach this block — the page count, the per-entry counts, the elapsed
        // milliseconds and the exit code — and every one is formatted with the invariant culture. A
        // reader on a German host must not be told a workbook has "1.234 pages".
        //
        // A STANDING GUARD, stated as one rather than implied: `F0` and the default integer form
        // carry no group separator and these values are never negative, so no NumberFormatInfo
        // setting moves them TODAY. What it reds is the shape this class of bug ships in — a later
        // `ToString("N0")`, a dropped culture argument on a fractional value, a separator arriving
        // with a thousands-grouped count. Same technique and same reasoning as
        // MaxDigitWidthTests.A_measurement_is_the_same_under_a_hostile_culture.
        //
        // The page count is four digits deliberately: a three-digit one is grouped by nothing and
        // would make the assertion vacuous even against the mutation it is written for.
        CompatibilityReport built = Mixed().Build(Envelope(ReportMode.Convert, pageCount: 1234));
        var context = new SummaryContext { OutputPath = "out.pdf", ReportPath = "r.json" };

        string invariant = Summarize(built, context);

        InCommaDecimalCulture(() => Summarize(built, context)).ShouldBe(
            invariant,
            "the FS-10 §6 block moved with CultureInfo.CurrentCulture.");
        invariant.ShouldContain("(1234 pages,", Case.Sensitive);
    }

    [Fact]
    public void Rendering_one_report_twice_writes_the_same_bytes()
    {
        // FS-00 §3 R4 makes determinism a product feature, and this renderer reads a sealed report
        // and two constants. Cheap to assert and it is the property every byte-comparison above
        // silently assumes.
        CompatibilityReport built = Mixed().Build(Envelope());

        Summarize(built).ShouldBe(Summarize(built));
    }

    [Fact]
    public void Neither_flag_moves_the_exit_code_the_last_line_prints()
    {
        // FS-09 §4 settles this: the verdict is computed from the report, and these flags change
        // only what stderr shows a human (FS-10 §7.1 exclusion class 3). Severity does reach the
        // ladder — as §4's floor — which is exactly why this is asserted rather than assumed: a
        // summary that filtered the report by severity and then re-derived a verdict from what it
        // kept would now find a plausible-looking wrong answer, because the filter and the floor
        // read the same field for different purposes.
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
        new() { Verbosity = new CliVerbosity(Quiet: false, Verbose: true, LogJson: false, NoColor: false) };

    private static CliVerbosity Quiet { get; } = new(Quiet: true, Verbose: false, LogJson: false, NoColor: false);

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
    /// One past <see cref="HumanSummary.MaxRows"/> warnings, every one of them error-severity — the
    /// shape FS-10 OPEN-14 (a)'s "uncapped" ruling is about.
    /// </summary>
    /// <remarks>
    /// One code with distinct locations rather than distinct codes: <see cref="ReportBuilder.Warn"/>
    /// does not aggregate warnings, so eleven of one code are eleven entries, and FS-09 §6 then
    /// orders them by location within the (severity, code) tie.
    /// </remarks>
    private static ReportBuilder ManyErrors()
    {
        ReportBuilder report = Builder();
        for (int index = 0; index <= HumanSummary.MaxRows; index++)
        {
            report.Warn(
                ParseWarnings.CommentsPresent,
                WarningSeverity.Error,
                [],
                ReportLocation.ForSheet("Sheet" + index.ToString(CultureInfo.InvariantCulture)));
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

    /// <summary>The warning codes the block printed, in the order it printed them.</summary>
    /// <remarks>
    /// Read off the rendered lines rather than off the report, because the order of the LINES is
    /// what is under test. A warning line is <c>"  ! CODE …"</c>, and the marker is the ASCII
    /// form's, which is what an unmeasured console renders in.
    /// </remarks>
    private static string[] Codes(string[] lines) =>
    [
        .. lines
            .Where(static line => line.StartsWith("  ! ", StringComparison.Ordinal))
            .Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]),
    ];

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// </summary>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// A clone of the invariant culture and not <c>de-DE</c>: the repo builds with
    /// <c>InvariantGlobalization=true</c> (Directory.Build.props) and this project does not opt out,
    /// so the .NET 10 constructor refuses a named culture outright. A clone carrying a comma decimal
    /// separator, a dot group separator and a foreign negative sign is hostile in exactly the ways
    /// that matter here and needs no ICU data — the technique
    /// <c>Rendlio.Engine.Tests.OutputCultureInvarianceTests</c> and
    /// <c>Rendlio.Text.Tests.MaxDigitWidthTests</c> both use. Restored in a <c>finally</c>, because
    /// the culture is ambient to the execution context and would otherwise follow whichever test the
    /// runner started next on this thread.
    /// </remarks>
    private static string InCommaDecimalCulture(Func<string> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile the assertion becomes a no-op.
            0.063.ToString(CultureInfo.CurrentCulture).ShouldBe("0,063");
            1234.ToString("N0", CultureInfo.CurrentCulture).ShouldBe("1.234");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
