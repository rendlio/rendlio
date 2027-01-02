using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What FS-19 §2–§6 and §10 put on the page for the five shape fixtures, read off the committed
/// goldens and checked against each README's own frame table.
/// </summary>
/// <remarks>
/// <para>
/// <b>The expectation is arithmetic over the declared anchor, not a transcription of the golden.</b>
/// Every one of these sheets states its grid — <see cref="ShapeFixtures.ColumnWidthPt"/> per column
/// and <see cref="ShapeFixtures.RowHeightPt"/> per row — so a frame's rectangle in sheet points is
/// <c>(col − 1) × 56.25</c> by <c>(row − 1) × 20</c> and its page rectangle is that plus §5.4's body
/// origin less the page slice's own. A golden that moved a frame by a column would have to move this
/// file's arithmetic too, which is what makes the pair worth having.
/// </para>
/// <para>
/// <b>Per frame, and matched positionally.</b> FS-19 §9.2 paints every frame of a drawing part in
/// document order, so the <c>save</c>/<c>clipRect</c>/…/<c>restore</c> groups on a page are the
/// drawn frames of that page in the order the declaration lists them. That is the property these
/// tests lean on and also one of the things they check: a group whose ink sat somewhere else would
/// fail on the rectangle, and one that arrived out of order would fail on the next frame's.
/// </para>
/// </remarks>
public sealed class ShapeRenderFixtureTests
{
    /// <summary>§5.4's printable body on the default page setup: the 0.7 in left margin.</summary>
    private const double BodyLeftPt = 50.4;

    /// <summary>Its row twin: the 0.75 in top margin.</summary>
    private const double BodyTopPt = 54.0;

    /// <summary>What a coordinate this file derives is compared to a golden's within.</summary>
    /// <remarks>
    /// The WI's own figure. Every number here is a sum of exact binary fractions — 56.25, 20 and the
    /// two margins all are — so the real residual is zero on the unrotated frames; the tolerance is
    /// for the rotated ones, whose coordinates come out of <see cref="DegreeTrig"/>.
    /// </remarks>
    private const double TolerancePt = 1e-4;

    /// <summary>One frame's ink on one page: the ops between a <c>save</c> and its <c>restore</c>.</summary>
    /// <param name="Clip">The <c>clipRect</c> the group opens with.</param>
    /// <param name="Bounds">The bounding box of every path coordinate in the group.</param>
    /// <param name="Fills">How many <c>fillPath</c> ops the group holds.</param>
    /// <param name="Strokes">How many <c>strokePath</c> ops it holds.</param>
    /// <param name="Texts">
    /// How many <c>text</c> ops it holds — FS-19 §7's level bodies, which carry no path and so add
    /// nothing to <paramref name="Bounds"/>. A turned body is <c>fillPath</c> outlines (§7.5) and is
    /// counted in <paramref name="Fills"/> instead.
    /// </param>
    /// <param name="Pictures">The rectangles of its <c>image</c> ops: what §4 paints from a source.</param>
    private sealed record Painted(IrRect Clip, IrRect Bounds, int Fills, int Strokes, int Texts, IReadOnlyList<IrRect> Pictures);

    /// <summary>One frame this file expects on one page, in the declaration's own order.</summary>
    /// <param name="Name">The frame's <c>cNvPr/@name</c>, for the assertion message.</param>
    /// <param name="Bounds">Where its ink is expected, derived from the anchor and the grid.</param>
    /// <param name="Fills">How many <c>fillPath</c> ops it owes — §7.5's outlined runs among them.</param>
    /// <param name="Strokes">How many <c>strokePath</c> ops it owes.</param>
    /// <param name="Spans">
    /// Whether the outline touches all four edges of <paramref name="Bounds"/>. True for every
    /// preset these fixtures carry but one — a five-pointed star's leftmost point sits a fraction
    /// inside its box — and a frame that does not span it is checked for containment instead.
    /// </param>
    /// <param name="Texts">How many <c>text</c> ops its level body owes.</param>
    /// <param name="Pictures">
    /// How many <c>image</c> ops it owes: a fill that is painted, over its rectangle and at most a pixel more, or a shadow.
    /// </param>
    /// <param name="Fewer">
    /// How many of <paramref name="Fills"/> are not on the second strip: a page has the outlined runs whose letters it shows.
    /// </param>
    private sealed record Expect(
        string Name, IrRect Bounds, int Fills, int Strokes, bool Spans = true, int Texts = 0, int Pictures = 0, int Fewer = 0);

    /// <summary>
    /// <c>LAY/shapes-basic</c>: fifteen frames, thirteen of which draw, each on the page and at the
    /// rectangle its anchor states.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The sheet is sixteen columns of 60.36 pt — 965.76 pt against a 511.2 pt body — so FS-03 §6.3
    /// cuts it after column H and the second strip carries columns I–P. Every rectangle below is the
    /// README's row read as arithmetic, and the two frames that draw nothing draw nothing for the
    /// reasons the README's last column names: a hidden frame and an <c>fPrintsWithSheet="0"</c> one
    /// (§10.2). <c>Ellipse Dashed</c> and <c>Pattern Rect</c> lie across the cut and are on both pages.
    /// </para>
    /// <para>
    /// <b>The cube is three faces</b>: the front in its fill, the top and the side in two shades of it (§2.1).
    /// </para>
    /// </remarks>
    [Fact]
    public void Shapes_basic_draws_each_frame_in_its_anchor_rectangle()
    {
        IReadOnlyList<IReadOnlyList<Painted>> pages = Ink(ShapeFixtures.ShapesBasic);
        pages.Count.ShouldBe(2);

        OnEveryPage(
            pages,
            new Expect("Rect Solid", Rect(1, 2, 3, 5), 1, 1, Texts: 1),
            new Expect("RoundRect Adjusted", Rect(4, 2, 6, 5), 1, 1),
            new Expect("Ellipse Dashed", Rect(7, 2, 9, 5), 0, 1),
            new Expect("Triangle", Rect(10, 2, 12, 5), 1, 0),
            new Expect("RightArrow Adjusted", Rect(13, 2, 15, 5), 1, 0),

            // The two frames that state their own size keep it: 168.75 by 80 pt, whatever the grid is.
            new Expect("Star5", Rect(1, 7, 3, 10) with { W = 168.75, H = 80.0 }, 1, 0, Spans: false),
            new Expect("Gradient Rect", Rect(4, 7, 6, 10), 64, 0),
            new Expect("Pattern Rect", Rect(7, 7, 9, 10), 0, 0, Pictures: 1),
            new Expect("Alpha Rect", new IrRect(BodyLeftPt + 506.25, BodyTopPt + 120.0, 168.75, 80.0), 1, 0),
            new Expect("Styled Only", Rect(13, 7, 15, 10), 1, 1, Texts: 1),
            new Expect("Cube Tier Two", Rect(1, 12, 3, 15), 3, 0, Texts: 1),
            new Expect("Alternate Rect (a14)", Rect(10, 12, 12, 15), 1, 0),
            new Expect("Shadowed Rect", Rect(13, 12, 15, 15), 1, 1, Pictures: 1));
    }

    /// <summary>
    /// <c>LAY/shapes-basic</c>'s <c>Gradient Rect</c>: FS-19 §4's banding, as the committed run
    /// paints it — 64 strips from white to <c>4472C4</c>, W4202 counting them, and the frame graded
    /// <c>approximated</c>.
    /// </summary>
    /// <remarks>
    /// The two stops are <c>FFFFFF</c> at 0 and <c>4472C4</c> at 100000 under
    /// <c>a:lin ang="5400000"</c>, so ECMA-376 Part 1 §20.1.8.41's gradient vector
    /// <c>(cos 90°, sin 90°)</c> points down the page: the strips are horizontal, one sixty-fourth
    /// of the frame's 80 pt each, the white end at the top. Each strip's colour is the stops'
    /// interpolation at its centre, which <see cref="GradientBands.ColourAt"/> states once and this
    /// test reads rather than re-deriving. Each band but the last is painted over the strip after it
    /// too, which the next band then covers (<see cref="GradientBand.Painted"/>): so each op starts at
    /// its own strip's top and reaches two strips down.
    /// </remarks>
    [Fact]
    public void Shapes_basics_gradient_rect_is_64_horizontal_bands_from_white_down_to_its_second_stop()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(ShapeFixtures.ShapesBasic);
        IrRect frame = Rect(4, 7, 6, 10);

