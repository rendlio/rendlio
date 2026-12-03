using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// The generator behind the FS-13 §Fixtures pairs under <c>spec/fixtures/HARNESS/</c>. Each row of
/// that table names one difference between an oracle PDF and a candidate PDF, and this type is the
/// only place that difference is expressed.
/// </summary>
/// <remarks>
/// <para><b>Same contract as <see cref="NumFixtures"/>:</b> the committed bytes are what the tests
/// read, and this exists so they can be rebuilt and inspected rather than excavated. Every pair is
/// a one-line difference from a shared page, so what a row is <em>about</em> is legible from the
/// call site rather than from a hex dump.</para>
/// <para><b>The shared page.</b> Eight rows of three columns — a region name, a period label and an
/// amount — laid out at fixed column left-edges and a fixed row pitch. Both halves of the layout
/// are load-bearing: FS-13 §3 step 5e forms a <em>column edge line</em> from ≥ 3 oracle word
/// left-edges within 0.5 pt and a <em>row line</em> from ≥ 3 baselines, so four rows over three
/// columns give three column edge lines and four row lines with nothing left over. Every word in
/// the table is distinct, so the per-page longest-common-subsequence alignment of step 5b has
/// exactly one reading.</para>
/// <para><b>Amounts carry U+00A0.</b> `1 234,56` is written with the no-break space fr-FR groups
/// with, because FS-13 §Fixtures' number-typo row spells the amount that way. Note that step 5a
/// collapses whitespace and step 5's tokens are whitespace-delimited, so whether that amount is one
/// token or two is not settled by the FS; the fixture is built so its finding <em>codes</em> and its
/// verdict band are the same either way, and its expected fragment therefore constrains no finding
/// count.</para>
/// <para><b>The totals are real.</b> 1 234,56 + 987,00 + 1 002,45 + 512,10 + 77,90 + 640,00 =
/// 4 454,01. A reader who checks the arithmetic should find it holds; a fixture whose data is
/// nonsense invites the suspicion that its expectations are too.</para>
/// </remarks>
internal static class HarnessPairs
{
    /// <summary>FS-13 §Fixtures row 1 — whole pipeline on byte-identical PDFs.</summary>
    internal const string IdenticalPair = "harness-identical-pair";

    /// <summary>FS-13 §Fixtures row 2 — step 3's early exit.</summary>
    internal const string PageCountMismatch = "harness-pagecount-mismatch";

    /// <summary>FS-13 §Fixtures row 3 — the numeric-token rule.</summary>
    internal const string NumberTypo = "harness-number-typo";

    /// <summary>FS-13 §Fixtures row 4 — the text diff.</summary>
    internal const string MissingWord = "harness-missing-word";

    /// <summary>FS-13 §Fixtures row 5 — the garble detector.</summary>
    internal const string GarbledRun = "harness-garbled-run";

    /// <summary>FS-13 §Fixtures row 6 — cross-page reconciliation.</summary>
    internal const string PageBreakShift = "harness-pagebreak-shift";

    /// <summary>FS-13 §Fixtures row 7 — edge drift, MAJOR.</summary>
    internal const string Drift5Pt = "harness-drift-5pt";

    /// <summary>FS-13 §Fixtures row 8 — edge drift, MINOR.</summary>
    internal const string Drift3Pt = "harness-drift-3pt";

    /// <summary>FS-13 §Fixtures row 9 — the SSIM floor.</summary>
    internal const string SsimDegraded = "harness-ssim-degraded";

    /// <summary>FS-13 §Fixtures row 10 — the region colour metric.</summary>
    internal const string ColourDelta = "harness-colour-delta";

    /// <summary>
    /// FS-13 §Fixtures row 11. It has no pair: it is a corpus tree for <c>harness validate</c> and
    /// is asserted in <c>tests/Rendlio.Harness.Cli.Tests/FixtureTests.cs</c>. Named here only so the
    /// manifest test can pin every row of the table from one list.
    /// </summary>
    internal const string MetaInvalid = "harness-meta-invalid";

    /// <summary>
    /// FS-13 §Fixtures row 12. It has no pair either: it is two prepared <em>oracle trees</em> for
    /// <c>harness rebaseline</c> (FS-13 §2.4 step 3), and is asserted in
    /// <c>tests/Rendlio.Harness.Cli.Tests/RebaselineFixtureTests.cs</c>. The bytes are generated
    /// here, from the same shared page every pair above is built from.
    /// </summary>
    internal const string RebaselineDrift = "harness-rebaseline-drift";

