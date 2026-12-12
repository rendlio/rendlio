using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Engine;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/NUM/cache-determinism</c> at pipeline tier: the 10 001-code workbook — one code
/// past FS-02 §5's memo capacity, so the eviction path runs inside every conversion of it —
/// converted twice by the built binary under <c>--deterministic</c>, byte-compared, and held inside
/// a stated FS-12 §7 memory cap. This is RE-5 acceptance criterion 6's PDF half; its engine half is
/// <c>Rendlio.NumberFormats.Tests.CacheDeterminismFixtureTests</c>, and the fixture's README carries
/// both.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two processes, not two calls in one, and that is what this adds to
/// <see cref="ConvertDeterminismLimitsTests.Two_deterministic_runs_of_one_workbook_are_byte_identical"/>.</b>
/// That row drives <c>RendlioCli.Run</c> twice inside the test host, which is the right level for
/// the option table and blind to one whole class of non-determinism: .NET randomises the string
/// hash seed <em>per process</em>, so any enumeration of a <c>Dictionary</c> keyed by a format code,
/// a font name or a style key that reached the document would agree with itself across two
/// in-process runs and differ across two invocations. A workbook carrying 10 001 distinct string
/// keys is exactly where that would surface, so this tier spawns the binary — the same instrument
/// <see cref="CliBinary"/> gives <c>CliProcessContractTests</c> — and compares the files two
/// operating-system processes wrote.
/// </para>
/// <para>
/// <b>And a different workbook.</b> That row's input is <c>PDF/workbook-to-pdf</c>'s: one sheet, one
/// page, a handful of styles. This one paginates into hundreds of pages over 10 001 styles, which
/// puts FS-07 §8.3's per-page object order and FS-06 §11's subsetting under a traversal long enough
/// for an ordering that is merely usually stable to show.
/// </para>
/// <para>
/// <b>No cross-platform digest is pinned here, deliberately</b> — unlike
/// <c>Rendlio.Engine.Tests.WorkbookToPdfFixtureTests</c>, which pins one for its single-page
/// document. A digest over a document this size moves whenever pagination or row heights move, and
/// FS-03 still has feature arms in flight that legitimately would move them; pinning one would make
/// this file a landmine for changes it has no opinion about. What criterion 6 asks for is that two
/// runs agree, and that is what is asserted.
/// </para>
/// <para>
/// <b>The two runs are shared.</b> Converting this workbook is seconds of real work, so both
/// invocations happen once, behind <see cref="Sweeps"/>, and every row below reads the same pair —
/// <c>SpawnedEnvironmentTests</c>' arrangement. Each run's directory is deleted as soon as its
/// bytes have been read, so nothing static holds a temp directory open for the life of the host.
/// </para>
/// </remarks>
public sealed class CacheDeterminismSweepFixtureTests
{
    /// <summary>The fixture this tier converts.</summary>
    private const string Fixture = "NUM/cache-determinism";

    /// <summary>The styles part whose <c>numFmt</c> elements are the sweep.</summary>
    private const string StylesPart = "xl/styles.xml";

    /// <summary>
    /// FS-10 §2's <c>--reference-date</c>, spelled as a literal because <c>CliGrammar</c> exposes no
    /// constant for it — <c>CliStdinStdoutFixtureTests</c> spells it the same way, and
    /// <see cref="Every_option_these_runs_pass_is_a_row_of_the_FS10_section_2_table"/> holds it
    /// against the option table so a rename is a red row rather than an unknown argument.
    /// </summary>
    private const string ReferenceDateOption = "--reference-date";

    /// <summary>
    /// The date both runs state. Pinned rather than defaulted, and it has to be: the option's §2
    /// default is "today UTC", FS-10 §7.1 puts it in the canonical form FS-07 §8.2 hashes into the
    /// document id, and two runs that straddled midnight UTC would therefore differ by construction.
    /// The value is <c>CliStdinStdoutFixtureTests</c>' for no reason beyond having one.
    /// </summary>
    private const string ReferenceDate = "2026-08-19";

