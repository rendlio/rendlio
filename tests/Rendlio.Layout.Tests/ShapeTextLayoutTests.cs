using System.Buffers.Binary;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.ShapeTextMarkup;
using LayoutTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7's <see cref="ShapeTextLayout"/> over a conversion's own shaper, at the edges the
/// committed bodies do not reach — every placement stated as arithmetic over the bundled face's
/// metrics, the way the LAY READMEs state theirs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The face is Carlito</b>, FS-06 §3's substitute for the Calibri the Normal style names, which
/// is what a run naming no face is drawn in (OPEN-41). Its <c>hhea</c> states an ascender of 1950 and
/// a descender of −550 over 2048 units and no line gap, so at 11 pt the ascent is 10.4736328125 pt,
/// the descent 2.9541015625 pt and FS-06 §5's line height 13.427734375 pt.
/// <see cref="The_bundled_face_has_the_metrics_every_row_below_is_written_in"/> holds those numbers
/// to the face, so every other row can be written as the arithmetic it is.
/// </para>
/// <para>
/// <b>The text rectangle is 100 × 50 pt at the origin and the shape is not turned</b> unless a row
/// says otherwise, so §7.1's default insets put the body rect at (7.2, 3.6, 85.6, 42.8).
/// </para>
/// </remarks>
public sealed class ShapeTextLayoutTests
{
    /// <summary>Carlito's ascender over its em.</summary>
    private const double Ascent = 1950.0 / 2048.0;

    /// <summary>Carlito's descender over its em, as a magnitude.</summary>
    private const double Descent = 550.0 / 2048.0;

    /// <summary>FS-06 §5's line height at 11 pt: <c>(ascent + descent + gap) × size</c>.</summary>
    private const double LineHeight11 = (Ascent + Descent) * 11.0;

    /// <summary>§7.1's <c>@lIns</c> default, 91440 EMU.</summary>
    private const double LeftInset = 7.2;

    /// <summary>§7.1's <c>@tIns</c> default, 45720 EMU.</summary>
    private const double TopInset = 3.6;

    /// <summary>What two coordinates reached by different arithmetic may differ by.</summary>
    private const double Tolerance = 1e-9;

    private static readonly IrRect TextRect = new(0.0, 0.0, 100.0, 50.0);

    private static readonly ReportLocation Where = new("Sheet1", "A1", "Text Box 1");

    [Fact]
    public void The_bundled_face_has_the_metrics_every_row_below_is_written_in()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var stage = ShapeTextStage.Create(report);

        ResolvedFont face = stage.Fonts.Resolve(new FontKey("Calibri", Bold: false, Italic: false), Where);
        FontMetrics metrics = stage.Fonts.MetricsOf(face);

