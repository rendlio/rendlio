namespace Rendlio.Ir.Tests;

/// <summary>
/// FS-07 §4's <c>GlyphPlacement.Resolve</c>: <c>xAbs_k = x + Σ_{i&lt;k} adv_i + dx_k</c>,
/// <c>yAbs_k = y + dy_k</c>.
/// </summary>
/// <remarks>
/// <para>
/// The expected positions below are worked from the formula by hand, or transcribed from
/// <c>spec/fixtures/PNG/text-placement/README.md</c>'s table — never computed with the arithmetic
/// under test. A test that re-derived them would agree with any implementation of the four terms,
/// including the two wrong ones §4 is written to exclude.
/// </para>
/// <para>
/// <b>Where the wrong implementations are.</b> Two readings produce a plausible line of text and
/// differ from §4 on every run that has an offset or more than one advance: applying glyph
/// <em>k</em>'s own advance <em>before</em> it rather than after, and letting <c>dx</c> or
/// <c>dy</c> move the pen rather than the glyph. Each has a case of its own here, and each is
/// stated as a difference from a control rather than as an absolute — so a case cannot pass by
/// being wrong in the same way twice.
/// </para>
/// </remarks>
public sealed class GlyphPlacementTests
{
    /// <summary>The fixture whose README tabulates the run this suite is measured against.</summary>
    private const string TextPlacementInput = "PNG/text-placement/input.ir.json";

    [Fact]
    public void A_glyphs_own_advance_is_applied_after_it_and_never_before()
    {
        // Three glyphs with different advances, no offsets, origin at 100. §4's Σ stops one short
        // of k, so glyph 0 sits on the origin itself. An implementation that advanced first would
        // put it at 110 and every later glyph one advance along too — a run that still reads as a
        // word, which is why the first glyph is the one that separates the two.
        IrTextOp run = Run(100.0, 200.0, new IrGlyph(1, 10.0, 0.0, 0.0), new IrGlyph(2, 20.0, 0.0, 0.0), new IrGlyph(3, 40.0, 0.0, 0.0));

        GlyphOrigin[] positions = GlyphPlacement.Resolve(run);

        Assert.Equal(
            [
                new GlyphOrigin(100.0, 200.0),
                new GlyphOrigin(110.0, 200.0),
                new GlyphOrigin(130.0, 200.0),
            ],
            positions);
    }

    [Fact]
    public void A_single_glyph_sits_on_the_runs_own_origin()
    {
        // The degenerate case of the rule above: with one glyph the running sum is empty, so its
        // advance — the largest number on the op — must not reach the answer at all.
        IrTextOp run = Run(37.5, 82.25, new IrGlyph(9, 1000.0, 0.0, 0.0));

        Assert.Equal([new GlyphOrigin(37.5, 82.25)], GlyphPlacement.Resolve(run));
    }

    [Fact]
    public void An_offset_moves_its_own_glyph_and_leaves_the_pen_where_it_was()
    {
        // The second wrong reading. The middle glyph carries dx 5 and dy -7; every glyph after it
        // must be exactly where the control puts it, because §4 adds dx_k to glyph k's position
        // and the pen sees only advances.
        IrGlyph[] flat = [new IrGlyph(1, 10.0, 0.0, 0.0), new IrGlyph(2, 10.0, 0.0, 0.0), new IrGlyph(3, 10.0, 0.0, 0.0)];
        IrGlyph[] offset = [flat[0], new IrGlyph(2, 10.0, 5.0, -7.0), flat[2]];

        GlyphOrigin[] control = GlyphPlacement.Resolve(Run(0.0, 0.0, flat));
        GlyphOrigin[] displaced = GlyphPlacement.Resolve(Run(0.0, 0.0, offset));

        // Glyph 1 moved by exactly its own offset...
        Assert.Equal(new GlyphOrigin(control[1].XPt + 5.0, control[1].YPt - 7.0), displaced[1]);

        // ...and nothing else moved at all.
        Assert.Equal(control[0], displaced[0]);
        Assert.Equal(control[2], displaced[2]);
    }

    [Fact]
    public void The_baseline_moves_only_with_dy_and_never_with_an_advance()
    {
        // FS-08 §3.1's advance is "along +x", so a run's y is its origin's y plus this glyph's dy
        // and nothing else. An implementation that accumulated dy — the same slip as the x one,
        // one axis over — turns the fixture's arch into a monotonic descent, which is exactly what
        // it would look like on a page.
        IrTextOp run = Run(
            0.0,
            50.0,
            new IrGlyph(1, 10.0, 0.0, -3.0),
            new IrGlyph(2, 10.0, 0.0, -6.0),
            new IrGlyph(3, 10.0, 0.0, -3.0),
            new IrGlyph(4, 10.0, 0.0, 0.0));

        double[] baselines = Ys(GlyphPlacement.Resolve(run));

        Assert.Equal([47.0, 44.0, 47.0, 50.0], baselines);
    }

    [Fact]
    public void The_direction_is_not_read_because_the_glyphs_are_already_in_visual_order()
    {
        // FS-08 §3.1: the IR carries shaped glyphs in visual order, so an `rtl` run is already laid
        // out. Asserted as a case rather than as a comment — this is the one property of the op
        // that a placement function could plausibly be "improved" into reading.
        IrGlyph[] glyphs = [new IrGlyph(1, 11.0, 2.0, -1.0), new IrGlyph(2, 12.0, 0.0, 3.0), new IrGlyph(3, 13.0, -4.0, 0.0)];

        GlyphOrigin[] ltr = GlyphPlacement.Resolve(Run(20.0, 30.0, glyphs) with { Dir = IrTextDirection.Ltr });
        GlyphOrigin[] rtl = GlyphPlacement.Resolve(Run(20.0, 30.0, glyphs) with { Dir = IrTextDirection.Rtl });

        Assert.Equal(ltr, rtl);

        // And the answer is the left-to-right one rather than the two agreeing on a mirror image:
        // the pen still walks +x, so glyph 0 is leftmost.
        Assert.Equal(new GlyphOrigin(22.0, 29.0), ltr[0]);
        Assert.True(ltr[0].XPt < ltr[2].XPt);
    }

