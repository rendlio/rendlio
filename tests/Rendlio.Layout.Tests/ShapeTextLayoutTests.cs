using System.Text;
using Rendlio.Ir;
using Rendlio.Ir.Tests;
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
    /// §7.4's <c>@fontScale</c>: every run's size times the factor, an absent <c>@sz</c>'s 11 pt included, in
    /// whole points as Excel sets it.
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

        laid.Ops.OfType<IrTextOp>().Select(static op => op.SizePt).ShouldBe([5.0, 3.0]);
    }

    /// <summary>
    /// §7.4's <c>@lnSpcReduction</c> on a body of one line: it comes off the line's own 100 %, and the
    /// baseline of so tight a line lies three quarters down its band (§7.6) — and the line is still drawn.
    /// </summary>
    [Fact]
    public void LnSpcReduction_on_a_single_line_shrinks_its_band_and_drops_nothing()
    {
        BodyProperties reduced = BodyProperties.Default with
        {
            Autofit = new TextAutofit(TextAutofitKind.Normal, FontScale: null, LineSpaceReduction: 20000),
        };

        IrTextOp text = Lay(Body(reduced, Paragraph(null, Run("Text")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        text.YBaselinePt.ShouldBe(TopInset + (0.75 * 0.8 * LineHeight11), Tolerance);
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

        // The baseline sits three quarters down the 18 pt band, and the reduction moves that no more than it
        // moves the band.
        texts[0].YBaselinePt.ShouldBe(TopInset + (0.75 * 18.0), Tolerance);
    }

    /// <summary>
    /// §7.6: where the baseline of a line lies in its band, over a face whose ascent, descent and line gap are
    /// known — above it all that a spacing below the font's own saves, and three quarters of the band where the
    /// spacing is wider, or so tight that the letters would stand higher than that.
    /// </summary>
    [Theory]
    [InlineData(100_000, 0.0)]
    [InlineData(95_000, 0.05)]
    [InlineData(150_000, double.NaN)]
    [InlineData(50_000, double.NaN)]
    public void The_baseline_lies_where_excel_puts_it_in_a_band(int percent, double saved)
    {
        ParagraphProperties spaced = ParagraphProperties.Inherited with
        {
            LineSpacing = new TextSpacing(TextSpacingUnit.Percent, percent),
        };

        IrTextOp[] texts = [.. Lay(Body(Paragraph(spaced, Run("one")), Paragraph(spaced, Run("two")))).Ops.OfType<IrTextOp>()];

        double pitch = percent / 100_000.0 * LineHeight11;
        (texts[1].YBaselinePt - texts[0].YBaselinePt).ShouldBe(pitch, Tolerance);
        texts[0].YBaselinePt.ShouldBe(
            TopInset + (double.IsNaN(saved) ? 0.75 * pitch : (Ascent * 11.0) - (saved * LineHeight11)),
            Tolerance);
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
    /// A paragraph of nothing but an <c>a:br</c> draws nothing and still takes height (FS-19 OPEN-50): the
    /// line the break ends is the break's size, and the line after it, the paragraph's last, is its
    /// <c>a:endParaRPr</c>'s, 11 pt where that states no size. Where the file states no end, it is the break's.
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
            Paragraph(null, new TextRun.Break(large)) with { EndProperties = TextRunProperties.Inherited },
            Paragraph(null, Run("two")))).Ops.OfType<IrTextOp>()];

        texts.Select(static op => op.Unicode).ShouldBe(["one", "two"]);
        texts[1].YBaselinePt.ShouldBe(
            TopInset + LineHeight11 + ((Ascent + Descent) * 24.0) + LineHeight11 + (Ascent * 11.0),
            Tolerance);

        IrTextOp behind = Lay(Body(Paragraph(null, new TextRun.Break(large)), Paragraph(null, Run("two")))).Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        behind.YBaselinePt.ShouldBe(TopInset + (2.0 * (Ascent + Descent) * 24.0) + (Ascent * 11.0), Tolerance);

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
    /// §7.2: a hyphen that has no room on its line goes to the next one with its word, where the text of a cell lets
    /// it stand over the edge (FS-03 §8.5).
    /// </summary>
    [Fact]
    public void A_hyphen_without_room_goes_to_the_next_line_with_its_word()
    {
        double letter = Advance(Lay(Body(Paragraph(null, Run("i")))).Ops.OfType<IrTextOp>().Single());
        double before = Advance(Lay(Body(Paragraph(null, Run("ii i")))).Ops.OfType<IrTextOp>().Single()) - letter;
        string word = new('i', (int)((85.6 - before) / letter));

        Lines(word + "-end").ShouldBe(["ii ", word + "-", "end"]);
        Lines(word[2..] + "-end").ShouldBe(["ii " + word[2..] + "-", "end"]);

        static string[] Lines(string text) =>
        [
            .. Lay(Body(Paragraph(null, Run("ii " + text)))).Ops.OfType<IrTextOp>()
                .GroupBy(static op => op.YBaselinePt).Select(static line => string.Concat(line.Select(static op => op.Unicode))),
        ];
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

        // The fill: with 60 of the body's 85.6 pt given to the margin, each word takes a line of its
        // own — and without it the two share one.
        ParagraphProperties narrow = ParagraphProperties.Inherited with { MarginRight = 762000 };
        Lay(Body(Paragraph(null, Run("one two")))).Ops.OfType<IrTextOp>()
            .Select(static op => op.YBaselinePt).Distinct().Count().ShouldBe(1);
        Lay(Body(Paragraph(narrow, Run("one two")))).Ops.OfType<IrTextOp>()
            .Select(static op => op.YBaselinePt).Distinct().Count().ShouldBe(2);
    }

    /// <summary>
    /// §7.2: Excel fills a line of a text box with Chinese up to its end, where in a cell a word that does not fit
    /// begins on the next line (31 December 2026).
    /// </summary>
    [Fact]
    public void A_line_ends_between_two_Chinese_characters_of_one_word()
    {
        IrTextOp[] texts = [.. Lay(Body(Paragraph(null, Run("ab " + string.Concat(Enumerable.Repeat("漢字", 20)))))).Ops.OfType<IrTextOp>()];

        double first = texts.Min(static op => op.YBaselinePt);
        string.Concat(texts.Where(op => op.YBaselinePt == first).Select(static op => op.Unicode)).ShouldStartWith("ab 漢字");
        texts.Select(static op => op.YBaselinePt).Distinct().Count().ShouldBeGreaterThan(1);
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
    /// §7.5's outline route, and §7.4's "a rotated body is <c>approximated</c> instead": a body turned by 30° is
    /// <c>fillPath</c> glyph outlines, counted for W4208, and nothing is cut at its edges.
    /// </summary>
    [Fact]
    public void A_body_turned_by_no_quarter_is_outlines_and_gets_no_clip()
    {
        const long thirtyDegrees = 1_800_000;
        var chain = TextOrientation.Of(flipH: false, flipV: false, thirtyDegrees);

        ShapeTextResult laid = Lay(
            Body(BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip }, Paragraph(null, Run("Turned"))),
            TextRect,
            LayoutTransform.Rotate(thirtyDegrees, TextRect),
            chain);

        laid.Ops.ShouldBeEmpty();
        Outlines(laid).ShouldHaveSingleItem();
        laid.OutlinedRuns.ShouldBe(1);
        laid.Clip.ShouldBeNull("clipRect is axis-aligned, so a turned body's clip is the approximation §7.4 names");
    }

    /// <summary>
    /// §7.4: a clip cuts at the text rectangle, the insets not taken off, and each attribute on an axis of the
    /// lines' own: <c>@horzOverflow</c> at the ends of the lines and <c>@vertOverflow</c> above and below them,
    /// which for lines that run down the page are its sides (measured).
    /// </summary>
    [Theory]
    [InlineData(null, 0L, null, true, false)]
    [InlineData(null, 5_400_000L, null, false, true)]
    [InlineData(null, 10_800_000L, null, true, false)]
    [InlineData(null, 0L, 5_400_000, false, true)]
    [InlineData(TextVertical.Vertical, 0L, null, false, true)]
    [InlineData(TextVertical.Vertical270, 5_400_000L, null, true, false)]
    public void A_clip_cuts_at_the_text_rectangle_on_the_axes_of_the_lines(
        TextVertical? vertical, long chain, int? own, bool acrossBindsTheSides, bool downBindsTheSides)
    {
        BodyProperties properties = BodyProperties.Default with { Vertical = vertical, Rotation = own };
        bool lies = (chain + (own ?? 0)) % 10_800_000 != 0;
        IrRect stands = lies ? new IrRect(25.0, -25.0, 50.0, 100.0) : TextRect;

        ShapeTextClip Clip(BodyProperties asked) => Lay(
                Body(asked with { LeftInset = 0, TopInset = 0, RightInset = 0, BottomInset = 0 }, Paragraph(null, Run("Clipped"))),
                TextRect,
                LayoutTransform.Rotate(chain, TextRect),
                TextOrientation.Of(flipH: false, flipV: false, chain))
            .Clip.ShouldNotBeNull();

        ShapeTextClip across = Clip(properties with { HorizontalOverflow = TextOverflow.Clip });
        (across.Horizontal, across.Vertical).ShouldBe((acrossBindsTheSides, !acrossBindsTheSides));

        ShapeTextClip down = Clip(properties with { VerticalOverflow = TextOverflow.Clip });
        (down.Horizontal, down.Vertical).ShouldBe((downBindsTheSides, !downBindsTheSides));

        foreach (ShapeTextClip clip in (ShapeTextClip[])[across, down])
        {
            clip.Rect.X.ShouldBe(stands.X, Tolerance);
            clip.Rect.Y.ShouldBe(stands.Y, Tolerance);
            clip.Rect.W.ShouldBe(stands.W, Tolerance);
            clip.Rect.H.ShouldBe(stands.H, Tolerance);
        }
    }

    /// <summary>
    /// §7.4: a body whose insets are larger than its box, as a shape out of an <c>.xls</c> has them, is cut at
    /// that box, whichever way its text stands. There is no rectangle with a side below nought.
    /// </summary>
    [Theory]
    [InlineData(100.0, 1.0)]
    [InlineData(10.0, 50.0)]
    public void Insets_larger_than_the_box_leave_the_clip_the_box(double width, double height)
    {
        foreach (bool upright in (bool[])[false, true])
        {
            BodyProperties clipped = BodyProperties.Default with
            {
                Upright = upright,
                VerticalOverflow = TextOverflow.Clip,
                HorizontalOverflow = TextOverflow.Clip,
            };

            Lay(Body(clipped, Paragraph(null, Run("Low"))), new IrRect(0.0, 0.0, width, height))
                .Clip.ShouldNotBeNull().Rect.ShouldBe(new IrRect(0.0, 0.0, width, height));
        }
    }

    /// <summary>
    /// §7.1: insets that outrun their box leave the text the middle between the two edges they state. In a box
    /// 5 pt high with the default 3.6 pt above and below that is 2.5 pt down (measured under every anchor).
    /// </summary>
    [Fact]
    public void Insets_that_cross_leave_the_middle_between_their_two_edges()
    {
        var low = new IrRect(0.0, 0.0, 100.0, 5.0);
        double Baseline(TextAnchor? anchor) =>
            Lay(Body(BodyProperties.Default with { Anchor = anchor }, Paragraph(null, Run("Low"))), low)
                .Ops.OfType<IrTextOp>().ShouldHaveSingleItem().YBaselinePt;

        Baseline(null).ShouldBe(2.5 + (Ascent * 11.0), Tolerance);
        Baseline(TextAnchor.Center).ShouldBe(2.5 - (LineHeight11 / 2.0) + (Ascent * 11.0), Tolerance);
        Baseline(TextAnchor.Bottom).ShouldBe(2.5 - (Descent * 11.0), Tolerance);

        Lay(Body(Paragraph(null, Run("N"))), new IrRect(0.0, 0.0, 10.0, 50.0))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem().XPt.ShouldBe(5.0, Tolerance);
    }

    /// <summary>
    /// §7.4: the lines that do not fit whole into the body are left out, counted from the first, and
    /// <c>@anchor</c> places what is left (measured: four lines in a box for two print the first two under each
    /// anchor). <c>ellipsis</c> leaves out the same ones.
    /// </summary>
    [Theory]
    [InlineData(TextOverflow.Clip, null, 0.0)]
    [InlineData(TextOverflow.Clip, TextAnchor.Center, 0.5)]
    [InlineData(TextOverflow.Clip, TextAnchor.Bottom, 1.0)]
    [InlineData(TextOverflow.Ellipsis, null, 0.0)]
    public void Lines_that_do_not_fit_are_left_out_and_the_rest_is_anchored(TextOverflow overflow, TextAnchor? anchor, double share)
    {
        BodyProperties properties = BodyProperties.Default with { VerticalOverflow = overflow, Anchor = anchor };

        IrTextOp[] texts = [.. Lay(Body(properties, Lines(4))).Ops.OfType<IrTextOp>()];

        // 42.8 pt hold three lines of 13.43.
        texts.Select(static text => text.Unicode).ShouldBe(["line 1", "line 2", "line 3"]);
        texts[0].YBaselinePt.ShouldBe(TopInset + (share * (42.8 - (3.0 * LineHeight11))) + (Ascent * 11.0), Tolerance);

        Lay(Body(properties with { VerticalOverflow = TextOverflow.Overflow }, Lines(4))).Ops.OfType<IrTextOp>().Count().ShouldBe(4);
    }

    /// <summary>
    /// §7.4: a line fits if its letters do. What a wide spacing adds below the last ones needs no room, a
    /// spacing between paragraphs does, and the lines are those of the body's own box, which for lines that run
    /// down the page is its width (measured).
    /// </summary>
    [Fact]
    public void A_line_fits_with_its_letters_and_not_with_the_room_below_them()
    {
        ParagraphProperties wide = ParagraphProperties.Inherited with { LineSpacing = new TextSpacing(TextSpacingUnit.Percent, 150_000) };
        ParagraphProperties apart = ParagraphProperties.Inherited with { SpaceBefore = new TextSpacing(TextSpacingUnit.Points, 600) };
        double pitch = 1.5 * LineHeight11;

        Kept(2.0 * LineHeight11, null).ShouldBe(2);
        Kept((2.0 * LineHeight11) - 0.005, null).ShouldBe(2, "Excel allows about a hundredth of a point");
        Kept((2.0 * LineHeight11) - 0.02, null).ShouldBe(1);
        Kept(pitch + (0.75 * pitch) + (Descent * 11.0), wide).ShouldBe(2);
        Kept(pitch + (0.75 * pitch) + (Descent * 11.0) - 0.02, wide).ShouldBe(1);
        Kept((2.0 * LineHeight11) + 6.0, apart).ShouldBe(2);
        Kept((2.0 * LineHeight11) + 5.98, apart).ShouldBe(1);

        BodyProperties down = Clipped with { Vertical = TextVertical.Vertical };
        Lay(Body(down, Lines(9))).OutlinedRuns.ShouldBe(7, "100 pt across hold seven lines of 13.43");

        static int Kept(double height, ParagraphProperties? properties) =>
            Lay(Body(Clipped, Lines(4, properties)), new IrRect(0.0, 0.0, 100.0, height)).Ops.OfType<IrTextOp>().Count();
    }

    /// <summary>§7.4: the first line is drawn whatever the height, and the clip cuts it; no bullet stands without its line.</summary>
    [Fact]
    public void The_first_line_stays_and_no_bullet_is_drawn_for_a_line_that_does_not()
    {
        ParagraphProperties item = ParagraphProperties.Inherited with { Bullet = new TextBullet.Character("•") };

        ShapeTextResult laid = Lay(Body(Clipped, Lines(3, item)), new IrRect(0.0, 0.0, 100.0, 6.0));

        laid.Ops.OfType<IrTextOp>().Select(static text => text.Unicode).ShouldBe(["•", "line 1"]);
        laid.Clip.ShouldNotBeNull().Rect.H.ShouldBe(6.0);
    }

    /// <summary>
    /// §7.2: in a body that is not wrapped the spaces at the end of a line count, for the alignment and for
    /// <c>@anchorCtr</c>; in one that is they hang over (measured).
    /// </summary>
    [Fact]
    public void Spaces_at_the_end_of_a_line_count_only_where_nothing_wraps()
    {
        ParagraphProperties right = ParagraphProperties.Inherited with { Alignment = TextAlignment.Right };
        double word = Advance(Lay(Body(Paragraph(null, Run("end")))).Ops.OfType<IrTextOp>().Single());
        double spaced = Advance(Lay(Body(Paragraph(null, Run("end     ")))).Ops.OfType<IrTextOp>().Single());
        (spaced - word).ShouldBeGreaterThan(5.0);

        Start(TextWrap.None, right, centred: false).ShouldBe(LeftInset + 85.6 - spaced, Tolerance);
        Start(TextWrap.Square, right, centred: false).ShouldBe(LeftInset + 85.6 - word, Tolerance);
        Start(TextWrap.None, null, centred: true).ShouldBe(50.0 - (spaced / 2.0), Tolerance);
        Start(TextWrap.Square, null, centred: true).ShouldBe(50.0 - (word / 2.0), Tolerance);

        static double Start(TextWrap wrap, ParagraphProperties? paragraph, bool centred) =>
            Lay(Body(BodyProperties.Default with { Wrap = wrap, AnchorCenter = centred }, Paragraph(paragraph, Run("end     "))))
                .Ops.OfType<IrTextOp>().Single().XPt;
    }

    /// <summary>
    /// §7.2: Excel draws neither an underline nor a strike below the spaces that hang over the end of a line, and
    /// both below the ones of a body that is not wrapped. The spaces stay in the text.
    /// </summary>
    [Fact]
    public void Spaces_that_hang_over_a_line_are_not_underlined()
    {
        TextRunProperties ruled = Properties(underline: "sng", strike: "sngStrike");
        double word = Advance(Lay(Body(Paragraph(null, Run("end")))).Ops.OfType<IrTextOp>().Single());

        // Two rules each time, the underline and the strike.
        double[] hanging = Lengths(TextWrap.Square, Run("end     ", ruled));
        hanging.Length.ShouldBe(2);
        hanging.ShouldAllBe(length => Math.Abs(length - word) < Tolerance);
        Lengths(TextWrap.Square, Run("end"), Run("     ", ruled)).ShouldBeEmpty();
        double[] counted = Lengths(TextWrap.None, Run("end     ", ruled));
        counted.Length.ShouldBe(2);
        counted.ShouldAllBe(length => length > word + 5.0);

        string.Concat(Lay(Body(Paragraph(null, Run("end     ", ruled)))).Ops.OfType<IrTextOp>().Select(static text => text.Unicode))
            .ShouldBe("end     ");

        static double[] Lengths(TextWrap wrap, params TextRun[] runs) =>
        [
            .. Lay(Body(BodyProperties.Default with { Wrap = wrap }, Paragraph(null, runs))).Ops.OfType<IrFillRectOp>().Select(static rule => rule.Rect.W),
        ];
    }

    /// <summary>
    /// §7.3: the letters of a shape stand each at its own width, and closer only where the run's <c>@kern</c> asks
    /// for it at its size, as it is drawn: a text that Excel shrinks to fit falls below the threshold.
    /// </summary>
    [Fact]
    public void Pairs_of_letters_are_kerned_only_where_the_run_asks_for_it_at_its_size()
    {
        double plain = Width(threshold: null);
        double kerned = Width(threshold: 1200);
        kerned.ShouldBeLessThan(plain - 1.0);

        Width(threshold: 0).ShouldBe(plain, Tolerance);
        Width(threshold: 1201).ShouldBe(plain, Tolerance);
        Width(threshold: 1200, scale: 50_000).ShouldBe(plain / 2.0, Tolerance);
        Width(threshold: 600, scale: 50_000).ShouldBe(kerned / 2.0, Tolerance);

        static double Width(int? threshold, int? scale = null) => Advance(Lay(Body(
                BodyProperties.Default with { Autofit = scale is null ? null : new TextAutofit(TextAutofitKind.Normal, scale, null) },
                Paragraph(null, Run("AVATAR To", Properties(size: 1200) with { KerningThreshold = threshold }))))
            .Ops.OfType<IrTextOp>().Single());
    }

    /// <summary>
    /// §7.6: Courier New's letters reach further below the baseline than a quarter of its height, and Excel's
    /// baselines at 24 pt say what that does to a line. The numbers are Excel's own, from the top of the body.
    /// </summary>
    [Theory]
    [InlineData(60_000, 11.90)]
    [InlineData(80_000, 15.98)]
    [InlineData(100_000, 20.06)]
    [InlineData(104_000, 21.14)]
    [InlineData(110_000, 22.10)]
    [InlineData(150_000, 30.26)]
    [InlineData(200_000, 40.34)]
    public void The_baseline_of_a_deep_face_lies_where_excel_puts_it(int percent, double excel)
    {
        ParagraphProperties spaced = ParagraphProperties.Inherited with { LineSpacing = new TextSpacing(TextSpacingUnit.Percent, percent) };

        IrTextOp text = Lay(Body(
                BodyProperties.Default with { TopInset = 0, BottomInset = 0 },
                Paragraph(spaced, Run("Hx", Properties(size: 2400, typeface: "Courier New")))))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        // Excel writes its places in steps of 0.12 pt.
        text.YBaselinePt.ShouldBe(excel, 0.13);
    }

    /// <summary>
    /// §7.6: a line is as high as Excel makes it in the font the file names, also where another one stands in for it:
    /// the first two baselines at 24 pt, Excel's own, from the top of a body without insets.
    /// </summary>
    [Theory]
    [InlineData("Arial", 22.56, 50.18)]
    [InlineData("Calibri", 22.82, 52.22)]
    [InlineData("Georgia", 21.98, 49.37)]
    [InlineData("Segoe UI", 25.96, 57.89)]
    [InlineData("Verdana", 24.16, 53.36)]
    [InlineData("Aptos Narrow", 22.56, 51.86)]
    [InlineData("MS PGothic", 24.29, 55.51)]
    [InlineData("Malgun Gothic", 31.01, 72.43)]
    [InlineData("Helvetica", 22.56, 50.18)]
    [InlineData("Nosuch", 22.80, 52.22)]
    public void A_line_is_as_high_as_in_the_font_the_file_names(string face, double first, double second) =>
        Baselines(Piece(face, 24), Piece(face, 24)).ShouldBe([first, second], 0.13);

    /// <summary>
    /// §7.6: of several fonts in a line each counts, above the baseline and below it, at its own size: the one that is
    /// furthest above need not be the one that is furthest below, nor the largest. The numbers are Excel's own.
    /// </summary>
    [Theory]
    [InlineData("Arial", 24, "Segoe UI", 23, 24.86, 55.46)]
    [InlineData("Segoe UI", 23, "Arial", 24, 24.86, 55.46)]
    [InlineData("Arial", 24, "Courier New", 24, 22.56, 52.22)]
    [InlineData("Arial", 24, "Courier New", 23, 22.58, 51.98)]
    [InlineData("Calibri", 23, "Georgia", 24, 21.98, 50.21)]
    public void Every_font_of_a_line_counts(string one, int size, string other, int otherSize, double first, double second)
    {
        TextParagraph line = Paragraph(null, Run("H", Properties(size: size * 100, typeface: one)), Run("x", Properties(size: otherSize * 100, typeface: other)));

        Baselines(line, line).ShouldBe([first, second], 0.13);

        // A blank is a text like any other, and one that is raised counts as if it were not.
        double[] Beside(int? raise) => Baselines([.. Enumerable.Repeat(
            Paragraph(null, Run("H", Properties(size: size * 100, typeface: one)), Run(" ", Properties(size: otherSize * 100, typeface: other, baseline: raise))),
            2)]);
        Beside(null).ShouldBe([first, second], 0.13);
        double[] raised = Beside(30_000);
        raised.Length.ShouldBe(4);
        new[] { raised[0], raised[2] }.ShouldBe([first, second], 0.13);
    }

    /// <summary>§7.6: a spacing is taken of the height of the whole line, and so is a space before a paragraph. The numbers are Excel's own.</summary>
    [Theory]
    [InlineData(80_000, false, 17.88, 41.64)]
    [InlineData(150_000, false, 33.48, 78.02)]
    [InlineData(100_000, true, 22.58, 82.00)]
    public void A_spacing_is_of_the_height_of_all_the_fonts_of_a_line(int percent, bool before, double first, double second)
    {
        var share = new TextSpacing(TextSpacingUnit.Percent, percent);
        TextParagraph line = Paragraph(
            before ? ParagraphProperties.Inherited with { SpaceBefore = share } : ParagraphProperties.Inherited with { LineSpacing = share },
            Run("H", Properties(size: 2400, typeface: "Arial")),
            Run("x", Properties(size: 2400, typeface: "Courier New")));

        Baselines(line, line).ShouldBe([first, second], 0.13);
    }

    /// <summary>
    /// §7.6: what ends a line, the end of a paragraph or a break, counts in its own font at the size of the text before
    /// it, whatever size it states. Three lines of Arial 12, the first of them ended so; the numbers are Excel's own.
    /// </summary>
    [Theory]
    [InlineData(null, 0, 11.29, 25.09)]
    [InlineData("Arial", 24, 11.29, 25.09)]
    [InlineData("Segoe UI", 24, 12.97, 27.25)]
    [InlineData("Segoe UI", 12, 12.97, 27.25)]
    [InlineData("Segoe UI", 6, 12.97, 27.25)]
    [InlineData("Segoe UI", 0, 12.97, 27.25)]
    [InlineData("Courier New", 24, 11.30, 26.20)]
    [InlineData("Meiryo", 12, 15.50, 34.72)]
    public void What_ends_a_line_counts_at_the_size_of_its_text(string? face, int size, double first, double second)
    {
        TextRunProperties? look = face is null ? null : Properties(size: size == 0 ? null : size * 100, typeface: face);
        TextParagraph ended = Piece("Arial", 12) with { EndProperties = look };
        Baselines(ended, Piece("Arial", 12), Piece("Arial", 12)).ShouldBe([first, second, second + 13.8], 0.13);

        // A break that states no font has the font of the shape, and here that is Calibri, no higher than Arial.
        if (face is not null)
        {
            TextRun[] halves = [Run("Hx", Properties(size: 1200, typeface: "Arial")), new TextRun.Break(look), Run("Hx", Properties(size: 1200, typeface: "Arial"))];
            Baselines(Paragraph(null, halves)).ShouldBe([first, second], 0.13);
        }
    }

    /// <summary>§7.6: only the line that ends there is higher, and by the last of its runs. The numbers are Excel's own.</summary>
    [Fact]
    public void The_end_of_a_paragraph_counts_on_its_last_line_alone()
    {
        TextRunProperties end = Properties(size: 2400, typeface: "Segoe UI");
        TextParagraph wrapped = Paragraph(null, Run("HH HH HH", Properties(size: 1200, typeface: "Arial"))) with { EndProperties = end };
        Baselines(new IrRect(0.0, 0.0, 30.0, 114.0), wrapped, Piece("Arial", 12)).ShouldBe([11.33, 25.13, 40.61, 54.89], 0.13);

        TextRun.Text twelve = Run("H", Properties(size: 1200, typeface: "Arial"));
        TextRun.Text nine = Run("x", Properties(size: 900, typeface: "Arial"));
        Baselines(Paragraph(null, twelve, nine) with { EndProperties = end }, Piece("Arial", 12)).ShouldBe([11.33, 25.13], 0.13);
        Baselines(Paragraph(null, nine, twelve) with { EndProperties = end }, Piece("Arial", 12)).ShouldBe([13.01, 27.29], 0.13);
    }

    /// <summary>
    /// §7.6, OPEN-50: how high the last line of a paragraph is where no letter stands in it. A paragraph in Arial, then a line
    /// of Arial 12, whose baseline is the last number. All of them are Excel's own.
    /// </summary>
    [Fact]
    public void A_last_line_without_a_letter_takes_what_stands_before_it_or_ends_it()
    {
        TextRun nine = Run("H", Arial(9));
        TextRun nothing = Run(string.Empty, Arial(24));

        // Behind a break: what the end states, and where the file states none, what the break states.
        Last(null, nine, new TextRun.Break(Arial(9))).ShouldBe([8.46, 31.98], 0.13);
        Last(Arial(9), nine, new TextRun.Break(Arial(24))).ShouldBe([8.46, 31.98], 0.13);
        Last(Arial(24), nine, new TextRun.Break(Arial(18))).ShouldBe([8.46, 49.28], 0.13);
        Last(null, new TextRun.Break(Arial(9))).ShouldBe([31.99], 0.13);

        // Behind a line feed: the size of the run it stands in whatever the end states, in the end's font.
        Last(null, Run("H\n", Arial(9))).ShouldBe([8.46, 31.98], 0.13);
        Last(Arial(24), Run("H\n", Arial(9))).ShouldBe([8.46, 31.98], 0.13);
        Last(null, Run("H\n", Properties(size: 900, typeface: "Meiryo"))).ShouldBe([11.59, 46.39], 0.13);
        Last(Arial(24), Run("H\n", Properties(size: 900, typeface: "Meiryo"))).ShouldBe([11.59, 39.19], 0.13);

        // A run without a letter counts for nothing, a field without a text for its size.
        Last(null, nine, new TextRun.Break(Arial(18)), nothing).ShouldBe([8.46, 42.44], 0.15);
        Last(null, Run("H\n", Arial(9)), nothing).ShouldBe([8.46, 31.98], 0.13);
        Last(null, new TextRun.Field("TxLink", string.Empty, Arial(9)), nothing).ShouldBe([21.66], 0.13);
        Last(Arial(18), new TextRun.Field("TxLink", null, Arial(9))).ShouldBe([21.66], 0.13);
        Last(null, nine, new TextRun.Break(Arial(18)), new TextRun.Field("TxLink", null, Arial(9))).ShouldBe([8.46, 31.98], 0.13);
        Last(null, Run("H\n", Arial(9)), new TextRun.Field("TxLink", null, Arial(18))).ShouldBe([8.46, 42.42], 0.13);

        static double[] Last(TextRunProperties? end, params TextRun[] runs) => Baselines(Paragraph(null, runs) with { EndProperties = end }, Piece("Arial", 12));
    }

    /// <summary>
    /// §7.6: a line feed is a character of its run. The line that it ends is as high as that run too, and an empty line behind
    /// it is as large as that run although a break of another size ends it. The numbers are Excel's own.
    /// </summary>
    [Fact]
    public void A_line_feed_counts_on_the_line_it_ends()
    {
        TextRun nine = Run("H", Arial(9));

        Lines(nine, Run("\n", Arial(18))).ShouldBe([16.94, 52.73], 0.13);
        Lines(nine, Run("\nH", Arial(18))).ShouldBe([16.99, 37.63, 52.75], 0.13);
        Lines(nine, Run("\n", Properties(size: 900, typeface: "Meiryo")), nine).ShouldBe([11.59, 26.11, 39.19], 0.13);
        Lines(nine, Run("\n", Arial(18)), Run("\n", Arial(24)), nine).ShouldBe([16.98, 56.82, 70.02], 0.13);

        Lines(Run("H\n", Arial(9)), new TextRun.Break(Arial(24)), nine).ShouldBe([8.46, 29.22, 42.30], 0.13);
        Lines(Run("H\n", Properties(size: 900, typeface: "Meiryo")), new TextRun.Break(Arial(24)), nine).ShouldBe([11.59, 36.43, 49.63], 0.13);

        static double[] Lines(params TextRun[] runs) => Baselines(Paragraph(null, runs), Piece("Arial", 12));
    }

    /// <summary>
    /// §7.6: an end in the very font of the text makes no line higher, and neither does an empty paragraph in it, before the
    /// first text or behind it: one height for a font, whether its file or its name says it.
    /// </summary>
    [Theory]
    [InlineData("Gelasio")]
    [InlineData("Caladea")]
    [InlineData("Selawik")]
    [InlineData("Georgia")]
    public void An_end_in_the_font_of_the_text_adds_nothing(string face)
    {
        TextParagraph line = Piece(face, 12);
        TextParagraph ended = line with { EndProperties = Properties(size: 1200, typeface: face) };
        TextParagraph empty = ended with { Runs = [] };

        double[] plain = Baselines(line, line, line);
        plain.Length.ShouldBe(3);

        Baselines(ended, ended, ended).ShouldBe(plain, 1e-9);
        Baselines(line, empty, line).ShouldBe([plain[0], plain[2]], 0.01);
        Baselines(empty, line, line).ShouldBe(plain[1..], 0.01);
    }

    /// <summary>
    /// The same in a font whose file has other numbers than the tables have by its name: Carlito's file under the name of
    /// Georgia. A line is 1.2207 em high in it, and 1.1362 em in Georgia.
    /// </summary>
    [Fact]
    public void An_end_in_the_font_of_the_text_has_the_height_of_its_file()
    {
        byte[] file = GridFonts.Font("Calibri", "Carlito").FontBytes.ToArray();
        byte[] name = Encoding.BigEndianUnicode.GetBytes("Carlito");
        for (int at = file.AsSpan().IndexOf(name); at >= 0; at = file.AsSpan().IndexOf(name))
        {
            Encoding.BigEndianUnicode.GetBytes("Georgia").CopyTo(file, at);
        }

        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var stage = new OneFaceStage(file, report);
        TextParagraph ended = Piece("Georgia", 12) with { EndProperties = Properties(size: 1200, typeface: "Georgia") };
        TextBody body = Body(Clipped with { VerticalOverflow = null, HorizontalOverflow = null }, ended, ended, ended with { Runs = [] }, ended);

        ShapeTextResult laid = stage.Layout.Lay(
            new ShapeTextSite(body, new IrRect(0.0, 0.0, 200.0, 114.0), LayoutTransform.Identity, TextOrientation.Level, FontColour: null, Where));
        double[] lines = [.. laid.Ops.OfType<IrTextOp>().Select(static text => text.YBaselinePt)];

        const double pitch = 12.0 * 2500.0 / 2048.0;
        lines.ShouldBe([lines[0], lines[0] + pitch, lines[0] + (3.0 * pitch)], 0.01);
    }

    private static TextRunProperties Arial(int size) => Properties(size: size * 100, typeface: "Arial");

    /// <summary>
    /// A font that draws nothing is not among the fonts of the report where its height is known: it replaces no letter.
    /// One that nobody knows is, for the line may be higher or lower than in Excel.
    /// </summary>
    [Theory]
    [InlineData("Georgia", false)]
    [InlineData("No Such Family", true)]
    public void A_font_that_only_ends_a_line_is_reported_where_its_height_is_not_known(string face, bool reported)
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);

        Lay(Body(Piece("Arial", 12) with { EndProperties = Properties(typeface: face) }), report: report);

        LayoutReport.Seal(report).Fonts.Substitutions.Any(font => font.Requested == face).ShouldBe(reported);
    }

    private static TextParagraph Piece(string face, int size) => Paragraph(null, Run("Hx", Properties(size: size * 100, typeface: face)));

    /// <summary>Where the lines of a body without insets stand, from its top.</summary>
    private static double[] Baselines(params TextParagraph[] paragraphs) => Baselines(new IrRect(0.0, 0.0, 200.0, 114.0), paragraphs);

    private static double[] Baselines(IrRect box, params TextParagraph[] paragraphs) =>
    [
        .. Lay(Body(Clipped with { VerticalOverflow = null, HorizontalOverflow = null }, paragraphs), box)
            .Ops.OfType<IrTextOp>().Select(static text => text.YBaselinePt).Distinct(),
    ];

    /// <summary>
    /// §7.4: where the lines that stay stand, once some are left out beside a spacing. Four paragraphs of Arial 9; the
    /// baselines are Excel's own, from the top of a box without insets, and so is the number of lines.
    /// </summary>
    [Theory]
    [InlineData("none", 4.0, TextAnchor.Center, 1, 5.29)]
    [InlineData("none", 4.0, TextAnchor.Bottom, 1, 2.12)]
    [InlineData("after", 40.0, TextAnchor.Center, 2, 8.41)]
    [InlineData("after", 40.0, TextAnchor.Bottom, 2, 8.41)]
    [InlineData("after", 30.0, TextAnchor.Center, 1, 12.25)]
    [InlineData("after", 30.0, TextAnchor.Bottom, 1, 16.06)]
    [InlineData("before", 40.0, TextAnchor.Center, 2, 12.07)]
    [InlineData("before", 40.0, TextAnchor.Bottom, 2, 15.72)]
    [InlineData("before", 30.0, TextAnchor.Center, 1, 18.24)]
    [InlineData("before", 30.0, TextAnchor.Bottom, 1, 28.08)]
    [InlineData("wide", 40.0, TextAnchor.Center, 2, 16.14)]
    [InlineData("wide", 40.0, TextAnchor.Bottom, 2, 20.63)]
    [InlineData("wide", 30.0, TextAnchor.Center, 2, 11.66)]
    [InlineData("wide", 30.0, TextAnchor.Bottom, 2, 11.66)]
    [InlineData("wide", 9.0, TextAnchor.Center, 1, 9.40)]
    [InlineData("wide", 9.0, TextAnchor.Bottom, 1, 7.12)]
    [InlineData("wide", 4.0, TextAnchor.Bottom, 1, 2.12)]
    [InlineData("after", 40.0, TextAnchor.Center, 2, 6.10, TextOverflow.Ellipsis)]
    [InlineData("after", 40.0, TextAnchor.Bottom, 2, 3.78, TextOverflow.Ellipsis)]
    public void Lines_left_out_beside_a_spacing_leave_the_others_where_excel_has_them(
        string spacing, double height, TextAnchor anchor, int lines, double excel, TextOverflow overflow = TextOverflow.Clip) =>
        ShouldStand(Clipped with { Anchor = anchor, VerticalOverflow = overflow }, spacing, 4, height, lines, excel);

    /// <summary>
    /// §7.4 under <c>@spcFirstLastPara</c>: a line stays only where its whole band and the space after its paragraph fit
    /// too, and the block is as high as all of that, whatever the box. The numbers are Excel's own.
    /// </summary>
    [Theory]
    [InlineData("after", 4, 40.0, null, 1, 8.41)]
    [InlineData("after", 4, 40.0, TextAnchor.Center, 1, 17.24)]
    [InlineData("after", 4, 40.0, TextAnchor.Bottom, 1, 26.07)]
    [InlineData("after", 4, 45.0, TextAnchor.Bottom, 2, 8.77)]
    [InlineData("after", 4, 9.0, TextAnchor.Center, 1, 1.74)]
    [InlineData("after", 4, 9.0, TextAnchor.Bottom, 1, -4.94)]
    [InlineData("wide", 4, 30.0, TextAnchor.Center, 1, 18.94)]
    [InlineData("wide", 4, 40.0, TextAnchor.Bottom, 2, 20.65)]
    [InlineData("wide", 2, 60.0, TextAnchor.Center, 2, 26.22)]
    [InlineData("wide", 2, 60.0, TextAnchor.Bottom, 2, 40.69)]
    public void Under_spcFirstLastPara_the_room_behind_a_line_counts(
        string spacing, int paragraphs, double height, TextAnchor? anchor, int lines, double excel) =>
        ShouldStand(Clipped with { Anchor = anchor, SpaceFirstLastParagraph = true }, spacing, paragraphs, height, lines, excel);

    private static void ShouldStand(BodyProperties properties, string spacing, int paragraphs, double height, int lines, double excel)
    {
        var twelve = new TextSpacing(TextSpacingUnit.Points, 1200);
        ParagraphProperties spaced = spacing switch
        {
            "after" => ParagraphProperties.Inherited with { SpaceAfter = twelve },
            "before" => ParagraphProperties.Inherited with { SpaceBefore = twelve },
            "wide" => ParagraphProperties.Inherited with { LineSpacing = new TextSpacing(TextSpacingUnit.Percent, 150_000) },
            _ => ParagraphProperties.Inherited,
        };

        TextRun.Text run = Run("line", Properties(size: 900, typeface: "Arial"));
        IrTextOp[] texts =
        [
            .. Lay(
                Body(properties, [.. Enumerable.Repeat(Paragraph(spaced, run), paragraphs)]),
                new IrRect(0.0, 0.0, 50.0, height)).Ops.OfType<IrTextOp>(),
        ];

        // Excel writes its places in steps of 0.12 pt.
        texts.Length.ShouldBe(lines);
        texts[0].YBaselinePt.ShouldBe(excel, 0.13);
    }

    /// <summary>
    /// §7.4: a line is left out only where it is sure that Excel leaves it out too. Of a font whose height nobody here
    /// knows, every line is drawn, from the top of the box under each anchor, and the result says so. A face that may be
    /// wider leaves a line out where a text a tenth narrower would still have it, and a fallback where one a fifth
    /// narrower would.
    /// </summary>
    [Theory]
    [InlineData("Calibri", false, false, true)]
    [InlineData("Arial", false, true, true)]
    [InlineData("Segoe UI", false, true, true)]
    [InlineData("Segoe UI", true, true, true)]
    [InlineData("Segoe UI", true, false, true)]
    [InlineData("Aptos Narrow", false, false, true)]
    [InlineData("Aptos Narrow", false, true, true)]
    [InlineData("Georgia", false, false, true)]
    [InlineData("Verdana", false, false, true)]
    [InlineData("Verdana", false, true, true)]
    [InlineData("No Such Family", false, false, false)]
    [InlineData("No Such Family", false, true, false)]
    public void A_line_is_left_out_only_in_a_face_that_can_be_counted_in(string face, bool italic, bool divided, bool counted)
    {
        TextRunProperties look = Properties(typeface: face) with { Italic = italic };
        TextParagraph[] paragraphs = divided
            ? [Paragraph(null, Run("one two three four five six seven eight nine ten eleven twelve", look))]
            : [.. Enumerable.Range(1, 4).Select(_ => Paragraph(null, Run("line", look)))];

        foreach (TextAnchor anchor in (TextAnchor[])[TextAnchor.Top, TextAnchor.Center, TextAnchor.Bottom])
        {
            BodyProperties properties = Clipped with { Anchor = anchor };
            ShapeTextResult laid = Lay(Body(properties, paragraphs), new IrRect(0.0, 0.0, 60.0, 30.0));
            IrTextOp[] texts = [.. laid.Ops.OfType<IrTextOp>()];

            laid.Uncounted.ShouldBe(!counted);
            laid.Clip.ShouldNotBeNull();
            if (counted)
            {
                texts.Length.ShouldBe(2);
            }
            else
            {
                texts.Length.ShouldBeGreaterThan(3);
                texts[0].YBaselinePt.ShouldBeInRange(8.0, 12.5);
            }

            // Whatever the face, a text that has its room is a text like any other.
            Lay(Body(properties, paragraphs), new IrRect(0.0, 0.0, 60.0, 200.0)).Uncounted.ShouldBeFalse();
        }
    }

    /// <summary>
    /// §7.4: a box that cuts its text off works out the lines it shows and no more. Behind them the text can be as long
    /// as it likes: the same lines come out as of a text that ends soon after them, and as little is shaped. A box whose
    /// text runs over it needs all of it, and there the host is asked throughout (FS-12 §6).
    /// </summary>
    [Theory]
    [InlineData("Calibri", null, false)]
    [InlineData("Calibri", TextAnchor.Bottom, true)]
    [InlineData("Aptos Narrow", TextAnchor.Center, false)] // whose stand-in is wider, so its lines are counted twice
    [InlineData("Verdana", null, true)]
    public void A_text_cut_off_by_its_box_costs_what_the_box_shows(string face, TextAnchor? anchor, bool spacesEdges)
    {
        BodyProperties clipped = Clipped with { Anchor = anchor, SpaceFirstLastParagraph = spacesEdges };
        var box = new IrRect(0.0, 0.0, 100.0, 50.0);

        (ShapeTextResult soon, _) = Asked(clipped, 100);
        (ShapeTextResult late, int asked) = Asked(clipped, 6_000);
        (ShapeTextResult whole, int throughout) = Asked(clipped with { VerticalOverflow = TextOverflow.Overflow }, 6_000);

        Lines(late).Length.ShouldBeInRange(3, 5);
        Lines(late).ShouldBe(Lines(soon));
        late.Uncounted.ShouldBe(soon.Uncounted);
        late.Clip.ShouldBe(soon.Clip);
        asked.ShouldBeLessThanOrEqualTo(3);

        Lines(whole).Length.ShouldBeGreaterThan(1_000);
        throughout.ShouldBeGreaterThan(100);

        static (string, double, double)[] Lines(ShapeTextResult laid) =>
            [.. laid.Ops.OfType<IrTextOp>().Select(static text => (text.Unicode, text.XPt, text.YBaselinePt))];

        (ShapeTextResult Laid, int Asked) Asked(BodyProperties properties, int words)
        {
            int calls = 0;
            using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages), checkpoint: () => calls++);
            TextRun.Text text = Run(string.Concat(Enumerable.Repeat("lorem ", words)), Properties(typeface: face));
            ShapeTextResult laid = stage.Layout.Lay(new ShapeTextSite(
                Body(properties, Paragraph(null, text), Paragraph(null, text)), box, LayoutTransform.Identity, default, FontColour: null, Where));
            return (laid, calls);
        }
    }

    /// <summary>
    /// The places a line may end at are looked for before anything is measured, and a text of a hundred thousand letters
    /// can have none: no line ends beside a no-break space.
    /// </summary>
    [Fact]
    public void A_text_in_which_no_line_can_end_asks_while_it_is_searched()
    {
        const int letters = 300_000;
        int calls = 0;
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages), checkpoint: () => calls++);
        TextRun.Text[] runs = [.. Enumerable.Repeat(Run(string.Concat(Enumerable.Repeat("a\u00A0", 15_000))), 10)];

        stage.Layout.Lay(new ShapeTextSite(
            Body(Clipped, Paragraph(null, runs)), TextRect, LayoutTransform.Identity, default, FontColour: null, Where));

        calls.ShouldBeGreaterThan(letters / 10_000);
    }

    /// <summary>The letters of a turned text are gone over once more, to see how far they reach: the host is asked there too.</summary>
    [Fact]
    public void A_turned_text_asks_while_its_letters_are_measured()
    {
        const long thirtyDegrees = 1_800_000;
        TextBody twelve = Body(
            BodyProperties.Default with { Wrap = TextWrap.None },
            [.. Enumerable.Repeat(Paragraph(null, Run(new string('i', 250))), 12)]);

        int level = Asked(LayoutTransform.Identity, default);
        int turned = Asked(LayoutTransform.Rotate(thirtyDegrees, TextRect), TextOrientation.Of(flipH: false, flipV: false, thirtyDegrees));

        (turned - level).ShouldBe(3, "3,000 letters, and one question to each thousand");

        int Asked(LayoutTransform place, TextOrientation chain)
        {
            int calls = 0;
            using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages), checkpoint: () => calls++);
            ShapeTextResult laid = stage.Layout.Lay(new ShapeTextSite(twelve, TextRect, place, chain, FontColour: null, Where));
            (laid.Ops.Count + laid.OutlinedRuns).ShouldBe(12);
            return calls;
        }
    }

    /// <summary>
    /// §7.4: Aptos Narrow's stand-in is wider, so a line can be one that Excel does not need. That one is drawn, and so
    /// is a line that would fit without it. Where the text is too wide for a tenth to help, the lines are left out.
    /// Upright letters in place of an italic are as uncertain; Arial's stand-in is as wide as Arial. Verdana has none of
    /// its own, and a fallback may be a quarter wider than the font it stands for.
    /// </summary>
    [Theory]
    [InlineData("Aptos Narrow", false, 0.95, 1, 15.0, 2, true)]
    [InlineData("Aptos Narrow", false, 0.85, 1, 15.0, 1, false)]
    [InlineData("Aptos Narrow", false, 0.95, 2, 30.0, 3, true)]
    [InlineData("Aptos Narrow", false, 0.85, 2, 30.0, 2, false)]
    [InlineData("Aptos Narrow", false, 0.95, 2, 15.0, 2, true)]
    [InlineData("Segoe UI", true, 0.95, 1, 16.0, 2, true)]
    [InlineData("Segoe UI", false, 0.95, 1, 16.0, 1, false)]
    [InlineData("Arial", true, 0.95, 1, 15.0, 1, false)]
    [InlineData("Verdana", false, 0.85, 1, 16.0, 2, true)]
    [InlineData("Verdana", false, 0.75, 1, 16.0, 1, false)]
    public void A_line_that_a_narrower_face_may_not_need_is_drawn(
        string face, bool italic, double share, int paragraphs, double height, int lines, bool uncounted)
    {
        TextParagraph words = Paragraph(null, Run("one two", Properties(typeface: face) with { Italic = italic }));
        double needed = Enumerable.Range(1, 400).Select(static quarter => quarter / 4.0).First(width => Laid(1, width, 100.0).Lines == 1);

        Laid(paragraphs, needed * share, height).ShouldBe((lines, uncounted));

        (int Lines, bool Uncounted) Laid(int count, double width, double high)
        {
            TextParagraph[] body = [words, .. Enumerable.Repeat(Paragraph(null, Run("one")), count - 1)];
            ShapeTextResult laid = Lay(Body(Clipped, body), new IrRect(0.0, 0.0, width, high));
            return (laid.Ops.OfType<IrTextOp>().Count(), laid.Uncounted);
        }
    }

    /// <summary>
    /// §7.1: a text rectangle without a width divides no line, and under equal insets its text begins where it says. One
    /// that has no height either cuts nothing. A side turned inside out is no side, at the corner stated first (measured).
    /// </summary>
    [Theory]
    [InlineData(50.0, 0.0, 0.0, 50.0, 50.0, 3.6, true)]
    [InlineData(0.0, 0.0, 0.0, 0.0, 0.0, 0.0, false)]
    [InlineData(100.0, 50.0, -100.0, -50.0, 100.0, 50.0, false)]
    [InlineData(100.0, 0.0, -100.0, 50.0, 100.0, 3.6, true)]
    [InlineData(0.0, 50.0, 100.0, -50.0, 7.2, 50.0, true)]
    [InlineData(0.0, 25.0, 100.0, 0.0, 7.2, 25.0, true)]
    public void A_text_rectangle_without_a_side_gives_the_text_its_first_corner(
        double x, double y, double width, double height, double left, double top, bool clipped)
    {
        BodyProperties properties = BodyProperties.Default with { VerticalOverflow = TextOverflow.Clip, HorizontalOverflow = TextOverflow.Clip };

        ShapeTextResult laid = Lay(Body(properties, Paragraph(null, Run("one two three"))), new IrRect(x, y, width, height));

        IrTextOp text = laid.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        text.XPt.ShouldBe(left, Tolerance);
        text.YBaselinePt.ShouldBe(top + (Ascent * 11.0), Tolerance);
        (laid.Clip is not null).ShouldBe(clipped);
    }

    /// <summary>
    /// §7.1: insets that cross, in a rectangle without a side as in one that is too small, leave the middle between the
    /// two edges they state (measured with 20 pt on the left and 12 pt above, and none at the other sides).
    /// </summary>
    [Theory]
    [InlineData(20.0, 0.0, 0.0, 30.0, 30.0, 12.0)]
    [InlineData(0.0, 15.0, 40.0, 0.0, 20.0, 21.0)]
    [InlineData(40.0, 30.0, -40.0, -30.0, 50.0, 36.0)]
    [InlineData(0.0, 0.0, 40.0, 5.0, 20.0, 8.5)]
    public void Insets_that_cross_leave_the_middle_between_them(double x, double y, double width, double height, double left, double top)
    {
        BodyProperties properties = BodyProperties.Default with { LeftInset = 254_000, TopInset = 152_400, RightInset = 0, BottomInset = 0 };

        IrTextOp text = Lay(Body(properties, Paragraph(null, Run("one"))), new IrRect(x, y, width, height))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        text.XPt.ShouldBe(left, Tolerance);
        text.YBaselinePt.ShouldBe(top + (Ascent * 11.0), Tolerance);
    }

    /// <summary>
    /// §7.1: lines that run down the page are divided at the rectangle's height, and a rectangle turned inside out stands
    /// about its own middle in a shape that lies across (measured).
    /// </summary>
    [Fact]
    public void A_rectangle_without_a_width_still_divides_lines_that_run_down_the_page()
    {
        TextBody words = Body(Clipped with { Vertical = TextVertical.Vertical, VerticalOverflow = null }, Paragraph(null, Run("one two three four")));

        Lay(words, new IrRect(50.0, 0.0, 0.0, 50.0)).OutlinedRuns.ShouldBe(2);
        Lay(words, new IrRect(0.0, 25.0, 100.0, 0.0)).OutlinedRuns.ShouldBe(1);

        const long quarter = 5_400_000;
        IrTextOp upright = Lay(
                Body(BodyProperties.Default with { Upright = true }, Paragraph(null, Run("Up"))),
                new IrRect(100.0, 0.0, -100.0, 50.0),
                LayoutTransform.Rotate(quarter, TextRect),
                TextOrientation.Of(flipH: false, flipV: false, quarter))
            .Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        // 100 pt is where the rectangle begins, and the 50 pt it is high lie across about it.
        upright.XPt.ShouldBe(75.0 + LeftInset, Tolerance);
        upright.YBaselinePt.ShouldBe(25.0 + (Ascent * 11.0), Tolerance);
    }

    /// <summary>A clip on both axes and no insets.</summary>
    private static BodyProperties Clipped { get; } = BodyProperties.Default with
    {
        LeftInset = 0,
        TopInset = 0,
        RightInset = 0,
        BottomInset = 0,
        VerticalOverflow = TextOverflow.Clip,
        HorizontalOverflow = TextOverflow.Clip,
    };

    /// <summary>So many paragraphs of one line each: "line 1", "line 2" and so on.</summary>
    private static TextParagraph[] Lines(int count, ParagraphProperties? properties = null) =>
        [.. Enumerable.Range(1, count).Select(at => Paragraph(properties, Run(FormattableString.Invariant($"line {at}"))))];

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
    /// A turned body in an <c>.otf</c> font is turned like any other: its outlines are charstrings and not
    /// <c>glyf</c> records, and FS-06 §13 gives both (RE-951).
    /// </summary>
    [Fact]
    public void A_turned_body_in_an_otf_face_is_drawn_turned()
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        using var shaped = new OneFaceStage(CffFace.Font(), report);

        TextBody body = Body(
            BodyProperties.Default with { Vertical = TextVertical.Vertical },
            Paragraph(null, Run("HAl", Properties(typeface: CffFace.Family))));

        ShapeTextResult laid = shaped.Layout.Lay(
            new ShapeTextSite(body, TextRect, LayoutTransform.Identity, TextOrientation.Level, FontColour: null, Where));

        laid.OutlinedRuns.ShouldBe(1);
        IrFillPathOp path = Outlines(laid).ShouldHaveSingleItem();

        // Three letters, one contour each, straight edges alone: the H has twelve, the A three, the l four.
        path.Path.Count(static segment => segment.Cmd == 'M').ShouldBe(3);
        path.Path.Count(static segment => segment.Cmd == 'L').ShouldBe(11 + 2 + 3);
        path.Path.ShouldNotContain(static segment => segment.Cmd == 'C');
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
    /// §7.3: a run that line feeds divide keeps its underline on each of its lines, below its own letters alone, and the
    /// runs beside it have none.
    /// </summary>
    [Theory]
    [InlineData(TextWrap.Square)]
    [InlineData(TextWrap.None)]
    public void A_run_that_line_feeds_divide_is_underlined_on_each_of_its_lines(TextWrap wrap)
    {
        IrOp[] ops = [.. Lay(Body(
            BodyProperties.Default with { Wrap = wrap },
            Paragraph(null, Run("ab"), Run("one\n\ntwo", Properties(underline: "sng")), Run("cd\nef")))).Ops];
        IrTextOp[] texts = [.. ops.OfType<IrTextOp>()];
        IrFillRectOp[] rules = [.. ops.OfType<IrFillRectOp>()];

        texts.Select(static text => text.Unicode).ShouldBe(["ab", "one", "two", "cd", "ef"]);
        rules.Length.ShouldBe(2);
        foreach ((IrFillRectOp rule, IrTextOp text) in rules.Zip([texts[1], texts[2]]))
        {
            rule.Rect.X.ShouldBe(text.XPt, Tolerance);
            rule.Rect.W.ShouldBe(Advance(text), Tolerance);
            rule.Rect.Y.ShouldBeInRange(text.YBaselinePt, text.YBaselinePt + (Descent * 11.0));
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
        IrFillPathOp[] paths = Outlines(turned);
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

    /// <summary>
    /// §7.3's <c>@baseline</c> says how far a run stands off the line, in thousandths of a percent of its size. Excel's own
    /// PDF has a run of 10 pt 3.00 pt above it at 30000 and 2.40 pt below it at -25000, on its grid of 0.12 pt.
    /// </summary>
    [Theory]
    [InlineData(30000, -6.0)]
    [InlineData(-25000, 5.0)]
    [InlineData(10000, -2.0)]
    [InlineData(-60000, 12.0)]
    public void A_raised_or_lowered_run_stands_as_far_off_the_line_as_it_states(int baseline, double below)
    {
        IrTextOp[] texts = [.. Lay(Body(Paragraph(
            null,
            Run("line", Properties(size: 2000)),
            Run("run", Properties(size: 2000, baseline: baseline))))).Ops.OfType<IrTextOp>()];

        (texts[1].YBaselinePt - texts[0].YBaselinePt).ShouldBe(below, Tolerance);
        texts[1].SizePt.ShouldBeLessThan(texts[0].SizePt);
    }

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

    /// <summary>What a page without an end shows of a turned body, in sheet points.</summary>
    private static IrFillPathOp[] Outlines(ShapeTextResult laid) =>
        [.. laid.Turned.ShouldNotBeNull().On(new FrameTransform(0.0, 0.0, 1.0), new IrRect(-1e5, -1e5, 2e5, 2e5)).Cast<IrFillPathOp>()];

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
    /// A text stage whose resolver can also reach one face more — the bundled set first, as
    /// always, then the face, through the system font source §1's step 2 reads.
    /// </summary>
    private sealed class OneFaceStage : IDisposable
    {
        private readonly TextShaper _shaper;

        internal OneFaceStage(byte[] face, ReportBuilder report)
        {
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
        public IReadOnlyList<FontFileHandle> Enumerate() => [new FontFileHandle("own.otf", () => [.. face])];
    }
}