        IrFillPathOp[] bands =
        [
            .. run.Result.Ir.Pages[0].Ops.OfType<IrFillPathOp>().Where(fill => Within(Bounds(fill.Path), frame)),
        ];

        bands.Length.ShouldBe(64);

        GradientBandStop[] stops =
            [new GradientBandStop(0.0, new Rgba(0xFFFFFFFFu)), new GradientBandStop(1.0, new Rgba(0x4472C4FFu))];

        for (int k = 0; k < bands.Length; k++)
        {
            bands[k].Rgba.ShouldBe(GradientBands.ColourAt(stops, (k + 0.5) / 64.0).Value, $"band {k}");

            IrRect strip = Bounds(bands[k].Path);
            strip.X.ShouldBe(frame.X, TolerancePt, $"band {k}");
            strip.W.ShouldBe(frame.W, TolerancePt, $"band {k}");
            strip.Y.ShouldBe(frame.Y + (k * frame.H / 64.0), TolerancePt, $"band {k}");
            strip.H.ShouldBe(Math.Min(2, 64 - k) * frame.H / 64.0, TolerancePt, $"band {k}");
        }

        run.Report.Warnings
            .Single(static warning => string.Equals(warning.Code, ShapeWarnings.GradientBanded, StringComparison.Ordinal))
            .Message
            .ShouldBe("Gradient fill banded into strips; strips: 64");

        run.Report.Features
            .Single(static entry => string.Equals(entry.Id, Features.F_LAY_Shape, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Approximated)
            .Locations
            .Select(static location => location.ObjectId)
            .ShouldContain("Gradient Rect");
    }

    /// <summary>Whether one rectangle lies inside another, within the canonical quantum.</summary>
    private static bool Within(IrRect inner, IrRect outer) =>
        inner.X >= outer.X - TolerancePt
        && inner.Y >= outer.Y - TolerancePt
        && inner.X + inner.W <= outer.X + outer.W + TolerancePt
        && inner.Y + inner.H <= outer.Y + outer.H + TolerancePt;

    /// <summary>
    /// <c>LAY/textbox-rich</c>: eighteen boxes, each drawn at its anchor rectangle on every page
    /// its rectangle reaches, with its body inside it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <c>txBox</c> shape's <em>outline</em> is §2–§5's like any other autoshape's — one 0.75 pt
    /// stroke around a <c>rect</c> — and its body is §7's, drawn on top of it. Three boxes of four
    /// columns and six bands of five rows run past both of the page's edges, so the sheet cuts into four pages
    /// and thirteen of the eighteen boxes are drawn more than once: the second box of each band ends on the
    /// column cut and the third begins on it, so half the width of their lines is on the other side, and the
    /// row cut goes through the last band.
    /// </para>
    /// <para>
    /// <b>One box's body is a path, and every other one is text.</b> <c>Vertical 270</c>'s body is
    /// turned, so §7.5 emits its one run as a <c>fillPath</c> — inside the box, which is why no box's
    /// ink outgrows its outline — and it is the only fill on any page. Every other body is level and
    /// is <c>text</c> ops, which carry no path.
    /// </para>
    /// </remarks>
    [Fact]
    public void Textbox_rich_draws_each_box_outline_at_its_anchor_rectangle()
    {
        IReadOnlyList<IReadOnlyList<Painted>> pages = Ink(ShapeFixtures.TextboxRich);
        pages.Count.ShouldBe(4);

        foreach (IReadOnlyList<Painted> page in pages)
        {
            foreach (Painted frame in page)
            {
                frame.Fills.ShouldBeLessThanOrEqualTo(1);
                frame.Strokes.ShouldBe(1);

                // Every box is four columns by five rows, wherever the page put it — and the body
                // inside it moves neither edge.
                frame.Bounds.W.ShouldBe(4.0 * ShapeFixtures.ColumnWidthPt, TolerancePt);
                frame.Bounds.H.ShouldBe(5.0 * ShapeFixtures.RowHeightPt, TolerancePt);
            }
        }

        // `Vertical 270` has the sheet's one outlined run, on the strip that shows its letters, and nothing else on
        // the sheet is a fill. The strip before it shows half the width of the box's line and no letter.
        pages.Select(static page => page.Sum(static frame => frame.Fills)).ShouldBe([0, 0, 1, 0]);

        // The first band is the first three boxes of the declaration, at the three rectangles A2:D6,
        // E2:H6 and I2:L6, with their bodies' runs: one, eight — §7.3's three paragraphs of mixed
        // runs — and §7.2's three aligned paragraphs. The second strip holds the last two of them, of the
        // former no more than half its line and no letter.
        Frames(
            [.. pages[0].Take(3)],
            new Expect("Single Run", Rect(1, 2, 4, 6), 0, 1, Texts: 1),
            new Expect("Mixed Runs", Rect(5, 2, 8, 6), 0, 1, Texts: 8),
            new Expect("Aligned", Rect(9, 2, 12, 6), 0, 1, Texts: 3));
        Frames(
            [.. pages[2].Take(2)],
            new Expect("Mixed Runs", Rect(5, 2, 8, 6, strip: StripColumns), 0, 1),
            new Expect("Aligned", Rect(9, 2, 12, 6, strip: StripColumns), 0, 1, Texts: 3));

        // Eighteen boxes become thirty-five pieces of ink, which is FS-19 §10.1's "drawn on every page
        // it reaches" counted: all eighteen on the first page and the last band again on the second, and
        // on the second strip twelve and two.
        pages.Select(static page => page.Count).ShouldBe([18, 3, 12, 2]);
    }