    /// <summary>
    /// The FS-12 §7 cap both runs are held inside, in the megabytes <c>--max-memory</c> counts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Measured, and the margin is a factor rather than a race</b> — <c>CliExitCodeLadderTests</c>'
    /// phrase for the same problem read from the other end. FS-12 §7 item 1 samples
    /// <c>Environment.WorkingSet</c>, so the number a cap is compared against includes the runtime's
    /// own baseline and whatever slack the collector is holding; what makes it usable here is that a
    /// spawned run's working set is that run's and nothing else's, which is precisely what an
    /// in-process assertion cannot have (one test host runs every class in this assembly). Swept
    /// over this workbook on both platforms this repo gates on, because a working set is exactly the
    /// kind of number that differs between them: on win-x64 Debug <c>--max-memory 96</c> ends in
    /// exit 4 and <c>128</c> completes, and in CI's own container (linux-x64 Release,
    /// <c>mcr.microsoft.com/dotnet/sdk:10.0</c>) the band is <c>128</c> and <c>160</c>. This cap is
    /// between three and four times the higher of the two peaks — a factor, not a race.
    /// </para>
    /// <para>
    /// <b>What the row can and cannot falsify, stated rather than implied.</b> It catches a
    /// layout-or-render path that retains something <em>page-sized</em> per format code: at
    /// 10 001 codes this cap leaves on the order of forty kilobytes each, so a retained subset, a
    /// glyph raster or a content stream per code breaches it. It does not catch a thin per-code
    /// retention — 10 001 compiled programs are single-digit megabytes — and it is not asked to:
    /// that is the memo bound, and <c>CacheDeterminismFixtureTests</c> pins it on
    /// <c>NumberFormatEngine.CacheCount</c>, where the claim is entries rather than bytes.
    /// </para>
    /// </remarks>
    private const int CapMegabytes = 512;

    /// <summary>FS-10 §4 row 1 — the document is written and the report carries warnings.</summary>
    /// <remarks>
    /// A warnings entry in the report puts FS-09 §4's ladder above <c>success</c>.
    /// </remarks>
    private static readonly int Warnings = ReportStatus.Warnings.ToExitCode();

    /// <summary>The temp-directory prefix this suite's runs are created under.</summary>
    private const string OutputPrefix = "rendlio-num-cache-determinism-";

    /// <summary>The document each run is told to write.</summary>
    private const string DocumentName = "out.pdf";

    /// <summary>The FS-09 report each run is told to write beside it.</summary>
    private const string ReportName = "report.json";

    /// <summary>
    /// The report section FS-14 §5 item 8 — the determinism rule under "Behavioural contracts" —
    /// excludes from "value-identical reports": the one thing about a run that is a measurement of
    /// the box rather than of the input.
    /// </summary>
    private const string TimingsSection = "timings";

    /// <summary>
    /// The two invocations, run once. Both are the same command line but for the directory they
    /// write into, which reaches argv twice — as <c>-o</c> and as <c>--report</c> — and is kept out
    /// of the canonical form both times: FS-10 §7.1 excludes the first as a stream endpoint
    /// (class 1) and the second as a diagnostic destination (class 2). Two runs whose only
    /// difference the form carried could not be byte-identical, because FS-07 §8.2 hashes it.
    /// </summary>
    private static readonly Lazy<SweepRun[]> Sweeps = new(static () => [Convert(), Convert()]);

    [Fact]
    public void Every_option_these_runs_pass_is_a_row_of_the_FS10_section_2_table()
    {
        // The guard ConvertDeterminismLimitsTests puts on its own reads, for this file's. Every
        // option these runs pass is here, so the row's name is the whole list rather than the part
        // of it that looked fragile: four come from constants and cannot drift, --reference-date is
        // a literal, and a renamed row would make these runs exit 3 on an unknown argument with
        // every assertion below reporting the wrong cause. `-o` resolves through CliOption.Matches,
        // which reads the ShortName as well as the Name.
        string[] passed =
        [
            CliGrammar.ShortOutputOption,
            CliGrammar.DeterministicOption,
            CliGrammar.ReportOption,
            ResourceLimits.MaxMemoryFlag,
            ReferenceDateOption,
        ];

        foreach (string option in passed)
        {
            CliGrammar.FindConvertOption(option).ShouldNotBeNull(
                $"'{option}' is passed by this front and is not in the option table.");
        }
    }

    [Fact]
    public void The_input_is_the_workbook_its_ledger_row_says_it_is()
    {
        // The bytes this tier converts are the bytes the engine tier sweeps and the bytes
        // spec/excel-verdicts.json carries a verdict for. The fixture is generated
        // (tests/Rendlio.Harness/NumFixtures.cs) and its regeneration is SHA-256-pinned, so a
        // regenerated input reds this named row rather than leaving the ledger's hash to describe a
        // file that has moved.
        using var ledger = JsonDocument.Parse(
            File.ReadAllText(
                Path.Combine(CliTestPaths.Root, "spec", "excel-verdicts.json"),
                Encoding.UTF8));

        JsonElement row = ledger.RootElement.GetProperty("workbooks").EnumerateArray()
            .Where(static entry => string.Equals(
                entry.GetProperty("path").GetString(),
                $"spec/fixtures/{Fixture}/input.xlsx",
                StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem(
                "every committed workbook under spec/ owes exactly one ledger row (XLV030): "
                + $"spec/fixtures/{Fixture}/input.xlsx");

        System.Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(InputPath))).ShouldBe(
            row.GetProperty("sha256").GetString(),
            "spec/excel-verdicts.json describes different bytes than the ones this tier converts.");

        // And the verdict is the refusal the fixture's README argues for at length: 10 001 custom
        // formats is about fifty times Excel's own per-workbook limit, so no Excel reading exists
        // for this input and none is wanted — the assertion below compares two Rendlio runs over
        // bytes Rendlio reads without complaint.
        row.GetProperty("verdict").GetString().ShouldBe("refuses-by-design");
    }

