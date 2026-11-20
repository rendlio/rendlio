using System.Text;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-exitcodes-ladder</c> — FS-10 §4's exit-code table, observed on the
/// built binary.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's README carries the whole ladder, one row per code 0–4, and says which rows this
/// tree can serve. Two can: <b>exit 3</b> (the input is not a workbook) and <b>exit 4</b> (a
/// resource limit trips). Both end before layout and emit, which is what has always made them
/// independent of the composition. Rows 0, 1 and 2 all end "output written" and each needs a
/// workbook of its own — a clean one, one requesting Calibri, one carrying a chart — which is what
/// they now wait on and all they wait on: <c>convert</c> writes documents as of RE-992, and
/// <see cref="An_accepted_workbook_reaches_the_pipeline_and_takes_the_zero_page_fallback"/> drives
/// the whole pipeline through this command over a workbook that needs none of the three.
/// <see cref="The_pending_rows_wait_on_their_three_workbooks_and_not_on_the_composition"/> holds
/// the README's table against that, so a row and its stated reason cannot move apart.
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
public sealed class CliExitCodeLadderTests
{
    /// <summary>The fixture, as FS-00 §7 spells a fixture id.</summary>
    private const string Fixture = "PARSE/cli-exitcodes-ladder";

    /// <summary>
    /// A workbook this engine accepts, for the row that drives the whole pipeline: three empty
    /// worksheets, a chartsheet, a dialogsheet and a macro sheet, so it paginates to nothing.
    /// </summary>
    private const string AcceptedWorkbook = "PARSE/workbook-sheets";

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

    [Fact]
    public void The_exit_3_row_returns_3_and_says_what_and_the_remedy()
    {
        using var output = new LadderOutput();
        BinaryRun run = Convert(output);

        run.ExitCode.ShouldBe(
            InvalidInput,
            $"'{Fixture}' is not a workbook, so FS-09 §4 resolves 'invalid-input' and FS-10 §4 "
            + $"gives that exit {InvalidInput}. Got: {output.Describe(run)}");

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
        BinaryRun run = Convert(output, cap: OneByteCap);

        run.ExitCode.ShouldBe(
            ResourceLimit,
            "a one-byte cap is passed at the first governor checkpoint, so FS-09 §4 resolves "
            + $"'resource-limit' — which outranks the 'invalid-input' the same bytes give without "
            + $"the cap. Got: {output.Describe(run)}");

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

        _ = Convert(output, cap: OneByteCap);

        File.Exists(output.Path).ShouldBeFalse(
            $"FS-10 §4's exit-4 row deletes partial outputs, and '{output.Path}' is still there.");

        File.Exists(PartialOutputScope.PartialPathFor(output.Path)).ShouldBeFalse(
            "FS-12 §10.3 promises no leftover rather than usually no leftover, so the "
            + $"'{PartialOutputScope.PartialSuffix}' sibling must be gone as well. The deletion "
            + "mechanics are pinned by PartialOutputScopeTests; this is the observable absence.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OneByteCap)]
    public void Neither_live_row_puts_a_byte_on_standard_output(string? cap)
    {
        using var output = new LadderOutput();
        BinaryRun run = Convert(output, cap);

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1 reserves stdout for document bytes under '-o -'. Neither of these rows "
            + "writes a document, and a byte here corrupts a piped conversion.");

        byte[] outside = [.. run.StandardError.Where(static value => value > LastAscii).Distinct()];
        outside.ShouldBeEmpty(
            $"{outside.Length} non-ASCII byte value(s) on stderr: a published apphost encodes "
            + "redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux "
            + "(docs/DEVELOPMENT.md §6 row 5), so those read as mojibake on one of them.");
    }

    [Theory]
    [InlineData(null, InvalidInput)]
    [InlineData(OneMegabyteCap, ResourceLimit)]
    public void The_process_exit_code_is_the_reports_own_result_exitCode(string? cap, int expected)
    {
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        // In process, because the claim is about the report object and not about a stream: FS-09
        // §2's result.exitCode, FS-10 §4's process exit code and FS-09 §4's ladder are one value,
        // and a `--report` consumer reading a code the process did not return is the whole reason
        // that matters. The cap arrives on the command line rather than in the environment — see
        // the class remarks for why that is not a preference.
        ParsedCommandLine commandLine = Parse(output, cap: cap);
        ConvertOutcome outcome = ConvertCommand.Run(
            diagnostics,
            commandLine,
            Bind(commandLine),
            Unlicensed(),
            CliRun.Host);

        outcome.ExitCode.ShouldBe(expected);
        outcome.Report.ShouldNotBeNull(
            "a run that reached a terminal condition produced a report — FS-12 §10.4 makes that "
            + "unconditional.");
        outcome.Report.Result.ExitCode.ShouldBe(
            outcome.ExitCode,
            "FS-09 §2's result.exitCode and the code the process returns are one value.");
        outcome.Report.Input.FileName.ShouldBe(
            "input.xlsx",
            "FS-09 §2 omits input.fileName for stdin and for nothing else, so a file input carries "
            + "the name it was given.");
    }

    [Fact]
    public void An_unlicensed_run_carries_W9001_with_severity_warn_and_echoes_evaluation()
    {
        // FS-15 §12's half of the ladder, and the reason the exit-0 row cannot be reached by an
        // unlicensed run at all: W9001 is severity `warn`, FS-09 §4 puts *any* warnings-array entry
        // above `success`, so a watermarked conversion "exits 1 at best, never 0 — deliberate, so
        // pipelines notice they are unlicensed". Asserted on a live row because the clean rows
        // cannot be written yet; what the warning does to a clean run's code is arithmetic on the
        // same ladder, and the fixture README carries it.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ParsedCommandLine commandLine = Parse(output);
        ConvertOutcome outcome = ConvertCommand.Run(
            diagnostics,
            commandLine,
            Bind(commandLine),
            Unlicensed(),
            CliRun.Host);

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
        // What replaced the interim refusal, and it is the same shape of claim: a workbook this
        // engine accepts is now driven through FS-00 §3's whole pipeline, and the code it gets is
        // the run's own rather than the build's. `PARSE/workbook-sheets` is three empty worksheets
        // plus a chartsheet, a dialogsheet and a macro sheet, so LAYOUT paginates it to nothing and
        // FS-10 OPEN-19's documented fallback is what answers — exit 3, "no sheet has printable
        // content", and no document. Which is also what makes it the right input here: it reaches
        // the end of the pipeline without needing a licence this binary trusts, so the whole
        // composition is exercised by a row that is live today.
        //
        // The two facts that distinguish this from the refusal it replaced: the run has a report
        // (FS-12 §10.4), and the report's own verdict is what the process returns.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ParsedCommandLine commandLine = Parse(output, input: CliTestPaths.FixtureInput(AcceptedWorkbook));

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
    public void The_pending_rows_wait_on_their_three_workbooks_and_not_on_the_composition()
    {
        // The README's table still marks rows 0-2 pending, and the reason changed: the composition
        // exists and `convert` writes a document (see the test above), so what those rows wait on is
        // the three workbooks RE-993 brings — plus, for row 0, a licence this binary trusts
        // (FS-15 §17 OPEN-1), which is RE-994's.
        //
        // Held against the tree so the count and the reason cannot drift apart: the day RE-993 moves
        // a row this reds, and the day someone marks a fourth row pending it reds too.
        string readme = File.ReadAllText(ReadmePath, Encoding.UTF8);

        int pending = readme.Split("**pending**", StringSplitOptions.None).Length - 1;

        pending.ShouldBe(
            3,
            "rows 0, 1 and 2 all end 'output written' and each needs a workbook of its own — a "
            + "clean one, one requesting Calibri, one carrying a chart. Rows 3 and 4 terminate "
            + "before layout and are live.");

        readme.ShouldContain(
            "RE-993",
            Case.Sensitive,
            "the pending rows name the change that lands them, so a reader of this table can find "
            + "it rather than inferring that nothing is happening.");

        readme.ShouldNotContain(
            "needs LAYOUT + EMIT",
            Case.Sensitive,
            "both stages exist and `convert` composes them. A row still saying so would send a "
            + "reader looking for the front that landed here.");
    }

    /// <summary>Spawns the binary on the fixture's exit-3/exit-4 row.</summary>
    private static BinaryRun Convert(LadderOutput output, string? cap = null) => CliBinary.Spawn(
        ["sheets", CliGrammar.Convert, InputPath, CliGrammar.ShortOutputOption, output.Path],
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable] = cap,
        });

