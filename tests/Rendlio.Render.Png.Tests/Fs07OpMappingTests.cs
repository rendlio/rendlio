using Rendlio.Ir;
using Rendlio.Report;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11: the op → SkiaSharp mapping, row by row, measured through the pixels each row produces
/// rather than through the calls it makes.
/// </summary>
/// <remarks>
/// <para>
/// A recording canvas would have pinned the call shape and nothing about the picture. These tests
/// assert what each row draws, so a row wired to the right Skia method with the wrong argument — a
/// clip that unions instead of intersecting, a fill rule inverted, a colour whose channels have slid
/// one place — reddens.
/// </para>
/// <para>
/// Every page is rasterised at 144 dpi, exactly 2 px per pt, so each probe reads as a claim about
/// points and every edge in these fixtures lands on a whole pixel: antialiasing then cannot blur an
/// answer, and a probe one pixel inside an edge means one pixel and not "about there".
/// </para>
/// </remarks>
public sealed class Fs07OpMappingTests
{
    private const int TwoPixelsPerPoint = 144;

    private const uint Red = 0xE01020FFu;
    private const uint Green = 0x10A030FFu;
    private const uint Black = 0x000000FFu;

    /// <summary>Every concrete op of FS-08 §3.1's frozen nine, and whether §11 draws it at M1.</summary>
    /// <remarks>
    /// The census below holds this list against the hierarchy by reflection, so a tenth op — or one
    /// of these two holes being filled — reddens here rather than going unnoticed in a switch.
    /// </remarks>
    private static readonly string[] RefusedOps = [nameof(IrTextOp), nameof(IrImageOp)];