    [Fact]
    public void The_workbook_carries_one_more_format_code_than_the_memo_holds()
    {
        // The tier's premise, stated where the tier is rather than only in the engine's own suite:
        // at exactly the capacity nothing is ever evicted, so a sweep one code short would render
        // this file's byte comparison a statement about a cache that never crossed its boundary.
        // Counted against the engine's constant, so raising the capacity moves this row instead of
        // leaving a literal behind.
        Formats(StylesPart).ShouldBe(
            NumberFormatLimits.CompiledFormatCacheCapacity + 1,
            $"{Fixture}/input.xlsx no longer carries one numFmt per code past FS-02 §5's capacity, "
            + "so a conversion of it no longer runs the eviction path this tier exists to cross.");
    }

    [Fact]
    public void Each_deterministic_run_wrote_one_document_and_one_report()
    {
        foreach (SweepRun run in Sweeps.Value)
        {
            run.ExitCode.ShouldBe(ReportStatus.Success.ToExitCode(), run.Diagnostics);

            run.Names.ShouldBe(
                [DocumentName, ReportName],
                "FS-12 §10 items 1-2 promote both and leave no '.rendlio-partial' sibling. Wrote: "
                + string.Join(", ", run.Names) + ". " + run.Diagnostics);

            // The magic bytes and a floor as well as the name: a zero-byte file at the right path is
            // what a half-wired write site leaves, and the name alone cannot tell the two apart.
            Encoding.ASCII.GetString(run.Pdf, 0, 5).ShouldBe("%PDF-");
            run.Pdf.Length.ShouldBeGreaterThan(1024, "a PDF this engine wrote is not a stub.");
        }
    }

    [Fact]
    public void Two_deterministic_runs_of_the_sweep_in_two_processes_are_byte_identical()
    {
        // RE-5 criterion 6's PDF half. FS-07 §8 pins both DocInfo dates, derives the document id
        // from the input and the FS-10 §7.1 byte form, fixes the object traversal order and makes
        // every subset tag content-derived, so two --deterministic invocations over one workbook
        // differ in nothing at all — including across the 10 001-code sweep, where FS-02 §5's
        // eviction runs and has to be output-neutral at document scale rather than only at the
        // engine's own.
        (SweepRun first, SweepRun second) = Pair();

        // Restated locally rather than left to the row above: two runs that both refused would have
        // written no document, and a comparison of two empty arrays passes.
        first.Pdf.Length.ShouldBeGreaterThan(1024, first.Diagnostics);
        second.Pdf.Length.ShouldBeGreaterThan(1024, second.Diagnostics);

        second.Pdf.ShouldBe(
            first.Pdf,
            "two --deterministic runs of the 10 001-code workbook wrote different documents. The "
            + "engine tier (CacheDeterminismFixtureTests) says the format engine's own output does "
            + "not depend on the state of its memo, so a difference here is downstream of it — in "
            + "layout, in the emitter, or in something enumerated in the order a hash table "
            + "happened to hold it, which two processes see differently and two calls in one do "
            + "not.");
    }

    [Fact]
    public void The_two_runs_reports_agree_on_everything_but_their_timings()
    {
        // FS-14 §5 item 8's other half — "value-identical reports except `timings`" — which is a
        // determinism claim the document cannot make: a warning list built in a non-deterministic
        // order, or a feature count that depended on traversal, lands in the report and not
        // necessarily in the PDF.
        (SweepRun first, SweepRun second) = Pair();

        first.Report.ShouldContain(
            $"\"{TimingsSection}\"",
            Case.Sensitive,
            "the section this row excludes is not in the report, so removing it excludes nothing "
            + "and the comparison below is over a document that may not be the one FS-09 emits.");

        Untimed(second.Report).ShouldBe(
            Untimed(first.Report),
            "the two runs' reports differ outside `timings`, which FS-14 §5 item 8 makes the only "
            + "section two runs of one input may disagree on.");
    }

