using System.Globalization;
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

    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const uint Red = 0xE01020FFu;
    private const uint Green = 0x10A030FFu;
    private const uint Black = 0x000000FFu;

    /// <summary>The ops of FS-08 §3.1's frozen nine that FS-07 §11 does not draw. None, now.</summary>
    /// <remarks>
    /// The census below holds this list against the hierarchy by reflection, so a tenth op reddens
    /// here rather than going unnoticed in a switch. <c>text</c> came off it when §11's TextRun row
    /// landed with the <see cref="IFontFaceSource"/> seam, and <c>image</c> came off it when the
    /// <c>Image</c> row landed with the <see cref="PngImageTable"/> one (RE-1232) — so the array is
    /// empty and the census is now the whole table being drawn. It is kept rather than deleted:
    /// FS-08 §3.1 can freeze a tenth op and FS-07 §11 can land it unimplemented, and an empty list
    /// beside a populated one is what makes the difference between those two states readable.
    /// </remarks>
    private static readonly string[] RefusedOps = [];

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

    /// <summary>
    /// FS-08 §3.1's three caps, and the two probes beyond a stroke's endpoint that tell them apart.
    /// </summary>
    /// <remarks>
    /// The stroke runs from (30, 50) pt to (70, 50) pt at 20 pt wide, so its left endpoint is at
    /// px (60, 100) and the cap it draws occupies px x from 40 to 60. <c>Near</c> is px (50, 100),
    /// 10 px short of the endpoint on the axis — outside a butt cap, inside the other two.
    /// <c>Corner</c> is px (43, 83), which is 3 px inside the projecting square's corner and 4 px
    /// outside the round cap's arc: the one place the two non-butt caps disagree.
    /// </remarks>
    public static TheoryData<IrLineCap, bool, bool> Caps => new()
    {
        { IrLineCap.Butt, false, false },
        { IrLineCap.Round, true, false },
        { IrLineCap.Square, true, true },
    };

    /// <summary>
    /// FS-08 §3.1's three joins, and the two probes outside a 90° corner that tell them apart.
    /// </summary>
    /// <remarks>
    /// The path turns at (70, 30) pt and is stroked 30 pt wide, so the outer edges meet at
    /// (85, 15) pt and the bevel chord runs from (70, 15) pt to (85, 30) pt. <c>Tip</c> is
    /// px (166, 34) — pt (83, 17) — inside the miter triangle, 3.4 pt outside the round arc and well
    /// outside the chord. <c>Bulge</c> is px (158, 42) — pt (79, 21) — 2.3 pt inside the round arc
    /// and 2.1 pt outside the chord, which is where round and bevel part company. A 90° miter has
    /// ratio root-2, far under FS-07 §4's limit of 10, so the miter is drawn and not cut back.
    /// </remarks>
    public static TheoryData<IrLineJoin, bool, bool> Joins => new()
    {
        { IrLineJoin.Miter, true, true },
        { IrLineJoin.Round, false, true },
        { IrLineJoin.Bevel, false, false },
    };

    [Theory]
    [MemberData(nameof(Caps))]
    public void StrokePath_draws_the_cap_the_op_asked_for(IrLineCap cap, bool near, bool corner)
    {
        // FS-07 §11's StrokePath row as OPEN-5 resolved it: the paint's SKStrokeCap is the op's own
        // `cap`, not a constant. All three values are drawn here through the pixels that separate
        // them, so a back-end that mapped two of them onto one — or reverted to butt — reddens.
        using RasterisedPage raster = Rasterise(
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [30.0, 50.0]),
                    new IrPathSeg('L', [70.0, 50.0]),
                ],
                Black,
                20.0,
                Dash: null,
                Cap: cap,
                Join: EmitterStrokeState.LineOpJoin));

        Assert.Equal(Expected(near), raster.At(50, 100));
        Assert.Equal(Expected(corner), raster.At(43, 83));

        // Inside the segment, painted under every cap — the control that says the stroke is there
        // at all, so a probe reading background above is a cap and not a missing op.
        Assert.Equal(Color(Black), raster.At(100, 100));
    }

    [Theory]
    [MemberData(nameof(Joins))]
    public void StrokePath_draws_the_join_the_op_asked_for(IrLineJoin join, bool tip, bool bulge)
    {
        // The other half of OPEN-5, and the half that also exercises FS-07 §4's miter limit: at 90°
        // the miter is not cut back, so the Miter row's `tip` probe is a claim about the limit as
        // much as about the join.
        using RasterisedPage raster = Rasterise(
            new IrStrokePathOp(
                [
                    new IrPathSeg('M', [30.0, 30.0]),
                    new IrPathSeg('L', [70.0, 30.0]),
                    new IrPathSeg('L', [70.0, 70.0]),
                ],
                Black,
                30.0,
                Dash: null,
                Cap: EmitterStrokeState.LineOpCap,
                Join: join));

        Assert.Equal(Expected(tip), raster.At(166, 34));
        Assert.Equal(Expected(bulge), raster.At(158, 42));

        // The corner itself, painted under every join — the firing control for the probes above.
        Assert.Equal(Color(Black), raster.At(140, 100));
    }

    [Fact]
    public void A_line_op_draws_the_two_constants_and_never_the_previous_ops_cap()
    {
        // FS-08 §3.1 gives `line` no cap and no join, so §4's Line row writes `0 J 0 j` and §11 the
        // matching Skia pair — EmitterStrokeState.LineOpCap/.LineOpJoin. The hazard this pins is
        // specific to how §11 is implemented rather than to what it says: one SKPaint is reused
        // across the page's ops, so a `strokePath` that set Square and a `line` that set nothing
        // would give the line a projecting cap, and the page would then depend on its own op order
        // in a way FS-00 §3 R4 forbids. The two pages below differ only in whether that
        // `strokePath` precedes the line.
        IrOp[] alone =
        [
            new IrLineOp(30.0, 50.0, 70.0, 50.0, Black, 20.0, Dash: null),
        ];

        IrOp[] afterASquareCappedStroke =
        [
            new IrStrokePathOp(
                [new IrPathSeg('M', [30.0, 90.0]), new IrPathSeg('L', [70.0, 90.0])],
                Black,
                4.0,
                Dash: null,
                Cap: IrLineCap.Square,
                Join: IrLineJoin.Bevel),
            new IrLineOp(30.0, 50.0, 70.0, 50.0, Black, 20.0, Dash: null),
        ];

        // Butt: the 10 px short of the endpoint that a square or round cap would have painted.
        foreach (IrOp[] page in new[] { alone, afterASquareCappedStroke })
        {
            using RasterisedPage raster = Rasterise(page);

            Assert.Equal(Color(Black), raster.At(100, 100));
            Assert.Equal(PngRasteriser.PageBackground, raster.At(50, 100));
            Assert.Equal(PngRasteriser.PageBackground, raster.At(43, 83));
        }
    }

    [Fact]
    public void An_undefined_cap_or_join_is_refused_rather_than_drawn_as_something_else()
    {
        // FS-08 §7's UndefinedEnumValue, on the two enums OPEN-5 made reachable from a document.
        // Before it resolved, CapOf and JoinOf were only ever handed compile-time constants and no
        // test could reach their default arms; the op's own values reach them now, so a cast from
        // an out-of-range integer — which the JSON reader refuses but a hand-built document can
        // carry — is a case this back-end has to answer. Drawing Skia's value for the same ordinal
        // would silently render a cap the document did not ask for.
        InvalidOperationException cap = Assert.Throws<InvalidOperationException>(
            () => Rasterise(new IrStrokePathOp(
                [new IrPathSeg('M', [10.0, 50.0]), new IrPathSeg('L', [90.0, 50.0])],
                Black,
                4.0,
                Dash: null,
                Cap: (IrLineCap)7,
                Join: EmitterStrokeState.LineOpJoin)));

        Assert.Contains("IrLineCap", cap.Message, StringComparison.Ordinal);
        Assert.Contains("UndefinedEnumValue", cap.Message, StringComparison.Ordinal);

        InvalidOperationException join = Assert.Throws<InvalidOperationException>(
            () => Rasterise(new IrStrokePathOp(
                [new IrPathSeg('M', [10.0, 50.0]), new IrPathSeg('L', [90.0, 50.0])],
                Black,
                4.0,
                Dash: null,
                Cap: EmitterStrokeState.LineOpCap,
                Join: (IrLineJoin)7)));

        Assert.Contains("IrLineJoin", join.Message, StringComparison.Ordinal);
        Assert.Contains("UndefinedEnumValue", join.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_4s_mapping_table_is_a_fact_about_both_libraries_it_names()
    {
        // FS-07 §4's table is the single place both back-ends read the cap/join mapping from, and
        // OPEN-5 was decided on a claim about it that nothing in the tree measures: that the IR
        // enums declare their values "in exactly the order ISO 32000-1 §8.4.3.3 and §8.4.3.4
        // enumerate the J and j operands and exactly the order SKStrokeCap/SKStrokeJoin declare
        // theirs" — which is what makes the mapping "total" and "a cast rather than a choice".
        //
        // Rendlio.Ir.Tests pins the first two columns against each other, which is all it can see:
        // that assembly does not link SkiaSharp. The third column is therefore asserted by nothing
        // today, and it is the column a package bump can move under us. This project links both,
        // so it is the only place the whole row is checkable — and the row is parsed out of the
        // document rather than retyped, so a Skia member FS-07 names that the library does not
        // have, or one whose ordinal has shifted, reddens here instead of standing as prose.
        string[] rows =
        [
            .. Lines(Fs07).Select(static line => line.Trim())
                .Where(static line =>
                    line.StartsWith("| `cap: \"", StringComparison.Ordinal)
                    || line.StartsWith("| `join: \"", StringComparison.Ordinal)),
        ];

        // Three caps and three joins — the same six FS-08 §3.1 admits. A row lost to a reformat
        // would otherwise make this test pass by checking less.
        Assert.Equal(6, rows.Length);

        foreach (string row in rows)
        {
            string[] cells = [.. row.Split('|').Select(static cell => cell.Trim().Trim('`'))];
            Assert.Equal(5, cells.Length);

            // `cap: "round"` → the op field, and the JSON token FS-08 §3.1 spells the value with.
            string[] field = cells[1].Split(':', 2);
            string token = field[1].Trim().Trim('"');

            // `1 J` → the operand ISO 32000-1 gives that value, and the operator it belongs to.
            string[] operand = cells[2].Split(' ', 2);
            int digit = int.Parse(operand[0], CultureInfo.InvariantCulture);

            // `SKStrokeCap.Round` → the member PngRasteriser hands to Skia for it.
            string[] skia = cells[3].Split('.', 2);

            if (field[0].Trim().Equals("cap", StringComparison.Ordinal))
            {
                Assert.Equal("J", operand[1]);
                Assert.Equal(nameof(SKStrokeCap), skia[0]);
                Assert.Equal(digit, (int)Enum.Parse<IrLineCap>(token, ignoreCase: true));
                Assert.Equal(digit, (int)Enum.Parse<SKStrokeCap>(skia[1], ignoreCase: false));
            }
            else
            {
                Assert.Equal("j", operand[1]);
                Assert.Equal(nameof(SKStrokeJoin), skia[0]);
                Assert.Equal(digit, (int)Enum.Parse<IrLineJoin>(token, ignoreCase: true));
                Assert.Equal(digit, (int)Enum.Parse<SKStrokeJoin>(skia[1], ignoreCase: false));
            }
        }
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
    public void A_text_op_is_drawn_when_the_page_is_rasterised_through_section_11s_face_lookup()
    {
        // §11's TextRun row lands here rather than in the refusal census below: `text` is drawn,
        // and the overload that carries no IFontFaceSource still refuses it. Both halves and the
        // row's own constants are Fs07TextRunTests'; this is the census's view of them, so that
        // the RefusedOps list above cannot go on claiming a hole that has been filled.
        IrTextOp run = new(
            FontId: 0,
            SizePt: 24.0,
            Rgba: Black,
            XPt: 10.0,
            YBaselinePt: 60.0,
            Dir: IrTextDirection.Ltr,
            Unicode: "Ren",
            Glyphs: [new IrGlyph(33, 15.0, 0.0, 0.0), new IrGlyph(59, 15.0, 0.0, 0.0)]);

        using RasterisedPage raster = new(
            new IrPage(100.0, 100.0, [run]),
            TwoPixelsPerPoint,
            new CarlitoFaceSource());

        Assert.NotEqual(PngRasteriser.PageBackground, FirstInk(raster));

        Assert.Throws<NotSupportedException>(() => Rasterise(run));
    }

    [Fact]
    public void An_image_op_is_drawn_when_the_page_is_rasterised_through_section_11s_image_table()
    {
        // §11's Image row lands here rather than in the refusal census below, the way the TextRun
        // row did before it: `image` is drawn, and the overloads carrying no PngImageTable take
        // FS-07 §6's documented fallback rather than throwing. The row's own rules — the two
        // decoders, the resample, the snap, the caching and the five fallback causes — are
        // Fs07ImageRowTests', and the committed pages are Fs07ImageResampleFixtureTests'; this is
        // the census's view of them, so the RefusedOps list above cannot go on claiming a hole
        // that has been filled.
        IrImageOp op = new(0, new IrRect(10.0, 10.0, 20.0, 20.0));
        PngImageTable images = new([new IrImage(
            0,
            "png",
            "cbdfcea25583c9c9f3ca646d8698b1942d838c4d1d704c0b421aa011741d69a6",
            SyntheticPng.Truecolour(1, 1, [0x00, 0x20, 0x40, 0x60]))]);

        using RasterisedPage drawn = new(
            new IrPage(100.0, 100.0, [op]),
            TwoPixelsPerPoint,
            new CarlitoFaceSource(),
            images);

        Assert.Equal(new SKColor(0x20, 0x40, 0x60, 0xFF), drawn.At(40, 40));
        Assert.Null(Assert.Single(images.Outcomes).Fallback);

        // And the overload without a table draws nothing and does not throw — FS-07 §6's fallback,
        // which is the answer §6 states for an emitter that cannot draw the op.
        using RasterisedPage seamless = Rasterise(op);
        Assert.Equal(PngRasteriser.PageBackground, seamless.At(40, 40));

        // The feature id the fallback is recorded under is still the generated constant, so a
        // registry entry renamed out from under this row breaks the build rather than leaving a
        // sentence pointing at nothing.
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
        // One of three enum mappings this back-end has, and all three are now reachable from a
        // document: OPEN-5 resolved that a `strokePath` is drawn with its own cap and join, so
        // PngRasteriser.CapOf and JoinOf take the op's values rather than a compile-time constant.
        // Their Round/Square/Bevel arms are covered by StrokePath_draws_the_cap_the_op_asked_for
        // and StrokePath_draws_the_join_the_op_asked_for, and their default: throws by
        // An_undefined_cap_or_join_is_refused_rather_than_drawn_as_something_else. This test is
        // the fill rule's share of the same property, and is kept separate because IrFillRule is
        // the one of the three that no FS-07 row ever narrowed.
        InvalidOperationException fillRule = Assert.Throws<InvalidOperationException>(
            () => Rasterise(new IrFillPathOp(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [10.0, 10.0]), new IrPathSeg('Z', [])],
                Red,
                (IrFillRule)7)));

        Assert.Contains("IrFillRule", fillRule.Message, StringComparison.Ordinal);
        Assert.Contains("UndefinedEnumValue", fillRule.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_11s_rows_cover_every_op_of_the_closed_hierarchy_and_none_of_them_is_a_refusal()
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
            new IrImageOp(0, new IrRect(70.0, 5.0, 25.0, 20.0)),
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
            new IrTextOp(
                FontId: 0,
                SizePt: 12.0,
                Rgba: Black,
                XPt: 12.0,
                YBaselinePt: 30.0,
                Dir: IrTextDirection.Ltr,
                Unicode: "Ren",
                Glyphs: [new IrGlyph(33, 7.0, 0.0, 0.0), new IrGlyph(59, 6.0, 0.0, 0.0)]),
            new IrRestoreOp(),
        ];

        // Every row in one page, and there is no other kind left: the ops are the fixture and
        // rasterising is the assertion. Through both seams, because `text` needs one and `image`
        // needs the other — the overloads without them are asserted by the two tests above and are
        // not what this census is about.
        PngImageTable images = new([new IrImage(
            0,
            "png",
            "cbdfcea25583c9c9f3ca646d8698b1942d838c4d1d704c0b421aa011741d69a6",
            SyntheticPng.Truecolour(1, 1, [0x00, 0x80, 0x10, 0x90]))]);

        using RasterisedPage raster = new(
            new IrPage(100.0, 100.0, drawn),
            TwoPixelsPerPoint,
            new CarlitoFaceSource(),
            images);
        Assert.Equal(200, raster.Width);
        Assert.Null(Assert.Single(images.Outcomes).Fallback);

        string[] covered =
        [
            .. drawn.Select(static op => op.GetType().Name).Concat(RefusedOps)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(concrete, covered);
    }

    /// <summary>One repository document's lines.</summary>
    /// <param name="relativePath">The document, repository-relative.</param>
    /// <returns>Its lines.</returns>
    private static string[] Lines(string relativePath) =>
        SpecFixtures.ReadRepositoryText(relativePath).Split('\n');

    /// <summary>The first pixel of a page that is not the background, scanning rows top-down.</summary>
    /// <param name="raster">The page to scan.</param>
    /// <returns>That pixel, or the background when the page has none.</returns>
    private static SKColor FirstInk(RasterisedPage raster)
    {
        for (int y = 0; y < raster.Height; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                SKColor pixel = raster.At(x, y);
                if (pixel != PngRasteriser.PageBackground)
                {
                    return pixel;
                }
            }
        }

        return PngRasteriser.PageBackground;
    }

    /// <summary>The colour a probe reads when a cap or join does, or does not, reach it.</summary>
    /// <param name="painted">Whether the value under test paints the probe.</param>
    /// <returns>The stroke colour, or the page background.</returns>
    private static SKColor Expected(bool painted) =>
        painted ? Color(Black) : PngRasteriser.PageBackground;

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
