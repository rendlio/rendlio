namespace Rendlio.Layout;

/// <summary>
/// One line of a turned text, placed: the turn by its angle and the point its baseline begins at (FS-03 §8.6).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Map"/> takes a point of the line as it would stand upright, from the beginning of its baseline, <c>+x</c>
/// right and <c>+y</c> down, and returns it in cell-local sheet space, the frame <see cref="CellContentLayout"/> emits in.
/// </para>
/// <para>
/// <b>The sign.</b> The angle of §8.6 is <em>counter-clockwise</em>-positive: <c>@textRotation</c> 1 to 90 is the angle
/// itself and 91 to 180 is <c>−(v − 90)</c>. FS-00 §6's own convention is the opposite one, because the page has
/// <c>+y</c> down, where a rotation matrix written the ordinary way turns clockwise. So the matrix is
/// <code>
/// x′ = x·cos θ + y·sin θ
/// y′ = y·cos θ − x·sin θ
/// </code>
/// and at 45 degrees the end of a line goes to the right and <em>up</em>.
/// </para>
/// <para>
/// <c>cos</c> and <c>sin</c> come from <see cref="DegreeTrig"/> and never from <see cref="Math.Sin(double)"/>: that type's
/// remarks give the reason.
/// </para>
/// </remarks>
/// <param name="CosTheta"><c>cos θ</c> for the signed angle (<see cref="DegreeTrig"/>).</param>
/// <param name="SinTheta"><c>sin θ</c> for the same angle.</param>
/// <param name="TranslateXPt">Where the line begins, in points.</param>
/// <param name="TranslateYPt">The same, down the page.</param>
internal readonly record struct RotatedPlacement(
    double CosTheta,
    double SinTheta,
    double TranslateXPt,
    double TranslateYPt)
{
    /// <summary>Puts one point of the upright line into cell-local sheet space.</summary>
    /// <param name="xPt">Its <c>x</c> along the line, from its beginning, in points.</param>
    /// <param name="yPt">Its <c>y</c> across it, in points — <c>+y</c> down.</param>
    /// <returns>The point in cell-local sheet space.</returns>
    internal (double XPt, double YPt) Map(double xPt, double yPt) => (
        (xPt * CosTheta) + (yPt * SinTheta) + TranslateXPt,
        (yPt * CosTheta) - (xPt * SinTheta) + TranslateYPt);
}
