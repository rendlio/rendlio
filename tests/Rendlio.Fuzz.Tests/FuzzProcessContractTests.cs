using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The command surface as <c>.github/workflows/fuzz-nightly.yml</c> and <c>afl-fuzz</c> actually
/// invoke it: a separate process, launched as <c>dotnet Rendlio.Fuzz.dll …</c>.
/// </summary>
/// <remarks>
/// <para><see cref="FuzzCommandLineTests"/> drives the same surface in-process through
/// <c>Program.Run</c>, which is faster and sees the exact bytes — but it cannot see the half of
/// the contract that only exists once there is a process: that the project really is an
/// executable with a runtime config beside it, that <c>Main</c> is wired to <c>Run</c>, that the
/// exit code reaches the shell (AFL and the workflow both branch on it), that the UTF-8 console
/// encoding survives, and that the no-argument-file form reads stdin at all. That last one is the
/// form AFL uses for the entire nightly run and it is unreachable in-process: SharpFuzz opens the
/// standard input handle, not <see cref="Console.In"/>, and a test host's stdin is not ours to
/// consume.</para>
/// <para>Each test costs one process launch, so the set is deliberately small: one clean seed per
/// target, the two stdin shapes, and the three ways the harness refuses to run.</para>
/// </remarks>
public class FuzzProcessContractTests
{
    /// <summary>How long a single invocation may take before the harness is considered hung.</summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>
    /// The muxer that launched this test host, so the child resolves the same global.json-pinned
    /// SDK. Falls back to PATH when the SDK did not export it — the approach
    /// <c>Rendlio.Cli.Tests/BuildOutputPathTests</c> uses.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>One clean seed per target — the reproduction command the workflow runs per seed.</summary>
    public static TheoryData<string, string> CleanSeedPerTarget { get; } = new()
    {
        { "OoxmlPackage", "minimal-workbook.xlsx" },
        { "WorkbookXml", "minimal-workbook.xml" },
        { "SheetXml", "minimal-sheet1.xml" },
        { "StylesXml", "minimal-styles.xml" },
        { "SharedStrings", "minimal-sharedStrings.xml" },

        // Worth its launch even though the set is deliberately small: it is the one target whose
        // seed is not a text-ish part but UTF-16LE bytes, so it is the one where a stray
        // BOM, an encoding conversion or a console-encoding mishap between the file and the
        // engine would change what is compiled — and none of that exists in-process.
        { "NumberFormatParser", "four-section-numeric.fmt" },
    };

    [Theory]
    [MemberData(nameof(CleanSeedPerTarget))]
    public void The_reproduction_command_runs_one_input_and_exits_clean(string target, string seed)
    {
        // Verbatim the shape of fuzz-nightly.yml's smoke-test and triage steps:
        //   dotnet fuzz-bin/Rendlio.Fuzz.dll <Target> <file>
        Result result = Invoke([target, Seed(target, seed)]);

        result.Exit.ShouldBe(0, result.Diagnostic);
        result.Error.ShouldBeEmpty();
        result.Out.Trim().ShouldStartWith(target + ": ");
    }

    [Fact]
    public void The_reproduction_command_reports_a_refusal_without_failing_the_process()
    {
        // FS-12: a guard refusing hostile input is the specified behaviour, not a finding. If this
        // ever exited non-zero, the workflow's per-seed smoke test would fail every night on a
        // corpus that is doing exactly what it was chosen to do.
        Result result = Invoke(["OoxmlPackage", Seed("OoxmlPackage", "traversal-part-names.xlsx")]);

        result.Exit.ShouldBe(0, result.Diagnostic);
        result.Out.ShouldContain("refused as declared");
        result.Out.ShouldContain("W8005");
    }

    [Fact]
    public void Non_ascii_in_the_outcome_line_survives_the_process_boundary()
    {
        // Program.Main pins Console.OutputEncoding to UTF-8 for exactly this: a Windows console on
        // a legacy code page transliterates the em dash and the section sign, and a triage log
        // that no longer contains the FS's own characters stops matching the FS text.
        Result refusal = Invoke(["SheetXml", Seed("SheetXml", "doctype-sheet1.xml")]);
        Result list = Invoke(["--list"]);

        refusal.Out.ShouldContain("—", customMessage: refusal.Diagnostic);
        list.Out.ShouldContain("§", customMessage: list.Diagnostic);
    }