    /// <summary>
    /// <c>LAY/textbox-rich</c>'s README states, for every body, how many lines each paragraph takes
    /// and where its first baseline lands on page 1 — arithmetic over the stated grid and Carlito's
    /// <c>hhea</c> — and the layer puts them exactly there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every number is the README's derivation, not the golden's.</b> A box's top edge on page 1 is
    /// <c>54 + (row − 1) × 19.92</c> and its left edge <c>50.4 + (column − 1) × 60.36</c>; §7.1's default
    /// insets put the body rect 7.2 pt in and 3.6 pt down; FS-06 §5 over Carlito's 1950 / −550 / 0 over
    /// 2048 puts an 11 pt first baseline one ascent, 10.4736328125 pt, below the body's top and the
    /// next one a line height, 13.427734375 pt, further. <c>@anchor</c> moves the block by FS-03
    /// §8.3's arithmetic over the 92.4 pt the body is tall.
    /// </para>
    /// <para>
    /// <b>The wrapped line counts are counted, not read.</b> <c>Wrap Square</c>'s paragraph takes four
    /// lines at 11 pt and <c>Norm Autofit</c>'s the same paragraph three at 8 pt, 70 % of 11 in whole points; the
    /// README states the widths the division rests on.
    /// </para>
    /// </remarks>
    [Fact]
    public void Textbox_rich_bodies_take_the_readmes_lines_at_the_readmes_baselines()
    {
        const double Ascent11 = 1950.0 / 2048.0 * 11.0;
        const double Line11 = 2500.0 / 2048.0 * 11.0;
        const double BodyHeight = (5.0 * ShapeFixtures.RowHeightPt) - 3.6 - 3.6;

        // The first page holds every box, the third of each band by the half of its line that is on it.
        IrTextOp[] page = [.. LayoutEngineRun.Layout(ShapeFixtures.TextboxRich).Result.Ir.Pages[0].Ops.OfType<IrTextOp>()];

        static double Left(int column) => 50.4 + ((column - 1) * ShapeFixtures.ColumnWidthPt);
        static double Top(int row) => 54.0 + ((row - 1) * ShapeFixtures.RowHeightPt);

        void At(string text, double x, double y) =>
            page.Count(op => op.Unicode == text
                && Math.Abs(op.XPt - x) < TolerancePt
                && Math.Abs(op.YBaselinePt - y) < TolerancePt)
                .ShouldBe(1, $"'{text}' at ({x}, {y})");

        int Lines(int column, int row) =>
            page.Where(op => Math.Abs(op.XPt - (Left(column) + 7.2)) < TolerancePt
                    && op.YBaselinePt > Top(row)
                    && op.YBaselinePt < Top(row) + (5.0 * ShapeFixtures.RowHeightPt) + 10.0)
                .Select(static op => Math.Round(op.YBaselinePt, 4))
                .Distinct()
                .Count();

        // Anchor `t`, one 11 pt line: the body's top plus one ascent.
        At("Alpha", Left(1) + 7.2, Top(2) + 3.6 + Ascent11);
        At("Top", Left(1) + 7.2, Top(8) + 3.6 + Ascent11);
        At("Cached", Left(5) + 7.2, Top(26) + 3.6 + Ascent11);
        At("Minor", Left(5) + 7.2, Top(32) + 3.6 + Ascent11);
        At("Major", Left(5) + 7.2, Top(32) + 3.6 + Line11 + Ascent11);

        // `Mixed Runs`: 6 pt before the second paragraph, whose baseline lies three quarters down its 150 %
        // band (§7.6); 3 pt after it; the third line is its 24 pt run's.
        double mixed = Top(2) + 3.6;
        At("Bold", Left(5) + 7.2, mixed + Ascent11);
        At("Struck", Left(5) + 7.2, mixed + Line11 + 6.0 + (0.75 * 1.5 * Line11));
        At("Large", Left(5) + 7.2, mixed + Line11 + 6.0 + (1.5 * Line11) + 3.0 + (1950.0 / 2048.0 * 24.0));

        // `@anchor` ctr and b over the 92.4 pt body.
        At("Centre", Left(5) + 7.2, Top(8) + 3.6 + ((BodyHeight - Line11) / 2.0) + Ascent11);
        At("Bottom", Left(9) + 7.2, Top(8) + 3.6 + BodyHeight - Line11 + Ascent11);

        // `Custom Insets`: lIns 0 and tIns 182880 EMU, 14.4 pt.
        At("Inset", Left(1), Top(20) + 14.4 + Ascent11);

        // `Bullets`: the glyph at @marL + @indent = 0, the text at @marL = 22.5 pt, one line each.
        At("•", Left(1) + 7.2, Top(26) + 3.6 + Ascent11);
        At("Charred", Left(1) + 7.2 + 22.5, Top(26) + 3.6 + Ascent11);
        At("1.", Left(1) + 7.2, Top(26) + 3.6 + Line11 + Ascent11);
        At("Numbered", Left(1) + 7.2 + 22.5, Top(26) + 3.6 + Line11 + Ascent11);

        // The wrapped and the broken bodies: their first lines, and their line counts.
        At("A paragraph long enough that a square wrap has ", Left(5) + 7.2, Top(14) + 3.6 + Ascent11);
        Lines(5, 14).ShouldBe(4, "Wrap Square");
        At("A paragraph long enough that a square wrap has to divide it into ", Left(5) + 7.2, Top(20) + 3.6 + (1950.0 / 2048.0 * 8.0));
        Lines(5, 20).ShouldBe(3, "Norm Autofit");
        At("First line, which is long enough to overrun its box", Left(9) + 7.2, Top(14) + 3.6 + Ascent11);
        At("Second line", Left(9) + 7.2, Top(14) + 3.6 + Line11 + Ascent11);
        Lines(9, 14).ShouldBe(2, "Wrap None");

        // The seven-paragraph pair: one line more than the 92.4 pt body holds, which the clipped one leaves out.
        At("Seven", Left(9) + 7.2, Top(26) + 3.6 + (6.0 * Line11) + Ascent11);
        Lines(9, 26).ShouldBe(7, "Overflowing");
        At("One", Left(1) + 7.2, Top(32) + 3.6 + Ascent11);
        Lines(1, 32).ShouldBe(5, "Clipped Body: the sixth lies under the last row of the page");

        // `Empty Body` draws nothing: no op anywhere in its box.
        double emptyLeft = Left(9);
        double emptyTop = Top(32);
        page.ShouldNotContain(op => op.XPt >= emptyLeft && op.YBaselinePt > emptyTop, "Empty Body");
    }

    /// <summary>
    /// <c>LAY/shape-rotation</c>: §3's flip and rotation turn the outline about the frame box's
    /// centre, and the ink leaves the box.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The expected extent is the closed form for a rotated rectangle</b> —
    /// <c>w·|cos θ| + h·|sin θ|</c> by <c>w·|sin θ| + h·|cos θ|</c>, about the box's own centre —
    /// which every preset here spans its box under: a <c>rect</c> exactly, and <c>ellipse</c> and
    /// <c>rightArrow</c> because their outlines touch all four edges. A flip alone moves nothing,
    /// which is the other half of what §3 states and what the two flip-only frames check.
    /// </para>
    /// <para>
    /// <b>The rectangle is the anchor's, and FS-03 §14.1 says which box an anchor states</b>: from 45°
    /// up to 135°, and from 225° up to 315°, the one a quarter turn makes. So a frame at 90° or 270°
    /// covers its anchor exactly, and at 45° the drawn box is the anchor's with its sides exchanged,
    /// whose turned extent happens to be the same as the anchor's own would be.
    /// </para>
    /// <para>
    /// <b>It is the clip that makes this a regression test.</b> FS-19 §10.1's third measured row
    /// clips a frame to the page's content block and not to its own rectangle, and two frames here
    /// paint outside theirs — so an implementation that intersected the clip with
    /// <c>frameRect</c> would cut the corners off <c>Rect 45</c> and off both halves
    /// of <c>Across The Break</c>.
    /// </para>
    /// </remarks>
    [Fact]
    public void Shape_rotation_turns_each_outline_about_its_own_centre()
    {
        IReadOnlyList<IReadOnlyList<Painted>> pages = Ink(ShapeFixtures.ShapeRotation);
        pages.Count.ShouldBe(2);

        // FS-19 §7.5: a turned body is a fillPath per run, and the upright one is a level text op. The body
        // turned by its own @rot takes its box along, out of the shape, so its ink is only held to lie in the
        // two together.
        OnEveryPage(
            pages,
            new Expect("Rect 45", Turned(Rect(1, 2, 3, 5), 2700000), 1, 0),
            new Expect("Ellipse FlipV", Rect(4, 2, 6, 5), 1, 0),
            new Expect("Arrow FlipH", Rect(7, 2, 9, 5), 1, 0),
            new Expect("Arrow FlipH Rot90", Rect(10, 2, 12, 5), 1, 0),
            new Expect("Text Rot90", Rect(1, 7, 3, 10), 1, 1),
            new Expect("Text Rot270", Rect(4, 7, 6, 10), 1, 1),
            new Expect("Body Rot90", WithItsBody(Rect(7, 7, 9, 10)), 1, 1, Spans: false),
            new Expect("Upright Rotated", Rect(10, 7, 12, 10), 0, 1, Texts: 1),
            new Expect("Across The Break", Turned(Rect(1, 13, 13, 16), 1200000), 2, 1, Fewer: 1));

        // The box and its body rect, 7.2 pt in at both sides, turned by a quarter about the box's centre.
        static IrRect WithItsBody(IrRect box) => box with
        {
            Y = box.Y + (box.H / 2.0) - ((box.W - 14.4) / 2.0),
            H = box.W - 14.4,
        };

        // §10.1's "drawn clipped on each page it reaches", and the frame the fixture carries for it:
        // the two halves are the same shape at the same sheet position, one page apart. Its text ends on the first.
        Painted first = pages[0][^1];
        Painted second = pages[1][^1];
        second.Bounds.W.ShouldBe(first.Bounds.W, TolerancePt);
        second.Bounds.H.ShouldBe(first.Bounds.H, TolerancePt);
        second.Bounds.Y.ShouldBe(first.Bounds.Y, TolerancePt);
        (first.Bounds.X - second.Bounds.X).ShouldBe(StripColumns * ShapeFixtures.ColumnWidthPt, TolerancePt);

        // And each half is cut by that page's own block rather than by the frame: the clip is the
        // page's, so both halves carry the block and neither carries the frame's own rectangle.
        first.Clip.ShouldBe(second.Clip with { X = first.Clip.X, W = first.Clip.W });
        first.Clip.W.ShouldBe(StripColumns * ShapeFixtures.ColumnWidthPt, TolerancePt);
        second.Clip.W.ShouldBe(5.0 * ShapeFixtures.ColumnWidthPt, TolerancePt);
    }