    [Fact]
    public void The_sweep_completed_inside_the_stated_memory_cap()
    {
        // FS-12 §7 at pipeline scale. Two halves, and the second is the one that keeps the row from
        // being a no-op: that the run finished, and that the cap it finished under is the one the
        // flag asked for. `--max-memory` is an included row of FS-10 §7.1's table — none of its
        // three exclusion classes reaches it — so it enters the canonical form as `maxMemoryBytes`
        // and the resolved byte count is in the report's own options block. §7.1's worked example is
        // this command line: `--max-memory 512` echoes "maxMemoryBytes":536870912. A flag that never
        // reached the governor would leave a null there — the table's own "or null when no cap is in
        // force" — and the run would have completed under no cap at all.
        long expected = CapMegabytes * ResourceLimits.BytesPerMegabyte;

        foreach (SweepRun run in Sweeps.Value)
        {
            run.ExitCode.ShouldNotBe(
                ReportStatus.ResourceLimit.ToExitCode(),
                $"the sweep passed the {CapMegabytes} MB cap FS-12 §7 measured it against. Either "
                + "the pipeline began holding per-code state, or this box's floor moved; the cap's "
                + "own remarks carry the measurement it was chosen from. " + run.Diagnostics);

            Options(run.Report)[CanonicalOptions.MaxMemoryBytesKey]!.GetValue<long>().ShouldBe(
                expected,
                $"'{ResourceLimits.MaxMemoryFlag} {CapMegabytes}' did not become the run's cap, so "
                + "this row measured a run that was never bounded.");
        }
    }

    [Fact]
    public void The_sweep_paginated_rather_than_landing_on_one_page()
    {
        // Why the page count is read at all: FS-07 §8.3's tail is "then per page: page object,
        // content stream", and a single-page document cannot show that the pair interleaves —
        // PDF/deterministic-double-run's README makes that argument for two pages, and this is the
        // same argument at hundreds. The exact count is deliberately NOT pinned: it is a function
        // of row heights and page assembly, both FS-03's to move, and this file has no opinion on
        // either.
        (SweepRun first, SweepRun second) = Pair();

        int pages = Pages(first.Report);

        pages.ShouldBeGreaterThan(
            1,
            "the 10 001-cell sweep landed on one page, so the byte comparison above no longer "
            + "covers a multi-page traversal.");

        Pages(second.Report).ShouldBe(pages, "the two runs disagree about how many pages they wrote.");
    }

    /// <summary>The two runs, named.</summary>
    /// <returns>The first and the second invocation.</returns>
    private static (SweepRun First, SweepRun Second) Pair() => (Sweeps.Value[0], Sweeps.Value[1]);

    /// <summary>The fixture's committed workbook.</summary>
    private static string InputPath => CliTestPaths.FixtureInput(Fixture);

    /// <summary>
    /// How many <c>numFmt</c> elements a part of the committed workbook declares.
    /// </summary>
    /// <param name="part">The package part to read.</param>
    /// <returns>The count.</returns>
    /// <remarks>
    /// Counted over the part's text rather than through <c>Rendlio.Ooxml</c>'s reader, for the
    /// reason the fixture's own provenance gives: a count taken with the code under test could not
    /// falsify a change to it. <c>DiagnoseCellContentPrivacyTests</c> reads a committed package the
    /// same way in this project.
    /// </remarks>
    private static int Formats(string part)
    {
        using ZipArchive package = ZipFile.OpenRead(InputPath);
        ZipArchiveEntry entry = package.GetEntry(part)
            ?? throw new InvalidOperationException($"{Fixture}/input.xlsx has no {part}.");

        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        string text = reader.ReadToEnd();

        int count = 0;
        for (int at = text.IndexOf("<numFmt ", StringComparison.Ordinal); at >= 0;)
        {
            count++;
            at = text.IndexOf("<numFmt ", at + 1, StringComparison.Ordinal);
        }

        return count;
    }

    /// <summary>The FS-09 report's <c>options</c> block.</summary>
    /// <param name="report">The report's text.</param>
    /// <returns>The block.</returns>
    /// <remarks>
    /// The envelope's key is a literal because <c>CompatibilityReportSerializer</c> writes it as
    /// one; the key <em>inside</em> the block is <c>CanonicalOptions</c>', because FS-10 §7.1's key
    /// set is the same one FS-07 §8.2 hashes. <c>ConvertDeterminismLimitsTests</c> reads it the
    /// same way.
    /// </remarks>
    private static JsonObject Options(string report) => Parsed(report)["options"]!.AsObject();

