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
/// <para><strong>No corpus file is touched.</strong> No fidelity result may be produced or
/// circulated while RUBRIC §12 is unsigned (M1-WORK-PLAN §1.2); §12 was signed on 2026-11-27
/// (RE-1144) and these rows are unchanged by it, because none of them was ever reaching for a
/// corpus file. A unit fixture is not a corpus file (FS-13 §1.1 keeps the tiers distinct), and a
/// band A over a document paired with itself is a statement about the pipeline rather than about
/// the engine.</para>
/// </remarks>
public sealed class RendlioSheetsCliTests
{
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
    /// The <c>--format</c> the vector carries is the one the options record names, and FS-10 §2
    /// defines both spellings.
    /// </summary>
    /// <remarks>
    /// <para>The format used to be the literal <c>pdf</c> inside this vector, which was right while
    /// every render in the harness was a scoring render. FS-07 §7's veraPDF row also runs "on the
    /// corpus sample", and a PDF/A-2b document is what it runs on — so <c>harness pdfa-sample</c>
    /// (FS-13 §7, RE-980) renders the same files under <c>pdfa</c>, through this same vector. There
    /// is still exactly one vector in this tree, which is the property that made adding a format a
    /// one-line change instead of a second command line to keep equal to this one.</para>
    /// <para>Both values are read out of FS-10 §2 rather than restated here: §2's <c>--format</c>
    /// row is normative for the spellings, and a value this harness invented would be a command line
    /// the engine refuses — or, worse, one it accepts as something else.</para>
    /// </remarks>
    [Fact]
    public void The_vector_carries_the_format_it_was_given()
    {
        static string Format(CandidateFormat format) => Value(
            RendlioSheetsCli.Arguments(
                Options with { Format = format },
                "in.xlsx",
                "out.pdf",
                "report.json"),
            "--format");

        // The default, which is what every scoring path passes by not passing anything.
        Value(RendlioSheetsCli.Arguments(Options, "in.xlsx", "out.pdf", "report.json"), "--format")
            .ShouldBe("pdf");

        Format(CandidateFormat.Pdf).ShouldBe("pdf");
        Format(CandidateFormat.Pdfa).ShouldBe("pdfa");

        // FS-10 §2's own row, so neither spelling is this harness's invention. Read as the values of
        // that row rather than anywhere in the section: `pdf` occurs in §2 as a file extension in
        // half a dozen examples, so a sweep of the whole section would be satisfied by prose.
        string row = Fs10FormatRow();
        foreach (CandidateFormat format in Enum.GetValues<CandidateFormat>())
        {
            row.ShouldContain(
                "`" + RendlioSheetsCli.Spell(format) + "`",
                customMessage: "FS-10 §2's `--format` row does not offer '"
                    + RendlioSheetsCli.Spell(format) + "'");
        }

        // The third value FS-10 §2 defines and this harness deliberately cannot produce: every
        // consumer here reads a PDF, so a `png` member would be a command line with no reader. Its
        // presence in the row is also the control — a row scan that matched nothing would satisfy
        // the loop above over an empty enum.
        row.ShouldContain("`png`");
    }

