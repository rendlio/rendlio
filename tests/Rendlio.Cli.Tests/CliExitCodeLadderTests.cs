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
/// resource limit trips). Both end before layout and emit, which is why they are true of an engine
/// whose <c>ILayoutEngine</c> has no implementation and whose <c>Rendlio.Render.Pdf</c> holds no
/// code. Rows 0, 1 and 2 all end "output written" and arrive with the fronts that can write one;
/// <see cref="The_pending_rows_are_exactly_the_ones_this_build_cannot_write"/> holds the README's
/// table against the tree so neither can move without the other.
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
            Bind(commandLine) with { LicenseMode = LicenseModes.For(Unlicensed()) },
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
    public void An_accepted_input_still_refuses_because_this_build_writes_no_document()
    {
        // The third branch, and the one that keeps the two above honest: a workbook this engine
        // accepts reaches the end of input acceptance and is refused anyway, with no report at
        // all. A report claiming `success` for a run that wrote nothing would break FS-10 §4's
        // scripting contract — exit <= 2 means the document exists.
        using var output = new LadderOutput();
        using var diagnostics = new StringWriter();

        ParsedCommandLine commandLine = Parse(output, input: Path.Combine(
            CliTestPaths.Root,
            "spec",
            "fixtures",
            "PARSE",
            "workbook-sheets",
            "input.xlsx"));

        ConvertOutcome outcome = ConvertCommand.Run(
            diagnostics,
            commandLine,
            Bind(commandLine),
            Unlicensed(),
            CliRun.Host);

        outcome.ExitCode.ShouldBe(InvalidInput);
        outcome.Report.ShouldBeNull(
            "a refusal is not a conversion, so FS-09 §1 gives it no report — and a report that "
            + "said `success` here would be the one lie the report exists to prevent.");
        diagnostics.ToString().ShouldContain("not available in this build");
        File.Exists(output.Path).ShouldBeFalse();
    }

    [Fact]
    public void The_pending_rows_are_exactly_the_ones_this_build_cannot_write()
    {
        // The README's table says rows 0-2 are pending because nothing in this tree writes a
        // document. That claim is about the tree, so it is checked against the tree: the day an
        // emitter lands, this test reds and the README has to be brought with it rather than
        // quietly outliving its reason.
        string layout = Path.Combine(CliTestPaths.Root, "src", "Rendlio.Layout");
        string emit = Path.Combine(CliTestPaths.Root, "src", "Rendlio.Render.Pdf");

        bool noLayoutEngine = !Sources(layout).Any(
            static file => File.ReadAllText(file, Encoding.UTF8).Contains(": ILayoutEngine", StringComparison.Ordinal));

        // Symmetrical with the layout probe, and it has to be: `src/Rendlio.Render.Pdf` stopped
        // being empty when FS-07 §1's contract and its playback driver landed, and neither writes
        // a byte of PDF. What makes rows 0-2 assertable is an *implementation* of the seam, so the
        // probe asks for one rather than for the presence of source.
        bool noEmitter = !Sources(emit).Any(
            static file => File.ReadAllText(file, Encoding.UTF8).Contains(": IPdfEmitter", StringComparison.Ordinal));

        string readme = File.ReadAllText(
            Path.Combine(CliTestPaths.Root, "spec", "fixtures", "PARSE", "cli-exitcodes-ladder", "README.md"),
            Encoding.UTF8);

        int pending = readme.Split("**pending**", StringSplitOptions.None).Length - 1;

        (noLayoutEngine && noEmitter).ShouldBe(
            pending == 3,
            "the fixture README marks three ladder rows pending because this tree has no layout "
            + "implementation and no PDF emitter. One of those two facts has changed and the other "
            + "has not: either a stage landed and rows 0-2 are now assertable, or the README was "
            + "edited without them being.");
    }

    /// <summary>A project's committed C#, without the two build trees the compiler writes into.</summary>
    private static IEnumerable<string> Sources(string project) => Directory
        .EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
        .Where(static file => !Built().Any(tree => file.Contains(tree, StringComparison.OrdinalIgnoreCase)));

    private static string[] Built() =>
    [
        $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
        $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
    ];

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

        return options!;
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

    private static string InputPath { get; } = Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Fixture.Replace('/', Path.DirectorySeparatorChar),
        "input.xlsx");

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
