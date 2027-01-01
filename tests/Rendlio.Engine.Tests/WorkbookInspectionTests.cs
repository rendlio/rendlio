using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The FS-09 §5 diagnose pipeline as the orchestrator runs it: what is its own, beside the conversion it is.
/// That it says what a conversion says is <see cref="DiagnoseConvertRungTests"/>' to hold.
/// </summary>
/// <remarks>
/// Through <see cref="ConversionEngine.Convert"/> rather than by calling the pipeline directly,
/// because half of what makes a diagnose a diagnose belongs to the protocol around it — the report
/// emitted exactly once (FS-12 §10.4), the governor, the empty commit — and a test that skipped it
/// would assert the parse and call it the command.
/// </remarks>
public sealed class WorkbookInspectionTests
{
    /// <summary>A workbook of two sheets whose manual breaks make more than one page.</summary>
    private const string Fixture = "LAY/manual-breaks";

    /// <summary>
    /// A workbook whose CF rule this build cannot evaluate — FS-11 §2.7 (g) case 1, since no formula
    /// engine ships here — and which carries no other unsupported construct.
    /// </summary>
    private const string RefusedCf = "CF/expression-refused";

    /// <summary>A workbook whose CF rules this build renders in full.</summary>
    private const string RenderedCf = "CF/above-average";

    /// <summary>A workbook whose rules are all <c>timePeriod</c>, so §5.7's date decides them.</summary>
    private const string TimePeriodCf = "CF/time-period";

    /// <summary>
    /// FS-04 §5.11's own fixture, and the one whose <em>conversion</em> a committed suite
    /// already pins at exit 2 — <see cref="CfExpressionConversionTests"/>.
    /// </summary>
    private const string DetectedCf = "CF/expression-detect";

    /// <summary>
    /// A workbook whose only unsupported constructs are FS-04 §9 sparklines — two refusals and three
    /// drawn ones, and not a <c>cfRule</c> among them. Its README has the five groups.
    /// </summary>
    private const string RefusedSparklines = "CF/sparkline-unsupported";

    /// <summary>
    /// A workbook whose sparklines this build draws, so §9.6 grades every one of them
    /// <c>approximated</c> and the ladder stops one rung lower.
    /// </summary>
    private const string DrawnSparklines = "CF/sparkline-column";

    /// <summary>
    /// The smallest committed workbook that states a sparkline at all — one sheet, one group, one
    /// sparkline — and so the package the two-sheet probe below is assembled from.
    /// </summary>
    private const string WinlossSparkline = "CF/sparkline-winloss";

    /// <summary>
    /// FS-19's own fixture for §2.1's second arm: a shape whose name is no preset (RE-1434).
    /// </summary>
    private const string UnknownPreset = "LAY/unknown-preset";

    /// <summary>
    /// A cap no sample can reach, so a checkpoint's memory probe is called — FS-12 §7 samples only
    /// when a cap is set, and <see cref="ResourceLimits.Defaults"/> sets none — and returns without
    /// forcing a collection. The value, and the reason it is not <see cref="long.MaxValue"/>, are
    /// <c>Rendlio.Ooxml.Tests.CheckpointCadenceTests</c>'.
    /// </summary>
    private const long NonTrippingMemoryCap = 8L * 1024 * 1024 * 1024;

    [Fact]
    public void A_diagnose_run_writes_no_document_and_reports_no_pages()
    {
        ConversionOutcome outcome = Inspect(FixtureInput(Fixture));

        outcome.Outputs.ShouldBeEmpty();
        outcome.Failure.ShouldBeNull();
        outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
        outcome.Report.PageCount.ShouldBe(0, "FS-09 §2 counts the pages that were written.");
        outcome.Report.Sheets.ShouldNotBeEmpty();
        outcome.Report.Sheets.ShouldAllBe(static sheet => sheet.Pages == null);
        outcome.Report.Sheets.ShouldContain(static sheet => sheet.Printed);
    }

    /// <summary>A library host may hand over the options of its conversion: a set of files is still one run without files.</summary>
    [Theory]
    [InlineData(OutputFormat.Png, false)]
    [InlineData(OutputFormat.PdfA, false)]
    [InlineData(OutputFormat.Pdf, true)]
    public void A_diagnose_runs_under_the_options_of_any_conversion(OutputFormat format, bool splitSheets)
    {
        ConversionOutcome outcome = Inspect(
            FixtureInput(Fixture),
            new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate, Format = format, SplitSheets = splitSheets });

