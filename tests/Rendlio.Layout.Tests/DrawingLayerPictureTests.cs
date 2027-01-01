using System.IO.Compression;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.1's picture arm inside §12's layer 7, through the real <see cref="LayoutEngine"/> over a
/// media table that admits the pictures' bytes: where an <c>image</c> op lands, what clips it, which
/// pages carry it, which <c>images[]</c> entry it names, and what the report says once.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the media table is supplied here.</b> Every LAY golden is laid out from a parse, and a
/// parse admits no media — FS-01 §2.1's images module runs at MODEL, inside <c>Rendlio.Engine</c> — so
/// over the committed fixtures this assembly sees every picture graded and none drawn. The table is
/// the one input the arm reads that the frame does not carry, so the sheets here are synthetic and
/// the table is built beside them; <see cref="The_layer_draws_IMG_anchored_pictures_as_its_golden_records"/>
/// closes the loop over the committed workbook with the table filled from its own parts.
/// </para>
/// <para>
/// <b>The grid is stated, not measured</b>: every column 60.36 pt and every row 19.92 pt, on a US Letter
/// portrait page with §5.4's default margins, so the body is <c>x ∈ [50.4, 561.6]</c>,
/// <c>y ∈ [54, 738]</c> — 684 pt, thirty-four rows a page — and every number below is arithmetic.
/// </para>
/// </remarks>
public sealed class DrawingLayerPictureTests
{
    /// <summary>A stated default height of 20 pt on paper.</summary>
    private const double RowPt = 19.92;

    private const double ColumnPt = OnPaper.TenCharsPt;

    private const double ColumnWidthChars = 10.7109375;

    private const double BodyLeftPt = 50.4;

    private const double BodyTopPt = 54.0;

    private const string PngPart = "xl/media/image1.png";

    private const string JpegPart = "xl/media/image2.jpeg";

    private const string UnusedPart = "xl/media/image3.png";