    /// <summary>FS-13 §Fixtures row 13 — RUBRIC §8 met on a tag beyond the release.</summary>
    /// <remarks>
    /// This and the three below have no pair either: their inputs are a prepared <c>meta.yaml</c>
    /// and a prepared <c>report.json</c> (FS-13 §Fixtures' amendment of 2026-11-22), and they are
    /// asserted in <c>tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs</c>, which is
    /// where the sidecar reader and the registry both are. Named here for the same reason
    /// <see cref="MetaInvalid"/> is: the table's rows are pinned from one list.
    /// </remarks>
    internal const string HonestyPass = "harness-honesty-pass";

    /// <summary>FS-13 §Fixtures row 14 — RUBRIC §8's absent entry.</summary>
    internal const string HonestyMiss = "harness-honesty-miss";

    /// <summary>FS-13 §Fixtures row 15 — RUBRIC §8's excluded status.</summary>
    internal const string HonestyRendered = "harness-honesty-rendered";

    /// <summary>FS-13 §Fixtures row 16 — RUBRIC §8's <c>ofl-only</c> clause.</summary>
    internal const string HonestySubstitution = "harness-honesty-substitution";

    /// <summary>FS-13 §Fixtures row 17 — §4.2's gate arithmetic over prepared inputs.</summary>
    /// <remarks>
    /// The seventh row that is not a pair, and the only one whose inputs are three documents rather
    /// than two: a prepared baseline, a prepared waiver list and a prepared score set. §4.2
    /// compares BANDS, and a band is a letter and a count by the time that arithmetic sees it, so
    /// there is nothing here to render. Asserted in
    /// <c>tests/Rendlio.Harness.Cli.Tests/BaselineGateFixtureTests.cs</c>, which is where the two
    /// committed readers are.
    /// </remarks>
    internal const string BaselineGate = "harness-baseline-gate";

    /// <summary>FS-13 §Fixtures row 18 — RUBRIC §10's worked example, end to end.</summary>
    /// <remarks>
    /// The eighth row that is not a pair, and the first whose prepared inputs are <c>score.json</c>
    /// documents: FS-13 §5's export measures nothing, so what stands in for a render here is what
    /// step 6 already wrote. Three of them, for one sidecar, because RUBRIC §10 grades one file in
    /// three worlds. Asserted in <c>tests/Rendlio.Harness.Cli.Tests/Rubric10WorkedExampleTests.cs</c>,
    /// which is the assembly that can drive the verb; named here for <see cref="MetaInvalid"/>'s
    /// reason, so the table's rows are pinned from one list.
    /// </remarks>
    internal const string WorkedExample = "harness-worked-example";

    /// <summary>FS-13 §Fixtures row 19 — step 3's per-sheet page-count compare.</summary>
    /// <remarks>
    /// The ninth row that is not a pair, and the second whose inputs are neither PDFs nor
    /// workbooks: step 3's per-sheet half reads an <c>&lt;id&gt;.oracle.json</c>'s
    /// <c>sheetPages</c> and an FS-09 compat report's <c>sheets[]</c>, which is the shape the four
    /// <see cref="Honesty"/> rows already have one document further on. Asserted in
    /// <c>SheetPageCountTests</c>.
    /// </remarks>
    internal const string SheetPageCount = "harness-sheet-pagecount";

    /// <summary>FS-13 §Fixtures row 20 — §1.8's aggregate over a prepared battery run.</summary>
    /// <remarks>
    /// The tenth row that is not a pair, and the first whose prepared inputs are a whole run rather
    /// than a document or two: FS-13 §1.8's aggregate measures nothing, so what stands in for a
    /// population here is the ledger, the plan, the export document and the per-profile scores an
    /// earlier step already wrote. Asserted in
    /// <c>tests/Rendlio.Harness.Cli.Tests/BatteryAggregateFixtureTests.cs</c>, which is the assembly
    /// that can drive the verb; named here for <see cref="MetaInvalid"/>'s reason, so the table's
    /// rows are pinned from one list.
    /// </remarks>
    internal const string BatteryAggregate = "harness-battery-aggregate";

    /// <summary>The fixture area these all live under.</summary>
    internal const string Area = "HARNESS";

    /// <summary>The oracle half of a pair.</summary>
    internal const string OracleFileName = "oracle.pdf";