    [Fact]
    public void The_fixtures_run_resolves_to_the_positions_its_README_tabulates()
    {
        // spec/fixtures/PNG/text-placement/README.md, "The run" — transcribed, not recomputed. Both
        // of the fixture's runs, since the second is the same glyphs 54 pt lower under `rtl`.
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(TextPlacementInput));
        IrTextOp[] runs = [.. document.Pages[0].Ops.OfType<IrTextOp>()];

        Assert.Equal(2, runs.Length);

        double[] expectedX = [24.0, 39.375, 57.2969, 76.6094, 90.9219, 98.2657, 105.6095];
        double[] expectedY = [54.0, 51.0, 48.0, 46.0, 48.0, 51.0, 54.0];
        double[] expectedSecondY = [108.0, 105.0, 102.0, 100.0, 102.0, 105.0, 108.0];

        GlyphOrigin[] first = GlyphPlacement.Resolve(runs[0]);
        Assert.Equal(expectedX, Xs(first));
        Assert.Equal(expectedY, Ys(first));

        // The second run is the rtl control: the same glyphs at the same x, 54 pt lower.
        GlyphOrigin[] second = GlyphPlacement.Resolve(runs[1]);
        Assert.Equal(expectedX, Xs(second));
        Assert.Equal(expectedSecondY, Ys(second));
    }

    [Fact]
    public void A_run_with_no_glyphs_resolves_to_no_positions()
    {
        // IrValidator admits it — it ties `unicode` only to a run that has glyphs — so it is a
        // document an emitter meets, and the answer is an empty array rather than a throw.
        Assert.Empty(GlyphPlacement.Resolve(Run(10.0, 20.0)));
    }

    [Fact]
    public void The_span_overload_writes_the_positions_the_array_one_returns()
    {
        // Two spellings of one rule. They are separate code paths only in how the buffer arrives,
        // and this is what keeps them from becoming separate answers.
        IrTextOp run = Run(5.0, 6.0, new IrGlyph(1, 7.0, 0.5, -0.5), new IrGlyph(2, 8.0, 0.0, 1.5));

        Span<GlyphOrigin> destination = stackalloc GlyphOrigin[4];
        GlyphPlacement.Resolve(run, destination);

        Assert.Equal(GlyphPlacement.Resolve(run), destination[..2].ToArray());

        // A longer buffer is left alone past the run's own length.
        Assert.Equal(default, destination[2]);
        Assert.Equal(default, destination[3]);
    }

    [Fact]
    public void The_span_overload_refuses_a_buffer_too_short_for_the_run()
    {
        // Writing what fits would be a line of text silently missing its tail — the deviation
        // FS-00 §10 forbids, and the one an emitter has no way to notice.
        IrTextOp run = Run(0.0, 0.0, new IrGlyph(1, 1.0, 0.0, 0.0), new IrGlyph(2, 1.0, 0.0, 0.0), new IrGlyph(3, 1.0, 0.0, 0.0));

        ArgumentException failure = Assert.Throws<ArgumentException>(
            () => ResolveInto(run, 2));

        Assert.Equal("destination", failure.ParamName);
        Assert.Contains("3 glyph(s)", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_run_is_refused_by_both_overloads()
    {
        Assert.Throws<ArgumentNullException>(() => GlyphPlacement.Resolve(null!));
        Assert.Throws<ArgumentNullException>(() => ResolveInto(null!, 4));
    }

    /// <summary>The x column of a resolved run.</summary>
    /// <param name="positions">The resolved positions.</param>
    /// <returns>Their <see cref="GlyphOrigin.XPt"/>, in order.</returns>
    private static double[] Xs(GlyphOrigin[] positions) =>
        [.. positions.Select(static position => position.XPt)];

    /// <summary>The y column of a resolved run.</summary>
    /// <param name="positions">The resolved positions.</param>
    /// <returns>Their <see cref="GlyphOrigin.YPt"/>, in order.</returns>
    private static double[] Ys(GlyphOrigin[] positions) =>
        [.. positions.Select(static position => position.YPt)];

    /// <summary>Resolves into a buffer of a given length, so a short one can be asked for by value.</summary>
    /// <param name="run">The run.</param>
    /// <param name="length">The buffer length.</param>
    /// <remarks>
    /// A separate method because <see cref="Span{T}"/> cannot cross a lambda boundary, which is
    /// what <c>Assert.Throws</c> takes.
    /// </remarks>
    private static void ResolveInto(IrTextOp run, int length) =>
        GlyphPlacement.Resolve(run, new GlyphOrigin[length]);

    /// <summary>A run at a given origin, carrying the glyphs and nothing else of interest.</summary>
    /// <param name="xPt">Pen origin x.</param>
    /// <param name="yBaselinePt">Pen origin y, on the baseline.</param>
    /// <param name="glyphs">The glyphs, in visual order.</param>
    /// <returns>The op.</returns>
    private static IrTextOp Run(double xPt, double yBaselinePt, params IrGlyph[] glyphs) => new(
        FontId: 0,
        SizePt: 11.0,
        Rgba: 0x000000FFu,
        XPt: xPt,
        YBaselinePt: yBaselinePt,
        Dir: IrTextDirection.Ltr,
        Unicode: glyphs.Length == 0 ? string.Empty : "x",
        Glyphs: glyphs);
}