        outcome.Failure.ShouldBeNull();
        outcome.Outputs.ShouldBeEmpty();
        outcome.ExitCode.ShouldBe(Inspect(FixtureInput(Fixture)).ExitCode);
    }

    [Fact]
    public void Rendered_entries_survive_because_the_envelope_says_diagnose()
    {
        IReadOnlyList<FeatureEntry> features = Inspect(FixtureInput(Fixture)).Report.Features;

        features.Single(static entry => entry.Id == Features.F_PARSE_Diagnose).Status.ShouldBe(FeatureStatus.Rendered);
        features.ShouldContain(static entry =>
            entry.Id == Features.F_PARSE_Worksheet && entry.Status == FeatureStatus.Rendered);
    }

    [Fact]
    public void A_workbook_that_prints_nothing_is_refused_as_its_conversion_is_and_its_sheets_are_listed()
    {
        ConversionOutcome outcome = Inspect(FixtureInput(NothingPrints));

        outcome.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
        outcome.Failure.ShouldBeOfType<NoPrintableContentException>();

        IReadOnlyList<SheetEntry> sheets = outcome.Report.Sheets;
        sheets.Select(static sheet => sheet.Index).ShouldBe([0, 1, 2, 3, 4, 5]);
        sheets.Select(static sheet => sheet.Name).ShouldBe(["Alpha", "Beta", "Gamma", "Chart", "Dialog", "Macro4"]);
        sheets.Select(static sheet => sheet.Hidden).ShouldBe([false, true, true, false, false, false]);
        sheets.ShouldAllBe(static sheet => !sheet.Printed);
    }

    [Fact]
    public void The_timings_are_the_governors()
    {
        Timings timings = Inspect(FixtureInput(Fixture)).Report.Timings;

        timings.LayoutMs.ShouldBeGreaterThan(0);
        timings.RenderMs.ShouldBeGreaterThan(0);
        timings.TotalMs.ShouldBeGreaterThanOrEqualTo(timings.ParseMs + timings.LayoutMs + timings.RenderMs);
    }

    [Fact]
    public void An_input_that_is_not_a_container_is_invalid_input_rather_than_a_crash()
    {
        // The FS-12 guards are in force because the pipeline runs inside the §10 protocol: the
        // refusal becomes a terminal condition, the report is still emitted, and the run exits 3.
        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-inspect-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllText(path, "not a workbook");

        try
        {
            ConversionOutcome outcome = Inspect(path);

            outcome.Status.ShouldBe(ReportStatus.InvalidInput);
            outcome.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
            outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
            outcome.Report.Warnings.ShouldNotBeEmpty("a refusal names its cause (FS-12 §10.4).");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_report_is_emitted_exactly_once_whatever_the_outcome()
    {
        foreach (string fixture in new[] { Fixture, NothingPrints })
        {
            int emitted = 0;
            ConversionEngine.Convert(
                Request(FixtureInput(fixture)),
                WorkbookInspection.ForFile(FixtureInput(fixture), RecalcEngineSources.None),
                _ => emitted++);

            emitted.ShouldBe(1, fixture);
        }

        diagnosed.Status.ShouldBe(
            converted.Outcome.Status,
            "FS-09 §4's exit 2 is 'this file contains content Rendlio Sheets would not fully "
            + "render' — a property of the file, not of the command that asked about it.");

        diagnosed.ExitCode.ShouldBe(converted.Outcome.ExitCode);

        // Stated outright, so the equalities cannot be satisfied by both verbs sliding together.
        diagnosed.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Theory]
    [InlineData("CF/icon-sets-newer", 0, "W2514")]
    [InlineData("CF/sparkline-axes", 3, "")]
    public void Newer_icon_sets_and_charts_with_an_axis_are_told_alike_by_diagnose_and_by_convert(
        string fixture,
        int entries,
        string codes)
    {
        // An icon rule that stands only in the newer part of the file, and a small chart whose axis the group, a
        // number or a date decides: both verbs grade each one the same and say the same words about it. What is
        // drawn as in Excel only a diagnose lists.
        string input = FixtureInput(fixture);

        using ConversionRunResult converted = ConversionRun.Run(path: input);
        ConversionOutcome diagnosed = Inspect(input);

        IReadOnlyList<string> told = Told(diagnosed.Report);
        told.ShouldBe(Told(converted.Report));
        told.Count.ShouldBe(entries);
        diagnosed.ExitCode.ShouldBe(converted.Outcome.ExitCode);

        string.Join(' ', Codes(diagnosed.Report)).ShouldBe(codes);
        Codes(converted.Report).ShouldBe(Codes(diagnosed.Report));

        static IReadOnlyList<string> Told(CompatibilityReport report) =>
        [
            .. report.Features
                .Where(static entry => entry.Status != FeatureStatus.Rendered && entry.Id
                    is Features.F_CF_IconSet
                    or Features.F_CF_IconCustom
                    or Features.F_CF_SparklineLine
                    or Features.F_CF_SparklineColumn
                    or Features.F_CF_SparklineWinloss)
                .Select(static entry =>
                    $"{entry.Id} {entry.Status} {entry.Count} {entry.Detail} "
                    + string.Join(',', entry.Locations.Select(static location => $"{location.Sheet}!{location.Ref}"))),
        ];

        static IReadOnlyList<string> Codes(CompatibilityReport report) =>
        [
            .. report.Warnings
                .Select(static warning => warning.Code)
                .Where(static code => code.StartsWith("W25", StringComparison.Ordinal)),
        ];
    }

    [Fact]
    public void One_files_table_styles_are_reported_alike_by_diagnose_and_by_convert()
    {
        // A hatch and a gradient stand in Excel's own dialogue for a table style, so an ordinary file has them. They
        // print as one colour, and so does a size of the text otherwise: FS-01 §6.9.
        string scratch = Directory.CreateTempSubdirectory("rendlio-inspect-tables-").FullName;
        try
        {
            string input = HatchedTablePackage(scratch);
            using ConversionRunResult converted = ConversionRun.Run(path: input);
            ConversionOutcome diagnosed = Inspect(input);

            IReadOnlyList<string> expected = Looks(converted.Report);
            expected.Count(static row => row.StartsWith("W2003", StringComparison.Ordinal)).ShouldBeGreaterThan(0);
            expected.Count(static row => row.StartsWith("W2004", StringComparison.Ordinal)).ShouldBeGreaterThan(0);
            expected.Count(static row => row.StartsWith(Features.F_PARSE_Tables, StringComparison.Ordinal)).ShouldBe(1);
            Looks(diagnosed.Report).ShouldBe(expected);
            diagnosed.ExitCode.ShouldBe(converted.Outcome.ExitCode);
            diagnosed.ExitCode.ShouldBe(1);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }

        static IReadOnlyList<string> Looks(CompatibilityReport report) =>
        [
            .. report.Features
                .Where(static entry => entry.Status != FeatureStatus.Rendered
                    && entry.Id is Features.F_PARSE_Tables or Features.F_STY_FillsPattern or Features.F_STY_FillsGradient)
                .Select(static entry => $"{entry.Id} {entry.Status} x{entry.Count} {Places(entry.Locations)} :: {entry.Detail}"),
            .. report.Warnings
                .Where(static warning => warning.Code is "W2003" or "W2004")
                .Select(static warning => $"{warning.Code} {warning.Location?.Sheet}!{warning.Location?.Ref} :: {warning.Message}"),
        ];

        static string Places(IEnumerable<ReportLocation> places) =>
            string.Join("; ", places.Select(static place => $"{place.Sheet}!{place.Ref}"));
    }

    [Fact]
    public void One_files_drawings_reach_the_same_rung_from_diagnose_and_from_convert()
    {
        // RE-1434's thesis, and the claim the two tests above make for a cfRule and a sparkline,
        // over drawing frames. Layer 7 started drawing xdr:sp, xdr:cxnSp and xdr:grpSp at RE-1162
        // phase 4a and the pre-render emitter stopped reporting them (FS-19 §11), so from then until
        // RE-1434 nothing in a diagnose graded a frame: this package's shape of no known preset — its only
        // unsupported construct — took a conversion to exit 2 and left a diagnose of the same bytes at exit 0.
        string input = FixtureInput(UnknownPreset);

        using ConversionRunResult converted = ConversionRun.Run(path: input);
        ConversionOutcome diagnosed = Inspect(input);

        // FS-19 §2.1's honest flag, in both reports and as the same sentence about the same frame:
        // the row is the specified behaviour for a name the standard does not know, so it is the
        // one a diagnose that said nothing about shapes lost first.
        FeatureEntry expected = Unknown(converted.Report);
        FeatureEntry actual = Unknown(diagnosed.Report);

        actual.Status.ShouldBe(FeatureStatus.Unsupported);
        actual.Count.ShouldBe(expected.Count);
        actual.Detail.ShouldBe(expected.Detail);
        actual.Detail.ShouldNotBeNull().ShouldContain("noSuchShape");
        actual.Locations.Select(static location => location.ObjectId)
            .ShouldBe(expected.Locations.Select(static location => location.ObjectId));

        // And W4201, which names the preset a second time, from both verbs.
        PresetNotImplemented(diagnosed.Report).Message.ShouldBe(PresetNotImplemented(converted.Report).Message);

        diagnosed.Status.ShouldBe(
            converted.Outcome.Status,
            "FS-09 §4's exit 2 is 'this file contains content Rendlio Sheets would not fully "
            + "render' — a property of the file, not of the command that asked about it.");

        diagnosed.ExitCode.ShouldBe(converted.Outcome.ExitCode);

        // Stated outright, so the equalities cannot be satisfied by both verbs sliding together.
        diagnosed.Status.ShouldBe(ReportStatus.UnsupportedContent);

        static FeatureEntry Unknown(CompatibilityReport report) => report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_LAY_ShapeGeometryOther, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        static ReportWarning PresetNotImplemented(CompatibilityReport report) => report.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, ShapeWarnings.PresetNotImplemented, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
    }

    /// <summary>
    /// Every frame of every committed workbook that carries one layer 7 grades reaches the same
    /// report rows and the same rung from both verbs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole layer-7 row set a conversion's report keeps is compared — id, status, count,
    /// locations and detail, and every W42xx and W3023 row with its message — not just the verdict:
    /// the ladder is a maximum over statuses, so two reports could agree on a rung while disagreeing
    /// about which frame earned it.
    /// </para>
    /// <para>
    /// <b>Two differences are the specification's, and both are left out on purpose.</b>
    /// FS-09 §3 drops <c>rendered</c> from a convert-mode report, so those rows are a diagnose's
    /// alone. FS-19 §10.1's three page-assembly codes are facts about a pagination, and §7.5's
    /// <b>W4208</b> counts text runs that were emitted as outlines — two things a diagnose never
    /// has, and FS-09 §5 names the second as that mode's narrowing. RE-1162 phase 5's text bodies brought <c>LAY/shape-rotation</c> and
    /// <c>LAY/shapes-flagged</c> down to the bottom rung, where it can, beside the package the
    /// paragraph below names.
    /// <c>Rendlio.Layout.Tests.DrawingLayerClassifyTests</c> compares the <c>rendered</c> rows too,
    /// against the layer's own builder.
    /// </para>
    /// <para>
    /// <b><c>F-LAY-textbox</c> is compared like the other four ids</b>, because §7's approximations
    /// are all read off the body's markup and a diagnose grades them from it. The one grade it
    /// cannot give is §7.5's <c>unsupported</c> for a turned body whose face has no outline, which
    /// needs FS-06 §1 to resolve the face; no package here names such a face, so the rows agree.
    /// </para>
    /// <para>
    /// <b>The rung is the conversion's.</b> The diagnose is held to the rung the conversion's own
    /// report reaches without its fonts, so the two cannot drift apart unnoticed.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    [Theory]
    [MemberData(nameof(DrawingFixtures))]
    public void Every_frame_reaches_the_same_report_from_diagnose_and_from_convert(string fixture)
    {
        string input = FixtureInput(fixture);

        using ConversionRunResult converted = ConversionRun.Run(path: input);
        ConversionOutcome diagnosed = Inspect(input);

        Frames(diagnosed.Report).ShouldBe(Frames(converted.Report), fixture);

        // A face is asked for by a conversion alone (FS-09 §5), so a rung that only a font has earned is not
        // the frames'.
        bool frames = converted.Report.Warnings.Any(static warning =>
                warning.Severity >= WarningSeverity.Warn && warning.Code != TextWarnings.NoMetricCompatibleSubstitute)
            || converted.Report.Features.Any(static entry =>
                entry.Status is FeatureStatus.Unsupported or FeatureStatus.Approximated && !entry.Id.StartsWith("F-TXT-", StringComparison.Ordinal));
        ReportStatus file = frames ? converted.Outcome.Status : ReportStatus.Success;
        diagnosed.Status.ShouldBe(file, fixture);
        diagnosed.ExitCode.ShouldBe(file.ToExitCode(), fixture);

        // And the diagnose grades the frames a conversion's mode keeps silent about, rather than
        // matching it by reporting nothing at all: every package here draws a faithful frame.
        diagnosed.Report.Features.ShouldContain(
            entry => entry.Status == FeatureStatus.Rendered
                && (entry.Id == Features.F_LAY_Shape
                    || entry.Id == Features.F_LAY_Connector
                    || entry.Id == Features.F_LAY_GroupShape),
            fixture);
    }

    /// <summary>The rows for <see cref="Every_frame_reaches_the_same_report_from_diagnose_and_from_convert"/>.</summary>
    /// <remarks>
    /// Every committed workbook whose drawing part states an <c>xdr:sp</c>, an <c>xdr:cxnSp</c> or an
    /// <c>xdr:grpSp</c> — <c>Rendlio.Layout.Tests.DrawingLayerClassifyTests</c>' list, which says how
    /// it was counted. <c>LAY/smartart-flagged</c> is not one: its frame is a graphic frame, which
    /// layer 7 does not draw and the pre-render emitter still reports. Nor is
    /// <c>LAY/form-control-flagged</c>: its shape is a form control's.
    /// </remarks>
    public static TheoryData<string> DrawingFixtures =>
    [
        UnknownPreset,
        "LAY/shapes-basic",
        "LAY/connectors",
        "LAY/group-shapes",
        "LAY/shape-rotation",
        "LAY/textbox-rich",
        "LAY/drawing-extent",
        "LAY/shapes-flagged",
        "LAY/shape-rules",
    ];

    /// <summary>
    /// Every anchored picture of every committed workbook that anchors one reaches the same report
    /// rows and the same rung from both verbs, and the diagnose grades <c>rendered</c> exactly the
    /// pictures layer 7 draws.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-09 §5's picture grade, which RE-1248 owed this pass when it took <c>xdr:pic</c> out of
    /// FS-03 §14's pre-render emitter (FS-19 §11's rule for any kind that leaves it). Unlike the
    /// layout suite's parity theory, these runs read the media table FS-01 §2.1's images module
    /// fills at MODEL, so the grades compared include the drawn ones — <c>rendered</c> in a
    /// diagnose, absent from a conversion (FS-09 §3) — and the <c>approximated</c> ones with their
    /// W3023, which only a picture whose bytes were admitted can earn.
    /// </para>
    /// <para>
    /// The comparison is the one above, so the same two specification differences are left out and
    /// the rung is read the same way. What this theory adds is two counts per workbook: every
    /// anchored picture is graded exactly once by each verb — the diagnose's occurrences sum to the
    /// pictures the drawing parts anchor, the conversion's to those less the drawn ones FS-09 §3
    /// drops — and the drawn ones are exactly the pictures layer 7 draws faithfully, because a
    /// diagnose that graded every picture <c>unsupported</c> would agree row for row with a
    /// conversion that drew none.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="pictures">How many pictures its drawing parts hold, in groups and out of them, SVG ones aside.</param>
    /// <param name="drawn">How many of them layer 7 draws faithfully.</param>
    [Theory]
    [InlineData("IMG/anchored-picture-png-jpeg", 2, 2)]
    [InlineData("IMG/anchored-pictures", 8, 6)]
    [InlineData("IMG/dangling-blip", 2, 1)]
    [InlineData("IMG/grouped-pictures", 9, 8)]
    [InlineData("IMG/picture-crop", 5, 5)]
    [InlineData("IMG/raster-transcode", 3, 3)]
    [InlineData("IMG/vector-metafile", 2, 0)]
    [InlineData("SEC/image-100mp", 1, 0)]
    public void Every_picture_reaches_the_same_report_from_diagnose_and_from_convert(string fixture, int pictures, int drawn)
    {
        string input = FixtureInput(fixture);

        using ConversionRunResult converted = ConversionRun.Run(path: input);
        ConversionOutcome diagnosed = Inspect(input);

        Frames(diagnosed.Report).ShouldBe(Frames(converted.Report), fixture);

        ReportStatus file = WithoutFonts(converted.Report);
        diagnosed.Status.ShouldBe(file, fixture);
        diagnosed.ExitCode.ShouldBe(file.ToExitCode(), fixture);

        Graded(diagnosed.Report, static _ => true).ShouldBe(pictures, fixture);
        Graded(diagnosed.Report, static status => status == FeatureStatus.Rendered).ShouldBe(drawn, fixture);
        Graded(converted.Report, static _ => true).ShouldBe(
            pictures - drawn,
            $"{fixture}: FS-09 §3 drops `rendered` from a convert-mode report, and nothing else");

        static int Graded(CompatibilityReport report, Func<FeatureStatus, bool> status) => report.Features
            .Where(entry => entry.Id == Features.F_IMG_Picture && status(entry.Status))
            .Sum(static entry => entry.Count);
    }

    /// <summary>
    /// FS-09 §4's ladder over a conversion's report less its font rows. A desktop save names a family
    /// this machine substitutes, FS-06 resolves a face only for text that is laid out, and a diagnose
    /// lays none out: a difference of the two verbs that says nothing about a picture.
    /// </summary>
    private static ReportStatus WithoutFonts(CompatibilityReport report)
    {
        List<FeatureEntry> features = [.. report.Features.Where(static entry => !entry.Id.StartsWith("F-TXT-", StringComparison.Ordinal))];
        return ReportStatusLadder.Resolve(
            TerminalCondition.None,
            features.Any(static entry => entry.Status == FeatureStatus.Unsupported),
            features.Any(static entry => entry.Status == FeatureStatus.Approximated),
            report.Warnings.Any(static warning => warning.Severity >= WarningSeverity.Warn
                && !warning.Code.StartsWith("W5", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Every SVG picture of every committed workbook that anchors one reaches the same report rows and
    /// the same rung from both verbs — FS-01 §2.1.1's grade, which a diagnose asks of the translator
    /// without a page (RE-1254) — and is graded once, under <c>F-IMG-svg</c> and never under
    /// <c>F-IMG-picture</c>.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="pictures">How many SVG pictures its drawing parts anchor.</param>
    /// <param name="drawn">How many of them layer 7 draws faithfully, as vector.</param>
    [Theory]
    [InlineData("IMG/svg-icons", 5, 5)]
    [InlineData("IMG/svg-fallback", 3, 0)]
    public void Every_svg_picture_reaches_the_same_report_from_diagnose_and_from_convert(string fixture, int pictures, int drawn)
    {
        string input = FixtureInput(fixture);

        using ConversionRunResult converted = ConversionRun.Run(path: input);
        ConversionOutcome diagnosed = Inspect(input);

        Frames(diagnosed.Report).ShouldBe(Frames(converted.Report), fixture);

        ReportStatus file = converted.Outcome.Status;
        diagnosed.Status.ShouldBe(file, fixture);
        diagnosed.ExitCode.ShouldBe(file.ToExitCode(), fixture);

        Graded(diagnosed.Report, static _ => true).ShouldBe(pictures, fixture);
        Graded(diagnosed.Report, static status => status == FeatureStatus.Rendered).ShouldBe(drawn, fixture);
        Graded(converted.Report, static _ => true).ShouldBe(pictures - drawn, fixture);

        diagnosed.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture, fixture);
        converted.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture, fixture);

        static int Graded(CompatibilityReport report, Func<FeatureStatus, bool> status) => report.Features
            .Where(entry => entry.Id == Features.F_IMG_Svg && status(entry.Status))
            .Sum(static entry => entry.Count);
    }

    /// <summary>
    /// A two-cell SVG picture — the anchor every SVG picture of the template census has — reaches the
    /// same rows and the same rung from both verbs when it is out of its viewBox's aspect: it fills its
    /// frame as in Excel's own export (FS-01 §2.1.1's viewport rule), so a diagnose grades it
    /// <c>rendered</c>, a conversion says nothing, and neither raises a W4105 (RE-1254).
    /// </summary>
    /// <remarks>
    /// Both fixtures anchor every picture one-cell, where the box is the anchor's own
    /// <c>xdr:ext</c> and no two-cell rule is reached, so this row derives a package from
    /// <c>IMG/svg-icons</c> rather than asking the theory above for one.
    /// </remarks>
    [Fact]
    public void A_two_cell_svg_picture_reaches_the_same_report_from_diagnose_and_from_convert()
    {
        string scratch = Directory.CreateTempSubdirectory("rendlio-inspect-svg-").FullName;

        try
        {
            string input = TwoCellSvgPackage(scratch);

            using ConversionRunResult converted = ConversionRun.Run(path: input);
            ConversionOutcome diagnosed = Inspect(input);

            Frames(diagnosed.Report).ShouldBe(Frames(converted.Report));

            diagnosed.Report.Features
                .Where(static entry => entry.Id == Features.F_IMG_Svg)
                .ShouldHaveSingleItem()
                .Status.ShouldBe(FeatureStatus.Rendered);
            converted.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Svg);

            foreach (CompatibilityReport report in new[] { diagnosed.Report, converted.Report })
            {
                report.Warnings.ShouldNotContain(static warning => warning.Code == Rendlio.Ooxml.ParseWarnings.SvgConstructNotCarried);
            }

            ReportStatus file = converted.Outcome.Status;
            file.ShouldBe(ReportStatus.Success);
            diagnosed.Status.ShouldBe(file);
            diagnosed.ExitCode.ShouldBe(file.ToExitCode());
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Fact]
    public void A_sparkline_this_build_draws_is_approximated_rather_than_flagged_unsupported()
    {
        // The other half, and the one that keeps the test above from passing on a build that had
        // simply started flagging every sparkline: §9.6 grades a drawn one `approximated` — never
        // `rendered`, because "faithful per the FS rule" would claim a calibration no run has
        // performed — and that stops the ladder at exit 1 rather than exit 2. A diagnose that
        // classified them all `unsupported` would satisfy the parity claim and misdescribe the file.
        ConversionOutcome outcome = Inspect(FixtureInput(DrawnSparklines));

        Sparklines(outcome.Report).ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);

        outcome.Status.ShouldBe(ReportStatus.Warnings);
        outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
    }

    [Fact]
    public void Every_sheet_is_classified_and_a_qualified_source_resolves_across_the_workbook()
    {
        // The two decisions the call site states (RE-1395) that no committed sparkline fixture can
        // see, because all four hold exactly ONE sheet: that the classification runs per sheet
        // rather than once, and that the sheet list it is handed is the WORKBOOK's rather than the
        // classified sheet's own. In a single-sheet workbook `[sheet]` and `workbook.Sheets` are
        // the same list and the first sheet is every sheet, so both wirings satisfy every other
        // assertion in this file and in Rendlio.Layout.Tests.
        //
        // Two sheets, each sparkline pointed at the OTHER one, so the two wirings part company in
        // opposite directions: handing over one sheet leaves both references naming a sheet that
        // list does not hold, which is §9.6's `unsupported` and exit 2 for a file that earns exit
        // 1; classifying the first sheet alone loses `Data!H1` and halves the count.
        string scratch = Directory.CreateTempSubdirectory("rendlio-inspect-sparklines-").FullName;

        try
        {
            ConversionOutcome outcome = Inspect(TwoSheetSparklinePackage(scratch));

            FeatureEntry entry = Sparklines(outcome.Report).ShouldHaveSingleItem();
            entry.Id.ShouldBe(Features.F_CF_SparklineWinloss);
            entry.Status.ShouldBe(
                FeatureStatus.Approximated,
                "each xm:f names a sheet the WORKBOOK holds, so both ranges resolve — a list of "
                + "the classified sheet alone would refuse them as unresolved (FS-04 §9.3).");
            entry.Count.ShouldBe(2, "one sparkline per sheet, and the walk reaches both sheets.");
            entry.Locations
                .Select(static location => location.Sheet + "!" + location.Ref)
                .Order(StringComparer.Ordinal)
                .ShouldBe(["Data!H1", "WinLoss!H1"]);

            // And the rung, because the statuses above are the whole of what the ladder reads here:
            // a drawn sparkline is §9.6's `approximated`, which is exit 1 and not exit 2.
            outcome.Status.ShouldBe(ReportStatus.Warnings);
            outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Fact]
    public void The_sparkline_classification_asks_no_engine_and_so_moves_no_schema_minor()
    {
        // FS-09 §5's first consequence, read against §9 rather than §3, and the half a consumer's
        // parser can see. An xm:f reaches the model as a parsed REFERENCE (§9.1) and §9.3 reads
        // cached values only, so nothing in this pass asks FS-11 §2.7's evaluator anything — which
        // is why a workbook stating sparklines and no conditional formatting still serializes at
        // the minor it did before the pass ran, while its report gains the §9.6 occurrences. Both
        // halves, because either alone reads as the opposite claim.
        CompatibilityReport report = Inspect(FixtureInput(RefusedSparklines)).Report;

        report.Formulas.ExpressionEvaluator.ShouldBeNull(
            "this workbook states no conditional formatting at all, so nothing asked the engine.");

        CompatibilityReportSerializer.ToJson(report)
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersion}\"");

        Sparklines(report).ShouldNotBeEmpty("and the document is not what it was, all the same.");
    }

    [Fact]
    public void A_rule_this_build_renders_is_classified_rather_than_left_out()
    {
        // The other half, and the one that keeps the test above from passing on a build that simply
        // flagged every CF rule: a supported rule is `rendered` and moves the ladder nowhere. FS-09
        // §3 records `rendered` entries in diagnose mode, so the occurrence is observable here.
        ConversionOutcome outcome = Inspect(FixtureInput(RenderedCf));

        outcome.Report.Features.ShouldContain(
            entry => entry.Id == Features.F_CF_AboveAvg && entry.Status == FeatureStatus.Rendered);

        outcome.Status.ShouldBe(ReportStatus.Success);
    }

    [Fact]
    public void A_rule_that_asked_the_engine_moves_the_diagnose_report_to_schema_1_2()
    {
        // FS-09 §5's first consequence, and the only one of the four a consumer's parser can see.
        // Before the collection ran here no diagnose report could carry formulas.expressionEvaluator
        // at all, so none could emit 1.2 — a consumer that pinned the minor for mode:"diagnose" on
        // that basis is the one thing this change can break. Both directions, because the claim is
        // that the object is present exactly when a rule asked the engine: the CF-free fixture has
        // to stay at 1.1 for "byte for byte what it was" to mean anything.
        CompatibilityReport asked = Inspect(FixtureInput(RefusedCf)).Report;

        asked.Formulas.ExpressionEvaluator.ShouldNotBeNull(
            "FS-11 §2.7 (h): the object is present whenever the engine was asked for something, and "
            + "an expression rule asks — even on a build that answers 'unavailable'.");

        CompatibilityReportSerializer.ToJson(asked)
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersionWithExpressionEvaluator}\"");

        CompatibilityReport silent = Inspect().Report;

        silent.Formulas.ExpressionEvaluator.ShouldBeNull(
            "PARSE/cli-diagnose states no conditional formatting, so nothing asked the engine.");

        CompatibilityReportSerializer.ToJson(silent)
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersion}\"");
    }

    [Fact]
    public void Cf_that_needs_no_engine_keeps_the_minor_while_the_report_still_gains_the_collection()
    {
        // The second half of that same consequence, and the half a consumer is likeliest to read as
        // "then nothing changed for me". The minor does stay 1.1 — nothing asked the engine — and the
        // document does not stay what it was, because the collection is what puts F-CF-* occurrences
        // on this path at all. It is their CONJUNCTION that FS-09 §5 states, and either half alone
        // reads as the opposite claim, which is why this is one test and not an assertion added to
        // the two that already hold each half apart:
        // A_rule_this_build_renders_is_classified_rather_than_left_out has the occurrence without the
        // minor, and the test above has the minor without a workbook that states any CF.
        CompatibilityReport report = Inspect(FixtureInput(RenderedCf)).Report;

        report.Formulas.ExpressionEvaluator.ShouldBeNull(
            "CF/above-average states no rule that needs FS-11 §2.7's evaluator, so nothing asked it.");

        CompatibilityReportSerializer.ToJson(report)
            .ShouldContain($"\"schemaVersion\": \"{CompatibilityReport.SchemaVersion}\"");

        report.Features.ShouldContain(entry => entry.Id == Features.F_CF_AboveAvg);
    }

    [Fact]
    public void The_rule_cap_is_metered_here_and_the_two_evaluation_caps_are_not()
    {
        // FS-04 §8's three caps, and the line RE-1360 draws through them. The rule count is metered
        // "at collection, before a cell is looked at", so a diagnose enforces it — a zero budget
        // takes the sheet's rules out of the run and raises W2512. The other two are metered at a
        // rule's first match and per (rule, cell) pair, and this pipeline reaches neither: zero
        // budgets for both leave the run untouched, which is what "collects but does not evaluate"
        // means in the one vocabulary FS-04 §8 gives for saying it.
        string input = FixtureInput(RenderedCf);

        ConversionOutcome walked = Inspect(
            input,
            ResourceLimits.Defaults with { MaxCfStatsDomainCells = 0, MaxCfEvaluations = 0 });

        walked.Report.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(
                CfWarnings.LimitExceeded,
                "a diagnose evaluates no (rule, cell) pair and computes no rule's statistics, so "
                + "neither budget is spent and neither can be exceeded.");

        walked.Status.ShouldBe(ReportStatus.Success);

        ConversionOutcome capped = Inspect(input, ResourceLimits.Defaults with { MaxCfRulesPerSheet = 0 });

        capped.Report.Warnings.Select(static warning => warning.Code)
            .ShouldContain(
                CfWarnings.LimitExceeded,
                "the rule count IS metered at collection, so the one cap this pipeline reaches is "
                + "enforced here exactly as a conversion enforces it.");
    }

    [Fact]
    public void The_collection_is_bracketed_and_takes_one_checkpoint_per_sheet()
    {
        // FS-12 §6 item 1's entry and exit, and the per-sheet checkpoint between them: the cadence
        // over the one pass this pipeline has that scales with its input. Measured rather than read
        // off the source, because a cadence is the one property of RE-1360's change that no report
        // can show — with the RunStage bracket and the per-sheet call taken out, every row of this
        // class and of Rendlio.Cli.Tests still passes, so a refactor that dropped them would land in
        // silence and a diagnose of a workbook at FS-12 §5's permitted shape (many sheets, each
        // stating rules toward MaxCfRulesPerSheet) would run the whole collection past its deadline.
        //
        // Counted through the memory probe, which is the only observable a checkpoint has: it
        // samples exactly once per call while the sample stays under the collect threshold, which is
        // Rendlio.Ooxml.Tests.CheckpointCadenceTests' method and the reason for the cap below. What
        // is asserted is the DIFFERENCE between two runs of the same protocol over the same bytes —
        // one whose body is the whole pipeline, one whose body is its load block alone — so the
        // loader's own cadence, which is not this test's subject and which would otherwise have to
        // be written down here as a number, cancels out of it.
        string input = FixtureInput(Fixture);
        int sheets = 0;

        int loading = Checkpoints(input, (context, _) =>
        {
            using var package = GuardedPackage.Open(input, context.Governor);

            sheets = WorkbookLoading.Load(package, context.Governor, context.Report)
                .Workbook.Sheets.Count;
        });

        int whole = Checkpoints(
            input,
            (context, outputs) =>
                WorkbookInspection.ForFile(input, RecalcEngineSources.None)(context, outputs));

        sheets.ShouldBeGreaterThan(
            1,
            "a one-sheet workbook could not tell a per-sheet cadence from a single fixed checkpoint.");

        (whole - loading).ShouldBe(
            sheets + 2,
            "FS-12 §6 item 1's two checkpoints around the collection and one per sheet inside it — "
            + "and, since that is the whole of the difference, that the two O(sheets) passes which "
            + "follow it still take none.");
    }

    [Fact]
    public void The_collection_is_anchored_to_the_reference_date_the_host_resolved()
    {
        // FS-04 §5.7's R, reaching the report through W2503's own hole — so this asserts both that
        // the date travelled and that it is the host's rather than one the engine picked. A run
        // anchored elsewhere highlights different cells, which is why §5.7 refuses a default and why
        // the pipeline refuses to invent one (the test below).
        ConversionOutcome outcome = Inspect(FixtureInput(TimePeriodCf));

        outcome.Report.Warnings
            .Where(static warning => warning.Code == CfWarnings.TimePeriodReferenceDate)
            .ShouldNotBeEmpty("this workbook's rules are all timePeriod ones.");

        outcome.Report.Warnings
            .Where(static warning => warning.Code == CfWarnings.TimePeriodReferenceDate)
            .ShouldAllBe(warning => warning.Message.Contains(
                ConversionRun.ReferenceDate.ToString(CfReferenceDate.IsoFormat, CultureInfo.InvariantCulture),
                StringComparison.Ordinal));
    }

    [Fact]
    public void A_host_that_resolved_no_reference_date_is_refused_rather_than_given_a_default()
    {
        string input = FixtureInput(Fixture);

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(input) with { Options = new ConvertOptions() },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConvertOptions.ReferenceDate));
    }

    [Fact]
    public void A_culture_outside_the_snapshot_is_refused_before_the_container_is_opened()
    {
        // Refused before a byte is read: the path names no file, so a run that opened it first would fail on that.
        string nowhere = Path.Combine(Path.GetTempPath(), $"rendlio-{Guid.NewGuid():N}.xlsx");
        File.Exists(nowhere).ShouldBeFalse();

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(FixtureInput(Fixture)) with
            {
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate, Culture = "xx-XX" },
            },
            WorkbookInspection.ForFile(nowhere, RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeOfType<ArgumentException>()
            .Message.ShouldContain("'xx-XX' is not an engine culture");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => WorkbookInspection.For(null!));
        Should.Throw<ArgumentException>(static () => WorkbookInspection.ForFile(string.Empty));
    }

    private static string FixtureInput(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static ConversionOutcome Inspect(string path, ConvertOptions? options = null)
    {
        ConversionRequest request = Request(path);
        return ConversionEngine.Convert(
            options is null ? request : request with { Options = options },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { });
    }

    private static ConversionRequest Request(string path) => new()
    {
        Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
        Mode = ReportMode.Diagnose,
        Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
    };
}