    /// <summary>The candidate half of a pair.</summary>
    internal const string CandidateFileName = "candidate.pdf";

    /// <summary>The expected <c>score.json</c> fragment beside a pair.</summary>
    internal const string FragmentFileName = "expected.score.json";

    /// <summary>The probe-region file, present only where a row needs one.</summary>
    internal const string RegionsFileName = "regions.json";

    /// <summary>
    /// The expected fragment beside FS-13 §Fixtures row 12's two trees. Not
    /// <see cref="FragmentFileName"/>: what that row produces is a re-baseline review report and not
    /// a <c>score.json</c>, and a fragment named after the wrong document would be read by the wrong
    /// suite.
    /// </summary>
    internal const string RebaselineFragmentFileName = "expected.review.json";
    /// <summary>The prepared compat report a RUBRIC §8 row is evaluated against.</summary>
    internal const string ReportFileName = "report.json";

    /// <summary>The expected RUBRIC §8 outcome beside a honesty row's two documents.</summary>
    internal const string HonestyFragmentFileName = "expected.honesty.json";

    /// <summary>The prepared oracle sidecar FS-13 §Fixtures row 19 compares against.</summary>
    internal const string OracleSidecarFileName = "oracle.json";

    /// <summary>
    /// The expected fragment beside FS-13 §Fixtures row 19's two documents. Not
    /// <see cref="FragmentFileName"/>: what that row produces is a per-sheet comparison and no
    /// <c>score.json</c> at all — the rule <see cref="RebaselineFragmentFileName"/> states.
    /// </summary>
    internal const string SheetPagesFragmentFileName = "expected.sheetpages.json";

    /// <summary>
    /// The expected fragment beside FS-13 §Fixtures row 18's three score documents. Not
    /// <see cref="FragmentFileName"/>: what that row expects is an <em>aggregate</em>, and a
    /// fragment named after the wrong document would be read by the wrong suite — the rule
    /// <see cref="RebaselineFragmentFileName"/> already states.
    /// </summary>
    internal const string BenchmarksFragmentFileName = "expected.benchmarks.json";

    /// <summary>
    /// The three prepared <c>score.json</c> documents of FS-13 §Fixtures row 18, in RUBRIC §10's
    /// order: its verdict row, then its two counterfactuals.
    /// </summary>
    internal static IReadOnlyList<string> WorkedExampleScores { get; } =
    [
        "base.score.json",
        "counterfactual-1.score.json",
        "counterfactual-2.score.json",
    ];

    /// <summary>Media-box width, points.</summary>
    internal const double PageWidthPt = 612.0;

    /// <summary>Media-box height, points.</summary>
    internal const double PageHeightPt = 792.0;

    /// <summary>Baseline of the first row slot, measured from the page's top edge, points.</summary>
    internal const double FirstBaselineTopPt = 96.0;

    /// <summary>Distance between row baselines, points.</summary>
    internal const double RowPitchPt = 20.0;

    /// <summary>The size every run is drawn at, points.</summary>
    internal const double FontSizePt = 10.0;

    /// <summary>The plain font resource: Helvetica, WinAnsiEncoding, no <c>/ToUnicode</c>.</summary>
    internal const string PlainFontKey = "F1";

    /// <summary>
    /// The broken font resource: the same Helvetica, drawing the same glyphs, with a
    /// <c>/ToUnicode</c> CMap that maps four of the six codes to U+FFFD.
    /// </summary>
    internal const string GarbledFontKey = "F2";

    /// <summary>The word the garble is applied to — six distinct letters, so the CMap is unambiguous.</summary>
    internal const string GarbledWord = "Region";

    /// <summary>The amount the candidate mistypes: the last two digits transposed.</summary>
    internal const string TypedAmount = "1\u00A0234,65";

    /// <summary>Column-1 shift in the MAJOR drift pair, points — past FS-13 §3 step 5e's 4.0 pt.</summary>
    internal const double MajorDriftPt = 5.0;

    /// <summary>Column-1 shift in the MINOR drift pair, points — inside (0.5, 4.0].</summary>
    internal const double MinorDriftPt = 3.0;

    /// <summary>Left edge of the stripe field and of the conditional-formatting probe, points.</summary>
    internal const double FieldLeftPt = 72.0;

    /// <summary>Top edge of the stripe field and of the conditional-formatting probe, points.</summary>
    internal const double FieldTopPt = 240.0;

    /// <summary>Width of the stripe field, points.</summary>
    internal const double StripeFieldWidthPt = 220.0;