    [Fact]
    public void The_no_file_form_reads_the_input_from_stdin()
    {
        // The form afl-fuzz drives for the whole nightly run. Without an AFL shared-memory id in
        // the environment SharpFuzz runs the target once over stdin and returns, which is what
        // makes a piped seed a usable smoke test on a machine with no AFL at all.
        Result clean = Invoke(["WorkbookXml"], stdinFile: Seed("WorkbookXml", "minimal-workbook.xml"));

        clean.Exit.ShouldBe(0, clean.Diagnostic);

        // Nothing on stdout: under AFL the fuzzing loop must not narrate, and this is also what
        // separates the two forms — only the reproduction form describes what it did.
        clean.Out.ShouldBeEmpty();
    }

    [Fact]
    public void The_no_file_form_treats_a_refused_input_and_an_empty_input_as_handled()
    {
        Result hostile = Invoke(["SheetXml"], stdinFile: Seed("SheetXml", "doctype-sheet1.xml"));
        Result empty = Invoke(["OoxmlPackage"], stdinFile: EmptyInput());

        // Both are inputs AFL will produce by the thousand. Either one exiting non-zero would be
        // read as a crash and would bury the queue in false findings.
        hostile.Exit.ShouldBe(0, hostile.Diagnostic);
        empty.Exit.ShouldBe(0, empty.Diagnostic);
    }

    [Fact]
    public void An_unknown_target_exits_two_rather_than_fuzzing_something_else()
    {
        // The workflow substitutes its matrix value verbatim. A matrix that drifts from the
        // registry has to stop the job, and the exit code is the only thing the shell sees.
        Result result = Invoke(["NoSuchTarget"]);

        result.Exit.ShouldBe(2, result.Diagnostic);
        result.Error.ShouldContain("unknown target 'NoSuchTarget'");
    }

    [Fact]
    public void A_misconfigured_limit_override_exits_two_with_the_variable_named()
    {
        // FS-12 §5 puts an unparseable RENDLIO_MAX_* on the usage-error side of the line. Set on
        // the CHILD only: the value is process-global, and mutating the test host's environment
        // would leak into whatever else xUnit is running at that moment.
        Result result = Invoke(
            ["WorkbookXml", Seed("WorkbookXml", "minimal-workbook.xml")],
            environment: ("RENDLIO_MAX_XML_DEPTH", "not-a-number"));

        result.Exit.ShouldBe(2, result.Diagnostic);
        result.Error.ShouldContain("RENDLIO_MAX_XML_DEPTH");
    }

    [Fact]
    public void An_override_the_environment_sets_is_honoured_by_the_replay()
    {
        // The other half: the harness resolves the FS-12 §5 registry from its own environment, so
        // a reproduction run can be narrowed to the limit under investigation. A depth cap of 1
        // turns the clean seed into a W8010 refusal — which also proves the limits are read at
        // all, rather than Defaults being used and the environment quietly ignored.
        Result result = Invoke(
            ["WorkbookXml", Seed("WorkbookXml", "minimal-workbook.xml")],
            environment: ("RENDLIO_MAX_XML_DEPTH", "1"));

        result.Exit.ShouldBe(0, result.Diagnostic);
        result.Out.ShouldContain("W8010");
    }

    /// <summary>An absolute path to a committed seed.</summary>
    /// <param name="target">The target directory.</param>
    /// <param name="seed">The file name.</param>
    /// <returns>The absolute path.</returns>
    private static string Seed(string target, string seed)
    {
        string path = RepoTree.Absolute($"{RepoTree.SeedsDirectory}/{target}/{seed}");
        File.Exists(path).ShouldBeTrue($"Seed '{target}/{seed}' has moved — update this test.");
        return path;
    }

    /// <summary>A zero-byte file, for the empty input AFL reaches within seconds.</summary>
    /// <returns>Its path, under the test host's temp directory.</returns>
    private static string EmptyInput()
    {
        string path = Path.Combine(Path.GetTempPath(), "rendlio-fuzz-empty-input");
        File.WriteAllBytes(path, []);
        return path;
    }

    /// <summary>What one invocation of the harness produced.</summary>
    /// <param name="Exit">The process exit code.</param>
    /// <param name="Out">Everything on stdout.</param>
    /// <param name="Error">Everything on stderr.</param>
    /// <param name="Command">The command line, for a failure message.</param>
    private sealed record Result(int Exit, string Out, string Error, string Command)
    {
        /// <summary>Everything a failing assertion needs to be actionable.</summary>
        internal string Diagnostic =>
            Command + Environment.NewLine
                + "exit " + Exit.ToString(CultureInfo.InvariantCulture) + Environment.NewLine
                + "stdout: " + Out + Environment.NewLine
                + "stderr: " + Error;
    }