    /// <summary>FS-10 §2's option table row for <c>--format</c>.</summary>
    /// <returns>The whole line.</returns>
    private static string Fs10FormatRow()
    {
        string cli = File
            .ReadAllText(Path.Combine(HarnessFixturePaths.Root, "docs", "FS", "FS-10-cli.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        int start = cli.IndexOf("\n## 2. ", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-10 has no §2");
        int end = cli.IndexOf("\n## 3. ", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "FS-10 §2 does not end");

        string[] rows =
        [
            .. cli[start..end]
                .Split('\n')
                .Where(static line => line.StartsWith("| `--format`", StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBe(
            1,
            "FS-10 §2 must have exactly one `--format` row for this to read; found "
                + rows.Length.ToString(CultureInfo.InvariantCulture));

        return rows[0];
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

    /// <summary>
    /// And the format is one of them, which is what keeps two documents out of one cache entry.
    /// </summary>
    /// <remarks>
    /// A theory row of its own rather than a fourth case above, because the pin it varies is not a
    /// string: the other three are values of the record's positional members and this is the
    /// init-only one, so a row that read <c>Options with { Format = … }</c> in that table would have
    /// had to stop taking its inputs as theory data. What it holds is the reason the field exists at
    /// all — <c>format=</c> was the literal <c>pdf</c> until RE-980, and a <c>pdfa</c> render
    /// sharing a raster-cache key with the <c>pdf</c> one would hand FS-13 §3 step 2 the wrong
    /// bytes for whichever of the two ran second.
    /// </remarks>
    [Fact]
    public void The_format_changes_the_cache_identity()
    {
        string pdf = RendlioSheetsCli.CacheIdentity(Options);
        string pdfa = RendlioSheetsCli.CacheIdentity(Options with { Format = CandidateFormat.Pdfa });

        pdfa.ShouldNotBe(pdf);

        // The pdf key is UNCHANGED by the field existing, which is what lets RasterCacheTests keep
        // its committed literal and every warm cache entry keep its meaning.
        pdf.ShouldContain("format=pdf ");
        pdfa.ShouldContain("format=pdfa ");

        // Still six fields: the format took the slot that was already there rather than adding one.
        pdfa.Split(' ').Length.ShouldBe(6);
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

            // And it went to FS-13 §1.2's name for it, beside the render: `report.json`, not the
            // `candidate.report.json` a name derived from the PDF's stem would have produced. Both
            // halves are asserted because only the second one fails on the derivation — the first
            // would pass on any name the adapter and its own reader agreed between them, which is
            // exactly how §1.2's reader came to be looking for a file that was not there.
            File.Exists(Path.Combine(temp.FullName, ICandidateAdapter.ReportFileName)).ShouldBeTrue();
            File.Exists(Path.ChangeExtension(output, ".report.json")).ShouldBeFalse();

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
    /// Steps 1–3 and step 5 end to end on the real binary, with the render's own output as its
    /// oracle.
    /// </summary>
    /// <remarks>
    /// <para>A document paired with itself is the only oracle a development tree has, and it is
    /// enough to prove the steps compose: step 1 renders, step 2 rasterises both sides through the
    /// cache, step 3 finds the counts equal, and step 5 finds two identical text layers. It says
    /// nothing about fidelity, and the band A below is a statement about the pipeline.</para>
    /// <para><strong>The one finding is the compat report reaching step 5e.</strong> The render
    /// substitutes Carlito for Calibri and says so in <c>fonts.substitutions</c> (FS-09 §2), and
    /// FS-13 §3 step 5e is unconditional about what that means with the line counts unchanged:
    /// <c>N-KERN</c>, which RUBRIC §3.3 N4 makes MINOR and §6 keeps out of the band. Both sides
    /// here were drawn with the substituted face, so nothing actually differs — but the rule reads
    /// the report and the line count, not the pixels, and under the <c>ofl-only</c> profile that is
    /// the point: RUBRIC §5 reports MINOR findings "for transparency", and a profile that
    /// substitutes every font should say so on every file. Narrowing the rule to cases with a
    /// measurable difference would be this harness editing a signed rubric.</para>
    /// </remarks>
    [Fact]
    public async Task Steps_1_to_3_and_5_run_end_to_end_on_the_real_binary()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);

            // The stand-in oracle renders into its own directory. FS-13 §1.2 makes the compat
            // report's name the run directory's — `report.json`, one per render — so this row,
            // which renders twice, has to give each render a directory of its own or the second
            // report replaces the first. §1.2's own layout never has two: a run directory holds
            // one candidate.pdf.
            string oracle = Path.Combine(
                Directory.CreateDirectory(Path.Combine(temp.FullName, "oracle")).FullName,
                "oracle.pdf");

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
                ct: CancellationToken.None);

            // Two renders, two directories, two reports — asserted rather than left as a property of
            // the arrangement above. FS-13 §1.2's name is the run directory's, so it is the
            // directory that keeps two reports apart, and §6's competitor adapter puts its render in
            // the same layout under its own version: the first thing that ever reads a report by
            // §1.2's name will be reading one of several, each in its own run directory. A report
            // written to the wrong directory, or a second one written over the first, is invisible
            // to every other assertion in this row.
            File.Exists(Path.Combine(Path.GetDirectoryName(oracle)!, ICandidateAdapter.ReportFileName))
                .ShouldBeTrue("the oracle render's report belongs beside the oracle render");
            File.Exists(Path.Combine(temp.FullName, ICandidateAdapter.ReportFileName))
                .ShouldBeTrue("the candidate render's report belongs beside the candidate render");

            CandidateRenderRecord candidate = state.Candidate.ShouldNotBeNull();
            candidate.DocumentExists.ShouldBeTrue();
            candidate.EngineName.ShouldBe(RendlioSheetsCliAdapter.ProductName);
            candidate.CanonicalOptionsJson.ShouldNotBeNull();

            state.StepsSkipped.ShouldBeEmpty();
            state.Diagnostics.ShouldBeEmpty();

            // Step 5 read the two text layers and found them identical: no text diff, no drift.
            state.TextDiffs.ShouldBeEmpty();
            state.Edges.Where(static edge => edge.Measured).ShouldAllBe(edge => edge.DriftPt == 0.0);
            state.TextLayer.ShouldNotBeNull().Oracle.Pages[0].Tokens.ShouldNotBeEmpty();

            // And the only finding is the substitution the engine reported, at MINOR.
            candidate.FontSubstitutions.ShouldNotBeEmpty("the ofl-only profile has no Calibri");
            PipelineFinding kerning = state.Findings.ShouldHaveSingleItem();
            kerning.Code.ShouldBe(FindingCodes.Kerning);
            kerning.Severity.ShouldBe(FindingSeverity.Minor);
            kerning.Page.ShouldBeNull();
            kerning.Detail.ShouldContain(candidate.FontSubstitutions[0].Requested);
            kerning.Detail.ShouldContain(candidate.FontSubstitutions[0].Used);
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
                    HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName),
                    Path.Combine(temp.FullName, "candidate.pdf"),
                    input),
                Adapter(temp),
                cache: null,
                ct: CancellationToken.None);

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
    /// A render the caller has already cancelled starts no engine at all, so there is nothing to
    /// orphan.
    /// </summary>
    /// <remarks>
    /// <para><strong>This row replaces one that reddened CI two runs in three, and the reason is
    /// worth keeping.</strong> Its first draft cancelled up front and then asserted that no document
    /// appeared, reasoning that <c>Process.Start</c> observes no token so the child would certainly
    /// be alive when the kill had to happen. That reasoning was correct and was exactly the defect:
    /// the child really did start, and between the launch and the kill there is a window the parent
    /// loses under load. A unit fixture renders in about a second and
    /// <c>dotnet test rendlio.sln</c> runs thirty assemblies at once, so the continuation arrived
    /// after the render had finished and written the file. Green on Windows, green with this
    /// assembly alone, red on the lane every workflow runs on.</para>
    /// <para><strong>The launch is guarded now, and that is what makes this deterministic.</strong>
    /// No child is started, so no document can appear on any platform under any load — and the
    /// assertion is immediate rather than a poll waiting to see whether an orphan gets there. The
    /// scratch directory is asserted <em>empty</em>, not merely short of two names: nothing ran, so
    /// nothing it might have written is admissible.</para>
    /// <para>What this row therefore does <em>not</em> cover is the kill, because it no longer
    /// reaches it. <see cref="Terminating_a_live_child_kills_it_and_an_exited_one_is_a_no_op"/> pins
    /// that against a child it starts and holds open itself.</para>
    /// </remarks>
    [Fact]
    public async Task A_render_cancelled_before_it_starts_launches_no_engine()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);
            string output = Path.Combine(temp.FullName, "candidate.pdf");

            // The font directory Adapter() materialises is the only thing in there.
            string[] before = [.. Directory.EnumerateFileSystemEntries(temp.FullName)];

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

            // Immediately, and exhaustively. An engine that had started would leave candidate.pdf,
            // report.json, or the engine's own .rendlio-partial scratch file; none of them is
            // admissible, so the directory is asserted to be exactly what it was.
            Directory
                .EnumerateFileSystemEntries(temp.FullName)
                .Order(StringComparer.Ordinal)
                .ShouldBe(before.Order(StringComparer.Ordinal));

            File.Exists(output).ShouldBeFalse();
            File.Exists(Path.Combine(temp.FullName, ICandidateAdapter.ReportFileName)).ShouldBeFalse();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// The guard sits before the launch, proven by a binary that could not be launched.
    /// </summary>
    /// <remarks>
    /// <para><strong>Why this row exists beside the one above.</strong> That one asserts the
    /// consequence — nothing written — and it is one-sided: with the guard it can never fail, and
    /// <em>without</em> the guard it fails only under load, because on a quiet box the kill wins the
    /// race and the outcome looks correct. That is exactly how the defect reached CI in the first
    /// place, and it means the absence of a document cannot pin the guard's <em>position</em>.</para>
    /// <para>This one can, and deterministically, on either platform at any load: point the adapter
    /// at a path no binary lives at. A guard before <c>Process.Start</c> raises
    /// <see cref="OperationCanceledException"/>; a guard after it — or none — raises the
    /// start failure instead, because the launch is attempted first. Two different exception types
    /// from one command line, and no child is ever created either way.</para>
    /// <para>The live-token arm is the control. Without it the row would pass on an adapter that
    /// threw <see cref="OperationCanceledException"/> for some unrelated reason, or on a path where
    /// the binary happened to resolve after all.</para>
    /// </remarks>
    [Fact]
    public async Task The_cancellation_guard_runs_before_the_launch_is_attempted()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            string missing = Path.Combine(temp.FullName, "no-such-binary");
            File.Exists(missing).ShouldBeFalse();

            var adapter = new RendlioSheetsCliAdapter(Options with { FontsDirectory = temp.FullName }, missing);
            string output = Path.Combine(temp.FullName, "candidate.pdf");

            // Control arm: with a live token the launch IS attempted, and fails as a launch.
            Exception live = await Should.ThrowAsync<Exception>(
                () => adapter.ConvertAsync(Workbook, output, CancellationToken.None));
            live.ShouldNotBeAssignableTo<OperationCanceledException>(
                "a live token must reach the launch, so this arm proves the launch is attempted at all");

            // And with a cancelled one the guard gets there first, so the launch is never tried.
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();

            Exception stopped = await Should.ThrowAsync<Exception>(
                () => adapter.ConvertAsync(Workbook, output, cancelled.Token));
            stopped.ShouldBeAssignableTo<OperationCanceledException>(
                "the guard must precede Process.Start, or this would be the launch failure the "
                + "control arm just produced");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// The kill itself: a live child dies, and one that has already gone is not an error.
    /// </summary>
    /// <remarks>
    /// <para><strong>Why the child is started here rather than through the adapter.</strong> The two
    /// cancellation paths cannot pin this between them. The pre-cancelled one no longer starts a
    /// child — that is the fix above — and the mid-render one cannot assert a kill without racing
    /// the render, which is the mistake this round exists to correct. So the row starts a child it
    /// can guarantee is alive and calls the kill directly.</para>
    /// <para><strong>The child is guaranteed to block, and by a measured mechanism.</strong>
    /// <c>sheets convert -</c> buffers standard input to end of file (FS-10 §2), and an open pipe
    /// nobody writes never reaches one — measured in <c>tests/Rendlio.Cli.Tests/CliBinary</c>, whose
    /// remarks record that this exact invocation "never exits and is killed at
    /// PatienceMilliseconds, while the same handle closed exits in under a second". So the child is
    /// alive for as long as the pipe is held, on both platforms, at any load: there is no window to
    /// lose.</para>
    /// <para>The second half — that killing a corpse is a no-op — is the case the guard inside
    /// <c>Terminate</c> exists for, and it is the ordinary one on the patience path, where the child
    /// may exit between the wait giving up and the kill.</para>
    /// </remarks>
    [Fact]
    public void Terminating_a_live_child_kills_it_and_an_exited_one_is_a_no_op()
    {
        string binary = RendlioSheetsCli.Binary();
        var startInfo = new ProcessStartInfo(binary)
        {
            WorkingDirectory = HarnessFixturePaths.Root,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        if (binary.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host
                ? host
                : "dotnet";
            startInfo.ArgumentList.Add(binary);
        }

        // Reading stdin to end of file, with nobody ever writing or closing it.
        foreach (string argument in new[] { "sheets", "convert", "-", "--output", "-" })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process child = Process.Start(startInfo).ShouldNotBeNull();
        try
        {
            // Alive, and it stays alive: the pipe is held open below.
            child.WaitForExit(1_000).ShouldBeFalse(
                "the child exited on its own, so this row would pin nothing -- `sheets convert -` "
                + "is supposed to block on an unwritten standard input (FS-10 §2)");

            RendlioSheetsCliAdapter.Terminate(child);

            child.WaitForExit(30_000).ShouldBeTrue("Terminate left the child running");
            child.HasExited.ShouldBeTrue();

            // And again, on the corpse. The patience path reaches exactly this when the child exits
            // between the wait giving up and the kill.
            Should.NotThrow(() => RendlioSheetsCliAdapter.Terminate(child));
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
            }

            child.StandardInput.Close();
        }
    }

    /// <summary>
    /// A cancellation that lands while a render is in flight throws promptly and does not wait for
    /// the engine.
    /// </summary>
    /// <remarks>
    /// <para><strong>What this row can and cannot assert, stated because the previous draft got it
    /// wrong.</strong> It asserts the exception and its promptness. It does <em>not</em> assert that
    /// no document was written, and it must not: whether the token trips before or after the
    /// launch, and before or after the render completes, is a race with the engine, and an assertion
    /// about bytes would be the load-sensitive one this round removed.</para>
    /// <para>The assertion it does carry is nonetheless deterministic across every outcome of that
    /// race. Cancelled before the guard, the call throws having started nothing; cancelled after,
    /// the wait is cancelled and the kill runs; either way the call throws
    /// <see cref="OperationCanceledException"/> rather than returning an exit code, and it does so
    /// far inside the patience ceiling. The kill's own behaviour is
    /// <see cref="Terminating_a_live_child_kills_it_and_an_exited_one_is_a_no_op"/>'s.</para>
    /// </remarks>
    [Fact]
    public async Task A_cancellation_in_flight_throws_rather_than_returning_an_exit_code()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-cli-");
        try
        {
            RendlioSheetsCliAdapter adapter = Adapter(temp);

            using var cancelled = new CancellationTokenSource();
            cancelled.CancelAfter(1);

            long started = Stopwatch.GetTimestamp();
            Exception? thrown = null;
            try
            {
                await adapter.ConvertAsync(
                    Workbook,
                    Path.Combine(temp.FullName, "candidate.pdf"),
                    cancelled.Token);
            }
            catch (Exception exception)
            {
                thrown = exception;
            }

            thrown.ShouldNotBeNull();
            thrown.ShouldBeAssignableTo<OperationCanceledException>();
            Stopwatch.GetElapsedTime(started).TotalMilliseconds
                .ShouldBeLessThan(RendlioSheetsCli.PatienceMilliseconds / 2.0);
        }
        finally
        {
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
    private static string Workbook => HarnessFixturePaths.SpecFixtureFile("LAY/centering", "input.xlsx");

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
            .ReadAllText(Path.Combine(HarnessFixturePaths.Root, "docs", "FS", "FS-10-cli.md"))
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
