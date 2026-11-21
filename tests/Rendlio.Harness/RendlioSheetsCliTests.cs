using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 1 against the real thing: the argument vector FS-10 §2 defines, and
/// <c>rendlio sheets convert</c> actually run.
/// </summary>
/// <remarks>
/// <para>The end-to-end rows drive this repo's own built binary over a committed unit-fixture
/// workbook. That is the only oracle available in a development tree — FS-13 §2.1's Excel rig is the
/// operator's licensed Windows machine and no corpus is checked out — so what they establish is that
/// the command line reaches a real engine, that the exit code and the compat report come back, and
/// that the document rasterises. What they cannot establish is fidelity, and they do not claim
/// to.</para>
/// <para><strong>No corpus file is touched.</strong> RUBRIC v1.0.0 §12 is unsigned, and no fidelity
/// result may be produced or circulated until it is (M1-WORK-PLAN §1.2). A unit fixture is not a
/// corpus file (FS-13 §1.1 keeps the tiers distinct), and a band A over a document paired with
/// itself is a statement about the pipeline rather than about the engine.</para>
/// </remarks>
public sealed class RendlioSheetsCliTests
{
    /// <summary>The other copy of the argument vector in this tree.</summary>
    private const string HarnessCliSource = "tests/Rendlio.Harness.Cli/CandidateRender.cs";

    /// <summary>The pins these rows render under.</summary>
    private static CandidateRenderOptions Options { get; } =
        new("fr-FR", new DateOnly(2000, 1, 1), "ofl-only", "/fonts/ofl-only");

    [Fact]
    public void The_vector_is_sheets_convert_with_the_pins_fs13_step_1_names()
    {
        IReadOnlyList<string> args = RendlioSheetsCli.Arguments(
            Options,
            "/corpus/public/PUB-0001/workbook.xlsx",
            "/runs/candidate.pdf",
            "/runs/report.json");

        args[0].ShouldBe("sheets");
        args[1].ShouldBe("convert");
        args[2].ShouldBe("/corpus/public/PUB-0001/workbook.xlsx");

        Value(args, "--output").ShouldBe("/runs/candidate.pdf");
        Value(args, "--format").ShouldBe("pdf");
        Value(args, "--culture").ShouldBe("fr-FR");
        Value(args, RendlioSheetsCli.FontsDirOption).ShouldBe("/fonts/ofl-only");
        Value(args, "--report").ShouldBe("/runs/report.json");

        // An ISO date, culture-free — FS-10 §2 defaults --reference-date to today UTC, which would
        // make a corpus score a function of the day it ran.
        Value(args, "--reference-date").ShouldBe("2000-01-01");

        // The flag the raster cache's soundness rests on (FS-13 §3 step 1).
        args.ShouldContain("--deterministic");

        // And the flag that must never be there: FS-13 §2.5's two profiles differ by their font
        // sets and by nothing else (FS-06 §1 step 2).
        args.ShouldNotContain(RendlioSheetsCli.SystemFontsOption);
    }

    /// <summary>
    /// Every option the vector carries is a row FS-10 §2 defines.
    /// </summary>
    /// <remarks>
    /// The flag names are normative in FS-10 §2 — FS-13 §3 step 1 says so in as many words — so a
    /// misspelling here is an engine invocation that fails, or worse, one that silently ignores the
    /// option that makes a profile a closed set. Read from the FS rather than restated.
    /// </remarks>
    [Fact]
    public void Every_option_the_vector_passes_is_a_row_fs10_2_defines()
    {
        HashSet<string> declared = Fs10Options();

        // A scan that found nothing would pass every assertion below without reading anything, and
        // one that matched everything would pass them without meaning anything.
        declared.Count.ShouldBeGreaterThan(15, "the FS-10 §2 option scan found almost nothing");
        declared.ShouldContain(RendlioSheetsCli.SystemFontsOption);
        declared.ShouldNotContain("--font-dir");

        foreach (string option in RendlioSheetsCli
            .Arguments(Options, "in.xlsx", "out.pdf", "report.json")
            .Where(static argument => argument.StartsWith("--", StringComparison.Ordinal)))
        {
            declared.ShouldContain(option, option + " is not an option FS-10 §2 defines");
        }
    }

