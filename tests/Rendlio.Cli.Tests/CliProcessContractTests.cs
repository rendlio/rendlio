using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §1's stream discipline and FS-10 §4's exit codes, observed on the built binary — a real
/// process, its real exit status, and the bytes it actually put on each stream.
/// <para>
/// Every other test in this project drives <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter)"/> in process with a
/// <see cref="StringWriter"/>, which is the right place to assert routing and is blind to exactly
/// two things:
/// </para>
/// <list type="number">
/// <item>
/// <b>The exit code the process returns.</b> <c>Program.cs</c> is one statement —
/// <c>return RendlioCli.Run(args, Console.Error);</c> — and dropping the <c>return</c> from it
/// still compiles, because a call is a valid top-level statement. The binary would then exit 0 for
/// every usage error FS-10 §4 gives exit 3, and the whole in-process suite would stay green,
/// because none of it ever asks the process what it returned.
/// </item>
/// <item>
/// <b>The bytes on the wire.</b> A <see cref="StringWriter"/> records characters. FS-10 §1's
/// promise is that <b>stdout carries no bytes at all</b> unless a document is being written, and
/// <c>docs/DEVELOPMENT.md</c> §6 row 5 makes the encoding of redirected stderr differ between
/// the two platforms this repo gates on. Both are facts about a process and cannot be observed
/// from inside one.
/// </item>
/// </list>
/// <para>
/// So this file is deliberately thin: it spawns the built binary for a handful of invocations and
/// asserts the process-level half, leaving every claim about <em>what</em> is printed to the
/// in-process tests that can make it precisely.
/// </para>
/// </summary>
public sealed class CliProcessContractTests
{
    /// <summary>Exit 0 — FS-09 §4's success row, which <c>--version</c> takes.</summary>
    private const int Ok = 0;

    /// <summary>Exit 3 — FS-10 §4's invalid usage.</summary>
    private const int InvalidUsage = 3;

    /// <summary>The last character of ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5).</summary>
    private const byte LastAscii = 0x7F;