    /// <summary>
    /// Each of §14's three anchor kinds is drawn at its <c>frameRect</c> mapped onto the page, inside
    /// a clip that is the page's content block — and two pictures of one part are two ops over one
    /// <c>images[]</c> entry.
    /// </summary>
    [Fact]
    public void Each_anchor_kind_is_drawn_at_its_rectangle_and_one_part_is_one_entry()
    {
        Laid laid = Lay(Sheet(
            [Cell("A1")],
            OneCell("One", PngPart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0),
            TwoCell("Two", JpegPart, fromColumn0: 4, fromRow0: 1, toColumn0: 6, toRow0: 3),
            Absolute("Abs", PngPart, xPt: 0.0, yPt: 100.0, widthPt: 112.5, heightPt: 40.0)));

        laid.Result.Ir.Pages.Count.ShouldBe(1);

        // The printed rectangle is A1:G8 — the cell and the three frames' cells, the second of which ends where
        // column G begins and the last half a point into row 8 — and every frame is clipped to it.
        IrRect block = Rounded(new IrRect(BodyLeftPt, BodyTopPt, 7 * ColumnPt, 8 * RowPt));

        Drawn(laid, page: 0).ShouldBe(
        [
            (block, new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt + RowPt, 112.5, 40.0)))),
            (block, new IrImageOp(1, Rounded(new IrRect(BodyLeftPt + (4 * ColumnPt), BodyTopPt + RowPt, 2 * ColumnPt, 2 * RowPt)))),
            (block, new IrImageOp(0, new IrRect(BodyLeftPt, BodyTopPt + 100.0, 112.5, 40.0))),
        ]);

        laid.Result.Ir.Images.Select(static image => image.Codec).ShouldBe(["png", "jpeg"]);
        IrValidator.Validate(laid.Result.Ir).Errors.ShouldBeEmpty();

        // Three faithful pictures, graded once each.
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(3);
    }

    /// <summary>
    /// <c>images[]</c> is the document's and not a sheet's: a part two sheets draw is one entry that
    /// both sheets' ops name, and the ids keep counting across the sheet boundary in page order.
    /// </summary>
    /// <remarks>
    /// The second sheet draws a part the first never did <em>before</em> the shared one, so a table
    /// started afresh for each sheet would number its JPEG 0 and its PNG 1 — two entries claiming
    /// id 0, which FS-08 §7's validator refuses — rather than naming the PNG the first sheet already
    /// put at 0.
    /// </remarks>
    [Fact]
    public void A_part_two_sheets_draw_is_one_entry_and_the_ids_run_on_across_sheets()
    {
        Sheet first = Sheet(
            [Cell("A1")],
            OneCell("Logo", PngPart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0));

        Sheet second = Sheet(
            [Cell("A1")],
            OneCell("Photo", JpegPart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0),
            OneCell("Logo again", PngPart, column0: 1, row0: 4, widthPt: 112.5, heightPt: 40.0)) with
        {
            Index = 1,
            SheetId = 2,
            Name = "Sheet2",
        };

        Laid laid = Lay([first, second]);

        laid.Result.Ir.Pages.Count.ShouldBe(2);
        Drawn(laid, page: 0).Select(static drawn => drawn.Op.ImageId).ShouldBe([0]);
        Drawn(laid, page: 1).Select(static drawn => drawn.Op.ImageId).ShouldBe([1, 0]);

        laid.Result.Ir.Images.Select(static image => (image.Id, image.Codec)).ShouldBe([(0, "png"), (1, "jpeg")]);
        IrValidator.Validate(laid.Result.Ir).Errors.ShouldBeEmpty();

        // Three pictures, each graded once and at its own sheet.
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.Select(static location => $"{location.Sheet}!{location.ObjectId}")
            .ShouldBe(["Sheet1!Logo", "Sheet2!Photo", "Sheet2!Logo again"]);
    }

    /// <summary>
    /// A picture cut by a page break is drawn whole on both pages — the same rectangle relative to
    /// the sheet, mapped through each page's own origin — and each page's clip shows its own part;
    /// the report counts it once, and FS-19 §10.1's W4212 records the one frame the break cuts.
    /// </summary>
    [Fact]
    public void A_picture_cut_by_a_page_break_is_drawn_whole_on_each_page_and_graded_once()
    {
        // Rows 1–34 fill page 1; the picture spans rows 33–36, so the break after row 34 cuts it in half.
        Laid laid = Lay(Sheet(
            [Cell("A1"), Cell("A40")],
            TwoCell("Split", PngPart, fromColumn0: 1, fromRow0: 32, toColumn0: 3, toRow0: 36)));

        laid.Result.Ir.Pages.Count.ShouldBe(2);

        // The frame stops where column D and row 37 begin, and they count as well (§4.2(e)), so the
        // printed rectangle is A1:D40 — four columns.
        (IrRect Clip, IrImageOp Op) first = Drawn(laid, page: 0).ShouldHaveSingleItem();
        (IrRect Clip, IrImageOp Op) second = Drawn(laid, page: 1).ShouldHaveSingleItem();

        first.Op.ShouldBe(new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt + (32 * RowPt), 2 * ColumnPt, 4 * RowPt))));
        first.Clip.ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 34 * RowPt)));

        // Page 2's slice starts with row 35, so the frame's two first rows land above the body.
        second.Op.ShouldBe(new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt - (2 * RowPt), 2 * ColumnPt, 4 * RowPt))));
        second.Clip.ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 6 * RowPt)));

        laid.Result.Ir.Images.ShouldHaveSingleItem();
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(ShapeWarnings.FrameCutByPageBreak).ShouldHaveSingleItem().Message.ShouldEndWith("; frames: 1");
    }

    /// <summary>
    /// A picture in §6.1's repeated title rows is drawn in the band on every page that repeats it,
    /// clipped to the band — FS-19 §10.1's measured title-band row, which layer 7 applies to every
    /// frame kind — and W4213 says so once.
    /// </summary>
    [Fact]
    public void A_picture_in_the_repeated_title_rows_is_drawn_in_the_band_on_every_page()
    {
        Laid laid = Lay(
            Sheet(
                [Cell("A1"), Cell("A60")],
                OneCell("Logo", PngPart, column0: 1, row0: 0, widthPt: 112.5, heightPt: 40.0)),
            TitleRows(1, 2));

        laid.Result.Ir.Pages.Count.ShouldBe(2);

        var logo = new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt, 112.5, 40.0)));

        // Page 1 shows rows 1–34 in its body, the band's rows among them. The printed rectangle is
        // A1:C60, three columns wide: the picture states its own 112.5 pt and ends inside column C.
        Drawn(laid, page: 0).ShouldBe([(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 3 * ColumnPt, 34 * RowPt)), logo)]);

        // Page 2 repeats rows 1–2 above its body, and the picture is drawn there, cut to the band.
        Drawn(laid, page: 1).ShouldBe([(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 3 * ColumnPt, 2 * RowPt)), logo)]);

        laid.Report.Warnings(ShapeWarnings.FrameOverTitleBand).ShouldHaveSingleItem().Location.ShouldNotBeNull().ObjectId.ShouldBe("Logo");
        laid.Report.Warnings(ShapeWarnings.FrameCutByPageBreak).ShouldBeEmpty();
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary>
    /// A cropped picture cut by a page break is drawn whole on both pages, each time under that page's
    /// own clip: one payload of the window's pixels over the frame's rectangle, mapped through each
    /// page's origin exactly as an uncropped picture's is.
    /// </summary>
    [Fact]
    public void A_cropped_picture_cut_by_a_page_break_is_drawn_whole_on_each_page()
    {
        // B33:C36 again (sheet y 637.44 to 717.12, cut at 677.28), cropped to the left half of its two columns.
        DrawingFrame split = TwoCell("Split", PngPart, fromColumn0: 1, fromRow0: 32, toColumn0: 3, toRow0: 36) with
        {
            Crop = new PictureCrop(0, 0, 50_000, 0),
        };

        Laid laid = Lay(Sheet([Cell("A1"), Cell("A40")], split));

        laid.Result.Ir.Pages.Count.ShouldBe(2);

        (IrRect clip, IrImageOp op) = Drawn(laid, page: 0).ShouldHaveSingleItem();
        clip.ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 34 * RowPt)));
        op.ShouldBe(new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt + (32 * RowPt), 2 * ColumnPt, 4 * RowPt))));

        // Page 2's slice starts at sheet y 677.28: the rectangle moves up by it and does not shrink.
        (clip, op) = Drawn(laid, page: 1).ShouldHaveSingleItem();
        clip.ShouldBe(Rounded(new IrRect(BodyLeftPt, BodyTopPt, 4 * ColumnPt, 6 * RowPt)));
        op.ShouldBe(new IrImageOp(0, Rounded(new IrRect(BodyLeftPt + ColumnPt, BodyTopPt - (2 * RowPt), 2 * ColumnPt, 4 * RowPt))));

        // One payload for the two pages, and only the half that shows.
        IrImage payload = laid.Result.Ir.Images.ShouldHaveSingleItem();
        ImageHeader.TryRead(payload.Bytes, out ImageHeader header).ShouldBeTrue();
        (header.Width, header.Height).ShouldBe((1, 2));

        IrValidator.Validate(laid.Result.Ir).Errors.ShouldBeEmpty();
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        laid.Report.Warnings(LayoutWarnings.PictureConstructNotApplied).ShouldBeEmpty();
    }

    /// <summary>
    /// What draws nothing emits nothing — no op, no <c>save</c>/<c>restore</c>, no <c>images[]</c>
    /// entry — and is graded as what it is: hidden, unprinted and cropped to nothing <c>skipped</c>,
    /// a part the images module did not admit <c>unsupported</c>.
    /// </summary>
    [Fact]
    public void A_picture_that_draws_nothing_emits_nothing_and_is_graded_as_what_it_is()
    {
        DrawingFrame hidden = OneCell("Hidden", PngPart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0) with { Hidden = true };
        DrawingFrame unprinted = OneCell("Unprinted", PngPart, column0: 1, row0: 4, widthPt: 112.5, heightPt: 40.0) with { PrintsWithSheet = false };
        DrawingFrame refused = OneCell("Refused", "xl/media/image9.png", column0: 1, row0: 7, widthPt: 112.5, heightPt: 40.0);
        DrawingFrame windowless = OneCell("Windowless", PngPart, column0: 1, row0: 10, widthPt: 112.5, heightPt: 40.0) with
        {
            Crop = new PictureCrop(60_000, 0, 40_000, 0),
        };

        Laid laid = Lay(Sheet([Cell("A1")], hidden, unprinted, refused, windowless));

        laid.Result.Ir.Pages.ShouldAllBe(page => !page.Ops.Any(op => op is IrImageOp));
        laid.Result.Ir.Images.ShouldBeEmpty();

        // A set: the report orders an entry's locations by their cell, and B11 sorts before B2.
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.Select(static location => location.ObjectId).ShouldBe(["Hidden", "Unprinted", "Windowless"], ignoreOrder: true);
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Refused");
        laid.Report.Feature(Features.F_IMG_Picture, FeatureStatus.Rendered).ShouldBeNull();
    }

    /// <summary>
    /// An id is a picture a page drew, not a picture a sheet planned: a picture whose rectangle no
    /// printed page reaches names no entry, so <c>images[]</c> holds only what an op names.
    /// </summary>
    [Fact]
    public void A_part_no_page_draws_puts_no_entry_in_the_image_table()
    {
        // The print area is A1:D10, so the second picture — at row 30 — is on no page.
        Laid laid = Lay(
            Sheet(
                [Cell("A1"), Cell("A40")],
                OneCell("Printed", JpegPart, column0: 1, row0: 1, widthPt: 112.5, heightPt: 40.0),
                OneCell("Unreached", UnusedPart, column0: 1, row0: 29, widthPt: 112.5, heightPt: 40.0)),
            PrintArea("$A$1:$D$10", new CellRange(new CellRef(1, 1), new CellRef(10, 4))));

        laid.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrImageOp>()
            .ShouldHaveSingleItem().ImageId.ShouldBe(0);
        laid.Result.Ir.Images.ShouldHaveSingleItem().Codec.ShouldBe("jpeg");
    }

    /// <summary>
    /// Over <c>IMG/anchored-pictures</c>' committed workbook, with the media table filled from its own
    /// parts, the layer draws exactly the <c>image</c> ops, clips and <c>images[]</c> the fixture's
    /// golden records — the golden a product conversion wrote, reached here without one.
    /// </summary>
    [Fact]
    public void The_layer_draws_IMG_anchored_pictures_as_its_golden_records()
    {
        const string fixture = "IMG/anchored-pictures";
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        byte[] container = File.ReadAllBytes(LayoutFixtureRun.InputPath(fixture));
        WorkbookModel workbook = parse.Workbook with { Media = MediaOf(container) };

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult result;
        using (var text = TextStage.Create(builder))
        {
            result = new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text))
                .Layout(workbook, LayoutEngineRun.Options, builder);
        }

        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture)));

        result.Ir.Pages.Count.ShouldBe(golden.Pages.Count);
        for (int page = 0; page < golden.Pages.Count; page++)
        {
            Draws(result.Ir, page).ShouldBe(Draws(golden, page), $"page {page + 1}");
        }

        result.Ir.Images.Select(static image => (image.Id, image.Codec, image.Sha256))
            .ShouldBe(golden.Images.Select(static image => (image.Id, image.Codec, image.Sha256)));
    }

    /// <summary>Every <c>image</c> op on one page, with the page clip it is drawn inside.</summary>
    private static List<(IrRect Clip, IrImageOp Op)> Drawn(Laid laid, int page) => Draws(laid.Result.Ir, page);

    /// <summary><see cref="Drawn"/> over a document.</summary>
    private static List<(IrRect Clip, IrImageOp Op)> Draws(DocumentIr document, int page)
    {
        IReadOnlyList<IrOp> ops = document.Pages[page].Ops;
        List<(IrRect Clip, IrImageOp Op)> drawn = [];

        for (int at = 0; at < ops.Count; at++)
        {
            if (ops[at] is not IrImageOp image)
            {
                continue;
            }

            // FS-03 §12 item 7: save, clipRect, the frame's ops, restore — one wrapper per frame, and
            // a picture's one op is all it holds, cropped or not.
            ops[at - 2].ShouldBeOfType<IrSaveOp>();
            ops[at + 1].ShouldBeOfType<IrRestoreOp>();
            drawn.Add((Rounded(ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect), image with { Rect = Rounded(image.Rect) }));
        }

        return drawn;
    }

    /// <summary>The rectangle to a ten-thousandth of a point: offsets are sums of printed rows and columns.</summary>
    private static IrRect Rounded(IrRect rect) =>
        new(Math.Round(rect.X, 4), Math.Round(rect.Y, 4), Math.Round(rect.W, 4), Math.Round(rect.H, 4));

    /// <summary>The media table <c>WorkbookModel.Media</c> would hold for a package: its parts, verbatim.</summary>
    /// <remarks>
    /// FS-01 §2.1 hands a JPEG or a PNG on verbatim, so the payloads are the parts' own bytes; the
    /// dimensions and the alpha flag are the README's, which nothing in the layer reads.
    /// </remarks>
    private static Dictionary<string, MediaImage> MediaOf(byte[] container)
    {
        using var zip = new ZipArchive(new MemoryStream(container), ZipArchiveMode.Read);
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase);

        foreach ((string part, string codec, int edge, bool alpha) in new[]
                 {
                     ("xl/media/image1.png", "png", 2, true),
                     ("xl/media/image2.jpeg", "jpeg", 8, false),
                     ("xl/media/image3.png", "png", 2, false),
                 })
        {
            using Stream entry = zip.GetEntry(part).ShouldNotBeNull(part).Open();
            using var bytes = new MemoryStream();
            entry.CopyTo(bytes);
            media.Add(part, new MediaImage(part, codec, bytes.ToArray(), edge, edge, alpha));
        }

        return media;
    }

    private static Cell Cell(string a1) => TestSheets.Text(a1, "x");

    /// <summary>One sheet at the stated grid, with the cells and pictures given.</summary>
    private static Sheet Sheet(IReadOnlyList<Cell> cells, params DrawingFrame[] frames) =>
        TestSheets.Of([.. cells.Select(static cell => TestSheets.PlainRow(cell.Ref.Row1, cell))]) with
        {
            Format = new SheetFormat(20.0, CustomHeight: true, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
            Columns = [new ColumnSpan(1, 40, ColumnWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            Drawings = frames,
        };

    private static DrawingFrame OneCell(string name, string part, int column0, int row0, double widthPt, double heightPt) =>
        Picture(name, part, new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            new DrawingAnchorCell(Col1: column0 + 1, ColOffsetEmu: 0, Row1: row0 + 1, RowOffsetEmu: 0),
            To: null,
            Position: null,
            new EmuVector(Emu(widthPt), Emu(heightPt))));

    private static DrawingFrame TwoCell(string name, string part, int fromColumn0, int fromRow0, int toColumn0, int toRow0) =>
        Picture(name, part, new DrawingAnchor(
            DrawingAnchorKind.TwoCell,
            new DrawingAnchorCell(Col1: fromColumn0 + 1, ColOffsetEmu: 0, Row1: fromRow0 + 1, RowOffsetEmu: 0),
            new DrawingAnchorCell(Col1: toColumn0 + 1, ColOffsetEmu: 0, Row1: toRow0 + 1, RowOffsetEmu: 0),
            Position: null,
            Extent: null));

    private static DrawingFrame Absolute(string name, string part, double xPt, double yPt, double widthPt, double heightPt) =>
        Picture(name, part, new DrawingAnchor(
            DrawingAnchorKind.Absolute,
            From: null,
            To: null,
            new EmuVector(Emu(xPt), Emu(yPt)),
            new EmuVector(Emu(widthPt), Emu(heightPt))));

    private static DrawingFrame Picture(string name, string part, DrawingAnchor anchor) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        anchor,
        name,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: part,
        PictureSource.Embedded,
        Content: null,
        PrintsWithSheet: true);

    private static long Emu(double points) => (long)Math.Round(points * AnchorGeometry.EmuPerPoint);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Titles</c> over rows of <c>Sheet1</c>.</summary>
    private static DefinedName TitleRows(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        $"Sheet1!${first}:${last}",
        [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn)))]);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle of <c>Sheet1</c>.</summary>
    private static DefinedName PrintArea(string text, CellRange range) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        "Sheet1!" + text,
        [new NameArea("Sheet1", NameAreaKind.Rectangle, range)]);

    /// <summary>
    /// Lays one synthetic sheet out through the real engine, over a media table admitting the three
    /// parts the pictures here name — and not <c>xl/media/image9.png</c>, the one a refused picture
    /// names.
    /// </summary>
    private static Laid Lay(Sheet sheet, params DefinedName[] names) => Lay([sheet], names);

    /// <summary>Lays synthetic sheets out, in the order given, the way the one-sheet overload does.</summary>
    private static Laid Lay(IReadOnlyList<Sheet> sheets, params DefinedName[] names)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var model = new WorkbookModel(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None)
        {
            Media = PictureFramePainterTests.Media(PngPart, JpegPart, UnusedPart),
        };

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var text = TextStage.Create(builder);
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64),
            Regional: null,
            ChartPainter: null,
            Governor: governor)).Layout(model, LayoutEngineRun.Options, builder);

        return new Laid(result, LayoutReport.Seal(builder));
    }

    private sealed record Laid(LayoutResult Result, CompatibilityReport Report);
}
