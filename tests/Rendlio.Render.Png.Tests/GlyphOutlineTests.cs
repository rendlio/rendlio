using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's snap — <see cref="GlyphOutline"/> — pinned directly: the grid, the bound on how far
/// a coordinate may move to reach it, and that the copy is verb for verb.
/// </summary>
/// <remarks>
/// <para>
/// These are the claims the cross-platform digests on <c>PNG/text-placement</c> rest on, taken one
/// at a time so that a moved digest has a diagnosis waiting for it: the pixels agree across win-x64
/// and linux-x64 because every coordinate reaches Skia's scan converter as the same number, and
/// every coordinate is the same number because it is on a grid both scalers' outputs round to.
/// </para>
/// <para>
/// <b>What is deliberately not asserted:</b> how far <em>this</em> platform's scaler was off the
/// grid before the snap. It is 0 on FreeType and 1.9e-6 pt on DirectWrite for the fixture's seven
/// glyphs at 32 pt (RE-937; FS-07 OPEN-12), and either number is a fact about a native library,
/// not about this code. The bound below admits both, and a test that pinned one of them would red
/// on the other platform for no defect.
/// </para>
/// </remarks>
public sealed class GlyphOutlineTests
{
    private const double SizePt = 32.0;

    /// <summary>The grid at this size, from FS-07 §11: <c>2 × 2048 / 32</c> steps per point.</summary>
    private const double StepsPerPt = 128.0;

    /// <summary>Carlito's space, gid 2 — an advance with no contours (<c>CarlitoTables.Space</c>).</summary>
    private const ushort Space = 2;

    /// <summary>The seven gids of <c>PNG/text-placement</c>, in its README's order.</summary>
    private static readonly ushort[] Gids = [33, 59, 109, 55, 1140, 98, 111];

    [Fact]
    public void The_grid_is_two_steps_per_design_unit_at_the_runs_size()
    {
        // FS-07 §11: sizePt / (2 × unitsPerEm) is the grid, so its reciprocal is the steps per
        // point. Two per unit and not one, because TrueType's implied on-curve points sit halfway
        // between two off-curve ones — a one-step grid would move every one of them by half a unit
        // and call it a correction.
        Assert.Equal(StepsPerPt, GlyphOutline.GridStepsPerPt(CarlitoFaceSource.CarlitoUnitsPerEm, SizePt));
        Assert.Equal(200.0, GlyphOutline.GridStepsPerPt(1000, 10.0));
    }

    [Fact]
    public void Every_coordinate_of_the_fixtures_seven_glyphs_is_on_the_grid_after_the_snap()
    {
        // The property the cross-platform digest rests on, coordinate by coordinate: after the
        // snap, every value times the grid is a whole number — exactly, not nearly. On FreeType
        // this is also true before the snap; on DirectWrite it is not, and this is the assertion
        // that would have caught either scaler drifting further than the snap can correct.
        using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);

        int coordinates = 0;
        foreach (ushort gid in Gids)
        {
            using SKPath? outline = GlyphOutline.Snapped(font, gid, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out _);
            Assert.NotNull(outline);

            foreach ((SKPathVerb verb, SKPoint[] points) in Segments(outline))
            {
                foreach (SKPoint point in NewPoints(verb, points))
                {
                    foreach (float value in new[] { point.X, point.Y })
                    {
                        double steps = value * StepsPerPt;
                        Assert.True(
                            steps == Math.Round(steps),
                            FormattableString.Invariant(
                                $"gid {gid}: coordinate {value:R} pt is {steps:R} grid steps, not a whole number of them."));
                        coordinates++;
                    }
                }
            }
        }

