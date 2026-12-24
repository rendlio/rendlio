using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Engine;
using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-deterministic/</c>, driven through the command: the FS-10 §2 rows
/// that decide how a run reproduces (<c>--deterministic</c>), what it may spend
/// (<c>--timeout</c>, <c>--max-memory</c>), and what it writes besides the document
/// (<c>--report</c>, <c>--emit-ir</c>, <c>--quiet</c>, <c>--verbose</c>, <c>--log-json</c>).
/// </summary>
/// <remarks>
/// <para>
/// Two things are asserted throughout. That a value FS-12 §5 does not admit is <b>refused</b> and
/// never quietly converted — §5 is explicit that values are "never clamped, rounded, or partially
/// honoured, because a limit silently weaker than the operator asked for is worse than a refusal",
/// and a clamp is exactly what the code would do if nobody looked. And that a flag which parsed
/// <b>reaches something observable</b>: the FS-10 §7.1 echo for the rows that belong in it, and the
/// run's own behaviour for the rows §7.1 excludes.
/// </para>
/// <para>
/// The fixture's input is deliberately not a workbook (see its README §Intent), which is what rows
/// 8 and 9 need: a run that ends in a <em>terminal condition</em>, so the FS-12 §5 precedence is
/// observed as two different exit codes and <c>--report</c> has a verdict to write. Rows 3, 4 and 5
/// need the opposite — a workbook that renders — and take
/// <c>spec/fixtures/PDF/workbook-to-pdf</c>'s, read across fixtures the way every other suite here
/// borrows a container it does not own.
/// </para>
/// </remarks>
public sealed partial class ConvertDeterminismLimitsTests
{
    private const string Fixture = "PARSE/cli-deterministic";

    /// <summary>A workbook the engine accepts — the other side of the report rule below.</summary>
    private const string AcceptedWorkbook = "PARSE/workbook-sheets";

    /// <summary>
    /// A workbook that <em>renders</em>, for rows 3, 4 and 5 — the one
    /// <c>spec/fixtures/PDF/workbook-to-pdf</c> converts, whose whole subject is that a workbook
    /// reaches the emitter.
    /// </summary>
    /// <remarks>
    /// Borrowed rather than copied into this fixture. These rows are about what <c>--deterministic</c>
    /// and <c>--emit-ir</c> do to a run and read no cell, so they need <em>a</em> workbook that
    /// renders rather than a particular one, and a second copy would owe
    /// <c>spec/excel-verdicts.json</c> a second row for bytes whose verdict is already recorded.
    /// Cross-fixture reads are this suite's norm: <c>PNG/cli-pages</c> and
    /// <c>PARSE/cli-stdin-stdout</c> both do it.
    /// </remarks>
    private const string RenderingWorkbook = "PDF/workbook-to-pdf";

    /// <summary>FS-10 §4 row 1 — output written, and the report has warnings.</summary>
    /// <remarks>
    /// What every rendering row here gets: the rendering workbook earns one deviation of its own,
    /// which FS-09 §4 puts above <c>success</c>.
    /// </remarks>
    private static readonly int Warnings = ReportStatus.Warnings.ToExitCode();

    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();

    /// <summary>FS-10 §4 row 5 — the code FS-12 §10.3 gives a failure it cannot name.</summary>
    private static readonly int InternalError = ReportStatus.Error.ToExitCode();

    /// <summary>The temp-directory prefix this suite's document destinations are created under.</summary>
    private const string OutputPrefix = "rendlio-determinism-out-";

    /// <summary>FS-07 §8 item 2's document-id length, as the host owes it.</summary>
    private static readonly int DocumentIdBytes = ConversionRequest.EntropyLength;
    private static readonly int ResourceLimit = ReportStatus.ResourceLimit.ToExitCode();

    private static string MemoryVariable =>
        ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable;

    private static string TimeoutVariable =>
        ResourceLimitRegistry.For(LimitKind.Timeout).EnvironmentVariable;

    [Fact]
    public void Every_option_this_front_names_is_a_row_of_the_FS10_section_2_table()
    {
        // The same guard ConvertOptionsReaderTests puts on its own rows, for this front's. A row
        // renamed in CliGrammar — which CliGrammarContractTests holds against FS-10 §2 itself —
        // would leave these reads naming a flag the parser no longer knows, and ValueOf of an
        // absent option is null, which means "at its default". The option would stop being read
        // and nothing would fail.
        string[] read =
        [
            CliGrammar.DeterministicOption,
            ResourceLimits.TimeoutFlag,
            ResourceLimits.MaxMemoryFlag,
            CliGrammar.ReportOption,
            CliGrammar.EmitIrOption,
            CliGrammar.QuietOption,
            CliGrammar.VerboseOption,
            CliGrammar.LogJsonOption,
        ];

        foreach (string option in read)
        {
            CliGrammar.FindConvertOption(option).ShouldNotBeNull(
                $"'{option}' is read by this front and is not in the option table.");
        }
    }

    // ---- row 1: --deterministic reaches the run's own options -------------------------------

    [Fact]
    public void Deterministic_reaches_the_options_echo()
    {
        Read("in.xlsx", "-o", "out.pdf", "--deterministic").Deterministic.ShouldBeTrue();

        Echo(Read("in.xlsx", "-o", "out.pdf", "--deterministic")).ShouldContain(
            "\"deterministic\":true",
            Case.Sensitive,
            "FS-10 §7.1 hashes this boolean into the byte string FS-07 §8.2 derives a document ID "
            + "from, so a --deterministic run whose echo read false would derive its ID from a "
            + "description of a different run.");
    }

    [Fact]
    public void Without_the_flag_the_echo_says_so_rather_than_omitting_the_key()
    {
        Read("in.xlsx", "-o", "out.pdf").Deterministic.ShouldBeFalse();

        Echo(Read("in.xlsx", "-o", "out.pdf")).ShouldContain(
            "\"deterministic\":false",
            Case.Sensitive,
            "FS-10 §7.1's key set is fixed: every form carries every key, so a missing key is a "
            + "defect rather than a default.");
    }

