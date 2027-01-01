using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1 inside FS-03 §12's layer 7 (RE-1254): an SVG picture drawn as the translator's paths,
/// moved to its frame and clipped per page exactly as a raster picture is; its PNG fallback where the
/// SVG is not carried; nothing where there is neither — and one <c>F-IMG-svg</c> occurrence per
/// picture, whatever it drew.
/// </summary>
/// <remarks>
/// <para>
/// <b>Synthetic sheets over a supplied media table</b>, for <see cref="DrawingLayerPictureTests"/>'
/// reason: a parse admits no media, and the media table is the one input the arm reads that the frame
/// does not carry. The grid is that suite's too — every column 60.36 pt, every row 19.92 pt, US Letter
/// portrait with §5.4's default margins — so every rectangle below is arithmetic.
/// </para>
/// <para>
/// <b>The SVGs are minimal on purpose.</b> What the translator does with each construct is its own
/// suite's subject (<c>SvgConstructTableTests</c>); what is under test here is what layer 7 does with
/// the translator's answer. A 10 × 10 viewBox holding one red square fills its frame, so where its
/// path lands is arithmetic too.
/// </para>
/// </remarks>
public sealed class DrawingLayerSvgPictureTests
{
    /// <summary>A stated default height of 20 pt on paper.</summary>
    private const double RowPt = 19.92;

    private const double ColumnPt = OnPaper.TenCharsPt;

    private const double ColumnWidthChars = 10.7109375;

    private const double BodyLeftPt = 50.4;

    private const double BodyTopPt = 54.0;

    private const string PngPart = "xl/media/image1.png";

    private const string SquarePart = "xl/media/image2.svg";

    private const string StrokedPart = "xl/media/image3.svg";

    private const string GradientPart = "xl/media/image4.svg";

    /// <summary>One red square filling a 10 × 10 viewBox — carried exactly.</summary>
    internal const string SquareSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="10" height="10" fill="#FF0000"/></svg>""";

    /// <summary>A square outline that loses nothing while its two scales agree.</summary>
    private const string MitredSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect x="1" y="1" width="8" height="8" fill="none" stroke="#0000FF" stroke-miterlimit="10"/></svg>""";

    /// <summary>
    /// A square outline at SVG's initial miter limit of 4 — §2.1.1's miter-limit row, approximated in
    /// place, the picture staying vector.
    /// </summary>
    internal const string StrokedSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect x="1" y="1" width="8" height="8" fill="none" stroke="#0000FF"/></svg>""";

    /// <summary>A disc painted with a gradient — §2.1.1's not-carried path.</summary>
    internal const string GradientSvg =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><defs><linearGradient id="g"><stop offset="0" stop-color="#000"/><stop offset="1" stop-color="#FFF"/></linearGradient></defs><circle cx="5" cy="5" r="4" fill="url(#g)"/></svg>""";

    /// <summary>
    /// A carried SVG is drawn as its paths: the translator's own frame clip and fill, moved to the
    /// frame on the page, inside the page's block clip — and no <c>image</c> op, no <c>images[]</c>
    /// entry, though the picture carries a PNG fallback too. The frame is out of the viewBox's aspect,
    /// and the square is stretched to fill it, as Excel's export stretches it (FS-01 §2.1.1's viewport
    /// rule), so nothing is lost and nothing reported.
    /// </summary>
    [Fact]
    public void A_carried_svg_is_drawn_as_paths_inside_the_frame_and_block_clips()
    {
        Laid laid = Lay(Sheet([Cell("A1")], SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0)));

        IReadOnlyList<IrOp> ops = Frames(laid.Result.Ir.Pages[0]).ShouldHaveSingleItem();