    /// <summary>The same command line, parsed, for the in-process assertions.</summary>
    /// <param name="output">Where the run is told to write.</param>
    /// <param name="input">The input to name, or null for the fixture's own.</param>
    /// <param name="cap">A <c>--max-memory</c> value in megabytes, or null to pass no flag.</param>
    private static ParsedCommandLine Parse(LadderOutput output, string? input = null, string? cap = null)
    {
        string[] argv = cap is null
            ? [input ?? InputPath, CliGrammar.ShortOutputOption, output.Path]
            : [input ?? InputPath, CliGrammar.ShortOutputOption, output.Path, ResourceLimits.MaxMemoryFlag, cap];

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

    private static string InputPath { get; } = CliTestPaths.FixtureInput(Fixture);

    /// <summary>The fixture README this suite holds the pending-row count of.</summary>
    private static string ReadmePath { get; } = Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Fixture.Replace('/', Path.DirectorySeparatorChar),
        "README.md");

    /// <summary>
    /// A destination for a run that must not write one, in a directory of its own so that "no
    /// output and no partial file" is a statement about an empty directory rather than about two
    /// names somebody remembered to check.
    /// </summary>
    private sealed class LadderOutput : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-ladder-").FullName;

        /// <summary>Where the run is told to write.</summary>
        internal string Path => System.IO.Path.Combine(_directory, "out.pdf");

        /// <summary>A failure message naming the code and what the binary said.</summary>
        internal string Describe(BinaryRun run) =>
            $"exit {run.ExitCode}, stderr: {run.Diagnostics.Trim()}, "
            + $"directory: [{string.Join(", ", Directory.EnumerateFileSystemEntries(_directory).Select(System.IO.Path.GetFileName))}]";

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
