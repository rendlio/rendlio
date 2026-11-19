using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One rotated text block, placed: the rotation FS-03 §8.6 step 3 builds together with the
/// translation that puts it where §8.2/§8.3 anchored its box.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Map"/> takes a point of the <em>unrotated</em> block — the frame §8.6 step 1 lays the
/// lines out in, origin at the block's top-left corner, <c>+x</c> right and <c>+y</c> down — and
/// returns it in cell-local sheet space, the frame <see cref="CellContentLayout"/> emits in. It is
/// the whole of the transform: a caller has no matrix to compose and no origin to remember.
/// </para>
/// <para>
/// The four numbers are what the transform reduces to once §8.6 step 3's two halves are multiplied
/// out, so nothing here re-derives an angle or a bounding box.
/// </para>
/// </remarks>
/// <param name="CosTheta"><c>cos θ</c> for the block's signed angle (<see cref="DegreeTrig"/>).</param>
/// <param name="SinTheta"><c>sin θ</c> for the same angle.</param>
/// <param name="TranslateXPt">Where the transformed block's leftmost extreme lands, in points.</param>
/// <param name="TranslateYPt">Where its topmost extreme lands, in points.</param>
internal readonly record struct RotatedPlacement(
    double CosTheta,
    double SinTheta,
    double TranslateXPt,
    double TranslateYPt)
{
    /// <summary>Puts one point of the unrotated block into cell-local sheet space.</summary>
    /// <param name="xPt">Its <c>x</c> in the block's own frame, in points.</param>
    /// <param name="yPt">Its <c>y</c> in the block's own frame, in points — <c>+y</c> down.</param>
    /// <returns>The point in cell-local sheet space.</returns>
    internal (double XPt, double YPt) Map(double xPt, double yPt) => (
        (xPt * CosTheta) + (yPt * SinTheta) + TranslateXPt,
        (yPt * CosTheta) - (xPt * SinTheta) + TranslateYPt);
}