    /// <summary>Height of the stripe field, points.</summary>
    internal const double StripeFieldHeightPt = 110.0;

    /// <summary>Stripe period, points: one inked stripe plus one gap.</summary>
    internal const double StripePeriodPt = 4.0;

    /// <summary>Inked width within one stripe period, points — half of it, so the mean is 50 % grey.</summary>
    internal const double StripeInkPt = 2.0;

    /// <summary>Width of the conditional-formatting probe region, points.</summary>
    internal const double CfProbeWidthPt = 180.0;

    /// <summary>Height of the conditional-formatting probe region, points.</summary>
    internal const double CfProbeHeightPt = 48.0;

    /// <summary>Left edges of the three columns, points from the page's left edge.</summary>
    internal static IReadOnlyList<double> ColumnLeftsPt { get; } = [72.0, 216.0, 360.0];

    /// <summary>
    /// The ten pairs, in the order FS-13 §Fixtures lists them. <see cref="MetaInvalid"/> is not one
    /// of them: it has no pair.
    /// </summary>
    internal static IReadOnlyList<string> All { get; } =
    [
        IdenticalPair,
        PageCountMismatch,
        NumberTypo,
        MissingWord,
        GarbledRun,
        PageBreakShift,
        Drift5Pt,
        Drift3Pt,
        SsimDegraded,
        ColourDelta,
    ];

    /// <summary>
    /// The four rows that exercise RUBRIC §8, in the order FS-13 §Fixtures lists them. None of them
    /// is a pair.
    /// </summary>
    internal static IReadOnlyList<string> Honesty { get; } =
    [
        HonestyPass,
        HonestyMiss,
        HonestyRendered,
        HonestySubstitution,
    ];

    /// <summary>
    /// Every row of FS-13 §Fixtures, in the FS's order — the ten pairs above, then the ten rows
    /// that are not pairs.
    /// </summary>
    internal static IReadOnlyList<string> AllRows { get; } =
    [
        .. All,
        MetaInvalid,
        RebaselineDrift,
        .. Honesty,
        BaselineGate,
        WorkedExample,
        SheetPageCount,
        BatteryAggregate,
    ];

    /// <summary>The ledger FS-13 §Fixtures row 20 prepares — §1.8's own file name.</summary>
    internal const string BatteryLedgerFileName = "ledger.tsv";

    /// <summary>The plan document beside it.</summary>
    internal const string BatteryPlanFileName = "plan.json";

    /// <summary>The export document beside it.</summary>
    internal const string BatteryExportFileName = "export.json";

    /// <summary>
    /// The expected fragment beside FS-13 §Fixtures row 20's prepared run. Not
    /// <see cref="FragmentFileName"/>: what that row expects is an <em>aggregate</em>, and a
    /// fragment named after the wrong document would be read by the wrong suite — the rule
    /// <see cref="RebaselineFragmentFileName"/> already states.
    /// </summary>
    internal const string BatteryFragmentFileName = "expected.battery.json";

    /// <summary>The profile directory row 20's prepared scores live under.</summary>
    internal const string BatteryProfile = "ms-fonts";

    /// <summary>The three handles row 20 prepares a score and a report for, in handle order.</summary>
    internal static IReadOnlyList<string> BatteryScoredHandles { get; } =
        ["BAT-0001", "BAT-0002", "BAT-0003"];

    /// <summary>The mean of the stripe field: 50 % coverage of black on white.</summary>
    internal static MinimalPdfColour StripeFieldMean { get; } = new(128, 128, 128);

    /// <summary>The oracle's conditional-formatting fill.</summary>
    internal static MinimalPdfColour CfOracleFill { get; } = new(0x63, 0x8E, 0xC6);

    /// <summary>The candidate's conditional-formatting fill — CIEDE2000 8.000 from the oracle's.</summary>
    internal static MinimalPdfColour CfCandidateFill { get; } = new(0x5C, 0x95, 0xB4);

    /// <summary>The eight rows of the shared sheet: region, period, amount.</summary>
    internal static IReadOnlyList<IReadOnlyList<string>> Sheet { get; } =
    [
        ["Region", "Period", "Amount"],
        ["North", "P1", "1\u00A0234,56"],
        ["South", "P2", "987,00"],
        ["East", "P3", "1\u00A0002,45"],
        ["West", "P4", "512,10"],
        ["Centre", "P5", "77,90"],
        ["Islands", "P6", "640,00"],
        ["Total", "P7", "4\u00A0454,01"],
    ];