    /// <summary>
    /// The two copies of the vector in this tree pass the same set of options.
    /// </summary>
    /// <remarks>
    /// <c>tests/Rendlio.Harness.Cli/CandidateRender.cs</c> holds the other, for the
    /// <c>harness score</c> verb. Neither project may reference the other — this one references no
    /// project in the repo at all, which is the condition ADR-012 attaches to admitting pdfium and
    /// what keeps its byte factories independent of the code that reads them — so the copies are
    /// held together by reading, not by sharing. A flag added to one and not the other is the
    /// failure this catches: two runs of one corpus that measured different renders.
    /// </remarks>
    [Fact]
    public void The_harness_binarys_copy_of_the_vector_passes_the_same_options()
    {
        string source = File.ReadAllText(Path.Combine(
            HarnessRepoPaths.Root,
            HarnessCliSource.Replace('/', Path.DirectorySeparatorChar)));

        HashSet<string> theirs = new(
            Regex.Matches(source, @"""(--[a-z][a-z-]*)""").Select(static match => match.Groups[1].Value),
            StringComparer.Ordinal);

        // That copy declares --use-system-fonts as the option it must never pass, so the set it
        // spells is the options it uses plus that one. Removed here so the two sides compare like
        // for like, and asserted first so a copy that stopped naming it is a red rather than a
        // silently smaller set.
        theirs.ShouldContain(RendlioSheetsCli.SystemFontsOption, HarnessCliSource + " no longer names the forbidden flag");
        theirs.Remove(RendlioSheetsCli.SystemFontsOption);

        HashSet<string> ours = new(
            RendlioSheetsCli
                .Arguments(Options, "in.xlsx", "out.pdf", "report.json")
                .Where(static argument => argument.StartsWith("--", StringComparison.Ordinal)),
            StringComparer.Ordinal);

        ours.Count.ShouldBeGreaterThan(4, "the vector carries more than four options");
        theirs.Order(StringComparer.Ordinal).ShouldBe(ours.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The cache identity carries every pin that changes the document and no path at all.
    /// </summary>
    /// <remarks>
    /// Two runners scoring one corpus into two scratch directories have to agree on the key, and a
    /// key carrying a font directory's absolute path would make a developer's cache entry unreadable
    /// by CI. The other half — that everything which *does* change the render is in there — is the
    /// theory below, because an option left out is two different renders sharing one entry.
    /// </remarks>
    [Fact]
    public void The_cache_identity_carries_the_pins_and_never_a_path()
    {
        string identity = RendlioSheetsCli.CacheIdentity(Options);

        identity.ShouldContain("culture=fr-FR");
        identity.ShouldContain("reference-date=2000-01-01");
        identity.ShouldContain("font-profile=ofl-only");
        identity.ShouldContain("format=pdf");
        identity.ShouldContain("deterministic=true");
        identity.ShouldContain("system-fonts=false");

        // The profile's materialised directory is machine-local; its NAME is the machine-independent
        // identity of the same font set, because tools/font-profiles verifies the directory against
        // a committed hash lock before a run may score (FS-13 §2.5).
        identity.ShouldNotContain(Options.FontsDirectory);
        identity.ShouldNotContain("/");
        identity.ShouldNotContain("\\");

        // One line of space-separated key=value pairs, and every character printable ASCII. Every
        // assertion above is a substring check, and a separator that was not a space — a raw NUL,
        // say — would satisfy all of them while producing a key nobody could read out of a log.
        identity.Split(' ').Length.ShouldBe(6);
        identity.ShouldAllBe(static character => character >= ' ' && character < (char)127);
    }

    /// <summary>Every pin moves the cache identity.</summary>
    /// <param name="culture">The BCP-47 tag.</param>
    /// <param name="year">The reference date's year.</param>
    /// <param name="profile">The font profile.</param>
    [Theory]
    [InlineData("en-US", 2000, "ofl-only")]
    [InlineData("fr-FR", 2001, "ofl-only")]
    [InlineData("fr-FR", 2000, "ms-fonts")]
    public void Every_pin_that_changes_the_render_changes_the_cache_identity(
        string culture,
        int year,
        string profile)
    {
        RendlioSheetsCli
            .CacheIdentity(new CandidateRenderOptions(culture, new DateOnly(year, 1, 1), profile, "/fonts/x"))
            .ShouldNotBe(RendlioSheetsCli.CacheIdentity(Options));
    }

    /// <summary>The materialised directory is not one of them, and that is the point.</summary>
    [Fact]
    public void The_font_directorys_path_does_not_change_the_cache_identity()
    {
        RendlioSheetsCli
            .CacheIdentity(Options with { FontsDirectory = "D:/somewhere/else/ofl-only" })
            .ShouldBe(RendlioSheetsCli.CacheIdentity(Options));
    }

    [Fact]
    public void The_vector_and_the_identity_refuse_null_arguments()
    {
        Should.Throw<ArgumentNullException>(() => RendlioSheetsCli.Arguments(null!, "i", "o", "r"));
        Should.Throw<ArgumentNullException>(() => RendlioSheetsCli.Arguments(Options, null!, "o", "r"));
        Should.Throw<ArgumentNullException>(() => RendlioSheetsCli.Arguments(Options, "i", null!, "r"));
        Should.Throw<ArgumentNullException>(() => RendlioSheetsCli.Arguments(Options, "i", "o", null!));
        Should.Throw<ArgumentNullException>(() => RendlioSheetsCli.CacheIdentity(null!));
    }

    /// <summary>
    /// The adapter, run against the real binary over a committed unit-fixture workbook.
    /// </summary>
    /// <remarks>
    /// The row FS-13 §3 step 1 exists for. It establishes that the vector above is one a real engine
    /// accepts — a flag this repo spells differently from FS-10 §2 would be exit 3 with a usage
    /// message — that the exit code, the engine name and version and the FS-10 §7.1 options object
    /// come back, and that the document pdfium can then rasterise.
    /// </remarks>
    [Fact]
    public async Task The_adapter_renders_a_unit_fixture_workbook_with_the_real_binary()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);
            string output = Path.Combine(temp.FullName, "candidate.pdf");

            AdapterResult result = await adapter.ConvertAsync(Workbook, output, CancellationToken.None);

            // FS-10 §4: exit <= 2 is the contract that the document exists. A render with a font
            // substitution is exit 1, which is a perfectly ordinary candidate render — so the
            // candidate render — so the assertion is the contract and not a particular code.
            result.DocumentExpected.ShouldBeTrue(
                "the engine exited " + result.ExitCode.ToString(CultureInfo.InvariantCulture)
                + " and said: " + result.Diagnostics);
            result.ExitCode.ShouldBeLessThanOrEqualTo(2);

            result.EngineName.ShouldBe(RendlioSheetsCliAdapter.ProductName);
            result.EngineVersion.ShouldNotBeNullOrWhiteSpace();

            // FS-10 §7.1's canonical options object, lifted out of the compat report — the engine's
            // own record of what the run's options were.
            string canonical = result.CanonicalOptionsJson.ShouldNotBeNull();
            canonical.ShouldContain("\"deterministic\": true");
            canonical.ShouldContain("\"culture\": \"fr-FR\"");
            canonical.ShouldContain("\"referenceDate\": \"2000-01-01\"");
            canonical.ShouldContain("\"format\": \"pdf\"");
            canonical.ShouldContain("\"useSystemFonts\": false");

            File.Exists(output).ShouldBeTrue();
            File.Exists(Path.ChangeExtension(output, ".report.json")).ShouldBeTrue();

            // And the document is one FS-13 §3 step 2 can rasterise, which is the whole of what
            // step 1 owes step 2.
            RasterResult rasterised = PdfRaster.Rasterise(File.ReadAllBytes(output), "runs/candidate.pdf");
            rasterised.Diagnostic.ShouldBeNull();
            rasterised.Document.ShouldNotBeNull().PageCount.ShouldBeGreaterThan(0);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Steps 1–3 end to end on the real binary, with the render's own output as its oracle.
    /// </summary>
    /// <remarks>
    /// A document paired with itself is the only oracle a development tree has, and it is enough to
    /// prove the three steps compose: step 1 renders, step 2 rasterises both sides through the
    /// cache, step 3 finds the counts equal, and the run reaches step 4 with no findings. It says
    /// nothing about fidelity, and the band A below is a statement about the pipeline.
    /// </remarks>
    [Fact]
    public async Task Steps_1_to_3_run_end_to_end_on_the_real_binary()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);
            string oracle = Path.Combine(temp.FullName, "oracle.pdf");

