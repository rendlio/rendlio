using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Which way round Excel keeps the box of a turned frame: the one rule an anchor and a group's
/// child-space mapping share (FS-03 §14.1, FS-19 §9.1).
/// </summary>
/// <remarks>
/// <para>
/// <b>Measured, at every turn asked</b> (RE-1857): 30°, 45°, 60°, 90°, 120°, 135°, 180°, 225°, 270° and
/// 300°. From 45° up to but not including 135°, and from 225° up to but not including 315°, Excel sizes
/// a frame by the box a quarter turn would make of it: same centre, width and height exchanged. An
/// anchor's cells and a one-cell anchor's <c>xdr:ext</c> state that box, and a group stretches that
/// box when it stretches its members. The <c>a:ext</c> of the frame's own <c>a:xfrm</c> is the unturned
/// box always.
/// </para>
/// <para>
/// So a frame turned by 90° whose anchor spans 60 × 120 pt is a 120 × 60 pt picture standing on its
/// side, and reading the anchor as the unturned box would draw it twice as high as it is wide and
/// then turn it.
/// </para>
/// <para>
/// <b>A mirror turns the other way round</b>, and that shows where a band begins and ends (RE-1945, measured at
/// 45°, 135°, 225° and 315° under each mirror and under both): a frame mirrored once lies across from past 45° up
/// to and with 135°. <see cref="Turn"/> is the angle the rule is asked with.
/// </para>
/// </remarks>
internal static class TurnedBox
{
    private const double HalfTurn = 10_800_000.0;
    private const double From = 2_700_000.0;
    private const double Before = 8_100_000.0;

    /// <summary>The turn that says how a frame is kept: its <c>@rot</c>, or the opposite one when it is mirrored once.</summary>
    /// <param name="rotation"><c>@rot</c>.</param>
    /// <param name="flipHorizontal"><c>@flipH</c>.</param>
    /// <param name="flipVertical"><c>@flipV</c>.</param>
    /// <returns>The turn, in 60000ths of a degree.</returns>
    internal static double Turn(double rotation, bool flipHorizontal, bool flipVertical) =>
        flipHorizontal != flipVertical ? -rotation : rotation;

    /// <summary>Whether a frame turned this far is kept by its quarter-turned box.</summary>
    /// <param name="rotation">Its <see cref="Turn"/>, in 60000ths of a degree; any sign, any number of turns.</param>
    /// <returns><see langword="true"/> inside the two bands.</returns>
    internal static bool LiesAcross(double rotation)
    {
        double within = rotation % HalfTurn;
        if (within < 0.0)
        {
            within += HalfTurn;
        }

        return within is >= From and < Before;
    }

    /// <summary>The box with its width and height exchanged about the same centre — its own inverse.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The exchanged box.</returns>
    internal static IrRect Exchanged(IrRect box) => new(
        box.X + ((box.W - box.H) / 2.0),
        box.Y + ((box.H - box.W) / 2.0),
        box.H,
        box.W);

    /// <summary>
    /// The unturned box of a group's member on the sheet: its <c>a:off</c>/<c>a:ext</c> taken through
    /// the group's child space, which stretches the box the member is kept by.
    /// </summary>
    /// <param name="child">The member's unturned box, in child space.</param>
    /// <param name="rotation">The member's own <see cref="Turn"/>.</param>
    /// <param name="toGroup">FS-19 §9.1's mapping: a scale and a move, no turn.</param>
    /// <returns>The box the member's turn acts on.</returns>
    internal static IrRect ThroughGroup(IrRect child, double rotation, ShapeTransform toGroup)
    {
        IrRect kept = LiesAcross(rotation) ? Exchanged(child) : child;

        // Both corners, because a negative child extent mirrors the box and not the member.
        (double x, double y) = toGroup.Apply(kept.X, kept.Y);
        (double right, double bottom) = toGroup.Apply(kept.X + kept.W, kept.Y + kept.H);
        return Unturned(
            new IrRect(Math.Min(x, right), Math.Min(y, bottom), Math.Abs(right - x), Math.Abs(bottom - y)),
            rotation);
    }

    /// <summary>The rectangle on the sheet that a turned frame reaches, corner to corner.</summary>
    /// <param name="anchored">FS-03 §14's <c>frameRect</c>.</param>
    /// <param name="rotation">The frame's own <see cref="Turn"/>.</param>
    /// <returns>The bounds of its box after the turn; at a quarter turn the anchor's rectangle again.</returns>
    internal static IrRect Bounds(IrRect anchored, double rotation)
    {
        IrRect box = Unturned(anchored, rotation);
        double cos = Math.Abs(DegreeTrig.Cos(rotation));
        double sin = Math.Abs(DegreeTrig.Sin(rotation));
        double width = (box.W * cos) + (box.H * sin);
        double height = (box.W * sin) + (box.H * cos);

        return rotation == 0.0
            ? anchored
            : new IrRect(box.X + ((box.W - width) / 2.0), box.Y + ((box.H - height) / 2.0), width, height);
    }

    /// <summary>The unturned box of a frame whose anchor covers <paramref name="anchored"/>.</summary>
    /// <param name="anchored">FS-03 §14's <c>frameRect</c>.</param>
    /// <param name="rotation">The frame's own <see cref="Turn"/>.</param>
    /// <returns>The box the frame's turn acts on.</returns>
    internal static IrRect Unturned(IrRect anchored, double rotation) =>
        LiesAcross(rotation) ? Exchanged(anchored) : anchored;
}
