using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Engine;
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
/// The fixture's input is deliberately not a workbook (see its README §Intent). Every row below
/// that needs a run with a verdict of its own needs a <em>terminal condition</em>, because in this
/// build an input the engine accepts is refused afterwards with FS-10 §2's "not available in this
/// build" and writes neither document nor report.
/// </para>
/// </remarks>
public sealed partial class ConvertDeterminismLimitsTests
{
    private const string Fixture = "PARSE/cli-deterministic";

    /// <summary>A workbook the engine accepts — the other side of the report rule below.</summary>
    private const string AcceptedWorkbook = "PARSE/workbook-sheets";

    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();
    private static readonly int ResourceLimit = ReportStatus.ResourceLimit.ToExitCode();

    private static string MemoryVariable =>
        ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable;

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
    public void A_run_this_build_refuses_after_accepting_the_input_writes_no_report()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(AcceptedWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("not available in this build");

        File.Exists(reportPath).ShouldBeFalse(
            "FS-10 §4's scripting contract is that exit <= 2 means the document exists. This build "
            + "writes none, so a report claiming `success` would be the one lie the report exists "
            + "to prevent — ConvertCommand.Publish suppresses exactly that report and no other.");
    }

    [Fact]
    public void A_refusal_that_swallows_a_requested_report_says_so_on_stderr()
    {
        using var scratch = new Scratch();
        string reportPath = Path.Combine(scratch.Path, "report.json");

        var asked = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(AcceptedWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.ReportOption,
            reportPath);

        // FS-00 §3 R2 records a deviation at the moment of decision, and there is no report to
        // record this one in — it is the report that is missing. So stderr is the only place it can
        // go, and a user who named a destination and finds nothing there is owed the reason.
        asked.Diagnostics.ShouldContain("No report was written");
        asked.Diagnostics.ShouldContain(reportPath, Case.Sensitive);

        var silent = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(AcceptedWorkbook),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"));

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
    public void A_usable_emit_ir_path_is_accepted_and_writes_nothing_in_this_build()
    {
        using var scratch = new Scratch();

        // The other half of the row above, and the reason it is here: an up-front check that
        // refused every path would be indistinguishable from one that refused none. This build has
        // no DocumentIr to serialize — Rendlio.Layout publishes ILayoutEngine with no
        // implementation — so the run reaches the input and is refused for what the input is, and
        // the IR path stays empty. OutputProtocolIrFileTests owns the writer itself.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            Input(Fixture),
            CliGrammar.ShortOutputOption,
            Path.Combine(scratch.Path, "out.pdf"),
            CliGrammar.EmitIrOption,
            Path.Combine(scratch.Path, "out.ir.json"));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("W1001", Case.Sensitive);
        Directory.EnumerateFileSystemEntries(scratch.Path).ShouldBeEmpty();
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
        var none = CliVerbosity.From(Parse(["in.xlsx", "-o", "out.pdf"]));
        none.ShouldBe(CliVerbosity.Default);

        var both = CliVerbosity.From(Parse(
            ["in.xlsx", "-o", "out.pdf", CliGrammar.QuietOption, CliGrammar.VerboseOption]));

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
    public void The_pending_rows_are_exactly_the_ones_this_build_cannot_write()
    {
        // The same probe CliExitCodeLadderTests runs on its own README, for this fixture's table:
        // rows 3 and 4 want two PDFs to compare and a /ID to read, and row 5 wants a DocumentIr the
        // convert path could hand to the writer. All three arrive with LAYOUT and the emitter.
        bool noLayoutEngine = !Sources(Path.Combine(CliTestPaths.Root, "src", "Rendlio.Layout")).Any(
            static file => File.ReadAllText(file, Encoding.UTF8).Contains(": ILayoutEngine", StringComparison.Ordinal));

        bool noEmitter = !Sources(Path.Combine(CliTestPaths.Root, "src", "Rendlio.Render.Pdf")).Any(
            static file => File.ReadAllText(file, Encoding.UTF8).Contains(": IPdfEmitter", StringComparison.Ordinal));

        string readme = File.ReadAllText(
            Path.Combine(
                CliTestPaths.Root,
                "spec",
                "fixtures",
                Fixture.Replace('/', Path.DirectorySeparatorChar),
                "README.md"),
            Encoding.UTF8);

        int pending = readme.Split("**pending**", StringSplitOptions.None).Length - 1;

        (noLayoutEngine && noEmitter).ShouldBe(
            pending == 2,
            "the fixture README marks two rows pending outright because this tree has no layout "
            + "implementation and no PDF emitter. One of those two facts has changed and the other "
            + "has not: either a stage landed and rows 3-5 are now assertable, or the README was "
            + "edited without them being.");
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

    // ---- helpers -----------------------------------------------------------------------------

    /// <summary>A backticked span that looks like an xUnit method name: PascalCase with underscores.</summary>
    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$")]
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

    /// <summary>A project's committed C#, without the two build trees the compiler writes into.</summary>
    private static IEnumerable<string> Sources(string project) => Directory
        .EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
        .Where(static file =>
            !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    private static string Input(string fixture) => CliTestPaths.FixtureInput(fixture);

    /// <summary>The suite's host with <c>RENDLIO_MAX_MEMORY</c> set, and nothing else.</summary>
    /// <remarks>
    /// A value on the host rather than <c>Environment.SetEnvironmentVariable</c>: that call is
    /// process-wide, xUnit runs this class beside every other in the assembly, and a memory cap
    /// written there would hand them exit 4 for an expected 3.
    /// </remarks>
    private static CliHost Capped(string bytes) => CliRun.Host with
    {
        Environment = name =>
            string.Equals(name, MemoryVariable, StringComparison.Ordinal) ? bytes : null,
    };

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