    /// <summary>The FS-09 report's page count.</summary>
    /// <param name="report">The report's text.</param>
    /// <returns>The count.</returns>
    private static int Pages(string report) => Parsed(report)["pages"]!["count"]!.GetValue<int>();

    /// <summary>The report with <see cref="TimingsSection"/> removed, re-serialized.</summary>
    /// <param name="report">The report's text.</param>
    /// <returns>The remaining document, as one string.</returns>
    /// <remarks>
    /// Through the object model on both sides rather than by cutting the text, so the comparison is
    /// over what the report <em>says</em> and not over how the writer happened to indent it.
    /// </remarks>
    private static string Untimed(string report)
    {
        JsonObject parsed = Parsed(report);
        parsed.Remove(TimingsSection);
        return parsed.ToJsonString();
    }

    /// <summary>The report, parsed.</summary>
    /// <param name="report">The report's text.</param>
    /// <returns>The envelope.</returns>
    /// <remarks>
    /// The empty case is named rather than left to <see cref="JsonNode"/>'s parser, which raises a
    /// <see cref="JsonException"/> about position 0. <see cref="Convert"/> reports no bytes for an
    /// artifact a run did not write, so this is the path a run refused before its report
    /// destination was usable takes — and the row that owns such a refusal reds with its exit code
    /// and diagnostics anyway, so all this buys is that a reader who arrives here first is told
    /// which file is missing instead of that a document was malformed.
    /// </remarks>
    private static JsonObject Parsed(string report)
    {
        if (report.Length == 0)
        {
            throw new InvalidOperationException(
                $"the run wrote no {ReportName}, so it has no FS-09 envelope to read.");
        }

        return JsonNode.Parse(report)?.AsObject()
            ?? throw new InvalidOperationException("the run's report is not a JSON object.");
    }

    /// <summary>
    /// Converts the fixture once, in a process of its own, and reports what it left behind.
    /// </summary>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The directory is deleted before this returns: the run's artifacts are read into the record,
    /// so a static holding two of these does not hold two temp directories for the life of the test
    /// host. <c>DocumentOutput</c> is the disposable shape for the rows that keep one open.
    /// </remarks>
    private static SweepRun Convert()
    {
        string directory = Directory.CreateTempSubdirectory(OutputPrefix).FullName;

        try
        {
            BinaryRun run = CliBinary.Spawn(
            [
                "sheets",
                CliGrammar.Convert,
                InputPath,
                CliGrammar.ShortOutputOption,
                Path.Combine(directory, DocumentName),
                CliGrammar.DeterministicOption,
                ReferenceDateOption,
                ReferenceDate,
                ResourceLimits.MaxMemoryFlag,
                CapMegabytes.ToString(CultureInfo.InvariantCulture),
                CliGrammar.ReportOption,
                Path.Combine(directory, ReportName),
            ]);

            string[] names =
            [
                .. Directory.EnumerateFileSystemEntries(directory)
                    .Select(Path.GetFileName)
                    .OfType<string>()
                    .Order(StringComparer.Ordinal),
            ];

            return new SweepRun(
                run.ExitCode,
                run.Diagnostics,
                names,
                Read(directory, DocumentName),
                names.Contains(ReportName, StringComparer.Ordinal)
                    ? File.ReadAllText(Path.Combine(directory, ReportName), Encoding.UTF8)
                    : string.Empty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>One of a run's artifacts, or no bytes when the run did not write it.</summary>
    /// <param name="directory">The run's directory.</param>
    /// <param name="name">The file's name.</param>
    /// <returns>The bytes.</returns>
    /// <remarks>
    /// A missing file is empty rather than a throw, so a refused run is diagnosed by the row that
    /// owns the refusal — with the exit code and the diagnostics in its message — instead of by an
    /// IO exception out of this factory that every row in the class would then report.
    /// </remarks>
    private static byte[] Read(string directory, string name)
    {
        string path = Path.Combine(directory, name);
        return File.Exists(path) ? File.ReadAllBytes(path) : [];
    }

    /// <summary>What one invocation of the sweep left behind.</summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="Diagnostics">Everything the run wrote to standard error, newlines normalised.</param>
    /// <param name="Names">Every entry in the run's output directory, ordered.</param>
    /// <param name="Pdf">The document's bytes, or empty when the run wrote none.</param>
    /// <param name="Report">The FS-09 report's text, or empty when the run wrote none.</param>
    private sealed record SweepRun(
        int ExitCode,
        string Diagnostics,
        string[] Names,
        byte[] Pdf,
        string Report);
}