    [Fact]
    public void Save_ClipRect_and_Restore_intersect_the_clip_and_then_give_it_back()
    {
        // §11 rows 1-3. The clip covers the left half of the page, so the whole-page fill inside the
        // pair reaches only that half — a ClipOperation.Difference, or a clip applied and never
        // popped, changes a different half of this picture in each case.
        using RasterisedPage raster = Rasterise(
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 0.0, 50.0, 100.0)),
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), Red),
            new IrRestoreOp(),
            new IrFillRectOp(new IrRect(60.0, 0.0, 10.0, 10.0), Green));

        Assert.Equal(Color(Red), raster.At(50, 50));
        Assert.Equal(Color(Red), raster.At(99, 50));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 50));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(150, 50));

        // And the clip is gone after the restore: this fill is outside it and is drawn.
        Assert.Equal(Color(Green), raster.At(125, 10));
    }

    [Fact]
    public void Two_nested_clips_intersect_rather_than_replacing_one_another()
    {
        // §11's ClipRect row is SKClipOperation.Intersect, and the difference between intersecting
        // and replacing is invisible on one clip. The inner clip here is the bottom half; only the
        // overlap of the two — the bottom-left quadrant — may be painted.
        using RasterisedPage raster = Rasterise(
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 0.0, 50.0, 100.0)),
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 50.0, 100.0, 50.0)),
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), Red),
            new IrRestoreOp(),
            new IrRestoreOp());

        Assert.Equal(Color(Red), raster.At(25, 150));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(25, 50));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(150, 150));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(150, 50));
    }

    [Fact]
    public void FillRect_paints_the_IR_colour_channel_for_channel()
    {
        // FS-08 §4's uint is 0xRRGGBBAA and SKColor's own uint conversion reads 0xAARRGGBB, so the
        // two orders differ by a rotation. The colour here has three distinguishable colour bytes and
        // is opaque, so what comes back is what the IR said rather than what it blended to — the
        // composite is measured on its own below.
        const uint Distinguishable = 0x123456FFu;

        using RasterisedPage raster = Rasterise(
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), 0xFFFFFFFFu),
            new IrFillRectOp(new IrRect(20.0, 20.0, 60.0, 60.0), Distinguishable));

        SKColor painted = raster.At(100, 100);

        Assert.Equal(0x12, painted.Red);
        Assert.Equal(0x34, painted.Green);
        Assert.Equal(0x56, painted.Blue);
        Assert.Equal(byte.MaxValue, painted.Alpha);

        // The rotation the assertion above exists to catch, spelled out: reading the same uint as
        // SKColor's own 0xAARRGGBB would have produced this colour instead.
        Assert.NotEqual(new SKColor(Distinguishable), painted);
    }

    [Fact]
    public void A_partly_transparent_fill_composites_over_what_is_already_there()
    {
        // FS-07 §5's alpha, from the raster side: the PDF path emits a shared ExtGState and this one
        // has the alpha in the paint, and both have to land on the same pixel. Half-opaque black over
        // opaque white is mid-grey; a rasteriser that dropped the alpha byte would paint it black and
        // one that dropped the op would leave it white.
        using RasterisedPage raster = Rasterise(
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 100.0), 0x00000080u));

        SKColor painted = raster.At(100, 100);

        Assert.Equal(byte.MaxValue, painted.Alpha);
        Assert.InRange(painted.Red, 120, 136);
        Assert.Equal(painted.Red, painted.Green);
        Assert.Equal(painted.Red, painted.Blue);
    }

    [Theory]
    [InlineData(IrFillRule.Nonzero, true)]
    [InlineData(IrFillRule.Evenodd, false)]
    public void FillPath_honours_the_winding_rule_the_op_carries(IrFillRule fillRule, bool overlapFilled)
    {
        // §11's FillPath row is `SKPath (FillType = Winding or EvenOdd)`. The two rules differ only
        // where a path overlaps itself, so the fixture is two squares wound the same way: their
        // overlap has winding number 2 and crossing number 2, which nonzero fills and even-odd does
        // not. On a path that does not overlap, both rules agree and this theory would prove nothing.
        using RasterisedPage raster = Rasterise(
            new IrFillPathOp(
                [
                    new IrPathSeg('M', [10.0, 10.0]),
                    new IrPathSeg('L', [60.0, 10.0]),
                    new IrPathSeg('L', [60.0, 60.0]),
                    new IrPathSeg('L', [10.0, 60.0]),
                    new IrPathSeg('Z', []),
                    new IrPathSeg('M', [30.0, 30.0]),
                    new IrPathSeg('L', [80.0, 30.0]),
                    new IrPathSeg('L', [80.0, 80.0]),
                    new IrPathSeg('L', [30.0, 80.0]),
                    new IrPathSeg('Z', []),
                ],
                Red,
                fillRule));

        // Outside the overlap both rules fill.
        Assert.Equal(Color(Red), raster.At(40, 40));
        Assert.Equal(Color(Red), raster.At(140, 140));

        // Inside it they disagree, which is the whole of the row.
        Assert.Equal(
            overlapFilled ? Color(Red) : PngRasteriser.PageBackground,
            raster.At(90, 90));
    }

    [Fact]
    public void FillPath_draws_the_cubic_of_FS08s_path_language()
    {
        // FS-08 §3.1's path subset is M, L, C and Z with arcs pre-flattened by the producer, so C is
        // the only curve there is and a rasteriser that treated its six arguments as two points
        // would draw a straight line between the endpoints. The control points here bulge the curve
        // well clear of the chord, so the two readings differ at the probe.
        using RasterisedPage raster = Rasterise(
            new IrFillPathOp(
                [
                    new IrPathSeg('M', [10.0, 90.0]),
                    new IrPathSeg('C', [10.0, 10.0, 90.0, 10.0, 90.0, 90.0]),
                    new IrPathSeg('Z', []),
                ],
                Red,
                IrFillRule.Nonzero));

        // Under the bulge, above the chord from (10,90) to (90,90).
        Assert.Equal(Color(Red), raster.At(100, 80));

        // A straight chord would have left this white; the curve reaches it.
        Assert.Equal(Color(Red), raster.At(100, 60));

        // And above the curve's own apex, both readings agree that nothing is painted.
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 10));
    }

    [Fact]
    public void StrokePath_narrows_a_round_cap_to_butt()
    {
        // FS-07 §11's stroke constants must equal §4's PDF stroke state, and both fix SKStrokeCap
        // .Butt. This op asks for Round: a round cap on a 20 pt stroke would extend the segment 10 pt
        // past each endpoint, so the probe 5 pt beyond the end is the difference between the two.
        Assert.True(
            EmitterStrokeState.Narrows(IrLineCap.Round, EmitterStrokeState.Join),
            "the predicate that says this op is narrowed disagrees with the pixels below");

        using RasterisedPage raster = Rasterise(
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [30.0, 50.0]),
                    new IrPathSeg('L', [70.0, 50.0]),
                ],
                Black,
                20.0,
                Dash: null,
                Cap: IrLineCap.Round,
                Join: EmitterStrokeState.Join));

        // Inside the segment: painted either way.
        Assert.Equal(Color(Black), raster.At(100, 100));

        // 5 pt beyond the endpoint: butt stops at x = 30 pt, round would reach x = 20 pt.
        Assert.Equal(PngRasteriser.PageBackground, raster.At(50, 100));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(150, 100));

        // And one pixel inside the endpoint is painted, so the stroke really is there.
        Assert.Equal(Color(Black), raster.At(61, 100));
    }

    [Fact]
    public void StrokePath_narrows_a_bevel_join_to_miter_with_the_limit_section_4_fixes()
    {
        // The other half of the narrowing. A 90° corner stroked 20 pt wide has its outer edges meet
        // at (80, 20); a miter fills that corner, a bevel cuts it off along the chord from (70, 20)
        // to (80, 30). The probe sits inside the miter triangle and outside the bevel, so it is
        // exactly the difference between the join the op asked for and the one §11 draws.
        Assert.True(EmitterStrokeState.Narrows(EmitterStrokeState.Cap, IrLineJoin.Bevel));
        Assert.Equal(10.0, EmitterStrokeState.MiterLimit);

        using RasterisedPage raster = Rasterise(
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [30.0, 30.0]),
                    new IrPathSeg('L', [70.0, 30.0]),
                    new IrPathSeg('L', [70.0, 70.0]),
                ],
                Black,
                20.0,
                Dash: null,
                Cap: EmitterStrokeState.Cap,
                Join: IrLineJoin.Bevel));

        Assert.Equal(Color(Black), raster.At(156, 42));

        // The corner itself, painted under either join — the firing control for the probe above.
        Assert.Equal(Color(Black), raster.At(140, 60));
    }

    [Fact]
    public void A_dash_breaks_a_stroke_where_the_pattern_says_it_does()
    {
        // §11's `SKPathEffect.CreateDash(dash, 0)`. Phase 0 means the pattern starts "on" at the
        // start of the path, so 10 pt on / 10 pt off from x = 0 paints 0-10, skips 10-20, paints
        // 20-30. A dropped dash paints all of it and a phase of anything else moves the first gap.
        using RasterisedPage raster = Rasterise(
            new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [10.0, 10.0]));

        Assert.Equal(Color(Black), raster.At(10, 100));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(30, 100));
        Assert.Equal(Color(Black), raster.At(50, 100));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(70, 100));
    }

    [Fact]
    public void An_odd_length_dash_array_draws_the_same_pattern_the_doubled_one_does()
    {
        // FS-08 §3.1 admits any non-empty dash array and PDF cycles through it, so `[3]` is 3 pt on,
        // 3 pt off; Skia requires an even count. Repeating the array once is the identity on that
        // cycle, and this is the assertion that the two really are the same picture rather than the
        // odd case quietly becoming a solid stroke.
        AssertSamePicture(
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [7.0])],
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [7.0, 7.0])],
            "an odd-length dash array must draw the cycle it names");

        // And the three-element case, where the doubling is not just a repeat of one number:
        // [3,1,2] is 3 on, 1 off, 2 on, 3 off, 1 on, 2 off — a period of six, not three.
        AssertSamePicture(
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [3.0, 1.0, 2.0])],
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [3.0, 1.0, 2.0, 3.0, 1.0, 2.0])],
            "a three-element dash array's period is six lengths, not three");

        // The firing control: the doubled array is not the same picture as a solid stroke, so the
        // two comparisons above are not both passing by having drawn nothing distinctive.
        AssertDifferentPicture(
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, [7.0])],
            [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, null)]);
    }

    [Fact]
    public void A_dash_array_with_no_period_draws_the_unbroken_line_PDF_prescribes()
    {
        // FS-08 §7 admits a non-negative dash array and reports only the empty one, so `[0, 0]` is a
        // document the rasteriser can be handed. It names no pattern: ISO 32000-1 §8.4.3.6 requires
        // the PDF array's values to be "nonnegative numbers, not all zero" and draws an unbroken line
        // for the empty array, and Skia refuses both. Solid is therefore the one rendering the two
        // back-ends can agree on — taken here rather than invented, and filed against IrValidator so
        // the document is refused where malformed documents are refused.
        foreach (IReadOnlyList<double> noPeriod in new IReadOnlyList<double>[]
        {
            [],
            [0.0],
            [0.0, 0.0],
            [0.0, 0.0, 0.0, 0.0],
        })
        {
            AssertSamePicture(
                [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, noPeriod)],
                [new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, null)],
                $"a dash array of {noPeriod.Count} zero length(s) names no pattern");
        }
    }

    [Fact]
    public void A_dashed_op_does_not_leave_its_pattern_on_the_next_one()
    {
        // The paint is reused across a page's ops, so the dash of one stroke is set on the same
        // SKPaint the next one uses. A rasteriser that only ever assigned a PathEffect would dash
        // every stroke after the first dashed one for the rest of the page.
        AssertSamePicture(
            [
                new IrLineOp(0.0, 20.0, 100.0, 20.0, Black, 4.0, [10.0, 10.0]),
                new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, null),
            ],
            [
                new IrLineOp(0.0, 20.0, 100.0, 20.0, Black, 4.0, [10.0, 10.0]),
                new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, null),
            ],
            "the same page must rasterise the same way twice");

        using RasterisedPage raster = Rasterise(
            new IrLineOp(0.0, 20.0, 100.0, 20.0, Black, 4.0, [10.0, 10.0]),
            new IrLineOp(0.0, 50.0, 100.0, 50.0, Black, 4.0, null));

        // The first line is dashed …
        Assert.Equal(PngRasteriser.PageBackground, raster.At(30, 40));

        // … and the second, at the same x, is not.
        Assert.Equal(Color(Black), raster.At(30, 100));
    }

    [Fact]
    public void A_coloured_op_does_not_leave_its_colour_on_the_next_one()
    {
        // The same trap for the fill paint: two fills of different colours, and the second must be
        // its own colour rather than the first's.
        using RasterisedPage raster = Rasterise(
            new IrFillRectOp(new IrRect(0.0, 0.0, 40.0, 40.0), Red),
            new IrFillRectOp(new IrRect(60.0, 60.0, 40.0, 40.0), Green));

        Assert.Equal(Color(Red), raster.At(40, 40));
        Assert.Equal(Color(Green), raster.At(160, 160));
    }

    [Fact]
    public void Ops_are_played_in_array_order_so_the_later_one_covers_the_earlier()
    {
        // FS-08 §5's z-order contract is a statement about array order, and FS-07 §1's playback rule
        // — one call per op, in order, no reordering and no coalescing — is what makes it hold.
        // Two identical rectangles in two colours: whichever is second is what the pixel shows.
        using RasterisedPage first = Rasterise(
            new IrFillRectOp(new IrRect(10.0, 10.0, 50.0, 50.0), Red),
            new IrFillRectOp(new IrRect(10.0, 10.0, 50.0, 50.0), Green));

        using RasterisedPage second = Rasterise(
            new IrFillRectOp(new IrRect(10.0, 10.0, 50.0, 50.0), Green),
            new IrFillRectOp(new IrRect(10.0, 10.0, 50.0, 50.0), Red));

        Assert.Equal(Color(Green), first.At(60, 60));
        Assert.Equal(Color(Red), second.At(60, 60));
    }

    [Fact]
    public void Nothing_is_culled_and_an_op_that_straddles_the_page_edge_paints_its_visible_part()
    {
        // FS-07 §1's rule, which this back-end owes identically: no culling. An op wholly outside the
        // page box has nothing observable to assert — Skia clips it to the surface either way — so
        // what is asserted is the half that does show, plus that a page of nothing but off-page ops
        // rasterises to a clean white page rather than throwing or being skipped into a different
        // op order.
        using RasterisedPage straddling = Rasterise(
            new IrFillRectOp(new IrRect(-20.0, -20.0, 40.0, 40.0), Red));

        Assert.Equal(Color(Red), straddling.At(0, 0));
        Assert.Equal(Color(Red), straddling.At(39, 39));
        Assert.Equal(PngRasteriser.PageBackground, straddling.At(40, 40));

        using RasterisedPage offPage = Rasterise(
            new IrFillRectOp(new IrRect(-100.0, -100.0, 50.0, 50.0), Red),
            new IrFillRectOp(new IrRect(500.0, 500.0, 50.0, 50.0), Green));

        Assert.Equal(PngRasteriser.PageBackground, offPage.At(0, 0));
        Assert.Equal(PngRasteriser.PageBackground, offPage.At(199, 199));
    }

    [Fact]
    public void A_text_op_is_refused_and_the_refusal_names_the_child_that_lands_it()
    {
        NotSupportedException failure = Assert.Throws<NotSupportedException>(
            () => Rasterise(new IrTextOp(
                FontId: 0,
                SizePt: 11.0,
                Rgba: Black,
                XPt: 10.0,
                YBaselinePt: 20.0,
                Dir: IrTextDirection.Ltr,
                Unicode: "Rendlio",
                Glyphs: [new IrGlyph(53, 6.0, 0.0, 0.0)])));

        Assert.Contains("FS-07 §11", failure.Message, StringComparison.Ordinal);
        Assert.Contains("injected delegate", failure.Message, StringComparison.Ordinal);
        Assert.Contains("GlyphPlacement.Resolve", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_image_op_is_refused_and_the_refusal_names_the_fallback_it_cannot_raise()
    {
        // FS-07 §6 and OPEN-7 give the M1 fallback: not drawn, and recorded as `unsupported` for
        // F-PDF-images. The entry needs a ReportLocation, which the IR does not carry, and the
        // RegisterImage count that makes it truthful — so the refusal names the feature id through
        // the generated constant, which means a registry entry renamed out from under it breaks the
        // build here rather than leaving the sentence pointing at nothing.
        NotSupportedException failure = Assert.Throws<NotSupportedException>(
            () => Rasterise(new IrImageOp(0, new IrRect(10.0, 10.0, 20.0, 20.0))));

        Assert.Contains("FS-07 §6", failure.Message, StringComparison.Ordinal);
        Assert.Contains(Features.F_PDF_Images, failure.Message, StringComparison.Ordinal);
        Assert.Contains("OPEN-7", failure.Message, StringComparison.Ordinal);
        Assert.True(Features.IsRegistered(Features.F_PDF_Images));
    }

    [Fact]
    public void A_path_segment_outside_FS08s_language_is_refused_rather_than_skipped()
    {
        foreach (IrPathSeg bad in new[]
        {
            new IrPathSeg('Q', [10.0, 10.0, 20.0, 20.0]),
            new IrPathSeg('A', [1.0]),
        })
        {
            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
                () => Rasterise(new IrFillPathOp([new IrPathSeg('M', [0.0, 0.0]), bad], Red, IrFillRule.Nonzero)));

            Assert.Contains("InvalidPathCommand", failure.Message, StringComparison.Ordinal);
        }

        foreach (IrPathSeg bad in new[]
        {
            new IrPathSeg('M', [10.0]),
            new IrPathSeg('L', [10.0, 20.0, 30.0]),
            new IrPathSeg('C', [1.0, 2.0, 3.0, 4.0]),
            new IrPathSeg('Z', [1.0]),
        })
        {
            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
                () => Rasterise(new IrFillPathOp([bad], Red, IrFillRule.Nonzero)));

            Assert.Contains("InvalidPathArgumentCount", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_undefined_fill_rule_is_refused_rather_than_defaulted()
    {
        // FS-08 §7's UndefinedEnumValue, reachable only by a cast from an out-of-range integer —
        // which the JSON reader refuses but a hand-built document can carry. Defaulting it would pick
        // a winding rule the document did not ask for.
        //
        // The fill rule is the ONLY one of the three enum mappings this can reach, and the name says
        // so rather than implying otherwise. PngRasteriser.CapOf and JoinOf have one call site each
        // and both are handed the compile-time constants EmitterStrokeState.Cap / .Join, so their
        // Round/Square/Bevel arms and their default: throws are unreachable from any document a test
        // can build — deliberately, because FS-07 §11 fixes butt and miter for both back-ends. Those
        // arms exist so that the branch of FS-07 OPEN-5 which honours all six values costs a call
        // site rather than a new table; making them reachable, and testing them, is OPEN-5's.
        // What IS covered today is the narrowing decision itself, over all nine cap/join pairs:
        // Rendlio.Ir.Tests.EmitterStrokeStateTests.Narrows_is_true_for_every_pair_but_the_one_the_state_draws.
        InvalidOperationException fillRule = Assert.Throws<InvalidOperationException>(
            () => Rasterise(new IrFillPathOp(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [10.0, 10.0]), new IrPathSeg('Z', [])],
                Red,
                (IrFillRule)7)));

        Assert.Contains("IrFillRule", fillRule.Message, StringComparison.Ordinal);
        Assert.Contains("UndefinedEnumValue", fillRule.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_11s_rows_cover_every_op_of_the_closed_hierarchy_and_two_of_them_are_refusals()
    {
        // The same guard IrPlaybackTests puts on the PDF driver's switch, from the raster side. IrOp's
        // constructor is private protected, so no test can build a tenth op to drive the final arm
        // with — what CAN rot is this back-end falling behind the table, so the table is counted by
        // reflection and every row is required to be either drawn below or named as a refusal.
        string[] concrete =
        [
            .. typeof(IrOp).Assembly
                .GetTypes()
                .Where(static type => !type.IsAbstract && typeof(IrOp).IsAssignableFrom(type))
                .Select(static type => type.Name)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(9, concrete.Length);

        IrOp[] drawn =
        [
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 0.0, 100.0, 100.0)),
            new IrFillRectOp(new IrRect(10.0, 10.0, 20.0, 20.0), Red),
            new IrFillPathOp(
                [
                    new IrPathSeg('M', [40.0, 40.0]),
                    new IrPathSeg('L', [60.0, 40.0]),
                    new IrPathSeg('L', [50.0, 60.0]),
                    new IrPathSeg('Z', []),
                ],
                Green,
                IrFillRule.Nonzero),
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [10.0, 70.0]),
                    new IrPathSeg('C', [30.0, 60.0, 50.0, 80.0, 70.0, 70.0]),
                ],
                Black,
                1.5,
                [3.0, 1.5],
                IrLineCap.Round,
                IrLineJoin.Bevel),
            new IrLineOp(0.0, 90.0, 100.0, 90.0, Black, 0.5),
            new IrRestoreOp(),
        ];

        // Every drawable row in one page: the ops are the fixture and rasterising is the assertion.
        using RasterisedPage raster = Rasterise(drawn);
        Assert.Equal(200, raster.Width);

        string[] covered =
        [
            .. drawn.Select(static op => op.GetType().Name).Concat(RefusedOps)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(concrete, covered);
    }

    private static RasterisedPage Rasterise(params IrOp[] ops) =>
        new(new IrPage(100.0, 100.0, ops), TwoPixelsPerPoint);

    /// <summary>FS-08 §4's 0xRRGGBBAA as the opaque Skia colour a probe compares against.</summary>
    private static SKColor Color(uint rgba) => new(
        (byte)(rgba >> 24),
        (byte)(rgba >> 16),
        (byte)(rgba >> 8),
        (byte)rgba);

    private static void AssertSamePicture(IrOp[] left, IrOp[] right, string because)
    {
        (int X, int Y)? difference = FirstDifference(left, right);

        Assert.True(
            difference is null,
            FormattableString.Invariant(
                $"{because}, but the two pages differ at ({difference?.X}, {difference?.Y})."));
    }

    private static void AssertDifferentPicture(IrOp[] left, IrOp[] right) => Assert.NotNull(
        FirstDifference(left, right));

    private static (int X, int Y)? FirstDifference(IrOp[] left, IrOp[] right)
    {
        using RasterisedPage first = new(new IrPage(100.0, 100.0, left), TwoPixelsPerPoint);
        using RasterisedPage second = new(new IrPage(100.0, 100.0, right), TwoPixelsPerPoint);

        Assert.Equal(first.Width, second.Width);
        Assert.Equal(first.Height, second.Height);

        for (int y = 0; y < first.Height; y++)
        {
            for (int x = 0; x < first.Width; x++)
            {
                if (first.At(x, y) != second.At(x, y))
                {
                    return (x, y);
                }
            }
        }

        return null;
    }
}
