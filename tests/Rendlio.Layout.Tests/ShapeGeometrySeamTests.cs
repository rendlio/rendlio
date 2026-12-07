using System.Collections.Immutable;
using Rendlio.Ir;
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The four parts of FS-19 §2/§3 as the one call RE-1162 phase 4a will make of them — outline,
/// frame transform, flattening, extent — plus the argument contracts each entry point claims.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each part is measured alone elsewhere, and the chain is where they can disagree.</b>
/// <see cref="ShapeOutlineTests"/> holds the outline in the shape's local box,
/// <see cref="ShapeTransformTests"/> holds the transform on points of its own choosing,
/// <see cref="BezierFlatteningTests"/> holds the polyline and the bounds on hand-built paths — and
/// none of the three sees the composition. A transform applied in the wrong space, a flattening run
/// before the placement instead of after it, or an extent measured off the local box would satisfy
/// every one of those suites and put the shape somewhere else on the page.
/// </para>
/// <para>
/// The expectation is written out as geometry rather than taken from a second call to the things
/// under test: a 100×50 frame at (10, 20) turned a quarter clockwise about its own centre maps
/// <c>(x, y)</c> to <c>(85 − y, x − 5)</c>, so the placed shape is 50 wide and 100 tall and hangs
/// five points above the frame's own top. That last part is the claim worth pinning — a rotated
/// frame's ink leaves its frame, and FS-19 §10.1's page-intersection test is stated on the ink.
/// </para>
/// </remarks>
public sealed class ShapeGeometrySeamTests
{
    /// <summary>The frame the chain places into, in points (FS-03 §14's <c>frameRect</c>).</summary>
    private static readonly IrRect Frame = new(10.0, 20.0, 100.0, 50.0);

    /// <summary>A quarter turn clockwise, in <c>ST_Angle</c>'s 60000ths of a degree.</summary>
    private const double QuarterTurn = 90.0 * 60_000.0;

    /// <summary>Where the chain puts a shape that fills its frame: 50 × 100 at (35, −5).</summary>
    private static readonly IrRect Placed = new(35.0, -5.0, 50.0, 100.0);

    [Fact]
    public void Rects_four_corners_come_out_of_the_whole_chain_where_the_frame_and_the_rotation_put_them()
    {
        ShapeOutline.TryBuildPreset(
            "rect",
            Frame.W,
            Frame.H,
            null,
            out ImmutableArray<ShapeSubpath> outline,
            out GeometryRefusal? refusal).ShouldBeTrue(refusal?.Detail);

        ImmutableArray<ShapeSubpath> placed = PathTransform.Apply(
            outline,
            EngineTransform.ForFrame(Frame, flipH: false, flipV: false, QuarterTurn));

        // Exactly, with no tolerance: 90° is a whole number of degrees, so DegreeTrig answers from
        // the table with cos = 0 and sin = 1 and every coefficient of the composed transform is an
        // exact binary64 value. A tolerance here would hide a table that had stopped being exact.
        placed
            .SelectMany(static subpath => subpath.Segments)
            .Where(static segment => segment.Cmd is 'M' or 'L')
            .Select(static segment => (segment.Args[0], segment.Args[1]))
            .OrderBy(static point => point.Item1)
            .ThenBy(static point => point.Item2)
            .ShouldBe([(35.0, -5.0), (35.0, 95.0), (85.0, -5.0), (85.0, 95.0)]);

        // And the extent the page pass reads, measured through the flattening rather than off the
        // control points.
        PathBounds.TryMeasure(placed, out IrRect bounds).ShouldBeTrue();
        bounds.ShouldBe(Placed);

        // A rotated frame's ink is outside its own frame, which is the half of this that a test on
        // an unrotated shape could not state.
        bounds.Y.ShouldBeLessThan(Frame.Y, "a quarter turn of a wide frame reaches above it");

        // Still something the emitter would take: FS-08 §3.1's grammar over the placed path, not
        // just over the local one.
        foreach (ShapeSubpath subpath in placed)
        {
            IrProbe.Validate(new IrFillPathOp([.. subpath.Segments], 0xFF000000u, ShapeOutline.FillRule))
                .Select(static error => error.ToString())
                .ShouldBeEmpty();
        }
    }

