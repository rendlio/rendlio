namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §1's stream discipline: "All human/diagnostic text → <b>stderr</b>. <b>stdout</b> carries
/// only document bytes when <c>-o -</c>."
/// <para>
/// Asserted at the source level, not only behaviourally, and for the same reason
/// <c>EngineDeterminismSourceTests</c> scans the engine for clock reads: a behavioural test can show
/// that stdout was silent for the invocations it thought to try, while the contract is that stdout is
/// silent for every invocation that is not writing a document. One <c>Console.WriteLine</c> added to
/// a future command would corrupt the piped output of <c>cat in.xlsx | rendlio sheets convert - -o -
/// &gt; out.pdf</c> — a documented FS-10 §2 example, and one this build now runs — and no test of
/// that command would notice, because the command would work.
/// </para>
/// <para>
/// The sweep covers <b>every project under <c>src/</c></b> and not only <c>Rendlio.Cli</c>, because
/// FS-10 §1's rule is about the process: under <c>-o -</c> the document is on stdout and every
/// assembly the run loads is in a position to corrupt it. <c>spec/fixtures/PARSE/cli-stdin-stdout</c>
/// row 9 is where that claim is registered, and rows 10–12 are what it protects — those rows compare
/// the bytes a piped conversion produced, and the hazard they name is exactly a stray write from a
/// project none of them thought to exercise.
/// </para>
/// <para>
/// <b>One route to standard output is required rather than banned</b>, and the sweep says which:
/// <c>Console.OpenStandardOutput</c> in <c>CliHost.cs</c>, once. §1 reserves the stream for the
/// document, which since RE-992 is a thing that exists — so a rule that forbade opening it at all
/// would forbid <c>-o -</c>. The three text routes stay banned everywhere.
/// </para>
/// <para>
/// The other half is encoding. A published apphost writes redirected stderr in the console's OEM code
/// page on Windows and UTF-8 on Linux (<c>docs/DEVELOPMENT.md</c> §6 row 5), so every string this
/// build prints is ASCII: a usage block is read at the moment a user is already confused, and
/// mojibake on one platform only is the worst place for this repo's Windows/Linux split to show.
/// FS-10 §6's Unicode summary is the deliberate exception, and it carries a stated ASCII fallback.
/// </para>
/// </summary>
public sealed class StreamDisciplineTests
{
    /// <summary>
    /// Patterns that write <em>text</em> to standard output. <c>Console.Error</c> is the one member
    /// of <see cref="Console"/> anything under <c>src/</c> may touch for text, so the list names the
    /// rest rather than allowlisting. <c>Console.OpenStandardInput</c> is deliberately absent and
    /// deliberately not a fourth row: FS-10 §2's <c>-</c> has to read the process's own standard
    /// input, and reading it cannot put a byte on the stream this list protects. Nor does
    /// <c>Console.OutputEncoding</c>, which the word boundary leaves out.
    /// </summary>
    private static readonly string[] StandardOutputFragments =
    [
        @"Console\.Out\b",
        @"Console\.Write",
        @"Console\.SetOut",
    ];

    /// <summary>
    /// The one route to standard output FS-10 §1 <em>requires</em>, and the single source allowed to
    /// name it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §1 reserves stdout for document bytes under <c>-o -</c>, which is a rule with two halves: no
    /// text on that stream, and the document on it. It was one half until RE-992, because until then
    /// there was no document — so this fragment sat in the list above and the ban read as absolute.
    /// It cannot stay there: <c>convert</c> writes a PDF to standard output now, and the stream it
    /// writes to has to be opened somewhere.
    /// </para>
    /// <para>
    /// Narrowed to one file and one occurrence rather than dropped, which is what keeps the sweep
    /// worth having. <see cref="CliHost.StandardOutput"/> hands the stream to
    /// <c>ConvertCommand</c> as a value — the same seam every other ambient read in this binary goes
    /// through — so a second call anywhere is a second opener, and the FS-12 §10.5 discipline that
    /// buffers the document and emits it only from the commit is a property of there being exactly
    /// one.
    /// </para>
    /// </remarks>
    private const string DocumentStreamFragment = "Console.OpenStandardOutput";

    /// <summary>The one source that may name <see cref="DocumentStreamFragment"/>.</summary>
    private const string DocumentStreamSource = "CliHost.cs";

