using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// How a run narrates itself on stderr: FS-10 §6's summary block, FS-10 §2's three presentation
/// flags, and the NDJSON stream <c>--log-json</c> replaces the block with.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="HumanSummaryTests"/> pins what each line of the block says, from a report built in
/// process. This file is the other half — that a real invocation prints one, once, on the right
/// stream, and that each flag changes what reaches that stream and nothing else.
/// </para>
/// <para>
/// The <c>--log-json</c> rows assert the property §2's row actually promises: the whole of stderr is
/// "NDJSON events", so <b>every</b> line has to parse, including the ones a refusal writes as prose.
/// Asserting only that the summary's replacement parses would pass a build that put a usage error
/// in the middle of a stream the playground worker reads a record at a time.
/// </para>
/// </remarks>
public sealed class CliNarrationTests
{
    /// <summary>FS-10 §4 row 1 — output written, and the report has warnings.</summary>
    private const int Warnings = 1;

    /// <summary>The FS-10 §4 exit-3 row's input: bytes that are not a workbook.</summary>
    private static string NotAWorkbook { get; } = CliTestPaths.FixtureInput("PARSE/cli-exitcodes-ladder");

    /// <summary>A workbook the engine reads, whose diagnose reaches FS-10 §4's exit 2.</summary>
    private static string Workbook { get; } = CliTestPaths.FixtureInput("PARSE/cli-diagnose");

    /// <summary>
    /// A workbook that <em>converts</em>, and the one with the most for FS-10 §6 to say: four
    /// pages, a font FS-06 §3 substitutes (W5002), a paper code FS-03 §5.1 does not tabulate
    /// (W3001). Borrowed from <c>PNG/cli-pages</c>, which is this suite's
    /// norm — <c>PARSE/cli-diagnose</c>'s workbook is borrowed above for the same reason, and this
    /// row reads no cell of either.
    /// </summary>
    private static string Rendering { get; } = CliTestPaths.FixtureInput("PNG/cli-pages");

    [Fact]
    public void A_convert_ends_with_one_FS10_section_6_summary_block()
    {
        using ScratchOutput scratch = Scratch();
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path);

        string[] lines = Lines(run);