    [Fact]
    public void An_ellipses_extent_is_its_frame_after_the_chain_and_not_its_control_hull()
    {
        // The curved counterpart, and the one that separates a bounds taken from the flattened curve
        // from one taken from the control points: an arc's control legs stand a tenth of the radius
        // outside the curve, so a hulled extent would report about 110 × 55 here instead of the
        // frame. Same chain, same placement, and the arcs' own endpoints sit exactly on the four
        // cardinal points — so the answer is the rotated frame to within the flattening.
        ShapeOutline.TryBuildPreset(
            "ellipse",
            Frame.W,
            Frame.H,
            null,
            out ImmutableArray<ShapeSubpath> outline,
            out GeometryRefusal? refusal).ShouldBeTrue(refusal?.Detail);

        outline.SelectMany(static subpath => subpath.Segments).Count(static segment => segment.Cmd == 'C')
            .ShouldBe(4, "ellipse is four quarter-turn arcs, one cubic each");

        ImmutableArray<ShapeSubpath> placed = PathTransform.Apply(
            outline,
            EngineTransform.ForFrame(Frame, flipH: false, flipV: false, QuarterTurn));

        PathBounds.TryMeasure(placed, out IrRect bounds).ShouldBeTrue();

        bounds.X.ShouldBe(Placed.X, 1e-9);
        bounds.Y.ShouldBe(Placed.Y, 1e-9);
        bounds.W.ShouldBe(Placed.W, 1e-9);
        bounds.H.ShouldBe(Placed.H, 1e-9);
    }

    [Fact]
    public void Every_entry_point_that_claims_an_argument_contract_keeps_it()
    {
        // These are the doors RE-1162 phase 4a knocks on, and each one documents a throw it has
        // never been asked to perform. A contract nothing exercises is a contract that can be
        // deleted by an edit nobody notices — and the null that reaches one of these comes from a
        // model record whose own optionality is phase 2's, not this front's.
        PresetGeometryTable.TryGet("rect", out PresetGeometryDefinition? rect).ShouldBeTrue();
        GeometryGuideEvaluator.TryEvaluate(rect!, 100.0, 50.0, null, out GeometryGuideEvaluator? guides, out _)
            .ShouldBeTrue();

        Should.Throw<ArgumentNullException>(() => PresetGeometryTable.TryGet(null!, out _));
        Should.Throw<ArgumentNullException>(() => PresetGeometryTable.Asset.TryGet(null!, out _));
        Should.Throw<ArgumentNullException>(
            () => PresetGeometryAsset.Parse(PresetGeometryTable.ReadResource(), null!));

        Should.Throw<ArgumentNullException>(
            () => ShapeOutline.TryBuildPreset(null!, 100.0, 50.0, null, out _, out _));
        Should.Throw<ArgumentNullException>(
            () => ShapeOutline.TryBuild(null!, 100.0, 50.0, null, out _, out _));
        Should.Throw<ArgumentNullException>(
            () => ShapeOutline.TryTextRect(null!, 100.0, 50.0, null, out _, out _));

        Should.Throw<ArgumentNullException>(
            () => GeometryGuideEvaluator.TryEvaluate(null!, 100.0, 50.0, null, out _, out _));
        Should.Throw<ArgumentNullException>(() => GeometryGuideEvaluator.Arity(null!));
        Should.Throw<ArgumentNullException>(() => guides!.TryResolve(null!, "a probe", out _, out _));
        Should.Throw<ArgumentNullException>(() => guides!.TryGetValue(null!, out _));

        // The one out-of-range contract in the front: ST_LineEndWidth has three members, and a
        // fourth is a value no attribute can carry.
        Should.Throw<ArgumentOutOfRangeException>(() => ArrowheadGeometry.WidthMultiple((ArrowheadSize)99));
        Should.Throw<ArgumentOutOfRangeException>(() => ArrowheadGeometry.LengthMultiple((ArrowheadSize)99));
        Should.Throw<ArgumentOutOfRangeException>(() => GeometryPathCommand.Arity((GeometryCommand)99));
    }
}