    /// <summary>An input the engine refuses: the FS-10 §4 exit-3 row of the ladder fixture.</summary>
    private static string Refused { get; } = Fixture("PARSE", "cli-exitcodes-ladder");

    /// <summary>
    /// The host these runs use. It differs from <see cref="CliRun.Host"/> in one row: the FS-10 §2
    /// staging path for a piped input, which is per-process by default (FS-10 OPEN-17) and would
    /// therefore be shared with every other class in this assembly. xUnit runs the two theories
    /// below in sequence — they are one collection — so one path of this suite's own is enough, and
    /// the file deletes itself when the run closes it. <see cref="CliTestPaths.StagingPath"/> is
    /// what makes it this suite's own on both axes: the stem separates it from the other classes in
    /// this test host, the process id from the parallel checkouts this project runs from.
    /// </summary>
    private static CliHost Host { get; } = CliRun.Host with
    {
        StdinStagingPath = CliTestPaths.StagingPath("rendlio-stream-discipline"),
    };

    /// <summary>An input the engine accepts, and now converts.</summary>
    private static string Accepted { get; } = Fixture("PARSE", "workbook-sheets");

    /// <summary>
    /// A destination the rows below name and none of them reads, under the temp directory rather
    /// than the worktree so that what a run does write goes somewhere harmless rather than into the
    /// repo. Neither of the two fixture inputs above produces a document — one is not a workbook,
    /// the other paginates to nothing (FS-10 OPEN-19) — but what this suite asserts is the bytes on
    /// each stream, so where a document would land is not its subject.
    /// </summary>
    private static string Unwritten { get; } =
        Path.Combine(Path.GetTempPath(), "rendlio-stream-discipline.pdf");

    private static string Fixture(string area, string name) =>
        Path.Combine(CliTestPaths.Root, "spec", "fixtures", area, name, "input.xlsx");