        // Firing control: the seven glyphs are a few hundred coordinates, not an empty walk.
        Assert.InRange(coordinates, 500, 800);
    }

    [Fact]
    public void The_snap_moves_no_coordinate_of_the_vendored_face_further_than_the_scalers_own_rounding()
    {
        // MaxSnapPt is what separates a correction from a quantisation: a face whose outlines did
        // not lie on the half-unit grid would move a coordinate by up to a quarter unit —
        // 0.004 pt at 32 pt — and this would red. Carlito's do, on both scalers, and the bound sits
        // below FS-08 §6.1 rule 6's 1e-4 pt, so a move it admits is one the IR could not even
        // express.
        using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);

        double worst = 0.0;
        foreach (ushort gid in Gids)
        {
            using SKPath? outline = GlyphOutline.Snapped(font, gid, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out double worstSnapPt);
            Assert.NotNull(outline);
            worst = Math.Max(worst, worstSnapPt);
        }

        Assert.True(
            worst <= GlyphOutline.MaxSnapPt,
            FormattableString.Invariant(
                $"the snap moved a coordinate by {worst:E3} pt, past the {GlyphOutline.MaxSnapPt:E1} pt at which it stops being a correction of the scaler's rounding."));
        Assert.True(GlyphOutline.MaxSnapPt < 1e-4, "the bound must sit below the IR's own 1e-4 pt resolution (FS-08 §6.1 rule 6).");
    }

    [Fact]
    public void The_snapped_outline_carries_the_scalers_verbs_one_for_one()
    {
        // A copy, not a normalisation: the verb sequence out is the verb sequence in, so a
        // redundant closing line one scaler emits (FS-15 OPEN-10 (a)) is kept and a curve is never
        // flattened or raised. The pixels are where that is shown to be harmless; here it is shown
        // to be what happens.
        using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);

        foreach (ushort gid in Gids)
        {
            using SKPath? raw = font.GetGlyphPath(gid);
            Assert.NotNull(raw);

            using SKPath snapped = GlyphOutline.Snap(raw, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out _);

            Assert.Equal(Segments(raw).Select(static s => s.Verb), Segments(snapped).Select(static s => s.Verb));
            Assert.Equal(raw.FillType, snapped.FillType);
            Assert.Equal(raw.PointCount, snapped.PointCount);
        }
    }

    [Fact]
    public void A_coordinate_a_hair_off_the_grid_is_put_back_on_it_and_the_verbs_survive()
    {
        // The snap on a path built by hand, so the expected values are transcribed rather than
        // produced by the function under test: every coordinate is a multiple of 1/128 pt plus or
        // minus a few millionths, which is the shape of DirectWrite's error, and each one has to
        // come back as exactly the multiple.
        using SKPath raw = new() { FillType = SKPathFillType.EvenOdd };
        raw.MoveTo(1.0000010f, 2.0f);
        raw.LineTo(3.0078125f, 4.0f - 0.0000010f);
        raw.QuadTo(5.0f + 0.0000020f, 6.0f, 7.0f, 8.0078125f);
        raw.CubicTo(9.0f, 10.0f - 0.0000015f, 11.0f, 12.0f, 13.0f + 0.0000010f, 14.0f);
        raw.Close();

        using SKPath snapped = GlyphOutline.Snap(raw, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out double worstSnapPt);

        (SKPathVerb Verb, SKPoint[] Points)[] segments = [.. Segments(snapped)];

        Assert.Equal(
            [SKPathVerb.Move, SKPathVerb.Line, SKPathVerb.Quad, SKPathVerb.Cubic, SKPathVerb.Close],
            segments.Select(static s => s.Verb));

        Assert.Equal(new SKPoint(1.0f, 2.0f), segments[0].Points[0]);
        Assert.Equal(new SKPoint(3.0078125f, 4.0f), segments[1].Points[1]);
        Assert.Equal(new SKPoint(5.0f, 6.0f), segments[2].Points[1]);
        Assert.Equal(new SKPoint(7.0f, 8.0078125f), segments[2].Points[2]);
        Assert.Equal(new SKPoint(9.0f, 10.0f), segments[3].Points[1]);
        Assert.Equal(new SKPoint(11.0f, 12.0f), segments[3].Points[2]);
        Assert.Equal(new SKPoint(13.0f, 14.0f), segments[3].Points[3]);

        Assert.Equal(SKPathFillType.EvenOdd, snapped.FillType);
        Assert.InRange(worstSnapPt, 0.0000010, 0.0000030);
    }

    [Fact]
    public void A_coordinate_between_two_grid_points_is_moved_by_at_most_half_a_step()
    {
        // The bound FS-07 OPEN-12 states as the fallback for a face whose geometry is genuinely
        // off the grid: a quarter of a design unit, which is half a step. Measured on a coordinate
        // placed as far from the grid as one can be — and the statistic reports it, so a page of
        // such a face is not mistaken for scaler rounding by whoever reads the number.
        using SKPath raw = new();
        raw.MoveTo(0.0f, 0.0f);
        raw.LineTo(1.0f / 256.0f, 0.0f);

        using SKPath snapped = GlyphOutline.Snap(raw, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out double worstSnapPt);

        Assert.Equal(1.0 / 256.0, worstSnapPt, 12);
        Assert.True(worstSnapPt > GlyphOutline.MaxSnapPt, "half a step is well past the bound that separates correction from quantisation.");
    }

    [Fact]
    public void A_glyph_with_no_contours_has_no_outline()
    {
        // A space: an advance and nothing to draw. Null rather than an empty path, so the
        // rasteriser's loop has one shape of "skip" and a cache entry that costs nothing.
        using var data = SKData.CreateCopy(CarlitoFaceSource.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);

        using SKPath? outline = GlyphOutline.Snapped(font, Space, CarlitoFaceSource.CarlitoUnitsPerEm, SizePt, out double worstSnapPt);

        Assert.Null(outline);
        Assert.Equal(0.0, worstSnapPt);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-32.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_size_that_is_not_a_positive_finite_number_is_refused(double sizePt)
    {
        // FS-08 §3.1's sizePt is positive and finite and IrValidator holds documents to that; the
        // snap divides by it, so the guard is at this boundary too rather than a NaN grid quietly
        // putting every coordinate at NaN.
        using SKPath raw = new();
        raw.MoveTo(1.0f, 1.0f);

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => GlyphOutline.Snap(raw, CarlitoFaceSource.CarlitoUnitsPerEm, sizePt, out _));

        Assert.Equal("sizePt", failure.ParamName);
    }

    [Fact]
    public void An_em_of_zero_units_is_refused()
    {
        using SKPath raw = new();
        raw.MoveTo(1.0f, 1.0f);

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => GlyphOutline.Snap(raw, 0, SizePt, out _));

        Assert.Equal("unitsPerEm", failure.ParamName);
    }

    /// <summary>Walks a path's verbs, with the points Skia hands over for each.</summary>
    /// <param name="path">The path.</param>
    /// <returns>One entry per verb, in order, up to but excluding <see cref="SKPathVerb.Done"/>.</returns>
    private static IEnumerable<(SKPathVerb Verb, SKPoint[] Points)> Segments(SKPath path)
    {
        using SKPath.RawIterator segments = path.CreateRawIterator();
        while (true)
        {
            var points = new SKPoint[4];
            SKPathVerb verb = segments.Next(points);
            if (verb == SKPathVerb.Done)
            {
                yield break;
            }

            yield return (verb, points);
        }
    }

    /// <summary>The points a verb introduces — every point but the one it starts from.</summary>
    /// <param name="verb">The verb.</param>
    /// <param name="points">The points Skia handed over for it.</param>
    /// <returns>The new points, none for a close.</returns>
    private static IEnumerable<SKPoint> NewPoints(SKPathVerb verb, SKPoint[] points) => verb switch
    {
        SKPathVerb.Move => points.Take(1),
        SKPathVerb.Line => points.Skip(1).Take(1),
        SKPathVerb.Quad or SKPathVerb.Conic => points.Skip(1).Take(2),
        SKPathVerb.Cubic => points.Skip(1).Take(3),
        _ => [],
    };
}
