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
    /// <summary>The FS-10 §4 exit-3 row's input: bytes that are not a workbook.</summary>
    private static string NotAWorkbook { get; } = CliTestPaths.FixtureInput("PARSE/cli-exitcodes-ladder");

    /// <summary>A workbook the engine reads, whose diagnose reaches FS-10 §4's exit 2.</summary>
    private static string Workbook { get; } = CliTestPaths.FixtureInput("PARSE/cli-diagnose");

    [Fact]
    public void A_convert_ends_with_one_FS10_section_6_summary_block()
    {
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
        var run = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path);

        string[] lines = Lines(run);

        // Once: FS-10 §6 gives a run one summary, and the last line is the one carrying the verdict.
        Headlines(lines).ShouldBe(1, $"stderr was:\n{run.Diagnostics}");
        lines[^1].ShouldStartWith("  exit ", Case.Sensitive);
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");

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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
        var plain = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path);
        var verbose = CliRun.Of("sheets", "convert", NotAWorkbook, "-o", scratch.Path, "--verbose");

        verbose.Diagnostics.Length.ShouldBeGreaterThanOrEqualTo(plain.Diagnostics.Length);
        Headlines(Lines(verbose)).ShouldBe(1);
        Lines(verbose)[^1].ShouldStartWith("  exit ", Case.Sensitive);
    }

    [Fact]
    public void Log_json_makes_every_line_of_stderr_one_JSON_object()
    {
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
    public void The_event_stream_carries_the_runs_warnings()
    {
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
        var run = CliRun.Of(
            "sheets", "convert", NotAWorkbook, "-o", scratch.Path,
            "--report", CliGrammar.StreamToken, "--log-json");

        run.ExitCode.ShouldBe(CliDiagnostics.InvalidUsage);
        ShouldBeARefusedRun(Events(run));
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
        using var scratch = new ScratchOutput("rendlio-narration", "this build writes no document.");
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