/// <summary>
/// FS-03 §8.6 steps 2 and 3 as arithmetic: the bounding box a block of text takes once it is
/// rotated, and where the rotation puts the block's own corners inside that box.
/// </summary>
/// <remarks>
/// <para>
/// <b>The sign, which is the one thing in §8.6 worth reading twice.</b> The section's <c>θ</c> is
/// <em>counter-clockwise</em>-positive: <c>@textRotation</c> 1–90 is <c>θ = +v</c> and 91–180 is
/// <c>θ = −(v − 90)</c>. FS-00 §6's own angle convention is the opposite one — degrees,
/// <em>clockwise</em>-positive — because the page frame has <c>+y</c> down, where a rotation matrix
/// written the ordinary way turns clockwise. That is why step 3 says "rotate by <c>−θ</c>": <c>−θ</c>
/// is θ's spelling in FS-00 §6's convention, not a second rotation. Multiplied out, the matrix this
/// leaves is
/// <code>
/// x′ = x·cos θ + y·sin θ
/// y′ = y·cos θ − x·sin θ
/// </code>
/// and the check that it is the right one is a corner: at <c>θ = +45</c> the block's top-right
/// corner <c>(wB, 0)</c> goes to <c>(wB·cos θ, −wB·sin θ)</c> — to the right and, since <c>+y</c> is
/// down, <em>upwards</em>, which is the counter-clockwise turn §8.6's table names for 1–90.
/// </para>
/// <para>
/// <b>The angle is not derived here.</b> <see cref="CellAlignment.AngleDegrees"/> is FS-01's own
/// mapping of the attribute onto that signed angle and this consumes it, so the two halves of
/// <c>@textRotation</c>'s range are read off the model exactly once.
/// </para>
/// <para>
/// <b>Whole degrees, from a table.</b> <c>cos</c> and <c>sin</c> come from <see cref="DegreeTrig"/>
/// and never from <see cref="Math.Sin(double)"/> — that type's remarks give the reason and the
/// measurement.
/// </para>
/// <para>
/// Pure: a function of its arguments, no state, no culture, no clock (FS-03 §1, FS-00 §3 R4).
/// </para>
/// </remarks>
/// <param name="WidthPt">§8.6 step 2's <c>w′ = wB·|cos θ| + hB·|sin θ|</c>.</param>
/// <param name="HeightPt">§8.6 step 2's <c>h′ = wB·|sin θ| + hB·|cos θ|</c> — §3.2 step 3's need.</param>
/// <param name="MinXPt">
/// The least <c>x</c> the rotation puts a corner of the block at, measured from the block origin.
/// Zero or negative; it is what step 3's "translate so the transformed corner extrema coincide with
/// the anchored box" subtracts.
/// </param>
/// <param name="MinYPt">The least <c>y</c>, on the same terms.</param>
/// <param name="CosTheta"><c>cos θ</c>, never negative over §8.6's <c>[−90, 90]</c>.</param>
/// <param name="SinTheta"><c>sin θ</c> — positive for a counter-clockwise rotation.</param>
internal readonly record struct RotatedBlock(
    double WidthPt,
    double HeightPt,
    double MinXPt,
    double MinYPt,
    double CosTheta,
    double SinTheta)
{
    /// <summary>§8.6 steps 2 and 3 for a block of a given unrotated size at a given angle.</summary>
    /// <param name="blockWidthPt">Step 1's <c>wB</c> — the widest laid-out line's advance, in points.</param>
    /// <param name="blockHeightPt">Step 1's <c>hB = lines × lineHeight</c>, in points.</param>
    /// <param name="thetaDegrees">
    /// The signed angle of <see cref="CellAlignment.AngleDegrees"/>, in <c>[−90, 90]</c>.
    /// </param>
    /// <returns>The rotated box and the corner extrema inside it.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A block side is not a finite, non-negative length, or the angle is outside <c>[−90, 90]</c>.
    /// </exception>
    /// <remarks>
    /// <b><c>w′</c> and <c>h′</c> are step 2's formulas and the extrema are step 3's walk</b>, rather
    /// than one derived from the other, because the FS states them as two things. That they agree —
    /// that the corners really do span <c>w′</c> by <c>h′</c> — is then a claim about this section
    /// that a test can make, and <c>RotatedBlockTests</c> makes it at every angle in the domain.
    /// </remarks>
    internal static RotatedBlock Of(double blockWidthPt, double blockHeightPt, int thetaDegrees)
    {
        Side(blockWidthPt, nameof(blockWidthPt));
        Side(blockHeightPt, nameof(blockHeightPt));

        double cos = DegreeTrig.Cos(thetaDegrees);
        double sin = DegreeTrig.Sin(thetaDegrees);

        // Step 3, over the four corners of [0,0]–[wB,hB]. The block origin maps to itself, so the
        // extrema are taken against zero and the other three images are what the matrix gives.
        double cornerX = blockWidthPt * cos;
        double cornerY = -blockWidthPt * sin;
        double sideX = blockHeightPt * sin;
        double sideY = blockHeightPt * cos;

        double minX = Math.Min(Math.Min(0.0, cornerX), Math.Min(sideX, cornerX + sideX));
        double minY = Math.Min(Math.Min(0.0, cornerY), Math.Min(sideY, cornerY + sideY));

        return new RotatedBlock(
            // Step 2, verbatim.
            (blockWidthPt * Math.Abs(cos)) + (blockHeightPt * Math.Abs(sin)),
            (blockWidthPt * Math.Abs(sin)) + (blockHeightPt * Math.Abs(cos)),
            minX,
            minY,
            cos,
            sin);
    }

    /// <summary>
    /// §3.2 step 3's "for rotated text the rotated bounding-box height <c>h′</c> from §8.6" — the
    /// auto-row-height seam, as a function of nothing but the block and the angle.
    /// </summary>
    /// <param name="blockWidthPt">Step 1's <c>wB</c>, in points.</param>
    /// <param name="blockHeightPt">Step 1's <c>hB</c>, in points.</param>
    /// <param name="thetaDegrees">The signed angle, in <c>[−90, 90]</c>.</param>
    /// <returns><c>h′</c>, in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A block side is not a finite, non-negative length, or the angle is outside <c>[−90, 90]</c>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// Named and separate because §3.2 runs <b>before</b> §8.6 does: row heights are settled while
    /// the grid is built (<see cref="SheetGridBuilder"/>) and the cell content pass runs per page,
    /// after pagination. So the auto-height side cannot read <see cref="CellContent.RotatedHeightPt"/>
    /// — it has no <see cref="CellContent"/> yet — and it must not re-derive step 2 either, or the
    /// height a row grows to and the box a cell is drawn in would be two arithmetics free to
    /// disagree. This is the one expression, and <see cref="CellContent.RotatedHeightPt"/> is what
    /// the page pass got out of it.
    /// </para>
    /// <para>
    /// Step 4's padding and its round-up to a whole 96-dpi pixel are deliberately <em>not</em> here:
    /// they are the same for a rotated cell as for a wrapped one, so they belong to §3.2's own
    /// arithmetic rather than to §8.6's.
    /// </para>
    /// </remarks>
    internal static double ContentHeightPt(double blockWidthPt, double blockHeightPt, int thetaDegrees) =>
        Of(blockWidthPt, blockHeightPt, thetaDegrees).HeightPt;

    /// <summary>
    /// §8.6 step 3's second half: the block placed so that its rotated extent starts at the box
    /// §8.2/§8.3 anchored.
    /// </summary>
    /// <param name="leftPt">The anchored box's left edge in cell-local sheet space, in points.</param>
    /// <param name="topPt">Its top edge, in points.</param>
    /// <returns>The placement — a transform from block-local points to cell-local ones.</returns>
    internal RotatedPlacement AnchoredAt(double leftPt, double topPt) =>
        new(CosTheta, SinTheta, leftPt - MinXPt, topPt - MinYPt);

    /// <summary>Guards one of FS-00 §6's lengths, admitting zero — a block of empty lines has no width.</summary>
    private static void Side(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(name, value, "Expected a finite, non-negative length in points.");
        }
    }
}
