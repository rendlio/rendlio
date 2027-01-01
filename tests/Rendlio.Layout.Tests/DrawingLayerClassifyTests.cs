using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="DrawingLayer.Classify"/> — FS-09 §5's reading of FS-03 §12's layer 7: every frame the
/// layer draws, graded by FS-19 §2–§6 (RE-1434) and FS-03 §14.1 (RE-1248) without a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>The claim is parity, so the first test asks the layer itself.</b> Every committed workbook
/// carrying a frame layer 7 grades is laid out by the real engine and classified beside it, and the
/// two reports' layer-7 rows are compared field by field — id, status, count, every location and the
/// detail, and every W42xx and W3023 row with its message — leaving out only the three page-assembly
/// codes a pagination alone can raise. A classification that drifted from a painter in any rule
/// would show up there as a row, not as a count. Both sides read the same media table — the parse's,
/// which in this assembly is empty, so a picture there is graded as one whose bytes were not
/// admitted on both sides; <c>PictureFramePainterTests</c> holds the drawn grades to parity over a
/// table that admits them.
/// </para>
/// <para>
/// <b>The rest is what parity over those workbooks cannot see.</b> Every one of them anchors
/// shapes whose guides evaluate in any box, and none of them states an anchor with no rectangle or
/// one its markup collapses. So the box rule — the one place the classification has to choose a
/// size the conversion does not choose — is pinned below with a custom geometry built to refuse in
/// exactly one shape of box, and the three skips <see cref="DrawingLayer.Classify"/> decides before
/// it grades are pinned with frames that would earn a refusal if they were graded instead.
/// </para>
/// </remarks>
public sealed class DrawingLayerClassifyTests
{
    /// <summary>The frame's <c>xdr:cNvPr/@name</c>, which is FS-19 §11's <c>objectId</c>.</summary>
    private const string FrameName = "Frame";

    /// <summary>
    /// The ids layer 7 records and the classification records with it: FS-19's five, and FS-01
    /// §2.1's picture id, which FS-03 §14.1's arm writes. <c>F-LAY-textbox</c> joined them at
    /// RE-1162 phase 5, when the layer started drawing bodies and the pre-render pass stopped
    /// reporting them (FS-19 §11).
    /// </summary>
    private static readonly string[] Layer7Ids =
    [
        Features.F_LAY_Shape,
        Features.F_LAY_Connector,
        Features.F_LAY_GroupShape,
        Features.F_LAY_ShapeGeometryOther,
        Features.F_IMG_Picture,
        Features.F_IMG_Svg,
        Features.F_LAY_Textbox,
    ];

    /// <summary>
    /// The FS-19 codes only a conversion can raise: §10.1's three page-assembly codes, which are facts
    /// about a pagination, and §7.5's <b>W4208</b>, whose count is of text runs that were emitted —
    /// FS-09 §5's narrowings, both.
    /// </summary>
    private static readonly string[] PageAssembly =
    [
        ShapeWarnings.FrameCutByPageBreak,
        ShapeWarnings.FrameOverTitleBand,
        ShapeWarnings.FramePastPrintArea,
        ShapeWarnings.ShapeRunsOutlined,
    ];

    /// <summary>200 pt by 100 pt — a box in which <see cref="SquareRefusing"/> evaluates.</summary>
    private static readonly EmuVector Wide = new(2_540_000, 1_270_000);

    /// <summary>100 pt by 100 pt — a box in which <see cref="SquareRefusing"/> divides by zero.</summary>
    private static readonly EmuVector Square = new(1_270_000, 1_270_000);