    /// <summary>
    /// FS-19 §7.5's W4208 is counted off the plan, once for the sheet — so <c>Body Rot90</c>,
    /// whose turned body two pages draw, is one run on the count and not two.
    /// </summary>
    /// <remarks>
    /// Four turned bodies of one run each: <c>Text Rot90</c>, <c>Text Rot270</c>, <c>Body Rot90</c> and
    /// <c>Across The Break</c>. <c>Upright Rotated</c>'s body is level — §7.5's <c>@upright</c> — and
    /// is drawn as text, so it is not counted. Five would be a run counted once per page, which
    /// FS-03 §8.6's W3017, the row this one mirrors, never does for a cell either.
    /// </remarks>
    [Fact]
    public void Shape_rotation_counts_a_turned_run_once_however_many_pages_draw_it()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(ShapeFixtures.ShapeRotation);

        ReportWarning outlined = run.Warning(ShapeWarnings.ShapeRunsOutlined);
        outlined.Severity.ShouldBe(WarningSeverity.Info);
        outlined.Message.ShouldBe("Text of shapes emitted as outlines; not text-extractable; runs: 4");

        // The sheet and not a frame, as W3017 names the sheet and not a cell.
        outlined.Location.ShouldNotBeNull().Sheet.ShouldBe("Rotation");
        outlined.Location.Ref.ShouldBeNull();
        outlined.Location.ObjectId.ShouldBeNull();
    }

    /// <summary>
    /// <c>LAY/connectors</c>: §5.1's eleven dash arrays, exactly, in multiples of the drawn width.
    /// </summary>
    /// <remarks>
    /// Every line here is 19050 EMU — 1.5 pt — so each array below is §5.1's own row times 1.5, and
    /// a reader that took the arrays as absolute points rather than as multiples would be wrong on
    /// all ten. <c>solid</c> emits no <c>d</c> at all, which is §5.1's first row and the reason it
    /// alone stays <c>rendered</c>.
    /// </remarks>
    [Fact]
    public void Connectors_draws_the_measured_dash_array_of_every_preset()
    {
        DocumentIr ir = LayoutEngineRun.Layout(ShapeFixtures.Connectors).Result.Ir;

        const double W = 1.5;
        (string Preset, double[]? Array)[] expected =
        [
            ("solid", null),
            ("dot", [1 * W, 3 * W]),
            ("dash", [4 * W, 3 * W]),
            ("lgDash", [8 * W, 3 * W]),
            ("dashDot", [4 * W, 3 * W, 1 * W, 3 * W]),
            ("lgDashDot", [8 * W, 3 * W, 1 * W, 3 * W]),
            ("lgDashDotDot", [8 * W, 3 * W, 1 * W, 3 * W, 1 * W, 3 * W]),
            ("sysDash", [3 * W, 1 * W]),
            ("sysDot", [1 * W, 1 * W]),
            ("sysDashDot", [3 * W, 1 * W, 1 * W, 1 * W]),
            ("sysDashDotDot", [3 * W, 1 * W, 1 * W, 1 * W, 1 * W, 1 * W]),
        ];

        // Each preset's frame is two columns by two rows, the six of a band side by side, and the
        // stroke it draws runs corner to corner — so the stroke is found by the page point its own
        // anchor puts its first vertex at, and not by a position in the walk.
        for (int at = 0; at < expected.Length; at++)
        {
            int fromCol = 1 + (2 * (at % 6));
            int fromRow = at < 6 ? 2 : 5;
            int page = fromCol <= StripColumns ? 0 : 1;
            int strip = page == 0 ? 0 : StripColumns;

            IrRect where = Rect(fromCol, fromRow, fromCol + 1, fromRow + 1, strip);
            IrStrokePathOp stroke = Starting(ir.Pages[page], where.X, where.Y);

            if (expected[at].Array is not { } array)
            {
                stroke.Dash.ShouldBeNull(expected[at].Preset);
                continue;
            }

            stroke.Dash.ShouldNotBeNull(expected[at].Preset).ShouldBe(array, expected[at].Preset);
        }
    }

    /// <summary>The one stroke of a page whose path begins at a stated point.</summary>
    private static IrStrokePathOp Starting(IrPage page, double xPt, double yPt) =>
        page.Ops.OfType<IrStrokePathOp>()
            .Where(stroke => stroke.Path.Count > 0
                && Math.Abs(stroke.Path[0].Args[0] - xPt) < TolerancePt
                && Math.Abs(stroke.Path[0].Args[1] - yPt) < TolerancePt)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>
    /// <c>LAY/connectors</c>: §5's widths, caps and §5.2's line ends, at the sizes the rule states.
    /// </summary>
    /// <remarks>
    /// <c>k(sm, med, lg) = (2, 3, 5)</c> over <c>base(w) = max(w, 2 pt)</c>, so at this fixture's
    /// 1.5 pt the base is the clamp's 2 pt and a <c>sm</c> head is 4 pt long. The <c>triangle</c>
    /// head is the one whose whole outline is three points, so its length is readable off the golden
    /// without flattening anything and without depending on how the connector is angled.
    /// </remarks>
    [Fact]
    public void Connectors_sizes_every_line_end_by_the_measured_rule()
    {
        DocumentIr ir = LayoutEngineRun.Layout(ShapeFixtures.Connectors).Result.Ir;

        IReadOnlyList<IrStrokePathOp> strokes =
            [.. ir.Pages.SelectMany(static page => page.Ops).OfType<IrStrokePathOp>()];

        // §5's `pt = emu / 12700` over the widths the fixture states, and its default. The seventh, 3 pt, is that of the
        // double line, which is filled strips.
        IReadOnlyList<double> widths = [.. strokes.Select(static stroke => stroke.WidthPt).Distinct().Order()];
        widths.ShouldBe([0.5, 0.75, 1.0, 1.5, 2.25]);

        // §5's three caps, each on its own frame. Every other line states none and takes `flat`.
        strokes.Select(static stroke => stroke.Cap).Distinct().Order()
            .ShouldBe([IrLineCap.Butt, IrLineCap.Round, IrLineCap.Square]);

        // §5.2: the three closed types the fixture states at three sizes each, filled. `arrow` is
        // stroked and `none` draws nothing, so the filled heads are triangle, stealth, diamond and
        // oval at three sizes, on both ends of each connector, and every one of them appears twice
        // where the column break cuts its frame.
        IReadOnlyList<IrFillPathOp> heads =
            [.. ir.Pages.SelectMany(static page => page.Ops).OfType<IrFillPathOp>()];
        heads.ShouldNotBeEmpty();

        // A `triangle` head is exactly three points and a `Z` — tip, then the two back corners —
        // so its LENGTH is the distance from the tip to the midpoint of the back edge, whichever way
        // the connector is angled. §5.2: len = k(@len) × max(w, 2 pt), and at this fixture's 1.5 pt
        // the clamp binds, so k(sm, med, lg) = (2, 3, 5) gives exactly 4, 6 and 10 points.
        IReadOnlyList<double> lengths =
        [
            .. heads.Where(static head => head.Path.Count == 4)
                .Select(static head => HeadLength(head.Path))
                .Select(static length => Math.Round(length, 6))
                .Distinct()
                .Order(),
        ];

        lengths.ShouldBe([4.0, 6.0, 10.0]);

        // §5: `cmpd="dbl"` at 3 pt is two strips of 1 pt with as much between them, each a rectangle along the line. A
        // page break cuts the frame, so that it stands on two pages.
        IrFillPathOp twice = heads.First(static op => op.Path.Count(static segment => segment.Cmd == 'M') == 2);
        IrPathSeg[][] strips = [.. twice.Path.Where(static segment => segment.Cmd != 'Z').Chunk(4)];
        strips.Length.ShouldBe(2);
        double wayX = strips[0][1].Args[0] - strips[0][0].Args[0];
        double wayY = strips[0][1].Args[1] - strips[0][0].Args[1];
        double length = Math.Sqrt((wayX * wayX) + (wayY * wayY));
        double first = strips[0][0].Args[0];
        double top = strips[0][0].Args[1];
        strips.SelectMany(static strip => strip)
            .Select(corner => Math.Round(Math.Abs(((corner.Args[0] - first) * wayY) - ((corner.Args[1] - top) * wayX)) / length, 6))
            .Distinct()
            .Order()
            .ShouldBe([0.0, 1.0, 2.0, 3.0]);
    }

    /// <summary>A closed head's length: its tip to the midpoint of the edge opposite.</summary>
    private static double HeadLength(IReadOnlyList<IrPathSeg> path)
    {
        double tipX = path[0].Args[0];
        double tipY = path[0].Args[1];
        double backX = (path[1].Args[0] + path[2].Args[0]) / 2.0;
        double backY = (path[1].Args[1] + path[2].Args[1]) / 2.0;

        return Math.Sqrt(((tipX - backX) * (tipX - backX)) + ((tipY - backY) * (tipY - backY)));
    }

    /// <summary>
    /// <c>LAY/group-shapes</c>: §9.1's child-space mapping, its recursion, and §4's <c>a:grpFill</c>.
    /// </summary>
    /// <remarks>
    /// <c>Scaled Group</c> states a <c>chExt</c> of half its <c>ext</c> on both axes, so a member
    /// two-and-a-bit columns wide in child units is drawn at twice that — which is the one number
    /// that separates §9.1's mapping from ignoring it. <c>Filled Group</c>'s <c>a:grpFill</c> member
    /// is the other: its colour is the group's own <c>D9D9D9</c> and nothing else on the sheet
    /// states it.
    /// </remarks>
    [Fact]
    public void Group_shapes_maps_every_member_through_its_groups_child_space()
    {
        IReadOnlyList<IReadOnlyList<Painted>> pages = Ink(ShapeFixtures.GroupShapes);

        // Five groups; the third stands on the second strip.
        pages[0].Count.ShouldBe(4);
        pages[1].Count.ShouldBe(1);

        // Each group's ink is inside the rectangle its own anchor states — the members are mapped
        // into the group box and do not escape it, which is what a mapping applied twice, or not at
        // all, would break.
        Painted scaled = pages[0][0];
        Inside(scaled.Bounds, Rect(1, 2, 3, 5));
        scaled.Fills.ShouldBe(2);

        Painted nested = pages[0][1];
        Inside(nested.Bounds, Rect(5, 2, 7, 5));

        // §9.1's recursion: `Nested Outer` holds one shape and one nested group of two, so three
        // members draw under one frame.
        nested.Fills.ShouldBe(3);

        // §4's `a:grpFill` and §3's hidden member, in one frame: three members, one of them hidden,
        // and the connector's two line ends beside its shaft.
        Painted filled = pages[0][3];
        filled.Fills.ShouldBe(3);
        filled.Strokes.ShouldBe(1);

        DocumentIr ir = LayoutEngineRun.Layout(ShapeFixtures.GroupShapes).Result.Ir;
        ir.Pages[0].Ops.OfType<IrFillPathOp>()
            .Count(static fill => fill.Rgba == 0xD9D9D9FFu)
            .ShouldBe(1, "the a:grpFill member takes the group's own fill and nothing else states it");
    }

    /// <summary>
    /// FS-19 §11: one occurrence per frame per id, at the grade that frame's own rules earn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The expectation is the declaration walked by §2–§6's rules</b>, not a transcription of the
    /// report: a frame is <c>rendered</c> until one of the sections fires, <c>approximated</c> when
    /// one does, <c>unsupported</c> when no preset has the name it states, and
    /// <c>skipped</c> when §10.2's <c>@hidden</c> keeps it off the page. A fixture that gained a
    /// dashed line would move both sides of this together. Those are §11's grades <em>the five
    /// reach</em> and not all of them: §9.1's absent child space is <c>unsupported</c> too, and
    /// none of the five declares a group without one — that case is FS-19 OPEN-37's, and a fixture
    /// for it would commit a workbook pinning the fallback the rig is asked to replace, so
    /// <see cref="ShapeFramePainterTests"/> builds the model directly instead.
    /// </para>
    /// <para>
    /// <b>§10.2's two flags are not the same answer.</b> A hidden frame is <c>skipped</c> and an
    /// <c>fPrintsWithSheet="0"</c> one is <c>rendered</c> — "the standard says the frame does not
    /// print, so not printing it is faithful" — and <c>LAY/shapes-basic</c> carries one of each so
    /// the two cannot be collapsed by accident.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Layer_7_records_one_occurrence_per_frame_per_id(string fixture)
    {
        CompatibilityReport report = LayoutEngineRun.Layout(fixture).Report;

        Dictionary<(string Id, FeatureStatus Status), int> expected = [];
        foreach (ShapeFrame frame in ShapeFixtures.Sheets(fixture).SelectMany(static sheet => sheet.Frames))
        {
            foreach ((string Id, FeatureStatus Status) one in Occurrences(frame))
            {
                expected[one] = expected.GetValueOrDefault(one) + 1;
            }
        }

        foreach (KeyValuePair<(string Id, FeatureStatus Status), int> one in expected)
        {
            report.Features
                .Single(entry => string.Equals(entry.Id, one.Key.Id, StringComparison.Ordinal)
                    && entry.Status == one.Key.Status)
                .Count
                .ShouldBe(one.Value, $"{fixture}: {one.Key.Id} {one.Key.Status}");
        }

        // And nothing else from this front. The five ids FS-19's registry table names are the whole
        // of what a drawing frame can earn — `F-LAY-textbox` among them since RE-1162 phase 5 drew
        // a body — so an arm that reported a frame twice, or under a second id, shows up here rather
        // than in a count. The sheet's own rows (F-LAY-margins, F-LAY-scale, …) are FS-03's and are
        // not this front's to account for.
        string[] drawn =
        [
            Features.F_LAY_Shape,
            Features.F_LAY_ShapeGeometryOther,
            Features.F_LAY_Connector,
            Features.F_LAY_GroupShape,
            Features.F_LAY_Textbox,
        ];

        report.Features
            .Where(entry => drawn.Contains(entry.Id, StringComparer.Ordinal))
            .Select(static entry => (entry.Id, entry.Status))
            .Order()
            .ShouldBe(expected.Keys.Order(), fixture);
    }

    /// <summary>
    /// FS-19's Warning-codes table: which W42xx rows each fixture raises, and how many of each.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every count is a cadence claim.</b> W4205 is "once per frame, not once per effect"; W4207
    /// is once per frame however many line ends it states; W4212 is once per <em>sheet</em> carrying
    /// a count of frames. A code raised per occurrence of its construct rather than per frame would
    /// fail here rather than quietly inflate the report.
    /// </para>
    /// <para>
    /// <b>W4212's count is the sheet's pagination, read off the grid.</b> A page's slice is eight
    /// columns of 60.36 pt and thirty-four rows of 19.92 pt, so a frame is cut exactly when its ink
    /// crosses column 8/9 or row 34/35: half the width of a line that ends on the break is enough, and so is a
    /// text that runs out of its shape.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    /// <param name="cutByABreak">How many of the sheet's frames a page break cuts (W4212's count).</param>
    [Theory]
    [InlineData(ShapeFixtures.ShapesBasic, 2)]
    [InlineData(ShapeFixtures.Connectors, 14)]
    [InlineData(ShapeFixtures.GroupShapes, 0)]
    [InlineData(ShapeFixtures.ShapeRotation, 3)]
    [InlineData(ShapeFixtures.TextboxRich, 13)]
    public void Layer_7_raises_the_W42xx_rows_its_rules_state(string fixture, int cutByABreak)
    {
        CompatibilityReport report = LayoutEngineRun.Layout(fixture).Report;

        Dictionary<string, int> expected = new(StringComparer.Ordinal);
        foreach (ShapeFrame frame in ShapeFixtures.Sheets(fixture).SelectMany(static sheet => sheet.Frames))
        {
            foreach (string code in Codes(frame).Concat(TextCodes(frame)))
            {
                expected[code] = expected.GetValueOrDefault(code) + 1;
            }
        }

        if (cutByABreak > 0)
        {
            expected[ShapeWarnings.FrameCutByPageBreak] = 1;
        }

        // §7.5's W4208, once for the sheet, wherever a turned body put a run on the page as an
        // outline — FS-03 §8.6's W3017 cadence.
        if (ShapeFixtures.Sheets(fixture).SelectMany(static sheet => sheet.Frames).Any(static frame => Outlines(frame, outerTurn: 0)))
        {
            expected[ShapeWarnings.ShapeRunsOutlined] = 1;
        }

        IReadOnlyList<ReportWarning> raised =
            [.. report.Warnings.Where(static warning => warning.Code.StartsWith("W42", StringComparison.Ordinal))];

        raised.GroupBy(static warning => warning.Code, StringComparer.Ordinal)
            .Select(static group => (group.Key, Count: group.Count()))
            .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .ShouldBe(
                expected.Select(static pair => (pair.Key, Count: pair.Value))
                    .OrderBy(static pair => pair.Key, StringComparer.Ordinal),
                fixture);

        // §10.1's count is the sheet's frames and never its pages, which is FS-03 §8.9's W3013
        // cadence taken for the same reason: a cardinality that tracked the pages would change with
        // the paper size.
        if (cutByABreak > 0)
        {
            raised.Single(static warning =>
                    string.Equals(warning.Code, ShapeWarnings.FrameCutByPageBreak, StringComparison.Ordinal))
                .Message
                .ShouldContain($"Drawing frames cut by a page break; drawn clipped per page; frames: {cutByABreak}");
        }
    }

    /// <summary>
    /// A shape whose name is no preset: §2.1 makes the honest flag that row's <em>specified behaviour</em>.
    /// </summary>
    /// <remarks>
    /// The name stands in the occurrence and in W4201, nothing is drawn in its outline, its text is, and the
    /// frame's own <c>F-LAY-shape</c> row is <c>unsupported</c> beside it. The rectangle beside it is drawn.
    /// </remarks>
    [Fact]
    public void A_shape_of_no_known_preset_prints_its_text_and_is_named()
    {
        CompatibilityReport report = LayoutEngineRun.Layout("LAY/unknown-preset").Report;

        FeatureEntry other = report.Features.Single(static entry =>
            string.Equals(entry.Id, Features.F_LAY_ShapeGeometryOther, StringComparison.Ordinal));

        other.Status.ShouldBe(FeatureStatus.Unsupported);
        other.Count.ShouldBe(1);
        other.Detail.ShouldNotBeNull().ShouldContain("noSuchShape");
        other.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("No such preset");

        ReportWarning w4201 = report.Warnings.Single(static warning =>
            string.Equals(warning.Code, ShapeWarnings.PresetNotImplemented, StringComparison.Ordinal));
        w4201.Message.ShouldContain("noSuchShape");
        w4201.Location.ShouldNotBeNull().ObjectId.ShouldBe("No such preset");

        report.Feature(Features.F_LAY_Shape, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
        report.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        report.Feature(Features.F_LAY_Textbox, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    /// <summary><c>LAY/shapes-basic</c>'s two frames that are not drawn: §10.2's two flags.</summary>
    [Fact]
    public void Shapes_basic_flags_its_two_unprinted_frames()
    {
        CompatibilityReport report = LayoutEngineRun.Layout(ShapeFixtures.ShapesBasic).Report;

        // §10.2's two rows, which are two different answers: the hidden frame is `skipped` and the
        // unprinted one is `rendered` with a detail, and neither draws.
        report.Features
            .Single(static entry => string.Equals(entry.Id, Features.F_LAY_Shape, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Skipped)
            .Locations
            .ShouldHaveSingleItem()
            .ObjectId
            .ShouldBe("Hidden Rect");

        report.Features
            .Single(static entry => string.Equals(entry.Id, Features.F_LAY_Shape, StringComparison.Ordinal)
                && entry.Status == FeatureStatus.Rendered)
            .Locations
            .Select(static location => location.ObjectId)
            .ShouldContain("Unprinted Rect");
    }

    /// <summary>Every occurrence one declared frame owes layer 7, by id and status.</summary>
    private static IEnumerable<(string Id, FeatureStatus Status)> Occurrences(ShapeFrame frame)
    {
        string id = frame.Element switch
        {
            ShapeFrameElement.Connector => Features.F_LAY_Connector,
            ShapeFrameElement.Group => Features.F_LAY_GroupShape,
            _ => Features.F_LAY_Shape,
        };

        if (frame.Hidden)
        {
            // §10.2 and §3: a hidden frame, and a hidden member of a group, are `skipped` under the
            // id of the frame they belong to — and a hidden frame's body is skipped with it.
            yield return (id, FeatureStatus.Skipped);
            if (Draws(frame.Text) || (frame.Members ?? []).Any(HasText))
            {
                yield return (Features.F_LAY_Textbox, FeatureStatus.Skipped);
            }

            yield break;
        }

        yield return (id, Grade(frame));

        // §2.1's second row, ONCE for the frame: §9.3 gives a member no registry row of its own, so
        // a group holding two such members is one row and not two. The walk is the whole subtree
        // because the frame is the whole subtree (§9.1).
        if (HasNoPreset(frame))
        {
            yield return (Features.F_LAY_ShapeGeometryOther, FeatureStatus.Unsupported);
        }

        foreach ((string Id, FeatureStatus Status) named in Members(frame))
        {
            yield return named;
        }

        // §7 and §11: ONE `F-LAY-textbox` for the frame however many of its shapes carry a body —
        // `approximated` when one of §7's rules fired in any of them, `rendered` otherwise, and
        // `rendered` with §10.2's sentence for a frame that does not print.
        if (HasText(frame))
        {
            yield return (
                Features.F_LAY_Textbox,
                frame.Anchor.PrintsWithSheet && TextCodes(frame).Any()
                    ? FeatureStatus.Approximated
                    : FeatureStatus.Rendered);
        }
    }

    /// <summary>Whether a declared body carries a run of characters to draw (FS-19 §7).</summary>
    private static bool Draws(ShapeText? text) =>
        text is not null
        && text.Paragraphs.Any(static paragraph => paragraph.Runs.Any(static run => !run.Break && run.Text.Length > 0));

    /// <summary>Whether a frame, or a member of it that is drawn, carries a body that draws.</summary>
    private static bool HasText(ShapeFrame frame) =>
        !frame.Hidden && (Draws(frame.Text) || (frame.Members ?? []).Any(HasText));

    /// <summary>
    /// The W4209 rows one frame's bodies raise: one per (shape, rule), the cadence FS-19's
    /// Warning-codes section gives a row that carries an <c>{objectId}</c> and states no cadence.
    /// </summary>
    /// <remarks>
    /// The declaration walked by §7.2–§7.5's own rules: a paragraph stating <c>just</c> or
    /// <c>dist</c>, a bullet on a paragraph that draws text, an underline or strike style FS-06 §8
    /// has no row for, <c>ellipsis</c>, an overflow clip on a turned body, and the three script
    /// arrangements drawn as <c>vert</c>. A frame that does not print reaches none of them.
    /// </remarks>
    private static IEnumerable<string> TextCodes(ShapeFrame frame) =>
        frame.Hidden || !frame.Anchor.PrintsWithSheet
            ? []
            : TextRules(frame, outerTurn: 0).Select(static _ => ShapeWarnings.TextApproximated);

    /// <summary>The distinct §7 rules each body under a frame reaches, one entry per (shape, rule).</summary>
    private static IEnumerable<string> TextRules(ShapeFrame frame, long outerTurn)
    {
        if (frame.Hidden)
        {
            yield break;
        }

        long turn = outerTurn + Turn(frame.Transform);
        if (frame.Text is { } text && Draws(text))
        {
            HashSet<string> rules = new(StringComparer.Ordinal);
            foreach (ShapeParagraph paragraph in text.Paragraphs)
            {
                if (!paragraph.Runs.Any(static run => !run.Break && run.Text.Length > 0))
                {
                    continue;
                }

                if (paragraph.Alignment is "just" or "dist")
                {
                    rules.Add("justified");
                }

                if (paragraph.BulletChar is { Length: > 0 } || paragraph.BulletAutoNumber is not null)
                {
                    rules.Add("bullet");
                }

                if (paragraph.Runs.Any(static run => !run.Break
                    && (run.Underline is not (null or "none" or "sng" or "dbl") || run.Strike == "dblStrike")))
                {
                    rules.Add("decoration");
                }
            }

            if (text.VerticalOverflow == "ellipsis")
            {
                rules.Add("ellipsis");
            }

            bool level = Net(text, turn) % FullTurn == 0 && turn % HalfTurn == 0;
            if (!level && (text.VerticalOverflow is "clip" or "ellipsis" || text.HorizontalOverflow == "clip"))
            {
                rules.Add("turned clip");
            }

            if (text.Vertical is "eaVert" or "mongolianVert" or "wordArtVertRtl")
            {
                rules.Add("vertical script");
            }

            foreach (string rule in rules.Order(StringComparer.Ordinal))
            {
                yield return rule;
            }
        }

        foreach (ShapeFrame member in frame.Members ?? [])
        {
            foreach (string rule in TextRules(member, turn))
            {
                yield return rule;
            }
        }
    }

    /// <summary>
    /// Whether a frame puts any text on the page as §7.5's outlines: a body that draws, turned by a
    /// net angle that is not a whole turn.
    /// </summary>
    private static bool Outlines(ShapeFrame frame, long outerTurn)
    {
        if (frame.Hidden || !frame.Anchor.PrintsWithSheet)
        {
            return false;
        }

        long turn = outerTurn + Turn(frame.Transform);
        return (frame.Text is { } text && Draws(text) && Net(text, turn) % FullTurn != 0)
            || (frame.Members ?? []).Any(member => Outlines(member, turn));
    }

    /// <summary>A full turn in <c>ST_Angle</c>'s units.</summary>
    private const long FullTurn = 21_600_000;

    /// <summary>A half turn.</summary>
    private const long HalfTurn = 10_800_000;

    /// <summary>
    /// The turn one declared transform gives its text, as FS-19 §7.5 measures it: <c>@rot</c>, and a
    /// half turn for <c>@flipV</c> — record §3.10's <c>[-1 0 0 -1]</c> — and nothing for
    /// <c>@flipH</c>. None of these fixtures' bodies sits under a flipped group, so the mirror the
    /// painter carries down a chain is not needed to state them.
    /// </summary>
    private static long Turn(ShapeTransform? transform) =>
        transform is null ? 0 : transform.Rotation + (transform.FlipV ? HalfTurn : 0);

    /// <summary>§7.5's net turn: the chain's unless <c>@upright</c>, plus the body's <c>@rot</c> and <c>@vert</c>'s quarter turns.</summary>
    private static long Net(ShapeText text, long turn)
    {
        long net = (text.Upright == true ? 0 : turn) + text.Rotation + text.Vertical switch
        {
            "vert" or "eaVert" or "mongolianVert" or "wordArtVertRtl" => 5_400_000,
            "vert270" => 16_200_000,
            _ => 0,
        };

        return ((net % FullTurn) + FullTurn) % FullTurn;
    }

    /// <summary>
    /// The occurrences a group's members add to their frame's — §9.3's members that name themselves.
    /// </summary>
    /// <remarks>
    /// <b>A member that is not drawn at all names itself; a deviation inside a drawn member does
    /// not.</b> So a hidden member and a nested group are here, at any depth, and an ordinary
    /// member's unknown preset or reduced line is not — that is the frame's grade and the frame's
    /// single row, which is what <see cref="Grade"/> and <see cref="HasNoPreset"/> account for. A hidden
    /// member is not descended into, because the painter draws neither it nor anything under it.
    /// </remarks>
    private static IEnumerable<(string Id, FeatureStatus Status)> Members(ShapeFrame frame)
    {
        foreach (ShapeFrame member in frame.Members ?? [])
        {
            if (member.Hidden)
            {
                yield return (Features.F_LAY_GroupShape, FeatureStatus.Skipped);
                continue;
            }

            if (member.Element == ShapeFrameElement.Group)
            {
                yield return (Features.F_LAY_GroupShape, Grade(member));
            }

            foreach ((string Id, FeatureStatus Status) deeper in Members(member))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Whether this frame or anything under it states a name that is no preset (§2.1).</summary>
    private static bool HasNoPreset(ShapeFrame frame)
    {
        if (frame.Hidden || !frame.Anchor.PrintsWithSheet)
        {
            return false;
        }

        if (frame.Preset is { } preset && !PresetGeometryTable.TryGet(preset, out _))
        {
            return true;
        }

        return (frame.Members ?? []).Any(HasNoPreset);
    }

    /// <summary>The grade FS-19 §2–§6 give one frame and the subtree below it.</summary>
    private static FeatureStatus Grade(ShapeFrame frame)
    {
        if (!frame.Anchor.PrintsWithSheet)
        {
            // §10.2: the standard says it does not print, so not printing it is faithful.
            return FeatureStatus.Rendered;
        }

        if (HasNoPreset(frame))
        {
            return FeatureStatus.Unsupported;
        }

        return Codes(frame).Any() ? FeatureStatus.Approximated : FeatureStatus.Rendered;
    }

    /// <summary>Every W42xx row one declared frame raises, at FS-19's own cadence for each.</summary>
    /// <remarks>
    /// <b>The cadence is read off <c>ShapeWarnings.Cadence</c>, which
    /// <see cref="Fs19WarningTableTests"/> pins to FS-19's <em>When</em> column.</b> A frame is a
    /// whole subtree (§9.1), so the walk below reaches a rule once per shape while the table says
    /// most of these rows are raised once per <em>frame</em> — a group with two shadowed members is
    /// one W4205. Deriving the expectation from the column the painter also reads is what stops this
    /// theory encoding one cadence while the document states another; what it does not do is take
    /// the painter's word for it, since the column is FS-19's and the walk below is this file's.
    /// </remarks>
    private static IEnumerable<string> Codes(ShapeFrame frame)
    {
        HashSet<string> once = new(StringComparer.Ordinal);

        foreach (string code in Reached(frame))
        {
            if (ShapeWarnings.Cadence(code) == ShapeWarningCadence.PerFrame && !once.Add(code))
            {
                continue;
            }

            yield return code;
        }
    }

    /// <summary>Every W42xx rule one declared frame and its members reach, before the cadence.</summary>
    /// <remarks>
    /// The walk mirrors <c>ShapeFramePainter</c>'s sections in FS-19's own order, and a hidden
    /// member reaches none: it is not drawn, so no rule of §2–§6 reaches it.
    /// </remarks>
    private static IEnumerable<string> Reached(ShapeFrame frame)
    {
        if (frame.Hidden || !frame.Anchor.PrintsWithSheet)
        {
            yield break;
        }

        if (frame.Preset is { } preset && !PresetGeometryTable.TryGet(preset, out _))
        {
            yield return ShapeWarnings.PresetNotImplemented;
            yield break;
        }

        switch (frame.Fill?.Kind)
        {
            case ShapeFillKind.Gradient:
                yield return ShapeWarnings.GradientBanded;
                break;

            default:
                break;
        }

        if (frame.Line is { } line)
        {
            if (Heads(line.Head) || Heads(line.Tail))
            {
                yield return ShapeWarnings.ArrowheadApproximated;
            }

            if (line.Alignment is not null)
            {
                yield return ShapeWarnings.LineApproximated;
            }
        }

        foreach (ShapeFrame member in frame.Members ?? [])
        {
            foreach (string code in Reached(member))
            {
                yield return code;
            }
        }
    }

    /// <summary>Whether a declared line end states a type §5.2 draws.</summary>
    private static bool Heads(ShapeLineEnd? end) =>
        end is { } stated && !string.Equals(stated.Type, "none", StringComparison.Ordinal);

    /// <summary>
    /// Two runs over the same bytes produce byte-identical canonical IR, on all five (FS-00 §3 R4).
    /// </summary>
    /// <remarks>
    /// The rule this front could break is FS-19 §2.3 rule 8's: every angle goes through
    /// <see cref="DegreeTrig"/> rather than through <c>libm</c>, whose results differ across
    /// platforms. A double run in one process cannot see that difference — what it does see is a
    /// dictionary iterated in hash order, a <c>DateTime</c> reached for, or a collection ordered by
    /// something that is not the declaration, which are the failures determinism actually meets here.
    /// </remarks>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Two_runs_over_one_workbook_serialize_alike(string fixture)
    {
        LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(fixture).Canonical, fixture);
    }

    /// <summary>The five fixtures FS-19 states, as theory data.</summary>
    public static TheoryData<string> Fixtures =>
    [
        ShapeFixtures.ShapesBasic,
        ShapeFixtures.Connectors,
        ShapeFixtures.GroupShapes,
        ShapeFixtures.ShapeRotation,
        ShapeFixtures.TextboxRich,
    ];

    /// <summary>Every frame's ink on every page of one fixture, in emission order.</summary>
    private static List<IReadOnlyList<Painted>> Ink(string fixture)
    {
        DocumentIr ir = LayoutEngineRun.Layout(fixture).Result.Ir;
        List<IReadOnlyList<Painted>> pages = [];

        foreach (IrPage page in ir.Pages)
        {
            List<Painted> painted = [];

            // The body clip FS-03 §12 opens for layers 2-7 is the page's first save, and layer 7's
            // own groups sit directly inside it: a group is a save at depth one whose next op is a
            // clipRect, and it runs to its OWN restore — a text body's §7.4 clip nests a second
            // save/restore pair inside it. None of these fixtures' cells needs §8.10's wrapper, so a
            // depth-one group is a frame's.
            int depth = 0;
            for (int at = 0; at < page.Ops.Count; at++)
            {
                if (page.Ops[at] is IrRestoreOp)
                {
                    depth--;
                    continue;
                }

                if (page.Ops[at] is not IrSaveOp)
                {
                    continue;
                }

                if (depth != 1 || at + 1 >= page.Ops.Count || page.Ops[at + 1] is not IrClipRectOp clip)
                {
                    depth++;
                    continue;
                }

                List<IrPathSeg> segments = [];
                List<IrRect> pictures = [];
                int fills = 0;
                int strokes = 0;
                int texts = 0;
                int nested = 0;
                int end = at + 2;
                for (; end < page.Ops.Count; end++)
                {
                    switch (page.Ops[end])
                    {
                        case IrSaveOp:
                            nested++;
                            continue;

                        case IrRestoreOp when nested == 0:
                            break;

                        case IrRestoreOp:
                            nested--;
                            continue;

                        case IrFillPathOp fill:
                            fills++;
                            segments.AddRange(fill.Path);
                            continue;

                        case IrStrokePathOp stroke:
                            strokes++;
                            segments.AddRange(stroke.Path);
                            continue;

                        case IrTextOp:
                            texts++;
                            continue;

                        case IrImageOp picture:
                            pictures.Add(picture.Rect);
                            continue;

                        default:
                            continue;
                    }

                    break;
                }

                // A frame whose only ink is a level text body — §2.1's unknown preset with its body
                // still drawn — is a group with no path, and still one frame.
                if (fills + strokes + texts + pictures.Count > 0)
                {
                    painted.Add(new Painted(clip.Rect, Bounds(segments), fills, strokes, texts, pictures));
                }

                // The group's own restore closes it, so the depth is where it was.
                at = end;
            }

            pages.Add(painted);
        }

        return pages;
    }

    /// <summary>The bounding box of a list of path segments' coordinates.</summary>
    private static IrRect Bounds(IReadOnlyList<IrPathSeg> segments)
    {
        double minX = double.MaxValue;
        double minY = double.MaxValue;
        double maxX = double.MinValue;
        double maxY = double.MinValue;

        foreach (IrPathSeg segment in segments)
        {
            for (int at = 0; at + 1 < segment.Args.Length; at += 2)
            {
                minX = Math.Min(minX, segment.Args[at]);
                maxX = Math.Max(maxX, segment.Args[at]);
                minY = Math.Min(minY, segment.Args[at + 1]);
                maxY = Math.Max(maxY, segment.Args[at + 1]);
            }
        }

        return new IrRect(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>
    /// One two-cell anchor as a page rectangle: the cells it covers, less the strip's own columns.
    /// </summary>
    /// <param name="fromCol1">The 1-based first column, as the README's table names it.</param>
    /// <param name="fromRow1">The 1-based first row.</param>
    /// <param name="toCol1">The 1-based last column the frame covers — <c>xdr:to</c> less one.</param>
    /// <param name="toRow1">The 1-based last row it covers.</param>
    /// <param name="strip">How many columns the page's slice starts after, zero on the first strip.</param>
    private static IrRect Rect(int fromCol1, int fromRow1, int toCol1, int toRow1, int strip = 0) => new(
        BodyLeftPt + ((fromCol1 - 1 - strip) * ShapeFixtures.ColumnWidthPt),
        BodyTopPt + ((fromRow1 - 1) * ShapeFixtures.RowHeightPt),
        (toCol1 - fromCol1 + 1) * ShapeFixtures.ColumnWidthPt,
        (toRow1 - fromRow1 + 1) * ShapeFixtures.RowHeightPt);

    /// <summary>§3's rotation about a box's centre, as the box's own axis-aligned bounding box.</summary>
    /// <param name="box">The frame rectangle.</param>
    /// <param name="rotation">The <c>@rot</c>, in 60000ths of a degree — <see cref="DegreeTrig"/>'s own unit.</param>
    /// <returns>The bounding box of the turned rectangle, about the same centre.</returns>
    private static IrRect Turned(IrRect box, double rotation)
    {
        double cos = Math.Abs(DegreeTrig.Cos(rotation));
        double sin = Math.Abs(DegreeTrig.Sin(rotation));

        double width = (box.W * cos) + (box.H * sin);
        double height = (box.W * sin) + (box.H * cos);

        return new IrRect(
            box.X + ((box.W - width) / 2.0),
            box.Y + ((box.H - height) / 2.0),
            width,
            height);
    }

    /// <summary>How many columns the first page holds: a ninth would end 543.24 pt from the margin.</summary>
    private const int StripColumns = 8;

    /// <summary>
    /// The frames of a sheet of two column strips, each given by its rectangle on the sheet: every page holds the
    /// ones that reach into its strip, moved by the strip's first column.
    /// </summary>
    private static void OnEveryPage(IReadOnlyList<IReadOnlyList<Painted>> pages, params Expect[] sheet)
    {
        const double Cut = BodyLeftPt + (StripColumns * ShapeFixtures.ColumnWidthPt);

        pages.Count.ShouldBe(2);
        Frames(pages[0], [.. sheet.Where(static frame => frame.Bounds.X < Cut - TolerancePt)]);
        Frames(pages[1], [.. sheet
            .Where(static frame => frame.Bounds.X + frame.Bounds.W > Cut + TolerancePt)
            .Select(static frame => frame with
            {
                Bounds = frame.Bounds with { X = frame.Bounds.X - (StripColumns * ShapeFixtures.ColumnWidthPt) },
                Fills = frame.Fills - frame.Fewer,
            })]);
    }

    /// <summary>Every frame of one page, in order, against its name, rectangle and op counts.</summary>
    private static void Frames(IReadOnlyList<Painted> page, params Expect[] expected)
    {
        page.Count.ShouldBe(expected.Length);

        for (int at = 0; at < expected.Length; at++)
        {
            Expect one = expected[at];

            page[at].Texts.ShouldBe(one.Texts, one.Name);
            page[at].Pictures.Count.ShouldBe(one.Pictures, one.Name);
            if (one.Fills + one.Strokes == 0)
            {
                foreach (IrRect picture in page[at].Pictures)
                {
                    Inside(one.Bounds, picture);
                    Inside(picture, new IrRect(one.Bounds.X - 0.75, one.Bounds.Y - 0.75, one.Bounds.W + 1.5, one.Bounds.H + 1.5));
                }

                // No path, so no rectangle to compare: the frame's ink is its level body alone.
                page[at].Fills.ShouldBe(0, one.Name);
                page[at].Strokes.ShouldBe(0, one.Name);
                continue;
            }

            if (one.Spans)
            {
                page[at].Bounds.X.ShouldBe(one.Bounds.X, TolerancePt, one.Name);
                page[at].Bounds.Y.ShouldBe(one.Bounds.Y, TolerancePt, one.Name);
                page[at].Bounds.W.ShouldBe(one.Bounds.W, TolerancePt, one.Name);
                page[at].Bounds.H.ShouldBe(one.Bounds.H, TolerancePt, one.Name);
            }
            else
            {
                Inside(page[at].Bounds, one.Bounds);
            }

            page[at].Fills.ShouldBe(one.Fills, one.Name);
            page[at].Strokes.ShouldBe(one.Strokes, one.Name);
        }
    }

    /// <summary>One rectangle wholly inside another, within the tolerance.</summary>
    private static void Inside(IrRect inner, IrRect outer)
    {
        inner.X.ShouldBeGreaterThanOrEqualTo(outer.X - TolerancePt);
        inner.Y.ShouldBeGreaterThanOrEqualTo(outer.Y - TolerancePt);
        (inner.X + inner.W).ShouldBeLessThanOrEqualTo(outer.X + outer.W + TolerancePt);
        (inner.Y + inner.H).ShouldBeLessThanOrEqualTo(outer.Y + outer.H + TolerancePt);
    }
}