    /// <summary>
    /// Command lines covering every branch that prints: the banner, each class of usage error, each
    /// interim refusal, and — since <c>convert</c> reads its input — each way a conversion can end.
    /// </summary>
    /// <remarks>
    /// The rows naming a fixture are the ones a <see cref="StringWriter"/> can see and a fixture
    /// cannot cover cheaply: an input the engine refuses, an input it accepts, and an FS-12 §5
    /// override it cannot read. Their exit codes are <c>CliExitCodeLadderTests</c>'; what is
    /// asserted here is that whatever they print is ASCII and is not empty.
    /// <para>
    /// The two <c>-o -</c> rows are why this list is worth extending rather than only widening the
    /// sweep: they are the invocations where a stray character is not merely noise but corruption,
    /// and one of them reads standard input as well. Neither of the two inputs they name produces a
    /// document, so what they add here is the ASCII-and-not-silent claim on the branch that carries
    /// one; the bytes of a run that does write are <c>CliStdinStdoutFixtureTests</c>' rows 10–12.
    /// </para>
    /// </remarks>
    public static TheoryData<string[]> PrintingInvocations { get; } = new()
    {
        new[] { "--version" },
        Array.Empty<string>(),
        new[] { "convert" },
        new[] { "sheets" },
        new[] { "sheets", "renderise" },
        new[] { "sheets", "version", "--json" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--nope" },
        new[] { "sheets", "convert", "in.xlsx", "-o" },
        new[] { "sheets", "convert", "-o", "out.pdf" },
        new[] { "sheets", "convert", "-", "-o", "out.pdf" },
        new[] { "sheets", "convert", "-", "-o", "-" },
        new[] { "sheets", "convert", Refused, "-o", "-" },
        new[] { "sheets", "convert", "in.xlsx", "-o", "out.pdf", "--max-memory", "0" },
        new[] { "sheets", "convert", Refused, "-o", Unwritten },
        new[] { "sheets", "convert", Accepted, "-o", Unwritten },
        new[] { "sheets", "diagnose", "in.xlsx" },
        new[] { "sheets", "fonts", "list" },
        new[] { "sheets", "license", "info" },
    };

    [Fact]
    public void No_source_in_any_engine_project_writes_to_standard_output()
    {
        // Every project under src/, and not only Rendlio.Cli. FS-10 §1's rule is about the
        // *process*: under `-o -` the document is on stdout and every assembly the run loads is in
        // a position to corrupt it, so a Console.WriteLine added to Rendlio.Ooxml would break a
        // piped conversion exactly as one added here would. Widened with the front that implemented
        // the pipe (spec/fixtures/PARSE/cli-stdin-stdout, row 9), which is what made the difference
        // between the two scopes observable rather than theoretical.
        string[] sources =
        [
            // Authored sources only: obj/ holds SDK-generated files whose content is not this
            // repo's, and bin/ holds copies of them.
            .. Directory.EnumerateFiles(
                    Path.Combine(CliTestPaths.Root, "src"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal)),
        ];

        sources.ShouldNotBeEmpty();

        // A guard on the widening itself: the sweep passing over one project looks exactly like the
        // sweep passing over fifteen, so how many projects the swept files actually came from is the
        // only thing that tells them apart. Counted out of `sources` and deliberately not off the
        // filesystem — src/ has held a project per FS-00 §4 module since long before this sweep was
        // widened, so a count of what is on disk passes just as happily for a sweep narrowed back to
        // Rendlio.Cli, which is the one mutation this guard exists to catch.
        string tree = Path.Combine(CliTestPaths.Root, "src") + Path.DirectorySeparatorChar;

        string[] swept =
        [
            .. sources
                .Select(path => path[tree.Length..].Split(Path.DirectorySeparatorChar)[0])
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        swept.Length.ShouldBeGreaterThan(
            1,
            "the sweep is meant to cover the whole process image, not just Rendlio.Cli. It read "
            + $"files from: {string.Join(", ", swept)}.");

        swept.Contains("Rendlio.Ooxml", StringComparer.Ordinal).ShouldBeTrue(
            "a Console.WriteLine in Rendlio.Ooxml corrupts a piped document exactly as one in "
            + "Rendlio.Cli would, and only a sweep that reads that project's sources can see it.");

        int openers = 0;

        foreach (string source in sources)
        {
            string text = File.ReadAllText(source);
            foreach (string fragment in StandardOutputFragments)
            {
                text.ShouldNotMatch(
                    fragment,
                    $"'{fragment}' in {Path.GetFileName(source)} writes text to standard output, "
                    + "which FS-10 §1 reserves for document bytes under '-o -'.");
            }

            int here = text.Split(DocumentStreamFragment, StringSplitOptions.None).Length - 1;
            if (here > 0)
            {
                Path.GetFileName(source).ShouldBe(
                    DocumentStreamSource,
                    $"'{DocumentStreamFragment}' opens the stream FS-10 §1 puts the document on, "
                    + $"and {DocumentStreamSource} is the one place this binary reads ambient state. "
                    + "A second opener is a second answer to which stream a '-o -' run writes to.");
            }

            openers += here;
        }

        openers.ShouldBe(
            1,
            $"exactly one source under src/ opens standard output. None at all would mean '-o -' "
            + "writes nowhere and this sweep had stopped measuring anything, which is what an "
            + "allowlist with no counterpart lets happen.");
    }

    [Fact]
    public void The_entry_point_still_writes_diagnostics_to_standard_error()
    {
        // The sweep above would pass a Program.cs that had stopped printing anything at all, and
        // FS-10 §1's requirement is a routing rule and not a silence.
        File.ReadAllText(Path.Combine(CliTestPaths.Root, "src", "Rendlio.Cli", "Program.cs"))
            .ShouldContain("Console.Error");
    }

    [Theory]
    [MemberData(nameof(PrintingInvocations))]
    public void Everything_the_build_prints_is_ascii(string[] args)
    {
        var run = CliRun.With(Host, args);

        const char LastAscii = (char)0x7F;
        char[] outside = [.. run.Diagnostics.Where(static character => character > LastAscii).Distinct()];

        outside.ShouldBeEmpty(
            $"'rendlio {string.Join(' ', args)}' printed {outside.Length} non-ASCII character(s). A "
            + "published apphost writes redirected stderr in the OEM code page on Windows and UTF-8 "
            + "on Linux, so they read correctly on one platform only.");
    }

    [Theory]
    [MemberData(nameof(PrintingInvocations))]
    public void Every_invocation_that_prints_says_something(string[] args)
    {
        // FS-10 §4: exit 3's message "says exactly what and the remedy", so an invocation that exits
        // non-zero in silence fails the contract even though the code is right.
        var run = CliRun.With(Host, args);

        run.Diagnostics.ShouldNotBeNullOrWhiteSpace(string.Join(' ', args));
    }
}