    /// <summary>A two-cell anchor whose corners differ on both axes, so its markup collapses nothing.</summary>
    private static readonly DrawingAnchor TwoCellAnchor = new(
        DrawingAnchorKind.TwoCell,
        new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 2, RowOffsetEmu: 0),
        new DrawingAnchorCell(Col1: 5, ColOffsetEmu: 0, Row1: 8, RowOffsetEmu: 0),
        Position: null,
        Extent: null);

    /// <summary>
    /// Every frame of every committed workbook that carries one layer 7 grades is graded here as the
    /// layer grades it.
    /// </summary>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_frame_is_graded_as_layer_7_grades_it(string fixture)
    {
        CompatibilityReport drawn = LayoutEngineRun.Layout(fixture).Report;

        var builder = new ReportBuilder(LayoutStageMessages.Messages);
        WorkbookModel workbook = LayoutFixtureRun.Read(fixture).Workbook;
        var pictures = PictureInspection.Create(workbook.Media);
        foreach (Sheet sheet in workbook.Sheets)
        {
            DrawingLayer.Classify(sheet, pictures, builder);
        }

        CompatibilityReport classified = LayoutReport.Seal(builder);

        IReadOnlyList<string> expected = Rows(drawn);
        expected.ShouldNotBeEmpty($"{fixture} states no frame layer 7 grades, so it is not a row of this theory.");

        Rows(classified).ShouldBe(expected, fixture);

        // And nothing beside them: no id layer 7 does not write, and none of the three codes only a
        // page can earn.
        classified.Features.ShouldAllBe(entry => Layer7Ids.Contains(entry.Id, StringComparer.Ordinal), fixture);
        classified.Warnings.ShouldAllBe(warning => IsLayer7Code(warning.Code), fixture);
    }

    /// <summary>The rows for <see cref="Every_frame_is_graded_as_layer_7_grades_it"/>.</summary>
    /// <remarks>
    /// Every committed workbook whose drawing part states an <c>xdr:sp</c>, an <c>xdr:cxnSp</c> or an
    /// <c>xdr:grpSp</c>, counted over <c>spec/fixtures</c> when this theory was written: the five
    /// FS-19 names; the flagging workbook whose shapes were the pre-render emitter's until RE-1162 phase
    /// 4a; <c>LAY/shape-rules</c>; and <c>LAY/drawing-extent</c>'s two autoshapes (and its two pictures). Then every committed
    /// workbook anchoring an <c>xdr:pic</c>, which RE-1248 made
    /// a kind layer 7 grades: the IMG fixtures — RE-1298's Excel-authored <c>IMG/picture-crop</c>
    /// among them — and <c>SEC/image-100mp</c>. A frame that is anything else is no row:
    /// <c>LAY/smartart-flagged</c>'s graphic frame, for one, and the two of <c>CHT/chartex</c>, whose
    /// notice for programs that know no such chart is not drawn, are graded by no arm of the
    /// classification. Nor is <c>LAY/form-control-flagged</c>, whose shape is the control's own (FS-01 §2.3).
    /// </remarks>
    public static TheoryData<string> Fixtures =>
    [
        ShapeFixtures.ShapesBasic,
        ShapeFixtures.Connectors,
        ShapeFixtures.GroupShapes,
        ShapeFixtures.ShapeRotation,
        ShapeFixtures.TextboxRich,
        LayoutFixtures.DrawingExtent,
        "LAY/shapes-flagged",
        "LAY/shape-rules",
        "IMG/anchored-picture-png-jpeg",
        "IMG/anchored-pictures",
        "IMG/dangling-blip",
        "IMG/grouped-pictures",
        "IMG/picture-crop",
        "IMG/raster-transcode",
        "IMG/vector-metafile",
        "SEC/image-100mp",
    ];

    /// <summary>
    /// A one-cell or an absolute anchor states the frame's size, and the frame is graded at that
    /// size and at no other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both directions, because each alone could pass on the wrong box. A wide anchor over a square
    /// authoring extent evaluates — so the extent was not the box — and a square anchor over a wide
    /// extent refuses — so the anchor was. The geometry divides by <c>w − h</c>, which is the only
    /// thing that tells the two boxes apart.
    /// </para>
    /// <para>
    /// <b>And it is the conversion's box, exactly:</b> FS-03 §14 takes an <c>xdr:ext</c> for
    /// <c>frameRect</c>'s size whatever the grid is, so the layer's own call at that rectangle
    /// writes the rows the classification wrote. The origin differs and is not read by any rule.
    /// </para>
    /// </remarks>
    /// <param name="kind">The anchor kind.</param>
    [Theory]
    [InlineData(DrawingAnchorKind.OneCell)]
    [InlineData(DrawingAnchorKind.Absolute)]
    public void A_frame_whose_anchor_states_its_size_is_graded_at_that_size(DrawingAnchorKind kind)
    {
        DrawingFrame wide = Shape(Stating(kind, Wide), SquareRefusing(), Xfrm(Square));
        CompatibilityReport graded = Classified(wide);

        graded.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull();
        graded.Warnings.ShouldBeEmpty();

        Rows(graded).ShouldBe(Rows(Planned(wide, new IrRect(56.25, 20.0, 200.0, 100.0))));

        CompatibilityReport square = Classified(Shape(Stating(kind, Square), SquareRefusing(), Xfrm(Wide)));

        square.Feature(Features.F_LAY_Shape, FeatureStatus.Unsupported).ShouldNotBeNull();
        square.Warnings(ShapeWarnings.GeometryNotEvaluable)
            .ShouldHaveSingleItem()
            .Message
            .ShouldContain("divides by zero");
    }

    /// <summary>
    /// A two-cell anchor's size is the grid's, so the frame is graded at the extent it was authored
    /// at — its own <c>a:xfrm/a:ext</c>.
    /// </summary>
    [Fact]
    public void A_two_cell_frame_is_graded_at_the_extent_it_was_authored_at()
    {
        Classified(Shape(TwoCellAnchor, SquareRefusing(), Xfrm(Wide)))
            .Feature(Features.F_LAY_Shape, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        CompatibilityReport square = Classified(Shape(TwoCellAnchor, SquareRefusing(), Xfrm(Square)));

        square.Feature(Features.F_LAY_Shape, FeatureStatus.Unsupported).ShouldNotBeNull();
        square.Warnings(ShapeWarnings.GeometryNotEvaluable).ShouldHaveSingleItem();
    }

    /// <summary>
    /// A two-cell frame that states no extent with area is graded in a one-point square, and the
    /// square is a box rather than a verdict.
    /// </summary>
    /// <remarks>
    /// The refusing geometry shows which box was used; the <c>rect</c> beside it shows that the box
    /// refuses nothing of its own — a preset that evaluates everywhere is <c>rendered</c> in it.
    /// </remarks>
    /// <param name="xfrm">The frame's <c>a:xfrm</c>, stating no extent with area.</param>
    [Theory]
    [MemberData(nameof(Unstated))]
    public void A_two_cell_frame_stating_no_extent_is_graded_in_a_one_point_square(ModelShapeTransform? xfrm)
    {
        CompatibilityReport refusing = Classified(Shape(TwoCellAnchor, SquareRefusing(), xfrm));

        refusing.Feature(Features.F_LAY_Shape, FeatureStatus.Unsupported).ShouldNotBeNull();
        refusing.Warnings(ShapeWarnings.GeometryNotEvaluable).ShouldHaveSingleItem();

        CompatibilityReport plain = Classified(Shape(TwoCellAnchor, RectGeometry, xfrm));

        plain.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull();
        plain.Warnings.ShouldBeEmpty();
    }

    /// <summary>The rows for <see cref="A_two_cell_frame_stating_no_extent_is_graded_in_a_one_point_square"/>.</summary>
    public static TheoryData<ModelShapeTransform?> Unstated =>
    [
        null,
        ModelShapeTransform.Empty,
        Xfrm(new EmuVector(1_270_000, 0)),
    ];

    /// <summary>
    /// An anchor that states no rectangle is skipped with W4211, as the layer skips it — and not
    /// graded, which is what the refusing geometry would show.
    /// </summary>
    /// <param name="anchor">One of the anchors FS-03 §14 defines no rectangle for.</param>
    [Theory]
    [MemberData(nameof(AnchorGeometryTests.Incomplete), MemberType = typeof(AnchorGeometryTests))]
    public void A_frame_whose_anchor_states_no_rectangle_is_skipped_with_W4211(DrawingAnchor anchor)
    {
        CompatibilityReport report = Classified(Shape(anchor, SquareRefusing(), Xfrm(Square)));

        FeatureEntry skipped = report.Features.ShouldHaveSingleItem();
        skipped.Id.ShouldBe(Features.F_LAY_Shape);
        skipped.Status.ShouldBe(FeatureStatus.Skipped);
        skipped.Detail.ShouldNotBeNull().ShouldContain("states no rectangle");

        ReportWarning raised = report.Warnings.ShouldHaveSingleItem();
        raised.Code.ShouldBe(ShapeWarnings.FrameSkipped);
        raised.Message.ShouldContain(FrameName);
    }

    /// <summary>
    /// An anchor without a width or without a height is how Excel stores a line, so the frame is graded by
    /// what it draws; one without either is a point, which prints nothing, and is skipped with no warning.
    /// </summary>
    /// <param name="anchor">An anchor with no area on one axis, or on both, under every grid.</param>
    /// <param name="status">The grade.</param>
    [Theory]
    [MemberData(nameof(Collapsed))]
    public void A_frame_without_a_width_or_a_height_is_graded_and_a_point_is_skipped(DrawingAnchor anchor, FeatureStatus status)
    {
        CompatibilityReport report = Classified(Shape(anchor, RectGeometry, Xfrm(Square)));

        FeatureEntry graded = report.Features.ShouldHaveSingleItem();
        graded.Id.ShouldBe(Features.F_LAY_Shape);
        graded.Status.ShouldBe(status);
        if (status == FeatureStatus.Skipped)
        {
            graded.Detail.ShouldNotBeNull().ShouldContain("is a point");
        }

        report.Warnings.ShouldBeEmpty();
    }

    /// <summary>The rows for <see cref="A_frame_without_a_width_or_a_height_is_graded_and_a_point_is_skipped"/>.</summary>
    public static TheoryData<DrawingAnchor, FeatureStatus> Collapsed => new()
    {
        { TwoCell(new(3, 9_525, 2, 0), new(3, 9_525, 6, 0)), FeatureStatus.Rendered },
        { TwoCell(new(2, 0, 4, 19_050), new(7, 0, 4, 19_050)), FeatureStatus.Rendered },
        { Stating(DrawingAnchorKind.OneCell, new EmuVector(0, 1_270_000)), FeatureStatus.Rendered },
        { Stating(DrawingAnchorKind.Absolute, new EmuVector(1_270_000, 0)), FeatureStatus.Rendered },
        { TwoCell(new(2, 0, 4, 19_050), new(2, 0, 4, 19_050)), FeatureStatus.Skipped },
        { Stating(DrawingAnchorKind.Absolute, new EmuVector(0, 0)), FeatureStatus.Skipped },
    };

    private static DrawingAnchor TwoCell(DrawingAnchorCell from, DrawingAnchorCell to) =>
        new(DrawingAnchorKind.TwoCell, from, to, null, null);

    /// <summary>
    /// A hidden frame is skipped before its anchor is read, which is the order the layer takes too.
    /// </summary>
    /// <remarks>
    /// FS-03 OPEN-50's hidden frame is not drawn whatever its anchor says, so an anchor that states
    /// no rectangle earns it no W4211 — the two skips are different answers in the report, and the
    /// first one asked is the one recorded.
    /// </remarks>
    [Fact]
    public void A_hidden_frame_is_skipped_before_its_anchor_is_read()
    {
        var unanchored = new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(2, 0, 2, 0),
            To: null,
            Position: null,
            Extent: null);

        CompatibilityReport report = Classified(Shape(unanchored, RectGeometry, xfrm: null, hidden: true));

        report.Features.ShouldHaveSingleItem().Detail.ShouldNotBeNull().ShouldContain("@hidden");
        report.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// Only the kinds a painter of this module draws are graded: a chart and a SmartArt frame are
    /// another front's, a text box's outline is FS-19's, and a picture is FS-03 §14.1's.
    /// </summary>
    [Fact]
    public void Only_the_kinds_the_painters_draw_are_graded()
    {
        CompatibilityReport others = Classified(
            Foreign(DrawingFrameKind.GraphicFrame, GraphicFrameContent.Chart),
            Foreign(DrawingFrameKind.GraphicFrame, GraphicFrameContent.SmartArt),
            Foreign(DrawingFrameKind.Unknown, GraphicFrameContent.None));

        others.Features.ShouldBeEmpty();
        others.Warnings.ShouldBeEmpty();

        // The controls, so the emptiness above is about the kinds: a text box is an xdr:sp, and
        // FS-19 §11 makes its outline one F-LAY-shape occurrence; and a picture is graded by the
        // picture arm even when it states no bytes at all (RE-1248 took it out of the pre-render
        // emitter, so it is this classification's or nobody's).
        Classified(Shape(TwoCellAnchor, RectGeometry, Xfrm(Wide)) with { Kind = DrawingFrameKind.TextBox })
            .Feature(Features.F_LAY_Shape, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        Classified(Foreign(DrawingFrameKind.Picture, GraphicFrameContent.None))
            .Feature(Features.F_IMG_Picture, FeatureStatus.Unsupported)
            .ShouldNotBeNull();
    }

    /// <summary>
    /// An extent no <see cref="long"/> can negate is graded rather than thrown on — FS-12 §4 keeps a
    /// hostile file off an exception path.
    /// </summary>
    [Fact]
    public void An_extent_of_long_MinValue_is_graded_rather_than_thrown_on()
    {
        var hostile = new EmuVector(long.MinValue, 1_270_000);

        Classified(Shape(Stating(DrawingAnchorKind.OneCell, hostile), RectGeometry, xfrm: null))
            .Feature(Features.F_LAY_Shape, FeatureStatus.Rendered)
            .ShouldNotBeNull();

        Classified(Shape(TwoCellAnchor, RectGeometry, Xfrm(hostile)))
            .Feature(Features.F_LAY_Shape, FeatureStatus.Rendered)
            .ShouldNotBeNull();
    }

    /// <summary>
    /// A broken picture that two sheets crop is one broken part: W4103 once for the workbook, as a
    /// conversion says it, and an occurrence for each picture.
    /// </summary>
    [Fact]
    public void A_part_that_does_not_decode_is_named_once_for_the_workbook()
    {
        const string Part = "xl/media/image1.jpeg";
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            [Part] = new MediaImage(Part, "jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, 2, 2, HasAlpha: false),
        };
        DrawingFrame cropped = new(
            DrawingFrameKind.Picture,
            GraphicFrameContent.None,
            TwoCellAnchor,
            "Picture 1",
            Hidden: false,
            ChartPartName: null,
            ImagePartName: Part,
            PictureSource.Embedded,
            Content: null,
            PrintsWithSheet: true)
        {
            Crop = new PictureCrop(0, 0, 50_000, 0),
        };

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var pictures = PictureInspection.Create(media, theme: null, governor);
        DrawingLayer.Classify(TestSheets.Of() with { Name = "One", Drawings = [cropped] }, pictures, builder);
        DrawingLayer.Classify(TestSheets.Of() with { Name = "Two", Drawings = [cropped] }, pictures, builder);

        CompatibilityReport report = LayoutReport.Seal(builder);
        report.Warnings.Count(static warning => warning.Code == ParseWarnings.MediaNotRendered).ShouldBe(1);
        report.Features.Single(static entry => entry.Id == Features.F_IMG_Picture).Count.ShouldBe(2);
    }

    /// <summary>
    /// A diagnose reads a picture that has to be edited and writes none: the payload it holds is the part.
    /// The limits are the conversion's.
    /// </summary>
    [Fact]
    public void A_picture_that_would_be_edited_is_read_and_not_written()
    {
        const string Part = "xl/media/image1.jpeg";
        byte[] photograph = File.ReadAllBytes(RepoPaths.File("spec/jpeg-cases/baseline-420-colour.jpg"));
        var image = new MediaImage(Part, "jpeg", photograph, 32, 32, HasAlpha: false);
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase) { [Part] = image };
        var upright = new PictureEdit(new PixelWindow(1, 0, 31, 32), ImageOrientation.Upright);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults with { MaxEditedPixels = 1_000 }, CancellationToken.None);
        PictureEdits edits = PictureInspection.Create(media, theme: null, governor).Sources.Images.Edits;

        edits.Make(image, upright, governor, out bool refused).ShouldNotBeNull().Image.ShouldBeSameAs(image);
        refused.ShouldBeFalse();
        edits.Make(image, upright with { Recolour = new PictureRecolour(Greyscale: true) }, governor, out _)
            .ShouldNotBeNull().Image.ShouldBeSameAs(image);
        Should.Throw<ResourceLimitException>(() => edits.Make(
            image, upright with { Orientation = new ImageOrientation(true, 0) }, governor, out _))
            .Kind.ShouldBe(LimitKind.EditedPixels);
        governor.TrackedNativeBytes.ShouldBe(0);
    }

    /// <summary>Every argument is guarded.</summary>
    [Fact]
    public void Null_arguments_are_refused()
    {
        DrawingFrame frame = Shape(TwoCellAnchor, RectGeometry, xfrm: null);
        var where = new ReportLocation("Sheet1", "B2", FrameName);

        Should.Throw<ArgumentNullException>(() => DrawingLayer.Classify(null!, PictureInspection.Create(NoMedia), LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Classify(TestSheets.Of(), null!, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => DrawingLayer.Classify(TestSheets.Of(), PictureInspection.Create(NoMedia), null!));
        Should.Throw<ArgumentNullException>(() => PictureInspection.Create(null!));
        Should.Throw<ArgumentNullException>(() => ShapeFramePainter.Grade(null!, where, TestPictures.None, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => ShapeFramePainter.Grade(frame, null!, TestPictures.None, LayoutReport.Builder()));
        Should.Throw<ArgumentNullException>(() => ShapeFramePainter.Grade(frame, where, TestPictures.None, null!));
    }

    /// <summary>
    /// A report's layer-7 rows as text — every field a reader sees, so two reports compare on all of
    /// them and a failure prints the row that differs.
    /// </summary>
    private static IReadOnlyList<string> Rows(CompatibilityReport report) =>
    [
        .. report.Features
            .Where(static entry => Layer7Ids.Contains(entry.Id, StringComparer.Ordinal))
            .Select(static entry =>
                $"{entry.Id} {entry.Status} x{entry.Count} [{string.Join("; ", entry.Locations.Select(Spell))}]"
                + $"{(entry.LocationsTruncated ? " truncated" : string.Empty)} :: {entry.Detail}"),
        .. report.Warnings
            .Where(static warning => IsLayer7Code(warning.Code))
            .Select(static warning => $"{warning.Code} {warning.Severity} [{Spell(warning.Location)}] :: {warning.Message}"),
    ];

    /// <summary>
    /// Whether a code is one a layer-7 decision raises without a page: FS-19's W42xx less §10.1's
    /// three page-assembly codes, FS-03 §14.1's W3023, and FS-01 §2.1.1's two for an SVG picture.
    /// </summary>
    private static bool IsLayer7Code(string code) =>
        (code.StartsWith("W42", StringComparison.Ordinal) && !PageAssembly.Contains(code, StringComparer.Ordinal))
        || code is LayoutWarnings.PictureConstructNotApplied or ParseWarnings.SvgNotRendered or ParseWarnings.SvgConstructNotCarried;

    private static string Spell(ReportLocation? location) =>
        location is null ? string.Empty : $"{location.Sheet}!{location.Ref}!{location.ObjectId}";

    /// <summary>A media table that admits nothing, with the comparer a real one carries.</summary>
    private static IReadOnlyDictionary<string, MediaImage> NoMedia { get; } =
        new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);

    /// <summary>One sheet carrying the frames given, classified into a fresh report.</summary>
    private static CompatibilityReport Classified(params DrawingFrame[] frames)
    {
        var builder = new ReportBuilder(LayoutStageMessages.Messages);
        DrawingLayer.Classify(TestSheets.Of() with { Drawings = frames }, PictureInspection.Create(NoMedia), builder);
        return LayoutReport.Seal(builder);
    }

    /// <summary>The layer's own call for one frame, at the rectangle a conversion would hand it.</summary>
    private static CompatibilityReport Planned(DrawingFrame frame, IrRect rect)
    {
        var builder = new ReportBuilder(LayoutStageMessages.Messages);
        using var text = ShapeTextStage.Create(builder);
        ShapeFramePainter.Plan(frame, rect, DrawingFrames.Locate(TestSheets.Of(), frame), builder, text.Layout, TestPictures.None);
        return LayoutReport.Seal(builder);
    }

    /// <summary>A one-cell or an absolute anchor stating the extent given.</summary>
    private static DrawingAnchor Stating(DrawingAnchorKind kind, EmuVector extent) => kind == DrawingAnchorKind.OneCell
        ? new DrawingAnchor(kind, new DrawingAnchorCell(2, 0, 2, 0), To: null, Position: null, extent)
        : new DrawingAnchor(kind, From: null, To: null, new EmuVector(714_375, 254_000), extent);

    /// <summary>An <c>a:xfrm</c> stating an origin and the extent given, and nothing else.</summary>
    private static ModelShapeTransform Xfrm(EmuVector extent) =>
        ModelShapeTransform.Empty with { Offset = new EmuVector(0, 0), Extent = extent };

    /// <summary>One <c>xdr:sp</c> frame over an opaque fill, stating the geometry and transform given.</summary>
    private static DrawingFrame Shape(
        DrawingAnchor anchor,
        ShapeGeometry geometry,
        ModelShapeTransform? xfrm,
        bool hidden = false) => new(
        DrawingFrameKind.Shape,
        GraphicFrameContent.None,
        anchor,
        FrameName,
        hidden,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(geometry, xfrm, Solid, Line: null, ShapeEffects.None, StyleReferences: null, Text: null),
        PrintsWithSheet: true);

    /// <summary>A frame of a kind another front owns, carrying no content of this module's.</summary>
    private static DrawingFrame Foreign(DrawingFrameKind kind, GraphicFrameContent graphic) => new(
        kind,
        graphic,
        TwoCellAnchor,
        FrameName,
        Hidden: false,
        ChartPartName: graphic == GraphicFrameContent.Chart ? "xl/charts/chart1.xml" : null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    /// <summary>A tier-1 <c>rect</c>, which evaluates in every box.</summary>
    private static ShapeGeometry RectGeometry { get; } = new ShapeGeometry.Preset("rect", []);

    /// <summary>An opaque red <c>a:solidFill</c>, so a drawn shape is a faithful one.</summary>
    private static ModelShapeFill Solid { get; } = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0xFF0000FFu)));

    /// <summary>
    /// A rectangle in custom geometry whose second guide divides by <c>w − h</c> — so it evaluates in
    /// any box but a square, where FS-19 §2.3 rule 7 refuses it.
    /// </summary>
    /// <remarks>
    /// The one rule of §2–§6 that reads a box's size, built to tell two boxes apart and nothing else:
    /// the path is the box's own outline in the shape coordinate space (no <c>@w</c>/<c>@h</c>,
    /// FS-19 §2.3 rule 3), so in every box it does evaluate in it draws the same faithful rectangle.
    /// </remarks>
    private static ShapeGeometry.Custom SquareRefusing() => new(
        Adjustments: [],
        Guides:
        [
            new GeometryGuide("dwh", "+- w 0 h"),
            new GeometryGuide("q", "*/ w 1 dwh"),
        ],
        TextRectangle: null,
        Paths:
        [
            new ModelGeometryPath(
                Width: null,
                Height: null,
                PathFillMode.Normal,
                Stroke: true,
                ExtrusionOk: false,
                [
                    new PathCommand(PathCommandKind.MoveTo, "moveTo", ["l", "t"]),
                    new PathCommand(PathCommandKind.LineTo, "lnTo", ["r", "t"]),
                    new PathCommand(PathCommandKind.LineTo, "lnTo", ["r", "b"]),
                    new PathCommand(PathCommandKind.LineTo, "lnTo", ["l", "b"]),
                    new PathCommand(PathCommandKind.Close, "close", []),
                ]),
        ]);
}