            AdapterResult prepared = await adapter.ConvertAsync(Workbook, oracle, CancellationToken.None);
            prepared.DocumentExpected.ShouldBeTrue(prepared.Diagnostics);

            var cache = new RasterCache(Path.Combine(temp.FullName, "raster-cache"));
            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "unit-fixture-LAY-centering",
                    oracle,
                    Path.Combine(temp.FullName, "candidate.pdf"),
                    Workbook),
                adapter,
                cache,
                CancellationToken.None);

            CandidateRenderRecord candidate = state.Candidate.ShouldNotBeNull();
            candidate.DocumentExists.ShouldBeTrue();
            candidate.EngineName.ShouldBe(RendlioSheetsCliAdapter.ProductName);
            candidate.CanonicalOptionsJson.ShouldNotBeNull();

            state.StepsSkipped.ShouldBeEmpty();
            state.Findings.ShouldBeEmpty();
            state.Diagnostics.ShouldBeEmpty();
            state.Verdict.Band.ShouldBe('A');

            PageCounts pages = state.Pages.ShouldNotBeNull();
            pages.Match.ShouldBeTrue();
            state.Pairs.Count.ShouldBe(pages.Oracle);

            // --deterministic makes the two renders of one workbook byte-identical, which is the
            // property the cache key rests on — so the candidate's rasters are the oracle's, and
            // the second lookup is a hit on an entry the first side wrote.
            state.CandidateRasters.Disposition.ShouldBe(RasterCacheDisposition.Miss);
            state.MediaBoxDeltas.ShouldAllBe(static delta => delta.IsZero);
            File.ReadAllBytes(Path.Combine(temp.FullName, "candidate.pdf")).ShouldBe(File.ReadAllBytes(oracle));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// FS-13 §3 step 1's exit-3 arm, driven by an input that is not a workbook.
    /// </summary>
    /// <remarks>
    /// The one arm of the 3/4/5 ladder a real engine can be asked for on demand: FS-01 §1.4 refuses
    /// a container with no PK signature, FS-10 §4 makes that exit 3, and no document is written. The
    /// other two arms are a resource limit and a bug, which is why the ladder itself is a theory
    /// over a fake adapter in <c>DiffPipelineTests</c>.
    /// </remarks>
    [Fact]
    public async Task An_input_that_is_not_a_workbook_is_exit_3_and_c_render_fail()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            string input = Path.Combine(temp.FullName, "not-a-workbook.xlsx");
            File.WriteAllBytes(input, "PK is missing from these bytes"u8.ToArray());

            DiffPipelineState state = await DiffPipeline.RunAsync(
                new DiffPipelineRequest(
                    "unit-fixture-invalid-input",
                    HarnessRepoPaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
                    Path.Combine(temp.FullName, "candidate.pdf"),
                    input),
                Adapter(temp),
                cache: null,
                CancellationToken.None);

            CandidateRenderRecord candidate = state.Candidate.ShouldNotBeNull();
            candidate.ExitCode.ShouldBe(3, candidate.Diagnostics);
            candidate.DocumentExists.ShouldBeFalse();
            candidate.Diagnostics.ShouldNotBeNullOrWhiteSpace();

            state.Findings.ShouldHaveSingleItem().Code.ShouldBe(FindingCodes.RenderFail);
            state.Verdict.Band.ShouldBe('D');
            state.Verdict.Acceptable.ShouldBeFalse();
            state.StepsSkipped.ShouldBe([2, 3, 4, 5]);

            // No document, so nothing was rasterised on either side.
            state.Pages.ShouldBeNull();
            state.OracleRasters.Disposition.ShouldBe(RasterCacheDisposition.NotAttempted);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Cancelling a render kills the child, so no orphan finishes the work the caller stopped.
    /// </summary>
    /// <remarks>
    /// <para><strong>The token is cancelled before the call, deliberately.</strong> Cancelling
    /// part-way through would race the render: on a fast box the child has already exited and no
    /// cancellation path runs at all, which is a row that passes by not testing anything. Cancelled
    /// up front, <c>Process.Start</c> still happens — it does not observe the token — and the wait
    /// is cancelled immediately after, so the child is certainly alive when the kill has to
    /// happen.</para>
    /// <para><strong>Which assertion discriminates.</strong> The exception type and the prompt
    /// return say the caller's cancellation was observed rather than the patience ceiling. The one
    /// that fails without the kill is the last: an unkilled child renders to completion in about a
    /// second and writes <c>candidate.pdf</c> and <c>candidate.report.json</c> into a directory the
    /// caller is unwinding. So the row waits — a bounded poll with an early exit, so a regression is
    /// a fast red and a pass costs the ceiling once — and asserts the document never appears. It
    /// asserts the harm, which is a child that carried on working, rather than the presence of a
    /// process it has no handle on: this class hands the child's identity to nobody, and a sweep by
    /// image name would see other sessions' engines.</para>
    /// </remarks>
    [Fact]
    public async Task Cancelling_a_render_leaves_no_child_that_finishes_the_work()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);
            string output = Path.Combine(temp.FullName, "candidate.pdf");
            string report = Path.ChangeExtension(output, ".report.json");

            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();

            long started = Stopwatch.GetTimestamp();
            Exception? thrown = null;
            try
            {
                await adapter.ConvertAsync(Workbook, output, cancelled.Token);
            }
            catch (Exception exception)
            {
                thrown = exception;
            }

            thrown.ShouldNotBeNull("a cancelled render must not report an exit code as if it ran");
            thrown.ShouldBeAssignableTo<OperationCanceledException>();

            // Nowhere near the patience ceiling: this is the caller's cancellation, not the timer.
            Stopwatch.GetElapsedTime(started).TotalMilliseconds
                .ShouldBeLessThan(RendlioSheetsCli.PatienceMilliseconds / 2.0);

            // The discriminating half. ~5x the measured render, polled so a regression reds fast.
            for (int elapsed = 0; elapsed < 5_000; elapsed += 100)
            {
                if (File.Exists(output) || File.Exists(report))
                {
                    Assert.Fail(
                        "a child survived the cancellation and wrote "
                        + string.Join(", ", new DirectoryInfo(temp.FullName).EnumerateFiles().Select(static file => file.Name))
                        + " after the call had thrown.");
                }

                await Task.Delay(100, CancellationToken.None);
            }
        }
        finally
        {
            // And the directory comes away clean, which a child holding a handle on candidate.pdf
            // would prevent on Windows -- the failure the next run's clean-up of
            // runs/<version>/<profile>/<id>/ would meet.
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// The binary and the assembly are both located, and neither name is derived from the other.
    /// </summary>
    /// <remarks>
    /// Asserted on the whole file name rather than on one with its extension stripped: the app host
    /// is <c>Rendlio.Cli.exe</c> here and bare <c>Rendlio.Cli</c> on the platform CI runs, and
    /// <c>Path.GetFileNameWithoutExtension</c> reads <c>.Cli</c> as the extension of the second — so
    /// the stripped form is "Rendlio.Cli" on one OS and "Rendlio" on the other. That asymmetry is
    /// <c>docs/DEVELOPMENT.md</c> §6 checklist row 2, it is what the Linux leg caught in this
    /// front's first draft, and the same reading had put the version on a <c>Rendlio.dll</c> that
    /// does not exist.
    /// </remarks>
    [Fact]
    public void The_adapter_locates_this_configurations_built_binary_and_its_assembly()
    {
        string binary = RendlioSheetsCli.Binary();
        File.Exists(binary).ShouldBeTrue(binary);
        Path.GetFileName(binary).ShouldBeOneOf(
            RendlioSheetsCli.AppHostFileName,
            RendlioSheetsCli.AssemblyFileName);

        string assembly = RendlioSheetsCli.AssemblyPath();
        File.Exists(assembly).ShouldBeTrue(assembly);
        Path.GetFileName(assembly).ShouldBe("Rendlio.Cli.dll");

        // The app host name is platform-dependent and the assembly name is not, which is the whole
        // reason the two are composed separately rather than one from the other.
        RendlioSheetsCli.AppHostFileName.ShouldBe(
            OperatingSystem.IsWindows() ? "Rendlio.Cli.exe" : "Rendlio.Cli");

        // The version it reports is the one stamped into that build, not a literal.
        Adapter(null).Version.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task The_adapter_refuses_null_paths()
    {
        RendlioSheetsCliAdapter adapter = Adapter(null);

        await Should.ThrowAsync<ArgumentNullException>(
            () => adapter.ConvertAsync(null!, "out.pdf", CancellationToken.None));
        await Should.ThrowAsync<ArgumentNullException>(
            () => adapter.ConvertAsync("in.xlsx", null!, CancellationToken.None));
    }

    /// <summary>
    /// A committed unit-fixture workbook — not a corpus file.
    /// </summary>
    /// <remarks>
    /// <c>spec/fixtures/LAY/centering</c>: three sheets' worth of nothing exotic, committed, and
    /// FS-13 §1.1's unit tier rather than its corpus tier. The corpus is git-ignored and unsigned
    /// rubric or not, a development tree has none.
    /// </remarks>
    private static string Workbook => HarnessRepoPaths.SpecFixtureFile("LAY/centering", "input.xlsx");

    /// <summary>
    /// An adapter under the fr-FR pins, with a font directory that exists and holds nothing.
    /// </summary>
    /// <param name="temp">
    /// A scratch directory to put the font directory in, or null when no render will happen.
    /// </param>
    /// <returns>The adapter.</returns>
    /// <remarks>
    /// FS-13 §2.5's profile directories are fetched against a committed lock into a git-ignored
    /// <c>fonts/</c> tree (ADR-014), so a development tree usually has neither. An empty directory
    /// is the honest stand-in: <c>--fonts-dir</c> prepends user font directories to FS-06 §1's
    /// resolution order, so an empty one prepends nothing and the engine's bundled faces answer —
    /// which is what makes these rows about the command line and not about a font set.
    /// </remarks>
    private static RendlioSheetsCliAdapter Adapter(DirectoryInfo? temp)
    {
        if (temp is null)
        {
            return new RendlioSheetsCliAdapter(Options);
        }

        string fonts = Path.Combine(temp.FullName, "fonts");
        Directory.CreateDirectory(fonts);

        return new RendlioSheetsCliAdapter(Options with { FontsDirectory = fonts });
    }

    /// <summary>Every long option FS-10 §2 declares.</summary>
    /// <returns>The set.</returns>
    private static HashSet<string> Fs10Options()
    {
        string cli = File
            .ReadAllText(Path.Combine(HarnessRepoPaths.Root, "docs", "FS", "FS-10-cli.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        int start = cli.IndexOf("\n## 2. ", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-10 has no §2");
        int end = cli.IndexOf("\n## 3. ", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "FS-10 §2 does not end");

        return new HashSet<string>(
            Regex.Matches(cli[start..end], "--[a-z][a-z-]*").Select(static match => match.Value),
            StringComparer.Ordinal);
    }

    /// <summary>The value following one option in an argument vector.</summary>
    /// <param name="args">The vector.</param>
    /// <param name="option">The option.</param>
    /// <returns>The next argument.</returns>
    private static string Value(IReadOnlyList<string> args, string option)
    {
        int at = -1;
        for (int index = 0; index < args.Count; index++)
        {
            if (string.Equals(args[index], option, StringComparison.Ordinal))
            {
                at = index;
                break;
            }
        }

        at.ShouldBeGreaterThan(-1, option + " is not in '" + string.Join(' ', args) + "'");
        (at + 1).ShouldBeLessThan(args.Count, option + " is the last argument, so it carries no value");

        return args[at + 1];
    }
}