        // Once: FS-10 §6 gives a run one summary, and the last line is the one carrying the verdict.
        Headlines(lines).ShouldBe(1, $"stderr was:\n{run.Diagnostics}");
        lines[^1].ShouldStartWith("  exit ", Case.Sensitive);
        lines[^1].ShouldEndWith($"docs: {HumanSummary.DocsLink}");
    }

    [Fact]
    public void A_successful_convert_names_what_it_wrote_and_lists_its_findings()
    {
        // FS-10 §6's block for the run its own example is written about — "a produced document
        // after the arrow", a page count, the findings, and the verdict on the last line. Nothing
        // asserted this shape end to end before RE-992, because before it no invocation of this
        // binary produced a document for the block to describe: every §6 row here drove a refusal,
        // where the arrow's operand is a path nothing was written to and the page count is zero.
        using var output = new DocumentOutput("rendlio-narration-");
        var run = CliRun.Of("sheets", "convert", Rendering, "-o", output.Path, "--deterministic");

        run.ExitCode.ShouldBe(
            Warnings,
            $"the workbook requests Calibri and the run is unlicensed. Got: {run.Diagnostics}");
        output.ShouldBeADocument();

        string[] lines = Lines(run);
        Headlines(lines).ShouldBe(1, $"stderr was:\n{run.Diagnostics}");

        // The arrow's operand is what the run WROTE and not what it read — §6's own example names
        // `invoice.pdf` where the report's `input.fileName` is `invoice.xlsx`, and only a run that
        // writes something can tell the two apart.
        lines[0].ShouldStartWith($"{EngineInfo.Name} ", Case.Sensitive);
        lines[0].ShouldContain(output.Path, Case.Sensitive);
        lines[0].ShouldContain("(4 pages,", Case.Sensitive);
        lines[0].ShouldNotContain(
            "input.xlsx",
            Case.Sensitive,
            "the input's name is §6's fallback for a run with no destination, not its operand.");

        // The findings, in the report's own FS-09 §6 order and each in §6's own shape. Named
        // rather than counted: a run that lost its font substitution would still have "some"
        // lines, and §6 gives the three kinds three different markers.
        run.Diagnostics.ShouldContain("approximated:", Case.Sensitive);
        run.Diagnostics.ShouldContain("fonts: 'Calibri'", Case.Sensitive);
        run.Diagnostics.ShouldContain("W3001", Case.Sensitive);
        run.Diagnostics.ShouldContain("W5002", Case.Sensitive);
        run.Diagnostics.ShouldContain("W9001", Case.Sensitive);

        // And the last line is the verdict, which is the one line --quiet also keeps.
        lines[^1].ShouldStartWith($"  exit {Warnings.ToString(CultureInfo.InvariantCulture)} ", Case.Sensitive);
        lines[^1].ShouldEndWith($"docs: {HumanSummary.DocsLink}");
    }

    [Fact]
    public void A_diagnose_ends_with_one_too_so_both_modes_narrate_the_same_way()
    {
        var run = CliRun.Of("sheets", "diagnose", Workbook);

        string[] lines = Lines(run);

        Headlines(lines).ShouldBe(1, $"stderr was:\n{run.Diagnostics}");
        lines[0].ShouldContain(" diagnose ", Case.Sensitive);
        lines[^1].ShouldStartWith("  exit ", Case.Sensitive);
    }

    [Fact]
    public void Quiet_leaves_the_errors_and_the_verdict_and_drops_the_headline()
    {
        using ScratchOutput scratch = Scratch();
        var loud = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path);
        var quiet = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--quiet");

        // FS-10 §2's row: "--quiet still prints errors". The engine's own refusal is the error, and
        // it survives — what goes is §6's block above the verdict.
        quiet.Diagnostics.ShouldContain(ParseWarnings.NotAZipArchive, Case.Sensitive);
        Headlines(Lines(quiet)).ShouldBe(0, $"stderr was:\n{quiet.Diagnostics}");
        Lines(quiet)[^1].ShouldStartWith("  exit ", Case.Sensitive);

        quiet.Diagnostics.Length.ShouldBeLessThan(
            loud.Diagnostics.Length,
            "--quiet that printed as much as the default is not suppressing anything.");
    }

    [Fact]
    public void Neither_presentation_flag_moves_the_exit_code()
    {
        // FS-10 §7.1 exclusion class 3 is the ruling: how a run narrates itself cannot change what
        // it produced. Asserted end to end because the block and the verdict are rendered together.
        using ScratchOutput scratch = Scratch();

        int plain = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path).ExitCode;

        foreach (string flag in new[] { "--quiet", "--verbose", "--log-json" })
        {
            CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, flag)
                .ExitCode
                .ShouldBe(plain, $"'{flag}' moved the FS-09 §4 verdict.");
        }
    }

    [Fact]
    public void Verbose_says_at_least_as_much_as_the_default_and_still_ends_with_the_verdict()
    {
        using ScratchOutput scratch = Scratch();
        var plain = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path);
        var verbose = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--verbose");

        verbose.Diagnostics.Length.ShouldBeGreaterThanOrEqualTo(plain.Diagnostics.Length);
        Headlines(Lines(verbose)).ShouldBe(1);
        Lines(verbose)[^1].ShouldStartWith("  exit ", Case.Sensitive);
    }

    [Fact]
    public void Log_json_makes_every_line_of_stderr_one_JSON_object()
    {
        using ScratchOutput scratch = Scratch();
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--log-json");

        JsonObject[] events = Events(run);

        events.ShouldNotBeEmpty();
        foreach (JsonObject record in events)
        {
            record[NdjsonLog.EventKey].ShouldNotBeNull("every event names its kind first.");
        }

        // No interleaved human text: every line parsed above, so the only way prose reached the
        // stream is inside a message event's own string.
        run.Diagnostics.ShouldNotContain(
            $"docs: {HumanSummary.DocsLink}",
            Case.Sensitive,
            "the FS-10 §6 block is replaced by the terminal result event, not printed beside it.");
    }

    [Fact]
    public void The_event_stream_opens_with_start_and_closes_with_result()
    {
        using ScratchOutput scratch = Scratch();
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--log-json");

        JsonObject[] events = Events(run);

        Kind(events[0]).ShouldBe(NdjsonLog.StartEvent);
        events[0]["engine"]!.GetValue<string>().ShouldBe(EngineInfo.Name);
        events[0]["command"]!.GetValue<string>().ShouldBe(CliGrammar.Convert);

        JsonObject last = events[^1];
        Kind(last).ShouldBe(NdjsonLog.ResultEvent);
        last["exitCode"]!.GetValue<int>().ShouldBe(run.ExitCode);
        last["mode"]!.GetValue<string>().ShouldBe(ReportMode.Convert.ToToken());
        last["output"]!.GetValue<string>().ShouldBe(scratch.Path);
    }

    [Fact]
    public void The_result_event_of_a_run_that_wrote_a_document_carries_its_pages_and_its_path()
    {
        // Every other --log-json row in this file drives a refusal, so every one of them reads
        // `pages` as 0 and `output` as a path nothing was written to: a build that dropped the key,
        // hard-coded a zero, or named the INPUT after the arrow would satisfy all of them. That was
        // free before RE-992 and is not now — this binary writes documents, and the playground
        // worker reads this event to learn how many pages it got.
        //
        // The count is the REPORT's own `pages.count` carried through unchanged (FS-10 OPEN-13
        // names five kinds and this front adds nothing to them), so it is asserted against the
        // number the fixture's own README fixes for this workbook rather than against a re-read of
        // the document.
        using var output = new DocumentOutput("rendlio-narration-");
        var run = CliRun.Of(
            "sheets", "convert", Rendering, "-o", output.Path, "--deterministic", "--log-json");

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();

        JsonObject last = Events(run)[^1];
        Kind(last).ShouldBe(NdjsonLog.ResultEvent);
        last["exitCode"]!.GetValue<int>().ShouldBe(run.ExitCode);
        last["status"]!.GetValue<string>().ShouldBe(ReportStatus.Warnings.ToToken());
        last["pages"]!.GetValue<int>().ShouldBe(
            4,
            "PNG/cli-pages' four sheets each carry their own pageSetup, so the document has four "
            + "pages — and `pages` is the report's count of them rather than of anything the CLI "
            + "recomputed.");
        last["output"]!.GetValue<string>().ShouldBe(
            output.Path,
            "FS-10 OPEN-13 puts the `-o` token here verbatim, and for this run that token names a "
            + "file that exists.");
        last.ContainsKey("report").ShouldBeFalse(
            "no --report was passed, and OPEN-13 drops a clause it cannot fill rather than writing "
            + "it null.");
    }

    [Fact]
    public void The_event_stream_carries_the_runs_warnings()
    {
        using ScratchOutput scratch = Scratch();
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--log-json");

        string[] codes =
        [
            .. Events(run)
                .Where(static record => Kind(record) == NdjsonLog.WarningEvent)
                .Select(static record => record["code"]!.GetValue<string>()),
        ];

        codes.ShouldContain(
            ParseWarnings.NotAZipArchive,
            "the worker reads this stream instead of the summary, so a warning the block would have "
            + "shown has to be an event.");
    }

    [Fact]
    public void A_usage_error_under_log_json_is_still_NDJSON()
    {
        // The row --log-json exists for: the playground worker always passes it, and a mistyped
        // flag must not put a usage block into the stream it is parsing. Read off argv rather than
        // off the parse, because the parse is what failed.
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", "out.pdf", "--nope", "--log-json");

        run.ExitCode.ShouldBe(CliDiagnostics.InvalidUsage);
        ShouldBeARefusedRun(Events(run));
    }

    [Fact]
    public void Report_to_stderr_with_log_json_is_refused_because_both_claim_the_stream()
    {
        // FS-10 OPEN-11's shipped branch, pinned here rather than only where it is implemented:
        // this is the file that asserts what the stream carries, and the refusal is the reason the
        // rows above can assume one object per line.
        using ScratchOutput scratch = Scratch();
        var run = CliRun.Of(
            "sheets", "convert", NotAWorkbook, "-o", scratch.Path,
            "--report", CliGrammar.StreamToken, "--log-json");

        run.ExitCode.ShouldBe(CliDiagnostics.InvalidUsage);
        ShouldBeARefusedRun(Events(run));
    }

    [Fact]
    public void A_feature_event_is_emitted_for_each_gap_and_for_neither_of_the_other_two_statuses()
    {
        // Not reachable end to end in this build — ConvertCommand only summarises on the terminal
        // branch, whose report is warnings-only, and `diagnose` does not take --log-json (FS-10 §3's
        // grammar, per OPEN-14 (c)). So the whole `feature` block is asserted here or nowhere, and
        // "nowhere" is what it was: this is the kind the playground worker reads to learn what was
        // NOT rendered, which is the reason §2 names a consumer for the flag at all.
        JsonObject[] events = ResultEvents(HumanSummaryFixtures.EveryStatus());

        JsonObject[] features =
        [
            .. events.Where(static record => Kind(record) == NdjsonLog.FeatureEvent),
        ];

        // In the REPORT's order, which FS-09 §6 fixes as "features sorted by id, then by status" —
        // so `F-LAY-chartsheet` precedes `F-PARSE-merged-cells` and the unsupported entry comes
        // first. That is a real difference from the FS-10 §6 human block beside it, which groups by
        // line kind (all the `~` lines, then all the `x` lines) because a reader scans by marker;
        // the stream emits one event per entry and re-sorts nothing.
        features.Select(static record => record["id"]!.GetValue<string>())
            .ShouldBe([Features.F_LAY_Chartsheet, Features.F_PARSE_MergedCells]);
        features.Select(static record => record["status"]!.GetValue<string>())
            .ShouldBe([FeatureStatus.Unsupported.ToToken(), FeatureStatus.Approximated.ToToken()]);

        JsonObject approximated = features.Single(static record =>
            record["id"]!.GetValue<string>() == Features.F_PARSE_MergedCells);
        approximated["count"]!.GetValue<int>().ShouldBe(1);
        approximated["locationsTruncated"]!.GetValue<bool>().ShouldBeFalse();
        approximated["detail"]!.GetValue<string>()
            .ShouldBe("Overlapping ranges dropped. The rest render.", "the whole detail, uncut.");

        // FS-09 §3's other two statuses are absent, and by id rather than by count — `rendered` and
        // `skipped` are not deviations, and the report beside the stream carries both.
        string stream = events.Select(static record => record.ToJsonString()).Aggregate(string.Concat);
        stream.ShouldNotContain(Features.F_PARSE_Workbook, Case.Sensitive);
        stream.ShouldNotContain(Features.F_PARSE_Macros, Case.Sensitive);
    }

    [Fact]
    public void An_entry_carrying_no_detail_emits_no_detail_key_rather_than_a_null_one()
    {
        ReportBuilder report = HumanSummaryFixtures.Builder();
        report.Add(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported, ReportLocation.ForSheet("Chart"));

        JsonObject feature = ResultEvents(report)
            .Single(static record => Kind(record) == NdjsonLog.FeatureEvent);

        feature.ContainsKey("detail").ShouldBeFalse(
            "FS-10 OPEN-13 drops a clause it cannot fill rather than writing it null.");
    }

    [Fact]
    public void A_location_is_the_report_object_and_not_the_summarys_display_string()
    {
        // The flattening TextWarnings.DescribeLocation applies is right for one screen and wrong for
        // a parser: it joins the components with '!' and drops which was which, so a cell ref and a
        // drawing id become the same string and a sheet named `Q1!Q2` re-parses to a location that
        // is not the one recorded. FS-10 OPEN-13 says this field is the report's own object.
        ReportBuilder report = HumanSummaryFixtures.Builder();
        report.Add(
            Features.F_LAY_Chartsheet,
            FeatureStatus.Unsupported,
            ReportLocation.ForObject("Q1!Q2", "chart2"),
            "Chart sheets are not rendered at M1.");
        report.Warn(
            ParseWarnings.CommentsPresent,
            WarningSeverity.Warn,
            [],
            ReportLocation.ForCell("Q1!Q2", "B7"));

        JsonObject[] events = ResultEvents(report);

        var where = (JsonObject)events
            .Single(static record => Kind(record) == NdjsonLog.FeatureEvent)["locations"]!
            .AsArray()[0]!;

        where["sheet"]!.GetValue<string>().ShouldBe("Q1!Q2");
        where["objectId"]!.GetValue<string>().ShouldBe("chart2");
        where.ContainsKey("ref").ShouldBeFalse("a null component is omitted, as the report omits it.");

        var warned = (JsonObject)events
            .Single(static record => Kind(record) == NdjsonLog.WarningEvent)["location"]!;

        warned["ref"]!.GetValue<string>().ShouldBe("B7");
        warned.ContainsKey("objectId").ShouldBeFalse(
            "a cell reference and a drawing id must stay distinguishable, which is the whole point.");
    }

    [Fact]
    public void Log_json_outranks_quiet_and_does_not_filter_the_event_set()
    {
        // FS-10 OPEN-14 (a) rules on the pair: --quiet is a rule about §6's BLOCK, and under
        // --log-json that block is not printed at all, so there is nothing for it to suppress.
        // Filtering the events to match would give the flag a second, unstated meaning and hand the
        // playground worker a truncated stream on an argument it does not control.
        //
        // The report carries one finding of each gap kind and warnings below error severity — every
        // one of which the human block WOULD drop under --quiet — so a stream that had learnt to
        // read the flag would come back shorter.
        ReportBuilder report = HumanSummaryFixtures.TwoFindings();
        report.Warn(ParseWarnings.ExternalLinksPresent, WarningSeverity.Info, []);
        report.Warn(ParseWarnings.CommentsPresent, WarningSeverity.Warn, [], ReportLocation.ForSheet("Alpha"));

        CompatibilityReport built = report.Build(HumanSummaryFixtures.Envelope());

        JsonObject[] loud = Narrated(built, CliVerbosity.Default);
        JsonObject[] quiet = Narrated(built, new CliVerbosity(Quiet: true, Verbose: false, LogJson: true, NoColor: false));

        quiet.Select(static record => record.ToJsonString())
            .ShouldBe(
                [.. loud.Select(static record => record.ToJsonString())],
                "--quiet may not reach the event stream.");

        // Named rather than left to the equality above, so a future stream that emitted neither
        // would not read as agreement.
        quiet.Where(static record => Kind(record) == NdjsonLog.WarningEvent)
            .Select(static record => record["code"]!.GetValue<string>())
            .ShouldBe([ParseWarnings.CommentsPresent, ParseWarnings.ExternalLinksPresent]);
        quiet.Count(static record => Kind(record) == NdjsonLog.FeatureEvent).ShouldBe(2);
    }

    [Fact]
    public void A_spawned_run_under_both_flags_still_writes_the_whole_stream()
    {
        // The same ruling end to end, on the apphost: the flags arrive on one command line, the
        // wrapper is chosen from argv, and the worker gets the stream it would have got without
        // --quiet. Compared against the --log-json-only run of the same input rather than against a
        // literal, so this row states the RELATION OPEN-14 (a) rules on.
        using ScratchOutput scratch = Scratch();
        string[] args = ["sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--log-json"];

        BinaryRun loud = CliBinary.Spawn(args);
        BinaryRun quiet = CliBinary.Spawn([.. args, "--quiet"]);

        quiet.ExitCode.ShouldBe(loud.ExitCode);
        quiet.StandardError.Where(static value => value > 0x7F).ShouldBeEmpty();

        Kinds(quiet).ShouldBe(Kinds(loud), "--quiet truncated the stream --log-json promised.");
    }

    [Fact]
    public void Summarize_picks_the_stream_it_is_handed_rather_than_a_flag_beside_it()
    {
        // CliDiagnostics.Summarize routes on the writer's TYPE, which is what makes the flag spent
        // once. Asserted from both sides, because a router that always chose one of them would pass
        // whichever half of the suite happened to use that stream.
        CompatibilityReport built = HumanSummaryFixtures.TwoFindings()
            .Build(HumanSummaryFixtures.Envelope());

        using var human = new StringWriter();
        CliDiagnostics.Summarize(human, built, new SummaryContext());
        human.ToString().ShouldContain($"docs: {HumanSummary.DocsLink}", Case.Sensitive);

        using var machine = new StringWriter();
        using (var log = new NdjsonLog(machine))
        {
            CliDiagnostics.Summarize(log, built, new SummaryContext());
        }

        machine.ToString().ShouldNotContain(HumanSummary.DocsLink, Case.Sensitive);
        Kind(Parse(machine.ToString())[^1]).ShouldBe(NdjsonLog.ResultEvent);
    }

    [Fact]
    public void Disposing_twice_does_not_repeat_the_trailing_fragment()
    {
        // Dispose flushes a partial line, and RendlioCli disposes the wrapper with `using`. A second
        // dispose that flushed again would put a duplicate message event on a stream a worker reads
        // once — and TextWriter.Dispose() is public, so nothing prevents one.
        using var buffer = new StringWriter();
        var log = new NdjsonLog(buffer);
        log.Write("a fragment with no newline");

        log.Dispose();
        string once = buffer.ToString();
        log.Dispose();

        buffer.ToString().ShouldBe(once);
        Parse(once).Length.ShouldBe(1);
    }

    [Fact]
    public void It_does_not_close_the_writer_it_wraps()
    {
        // The same promise AsciiWriter makes for the same reason: RendlioCli disposes it (CA2000)
        // and the process's stderr has to survive that.
        using var inner = new StringWriter();
        using (var log = new NdjsonLog(inner))
        {
            log.Emit(new JsonObject { [NdjsonLog.EventKey] = "probe" });
        }

        inner.Write("still open\n");
        inner.ToString().ShouldEndWith("still open\n");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CompatibilityReport built = HumanSummaryFixtures.Builder().Build(HumanSummaryFixtures.Envelope());

        using var buffer = new StringWriter();
        using var log = new NdjsonLog(buffer);

        Should.Throw<ArgumentNullException>(static () => new NdjsonLog(null!));
        Should.Throw<ArgumentNullException>(() => log.Start(null!));
        Should.Throw<ArgumentNullException>(() => log.Result(null!, null, null));
        Should.Throw<ArgumentNullException>(() => log.Emit(null!));

        Should.Throw<ArgumentNullException>(
            () => CliDiagnostics.Summarize(null!, built, new SummaryContext()));
        Should.Throw<ArgumentNullException>(
            () => CliDiagnostics.Summarize(buffer, null!, new SummaryContext()));
        Should.Throw<ArgumentNullException>(() => CliDiagnostics.Summarize(buffer, built, null!));
    }

    [Fact]
    public void Prose_written_without_a_trailing_newline_still_arrives_framed()
    {
        // The framing is the whole promise, and a partial line is the one way it could be broken:
        // an event appended to unterminated prose would put two objects on one line.
        using var buffer = new StringWriter();
        using (var log = new NdjsonLog(buffer))
        {
            log.Write("half a line");
            log.Emit(new JsonObject { [NdjsonLog.EventKey] = "probe" });
            log.Write("a trailing fragment with no newline");
        }

        JsonObject[] events = Parse(buffer.ToString());

        events.Length.ShouldBe(3);
        events[0]["text"]!.GetValue<string>().ShouldBe("half a line");
        Kind(events[1]).ShouldBe("probe");
        events[2]["text"]!.GetValue<string>().ShouldBe("a trailing fragment with no newline");
    }

    [Fact]
    public void A_blank_line_is_not_an_event_because_nothing_reads_this_stream_for_typography()
    {
        using var buffer = new StringWriter();
        using (var log = new NdjsonLog(buffer))
        {
            log.WriteLine("said something");
            log.WriteLine();
            log.WriteLine("said something else");
        }

        Parse(buffer.ToString()).Length.ShouldBe(2);
    }

    [Fact]
    public void The_event_stream_is_ASCII_even_when_the_values_are_not()
    {
        // The FS's prose reaches these events through report details and sheet names, and RE-281
        // measured what a byte above 0x7F does to a redirected stderr on Windows. JSON escaping is
        // what makes the stream both ASCII on the wire and lossless in the values — where the human
        // summary beside it folds.
        using var buffer = new StringWriter();
        using (var log = new NdjsonLog(buffer))
        {
            log.WriteLine("FS-10 §6 — 'Aptos Narrow' → 'Carlito'");
        }

        string written = buffer.ToString();

        written.Where(static character => character > 0x7F).ShouldBeEmpty();
        Parse(written)[0]["text"]!.GetValue<string>()
            .ShouldBe("FS-10 §6 — 'Aptos Narrow' → 'Carlito'", "the escaping must be lossless.");
    }

    [Fact]
    public void The_spawned_binary_prints_an_ASCII_summary_when_stderr_is_redirected()
    {
        // RE-281's row, on the apphost rather than in process: `dotnet run` masks the question by
        // forcing UTF-8, so the check that matters is a spawned binary whose stderr is a pipe. The
        // summary must be there, and every byte of it must be ASCII — which is the whole reason
        // CliHost treats redirection as disqualifying for FS-10 §6's own glyphs.
        using ScratchOutput scratch = Scratch();
        BinaryRun run = CliBinary.Spawn(["sheets", "convert", NotAWorkbook, "-o", scratch.Path]);

        run.StandardError.Where(static value => value > 0x7F).ShouldBeEmpty(
            "a redirected stderr carrying a byte above 0x7F reads as mojibake on one of the two "
            + "platforms this repo gates on.");

        string[] lines = run.Diagnostics.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Headlines(lines).ShouldBe(1, $"stderr was:\n{run.Diagnostics}");
        lines[^1].ShouldEndWith($"docs: {HumanSummary.DocsLink}");

        // FS-10 §1 reserves stdout for document bytes under `-o -`, and this run wrote to a path.
        run.StandardOutput.ShouldBeEmpty();
    }

    [Fact]
    public void The_spawned_binary_under_log_json_writes_only_JSON_objects()
    {
        using ScratchOutput scratch = Scratch();
        BinaryRun run = CliBinary.Spawn(
            ["sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--log-json"]);

        run.StandardError.Where(static value => value > 0x7F).ShouldBeEmpty();
        run.StandardOutput.ShouldBeEmpty();

        JsonObject[] events = Parse(Encoding.UTF8.GetString(run.StandardError)
            .Replace("\r\n", "\n", StringComparison.Ordinal));

        Kind(events[0]).ShouldBe(NdjsonLog.StartEvent);
        Kind(events[^1]).ShouldBe(NdjsonLog.ResultEvent);
    }

    [Fact]
    public void NO_COLOR_is_accepted_and_inert_because_nothing_here_colours_anything()
    {
        // FS-10 §7 lists NO_COLOR and §6 specifies no colour, so at M1 the variable has nothing to
        // suppress. Stated rather than left unread: the two runs are byte-identical apart from the
        // timing FS-09 §2 calls "the one part of the report that varies", and neither carries an
        // ANSI escape.
        using ScratchOutput scratch = Scratch();
        string[] args = ["sheets", "convert", NotAWorkbook, "-o", scratch.Path];

        BinaryRun coloured = CliBinary.Spawn(args, new Dictionary<string, string?> { ["NO_COLOR"] = null });
        BinaryRun plain = CliBinary.Spawn(args, new Dictionary<string, string?> { ["NO_COLOR"] = "1" });

        plain.ExitCode.ShouldBe(coloured.ExitCode);
        Timeless(plain.Diagnostics).ShouldBe(Timeless(coloured.Diagnostics));

        foreach (string stderr in new[] { coloured.Diagnostics, plain.Diagnostics })
        {
            stderr.ShouldNotContain('\u001b', "an ANSI escape reached stderr, so NO_COLOR is not inert.");
        }
    }

    /// <summary>The kind of one event.</summary>
    private static string Kind(JsonObject record) => record[NdjsonLog.EventKey]!.GetValue<string>();

    /// <summary>
    /// The events one report's <see cref="NdjsonLog.Result"/> emits, straight over a
    /// <see cref="StringWriter"/>.
    /// </summary>
    /// <remarks>
    /// In process and not through a command line, because this build cannot reach the interesting
    /// branch end to end: <c>ConvertCommand</c> only narrates on its terminal-failure branch, whose
    /// report carries warnings and no features, and <c>diagnose</c> does not accept
    /// <c>--log-json</c> (FS-10 §3's grammar, per OPEN-14 (c)). The type and the method are
    /// <c>internal</c>, so nothing is widened to reach them.
    /// </remarks>
    private static JsonObject[] ResultEvents(ReportBuilder report)
    {
        using var buffer = new StringWriter();
        using (var log = new NdjsonLog(buffer))
        {
            log.Result(report.Build(HumanSummaryFixtures.Envelope()), outputPath: null, reportPath: null);
        }

        return Parse(buffer.ToString());
    }

    /// <summary>
    /// One report narrated onto an NDJSON stream through the router the commands use, under a
    /// stated verbosity.
    /// </summary>
    /// <param name="report">The sealed report.</param>
    /// <param name="verbosity">The three flags, as a command line carried them.</param>
    /// <returns>The events.</returns>
    /// <remarks>
    /// Through <see cref="CliDiagnostics.Summarize"/> rather than straight at
    /// <see cref="NdjsonLog.Result"/>, because the router is the one place a verbosity could reach
    /// the stream: it is handed both, and the ruling under test is that it spends only one of them.
    /// </remarks>
    private static JsonObject[] Narrated(CompatibilityReport report, CliVerbosity verbosity)
    {
        using var buffer = new StringWriter();
        using (var log = new NdjsonLog(buffer))
        {
            CliDiagnostics.Summarize(log, report, new SummaryContext { Verbosity = verbosity });
        }

        return Parse(buffer.ToString());
    }

    /// <summary>The kinds a spawned run's stderr carried, in order.</summary>
    private static string[] Kinds(BinaryRun run) =>
    [
        .. Parse(Encoding.UTF8.GetString(run.StandardError).Replace("\r\n", "\n", StringComparison.Ordinal))
            .Select(Kind),
    ];

    /// <summary>
    /// What a refused run's stream looks like: the <c>start</c> the router emitted once the command
    /// was named, then the refusal as prose, and <b>no</b> terminal <c>result</c>.
    /// </summary>
    /// <remarks>
    /// The missing <c>result</c> is the assertion that matters. FS-09 §1 gives a report to
    /// conversions, and a refusal is not one — so there is nothing to derive a result event from,
    /// and a stream that carried one anyway would be telling the worker a run finished that never
    /// started. The exit code is on the process, where FS-10 §4 puts it.
    /// </remarks>
    private static void ShouldBeARefusedRun(JsonObject[] events)
    {
        Kind(events[0]).ShouldBe(NdjsonLog.StartEvent);
        events[1..].ShouldAllBe(record => Kind(record) == NdjsonLog.MessageEvent);
        events.ShouldNotContain(record => Kind(record) == NdjsonLog.ResultEvent);
    }

    /// <summary>
    /// A destination for the rows that must write nothing, in a directory of its own.
    /// </summary>
    /// <returns>The scratch output. The caller disposes it.</returns>
    /// <remarks>
    /// Twelve rows here name one and every one of them names it for the same reason, so the reason
    /// is written once: <see cref="NotAWorkbook"/> is 75 bytes of ASCII prose, FS-01 §1.1's sniff
    /// ends the run at W1001, and FS-10 §4's exit-3 row writes nothing. The reason is the
    /// <em>input's</em> and not the build's — <c>convert</c> writes documents as of RE-992 — which
    /// is why it is worth stating rather than left as "this build writes none".
    /// </remarks>
    private static ScratchOutput Scratch() => new(
        "rendlio-narration",
        "these bytes are not a workbook, so FS-01 §1.1's sniff ends the run at W1001 and FS-10 §4's "
        + "exit-3 row writes no output.");

    /// <summary>Every line of a run's stderr, blank lines dropped.</summary>
    private static string[] Lines(CliRun run) =>
        run.Diagnostics.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// How many FS-10 §6 headlines a run printed. The block opens with the product name at column
    /// zero and nothing else this binary writes does.
    /// </summary>
    private static int Headlines(string[] lines) =>
        lines.Count(static line => line.StartsWith(EngineInfo.Name, StringComparison.Ordinal));

    /// <summary>A run's stderr as events, asserting on the way that every line was one.</summary>
    private static JsonObject[] Events(CliRun run) => Parse(run.Diagnostics);

    /// <summary>Parses an NDJSON stream, failing on the first line that is not one object.</summary>
    private static JsonObject[] Parse(string stream)
    {
        string[] lines = stream
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        List<JsonObject> events = [];
        foreach (string line in lines)
        {
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(line);
            }
            catch (JsonException failure)
            {
                throw new ShouldAssertException(
                    $"'--log-json' makes the whole of stderr NDJSON, and this line is not JSON:\n"
                    + $"{line}\n{failure.Message}");
            }

            events.Add(node as JsonObject
                ?? throw new ShouldAssertException($"NDJSON carries objects; this line is not one:\n{line}"));
        }

        return [.. events];
    }

    /// <summary>
    /// Stderr with the summary's elapsed time removed — FS-09 §2 calls timings "the one part of the
    /// report that varies between runs of the same input", and the headline prints one.
    /// </summary>
    private static string Timeless(string stderr) =>
        string.Join('\n', stderr
            .Split('\n')
            .Select(static line => line.StartsWith(EngineInfo.Name, StringComparison.Ordinal)
                ? line[..line.LastIndexOf('(')]
                : line));
}