    /// <summary>The oracle half of one pair.</summary>
    /// <param name="fixtureId">One of <see cref="All"/>.</param>
    /// <returns>The document model.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one of the ten pairs.</exception>
    internal static MinimalPdfDocument Oracle(string fixtureId) => fixtureId switch
    {
        IdenticalPair => Document(FrontPage()),
        PageCountMismatch => Document(FrontPage(), BackPage()),
        NumberTypo => Document(FrontPage()),
        MissingWord => Document(FrontPage()),
        GarbledRun => Document(FrontPage()),
        PageBreakShift => Document(FrontPage(), BackPage()),
        Drift5Pt => Document(FrontPage()),
        Drift3Pt => Document(FrontPage()),
        SsimDegraded => Document(FrontPage(StripeField())),
        ColourDelta => Document(FrontPage([CfProbeFill(CfOracleFill)])),
        _ => throw Unknown(fixtureId),
    };

    /// <summary>The candidate half of one pair.</summary>
    /// <param name="fixtureId">One of <see cref="All"/>.</param>
    /// <returns>The document model.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one of the ten pairs.</exception>
    internal static MinimalPdfDocument Candidate(string fixtureId) => fixtureId switch
    {
        // Byte-identical to its oracle, which is what the row says and what makes every metric in
        // the pipeline exactly its identity value rather than nearly so.
        IdenticalPair => Document(FrontPage()),

        // One page against the oracle's two. Nothing else differs, so the C-PAGE-COUNT the row
        // expects cannot be a side effect of some other divergence.
        PageCountMismatch => Document(FrontPage()),

        // The amount's last two digits transposed. Every other token is untouched.
        NumberTypo => Document(FrontPage(retype: (Row: 1, Column: 2, Text: TypedAmount))),

        // One non-numeric token dropped: a numeric one would be C-TEXT-NUM (RUBRIC C2) and this
        // row is about C3.
        MissingWord => Document(FrontPage(omit: (Row: 2, Column: 0))),

        // The same glyphs, drawn with a font whose /ToUnicode lies. The rasters are identical; only
        // the text layer differs, which is exactly what a broken cmap does to a real render.
        GarbledRun => Document(
            [PlainFont, BrokenFont],
            FrontPage(refont: (Row: 0, Column: 0, FontKey: GarbledFontKey))),

        // The last row of page 1 moved to the head of page 2, into the slot left free there. Every
        // other row keeps its page AND its position, so nothing drifts and the only thing to
        // reconcile is the row that moved.
        PageBreakShift => Document(
            Page([0, 1, 2], firstSlot: 0),
            Page([3, 4, 5, 6, 7], firstSlot: 0)),

        Drift5Pt => Document(FrontPage(columnOneShiftPt: MajorDriftPt)),
        Drift3Pt => Document(FrontPage(columnOneShiftPt: MinorDriftPt)),

        // The stripe field replaced by its own mean — the limit a blur converges to, and the only
        // form of it a PDF can state exactly.
        SsimDegraded => Document(FrontPage([FlatField()])),

        ColourDelta => Document(FrontPage([CfProbeFill(CfCandidateFill)])),

        _ => throw Unknown(fixtureId),
    };

    /// <summary>
    /// The <c>oracle/</c> directory inside FS-13 §Fixtures row 12's fixture — an oracle root in the
    /// FS-13 §1.2 shape, holding one directory per baseline.
    /// </summary>
    internal const string RebaselineOracleDirectory = "oracle";

    /// <summary>Row 12's retiring baseline, FS-13 §2.3's <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</summary>
    internal const string RebaselineOldBuild = "16.0.19029.20144-MEC";

    /// <summary>
    /// Row 12's proposed baseline. A higher build on the same channel, because §2.4 is about an
    /// update that the pinned channel published; a channel move is a different event.
    /// </summary>
    internal const string RebaselineNewBuild = "16.0.20228.20190-MEC";

    /// <summary>The one id row 12's new build lays out differently.</summary>
    internal const string RebaselineDriftedId = "PUB-0002";

    /// <summary>The rig name row 12's sidecars record. Synthetic, and it says so.</summary>
    internal const string RebaselineMachine = "harness-fixture";

    /// <summary>The ids both of row 12's trees hold, ordinal.</summary>
    internal static IReadOnlyList<string> RebaselineIds { get; } = ["PUB-0001", RebaselineDriftedId, "PUB-0003"];