    /// <summary>
    /// One invocation per branch of the grammar that this build can answer without touching a
    /// file: the banner both ways, each class of usage error, and an interim refusal.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The <c>convert</c> lines that get past the grammar name an input that is not there, so the
    /// whole set still writes nothing and reads nothing but a directory entry: safe to run inside
    /// <c>dotnet test</c>. The rows that do reach a conversion are <c>CliExitCodeLadderTests</c>',
    /// where the fixture says which file and the assertions say what must not be left behind.
    /// </para>
    /// <para>
    /// The exception is the <c>-</c> row, which reads standard input to end of file (FS-10 §2) — it
    /// is here because it is a branch of the grammar, and it is safe for the reason
    /// <see cref="CliBinary"/> gives: the child's standard input is a pipe of the harness's own,
    /// closed with nothing in it, and never the test host's inherited handle. An inherited console
    /// handle is one this row would wait on until <see cref="CliBinary.PatienceMilliseconds"/>.
    /// </para>
    /// </remarks>
    public static TheoryData<string[]> Invocations { get; } = new()
    {
        Array.Empty<string>(),
        new[] { "--version" },
        new[] { "sheets" },
        new[] { "sheets", "version" },
        new[] { "sheets", "renderise" },
        new[] { "convert", "in.xlsx" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--nope" },
        new[] { "sheets", "convert", "-", "-o", "out.pdf" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--max-memory", "0" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--timeout", "nope" },
    };

    /// <summary>
    /// One run per distinct command line. Spawning is the expensive part of these assertions and
    /// three of them ask about the same invocation, so the process runs once and the answers are
    /// read three times.
    /// </summary>
    private static ConcurrentDictionary<string, BinaryRun> Runs { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The host the in-process half of each comparison runs against. <see cref="CliRun.Host"/> with
    /// a staging path of this suite's own, because the <c>-</c> row pipes: the default is
    /// per-process (FS-10 OPEN-17) and one test host runs every class in this assembly, so leaving
    /// it at the default would mean sharing a <see cref="FileShare.None"/> handle with the next
    /// class that pipes — and a staging failure looks like a run, prints ASCII on stderr, and would
    /// quietly replace what these two comparisons measure.
    /// </summary>
    private static CliHost Host { get; } = CliRun.Host with
    {
        StdinStagingPath = CliTestPaths.StagingPath("rendlio-process-contract"),
    };

    [Theory]
    [MemberData(nameof(Invocations))]
    public void The_exit_code_the_process_returns_is_the_one_the_entry_point_computed(string[] args)
    {
        BinaryRun spawned = Run(args);

        spawned.ExitCode.ShouldBe(
            CliRun.With(Host, args).ExitCode,
            $"'rendlio {string.Join(' ', args)}' exited {spawned.ExitCode} and RendlioCli.Run "
            + "answered something else, so Program.cs is not returning what it computed. That file "
            + "is one statement and dropping its 'return' still compiles, which would exit 0 for "
            + "every usage error FS-10 §4 gives exit 3 with nothing else in this suite noticing.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Standard_output_carries_no_bytes_at_all(string[] args)
    {
        BinaryRun spawned = Run(args);

        spawned.StandardOutput.ShouldBeEmpty(
            $"'rendlio {string.Join(' ', args)}' wrote {spawned.StandardOutput.Length} byte(s) to "
            + "standard output: "
            + Preview(spawned.StandardOutput)
            + ". FS-10 §1 reserves stdout for document bytes under '-o -', and none of these "
            + "invocations writes a document — a byte here corrupts the piped output of "
            + "'cat in.xlsx | rendlio sheets convert - -o - > out.pdf'.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Every_byte_on_standard_error_is_ascii(string[] args)
    {
        BinaryRun spawned = Run(args);

        byte[] outside = [.. spawned.StandardError.Where(static value => value > LastAscii).Distinct()];

        outside.ShouldBeEmpty(
            $"'rendlio {string.Join(' ', args)}' put {outside.Length} non-ASCII byte value(s) on "
            + "standard error. A binary writes redirected stderr in the console's OEM code page on "
            + "Windows and UTF-8 on Linux (docs/DEVELOPMENT.md §6 row 5), so those bytes read "
            + "correctly on one platform and as mojibake on the other. The in-process ASCII test "
            + "sees characters; this one sees what was encoded.");
    }

    [Theory]
    [MemberData(nameof(Invocations))]
    public void Standard_error_carries_exactly_what_the_entry_point_wrote(string[] args)
    {
        // The routing half, from outside: FS-10 §1 sends every human and diagnostic line to stderr,
        // so the stream has to carry the whole of what Run wrote to its writer and nothing besides.
        BinaryRun spawned = Run(args);

        spawned.Diagnostics.ShouldBe(
            CliRun.With(Host, args).Diagnostics,
            $"'rendlio {string.Join(' ', args)}' put something other than RendlioCli.Run's own "
            + "output on standard error. Either Program.cs is not handing Console.Error in, or "
            + "something else in the process is writing to the stream FS-10 §1 gives to the user.");
    }

    [Fact]
    public void Every_spawned_row_reads_a_standard_input_of_the_harnesss_own()
    {
        // The remarks on Invocations above rest on this, and until now nothing but a comment held
        // it: CliBinary redirects the child's standard input for every invocation, including the
        // ones that pipe nothing. Reverted to redirecting only when a row hands bytes over, the
        // rest inherit the test host's handle — and `sheets convert -` reads standard input to end
        // of file (FS-10 §2), which an open console handle nobody writes never reaches. Measured
        // before the line was made unconditional: killed at 8 000 ms and again at 15 074 ms.
        //
        // Asserted on the start info rather than on a run, because a run cannot tell the two
        // spellings apart on any host this project gates: CI (ubuntu-latest), linux-gate's
        // `docker run` and the developer shells all attach the null device to a test host, which reads
        // end of file immediately. That is the whole hazard — green everywhere we look, and a
        // wedged row on a developer's terminal, the class CONTRIBUTING.md's platform-sensitivity gate is
        // about. The one place it can be observed is where the decision is taken.
        ProcessStartInfo startInfo = CliBinary.StartInfo(["sheets", "convert", "-", "-o", "out.pdf"]);

        startInfo.RedirectStandardInput.ShouldBeTrue(
            "CliBinary has to hand every child a standard input of its own, closed with nothing in "
            + "it. An inherited console handle turns the outcome of the '-' rows into a property of "
            + "the shell that started the test host.");

        startInfo.RedirectStandardOutput.ShouldBeTrue(
            "the bytes on stdout are what half of this class asserts on.");

        startInfo.RedirectStandardError.ShouldBeTrue(
            "the bytes on stderr are what the other half asserts on.");
    }

    [Fact]
    public void The_real_process_host_names_every_ambient_row_its_record_gives_a_safe_default()
    {
        // `CliHost.Process()` is the one place this binary reads the ambient state FS-00 §3 R4 keeps
        // out of the engine, and each row it fills has a *safe default* on the record — FS-10 §6's
        // ASCII fallback, and a standard input of `Stream.Null`. Safe defaults are the right design and they are also why an entry can go
        // missing in silence: dropping one compiles, and the run degrades to the fallback instead
        // of failing.
        //
        // That is not hypothetical here. These three lines sit in one object initialiser that
        // arrived from two different fronts, and it is the hunk every replay of this branch has had
        // to resolve by hand — either side taken whole compiles and disables the other's row.
        // Measured on this tree, whole assembly each time:
        //
        //   `StandardInput = Console.OpenStandardInput` dropped -> 1 red, and only one:
        //   CliStdinStdoutFixtureTests.An_oversized_pipe_is_refused_with_nothing_on_standard_output,
        //   whose exit 4 is unreachable unless bytes came off a real pipe.
        //
        //   `Glyphs = ConsoleGlyphs()` dropped -> *nothing*. 703 of 703 green. Every host this
        //   project gates redirects stderr, and a redirected stderr is exactly the case
        //   ConsoleGlyphs() answers with the ASCII fallback — which is also the property's default.
        //   The two spellings are indistinguishable precisely where we look, so there is no run to
        //   assert on, only the decision.
        //
        // Hence the source, and the same reasoning as the row above: the one place a choice
        // invisible to every gated host can be observed is where it is taken. `StdinStagingPath` is
        // deliberately not on the list — its default already *is* the real per-process value
        // (FS-10 OPEN-17), so it needs no entry and a test demanding one would be wrong.
        //
        // RE-992 added three rows and turned the factory from an expression body into a block: the
        // clock is now read once and used twice (`Today` and `Now` are the same instant), which an
        // initialiser alone cannot express. So the slice is taken from the factory's signature to
        // its closing `};` rather than from an opening that assumed the shape.
        string source = File.ReadAllText(
            Path.Combine(CliTestPaths.Root, "src", "Rendlio.Cli", "CliHost.cs"),
            Encoding.UTF8);

        const string Opening = "public static CliHost Process()";
        int start = source.IndexOf(Opening, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"no '{Opening}' in CliHost.cs. The factory was renamed or resplit, and this assertion "
            + "covers nothing until it is pointed at the new shape.");

        int end = source.IndexOf("};", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(
            start,
            "CliHost.Process()'s object initialiser does not close after it opens.");

        string initialiser = source[start..end];

        // The slice is the factory and not the file. Both ends are checked, because a sweep that
        // silently widened to the whole of CliHost.cs would find every string below in the property
        // declarations and their remarks and read as clean while asserting nothing about the one
        // expression that fills them in.
        initialiser.ShouldContain(
            "SandboxPolicy.Current",
            Case.Sensitive,
            "the slice does not start at the factory's own arguments.");

        initialiser.ShouldNotContain(
            "private static SummaryGlyphs ConsoleGlyphs()",
            Case.Sensitive,
            "the slice ran past the initialiser into the method that follows it.");

        string[] rows =
        [
            "License = LicenseProbe.FromProcess()",
            "Glyphs = ConsoleGlyphs()",
            "StandardInput = Console.OpenStandardInput",

            // The three RE-992 added, and each is the same shape of hazard as the three above:
            // dropping one compiles and the run takes the record's own default. `StandardOutput`
            // would discard the document a `-o -` run wrote; `Now` would stamp every
            // non-deterministic PDF with the day's midnight instead of the instant it ran; and
            // `Entropy` would refuse a non-deterministic PDF-family run outright (FS-07 §8.6), which
            // is the one of the three that is loud.
            "StandardOutput = Console.OpenStandardOutput",
            "Now = new DateTimeOffset(now, TimeSpan.Zero)",
            "Entropy = RandomNumberGenerator.GetBytes(ConversionRequest.EntropyLength)",
        ];

        foreach (string row in rows)
        {
            initialiser.ShouldContain(
                row,
                Case.Sensitive,
                $"CliHost.Process() no longer sets '{row}', so a real run takes the record's safe "
                + "default for it instead of reading the process. Every entry in this initialiser "
                + "belongs to a different FS row and only one of them is observable from a gated "
                + "test host, so the initialiser is asserted as a whole.");
        }
    }

    [Fact]
    public void A_usage_error_exits_3_with_the_usage_block_on_standard_error()
    {
        // The two codes asserted as literals rather than against the in-process run, which would be
        // satisfied by both halves being wrong together.
        BinaryRun spawned = Run([]);

        spawned.ExitCode.ShouldBe(InvalidUsage);
        spawned.Diagnostics.ShouldContain("usage: rendlio sheets <command>");
        spawned.StandardOutput.ShouldBeEmpty();
    }

    [Fact]
    public void The_version_flag_exits_0_with_the_banner_on_standard_error()
    {
        BinaryRun spawned = Run(["--version"]);

        spawned.ExitCode.ShouldBe(Ok);
        spawned.Diagnostics.Trim().ShouldBe(VersionBanner.Line);
        spawned.StandardOutput.ShouldBeEmpty(
            "the banner is human text, so FS-10 §1 puts it on stderr — a version banner on stdout "
            + "is the classic way a pipeline ends up with a document that starts with a greeting.");
    }

    /// <summary>The run for one command line, spawned once and remembered.</summary>
    private static BinaryRun Run(string[] args) =>
        Runs.GetOrAdd(string.Join(' ', args), _ => CliBinary.Spawn(args));

    /// <summary>The first bytes of a stream, for a failure message.</summary>
    private static string Preview(byte[] bytes) =>
        bytes.Length == 0 ? "<empty>" : $"'{Encoding.UTF8.GetString(bytes[..Math.Min(bytes.Length, 200)])}'";
}
