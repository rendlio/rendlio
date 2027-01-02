using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 at the cells no committed workbook holds: what wraps, what a turned number that is too long shows, what is
/// owed for a script that a dictionary divides, and what a decoration does to a turned line.
/// </summary>
/// <remarks>
/// Where Excel sets turned and stacked lines is <see cref="TurnedTextFixtureTests"/>'s, over its own print. This class asks
/// the pass itself, because the report and the clip of a single cell are what it is about. No fixture
/// underlines a turned text, so that is held here:
/// <see cref="An_underlined_angled_cell_turns_its_rule_with_the_block_rather_than_across_it"/>.
/// </remarks>
public sealed class RotationCellPassTests
{
    /// <summary>A cell wide enough for several copies of a short string.</summary>
    private const double WidthPt = 60.0;

    /// <summary>Four default rows, so nothing here is clipped for being too tall.</summary>
    private const double HeightPt = 60.0;

    /// <summary>A column far wider than <see cref="ShortWord"/>'s advance.</summary>
    private const double WideColumnPt = 200.0;

    /// <summary>The angle these cells state — <c>@textRotation="45"</c>.</summary>
    private const int Rotation = 45;

    /// <summary>Short enough that <c>fill</c> draws several whole copies of it inside 60 pt.</summary>
    private const string ShortWord = "ab";

    /// <summary>
    /// A Thai run wider than <see cref="WidthPt"/>'s box and, to UAX&#160;#14, a single break-unit.
    /// </summary>
    /// <remarks>
    /// The same six base characters <c>CellContentLayoutTests</c> builds its dictionary-script cells
    /// from — U+0E01, U+0E02, U+0E04, U+0E07, U+0E08, U+0E09, all <c>Lo</c>, so LB1 resolves each to
    /// <c>AL</c> — repeated until the run cannot fit a 60 pt column. Longer changes nothing about the
    /// breaking: Thai offers no interior opportunity at all, so the whole of it is one unit however
    /// far it runs, which is what makes it §8.5 step 2's "single break-unit … placed alone".
    /// </remarks>
    private const string DictionaryRun =
        "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09"
        + "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09";

    /// <summary>The UCD <c>Script</c> value <see cref="LineBreaker.DictionaryScripts"/> answers for Thai.</summary>
    private const string ThaiScript = "Thai";