        face.UsedFamily.ShouldBe("Carlito");
        metrics.Ascent.ShouldBe(Ascent);
        metrics.Descent.ShouldBe(Descent);
        metrics.LineGap.ShouldBe(0.0);
        metrics.LineHeightPt(11.0).ShouldBe(13.427734375, Tolerance);
    }

    /// <summary>
    /// §7.1 and FS-03 §8.3 over one run: the pen at the left inset, the baseline one ascent below the
    /// top inset — 3.6 + 10.4736328125 — black (OPEN-13), at 11 pt (OPEN-14).
    /// </summary>
    [Fact]
    public void A_single_run_sits_at_the_default_insets_one_ascent_below_the_top()
    {
        ShapeTextResult laid = Lay(Body(Paragraph(null, Run("Text"))));

        IrTextOp text = laid.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        text.XPt.ShouldBe(LeftInset, Tolerance);
        text.YBaselinePt.ShouldBe(14.0736328125, Tolerance);
        text.SizePt.ShouldBe(11.0);
        text.Rgba.ShouldBe(0x000000FFu);
        text.Unicode.ShouldBe("Text");

        laid.Ops.Count.ShouldBe(1, "a level body with no decoration is its text ops and nothing else");
        laid.Clip.ShouldBeNull();
        laid.OutlinedRuns.ShouldBe(0);
        laid.FaceWithoutOutlines.ShouldBeNull();
    }

    /// <summary>
    /// §7.1's control: a body stating its insets away puts the same run at the rect's own corner — a
    /// reading that ignored the attributes and one that ignored the defaults part company here.
    /// </summary>
    [Fact]
    public void Stated_insets_replace_the_standards_defaults()
    {
        BodyProperties none = BodyProperties.Default with { LeftInset = 0, TopInset = 0, RightInset = 0, BottomInset = 0 };

        IrTextOp text = Lay(Body(none, Paragraph(null, Run("Text")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        text.XPt.ShouldBe(0.0, Tolerance);
        text.YBaselinePt.ShouldBe(Ascent * 11.0, Tolerance);
    }

    /// <summary>
    /// §7.3's <c>@sz</c>: hundredths of a point, so <c>sz="100"</c> is one point; absent is 1100.
    /// </summary>
    [Fact]
    public void Sz_100_is_one_point_and_an_absent_sz_is_eleven()
    {
        ShapeTextResult laid = Lay(Body(
            Paragraph(null, Run("tiny", Properties(size: 100))),
            Paragraph(null, Run("plain"))));

        laid.Ops.OfType<IrTextOp>().Select(static op => op.SizePt).ShouldBe([1.0, 11.0]);

        // And the one-point line is one point's band: the second baseline sits the first line's
        // descent plus the second's ascent below the first.
        IrTextOp[] texts = [.. laid.Ops.OfType<IrTextOp>()];
        texts[0].YBaselinePt.ShouldBe(TopInset + Ascent, Tolerance);
        texts[1].YBaselinePt.ShouldBe(TopInset + ((Ascent + Descent) * 1.0) + (Ascent * 11.0), Tolerance);
    }

    /// <summary>
    /// §7.4's <c>@fontScale</c> "applied as stated": every run's size times the factor, an absent
    /// <c>@sz</c>'s 11 pt included.
    /// </summary>
    [Fact]
    public void FontScale_25000_quarters_every_run_including_one_that_states_no_size()
    {
        BodyProperties scaled = BodyProperties.Default with
        {
            Autofit = new TextAutofit(TextAutofitKind.Normal, FontScale: 25000, LineSpaceReduction: null),
        };

        ShapeTextResult laid = Lay(Body(
            scaled,
            Paragraph(null, Run("big", Properties(size: 2000))),
            Paragraph(null, Run("plain"))));

        laid.Ops.OfType<IrTextOp>().Select(static op => op.SizePt).ShouldBe([5.0, 2.75]);
    }

    /// <summary>
    /// §7.4's <c>@lnSpcReduction</c> on a body of one line: it comes off the line's own 100 %, so the
    /// band and the baseline in it shrink by the same fraction (OPEN-15's reading) — and the line is
    /// still drawn.
    /// </summary>
    [Fact]
    public void LnSpcReduction_on_a_single_line_shrinks_its_band_and_drops_nothing()
    {
        BodyProperties reduced = BodyProperties.Default with
        {
            Autofit = new TextAutofit(TextAutofitKind.Normal, FontScale: null, LineSpaceReduction: 20000),
        };

        IrTextOp text = Lay(Body(reduced, Paragraph(null, Run("Text")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        text.YBaselinePt.ShouldBe(TopInset + (0.8 * Ascent * 11.0), Tolerance);
        text.SizePt.ShouldBe(11.0, "lnSpcReduction is a pitch and not a size");

        // The control: two lines, whose gap is the whole reduced pitch.
        IrTextOp[] two = [.. Lay(Body(reduced, Paragraph(null, Run("one")), Paragraph(null, Run("two")))).Ops.OfType<IrTextOp>()];
        (two[1].YBaselinePt - two[0].YBaselinePt).ShouldBe(0.8 * LineHeight11, Tolerance);
    }

    /// <summary>
    /// ECMA-376 §21.1.2.1.3: <c>@lnSpcReduction</c> "applies only to paragraphs with percentage line
    /// spacing", so a pitch stated in points keeps its points under it.
    /// </summary>
    [Fact]
    public void LnSpcReduction_leaves_a_points_pitch_as_stated()
    {
        BodyProperties reduced = BodyProperties.Default with
        {
            Autofit = new TextAutofit(TextAutofitKind.Normal, FontScale: null, LineSpaceReduction: 20000),
        };

        ParagraphProperties eighteen = ParagraphProperties.Inherited with
        {
            LineSpacing = new TextSpacing(TextSpacingUnit.Points, 1800),
        };

        IrTextOp[] texts = [.. Lay(Body(reduced, Paragraph(eighteen, Run("one")), Paragraph(eighteen, Run("two")))).Ops.OfType<IrTextOp>()];

        (texts[1].YBaselinePt - texts[0].YBaselinePt).ShouldBe(18.0, Tolerance);

        // The baseline sits as far into the 18 pt band as an ascent sits into a line height, and the
        // reduction moves that no more than it moves the band.
        texts[0].YBaselinePt.ShouldBe(TopInset + (18.0 * Ascent * 11.0 / LineHeight11), Tolerance);
    }

    /// <summary>
    /// FS-19 OPEN-44's reading of an <c>a:spcPct</c> in <c>a:spcBef</c> or <c>a:spcAft</c>: a share of
    /// the line height of the line the spacing sits beside — the next paragraph's first line for
    /// <c>a:spcBef</c>, the paragraph's own last line for <c>a:spcAft</c>.
    /// </summary>
    /// <remarks>
    /// The second paragraph is 22 pt, so the two lines a percentage could be read against have
    /// different heights and the two arms part company: 50 % before it is half of its own 22 pt line,
    /// and 100 % after the 11 pt paragraph is one 11 pt line.
    /// </remarks>
    [Fact]
    public void A_percentage_paragraph_spacing_is_a_share_of_the_adjacent_lines_height()
    {
        double lineHeight22 = (Ascent + Descent) * 22.0;
        ParagraphProperties halfBefore = ParagraphProperties.Inherited with
        {
            SpaceBefore = new TextSpacing(TextSpacingUnit.Percent, 50000),
        };
        ParagraphProperties wholeAfter = ParagraphProperties.Inherited with
        {
            SpaceAfter = new TextSpacing(TextSpacingUnit.Percent, 100000),
        };

        IrTextOp[] before = [.. Lay(Body(
            Paragraph(null, Run("one")),
            Paragraph(halfBefore, Run("two", Properties(size: 2200))))).Ops.OfType<IrTextOp>()];

        (before[1].YBaselinePt - before[0].YBaselinePt).ShouldBe(
            LineHeight11 - (Ascent * 11.0) + (0.5 * lineHeight22) + (Ascent * 22.0),
            Tolerance);

        IrTextOp[] after = [.. Lay(Body(
            Paragraph(wholeAfter, Run("one")),
            Paragraph(null, Run("two", Properties(size: 2200))))).Ops.OfType<IrTextOp>()];

        (after[1].YBaselinePt - after[0].YBaselinePt).ShouldBe(
            LineHeight11 - (Ascent * 11.0) + LineHeight11 + (Ascent * 22.0),
            Tolerance);
    }

    /// <summary>
    /// ECMA-376 §21.1.2.1.1's <c>@spcFirstLastPara</c>, false where omitted: the first paragraph's
    /// <c>a:spcBef</c> and the last paragraph's <c>a:spcAft</c> are not respected unless the body asks,
    /// and the spacing between two paragraphs is respected either way.
    /// </summary>
    /// <remarks>
    /// The last paragraph's <c>a:spcAft</c> is seen from the bottom: under <c>@anchor="b"</c> a
    /// respected 6 pt lifts the block's last descent from the body rect's bottom, 46.4, to 40.4.
    /// </remarks>
    [Fact]
    public void The_bodys_first_and_last_paragraph_spacing_counts_only_when_the_body_asks()
    {
        ParagraphProperties spaced = ParagraphProperties.Inherited with
        {
            SpaceBefore = new TextSpacing(TextSpacingUnit.Points, 1200),
            SpaceAfter = new TextSpacing(TextSpacingUnit.Points, 600),
        };
        BodyProperties edges = BodyProperties.Default with { SpaceFirstLastParagraph = true };

        IrTextOp[] plain = [.. Lay(Body(Paragraph(spaced, Run("one")), Paragraph(spaced, Run("two")))).Ops.OfType<IrTextOp>()];
        plain[0].YBaselinePt.ShouldBe(TopInset + (Ascent * 11.0), Tolerance);
        (plain[1].YBaselinePt - plain[0].YBaselinePt).ShouldBe(LineHeight11 + 6.0 + 12.0, Tolerance);

        IrTextOp[] asked = [.. Lay(Body(edges, Paragraph(spaced, Run("one")), Paragraph(spaced, Run("two")))).Ops.OfType<IrTextOp>()];
        asked[0].YBaselinePt.ShouldBe(TopInset + 12.0 + (Ascent * 11.0), Tolerance);
        (asked[1].YBaselinePt - asked[0].YBaselinePt).ShouldBe(LineHeight11 + 6.0 + 12.0, Tolerance);

        IrTextOp low = Lay(Body(BodyProperties.Default with { Anchor = TextAnchor.Bottom }, Paragraph(spaced, Run("last"))))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        (low.YBaselinePt + (Descent * 11.0)).ShouldBe(TopInset + 42.8, Tolerance);

        IrTextOp lifted = Lay(Body(edges with { Anchor = TextAnchor.Bottom }, Paragraph(spaced, Run("last"))))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        (lifted.YBaselinePt + (Descent * 11.0)).ShouldBe(TopInset + 42.8 - 6.0, Tolerance);
    }

    /// <summary>
    /// A paragraph of nothing but an <c>a:br</c> draws nothing and still takes height — FS-19
    /// OPEN-50's reading of a line that holds no text: the line the break ends is the break's size,
    /// and the line after it, the paragraph's last, is its <c>a:endParaRPr</c>'s, 11 pt where that
    /// states none.
    /// </summary>
    /// <remarks>
    /// The control is the other half of the same row: a break inside a line that does hold text does
    /// not raise it, because a line's size is "the largest piece of text within a line"
    /// (§21.1.2.2.5) and a break is not text.
    /// </remarks>
    [Fact]
    public void A_paragraph_of_only_a_break_draws_nothing_and_takes_two_lines_of_height()
    {
        TextRunProperties large = Properties(size: 2400);

        IrTextOp[] texts = [.. Lay(Body(
            Paragraph(null, Run("one")),
            Paragraph(null, new TextRun.Break(large)),
            Paragraph(null, Run("two")))).Ops.OfType<IrTextOp>()];

        texts.Select(static op => op.Unicode).ShouldBe(["one", "two"]);
        texts[1].YBaselinePt.ShouldBe(
            TopInset + LineHeight11 + ((Ascent + Descent) * 24.0) + LineHeight11 + (Ascent * 11.0),
            Tolerance);

        // The control: a 48 pt break between two runs of 11 pt ends a line of 11 pt.
        IrTextOp[] broken = [.. Lay(Body(
            Paragraph(null, Run("before"), new TextRun.Break(Properties(size: 4800)), Run("after")))).Ops.OfType<IrTextOp>()];

        (broken[1].YBaselinePt - broken[0].YBaselinePt).ShouldBe(LineHeight11, Tolerance);
    }

    /// <summary>
    /// FS-19 OPEN-51: a paragraph stating no <c>@marL</c> and no <c>@indent</c> starts every line at the
    /// body rect's left edge — not at the 347663 and −342900 EMU ECMA-376 §21.1.2.2.7 implies, which
    /// would hang every line after the first 27.37 pt in.
    /// </summary>
    [Fact]
    public void A_wrapped_paragraph_stating_no_margin_starts_every_line_at_the_inset()
    {
        string words = string.Concat(Enumerable.Repeat("several words ", 12));

        IrTextOp[] lines = [.. Lay(Body(Paragraph(null, Run(words)))).Ops.OfType<IrTextOp>()];

        lines.Select(static op => op.YBaselinePt).Distinct().Count().ShouldBeGreaterThan(2);
        lines.ShouldAllBe(static op => Math.Abs(op.XPt - LeftInset) < Tolerance);

        // The control: a stated hanging margin of 20 pt moves every line after the first.
        ParagraphProperties hanging = ParagraphProperties.Inherited with { MarginLeft = 254000, Indent = -254000 };
        IrTextOp[] hung = [.. Lay(Body(Paragraph(hanging, Run(words)))).Ops.OfType<IrTextOp>()];

        hung[0].XPt.ShouldBe(LeftInset, Tolerance);
        hung[1..].ShouldAllBe(static op => Math.Abs(op.XPt - (LeftInset + 20.0)) < Tolerance);
    }

    /// <summary>
    /// ECMA-376 §21.1.2.2.7's <c>@marR</c>: "the text body inset and the marR attributes are
    /// additive", so a right-aligned line ends that far inside the body rect's right edge — 92.8 less
    /// 20 pt — and a wrapped paragraph is filled only to it.
    /// </summary>
    [Fact]
    public void A_right_margin_ends_the_line_that_far_inside_the_inset()
    {
        ParagraphProperties right = ParagraphProperties.Inherited with { Alignment = TextAlignment.Right };

        IrTextOp flush = Lay(Body(Paragraph(right, Run("Text")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        (flush.XPt + Advance(flush)).ShouldBe(LeftInset + 85.6, Tolerance);

        IrTextOp inset = Lay(Body(Paragraph(right with { MarginRight = 254000 }, Run("Text")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        (inset.XPt + Advance(inset)).ShouldBe(LeftInset + 85.6 - 20.0, Tolerance);

        // The fill: with 80 of the body's 85.6 pt given to the margin, each word takes a line of its
        // own — and without it the two share one.
        ParagraphProperties narrow = ParagraphProperties.Inherited with { MarginRight = 1016000 };
        Lay(Body(Paragraph(null, Run("one two")))).Ops.OfType<IrTextOp>()
            .Select(static op => op.YBaselinePt).Distinct().Count().ShouldBe(1);
        Lay(Body(Paragraph(narrow, Run("one two")))).Ops.OfType<IrTextOp>()
            .Select(static op => op.YBaselinePt).Distinct().Count().ShouldBe(2);
    }

    /// <summary>
    /// §7.2's <c>@wrap="none"</c>: hard breaks only, so a run far wider than the rect — wider than any
    /// page — stays one line and overruns the rect rather than being divided.
    /// </summary>
    [Fact]
    public void Wrap_none_keeps_a_line_wider_than_the_page_whole()
    {
        string wide = string.Concat(Enumerable.Repeat("unbroken words ", 80));

        ShapeTextResult unwrapped = Lay(Body(
            BodyProperties.Default with { Wrap = TextWrap.None },
            Paragraph(null, Run(wide))));

        IrTextOp[] texts = [.. unwrapped.Ops.OfType<IrTextOp>()];
        texts.Select(static op => op.YBaselinePt).Distinct().ShouldHaveSingleItem().ShouldBe(14.0736328125, Tolerance);
        texts.Sum(static op => op.Glyphs.Sum(static glyph => glyph.AdvPt)).ShouldBeGreaterThan(842.0, "wider than A4's long side");

        // The control: the same run under the default wrap is divided across many lines.
        Lay(Body(Paragraph(null, Run(wide)))).Ops.OfType<IrTextOp>()
            .Select(static op => op.YBaselinePt).Distinct().Count().ShouldBeGreaterThan(10);
    }

    /// <summary>
    /// §7.2's <c>@anchor="b"</c> over a block taller than the rect: the block's bottom sits on the
    /// rect's bottom, so its top is above the rect — §7.4's default overflow, in the direction the
    /// anchor gives it.
    /// </summary>
    /// <remarks>
    /// Five lines of 13.427734375 pt are 67.138671875 pt against a body rect 22.8 pt tall
    /// (30 − 3.6 − 3.6), so the block's top is at 3.6 + 22.8 − 67.138671875 = −40.738671875, the
    /// first baseline one ascent below that, and the last line's descent ends at the rect's bottom,
    /// 26.4.
    /// </remarks>
    [Fact]
    public void Anchor_b_with_a_block_taller_than_the_rect_overflows_upward()
    {
        TextBody body = Body(
            BodyProperties.Default with { Anchor = TextAnchor.Bottom },
            [.. Enumerable.Range(1, 5).Select(static line => Paragraph(null, Run($"line {line}")))]);

        IrTextOp[] texts = [.. Lay(body, new IrRect(0.0, 0.0, 100.0, 30.0)).Ops.OfType<IrTextOp>()];

        texts.Length.ShouldBe(5);
        texts[0].YBaselinePt.ShouldBe(-40.738671875 + (Ascent * 11.0), Tolerance);
        (texts[^1].YBaselinePt + (Descent * 11.0)).ShouldBe(26.4, Tolerance);
    }

    /// <summary>
    /// A run of nothing but spaces carries characters (<see cref="ShapeTextRules.Draws"/>), so the
    /// body is laid out — and what it puts on the page is the spaces, which have no ink.
    /// </summary>
    [Fact]
    public void A_run_of_only_spaces_is_laid_out_as_one_op_of_spaces()
    {
        ShapeTextResult laid = Lay(Body(Paragraph(null, Run("    "))));

        // One op, not none: FS-03 §8.5's division keeps a line's only characters, and the op is
        // where a reader of the PDF finds the spaces the file stated.
        IrTextOp spaces = laid.Ops.ShouldHaveSingleItem().ShouldBeOfType<IrTextOp>();
        spaces.Unicode.ShouldBe("    ");
        spaces.Glyphs.Count.ShouldBe(4);
        spaces.XPt.ShouldBe(LeftInset, Tolerance);
        spaces.YBaselinePt.ShouldBe(14.0736328125, Tolerance);
        laid.OutlinedRuns.ShouldBe(0);
    }

    /// <summary>
    /// §7.5's own example: <c>vert270</c> inside a shape at <c>rot="5400000"</c> nets to a whole turn,
    /// so the body is drawn as <c>text</c> ops — and laid out across the rect as it stands on the page
    /// (OPEN-48), which the quarter turn has made 42.8 pt wide and 85.6 pt tall.
    /// </summary>
    /// <remarks>
    /// The shape turns about its own centre, (50, 25), which is also the body rect's, so the body's
    /// centre does not move. The layout box is the body rect with its sides exchanged about that
    /// centre — (28.6, −17.8, 42.8, 85.6) — and the first line hangs one ascent below its top.
    /// </remarks>
    [Fact]
    public void Vert270_in_a_quarter_turned_shape_is_level_text_across_the_rect_as_it_stands()
    {
        var chain = TextOrientation.Of(flipH: false, flipV: false, TextOrientation.QuarterTurn);

        ShapeTextResult laid = Lay(
            Body(BodyProperties.Default with { Vertical = TextVertical.Vertical270 }, Paragraph(null, Run("Upright"))),
            TextRect,
            LayoutTransform.Rotate(TextOrientation.QuarterTurn, TextRect),
            chain);

        IrTextOp text = laid.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        laid.Ops.Count.ShouldBe(1, "no outline route: the net turn is zero");
        laid.OutlinedRuns.ShouldBe(0);

        text.XPt.ShouldBe(28.6, Tolerance);
        text.YBaselinePt.ShouldBe(-17.8 + (Ascent * 11.0), Tolerance);
    }

    /// <summary>
    /// §7.5's <c>wordArtVert</c> through FS-06 §9: one op per cluster, centred on a stack axis half the
    /// widest cluster in from the edge <c>@algn</c> names — so the widest cluster starts on the left
    /// inset and a narrower one is centred under it — with the first baseline one ascent below the
    /// block's top and each next one FS-06 §5's line height further down.
    /// </summary>
    /// <remarks>
    /// The controls move the block and nothing inside it: <c>@anchor="b"</c> puts the stack's bottom,
    /// two line heights below its top, on the body rect's bottom; <c>@anchorCtr</c> centres it, so the
    /// axis is the body rect's middle, 7.2 + 85.6 / 2 = 50; and <c>@algn="r"</c> puts the widest
    /// cluster's right edge on the body rect's right, 92.8.
    /// </remarks>
    [Fact]
    public void WordArtVert_stacks_its_clusters_on_an_axis_half_the_widest_one_in_from_the_aligned_edge()
    {
        BodyProperties stacked = BodyProperties.Default with { Vertical = TextVertical.WordArtVertical };

        IrTextOp[] top = [.. Lay(Body(stacked, Paragraph(null, Run("Wi")))).Ops.OfType<IrTextOp>()];
        top.Select(static op => op.Unicode).ShouldBe(["W", "i"]);
        double widest = Advance(top[0]);
        Advance(top[1]).ShouldBeLessThan(widest, "the row needs a narrower cluster for the centring to show");

        top[0].XPt.ShouldBe(LeftInset, Tolerance);
        (top[1].XPt + (Advance(top[1]) / 2.0)).ShouldBe(LeftInset + (widest / 2.0), Tolerance);
        top[0].YBaselinePt.ShouldBe(TopInset + (Ascent * 11.0), Tolerance);
        top[1].YBaselinePt.ShouldBe(TopInset + (Ascent * 11.0) + LineHeight11, Tolerance);

        IrTextOp[] bottom = [.. Lay(Body(stacked with { Anchor = TextAnchor.Bottom }, Paragraph(null, Run("Wi")))).Ops.OfType<IrTextOp>()];
        bottom[0].XPt.ShouldBe(LeftInset, Tolerance);
        bottom[0].YBaselinePt.ShouldBe(TopInset + 42.8 - (2.0 * LineHeight11) + (Ascent * 11.0), Tolerance);
        bottom[1].YBaselinePt.ShouldBe(bottom[0].YBaselinePt + LineHeight11, Tolerance);

        IrTextOp[] centred = [.. Lay(Body(stacked with { AnchorCenter = true }, Paragraph(null, Run("Wi")))).Ops.OfType<IrTextOp>()];
        centred.Length.ShouldBe(2);
        foreach (IrTextOp op in centred)
        {
            (op.XPt + (Advance(op) / 2.0)).ShouldBe(50.0, Tolerance);
        }

        ParagraphProperties right = ParagraphProperties.Inherited with { Alignment = TextAlignment.Right };
        IrTextOp[] flushRight = [.. Lay(Body(stacked, Paragraph(right, Run("Wi")))).Ops.OfType<IrTextOp>()];
        (flushRight[0].XPt + widest).ShouldBe(LeftInset + 85.6, Tolerance);
        flushRight[0].YBaselinePt.ShouldBe(top[0].YBaselinePt, Tolerance);
    }

    /// <summary>
    /// §7.5's outline route, and §7.4's "a rotated body is <c>approximated</c> instead": a turned body
    /// is <c>fillPath</c> glyph outlines, counted for W4208, and a clip it asks for is not given.
    /// </summary>
    [Fact]
    public void A_turned_body_is_outlines_and_gets_no_clip()
    {
        const long thirtyDegrees = 1_800_000;
        var chain = TextOrientation.Of(flipH: false, flipV: false, thirtyDegrees);

        ShapeTextResult laid = Lay(
            Body(BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip }, Paragraph(null, Run("Turned"))),
            TextRect,
            LayoutTransform.Rotate(thirtyDegrees, TextRect),
            chain);

        laid.Ops.ShouldNotBeEmpty();
        laid.Ops.ShouldAllBe(static op => op is IrFillPathOp);
        laid.OutlinedRuns.ShouldBe(1);
        laid.Clip.ShouldBeNull("clipRect is axis-aligned, so a turned body's clip is the approximation §7.4 names");
    }

    /// <summary>
    /// §7.4's exact arm: a level body asking for a clip gets its body rect, bound on the axes it named.
    /// </summary>
    [Fact]
    public void A_level_body_that_asks_for_a_clip_gets_its_body_rect_on_the_axes_it_named()
    {
        ShapeTextClip vertical = Lay(Body(
            BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip },
            Paragraph(null, Run("Clipped")))).Clip.ShouldNotBeNull();

        vertical.Rect.X.ShouldBe(LeftInset, Tolerance);
        vertical.Rect.Y.ShouldBe(TopInset, Tolerance);
        vertical.Rect.W.ShouldBe(85.6, Tolerance);
        vertical.Rect.H.ShouldBe(42.8, Tolerance);
        vertical.Vertical.ShouldBeTrue();
        vertical.Horizontal.ShouldBeFalse();

        ShapeTextClip horizontal = Lay(Body(
            BodyProperties.Default with { HorizontalOverflow = TextOverflow.Clip },
            Paragraph(null, Run("Clipped")))).Clip.ShouldNotBeNull();

        horizontal.Horizontal.ShouldBeTrue();
        horizontal.Vertical.ShouldBeFalse();
    }

    /// <summary>
    /// OPEN-41: a run naming no face — or a scheme slot the theme does not declare, which the reader
    /// keeps raw or leaves null — is drawn in the workbook's <c>Normal</c> family, and FS-06 §1's
    /// resolution of that family is what the report says about it.
    /// </summary>
    [Fact]
    public void A_run_naming_no_face_or_an_undeclared_slot_takes_the_Normal_family()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeTextResult laid = Lay(
            Body(
                Paragraph(null, Run("none")),
                Paragraph(null, Run("major", Properties(scheme: FontScheme.Major))),
                Paragraph(null, Run("slot", Properties(typeface: "+mn-ea"))),
                Paragraph(null, Run("named", Properties(typeface: "Calibri"))),
                Paragraph(null, Run("other", Properties(typeface: "Liberation Serif")))),
            report: report);

        int[] fonts = [.. laid.Ops.OfType<IrTextOp>().Select(static op => op.FontId)];
        fonts.Length.ShouldBe(5);
        fonts[..4].Distinct().ShouldHaveSingleItem("the first four all resolve the Normal family");
        fonts[4].ShouldNotBe(fonts[0], "the control names a face of its own");

        // FS-06 §1 reports its own resolution: Calibri is answered by Carlito, once.
        LayoutReport.Seal(report).Fonts.Substitutions
            .Select(static row => $"{row.Requested}->{row.Used}")
            .ShouldContain("Calibri->Carlito");
    }

    /// <summary>
    /// FS-06 §6.3 over a body: right-to-left text is the shaper's to report, once for the body, and
    /// this module adds nothing to it.
    /// </summary>
    [Fact]
    public void A_right_to_left_run_is_reported_by_FS_06_once_for_the_body()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        Lay(
            Body(Paragraph(null, Run("שלום")), Paragraph(null, Run("עולם"))),
            report: report);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        sealed_.Warnings.Count(static warning => warning.Code == TextWarnings.RightToLeftDetected).ShouldBe(1);
        sealed_.Features.ShouldContain(static entry => entry.Id == Features.F_TXT_Rtl);
    }

    /// <summary>
    /// §7.3's <c>@u</c> through FS-06 §8: a level body's underline is a rule <c>fillRect</c> beside
    /// its text, in the run's colour.
    /// </summary>
    [Fact]
    public void An_underlined_run_draws_FS_06s_rule_beside_its_text()
    {
        var red = ShapeColor.Of(new Rgba(0xC00000FFu));
        ShapeTextResult laid = Lay(Body(Paragraph(null, Run("Under", Properties(underline: "sng", color: red)))));

        IrTextOp text = laid.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        IrFillRectOp rule = laid.Ops.OfType<IrFillRectOp>().ShouldHaveSingleItem();

        text.Rgba.ShouldBe(0xC00000FFu);
        rule.Rgba.ShouldBe(0xC00000FFu);
        rule.Rect.Y.ShouldBeGreaterThan(text.YBaselinePt, "an underline sits below the baseline");
        rule.Rect.X.ShouldBe(text.XPt, Tolerance);
    }

    /// <summary>
    /// FS-19 OPEN-52's reading of a run's <c>a:noFill</c> — ECMA-376 §20.1.8.44's "no fill": the run
    /// puts down no ink, neither its text nor the underline it asks for, and still takes its place in
    /// the line, so the run after it starts where it would have.
    /// </summary>
    [Fact]
    public void A_run_stating_no_fill_keeps_its_place_and_puts_down_no_ink()
    {
        TextRunProperties unfilled = Properties(underline: "sng") with { NonSolidFill = "noFill" };

        ShapeTextResult laid = Lay(Body(Paragraph(null, Run("Gone ", unfilled), Run("Here"))));

        IrTextOp here = laid.Ops.ShouldHaveSingleItem().ShouldBeOfType<IrTextOp>();
        here.Unicode.ShouldBe("Here");
        here.Rgba.ShouldBe(0x000000FFu);

        // The control: the same line with the first run inked in red — its text and its rule drawn,
        // and the second run's pen where it was.
        var red = ShapeColor.Of(new Rgba(0xC00000FFu));
        ShapeTextResult inked = Lay(Body(Paragraph(null, Run("Gone ", Properties(underline: "sng", color: red)), Run("Here"))));

        IrTextOp[] texts = [.. inked.Ops.OfType<IrTextOp>()];
        texts.Select(static op => op.Unicode).ShouldBe(["Gone ", "Here"]);
        inked.Ops.OfType<IrFillRectOp>().ShouldNotBeEmpty();
        here.XPt.ShouldBe(texts[1].XPt, Tolerance);
        here.XPt.ShouldBeGreaterThan(LeftInset);
    }

    /// <summary>
    /// §7.3's bullet: drawn at <c>@marL + @indent</c>, and the first line's text after it but never
    /// left of the margin — the hanging indent's own purpose (OPEN-46).
    /// </summary>
    [Fact]
    public void A_hanging_bullet_sits_at_the_indent_and_its_text_at_the_margin()
    {
        ParagraphProperties hanging = ParagraphProperties.Inherited with
        {
            MarginLeft = 342900,
            Indent = -342900,
            Bullet = new TextBullet.Character("•"),
        };

        IrTextOp[] texts = [.. Lay(Body(Paragraph(hanging, Run("Item")))).Ops.OfType<IrTextOp>()];

        texts.Length.ShouldBe(2);
        texts[0].Unicode.ShouldBe("•");
        texts[0].XPt.ShouldBe(LeftInset, Tolerance);
        texts[1].Unicode.ShouldBe("Item");
        texts[1].XPt.ShouldBe(LeftInset + 27.0, Tolerance);
        texts[1].YBaselinePt.ShouldBe(texts[0].YBaselinePt, "the bullet shares its line's baseline");
    }

    /// <summary>
    /// §7.5's OTTO arm: a turned body whose face carries no TrueType outline is laid out level — drawn
    /// upright — and the result names the face, for the <c>unsupported</c> the frame records.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The face is made here, from a committed one.</b> No face FS-06 §2 bundles is CFF-flavoured
    /// and §1 admits one only through a fonts directory or the system scan, so the face is
    /// <c>TXT/resolve-fonts-dir</c>'s TrueType one with its <c>glyf</c> and <c>loca</c> removed and its
    /// <c>sfntVersion</c> set to <c>'OTTO'</c>, offered through a system font source that holds it in
    /// memory. That is the whole of what FS-06 §13 rule 7 turns on: no <c>glyf</c>, no outline.
    /// Every other table is the committed face's, so FS-06 §1 resolves it by its own name and the
    /// shaper reads its own <c>cmap</c> and <c>hmtx</c>.
    /// </para>
    /// <para>
    /// The face maps the ten digits and nothing else, so the body is digits.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_turned_body_in_a_face_with_no_outline_is_drawn_upright_and_names_the_face()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var shaped = new OttoStage(report);

        TextBody body = Body(
            BodyProperties.Default with { Vertical = TextVertical.Vertical },
            Paragraph(null, Run("2026", Properties(typeface: OttoFamily))));

        ShapeTextResult laid = shaped.Layout.Lay(
            new ShapeTextSite(body, TextRect, LayoutTransform.Identity, TextOrientation.Level, FontColour: null, Where));

        laid.FaceWithoutOutlines.ShouldBe(OttoFamily);
        laid.OutlinedRuns.ShouldBe(0);
        laid.Ops.ShouldAllBe(static op => op is IrTextOp, "drawn upright, so as text");

        // Upright is level: the run sits where an unturned body's would.
        laid.Ops.OfType<IrTextOp>().ShouldHaveSingleItem().XPt.ShouldBe(LeftInset, Tolerance);

        // The control: the same body in a face with outlines takes the outline route.
        ShapeTextResult outlined = shaped.Layout.Lay(
            new ShapeTextSite(
                Body(BodyProperties.Default with { Vertical = TextVertical.Vertical }, Paragraph(null, Run("2026"))),
                TextRect,
                LayoutTransform.Identity,
                TextOrientation.Level,
                FontColour: null,
                Where));

        outlined.FaceWithoutOutlines.ShouldBeNull();
        outlined.OutlinedRuns.ShouldBe(1);
    }

    /// <summary>
    /// The frame's half of the OTTO arm: <c>F-LAY-textbox</c> <c>unsupported</c> with the face named,
    /// no W4208 for runs that were not outlined, and no W4209 — FS-03 §8.6's disposition carries no
    /// code.
    /// </summary>
    [Fact]
    public void A_frame_whose_turned_body_has_no_outline_records_unsupported_naming_the_face()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var shaped = new OttoStage(report);

        TextBody body = Body(
            BodyProperties.Default with { Vertical = TextVertical.Vertical },
            Paragraph(null, Run("2026", Properties(typeface: OttoFamily))));

        ShapeFramePlan? plan = ShapeFramePainter.Plan(TextFrame(body), TextRect, Where, report, shaped.Layout, TestPictures.None);
        plan.ShouldNotBeNull().OutlinedRuns.ShouldBe(0);

        CompatibilityReport sealed_ = LayoutReport.Seal(report);
        FeatureEntry textbox = sealed_.Feature(Features.F_LAY_Textbox, FeatureStatus.Unsupported).ShouldNotBeNull();
        textbox.Detail.ShouldNotBeNull().EndsWith($" Face: {OttoFamily}.", StringComparison.Ordinal).ShouldBeTrue();
        textbox.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(Where.ObjectId);

        sealed_.Warnings.ShouldNotContain(static warning => warning.Code == ShapeWarnings.TextApproximated);
        sealed_.Feature(Features.F_LAY_Shape, FeatureStatus.Rendered).ShouldNotBeNull(
            "the outline is §2's and the body's loss is §7's — one F-LAY-shape and one F-LAY-textbox");
    }

    /// <summary>
    /// §7.3's <c>a:tab</c>, "drawn as U+0020, which is FS-06 OPEN-6's reading": a tab inside a run
    /// reaches FS-06 §6.1's filter as a cell's does, so the run is shaped — and its text published —
    /// exactly as the same run with a space in the tab's place.
    /// </summary>
    [Fact]
    public void A_tab_is_drawn_as_the_space_FS_06_puts_in_its_place()
    {
        IrTextOp tabbed = Lay(Body(Paragraph(null, Run("a\tb")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        IrTextOp spaced = Lay(Body(Paragraph(null, Run("a b")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        tabbed.Unicode.ShouldBe("a b");
        tabbed.Glyphs.ShouldBe(spaced.Glyphs);
        tabbed.XPt.ShouldBe(spaced.XPt);
    }

    /// <summary>
    /// §7.6: "a line feed inside an <c>a:t</c> still ends a line, as it does in a cell" — under the
    /// default wrap and under <c>@wrap="none"</c>, whose division is the hard breaks alone — and the
    /// line after it is one line height further down, at the body's left edge.
    /// </summary>
    [Fact]
    public void A_line_feed_inside_a_run_ends_a_line_whether_or_not_the_body_wraps()
    {
        foreach (BodyProperties properties in new[] { BodyProperties.Default, BodyProperties.Default with { Wrap = TextWrap.None } })
        {
            IrTextOp[] texts = [.. Lay(Body(properties, Paragraph(null, Run("one\ntwo")))).Ops.OfType<IrTextOp>()];

            texts.Select(static op => op.Unicode).ShouldBe(["one", "two"], properties.Wrap.ToString());
            texts[0].YBaselinePt.ShouldBe(TopInset + (Ascent * 11.0), Tolerance);
            (texts[1].YBaselinePt - texts[0].YBaselinePt).ShouldBe(LineHeight11, Tolerance);
            texts[1].XPt.ShouldBe(LeftInset, Tolerance);
        }
    }

    /// <summary>
    /// FS-19 OPEN-50: the empty line two adjacent line feeds inside one <c>a:t</c> leave "takes the
    /// run it was cut from" — so a 24 pt run's empty line is a 24 pt band, not the 11 pt default,
    /// whether the run is its paragraph's only one or an 11 pt run follows it.
    /// </summary>
    /// <remarks>
    /// Two 24 pt pitches separate <c>one</c>'s baseline from <c>two</c>'s: <c>one</c>'s own line and the
    /// empty one. In the second paragraph <c>two</c> shares its line with an 11 pt run, which does not
    /// lower the line's band below its largest piece of text (§21.1.2.2.5) and does not reach back to
    /// the empty line above it.
    /// </remarks>
    [Fact]
    public void The_empty_line_two_line_feeds_leave_takes_the_size_of_the_run_it_was_cut_from()
    {
        double lineHeight24 = (Ascent + Descent) * 24.0;
        TextRunProperties large = Properties(size: 2400);

        IrTextOp[] alone = [.. Lay(Body(Paragraph(null, Run("one\n\ntwo", large)))).Ops.OfType<IrTextOp>()];
        alone.Select(static op => op.Unicode).ShouldBe(["one", "two"]);
        (alone[1].YBaselinePt - alone[0].YBaselinePt).ShouldBe(2.0 * lineHeight24, Tolerance);

        IrTextOp[] followed = [.. Lay(Body(Paragraph(null, Run("one\n\ntwo", large), Run(" small")))).Ops.OfType<IrTextOp>()];
        followed.Select(static op => op.Unicode).ShouldBe(["one", "two", " small"]);
        (followed[1].YBaselinePt - followed[0].YBaselinePt).ShouldBe(2.0 * lineHeight24, Tolerance);
        followed[2].YBaselinePt.ShouldBe(followed[1].YBaselinePt, Tolerance);
    }

    /// <summary>
    /// §7.4's <c>ellipsis</c> row — "clip, no ellipsis glyph": the body rect binds the body's top and
    /// bottom exactly as <c>clip</c> does, and nothing is added to the text.
    /// </summary>
    [Fact]
    public void Ellipsis_clips_as_clip_does_and_adds_no_glyph()
    {
        ShapeTextResult laid = Lay(Body(
            BodyProperties.Default with { VerticalOverflow = TextOverflow.Ellipsis },
            Paragraph(null, Run("Clipped"))));

        ShapeTextClip clip = laid.Clip.ShouldNotBeNull();
        clip.Vertical.ShouldBeTrue();
        clip.Horizontal.ShouldBeFalse();
        clip.Rect.X.ShouldBe(LeftInset, Tolerance);
        clip.Rect.Y.ShouldBe(TopInset, Tolerance);
        clip.Rect.W.ShouldBe(85.6, Tolerance);
        clip.Rect.H.ShouldBe(42.8, Tolerance);

        laid.Ops.ShouldHaveSingleItem().ShouldBeOfType<IrTextOp>().Unicode.ShouldBe("Clipped");
    }

    /// <summary>
    /// §7.2's <c>@anchorCtr</c> over ordinary lines: "centres it horizontally on the block's own
    /// extent rather than on the rect's" — the block of two left-aligned lines moves as one, so the
    /// narrower line keeps its left edge on the wider one's, and the wider line is centred in the
    /// body rect.
    /// </summary>
    /// <remarks>
    /// The second half is the arithmetic's own control: a block whose lines already span the body
    /// rect — one flush left, one flush right — has an extent as wide as the rect, so there is nothing
    /// to centre and neither line moves.
    /// </remarks>
    [Fact]
    public void AnchorCtr_centres_a_block_of_lines_as_one_and_keeps_their_alignment()
    {
        BodyProperties centred = BodyProperties.Default with { AnchorCenter = true };

        IrTextOp[] plain = [.. Lay(Body(Paragraph(null, Run("Wider line")), Paragraph(null, Run("ab")))).Ops.OfType<IrTextOp>()];
        plain.Length.ShouldBe(2);
        plain.ShouldAllBe(static op => Math.Abs(op.XPt - LeftInset) < Tolerance);

        IrTextOp[] block = [.. Lay(Body(centred, Paragraph(null, Run("Wider line")), Paragraph(null, Run("ab")))).Ops.OfType<IrTextOp>()];
        double wide = Advance(block[0]);
        Advance(block[1]).ShouldBeLessThan(wide);

        block[0].XPt.ShouldBe(LeftInset + ((85.6 - wide) / 2.0), Tolerance);
        block[1].XPt.ShouldBe(block[0].XPt, Tolerance, "the narrower line keeps its left edge on the wider one's");
        block[1].YBaselinePt.ShouldBe(plain[1].YBaselinePt, Tolerance, "@anchorCtr moves the block across, never down");

        ParagraphProperties right = ParagraphProperties.Inherited with { Alignment = TextAlignment.Right };
        IrTextOp[] spanning = [.. Lay(Body(centred, Paragraph(null, Run("left")), Paragraph(right, Run("right")))).Ops.OfType<IrTextOp>()];
        spanning[0].XPt.ShouldBe(LeftInset, Tolerance);
        (spanning[1].XPt + Advance(spanning[1])).ShouldBe(LeftInset + 85.6, Tolerance);
    }

    /// <summary>
    /// §7.5's outline route over a decorated run — FS-03 §8.6 step 5's walk: the run's glyphs are one
    /// <c>fillPath</c> and its underline a second, both in the run's colour, and the rule's four
    /// corners are the level body's rule rect put through the same turn. W4208 counts the run once;
    /// a rule is not a run.
    /// </summary>
    /// <remarks>
    /// The turn is the body's own <c>@rot</c> of a half turn, which leaves the layout box as it is
    /// (OPEN-48 exchanges it only a quarter turn apart), so the level body is the same block before
    /// the map. The half turn about the body rect's centre, (50, 25), is <c>p ↦ (100 − x, 50 − y)</c>,
    /// and the corners keep their top-left, top-right, bottom-right, bottom-left order.
    /// </remarks>
    [Fact]
    public void A_turned_bodys_underline_is_one_more_fillPath_under_the_same_turn()
    {
        var red = ShapeColor.Of(new Rgba(0xC00000FFu));
        TextParagraph underlined = Paragraph(null, Run("Under", Properties(underline: "sng", color: red)));

        IrRect rule = Lay(Body(underlined)).Ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect;

        ShapeTextResult turned = Lay(Body(BodyProperties.Default with { Rotation = (int)TextOrientation.HalfTurn }, underlined));

        turned.OutlinedRuns.ShouldBe(1, "the underline is the run's rule, not a second run");
        turned.Ops.ShouldAllBe(static op => op is IrFillPathOp);
        IrFillPathOp[] paths = [.. turned.Ops.Cast<IrFillPathOp>()];
        paths.Length.ShouldBe(2);
        paths.ShouldAllBe(static path => path.Rgba == 0xC00000FFu);

        IrFillPathOp quadrilateral = paths.Where(static path => path.Path.Count == 5).ShouldHaveSingleItem();
        quadrilateral.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);

        (double X, double Y)[] corners =
        [
            (100.0 - rule.X, 50.0 - rule.Y),
            (100.0 - (rule.X + rule.W), 50.0 - rule.Y),
            (100.0 - (rule.X + rule.W), 50.0 - (rule.Y + rule.H)),
            (100.0 - rule.X, 50.0 - (rule.Y + rule.H)),
        ];

        for (int at = 0; at < corners.Length; at++)
        {
            quadrilateral.Path[at].Args[0].ShouldBe(corners[at].X, Tolerance);
            quadrilateral.Path[at].Args[1].ShouldBe(corners[at].Y, Tolerance);
        }
    }

    /// <summary>
    /// §7.3's bullet "with the paragraph's first run's font": its face, its size and its colour — and
    /// not its <c>@baseline</c>, which is about the run. The bullet sits on the line's baseline at the
    /// run's own 20 pt while the run beside it is FS-06 §7's superscript, smaller and raised.
    /// </summary>
    [Fact]
    public void A_bullet_takes_its_first_runs_face_size_and_colour_and_not_its_shift()
    {
        var red = ShapeColor.Of(new Rgba(0xC00000FFu));
        ParagraphProperties bulleted = ParagraphProperties.Inherited with { Bullet = new TextBullet.Character("•") };

        IrTextOp[] texts = [.. Lay(Body(Paragraph(bulleted, Run("Raised", Properties(size: 2000, color: red, baseline: 30000))))).Ops.OfType<IrTextOp>()];

        IrTextOp bullet = texts.Where(static op => op.Unicode == "•").ShouldHaveSingleItem();
        IrTextOp run = texts.Where(static op => op.Unicode == "Raised").ShouldHaveSingleItem();

        bullet.SizePt.ShouldBe(20.0);
        bullet.Rgba.ShouldBe(0xC00000FFu);
        bullet.FontId.ShouldBe(run.FontId);
        bullet.XPt.ShouldBe(LeftInset, Tolerance);
        bullet.YBaselinePt.ShouldBe(TopInset + (Ascent * 20.0), Tolerance, "the line is the 20 pt run's band");

        run.SizePt.ShouldBeLessThan(20.0, "the run is FS-06 §7's superscript");
        run.YBaselinePt.ShouldBeLessThan(bullet.YBaselinePt, "and raised off the baseline the bullet keeps");
    }

    /// <summary><c>TXT/resolve-fonts-dir</c>'s family, as its <c>name</c> table states it.</summary>
    private const string OttoFamily = "Rendlio Fixture Sans";

    /// <summary>Lays one body out over a fresh stage.</summary>
    private static ShapeTextResult Lay(
        TextBody body,
        IrRect? textRect = null,
        LayoutTransform? place = null,
        TextOrientation chain = default,
        ReportBuilder? report = null)
    {
        using var stage = ShapeTextStage.Create(report ?? new ReportBuilder(LayoutStageMessages.Messages));
        return stage.Layout.Lay(new ShapeTextSite(
            body,
            textRect ?? TextRect,
            place ?? LayoutTransform.Identity,
            chain,
            FontColour: null,
            Where));
    }

    /// <summary>An op's shaped advance: the sum of its glyphs' advances.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>One <c>xdr:sp</c> text box over the rect, carrying the body given and no fill or line.</summary>
    private static DrawingFrame TextFrame(TextBody body) => new(
        DrawingFrameKind.TextBox,
        GraphicFrameContent.None,
        new DrawingAnchor(DrawingAnchorKind.OneCell, From: null, To: null, new EmuVector(0, 0), new EmuVector(1270000, 635000)),
        Where.ObjectId,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        new ShapeContent(
            new ShapeGeometry.Preset("rect", []),
            Transform: null,
            Fill: null,
            Line: null,
            ShapeEffects.None,
            StyleReferences: null,
            body),
        PrintsWithSheet: true);

    /// <summary>
    /// A text stage whose resolver can also reach the CFF-flavoured face — the bundled set first, as
    /// always, then the face, through the system font source §1's step 2 reads.
    /// </summary>
    private sealed class OttoStage : IDisposable
    {
        private readonly TextShaper _shaper;

        internal OttoStage(ReportBuilder report)
        {
            byte[] face = CffFlavoured(File.ReadAllBytes(
                Path.Combine(RepoPaths.Fixture("TXT/resolve-fonts-dir"), "fonts", "RendlioFixtureSans-Regular.ttf")));

            var fonts = new FontResolver(
                new FontResolverOptions { UseSystemFonts = true, SystemFonts = new OneFace(face) },
                report);

            _shaper = new TextShaper(fonts, report);
            Layout = new ShapeTextLayout(
                _shaper,
                new CellFonts(StyleTable.Synthetic, fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
                new TextDecorator(report));
        }

        internal ShapeTextLayout Layout { get; }

        public void Dispose() => _shaper.Dispose();
    }

    /// <summary>A platform font set of exactly one face, held in memory.</summary>
    private sealed class OneFace(byte[] face) : ISystemFontSource
    {
        public IReadOnlyList<FontFileHandle> Enumerate() => [new FontFileHandle("otto.otf", () => [.. face])];
    }

    /// <summary>
    /// A TrueType face rewritten as a CFF-flavoured one: <c>sfntVersion</c> <c>'OTTO'</c>, and every
    /// table but <c>glyf</c> and <c>loca</c> copied in its own order with its own checksum.
    /// </summary>
    private static byte[] CffFlavoured(byte[] trueType)
    {
        const uint Otto = 0x4F54544F;
        const uint Glyf = 0x676C7966;
        const uint Loca = 0x6C6F6361;

        int count = BinaryPrimitives.ReadUInt16BigEndian(trueType.AsSpan(4));
        List<(uint Tag, uint Checksum, byte[] Bytes)> tables = [];
        for (int at = 0; at < count; at++)
        {
            ReadOnlySpan<byte> record = trueType.AsSpan(12 + (16 * at), 16);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(record);
            if (tag is Glyf or Loca)
            {
                continue;
            }

            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tables.Add((tag, BinaryPrimitives.ReadUInt32BigEndian(record[4..]), trueType.AsSpan(offset, length).ToArray()));
        }

        int selector = (int)Math.Floor(Math.Log2(tables.Count));
        int searchRange = (1 << selector) * 16;
        int data = 12 + (16 * tables.Count);
        int size = data + tables.Sum(static table => (table.Bytes.Length + 3) & ~3);

        byte[] font = new byte[size];
        Span<byte> span = font;
        BinaryPrimitives.WriteUInt32BigEndian(span, Otto);
        BinaryPrimitives.WriteUInt16BigEndian(span[4..], (ushort)tables.Count);
        BinaryPrimitives.WriteUInt16BigEndian(span[6..], (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(span[8..], (ushort)selector);
        BinaryPrimitives.WriteUInt16BigEndian(span[10..], (ushort)((tables.Count * 16) - searchRange));

        int next = data;
        for (int at = 0; at < tables.Count; at++)
        {
            Span<byte> record = span.Slice(12 + (16 * at), 16);
            BinaryPrimitives.WriteUInt32BigEndian(record, tables[at].Tag);
            BinaryPrimitives.WriteUInt32BigEndian(record[4..], tables[at].Checksum);
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)next);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)tables[at].Bytes.Length);
            tables[at].Bytes.CopyTo(span[next..]);
            next += (tables[at].Bytes.Length + 3) & ~3;
        }

        return font;
    }
}
