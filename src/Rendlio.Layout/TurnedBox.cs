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
/// </remarks>
internal static class TurnedBox
{
    private const double HalfTurn = 10_800_000.0;
    private const double From = 2_700_000.0;
    private const double Before = 8_100_000.0;

    /// <summary>Whether a frame turned this far is kept by its quarter-turned box.</summary>
    /// <param name="rotation"><c>@rot</c>, in 60000ths of a degree; any sign, any number of turns.</param>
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

    /// <summary>The unturned box of a frame whose anchor covers <paramref name="anchored"/>.</summary>
    /// <param name="anchored">FS-03 §14's <c>frameRect</c>.</param>
    /// <param name="rotation">The frame's own <c>@rot</c>.</param>
    /// <returns>The box the frame's turn acts on.</returns>
    internal static IrRect Unturned(IrRect anchored, double rotation) =>
        LiesAcross(rotation) ? Exchanged(anchored) : anchored;
}