    /// <summary>When each of row 12's two trees was exported, by build. Fixed: this repo has no clock.</summary>
    internal static IReadOnlyDictionary<string, string> RebaselineExportedAt { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [RebaselineOldBuild] = "2026-03-14T09:00:00Z",
            [RebaselineNewBuild] = "2026-06-20T09:00:00Z",
        };

    /// <summary>The oracle bytes of one pair.</summary>
    /// <param name="fixtureId">One of <see cref="All"/>.</param>
    /// <returns>The committed file's bytes.</returns>
    internal static byte[] OracleBytes(string fixtureId) => MinimalPdf.Write(Oracle(fixtureId));

    /// <summary>The candidate bytes of one pair.</summary>
    /// <param name="fixtureId">One of <see cref="All"/>.</param>
    /// <returns>The committed file's bytes.</returns>
    internal static byte[] CandidateBytes(string fixtureId) => MinimalPdf.Write(Candidate(fixtureId));

    /// <summary>
    /// One exported PDF of FS-13 §Fixtures row 12's two oracle trees.
    /// </summary>
    /// <param name="build">
    /// <see cref="RebaselineOldBuild"/> or <see cref="RebaselineNewBuild"/>.
    /// </param>
    /// <param name="id">One of <see cref="RebaselineIds"/>.</param>
    /// <returns>The committed file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The build or the id is not one of row 12's.</exception>
    /// <remarks>
    /// <para>Every file in both trees is the shared front page, except <see cref="RebaselineDriftedId"/>
    /// under the new build: that one is <see cref="Drift5Pt"/>'s candidate — the same page with
    /// column 1 moved <see cref="MajorDriftPt"/> to the right. So the two trees differ in exactly one
    /// file and in exactly one measurable way, and the review list §2.4 step 3 produces is that file
    /// and nothing else.</para>
    /// <para>Reusing row 7's candidate rather than inventing a difference is the point: the distance,
    /// its band and the code it produces are already derived in
    /// <c>../harness-drift-5pt/README.md</c> and already held against RUBRIC §3.2 M1 by
    /// <c>ScoreDocumentTests</c>. What this row adds is the <em>tree</em> shape — two builds, three
    /// ids, one changed — and it should add nothing else.</para>
    /// </remarks>
    internal static byte[] RebaselinePdfBytes(string build, string id)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(id);

        if (!RebaselineExportedAt.ContainsKey(build))
        {
            throw UnknownBuild(build);
        }

        if (!RebaselineIds.Contains(id, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(
                nameof(id),
                id,
                "Not one of FS-13 §Fixtures row 12's ids: " + string.Join(", ", RebaselineIds) + ".");
        }

        return string.Equals(build, RebaselineNewBuild, StringComparison.Ordinal)
            && string.Equals(id, RebaselineDriftedId, StringComparison.Ordinal)
                ? CandidateBytes(Drift5Pt)
                : OracleBytes(IdenticalPair);
    }

    /// <summary>
    /// One <c>&lt;id&gt;.oracle.json</c> of FS-13 §Fixtures row 12's two trees — FS-13 §2.2 rule 3's
    /// nine fields, in the documented order.
    /// </summary>
    /// <param name="build">
    /// <see cref="RebaselineOldBuild"/> or <see cref="RebaselineNewBuild"/>.
    /// </param>
    /// <param name="id">One of <see cref="RebaselineIds"/>.</param>
    /// <returns>The committed file's text: two-space indent, LF, one trailing newline.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The build or the id is not one of row 12's.</exception>
    /// <remarks>
    /// <para><strong>Written here rather than through <c>OracleRecord.ToJson</c>.</strong> That type
    /// is <c>tests/Rendlio.Harness.Cli</c>'s — the code under test — and a fixture whose bytes follow
    /// the code that reads them cannot falsify it. The rule <see cref="MinimalPdf"/> and
    /// <c>ZipBuilder</c> already live by; the canonical form is FS-13 §2.2's and is restated in the
    /// fixture's README, and <c>RebaselineFixtureTests</c> asserts the reader accepts what this
    /// writes.</para>
    /// <para><strong>Two of the four hashes are real and two are stated.</strong>
    /// <c>sha256OfPdf</c> is the digest of the committed PDF beside it, so it is checkable; the other
    /// three are digests of named synthetic strings, because there is no workbook, no font directory
    /// and no desktop behind a prepared tree. A plausible-looking digest of nothing would be
    /// indistinguishable from a measurement, so each one's input is written down.</para>
    /// </remarks>
    internal static string RebaselineSidecar(string build, string id)
    {
        byte[] pdf = RebaselinePdfBytes(build, id);
        int separator = build.LastIndexOf('-');

        return "{\n"
            + Field("corpusId", id)
            + Field("sha256OfInput", Digest("synthetic workbook for " + id))
            + Field("excelBuild", build[..separator])
            + Field("channel", build[(separator + 1)..])
            + Field("exportedAtUtc", RebaselineExportedAt[build])
            + Field("machine", RebaselineMachine)
            + Field("sha256OfPdf", Convert.ToHexStringLower(SHA256.HashData(pdf)))
            + Field("fontListHash", Digest(RebaselineMachine + " font list"))
            + Field("resolvedPaletteHash", Digest(RebaselineMachine + " palette"), last: true)
            + "}\n";
    }