    // ---- row 2: the echo and the hashed operand are one value --------------------------------

    [Fact]
    public void The_report_options_block_and_the_hashed_operand_are_one_value()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            "--deterministic",
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        JsonObject echoed = Options(File.ReadAllBytes(reportPath));

        // FS-10 §7.1's whole point: the `options` object of the FS-09 §2 envelope and the byte
        // string FS-07 §8.2 hashes are "the same value — a report and a document ID that disagreed
        // about what a run's options were would make the report useless as that document's
        // provenance record". Compared through the byte form on both sides, because §7.1 rule 6
        // says the two renderings "differ in indentation and in nothing else": re-rendering the
        // report's own block is what makes that claim testable rather than assumed.
        CanonicalOptions.ToJson(echoed).ShouldBe(
            Echo(Read(Input(Fixture), "-o", "out.pdf", "--deterministic")));

        echoed[CanonicalOptions.DeterministicKey]!.GetValue<bool>().ShouldBeTrue();
    }

    // ---- row 7: an unparseable limit value is refused, never clamped -------------------------

    [Theory]
    [InlineData(ResourceLimits.TimeoutFlag, "1.5")]
    [InlineData(ResourceLimits.TimeoutFlag, "+3")]
    [InlineData(ResourceLimits.TimeoutFlag, " 3")]
    [InlineData(ResourceLimits.TimeoutFlag, "")]
    [InlineData(ResourceLimits.TimeoutFlag, "0")]
    [InlineData(ResourceLimits.TimeoutFlag, "-5")]
    [InlineData(ResourceLimits.TimeoutFlag, "1_000")]
    [InlineData(ResourceLimits.TimeoutFlag, "0x10")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "1.5")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "+3")]
    [InlineData(ResourceLimits.MaxMemoryFlag, " 3")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "0")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "-5")]
    [InlineData(ResourceLimits.MaxMemoryFlag, "1,000")]
    public void An_unparseable_limit_value_is_refused_and_never_clamped(string flag, string value)
    {
        using var output = new ScratchOutput(
            "rendlio-limits-",
            "FS-12 §5 makes an unparseable override a usage error, so nothing runs and nothing is "
            + "written.");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            flag,
            value);

        run.ExitCode.ShouldBe(
            InvalidUsage,
            $"FS-12 §5: '{flag} {value}' is not a base-10 integer of ASCII digits, strictly "
            + $"greater than zero — exit 3, never a clamp. Got: {run.Diagnostics}");

        run.Diagnostics.ShouldContain(flag, Case.Sensitive);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Override);
        run.Diagnostics.ShouldNotContain(
            "W1001",
            Case.Sensitive,
            "the run must be refused before the input is opened: a command line that was never "
            + "going to run should not report the file's problem instead of its own.");

        output.ShouldBeEmpty();
    }

    [Fact]
    public void A_timeout_above_the_watchdogs_ceiling_is_refused_rather_than_truncated()
    {
        using var output = new ScratchOutput("rendlio-limits-", "a refused run writes nothing.");

        string tooLong = (ResourceLimits.MaxTimeoutSeconds + 1).ToString(
            System.Globalization.CultureInfo.InvariantCulture);

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            ResourceLimits.TimeoutFlag,
            tooLong);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(
            ResourceLimits.MaxTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Case.Sensitive,
            "FS-12 §5 puts 'within the range of the row's type' on the usage-error side of the "
            + "line, and the message names the largest value the row accepts.");
        output.ShouldBeEmpty();
    }

    // ---- row 8: a flag beats its environment variable ----------------------------------------

    [Fact]
    public void The_environment_variable_alone_caps_the_run()
    {
        using var output = new ScratchOutput(
            "rendlio-precedence-",
            "FS-12 §10 deletes every partial output when a limit ends a run.");

        var run = CliRun.With(
            Capped("1"),
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path);

        run.ExitCode.ShouldBe(
            ResourceLimit,
            $"a one-byte cap is passed at the governor's first checkpoint. Got: {run.Diagnostics}");
        run.Diagnostics.ShouldContain("W8110", Case.Sensitive);
        output.ShouldBeEmpty();
    }

    [Fact]
    public void A_flag_beats_its_environment_variable()
    {
        using var output = new ScratchOutput(
            "rendlio-precedence-",
            "the run is refused for what the input is, so no document is written either way.");

        // The same environment as the arm above, plus the flag FS-10 §7 puts above it. 4096 MB is
        // compared against this process's working set (FS-12 §7 item 1), so the cap is in force and
        // simply not breached — which is the point: the variable is not merely ignored, it is
        // replaced by a value that lets the run reach the input and be refused on its own merits.
        var run = CliRun.With(
            Capped("1"),
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            ResourceLimits.MaxMemoryFlag,
            "4096");

        run.ExitCode.ShouldBe(
            InvalidUsage,
            "FS-10 §7's precedence is flag > env > default, so --max-memory 4096 replaces "
            + $"{MemoryVariable}=1 and the run gets as far as W1001. Got: {run.Diagnostics}");
        run.Diagnostics.ShouldContain("W1001", Case.Sensitive);
        run.Diagnostics.ShouldNotContain("W8110", Case.Sensitive);
        output.ShouldBeEmpty();
    }

    // ---- row 9: --report writes the FS-09 JSON of a run that reached a verdict ----------------

    [Fact]
    public void A_terminal_run_writes_its_report_where_report_asked()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        JsonObject report = Parse(File.ReadAllBytes(reportPath));

        report["result"]!["exitCode"]!.GetValue<int>().ShouldBe(
            run.ExitCode,
            "FS-09 §2's result.exitCode and the code the process returns are one value.");
        report["input"]!["fileName"]!.GetValue<string>().ShouldBe("input.xlsx");
        File.Exists(Path.Combine(scratch.Path, "out.pdf")).ShouldBeFalse(
            "FS-10 §4's exit-3 row writes no document.");
    }

    [Fact]
    public void A_report_stream_token_puts_the_json_on_stderr_and_writes_no_file()
    {
        using var scratch = new Scratch();

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            CliGrammar.StreamToken);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(
            "\"schemaVersion\"",
            Case.Sensitive,
            "FS-10 §2 sends the report to stderr on '-', and FS-10 §1 is why it cannot be stdout: "
            + "that stream is reserved for document bytes.");

        Directory.EnumerateFileSystemEntries(scratch.Path).ShouldBeEmpty(
            "'-' is a stream, not a file called '-'.");
    }

    [Fact]
    public void A_run_that_writes_a_document_writes_its_report_too()
    {
        // What replaced ConvertCommand.Publish's suppression. That branch dropped a report whose own
        // result.exitCode was <= 2, because a build that wrote no document could not honestly
        // publish one of FS-10 §4's three "the document exists" verdicts. A run now writes the
        // document its report describes, so FS-12 §10.4's "exactly once, whatever the outcome" is
        // unconditional again — and the row is worth keeping because a host is the only thing that
        // can break it.
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        JsonObject report = Parse(File.ReadAllBytes(reportPath));
        report["result"]!["exitCode"]!.GetValue<int>().ShouldBe(
            run.ExitCode,
            "FS-09 §2's result.exitCode and the code the process returns are one value.");
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(1);

        File.Exists(Path.Combine(scratch.Path, "out.pdf")).ShouldBeTrue(
            "and the document the report describes is there, which is what makes its `warnings` "
            + "verdict true under FS-10 §4's scripting contract.");
    }

    [Fact]
    public void A_refusal_that_swallows_a_requested_report_says_so_on_stderr()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        // The one refusal left that is taken before a run begins and therefore has no report to
        // write: FS-10 §2's `--recalculate strict-v1` row. Driven over a workbook the engine
        // ACCEPTS, so a pass cannot come from the input being refused first.
        var asked = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.RecalculateOption,
            RecalcMode.StrictV1.ToToken(),
            CliGrammar.ReportOption,
            reportPath);

        asked.ExitCode.ShouldBe(InvalidUsage, asked.Diagnostics);
        File.Exists(reportPath).ShouldBeFalse();

        // FS-00 §3 R2 records a deviation at the moment of decision, and there is no report to
        // record this one in — it is the report that is missing. So stderr is the only place it can
        // go, and a user who named a destination and finds nothing there is owed the reason.
        asked.Diagnostics.ShouldContain("No report was written");
        asked.Diagnostics.ShouldContain(reportPath, Case.Sensitive);

        var silent = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.RecalculateOption,
            RecalcMode.StrictV1.ToToken());

        silent.Diagnostics.ShouldNotContain(
            "No report was written",
            Case.Sensitive,
            "the clause states what happened to a destination the run was given; a run that named "
            + "none would be told about a file it never asked for.");
    }

    [Fact]
    public void An_unusable_report_path_is_refused_before_the_input_is_opened()
    {
        using var output = new ScratchOutput("rendlio-report-", "a refused run writes nothing.");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            Path.Combine(Path.GetTempPath(), "rendlio-no-such-dir-" + Guid.NewGuid().ToString("N"), "r.json"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Destination);
        run.Diagnostics.ShouldNotContain(
            "W1001",
            Case.Sensitive,
            "the report is emitted last (FS-12 §10.4), so a destination that was never going to "
            + "work is refused up front rather than after a verdict has been thrown away.");
        output.ShouldBeEmpty();
    }

    // ---- row 6: --emit-ir's destination ------------------------------------------------------

    [Fact]
    public void An_unusable_emit_ir_path_is_refused_before_the_input_is_opened()
    {
        using var output = new ScratchOutput("rendlio-emit-ir-", "a refused run writes nothing.");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.EmitIrOption,
            Path.Combine(Path.GetTempPath(), "rendlio-no-such-dir-" + Guid.NewGuid().ToString("N"), "x.ir.json"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(CliGrammar.EmitIrOption, Case.Sensitive);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Destination);
        run.Diagnostics.ShouldNotContain("W1001", Case.Sensitive);
        output.ShouldBeEmpty();
    }

    [Fact]
    public void An_emit_ir_path_that_is_a_directory_is_refused()
    {
        using var scratch = new Scratch();
        using var output = new ScratchOutput("rendlio-emit-ir-", "a refused run writes nothing.");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.EmitIrOption,
            scratch.Path);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("names the IR file itself");
        output.ShouldBeEmpty();
    }

    [Fact]
    public void A_usable_emit_ir_path_writes_the_canonical_IR_beside_the_document()
    {
        using var scratch = new Scratch();
        string documentPath = Path.Combine(scratch.Path, "out.pdf");
        string irPath = Path.Combine(scratch.Path, "out.ir.json");

        // Row 5 through the CLI. The other half of the destination row above, and the reason it is
        // here: an up-front check that refused every path would be indistinguishable from one that
        // refused none. What it asserts now is the whole of §6-§8 as a caller meets it — the bytes
        // are the one serializer's, the document they describe passes FS-08 §7, and the file was
        // promoted rather than streamed into place.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            documentPath,
            CliGrammar.EmitIrOption,
            irPath,
            CliGrammar.DeterministicOption);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        string[] written =
        [
            .. Directory.EnumerateFileSystemEntries(scratch.Path)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        written.ShouldBe(
            ["out.ir.json", "out.pdf"],
            "FS-12 §10.4 writes both through the run's own scope and promotes them together, so "
            + "neither a '.rendlio-partial' sibling nor a lone IR survives.");

        byte[] emitted = File.ReadAllBytes(irPath);

        // The canonical serializer's own bytes, which FS-08 §6 makes the only ones: parsed back and
        // re-serialized, a canonical file is byte-identical to itself. That is what makes a golden
        // IR diff mean anything, and it is the claim `--emit-ir` exists to serve.
        DocumentIr document = IrJson.ReadUtf8(emitted);
        IrJson.WriteUtf8(document).ShouldBe(
            emitted,
            "FS-08 §6 admits one serializer and the CLI reaches it through OutputProtocol rather "
            + "than around it.");

        IrValidator.Validate(document).IsValid.ShouldBeTrue(
            "FS-08 §7 runs before the write, so a document that failed it would have left no file "
            + "at all rather than an invalid one.");

        document.Pages.Count.ShouldBe(1);
        document.Meta.Deterministic.ShouldBeTrue();
    }

    // ---- rows 10 and 11: the presentation flags ----------------------------------------------

    [Fact]
    public void A_report_stream_and_log_json_together_are_refused()
    {
        using var output = new ScratchOutput("rendlio-logjson-", "a refused run writes nothing.");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            CliGrammar.StreamToken,
            CliGrammar.LogJsonOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(CliGrammar.LogJsonOption, Case.Sensitive);
        run.Diagnostics.ShouldContain(CliGrammar.ReportOption, Case.Sensitive);
        run.Diagnostics.ShouldNotContain(
            "\"schemaVersion\"",
            Case.Sensitive,
            "FS-10 OPEN-11's implemented fallback refuses the pair, so the report is never written "
            + "into the event stream it would break.");
        output.ShouldBeEmpty();
    }

    [Fact]
    public void A_report_path_with_log_json_is_untouched_by_that_refusal()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        // The combination FS-10 §2 actually calls for: its --report row says the playground always
        // sets it, and its --log-json row names the playground worker. OPEN-11's refusal is scoped
        // to the stream token, which is the only spelling that collides.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath,
            CliGrammar.LogJsonOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        File.Exists(reportPath).ShouldBeTrue(run.Diagnostics);
    }

    [Theory]
    [InlineData(CliGrammar.QuietOption)]
    [InlineData(CliGrammar.VerboseOption)]
    [InlineData(CliGrammar.LogJsonOption)]
    public void Each_presentation_flag_parses_and_leaves_the_canonical_form_alone(string flag)
    {
        // FS-10 §7.1 exclusion class 3, which the FS states as a ruling rather than leaving to each
        // implementer: "including these would let --quiet move the FS-07 §8.2 document ID of a
        // --deterministic run — the same conversion would produce two different PDFs depending on
        // how loudly it was asked to report itself".
        Echo(Read("in.xlsx", "-o", "out.pdf", "--deterministic", flag)).ShouldBe(
            Echo(Read("in.xlsx", "-o", "out.pdf", "--deterministic")),
            $"'{flag}' is FS-10 §7.1 class 3 and may not change the canonical options form.");
    }

    [Fact]
    public void The_presentation_flags_are_read_as_typed()
    {
        var none = CliVerbosity.From(Parse(["in.xlsx", "-o", "out.pdf"]), CliRun.Host);
        none.ShouldBe(CliVerbosity.Default);

        var both = CliVerbosity.From(
            Parse(["in.xlsx", "-o", "out.pdf", CliGrammar.QuietOption, CliGrammar.VerboseOption]),
            CliRun.Host);

        // Recorded, not resolved. FS-10 §2 gives the two flags one row and states no rule for a
        // command line carrying both, and the stderr semantics that would need one are FS-10 §6's,
        // which this build does not implement. Collapsing them into a verbosity here would take
        // that ruling where nobody would see it had been taken.
        both.Quiet.ShouldBeTrue();
        both.Verbose.ShouldBeTrue();
        both.LogJson.ShouldBeFalse();
    }

    // ---- the pending rows --------------------------------------------------------------------

    [Fact]
    public void Two_deterministic_runs_of_one_workbook_are_byte_identical()
    {
        // Row 3, and FS-07 §8's whole point at the level a user meets it: same workbook, same
        // options, two runs, one file. Driven through the command rather than through the emitter,
        // which is what this fixture adds to `PDF/deterministic-double-run` — that one pins the
        // emitter against a hand-authored display list, and this one says a *command line* reaches
        // the same guarantee.
        using var first = new DocumentOutput(OutputPrefix);
        using var second = new DocumentOutput(OutputPrefix);

        CliRun one = Deterministic(first);
        CliRun two = Deterministic(second);

        one.ExitCode.ShouldBe(Warnings, one.Diagnostics);
        two.ExitCode.ShouldBe(Warnings, two.Diagnostics);

        first.ShouldBeADocument();
        second.ShouldBeADocument();

        second.Bytes.ShouldBe(
            first.Bytes,
            "FS-07 §8 pins both DocInfo dates, derives the document id from the input and the "
            + "FS-10 §7.1 byte form, and makes every subset tag content-derived, so two "
            + "--deterministic runs of one workbook differ in nothing at all.");
    }

    [Fact]
    public void The_document_id_is_the_digest_of_the_input_and_the_canonical_options()
    {
        // Row 4. FS-07 §8.2: "/ID is the first 16 bytes of SHA-256(inputBytes ||
        // canonicalizedOptionsJson)", both entries equal. Read off the file rather than off the
        // engine, because the half this row owns is the *caller's*: §8.2 hands the emitter sixteen
        // finished bytes and puts the digest on whoever drives it, which until RE-992 was nobody at
        // the CLI level. The expected value is recomputed here from the two operands, so a run that
        // hashed the wrong thing fails rather than a run that hashed nothing.
        using var output = new DocumentOutput(OutputPrefix);

        CliRun run = Deterministic(output);
        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);

        byte[] expected =
        [
            .. SHA256.HashData(
                [
                    .. File.ReadAllBytes(Input(RenderingWorkbook)),
                    .. CanonicalOptions.ToUtf8(
                        Read(DeterministicArgv(output)),
                        ResourceLimits.Defaults),
                ]).Take(DocumentIdBytes),
        ];

        string[] ids = PdfTrailer.DocumentIds(output.Bytes);

        ids.Length.ShouldBe(
            2,
            "ISO 32000-1's /ID is an array of two strings, and FS-07 §8 makes a deterministic run's "
            + "two entries equal. Found: " + string.Join(", ", ids));

        ids[0].ShouldBe(Convert.ToHexStringLower(expected), "the /ID is not FS-07 §8.2's digest.");
        ids[1].ShouldBe(ids[0]);
    }

    [Fact]
    public void The_assertions_this_readme_names_are_all_real_test_methods()
    {
        // The other half of the README that a gate has to read. Its row table is pinned by the
        // test above; its §Assertions list was not, and a name that no longer resolves is a silent
        // zero for the next reader who greps it rather than a failure — which is the failure mode
        // this repo guards against everywhere else. Three names in the first cut of this file were
        // wrong for exactly that reason.
        string[] named =
        [
            .. Section(ReadmeText(), "## Assertions")
                .Split('`')
                // Odd indices are the backticked spans: `a `x` b `y` c` splits to [a, x, b, y, c].
                .Where(static (span, index) => index % 2 == 1)
                .Where(static span => MethodName().IsMatch(span))
                .Distinct(StringComparer.Ordinal),
        ];

        named.Length.ShouldBeGreaterThan(
            20,
            "the §Assertions section names every live row's tests; a handful would mean the "
            + "extraction stopped matching rather than that the list shrank.");

        string[] declared =
        [
            .. Directory
                .EnumerateFiles(Path.Combine(CliTestPaths.Root, "tests"), "*.cs", SearchOption.AllDirectories)
                .Where(static file =>
                    !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .SelectMany(static file => Declarations().Matches(File.ReadAllText(file, Encoding.UTF8)))
                .Select(static match => match.Groups[1].Value),
        ];

        string[] missing = [.. named.Where(name => !declared.Contains(name, StringComparer.Ordinal))];

        missing.ShouldBeEmpty(
            $"spec/fixtures/{Fixture}/README.md §Assertions names {missing.Length} method(s) that "
            + $"no test under tests/ declares: {string.Join(", ", missing)}. Rename them there when "
            + "a test is renamed here — a reader greps this list, and a name that resolves to "
            + "nothing tells them the assertion does not exist.");
    }

    // ---- row 9 continued: a destination that only fails once the report exists ----------------

    [Fact]
    public void A_report_the_run_cannot_write_is_exit_3_and_names_the_path()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        // The one way into ConvertCommand's IsWriteFailure catch, which every other row above
        // reaches past: this destination *passes* ReportDestination.Refuse — its directory exists,
        // and it is not itself a directory — and then fails at write time, after the run has
        // already reached its verdict. A directory in the way of the FS-12 §10.1 temp file is how
        // PartialOutputScopeTests makes that write fail on both platforms this repo gates on: §10.1
        // deletes a leftover before writing, and Write documents a directory in the way as one of
        // the three cases that delete raises UnauthorizedAccessException for. The §10 retry budget
        // is paid first and the refusal then reaches the caller unchanged.
        Directory.CreateDirectory(PartialOutputScope.PartialPathFor(reportPath));

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(
            InvalidUsage,
            "FS-10 §4 puts a destination the user named and the host cannot write on the "
            + $"invalid-usage row rather than on the engine's. Got: {run.Diagnostics}");
        run.Diagnostics.ShouldContain("the report could not be written to");
        run.Diagnostics.ShouldContain(reportPath, Case.Sensitive);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.Destination);

        File.Exists(reportPath).ShouldBeFalse(
            "FS-12 §10.4 promotes a temp file only once it is whole, so a write that never got "
            + "that far leaves the destination untouched.");
    }

    [Fact]
    public void A_report_that_fails_after_the_document_says_the_document_is_there()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        // FS-10 OPEN-23's branch, and the row above is its control: the same destination failure,
        // over a workbook that RENDERS. FS-12 §10.4 emits the report after the FS-12 §10 commit, so
        // this is the one destination failure a *completed* conversion can reach — the document is
        // on disk and only the report is missing, and telling its user "no document was written"
        // would send them to re-run a conversion whose output is already there and complete.
        //
        // The same directory-in-the-way arrangement, for the same reason PartialOutputScopeTests
        // gives: it is how a write is made to fail on both platforms this repo gates on.
        Directory.CreateDirectory(PartialOutputScope.PartialPathFor(reportPath));

        string documentPath = Path.Combine(scratch.Path, "out.pdf");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            documentPath,
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(
            InvalidUsage,
            "FS-10 OPEN-23 ships exit 3 for this: the run lost an artefact the caller asked for, and "
            + "FS-10 §2's --report row says the playground worker asks for one on every run, so a "
            + $"code of 1 would tell it nothing. Got: {run.Diagnostics}");

        run.Diagnostics.ShouldContain("the report could not be written to");
        run.Diagnostics.ShouldContain(reportPath, Case.Sensitive);
        run.Diagnostics.ShouldContain(ConvertCommand.Remedy.ReportAfterDocument);

        run.Diagnostics.ShouldNotContain(
            ConvertCommand.Remedy.Destination,
            Case.Sensitive,
            "that remedy ends 'No document was written', which is the sentence this branch exists "
            + "to avoid printing beside a document that was.");

        File.Exists(documentPath).ShouldBeTrue(
            "and it is there. The remedy is chosen from the report's own verdict rather than "
            + "guessed, so a run whose document really was missing would take the other arm — "
            + "which is what A_report_the_run_cannot_write_is_exit_3_and_names_the_path drives.");

        File.Exists(reportPath).ShouldBeFalse(
            "FS-12 §10.4 promotes a temp file only once it is whole, so a write that never got that "
            + "far leaves the destination untouched.");

        // FS-10 §6's block closes "every convert/diagnose", and this run is one: it converted. The
        // remedy above tells the user their document is complete, and this block is the only place
        // this binary says what is ON it — so a branch that printed the one and not the other would
        // assure them of a file and never say what it carries.
        run.Diagnostics.ShouldContain(
            "(1 page,",
            Case.Sensitive,
            "§6's headline names what the run wrote, which on this branch is the fact the remedy "
            + "just asserted.");

        // And the clause §6 has to drop. Its last line carries "full report: <path>" when there is
        // a file to name; here the write is what failed, so naming the path would be the second
        // false sentence this branch exists to avoid.
        run.Diagnostics.ShouldNotContain(
            "full report:",
            Case.Sensitive,
            "§6 drops a clause it cannot fill, and there is no report at that path to point at.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_output_the_run_cannot_write_is_exit_3_with_the_place_and_the_reason(
        bool inContainer)
    {
        using var scratch = new Scratch();
        string documentPath = Path.Combine(scratch.Path, "out.pdf");

        // FS-12 §10, "An output that cannot be written". `-o`'s pre-flight (OutputDestination.Refuse)
        // answers every case a host can answer without writing; this is the rest, met by the write
        // itself. A directory occupying the temp name makes it fail on both platforms this repo
        // gates on, the instrument PartialOutputScopeTests uses.
        Directory.CreateDirectory(PartialOutputScope.PartialPathFor(documentPath));

        var run = CliRun.With(
            CliRun.Host with { IsContainer = inContainer },
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            documentPath);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain($"cannot write '{documentPath}': access is denied");
        run.Diagnostics.ShouldContain("No document was written.");
        run.Diagnostics.ShouldNotContain("bug", Case.Insensitive);
        run.Diagnostics.Contains("--user \"$(id -u):$(id -g)\"", StringComparison.Ordinal).ShouldBe(inContainer);

        File.Exists(documentPath).ShouldBeFalse(
            "FS-12 §10.3 deletes every temp output on a failure and promotes nothing, so the "
            + "destination is left exactly as it was found whatever the exit code says.");
    }

    [Fact]
    public void A_page_set_that_cannot_replace_one_page_leaves_the_older_pages_alone()
    {
        // The older set is on disk and one of its pages cannot be replaced: on Windows a viewer has
        // it open, and everywhere a folder of that name does the same. The run used to end with "No
        // document was written" after the pages before that one had been replaced and deleted.
        using var scratch = new Scratch();
        string[] command =
        [
            "sheets", CliGrammar.Convert, Input("PNG/workbook-to-png"),
            CliGrammar.ShortOutputOption, scratch.Path, "--format", "png", "--dpi", "96",
        ];
        CliRun.Of(command).ExitCode.ShouldBeLessThan(InvalidUsage);
        string[] pages = [.. Directory.EnumerateFiles(scratch.Path).Order(StringComparer.Ordinal)];
        pages.Length.ShouldBeGreaterThan(2);
        foreach (string page in pages)
        {
            File.WriteAllText(page, "older " + Path.GetFileName(page));
        }

        string refusing = pages[^1];
        FileStream? viewer = null;
        if (OperatingSystem.IsWindows())
        {
            viewer = new FileStream(refusing, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        else
        {
            File.Delete(refusing);
            Directory.CreateDirectory(refusing);
        }

        CliRun run;
        using (viewer)
        {
            run = CliRun.Of(command);
        }

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain($"cannot write '{refusing}': access is denied");
        run.Diagnostics.ShouldContain("No document was written.");
        run.Diagnostics.ShouldNotContain("older file");
        foreach (string page in pages[..^1])
        {
            File.ReadAllText(page).ShouldBe("older " + Path.GetFileName(page));
        }

        Directory.EnumerateFileSystemEntries(scratch.Path).Count().ShouldBe(pages.Length);
    }

    [Fact]
    public void A_reader_that_closes_the_stream_early_is_not_a_bug_either()
    {
        var run = CliRun.With(
            CliRun.Host with { StandardOutput = static () => new ClosedPipe() },
            "sheets",
            CliGrammar.Convert,
            Input(RenderingWorkbook),
            CliGrammar.ShortOutputOption,
            CliGrammar.StreamToken);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("cannot write to the output stream: the pipe is broken");
    }

    [Fact]
    public void An_internal_error_names_the_place_to_report_it()
    {
        using var diagnostics = new StringWriter();
        RendlioCli.Crash(diagnostics, new InvalidOperationException("x")).ShouldBe(InternalError);

        diagnostics.ToString().ShouldContain("https://github.com/rendlio/rendlio/issues");
        ConvertCommand.Remedy.Bug.ShouldContain("https://github.com/rendlio/rendlio/issues");
    }

    /// <summary>A pipe whose reader has gone.</summary>
    private sealed class ClosedPipe : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("the pipe is broken");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("the pipe is broken");
    }

    // ---- row 8 continued: the precedence read off the echo rather than off an exit code -------

    [Fact]
    public void The_limits_the_flags_resolved_are_the_ones_the_echo_carries()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        string[] argv =
        [
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            ResourceLimits.MaxMemoryFlag,
            "4096",
            ResourceLimits.TimeoutFlag,
            "42",
        ];

        var run = CliRun.With(
            WithVariables((MemoryVariable, "1"), (TimeoutVariable, "7")),
            ["sheets", CliGrammar.Convert, .. argv, CliGrammar.ReportOption, reportPath]);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        JsonObject echoed = Options(File.ReadAllBytes(reportPath));

        // FS-10 §7's precedence as a *value* rather than as an inference from two exit codes. The
        // memory row crosses a unit boundary on the way, which is the other half of what this
        // number proves: RENDLIO_MAX_MEMORY counts bytes and --max-memory counts megabytes
        // (FS-10 §2, FS-12 §5), so 4096 beating 1 has to arrive here as 4 294 967 296 rather than
        // as either operand.
        echoed[CanonicalOptions.MaxMemoryBytesKey]!.GetValue<long>().ShouldBe(4096L * 1024L * 1024L);
        echoed[CanonicalOptions.TimeoutSecondsKey]!.GetValue<long>().ShouldBe(42L);

        // And the whole form, not only the two keys. FS-10 §7.1 makes the report's options block
        // and the byte string FS-07 §8.2 hashes one value, so a build that echoed the FS-12 §5
        // defaults while running under a flag would give two differently-capped runs one document
        // ID — which is the failure the echo exists to make impossible.
        CanonicalOptions.ToJson(echoed).ShouldBe(
            CanonicalOptions.ToJson(
                Read(argv),
                ResourceLimits.Defaults.WithMaxMemoryFlag("4096").WithTimeoutFlag("42")));
    }

    [Fact]
    public void The_timeout_variable_alone_reaches_the_echo()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        // The control arm, and what makes the test above a precedence assertion rather than a
        // statement that the flag is read at all: a build that ignored RENDLIO_TIMEOUT entirely
        // would satisfy the flag arm exactly as well. --timeout and RENDLIO_TIMEOUT share a unit
        // (FS-12 §5), so the only difference between the two arms is which one won.
        var run = CliRun.With(
            WithVariables((TimeoutVariable, "7")),
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        Options(File.ReadAllBytes(reportPath))[CanonicalOptions.TimeoutSecondsKey]!
            .GetValue<long>()
            .ShouldBe(7L);
    }

    // ---- row 10 continued: the refusal reads every occurrence, deliberately -------------------

    [Theory]
    [InlineData(CliGrammar.StreamToken, "report.json")]
    [InlineData("report.json", CliGrammar.StreamToken)]
    public void A_repeated_report_row_is_refused_with_log_json_wherever_the_stream_sits(
        string first,
        string second)
    {
        using var scratch = new Scratch();

        // FramedReportRefusal reads *every* --report occurrence where ConvertCommand resolves the
        // destination with ValueOf's last one, and the two readings differ on purpose: a refusal
        // has to hold under every candidate FS-10 OPEN-5 ruling for what a repeated row means, and
        // under a first-wins ruling '--report - --report r.json' does put the report on stderr. The
        // stated cost is the first row below — refused although ValueOf would resolve a path — and
        // it is pinned here because it is the line a later change would flip in silence.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            Destination(first),
            CliGrammar.ReportOption,
            Destination(second),
            CliGrammar.LogJsonOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(CliGrammar.LogJsonOption, Case.Sensitive);
        run.Diagnostics.ShouldContain(
            $"{CliGrammar.ReportOption} {CliGrammar.StreamToken}",
            Case.Sensitive,
            "the message quotes the occurrence it means, which is the whole remedy when the other "
            + "occurrence names a path.");
        run.Diagnostics.ShouldNotContain("\"schemaVersion\"", Case.Sensitive);

        Directory.EnumerateFileSystemEntries(scratch.Path).ShouldBeEmpty(
            "a refused command line runs nothing, so neither spelling of the destination is "
            + "written.");

        string Destination(string value) =>
            string.Equals(value, CliGrammar.StreamToken, StringComparison.Ordinal)
                ? value
                : Path.Combine(scratch.Path, value);
    }

    // ---- row 6 continued: the IR destination's own contract -----------------------------------

    [Fact]
    public void The_emit_ir_stream_token_names_a_file_and_not_a_second_stderr()
    {
        using var scratch = new Scratch();
        string dash = Path.Combine(scratch.Path, CliGrammar.StreamToken);

        // FS-10 §2 gives --report's cell "path or `-` (stderr)" and this row's cell "path", and §1
        // reserves stdout for document bytes — so there is no stream this row could name, and `-`
        // is an ordinary file name. That reading is recorded on IrDestination and was held by
        // nothing: a later change that made `-` mean stderr here would break no test, and it would
        // silently stop writing a diagnostic somebody's script reads off disk.
        IrDestination.Refuse(CliGrammar.StreamToken).ShouldBeNull();
        ReportDestination.Refuse(CliGrammar.StreamToken).ShouldBeNull();

        IrDestination.Write(dash, MinimalDocument());

        Directory.EnumerateFiles(scratch.Path).Select(Path.GetFileName).ShouldBe(
            [CliGrammar.StreamToken]);
        File.ReadAllBytes(dash).ShouldBe(
            IrJson.WriteUtf8(MinimalDocument()),
            "FS-08 §6 admits one serializer, and IrDestination.Write reaches it through "
            + "OutputProtocol.WriteIrFile rather than around it.");

        File.Delete(dash);

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.EmitIrOption,
            CliGrammar.StreamToken);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(
            "W1001",
            Case.Sensitive,
            "the token is a destination this build accepts, so the run reaches the input and is "
            + "refused for what the input is rather than for the flag.");
    }

    [Fact]
    public void An_ir_write_failure_is_the_two_types_a_destination_can_raise()
    {
        // The same classification DiagnoseCommandTests holds ReportDestination to, for the flag
        // this front added.
        IrDestination.IsWriteFailure(new IOException()).ShouldBeTrue();
        IrDestination.IsWriteFailure(new UnauthorizedAccessException()).ShouldBeTrue();

        // The carve-out that carries the weight: FS-08 §7 calls an invalid display list an engine
        // bug and FS-10 §4 gives a bug exit 5, and OutputProtocol.WriteIrFile raises
        // InvalidOperationException for exactly that. Classing it as a write failure would tell the
        // user to check a destination that is perfectly good and hide the one failure they cannot
        // act on. IrFormatException is the serializer's own refusal and is not an IOException, so
        // it belongs on the same side.
        IrDestination.IsWriteFailure(new InvalidOperationException()).ShouldBeFalse();
        IrDestination.IsWriteFailure(new IrFormatException("a non-finite coordinate")).ShouldBeFalse();
        IrDestination.IsWriteFailure(new ArgumentException()).ShouldBeFalse();
        IrDestination.IsWriteFailure(new ArgumentOutOfRangeException()).ShouldBeFalse();
    }

    [Fact]
    public void A_run_that_asked_for_no_ir_writes_none_and_a_null_destination_is_refused()
    {
        using var scratch = new Scratch();

        Should.Throw<ArgumentNullException>(() => IrDestination.Refuse(null!));
        Should.Throw<ArgumentNullException>(() => IrDestination.Write("out.ir.json", null!));

        IrDestination.Refuse(string.Empty).ShouldNotBeNull().Message.ShouldContain(
            CliGrammar.EmitIrOption,
            Case.Sensitive,
            "an empty value is a usage error that has to name the row it came from; the parser "
            + "distinguishes a flag that was not passed from one passed with nothing after it.");

        // FS-10 §2 makes --emit-ir a diagnostic a run produces only when it was asked for, and
        // FS-10 §7.1 class 2 keeps it out of the options echo for the same reason: it is an extra
        // artifact of a run, never an input to one. So a null destination is not a default path.
        Should.NotThrow(() => IrDestination.Write(null, MinimalDocument()));

        Directory.EnumerateFileSystemEntries(scratch.Path).ShouldBeEmpty();
    }

    // ---- helpers -----------------------------------------------------------------------------

    /// <summary>A backticked span that looks like an xUnit method name: PascalCase with underscores.</summary>
    /// <remarks>
    /// The lookahead is load-bearing and was added after a false positive with teeth: without it
    /// <c>RENDLIO_MAX_MEMORY</c> matches, so the one section of this README that documents the
    /// FS-12 §5 limit rows could not name the variables those rows read without failing the guard
    /// that section exists for. A name with no lowercase letter in it is a machine identifier, not
    /// a method — this repo's test names all carry one — so requiring one costs no real coverage.
    /// </remarks>
    [GeneratedRegex(@"^(?=[A-Za-z0-9_]*[a-z])[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$")]
    private static partial Regex MethodName();

    /// <summary>Every <c>public void Name(</c> a test file declares.</summary>
    [GeneratedRegex(@"public\s+void\s+([A-Za-z0-9_]+)\s*\(")]
    private static partial Regex Declarations();

    private static string ReadmeText() => File.ReadAllText(
        Path.Combine(
            CliTestPaths.Root,
            "spec",
            "fixtures",
            Fixture.Replace('/', Path.DirectorySeparatorChar),
            "README.md"),
        Encoding.UTF8);

    /// <summary>One <c>## </c> section of a markdown file, without its heading.</summary>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no '{heading}' heading in the fixture README.");

        start += heading.Length;
        int end = markdown.IndexOf("\n## ", start, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    private static string Input(string fixture) => CliTestPaths.FixtureInput(fixture);

    /// <summary>The argv rows 3 and 4 convert under, with the destination they write to.</summary>
    /// <param name="output">Where the document goes.</param>
    /// <returns>The arguments, without the `sheets convert` prefix.</returns>
    /// <remarks>
    /// <c>--reference-date</c> is stated rather than left to <c>CliHost.Today</c>: FS-10 §7.1 hashes
    /// it into the byte form FS-07 §8.2 derives a document id from, so a row that let it default
    /// would pin an id that changes at midnight UTC.
    /// </remarks>
    private static string[] DeterministicArgv(DocumentOutput output) =>
    [
        Input(RenderingWorkbook),
        CliGrammar.ShortOutputOption,
        output.Path,
        CliGrammar.DeterministicOption,
        "--reference-date",
        "2026-08-19",
    ];

    /// <summary>One <c>--deterministic</c> conversion of the rendering workbook.</summary>
    private static CliRun Deterministic(DocumentOutput output) =>
        CliRun.Of(["sheets", CliGrammar.Convert, .. DeterministicArgv(output)]);

    /// <summary>The suite's host with <c>RENDLIO_MAX_MEMORY</c> set, and nothing else.</summary>
    /// <remarks>
    /// A value on the host rather than <c>Environment.SetEnvironmentVariable</c>: that call is
    /// process-wide, xUnit runs this class beside every other in the assembly, and a memory cap
    /// written there would hand them exit 4 for an expected 3.
    /// </remarks>
    private static CliHost Capped(string bytes) => WithVariables((MemoryVariable, bytes));

    /// <summary>The suite's host with a stated set of FS-12 §5 variables, and nothing else.</summary>
    /// <param name="variables">The variables this run can see, by name.</param>
    /// <returns>The host.</returns>
    /// <remarks>
    /// The general form of <see cref="Capped(string)"/>, for the rows that need a second variable:
    /// FS-10 §7's precedence has to be read against a variable that really was set, and the two
    /// limit rows do not share one.
    /// </remarks>
    private static CliHost WithVariables(params (string Name, string Value)[] variables) =>
        CliRun.Host with
        {
            Environment = name => variables
                .Where(variable => string.Equals(variable.Name, name, StringComparison.Ordinal))
                .Select(static variable => variable.Value)
                .FirstOrDefault(),
        };

    /// <summary>
    /// The smallest display list FS-08 admits: one page, one fill, no font table and no images.
    /// </summary>
    /// <remarks>
    /// Enough for the destination rows here, which are about *where* the IR goes. What the bytes
    /// are is <c>OutputProtocolIrFileTests</c>' subject and the <c>IR/</c> fixtures', and this one
    /// carries no text op precisely so it needs nothing from either.
    /// </remarks>
    private static DocumentIr MinimalDocument() => new(
        IrJson.IrVersion,
        new IrMeta(
            "0.0.0",
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            Deterministic: true,
            Title: null),
        [],
        [],
        [
            new IrPage(
                200.0,
                100.0,
                [new IrFillRectOp(new IrRect(0.0, 0.0, 200.0, 100.0), 0xFFFFFFFFu)]),
        ]);

    /// <summary>Reads a command line that FS-10 §2 admits.</summary>
    private static ConvertOptions Read(params string[] argv)
    {
        ConvertOptionsReader.TryRead(
            Parse(argv),
            CliRun.Host,
            out ConvertOptions? options,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return options!;
    }

    private static ParsedCommandLine Parse(string[] argv)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            argv,
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }

    /// <summary>The run's FS-10 §7.1 canonical options, in the byte form FS-07 §8.2 hashes.</summary>
    private static string Echo(ConvertOptions options) =>
        CanonicalOptions.ToJson(options, ResourceLimits.Defaults);

    private static JsonObject Parse(byte[] json) =>
        JsonNode.Parse(json)!.AsObject();

    private static JsonObject Options(byte[] report) =>
        Parse(report)["options"]!.AsObject();

    /// <summary>A directory of its own, so "nothing was written" is a statement about all of it.</summary>
    private sealed class Scratch : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("rendlio-determinism-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