        // save, clipRect(block), [save, clipRect(frame), fillPath, restore], restore.
        ops.Count.ShouldBe(7);
        Rounded(ops[1].ShouldBeOfType<IrClipRectOp>().Rect).ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 3 * ColumnPt, 4 * RowPt)));
        ops[2].ShouldBeOfType<IrSaveOp>();

        // The frame is (60.36, 19.92, 112.5, 40) in sheet points, a little into row 4, so
        // (110.76, 73.92, 112.5, 40) on the page;
        // and the frame is the picture's one clip.
        IrRect clip = ops[3].ShouldBeOfType<IrClipRectOp>().Rect;
        clip.X.ShouldBe(BodyLeftPt + ColumnPt, 1e-9);
        clip.Y.ShouldBe(BodyTopPt + RowPt, 1e-9);
        clip.W.ShouldBe(112.5, 1e-9);
        clip.H.ShouldBe(40.0, 1e-9);

        IrFillPathOp fill = ops[4].ShouldBeOfType<IrFillPathOp>();
        fill.Rgba.ShouldBe(0xFF0000FFu);
        Bounds(fill.Path).ShouldBe((clip.X, clip.Y, clip.X + 112.5, clip.Y + 40.0), new BoundsComparer(1e-9));

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldBeEmpty();
        laid.Result.Ir.Images.ShouldBeEmpty();
        IrValidator.Validate(laid.Result.Ir).Errors.ShouldBeEmpty();

        FeatureEntry entry = laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Rendered).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Icon");
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
        laid.Report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W41", StringComparison.Ordinal));
    }

    /// <summary>
    /// A picture a page break cuts is drawn whole on both pages — the same translation, moved by each
    /// page's own origin — under each page's own block clip, and graded once.
    /// </summary>
    [Fact]
    public void An_svg_picture_cut_by_a_page_break_is_drawn_whole_on_each_page_under_its_clip()
    {
        // Rows 1–34 fill page 1's body; the picture spans rows 33–36 (sheet y 637.44 to 717.12), so the
        // break after row 34 (sheet y 677.28) cuts it — DrawingLayerPictureTests' raster case, as vector.
        Laid laid = Lay(Sheet(
            [Cell("A1"), Cell("A40")],
            TwoCellSvg("Split", SquarePart, fromColumn0: 1, fromRow0: 32, toColumn0: 3, toRow0: 36)));

        laid.Result.Ir.Pages.Count.ShouldBe(2);
        IReadOnlyList<IrOp> first = Frames(laid.Result.Ir.Pages[0]).ShouldHaveSingleItem();
        IReadOnlyList<IrOp> second = Frames(laid.Result.Ir.Pages[1]).ShouldHaveSingleItem();

        Rounded(first[1].ShouldBeOfType<IrClipRectOp>().Rect).ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 34 * RowPt)));
        Rounded(second[1].ShouldBeOfType<IrClipRectOp>().Rect).ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 6 * RowPt)));

        // Page 2's slice starts at sheet y 677.28, so everything the frame draws lands 677.28 pt higher —
        // every coordinate of the clip and the path, and nothing else about them.
        IrRect clipOne = first[3].ShouldBeOfType<IrClipRectOp>().Rect;
        IrRect clipTwo = second[3].ShouldBeOfType<IrClipRectOp>().Rect;
        clipTwo.X.ShouldBe(clipOne.X, 1e-9);
        clipTwo.Y.ShouldBe(clipOne.Y - (34 * RowPt), 1e-9);
        (clipTwo.W, clipTwo.H).ShouldBe((clipOne.W, clipOne.H));

        double[] one = first[4].ShouldBeOfType<IrFillPathOp>().Path.SelectMany(static segment => segment.Args).ToArray();
        double[] two = second[4].ShouldBeOfType<IrFillPathOp>().Path.SelectMany(static segment => segment.Args).ToArray();
        two.Length.ShouldBe(one.Length);
        for (int at = 0; at < one.Length; at += 2)
        {
            two[at].ShouldBe(one[at], 1e-9);
            two[at + 1].ShouldBe(one[at + 1] - (34 * RowPt), 1e-9);
        }

        // One occurrence, although two pages draw it.
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ShapeWarnings.FrameCutByPageBreak).ShouldHaveSingleItem();
    }

    /// <summary>
    /// One width cannot be two: a stroke in a frame out of the viewBox's aspect has one width per axis,
    /// and the picture says so once they are further apart than FS-08 §6's quantum, 1e-4 pt, the
    /// smallest difference the IR can hold. A one-cell anchor states its extent in EMU, 1/12 700 pt.
    /// </summary>
    /// <param name="extraEmu">How much taller than wide the frame is, EMU.</param>
    /// <param name="reported">Whether the stroke's width is reported.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(12, false)]
    [InlineData(13, true)]
    [InlineData(127_000, true)]
    public void A_stretched_strokes_width_is_reported_from_the_irs_own_quantum_up(int extraEmu, bool reported)
    {
        Dictionary<string, MediaImage> media = Media();
        media[SquarePart] = Svg(SquarePart, MitredSvg);
        DrawingFrame frame = SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0);
        frame = frame with { Anchor = frame.Anchor with { Extent = new EmuVector(Emu(40.0), Emu(40.0) + extraEmu) } };

        Laid laid = Lay(Sheet([Cell("A1")], frame), media);

        laid.Report.Feature(Features.F_IMG_Svg, reported ? FeatureStatus.Approximated : FeatureStatus.Rendered)
            .ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried)
            .Select(static warning => warning.Message.Contains("'stroke-width'", StringComparison.Ordinal))
            .ShouldBe(reported ? [true] : []);
    }

    /// <summary>
    /// A diagnose asks in FS-09 §5's box, the size the markup states: a one-cell picture at its
    /// <c>xdr:ext</c> and a two-cell one at its own <c>a:xfrm/a:ext</c>. Authored at the size its span
    /// lays out at, a stroked picture out of the viewBox's aspect earns the conversion's rows.
    /// </summary>
    [Fact]
    public void A_diagnose_judges_a_stroke_in_the_box_the_markup_states()
    {
        Dictionary<string, MediaImage> media = StrokedMedia();

        Sheet oneCell = Sheet([Cell("A1")], SvgPicture("Tall", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 80.0));
        CompatibilityReport oneCellDiagnosis = Classified(oneCell, media);
        oneCellDiagnosis.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        Rows(oneCellDiagnosis).ShouldBe(Rows(Lay(oneCell, media).Report));

        // The span lays out at 120.72 × 79.68, which is where the picture was authored.
        Sheet twoCell = Sheet(
            [Cell("A1")],
            TwoCellSvg("Spanned", SquarePart, fromColumn0: 1, fromRow0: 1, toColumn0: 3, toRow0: 5, authored: (120.72, 79.68)));
        CompatibilityReport twoCellDiagnosis = Classified(twoCell, media);
        twoCellDiagnosis.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        twoCellDiagnosis.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldContain("construct 'stroke-width'");
        Rows(twoCellDiagnosis).ShouldBe(Rows(Lay(twoCell, media).Report));
    }

    /// <summary>
    /// The box is the authored extent and nothing else: a two-cell picture authored in the viewBox's
    /// aspect is graded <c>rendered</c> by a diagnose, though its span lays out out of aspect — FS-09
    /// §5's "the box either way", where the two verbs part — and one that states no extent is
    /// translated in the one-point square and its stroke not judged, though the square is out of the
    /// 2 : 1 viewBox's aspect: a square that stands in for a size the file does not give states none.
    /// </summary>
    [Fact]
    public void A_diagnose_reads_the_authored_extent_and_judges_no_square()
    {
        Dictionary<string, MediaImage> media = StrokedMedia();

        Sheet inAspect = Sheet(
            [Cell("A1")],
            TwoCellSvg("In aspect", SquarePart, fromColumn0: 1, fromRow0: 1, toColumn0: 3, toRow0: 5, authored: (100.0, 50.0)));
        CompatibilityReport inAspectDiagnosis = Classified(inAspect, media);
        inAspectDiagnosis.Feature(Features.F_IMG_Svg, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        inAspectDiagnosis.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldBeEmpty();
        Lay(inAspect, media).Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        Sheet unstated = Sheet([Cell("A1")], TwoCellSvg("Unstated", SquarePart, fromColumn0: 1, fromRow0: 1, toColumn0: 3, toRow0: 5));
        CompatibilityReport unstatedDiagnosis = Classified(unstated, media);
        unstatedDiagnosis.Feature(Features.F_IMG_Svg, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        unstatedDiagnosis.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldBeEmpty();
        Lay(unstated, media).Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// FS-01 §2.1.1: one translation per (part, frame size) per sheet. Five equal frames of one icon
    /// share one translation; a sixth of another size takes a second; a seventh of the first size but
    /// another part a third.
    /// </summary>
    [Fact]
    public void One_translation_serves_every_frame_of_one_part_and_one_size()
    {
        DrawingFrame[] frames =
        [
            .. Enumerable.Range(0, 5).Select(index =>
                SvgPicture($"Icon {index}", SquarePart, column0: 1, row0: 1 + (3 * index), widthPt: 40.0, heightPt: 40.0)),
            SvgPicture("Bigger icon", SquarePart, column0: 4, row0: 1, widthPt: 80.0, heightPt: 80.0),
            SvgPicture("Other icon", StrokedPart, column0: 4, row0: 10, widthPt: 40.0, heightPt: 40.0),
        ];

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = ShapeTextStage.Create(builder);
        SheetPages pages = Paginate(Sheet([Cell("A1")], frames), builder);

        DrawingLayer layer = DrawingLayer.Plan(
            pages,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            chartPainter: null,
            new ImageTable(Media()),
            text.Layout,
            theme: null,
            governor,
            builder).ShouldNotBeNull();

        SvgTranslation[] translations = [.. layer.Plans.Select(static plan => plan.ShouldBeOfType<SvgPicturePlan>().Translation)];
        translations.Length.ShouldBe(7);

        for (int index = 1; index < 5; index++)
        {
            ReferenceEquals(translations[index], translations[0]).ShouldBeTrue($"icon {index} re-translated");
        }

        ReferenceEquals(translations[5], translations[0]).ShouldBeFalse("a frame of another size is translated again");
        ReferenceEquals(translations[6], translations[0]).ShouldBeFalse("another part is another translation");

        // And the five share a translation without sharing a place: each plan moves it to its frame.
        IrRect[] placed = [.. layer.Plans.Take(5).Select(plan =>
            plan.Paint(new FrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000))
                .OfType<IrClipRectOp>().First().Rect)];
        placed.Select(static rect => rect.Y).Distinct().Count().ShouldBe(5);
    }

    /// <summary>
    /// A construct §2.1.1 approximates in place keeps the picture vector, and costs one W4105 per
    /// distinct construct naming the rule, and the picture's one occurrence moves to approximated.
    /// </summary>
    [Fact]
    public void An_approximated_construct_keeps_the_picture_vector_and_names_its_rule()
    {
        Laid laid = Lay(Sheet([Cell("A1")], SvgPicture("Outline", StrokedPart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0)));

        IReadOnlyList<IrOp> ops = Frames(laid.Result.Ir.Pages[0]).ShouldHaveSingleItem();
        ops.OfType<IrStrokePathOp>().ShouldHaveSingleItem().WidthPt.ShouldBe(4.0, 1e-9);
        laid.Result.Ir.Images.ShouldBeEmpty();

        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        ReportWarning warning = laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe(
            "SVG picture 'Outline': construct 'stroke-miterlimit' not carried as written; the emitter's miter "
            + "limit of 10 is drawn, because the IR's stroke carries none.");
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// A construct §2.1.1 does not carry sends the whole picture to its PNG fallback — one
    /// <c>image</c> op over the anchor rectangle, through the ordinary image table — with exactly one
    /// W4105, and the picture is approximated.
    /// </summary>
    [Fact]
    public void A_not_carried_construct_draws_the_fallback_blip_instead()
    {
        Laid laid = Lay(Sheet([Cell("A1")], SvgPicture("Sunrise", GradientPart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0)));

        IrImageOp blip = laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
        blip.ImageId.ShouldBe(0);
        Rounded(blip.Rect).ShouldBe(Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt + RowPt, 40.0, 40.0)));
        laid.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().ShouldBeEmpty("the whole picture is replaced, not drawn in pieces");
        laid.Result.Ir.Images.ShouldHaveSingleItem().Codec.ShouldBe("png");

        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldEndWith("so the package's PNG fallback blip is drawn in its place.");
        laid.Report.Warnings(ParseWarnings.SvgNotRendered).ShouldBeEmpty();
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// With no usable PNG fallback, a not-carried SVG draws nothing — no op, no wrapper — and the
    /// picture is unsupported with W4104, beside the one W4105 that says why.
    /// </summary>
    [Fact]
    public void A_not_carried_svg_with_no_fallback_draws_nothing_and_is_unsupported()
    {
        DrawingFrame noFallback = SvgPicture("Sunrise", GradientPart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Source = PictureSource.None,
            ImagePartName = null,
        };

        Laid laid = Lay(Sheet([Cell("A1")], noFallback));

        Frames(laid.Result.Ir.Pages[0]).ShouldBeEmpty();
        laid.Result.Ir.Images.ShouldBeEmpty();

        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Detail.ShouldBe(MediaParts.SvgNotDrawnDetail);
        laid.Report.Warnings(ParseWarnings.SvgNotRendered).ShouldHaveSingleItem().Message
            .ShouldBe("SVG picture 'Sunrise' not rendered.");
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldEndWith("and the picture has no PNG fallback blip, so nothing is drawn.");
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// An SVG the translator never sees — a dangling, a linked and an unadmitted
    /// <c>asvg:svgBlip</c> — takes the not-carried path, its W4105 naming why.
    /// </summary>
    /// <param name="source">How the picture's <c>asvg:svgBlip</c> reaches its part.</param>
    /// <param name="part">The part it resolves to, if any.</param>
    /// <param name="construct">The construct the W4105 names.</param>
    [Theory]
    [InlineData(PictureSource.Dangling, null, "asvg:svgBlip/@r:embed")]
    [InlineData(PictureSource.Linked, null, "asvg:svgBlip/@r:link")]
    [InlineData(PictureSource.Embedded, "xl/media/image9.svg", "asvg:svgBlip")]
    public void An_svg_the_translator_never_sees_draws_the_fallback(PictureSource source, string? part, string construct)
    {
        DrawingFrame frame = SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            SvgSource = source,
            SvgPartName = part,
        };

        Laid laid = Lay(Sheet([Cell("A1")], frame));

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldContain($"construct '{construct}' not carried as written");
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// A construct of the picture's own frame that is not drawn — here an effect on its colours — takes FS-03
    /// §14.1's documented fallback and its W3023: the SVG is still drawn as paths, and the one occurrence is
    /// approximated.
    /// </summary>
    [Fact]
    public void A_frame_construct_is_W3023_and_moves_the_occurrence_to_approximated()
    {
        DrawingFrame coloured = SvgPicture("Coloured", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Constructs = new PictureConstructs(["a:duotone"]),
        };

        Laid laid = Lay(Sheet([Cell("A1")], coloured));

        Frames(laid.Result.Ir.Pages[0]).ShouldHaveSingleItem().OfType<IrFillPathOp>().ShouldHaveSingleItem();
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied).ShouldHaveSingleItem().Message
            .ShouldStartWith("Picture 'Coloured': a:duotone not applied");
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldBeEmpty();
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>An SVG picture turned by no right angle stays paths, each turned about the middle of the frame.</summary>
    [Fact]
    public void An_svg_picture_is_turned_by_any_angle_and_stays_vector()
    {
        DrawingFrame upright = SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0);
        DrawingFrame turned = upright with
        {
            Transform = new PictureTransform(1_800_000, FlipHorizontal: false, FlipVertical: false),
        };

        Laid laid = Lay(Sheet([Cell("A1")], turned));

        // The square fills its frame, so the middle of its corners is the frame's.
        (double X, double Y)[] straight = Corners(Lay(Sheet([Cell("A1")], upright)));
        double middleX = (straight.Min(static at => at.X) + straight.Max(static at => at.X)) / 2.0;
        double middleY = (straight.Min(static at => at.Y) + straight.Max(static at => at.Y)) / 2.0;
        double cos = Math.Sqrt(0.75);
        (double X, double Y)[] found = Corners(laid);
        found.Length.ShouldBe(straight.Length);
        for (int at = 0; at < found.Length; at++)
        {
            (double x, double y) = (straight[at].X - middleX, straight[at].Y - middleY);
            found[at].X.ShouldBe(middleX + (cos * x) - (0.5 * y), 1e-6);
            found[at].Y.ShouldBe(middleY + (0.5 * x) + (cos * y), 1e-6);
        }

        // The page's clip is left. The frame's own cannot turn with the picture.
        Frames(laid.Result.Ir.Pages[0]).ShouldHaveSingleItem().OfType<IrClipRectOp>().ShouldHaveSingleItem();

        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied).ShouldBeEmpty();
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldBeEmpty();

        static (double X, double Y)[] Corners(Laid laid) =>
        [
            .. laid.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().ShouldHaveSingleItem().Path
                .Where(static segment => segment.Args.Length > 0)
                .Select(static segment => (segment.Args[^2], segment.Args[^1])),
        ];
    }

    /// <summary>
    /// What stands out over the view box is cut off by the picture's own clip, and a clip does not turn: such a
    /// picture turned by no right angle is drawn from its PNG blip, and W4105 says why. A quarter turn keeps the clip.
    /// </summary>
    [Theory]
    [InlineData(1_800_000, 1, 0)]
    [InlineData(5_400_000, 0, 1)]
    public void A_turned_svg_picture_that_its_frame_cuts_comes_from_its_fallback(int rotation, int images, int paths)
    {
        DrawingFrame turned = SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Transform = new PictureTransform(rotation, FlipHorizontal: false, FlipVertical: false),
        };

        Dictionary<string, MediaImage> media = Media();
        media[SquarePart] = Svg(SquarePart, SquareSvg.Replace("width=\"10\"", "width=\"15\"", StringComparison.Ordinal));
        Laid laid = Lay(Sheet([Cell("A1")], turned), media);

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().Count().ShouldBe(images);
        laid.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().Count().ShouldBe(paths);
        string[] said = [.. laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).Select(static warning => warning.Message)];
        said.Length.ShouldBe(images);
        said.ShouldAllBe(static message => message.Contains("construct 'a:xfrm/@rot' not carried as written", StringComparison.Ordinal));
    }

    /// <summary>
    /// A line, an outline or an effect of the picture's own frame is drawn round pixels, so the picture is
    /// drawn from its PNG blip, and W4105 says why.
    /// </summary>
    [Fact]
    public void A_framed_svg_picture_draws_its_fallback_with_the_frame()
    {
        DrawingFrame framed = SvgPicture("Framed", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Constructs = new PictureConstructs([])
            {
                Look = new PictureLook(new ShapeGeometry.Preset("ellipse", [])),
            },
        };

        Laid laid = Lay(Sheet([Cell("A1")], framed));

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
        laid.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldContain("construct 'xdr:spPr' not carried as written");
        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied).ShouldBeEmpty();
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// A cropped SVG picture is drawn from its PNG blip, cut to the window, and not from its paths:
    /// paths under a clip would leave what the author cropped away in the document (RE-1887).
    /// </summary>
    [Fact]
    public void A_cropped_svg_picture_draws_the_window_of_its_fallback()
    {
        DrawingFrame cropped = SvgPicture("Cropped", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Crop = new PictureCrop(50_000, 0, 0, 0),
        };

        Laid laid = Lay(Sheet([Cell("A1")], cropped));

        laid.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().ShouldBeEmpty();
        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
        ImageHeader.TryRead(laid.Result.Ir.Images.ShouldHaveSingleItem().Bytes, out ImageHeader header).ShouldBeTrue();
        (header.Width, header.Height).ShouldBe((1, 2));

        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldContain("construct 'a:srcRect' not carried as written");
        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied).ShouldBeEmpty();
        OnlyOccurrence(laid.Report).ShouldBe(Features.F_IMG_Svg);
    }

    /// <summary>
    /// What layer 7 plans nothing for is still graded as an SVG picture: hidden and unprinted
    /// <c>skipped</c>, an anchor stating no rectangle <c>unsupported</c> with W4104 — never under
    /// <c>F-IMG-picture</c>.
    /// </summary>
    [Fact]
    public void What_draws_nothing_is_graded_under_the_svg_id()
    {
        DrawingFrame hidden = SvgPicture("Hidden", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with { Hidden = true };
        DrawingFrame unprinted = SvgPicture("Unprinted", SquarePart, column0: 1, row0: 4, widthPt: 40.0, heightPt: 40.0) with { PrintsWithSheet = false };
        DrawingFrame unplaced = SvgPicture("Unplaced", SquarePart, column0: 1, row0: 7, widthPt: 40.0, heightPt: 40.0) with
        {
            Anchor = new DrawingAnchor(DrawingAnchorKind.OneCell, new DrawingAnchorCell(2, 0, 8, 0), To: null, Position: null, Extent: null),
        };

        Laid laid = Lay(Sheet([Cell("A1")], hidden, unprinted, unplaced));

        laid.Result.Ir.Pages.ShouldAllBe(static page => !page.Ops.Any(static op => op is IrImageOp || op is IrStrokePathOp));
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.Select(static location => location.ObjectId).ShouldBe(["Hidden", "Unprinted"]);
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Unplaced");
        laid.Report.Warnings(ParseWarnings.SvgNotRendered).ShouldHaveSingleItem().Message.ShouldBe("SVG picture 'Unplaced' not rendered.");
        laid.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
    }

    /// <summary>
    /// A value past FS-12 §5's string cap costs the picture its paths and nobody else anything: the PNG
    /// blip is drawn in its place, with the one W4105 that names the limit (FS-01 §2.1.1).
    /// </summary>
    [Fact]
    public void A_path_data_past_the_string_cap_draws_the_fallback()
    {
        string data = "M0 0" + string.Concat(Enumerable.Repeat(" L1 1", (ResourceLimits.Defaults.MaxStringLength / 5) + 1));
        data.Length.ShouldBeGreaterThan(ResourceLimits.Defaults.MaxStringLength);
        string oversize = $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="{data}"/></svg>""";

        Dictionary<string, MediaImage> media = Media();
        media[SquarePart] = Svg(SquarePart, oversize);

        Laid laid = Lay(Sheet([Cell("A1")], SvgPicture("Huge", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0)), media);

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem();
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried).ShouldHaveSingleItem().Message
            .ShouldContain("construct 'limit:string-length'");
        laid.Report.Warnings(ParseWarnings.SvgNotRendered).ShouldBeEmpty();
    }

    /// <summary>
    /// A picture's style sheet is one string however many comments cut it, so its pieces meet the cap
    /// together (FS-12 §4 item 3). A sheet of exactly that length still colours the picture's paths.
    /// </summary>
    /// <param name="over">How many characters past the cap the sheet is.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_style_sheet_in_pieces_past_the_string_cap_draws_the_fallback(int over)
    {
        const string rule = ".c{fill:#00ff00}";
        string css = rule.PadRight(ResourceLimits.Defaults.MaxStringLength + over);
        string pieces = string.Join("<!-- cut -->", css.Chunk(1_000).Select(static piece => new string(piece)));

        Dictionary<string, MediaImage> media = Media();
        media[SquarePart] = Svg(
            SquarePart,
            $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><style>{pieces}</style><rect class="c" width="10" height="10"/></svg>""");

        Laid laid = Lay(Sheet([Cell("A1")], SvgPicture("Styled", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0)), media);

        laid.Result.Ir.Pages[0].Ops.OfType<IrImageOp>().Count().ShouldBe(over);
        laid.Report.Warnings(ParseWarnings.SvgConstructNotCarried)
            .Count(static warning => warning.Message.Contains("construct 'limit:string-length'", StringComparison.Ordinal))
            .ShouldBe(over);
    }

    /// <summary>
    /// A host that holds an SVG payload and composed no governor is refused loudly: the payload can
    /// only have come from FS-01 §2.1's images module, which runs under one.
    /// </summary>
    [Fact]
    public void An_svg_payload_with_no_governor_is_a_composition_error()
    {
        InvalidOperationException error = Should.Throw<InvalidOperationException>(() =>
            Lay(Sheet([Cell("A1")], SvgPicture("Icon", SquarePart, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0)), withGovernor: false));

        error.Message.ShouldContain(SquarePart);
        error.Message.ShouldContain("ResourceGovernor");
    }

    /// <summary>
    /// FS-09 §5: a diagnose grades an SVG picture with the rows a conversion writes. Over a one-cell
    /// anchor, whose extent the markup states, the translation is the conversion's to the byte.
    /// </summary>
    /// <param name="part">The picture's SVG part.</param>
    [Theory]
    [InlineData(SquarePart)]
    [InlineData(StrokedPart)]
    [InlineData(GradientPart)]
    public void A_diagnose_grades_an_svg_picture_with_the_conversions_rows(string part)
    {
        Sheet sheet = Sheet([Cell("A1")], SvgPicture("Icon", part, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0));

        Laid laid = Lay(sheet);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        DrawingLayer.Classify(sheet, PictureInspection.Create(Media(), theme: null, governor), builder);

        Rows(LayoutReport.Seal(builder)).ShouldBe(Rows(laid.Report));
    }

    /// <summary>
    /// The box a diagnose translates an SVG picture into is FS-09 §5's, the one a shape is graded in:
    /// a one-cell anchor's own <c>xdr:ext</c>, whatever its <c>a:xfrm</c> says; a two-cell picture's
    /// <c>a:xfrm/a:ext</c>; and none — the one-point square — for a picture that states no extent, or
    /// states one with no area.
    /// </summary>
    [Fact]
    public void A_diagnose_translates_in_the_box_the_markup_states()
    {
        DrawingFrame oneCell = SvgPicture("A", SquarePart, column0: 0, row0: 0, widthPt: 112.5, heightPt: 40.0);
        ShapeFramePainter.StatedBox(oneCell with { Transform = Authored(10.0, 10.0) })
            .ShouldBe(new IrRect(0.0, 0.0, 112.5, 40.0));

        DrawingFrame twoCell = TwoCellSvg("B", SquarePart, fromColumn0: 0, fromRow0: 0, toColumn0: 3, toRow0: 5, authored: (96.0, 75.0));
        ShapeFramePainter.StatedBox(twoCell).ShouldBe(new IrRect(0.0, 0.0, 96.0, 75.0));
        ShapeFramePainter.StatedBox(twoCell with { Transform = null }).ShouldBeNull();
        ShapeFramePainter.StatedBox(twoCell with { Transform = new PictureTransform(0, FlipHorizontal: false, FlipVertical: false) })
            .ShouldBeNull();
        ShapeFramePainter.StatedBox(twoCell with { Transform = Authored(96.0, 0.0) }).ShouldBeNull();

        ShapeFramePainter.UnstatedBox.ShouldBe(new IrRect(0.0, 0.0, 1.0, 1.0));
    }

    /// <summary>The ops of each frame a page draws: each run from a layer-7 <c>save</c> to its <c>restore</c>.</summary>
    /// <remarks>
    /// The page's own body clip opens at op 1 and closes before the watermark, so a frame is a balanced
    /// run whose first op is a <c>save</c> and whose second clips to a block — every op inside the body
    /// clip after the cell layers, which these sheets keep empty but for a text cell.
    /// </remarks>
    private static List<IReadOnlyList<IrOp>> Frames(IrPage page)
    {
        List<IReadOnlyList<IrOp>> frames = [];
        IReadOnlyList<IrOp> ops = page.Ops;

        for (int at = 3; at < ops.Count; at++)
        {
            if (ops[at] is not IrSaveOp || ops[at + 1] is not IrClipRectOp)
            {
                continue;
            }

            // Balanced: the frame's own save, any nested pairs, and its restore.
            int depth = 0;
            int end = at;
            for (; end < ops.Count; end++)
            {
                depth += ops[end] switch { IrSaveOp => 1, IrRestoreOp => -1, _ => 0 };
                if (depth == 0)
                {
                    break;
                }
            }

            List<IrOp> frame = [.. ops.Skip(at).Take(end - at + 1)];
            if (frame.Any(static op => op is IrFillPathOp or IrStrokePathOp or IrImageOp))
            {
                frames.Add(frame);
            }

            at = end;
        }

        return frames;
    }

    /// <summary>A diagnose's report for one sheet: <see cref="DrawingLayer.Classify"/> over the media given.</summary>
    private static CompatibilityReport Classified(Sheet sheet, Dictionary<string, MediaImage> media)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        DrawingLayer.Classify(sheet, PictureInspection.Create(media, theme: null, governor), builder);
        return LayoutReport.Seal(builder);
    }

    /// <summary>The one feature id the report's picture occurrences carry, failing if there are two.</summary>
    private static string OnlyOccurrence(CompatibilityReport report) =>
        report.Features
            .Where(static entry => entry.Id.StartsWith("F-IMG-", StringComparison.Ordinal))
            .Select(static entry => entry.Id)
            .Distinct()
            .ShouldHaveSingleItem();

    private static (double Left, double Top, double Right, double Bottom) Bounds(IReadOnlyList<IrPathSeg> path)
    {
        double[] xs = [.. path.SelectMany(static segment => segment.Args.Where(static (_, index) => index % 2 == 0))];
        double[] ys = [.. path.SelectMany(static segment => segment.Args.Where(static (_, index) => index % 2 == 1))];
        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }

    /// <summary>A report's picture rows as text, every field a reader sees.</summary>
    private static IReadOnlyList<string> Rows(CompatibilityReport report) =>
    [
        .. report.Features
            .Where(static entry => entry.Id.StartsWith("F-IMG-", StringComparison.Ordinal))
            .Select(static entry => $"{entry.Id} {entry.Status} x{entry.Count} [{string.Join("; ", entry.Locations)}] :: {entry.Detail}"),
        .. report.Warnings
            .Where(static warning => warning.Code is "W4104" or "W4105" or "W3023")
            .Select(static warning => $"{warning.Code} {warning.Severity} [{warning.Location}] :: {warning.Message}"),
    ];

    /// <summary>
    /// A blip effect is drawn on an SVG picture's fallback raster, whose samples the rules are about, and
    /// named where the picture is drawn as paths, which no measurement covers.
    /// </summary>
    /// <param name="part">The SVG part.</param>
    /// <param name="named">Whether W3023 names the effect.</param>
    [Theory]
    [InlineData(SquarePart, true)]
    [InlineData(GradientPart, false)]
    public void A_blip_effect_is_drawn_on_the_fallback_and_named_on_the_paths(string part, bool named)
    {
        DrawingFrame frame = SvgPicture("Icon", part, column0: 1, row0: 1, widthPt: 40.0, heightPt: 40.0) with
        {
            Constructs = new PictureConstructs([], new PictureRecolour(Greyscale: true)),
        };

        Laid laid = Lay(Sheet([Cell("A1")], frame));

        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied)
            .Select(static warning => warning.Message.Contains("a:grayscl", StringComparison.Ordinal))
            .ShouldBe(named ? [true] : []);
        laid.Result.Ir.Images.Count.ShouldBe(named ? 0 : 1);
        laid.Report.Feature(Features.F_IMG_Svg, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// The media table these tests draw from: a PNG fallback every picture names, and the three SVGs
    /// — never <c>xl/media/image9.svg</c>, the part an unadmitted <c>asvg:svgBlip</c> names.
    /// </summary>
    private static Dictionary<string, MediaImage> Media()
    {
        var media = new Dictionary<string, MediaImage>(PictureFramePainterTests.Media(PngPart), StringComparer.OrdinalIgnoreCase)
        {
            [SquarePart] = Svg(SquarePart, SquareSvg),
            [StrokedPart] = Svg(StrokedPart, StrokedSvg),
            [GradientPart] = Svg(GradientPart, GradientSvg),
        };

        return media;
    }

    /// <summary>
    /// <see cref="Media()"/> with the square's part holding a stroke in a 2 : 1 viewBox instead, which
    /// every frame not twice as wide as tall draws at two widths.
    /// </summary>
    private static Dictionary<string, MediaImage> StrokedMedia()
    {
        Dictionary<string, MediaImage> media = Media();
        media[SquarePart] = Svg(
            SquarePart,
            """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 5"><rect x="1" y="1" width="8" height="3" fill="none" stroke="#0000FF" stroke-miterlimit="10"/></svg>""");

        return media;
    }

    private static MediaImage Svg(string part, string text) =>
        new(part, MediaParts.SvgCodec, Encoding.UTF8.GetBytes(text), Width: 0, Height: 0, HasAlpha: false);

    private static Cell Cell(string a1) => TestSheets.Text(a1, "x");

    /// <summary>One sheet at the stated grid, with the cells and pictures given.</summary>
    private static Sheet Sheet(IReadOnlyList<Cell> cells, params DrawingFrame[] frames) =>
        TestSheets.Of([.. cells.Select(static cell => TestSheets.PlainRow(cell.Ref.Row1, cell))]) with
        {
            Format = new SheetFormat(20.0, CustomHeight: true, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
            Columns = [new ColumnSpan(1, 40, ColumnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            Drawings = frames,
        };

    private static DrawingFrame SvgPicture(string name, string svgPart, int column0, int row0, double widthPt, double heightPt) =>
        Picture(name, svgPart, new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            new DrawingAnchorCell(Col1: column0 + 1, ColOffsetEmu: 0, Row1: row0 + 1, RowOffsetEmu: 0),
            To: null,
            Position: null,
            new EmuVector(Emu(widthPt), Emu(heightPt))));

    /// <summary>
    /// A two-cell SVG picture, with the extent its own <c>a:xfrm</c> states when one is given — pt —
    /// and no <c>a:xfrm</c> at all when none is.
    /// </summary>
    private static DrawingFrame TwoCellSvg(
        string name,
        string svgPart,
        int fromColumn0,
        int fromRow0,
        int toColumn0,
        int toRow0,
        (double Width, double Height)? authored = null) =>
        Picture(name, svgPart, new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(Col1: fromColumn0 + 1, ColOffsetEmu: 0, Row1: fromRow0 + 1, RowOffsetEmu: 0),
            new DrawingAnchorCell(Col1: toColumn0 + 1, ColOffsetEmu: 0, Row1: toRow0 + 1, RowOffsetEmu: 0),
            Position: null,
            Extent: null)) with
        {
            Transform = authored is { } extent ? Authored(extent.Width, extent.Height) : null,
        };

    /// <summary>A picture's own <c>a:xfrm</c> stating no turn and the extent given, pt.</summary>
    private static PictureTransform Authored(double widthPt, double heightPt) =>
        new(0, FlipHorizontal: false, FlipVertical: false, new EmuVector(Emu(widthPt), Emu(heightPt)));

    /// <summary>An SVG picture in the shape the reader puts one on the model: the PNG and the SVG, both resolved.</summary>
    private static DrawingFrame Picture(string name, string svgPart, DrawingAnchor anchor) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        anchor,
        name,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: PngPart,
        PictureSource.Embedded,
        Content: null,
        PrintsWithSheet: true,
        SvgSource: PictureSource.Embedded,
        SvgPartName: svgPart);

    private static long Emu(double points) => (long)Math.Round(points * AnchorGeometry.EmuPerPoint);

    private static LayoutInputs Inputs(TextStage text, ResourceGovernor? governor) => new(
        TestSheets.Styles([TestSheets.Xf()]),
        LayoutEngineRun.NormalFace,
        LayoutEngineRun.NormalSizePt,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        LayoutEngineRun.EngineVersion,
        new string('0', 64),
        Governor: governor);

    private static SheetPages Paginate(Sheet sheet, ReportBuilder builder)
    {
        using var text = TextStage.Create(builder);
        using var autoHeight = new AutoHeightCells(Inputs(text, governor: null), LayoutEngineRun.Options.Culture, DateSystem.Date1900, builder);

        return SheetPaginator.Paginate(
            sheet,
            [],
            TestSheets.Styles([TestSheets.Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            builder,
            PageBudget.For(ResourceLimits.Defaults),
            GridBudget.For(ResourceLimits.Defaults),
            autoHeight);
    }

    /// <summary>Lays one synthetic sheet out through the real engine, over <see cref="Media()"/> or the table given.</summary>
    private static Laid Lay(Sheet sheet, Dictionary<string, MediaImage>? media = null, bool withGovernor = true)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None)
        {
            Media = media ?? Media(),
        };

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(Inputs(text, withGovernor ? governor : null))
            .Layout(model, LayoutEngineRun.Options, builder);

        return new Laid(result, LayoutReport.Seal(builder));
    }

    /// <summary>The rectangle to a ten-thousandth of a point: offsets are sums of printed rows and columns.</summary>
    private static IrRect Rounded(IrRect rect) =>
        new(Math.Round(rect.X, 4), Math.Round(rect.Y, 4), Math.Round(rect.W, 4), Math.Round(rect.H, 4));

    private sealed record Laid(LayoutResult Result, CompatibilityReport Report);

    /// <summary>Compares two bounds to a tolerance, for a path the translator flattened in binary floating point.</summary>
    private sealed class BoundsComparer(double tolerance) : IEqualityComparer<(double, double, double, double)>
    {
        public bool Equals((double, double, double, double) x, (double, double, double, double) y) =>
            Math.Abs(x.Item1 - y.Item1) <= tolerance
            && Math.Abs(x.Item2 - y.Item2) <= tolerance
            && Math.Abs(x.Item3 - y.Item3) <= tolerance
            && Math.Abs(x.Item4 - y.Item4) <= tolerance;

        public int GetHashCode((double, double, double, double) obj) => 0;
    }
}