    /// <summary>The digest of a named synthetic string, lower-case hex.</summary>
    /// <param name="input">The string, which the fixture's README states.</param>
    /// <returns>The SHA-256, lower-case hex.</returns>
    internal static string Digest(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }

    /// <summary>One line of a sidecar, in the shape <c>Utf8JsonWriter</c>'s indented writer emits.</summary>
    private static string Field(string name, string value, bool last = false) =>
        "  \"" + name + "\": \"" + value + "\"" + (last ? string.Empty : ",") + "\n";

    private static ArgumentOutOfRangeException UnknownBuild(string build) => new(
        nameof(build),
        build,
        "Not one of FS-13 §Fixtures row 12's two baselines: " + RebaselineOldBuild + ", "
            + RebaselineNewBuild + ".");

    /// <summary>The baseline of a row slot, measured from the page's top edge.</summary>
    /// <param name="slot">The slot index, 0 for the topmost.</param>
    /// <returns>The distance in points.</returns>
    internal static double BaselineTopPt(int slot) => FirstBaselineTopPt + (slot * RowPitchPt);

    /// <summary>The plain font every page declares.</summary>
    private static MinimalPdfFont PlainFont => new(PlainFontKey, "Helvetica", []);

    /// <summary>
    /// The font whose <c>/ToUnicode</c> maps <c>g</c>, <c>i</c>, <c>o</c> and <c>n</c> to U+FFFD —
    /// four of <see cref="GarbledWord"/>'s six characters, so 66.7 % of the token is replacement
    /// characters and FS-13 §3 step 5c's 20 % threshold is passed by a wide margin. <c>R</c> and
    /// <c>e</c> are mapped to themselves rather than left out, so the CMap states the whole word
    /// and nothing falls through to the encoding.
    /// </summary>
    private static MinimalPdfFont BrokenFont => new(
        GarbledFontKey,
        "Helvetica",
        [
            new('R', 'R'),
            new('e', 'e'),
            new('g', '\uFFFD'),
            new('i', '\uFFFD'),
            new('o', '\uFFFD'),
            new('n', '\uFFFD'),
        ]);

    /// <summary>A document over the plain font alone.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The model.</returns>
    private static MinimalPdfDocument Document(params MinimalPdfPage[] pages) =>
        Document([PlainFont], pages);

    /// <summary>A document over an explicit font table.</summary>
    /// <param name="fonts">The font resources.</param>
    /// <param name="pages">The pages.</param>
    /// <returns>The model.</returns>
    private static MinimalPdfDocument Document(
        IReadOnlyList<MinimalPdfFont> fonts,
        params MinimalPdfPage[] pages) =>
        new(PageWidthPt, PageHeightPt, fonts, pages);

    /// <summary>The shared first page: sheet rows 0-3 in slots 0-3.</summary>
    /// <param name="fills">Rectangles painted under the text.</param>
    /// <param name="columnOneShiftPt">A horizontal shift applied to column 1 only.</param>
    /// <param name="omit">A cell to leave undrawn.</param>
    /// <param name="retype">A cell to draw with different text.</param>
    /// <param name="refont">A cell to draw with a different font resource.</param>
    /// <returns>The page.</returns>
    private static MinimalPdfPage FrontPage(
        IReadOnlyList<MinimalPdfFill>? fills = null,
        double columnOneShiftPt = 0.0,
        (int Row, int Column)? omit = null,
        (int Row, int Column, string Text)? retype = null,
        (int Row, int Column, string FontKey)? refont = null) =>
        Page([0, 1, 2, 3], 0, fills, columnOneShiftPt, omit, retype, refont);