    /// <summary>
    /// A turned <c>fill</c> cell with nothing beside it draws its string once: in a column with room for several copies,
    /// and in one too narrow for a single one. Excel prints a file that states both like that.
    /// </summary>
    /// <param name="colWidthPt">The width of the column.</param>
    [Theory]
    [InlineData(WidthPt)]
    [InlineData(9.0)]
    public void A_turned_fill_cell_draws_its_string_once(double colWidthPt)
    {
        Laid upright = Lay(TestSheets.Text("A1", ShortWord), Aligned(HorizontalAlignment.Fill));
        upright.Ops.Count.ShouldBeGreaterThan(1, "the same cell upright repeats it");

        Cell[] cells =
        [
            TestSheets.Text("A1", ShortWord),
            Number("A1", 12),
            new(Ref("A1"), new ModelValue.Boolean(true), XfIndex: 0, Formula: null),
        ];
        foreach (int rotation in (int[])[90, 180, Rotation])
        {
            CellFormat format = Xf() with
            {
                Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Fill, TextRotation = rotation },
            };
            foreach (Cell cell in cells)
            {
                CellOps.Paths(Lay(cell, format, colWidthPt: colWidthPt).Content).ShouldHaveSingleItem();
            }
        }
    }

    /// <summary>Every rotation wraps like upright text, by the length its own direction leaves; <c>fill</c> never does.</summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(180)]
    [InlineData(CellAlignment.StackedRotation)]
    public void What_wraps_does_so_at_every_angle(int rotation)
    {
        CellAlignment turned = CellAlignment.Default with { TextRotation = rotation };
        CellContentLayout.WrapApplies(turned).ShouldBeFalse();
        CellContentLayout.WrapApplies(turned with { WrapText = true }).ShouldBeTrue();
        CellContentLayout.WrapApplies(turned with { Horizontal = HorizontalAlignment.Justify }).ShouldBeTrue();
        CellContentLayout.WrapApplies(turned with { Horizontal = HorizontalAlignment.Distributed }).ShouldBeTrue();
        CellContentLayout.WrapApplies(turned with { Vertical = VerticalAlignment.Justify }).ShouldBeTrue();
        CellContentLayout.WrapApplies(turned with { Vertical = VerticalAlignment.Distributed }).ShouldBeTrue();
        CellContentLayout.WrapApplies(turned with { WrapText = true, Horizontal = HorizontalAlignment.Fill }).ShouldBeFalse();
    }

    [Fact]
    public void The_predicates_refuse_a_missing_alignment()
    {
        Should.Throw<ArgumentNullException>(() => CellContentLayout.WrapApplies(null!));
        Should.Throw<ArgumentNullException>(() => CellContentLayout.AngledRotation(null!));
        CellContentLayout.AngledRotation(Stacked(wrapText: true)).ShouldBeNull("a stacked cell has no angle");
    }

    /// <summary>
    /// §8.1 asks the width of an upright cell alone. Read and printed in Excel 16.0.20625 in a column of
    /// three characters: a turned and a stacked value stand there in full, an upright one is <c>##</c>.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    [Theory]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(180)]
    [InlineData(CellAlignment.StackedRotation)]
    public void A_turned_value_too_wide_for_its_column_is_drawn_in_full(int rotation)
    {
        const double ThreeCharactersPt = 19.5;
        CellFormat format = Turned(rotation);
        (ModelValue Value, string Shown)[] cells =
        [
            (new ModelValue.Boolean(true), "TRUE"),
            (new ModelValue.Error(CellError.Div0), "#DIV/0!"),
            (new ModelValue.Number(1234567), "1234567"),
        ];

        foreach ((ModelValue value, string shown) in cells)
        {
            Laid turned = Lay(new Cell(Ref("A1"), value, XfIndex: 0, Formula: null), format, colWidthPt: ThreeCharactersPt);
            Drawn(turned).ShouldBe(Drawn(Lay(TestSheets.Text("A1", shown), format, colWidthPt: ThreeCharactersPt)), shown);
            Entries(turned, Features.F_NUM_HashFill).ShouldBeEmpty(shown);
        }
    }

    [Fact]
    public void A_turned_number_longer_than_its_row_is_hashed_and_a_turned_text_is_not()
    {
        const double LowRowPt = 22;
        CellFormat upwards = Turned(90);

        Laid number = Lay(Number("A1", 1234567), upwards, rowHeightPt: LowRowPt);
        Drawn(number).ShouldBe(Drawn(Lay(TestSheets.Text("A1", "###"), upwards, rowHeightPt: LowRowPt)));
        Entries(number, Features.F_NUM_HashFill).ShouldBeEmpty("Excel hashes it too");

        Drawn(Lay(TestSheets.Text("A1", "1234567"), upwards, rowHeightPt: LowRowPt))
            .ShouldBe(Drawn(Lay(TestSheets.Text("A1", "1234567"), upwards)));
    }

    // What a cell draws, wherever it stands: the letters, or of outlines how many points each has.
    private static string Drawn(Laid laid) =>
        laid.Content.Ops.OfType<IrFillPathOp>().Any()
            ? string.Join(' ', laid.Content.Ops.OfType<IrFillPathOp>().Select(static path => path.Path.Count))
            : string.Concat(laid.Ops.Select(static op => op.Unicode));

    private static CellFormat Turned(int rotation) =>
        Xf() with { Alignment = CellAlignment.Default with { TextRotation = rotation } };

    [Fact]
    public void A_stacked_cell_that_wraps_goes_on_in_the_next_column()
    {
        // Four letters have room in the row, so twelve take three columns: one op for each letter, one below the other.
        Laid stacked = Lay(TestSheets.Text("A1", "abcdefghijkl"), Xf() with { Alignment = Stacked(wrapText: true) });

        stacked.Ops.Count.ShouldBe(12);
        stacked.Ops.GroupBy(static op => Math.Round(op.XPt + (Advance(op) / 2.0), 6))
            .OrderBy(static column => column.Key)
            .Select(static column => string.Concat(column.OrderBy(static op => op.YBaselinePt).Select(static op => op.Unicode)))
            .ShouldBe(["abcd", "efgh", "ijkl"]);
        stacked.Content.LineCount.ShouldBe(4, "the letters of the longest column");

        // It is divided, so it earns the entry of a wrapped cell beside its own, and none of a turned one.
        Entries(stacked, Features.F_LAY_Wrap).ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        Entries(stacked, Features.F_LAY_Stacked).ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
        Entries(stacked, Features.F_LAY_Rotation).ShouldBeEmpty();

        // Without wrapping they are one column, which the row cuts.
        Laid column = Lay(TestSheets.Text("A1", "abcdefghijkl"), Xf() with { Alignment = Stacked(wrapText: false) });
        column.Ops.Select(static op => Math.Round(op.XPt + (Advance(op) / 2.0), 6)).Distinct().ShouldHaveSingleItem();
        column.Content.Clip.ShouldNotBeNull();
        Entries(column, Features.F_LAY_Wrap).ShouldBeEmpty();
    }

    /// <summary>
    /// FS-06 §12's entry: turned and stacked text is divided too, and in a script that Excel divides by a dictionary the lines
    /// may end elsewhere. Without wrapping nothing is divided and nothing is owed.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(Rotation)]
    [InlineData(CellAlignment.StackedRotation)]
    public void Text_that_a_dictionary_divides_is_reported_at_every_angle(int rotation)
    {
        LineBreaker.DictionaryScripts(DictionaryRun).ShouldBe([ThaiScript]);
        CellAlignment alignment = CellAlignment.Default with { TextRotation = rotation };

        Laid wrapped = Lay(TestSheets.Text("A1", DictionaryRun), Xf() with { Alignment = alignment with { WrapText = true } });
        Entries(wrapped, Features.F_TXT_Linebreak).ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);

        Laid undivided = Lay(TestSheets.Text("A1", DictionaryRun), Xf() with { Alignment = alignment });
        Entries(undivided, Features.F_TXT_Linebreak).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(45)]
    [InlineData(135)]
    [InlineData(90)]
    [InlineData(180)]
    public void An_accounting_line_under_a_turned_text_is_as_long_as_the_text(int rotation)
    {
        // Upright it goes from margin to margin. Turned, Excel draws it under the text alone, and so does
        // this pass: there is nothing to report.
        CellAlignment alignment = CellAlignment.Default with { TextRotation = rotation };
        Laid laid = Lay(TestSheets.Text("A1", ShortWord), Xf() with { Alignment = alignment }, FontRecord.Default with { Underline = UnderlineKind.SingleAccounting }, colWidthPt: WideColumnPt);

        IReadOnlyList<IrFillPathOp> paths = CellOps.Paths(laid.Content);
        paths.Count.ShouldBe(2, "the letters and the line");
        IrRect rule = CellOps.Bounds(paths[1].Path);
        double.Hypot(rule.W, rule.H).ShouldBe(Advance(Upright()), 1.5);
        Entries(laid, Features.F_TXT_Underline).ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);

        static IrTextOp Upright() => CellOps.Text(Lay(TestSheets.Text("A1", ShortWord), Xf(), colWidthPt: WideColumnPt).Content).ShouldHaveSingleItem();
    }

    /// <summary>
    /// Excel moves a turned text from the right edge of its column to make room for an accounting underline, upwards and
    /// downwards alike; at the left edge the text stands as it does without the line.
    /// </summary>
    /// <param name="rotation">The cell's <c>@textRotation</c>.</param>
    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(45)]
    [InlineData(135)]
    public void An_accounting_underline_has_its_room_beside_a_turned_text(int rotation)
    {
        double roomPt = 18 * PrintedGrid.PrinterPixelPt * Math.Sin(Math.PI * (rotation % 90 == 0 ? 90 : 45) / 180.0);

        Moved(HorizontalAlignment.Right).ShouldBe(roomPt, 1e-6);
        Moved(HorizontalAlignment.Left).ShouldBe(0.0, 1e-6);

        double Moved(HorizontalAlignment horizontal) => At(horizontal, UnderlineKind.None) - At(horizontal, UnderlineKind.SingleAccounting);

        double At(HorizontalAlignment horizontal, UnderlineKind underline)
        {
            CellAlignment alignment = CellAlignment.Default with { TextRotation = rotation, Horizontal = horizontal };
            Laid laid = Lay(
                TestSheets.Text("A1", ShortWord), Xf() with { Alignment = alignment },
                FontRecord.Default with { Underline = underline }, colWidthPt: WideColumnPt);
            return CellOps.Bounds([CellOps.Paths(laid.Content)[0]]).X;
        }
    }

    /// <summary>An upright cell has one accounting underline; of turned text every line has one, as long as the line.</summary>
    [Fact]
    public void Every_line_of_turned_text_has_its_own_accounting_underline()
    {
        IReadOnlyList<IrFillPathOp> paths = Lines(UnderlineKind.SingleAccounting);

        paths.Count.ShouldBe(4, "two lines of text, and the line of each");
        IrRect[] boxes = [.. paths.Select(static path => CellOps.Bounds([path]))];
        boxes[1].H.ShouldBe(boxes[0].H, 2.0, "as long as the shorter one");
        boxes[3].H.ShouldBe(boxes[2].H, 2.0, "as long as the longer one");
        boxes[3].H.ShouldBeGreaterThan(boxes[1].H + 2.0);

        // And the lines of the text stand further apart by its room.
        IrRect[] plain = [.. Lines(UnderlineKind.None).Select(static path => CellOps.Bounds([path]))];
        (boxes[2].X - boxes[0].X).ShouldBe(plain[1].X - plain[0].X + (18 * PrintedGrid.PrinterPixelPt), 1e-6);

        static IReadOnlyList<IrFillPathOp> Lines(UnderlineKind underline)
        {
            CellFormat turned = Xf() with { Alignment = CellAlignment.Default with { TextRotation = 90, WrapText = true } };
            FontRecord font = FontRecord.Default with { Underline = underline };
            return CellOps.Paths(Lay(TestSheets.Text("A1", "ab\nabab"), turned, font, colWidthPt: WideColumnPt).Content);
        }
    }

    /// <summary>Excel draws no accounting underline below stacked text, but leaves its room below every letter.</summary>
    [Fact]
    public void Stacked_text_has_the_room_of_an_accounting_underline_and_not_the_line()
    {
        FontRecord underlined = FontRecord.Default with { Underline = UnderlineKind.SingleAccounting };

        (Pitch(underlined) - Pitch(FontRecord.Default)).ShouldBe(18 * PrintedGrid.PrinterPixelPt, 1e-6);

        static double Pitch(FontRecord font)
        {
            CellContent content = Lay(TestSheets.Text("A1", ShortWord), Xf() with { Alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation } }, font, colWidthPt: WideColumnPt).Content;
            content.Ops.OfType<IrFillRectOp>().ShouldBeEmpty();
            IrTextOp[] letters = [.. content.Ops.OfType<IrTextOp>()];
            letters.Length.ShouldBe(ShortWord.Length);
            return letters[1].YBaselinePt - letters[0].YBaselinePt;
        }
    }

    /// <summary>
    /// The room is kept below the last letter of a column too, and beside each column: "Total" in Arial 10 at the foot of its
    /// cell ends 18 pixels higher than without the underline, and the columns of "Total sum" in Calibri 14 are 174 pixels apart
    /// and not 150.
    /// </summary>
    [Fact]
    public void Stacked_letters_keep_the_room_of_an_accounting_underline_below_the_last_one_and_beside_their_column()
    {
        (Last(UnderlineKind.None) - Last(UnderlineKind.SingleAccounting)).ShouldBe(18.0, 1.0);
        Apart(UnderlineKind.None).ShouldBe(150.4, 1.5);
        Apart(UnderlineKind.SingleAccounting).ShouldBe(174.1, 1.5);

        static double Last(UnderlineKind underline) => Letters("Total", "Arial", 10, underline, wraps: false)[^1].YBaselinePt / PrintedGrid.PrinterPixelPt;

        // From the "T" in the first column to the "m" in the last.
        static double Apart(UnderlineKind underline)
        {
            double[] axes = [.. Letters("Total sum", "Calibri", 14, underline, wraps: true).Select(static op => op.XPt + (Advance(op) / 2.0))];
            int columns = 1 + axes.Zip(axes.Skip(1)).Count(static pair => pair.Second - pair.First > 1.0);
            return (axes[^1] - axes[0]) / (columns - 1) / PrintedGrid.PrinterPixelPt;
        }

        static IReadOnlyList<IrTextOp> Letters(string text, string font, double sizePt, UnderlineKind underline, bool wraps) => CellOps.Text(Lay(
            TestSheets.Text("A1", text),
            Xf() with { Alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation, WrapText = wraps } },
            FontRecord.Default with { Name = font, SizePt = sizePt, Scheme = null, Underline = underline },
            rowHeightPt: 100.0,
            colWidthPt: 423 * PrintedGrid.PrinterPixelPt).Content);
    }

    [Fact]
    public void An_underlined_angled_cell_turns_its_rule_with_the_block_rather_than_across_it()
    {
        // As Excel does (measured).
        //
        // FS-06 §8 states the rule in the SEGMENT's own axis-aligned coordinates, and
        // §8.6 step 3 is exactly the map from those coordinates to the page — so the rect goes
        // through the same transform as the glyphs it belongs to, and arrives as a fourth
        // `fillPath`. The rejected alternatives are an axis-aligned bar across turned glyphs and no
        // rule at all; both are discriminated below.
        Laid angled = Lay(TestSheets.Text("A1", ShortWord), Rotated(HorizontalAlignment.General), Underlined);

        // `Paths` is total over the cell's ops, so this is also the claim that NO `fillRect`
        // survived the turn — the axis-aligned reading would leave one here untouched. Two ops for
        // one underlined line: the run, then its rule.
        IReadOnlyList<IrFillPathOp> paths = CellOps.Paths(angled.Content);
        paths.Count.ShouldBe(2);

        // Last, which is FS-06 §8's "after the corresponding TextRun" surviving step 5 — paint order
        // is the whole of what makes a rule visible over the glyphs it crosses.
        IrFillPathOp rule = paths[^1];
        rule.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);
        rule.FillRule.ShouldBe(IrFillRule.Nonzero);

        // The upright twin, which carries every number this compares against: same text, same font,
        // same box, angle taken off. Writing the rect's own thickness here instead would make the
        // assertion a statement about Calibri's `post` table rather than about the turn.
        Laid upright = Lay(TestSheets.Text("A1", ShortWord), Aligned(HorizontalAlignment.General), Underlined);
        IrFillRectOp bar = upright.Content.Ops.OfType<IrFillRectOp>().ToList().ShouldHaveSingleItem();

        // It turned: at 45° a rect `wRun` wide and `t` thin becomes a parallelogram whose own box is
        // far taller than `t` and narrower than `wRun`. Both directions matter — a rule left
        // axis-aligned is red on the first, and one collapsed to a line is red on the second.
        IrRect turned = CellOps.Bounds(rule.Path);
        turned.H.ShouldBeGreaterThan(bar.Rect.H + LayoutConstants.Eps);
        turned.W.ShouldBeLessThan(bar.Rect.W - LayoutConstants.Eps);

        // Same ink, in the same colour as the glyphs it underlines — the rect's own `rgba` carried
        // through, not the fill rule's default or the text op's re-derived.
        rule.Rgba.ShouldBe(bar.Rgba);
        paths[0].Rgba.ShouldBe(bar.Rgba);

        // And nothing is reported for it. Under this reading the same rectangle is drawn in the same
        // place relative to the same glyphs, so nothing is approximated; §16 has no row for it and
        // one may not be invented. The cell's own entry is the flattening's, unchanged by the rule.
        Entries(angled, Features.F_LAY_Rotation)
            .ShouldHaveSingleItem()
            .Status.ShouldBe(FeatureStatus.Rendered);
        Entries(angled, Features.F_TXT_Underline)
            .ShouldHaveSingleItem()
            .Status.ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>Every entry one feature id carries in a sealed report, at any status.</summary>
    private static IReadOnlyList<FeatureEntry> Entries(Laid laid, string id) =>
    [
        .. laid.Report.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)),
    ];

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>An alignment stating the stacked 255, and nothing else but the wrap under test.</summary>
    private static CellAlignment Stacked(bool wrapText) =>
        CellAlignment.Default with { WrapText = wrapText, TextRotation = CellAlignment.StackedRotation };

    /// <summary>An <c>xf</c> stating <see cref="Rotation"/> and one of §8.2's rows.</summary>
    private static CellFormat Rotated(HorizontalAlignment horizontal, bool wrapText = false) =>
        Aligned(horizontal, wrapText) with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = horizontal,
                WrapText = wrapText,
                TextRotation = Rotation,
            },
        };

    /// <summary>
    /// The same <c>xf</c> with the angle cleared — the upright twin whose <c>text</c> ops are the
    /// block §8.6 step 1 divides.
    /// </summary>
    /// <param name="horizontal">§8.2's row.</param>
    /// <param name="wrapText">Whether the cell states <c>wrapText</c>.</param>
    /// <returns>The format.</returns>
    /// <remarks>
    /// After §8.6 step 5 an angled cell emits paths, so its advance is not on the page to read.
    /// Every number these assertions need is a property of the unrotated block — that is what step 1
    /// says the block is — and laying the same text out with one attribute cleared is the one way to
    /// get it that is still a measurement of this pass rather than a second one beside it.
    /// </remarks>
    private static CellFormat Aligned(HorizontalAlignment horizontal, bool wrapText = false) =>
        Xf() with
        {
            Alignment = CellAlignment.Default with
            {
                Horizontal = horizontal,
                WrapText = wrapText,
            },
        };

    /// <summary>
    /// The Normal record with a single underline — FS-06 §8's decoration.
    /// </summary>
    private static readonly FontRecord Underlined =
        FontRecord.Default with { Underline = UnderlineKind.Single };

    /// <summary>A size at which the second of two underlines reaches below the line box of its text.</summary>
    private const double LargePt = 36.0;

    /// <summary>Lays one cell out at a stated rect, through <see cref="CellContentLayout"/> itself.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="format">Its <c>xf</c> — the only one in the table, so the cell takes index 0.</param>
    /// <param name="fontRecord">The one font record the table holds; the plain Normal one when omitted.</param>
    /// <param name="rowHeightPt">The row's height; <see cref="HeightPt"/>'s four default rows when omitted.</param>
    /// <param name="colWidthPt">The column's width; <see cref="WidthPt"/> when omitted.</param>
    /// <returns>What the pass produced, the report it wrote, and the line height it drew at.</returns>
    /// <remarks>
    /// The same arrangement <see cref="CellContentLinesTests"/> uses, stated again rather than
    /// shared: that helper is private to a class about §8.5 and §8.7, and this one seals the report
    /// as well, which those assertions have no use for.
    /// </remarks>
    private static Laid Lay(
        Cell cell,
        CellFormat format,
        FontRecord? fontRecord = null,
        double rowHeightPt = HeightPt,
        double colWidthPt = WidthPt)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        StyleTable styles = Styles([format], fonts: fontRecord is null ? null : [fontRecord]);
        var fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        var pass = new CellContentLayout(
            text.Shaper,
            fonts,
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report),
            styles,
            report);

        Sheet sheet = Of([PlainRow(1, cell)], columns: []);
        CellContent content = pass.Layout(new CellSite(
            sheet,
            sheet.Rows[0],
            cell,
            format,
            colWidthPt,
            rowHeightPt,
            FirstColumn: 1,
            LastColumn: 1,
            new SheetGrid(
                [new ColMetric(1, colWidthPt, Hidden: false)],
                [new RowMetric(1, rowHeightPt, false, false)],
                colWidthPt,
                rowHeightPt,
                7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed))!;

        content.ShouldNotBeNull();

        CellFont font = fonts.Of(format.FontId);
        FontMetrics metrics = fonts.MetricsOf(fonts.Resolve(font.Key, ReportLocation.ForSheet(sheet.Name)));

        return new Laid(content, LayoutReport.Seal(report), metrics.LineHeightPt(font.SizePt));
    }

    /// <summary>One cell laid out at the pass's boundary, with the report it wrote and its line height.</summary>
    /// <param name="Content">What the pass produced.</param>
    /// <param name="Report">The sealed report of that one cell.</param>
    /// <param name="LineHeightPt">The cell font's line height at the size it drew, in points.</param>
    private sealed record Laid(CellContent Content, CompatibilityReport Report, double LineHeightPt)
    {
        internal IReadOnlyList<IrTextOp> Ops => CellOps.Text(Content);

        internal IReadOnlyList<double> Advances => [.. Ops.Select(Advance)];
    }
}