    /// <summary>Runs the published harness as its own process.</summary>
    /// <param name="args">Arguments after the assembly path.</param>
    /// <param name="stdinFile">A file to pipe to the child's stdin, or null to close it empty.</param>
    /// <param name="environment">One variable to set on the child only.</param>
    /// <returns>The outcome.</returns>
    private static Result Invoke(
        string[] args,
        string? stdinFile = null,
        (string Name, string Value)? environment = null)
    {
        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = RepoTree.Root(),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // The child pins its own Console.OutputEncoding to UTF-8; decode it the same way or
            // the non-ASCII assertions above would be measuring this process instead.
            StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            UseShellExecute = false,
        };

        startInfo.ArgumentList.Add(HarnessAssembly.Value);
        foreach (string arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        // Never inherited: a RENDLIO_* variable on the developer's machine must not be able to
        // change a verdict here, and the two environment tests above set their own.
        foreach (string inherited in RendlioVariables())
        {
            startInfo.Environment.Remove(inherited);
        }

        if (environment is { } variable)
        {
            startInfo.Environment[variable.Name] = variable.Value;
        }

        string command = DotnetHost + " " + string.Join(' ', startInfo.ArgumentList)
            + (stdinFile is null ? string.Empty : " < " + stdinFile);

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{command}'.");

        // Seeds are under 2 KB and the harness writes at most a few lines, so both directions fit
        // inside the pipe buffers: write stdin to completion, close it, then drain.
        using (Stream input = process.StandardInput.BaseStream)
        {
            if (stdinFile is not null)
            {
                using FileStream seed = File.OpenRead(stdinFile);
                seed.CopyTo(input);
            }
        }

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();

        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"'{command}' did not exit — killed after the patience window.");
        }

        return new Result(process.ExitCode, stdout, stderr, command);
    }

    /// <summary>Every FS-12 §5 override variable, plus the sandbox switch.</summary>
    /// <returns>The names to strip from the child's environment.</returns>
    private static IEnumerable<string> RendlioVariables() =>
        Environment.GetEnvironmentVariables()
            .Keys
            .Cast<string>()
            .Where(name => name.StartsWith("RENDLIO_", StringComparison.Ordinal));

    /// <summary>
    /// The harness assembly, in the output tree the solution build wrote. Resolved by walking the
    /// layout rather than by string substitution, so a moved project fails with a readable message
    /// instead of pointing at a path that happens to exist.
    /// </summary>
    private static readonly Lazy<string> HarnessAssembly = new(static () =>
    {
        // bin/<Configuration>/<TFM>/ — pinned repo-wide by Directory.Build.props (FS-00 §5), which
        // is what lets this suite assume the sibling project's output sits beside its own. Both
        // projects are net10.0 and both are in rendlio.sln, so Configuration and TFM are shared.
        DirectoryInfo tfm = Up(new DirectoryInfo(AppContext.BaseDirectory), 0);
        DirectoryInfo configuration = Up(tfm, 1);
        DirectoryInfo bin = Up(tfm, 2);
        DirectoryInfo project = Up(tfm, 3);
        DirectoryInfo tests = Up(tfm, 4);

        bin.Name.ShouldBe("bin", $"Unexpected output layout under '{AppContext.BaseDirectory}'.");
        project.Name.ShouldBe("Rendlio.Fuzz.Tests");

        string assembly = Path.Combine(
            tests.FullName,
            "Rendlio.Fuzz",
            bin.Name,
            configuration.Name,
            tfm.Name,
            "Rendlio.Fuzz.dll");

        File.Exists(assembly).ShouldBeTrue(
            $"'{assembly}' is missing. Rendlio.Fuzz is a ProjectReference of this suite, so a "
                + "solution build or a plain `dotnet test` of this project writes it — a --no-build "
                + "run against a different Configuration would not.");

        return assembly;
    });

    /// <summary>Walks up from a directory, failing readably rather than dereferencing null.</summary>
    /// <param name="start">Where to start.</param>
    /// <param name="levels">How many parents to climb.</param>
    /// <returns>The ancestor.</returns>
    /// <exception cref="InvalidOperationException">The tree is shallower than expected.</exception>
    private static DirectoryInfo Up(DirectoryInfo start, int levels)
    {
        DirectoryInfo current = start;
        for (int level = 0; level < levels; level++)
        {
            current = current.Parent
                ?? throw new InvalidOperationException(
                    $"'{start.FullName}' has no ancestor {levels.ToString(CultureInfo.InvariantCulture)} level(s) up.");
        }

        return current;
    }
}