    /// <summary>
    /// The shared second page: sheet rows 4-7 in slots 1-4. Slot 0 is deliberately empty — it is
    /// the slot the row that crosses the page break lands in, at the same pitch as every other row,
    /// so a moved row changes which page it is on and nothing else.
    /// </summary>
    /// <returns>The page.</returns>
    private static MinimalPdfPage BackPage() => Page([4, 5, 6, 7], firstSlot: 1);

    /// <summary>Builds a page from sheet rows.</summary>
    /// <param name="rows">Row indices into <see cref="Sheet"/>, top to bottom.</param>
    /// <param name="firstSlot">The slot the first row occupies.</param>
    /// <param name="fills">Rectangles painted under the text.</param>
    /// <param name="columnOneShiftPt">A horizontal shift applied to column 1 only.</param>
    /// <param name="omit">A cell to leave undrawn.</param>
    /// <param name="retype">A cell to draw with different text.</param>
    /// <param name="refont">A cell to draw with a different font resource.</param>
    /// <returns>The page.</returns>
    private static MinimalPdfPage Page(
        IReadOnlyList<int> rows,
        int firstSlot = 0,
        IReadOnlyList<MinimalPdfFill>? fills = null,
        double columnOneShiftPt = 0.0,
        (int Row, int Column)? omit = null,
        (int Row, int Column, string Text)? retype = null,
        (int Row, int Column, string FontKey)? refont = null)
    {
        List<MinimalPdfText> runs = [];
        for (int index = 0; index < rows.Count; index++)
        {
            int row = rows[index];
            for (int column = 0; column < ColumnLeftsPt.Count; column++)
            {
                if (omit is { } skip && skip.Row == row && skip.Column == column)
                {
                    continue;
                }

                string text = retype is { } typed && typed.Row == row && typed.Column == column
                    ? typed.Text
                    : Sheet[row][column];

                string fontKey = refont is { } font && font.Row == row && font.Column == column
                    ? font.FontKey
                    : PlainFontKey;

                double left = ColumnLeftsPt[column] + (column == 0 ? columnOneShiftPt : 0.0);

                runs.Add(new MinimalPdfText(text, left, BaselineTopPt(firstSlot + index), fontKey, FontSizePt));
            }
        }

        return new MinimalPdfPage(fills ?? [], runs);
    }

    /// <summary>
    /// The oracle's high-frequency field: vertical black stripes on the page's white, half-inked, at
    /// a period short enough that every 11 px SSIM window spans at least one whole period.
    /// </summary>
    /// <returns>The fills, left to right.</returns>
    private static List<MinimalPdfFill> StripeField()
    {
        List<MinimalPdfFill> stripes = [];
        for (double left = FieldLeftPt;
            left + StripeInkPt <= FieldLeftPt + StripeFieldWidthPt;
            left += StripePeriodPt)
        {
            stripes.Add(new MinimalPdfFill(
                left,
                FieldTopPt,
                StripeInkPt,
                StripeFieldHeightPt,
                MinimalPdfColour.Black));
        }

        return stripes;
    }

    /// <summary>The candidate's replacement for the stripe field: one rectangle at the field's mean.</summary>
    /// <returns>The fill.</returns>
    private static MinimalPdfFill FlatField() => new(
        FieldLeftPt,
        FieldTopPt,
        StripeFieldWidthPt,
        StripeFieldHeightPt,
        StripeFieldMean);

    /// <summary>The conditional-formatting probe rectangle, in one colour or the other.</summary>
    /// <param name="colour">The fill colour.</param>
    /// <returns>The fill.</returns>
    private static MinimalPdfFill CfProbeFill(MinimalPdfColour colour) => new(
        FieldLeftPt,
        FieldTopPt,
        CfProbeWidthPt,
        CfProbeHeightPt,
        colour);

    /// <summary>The exception an unknown id gets.</summary>
    /// <param name="fixtureId">The id that was asked for.</param>
    /// <returns>The exception to throw.</returns>
    private static ArgumentOutOfRangeException Unknown(string fixtureId) => new(
        nameof(fixtureId),
        fixtureId,
        "Not one of FS-13 §Fixtures' ten pairs. A new row there is an edit to that table first — "
            + "the table is the set, and HarnessFixtureManifestTests holds this list against it.");
}
