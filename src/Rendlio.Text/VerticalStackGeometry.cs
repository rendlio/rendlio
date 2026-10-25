namespace Rendlio.Text;

/// <summary>
/// FS-06 §9's three placements, each written as the FS writes it: the pitch between stacked
/// clusters, the baseline of cluster <c>k</c>, and where a cluster sits across the stack axis.
/// </summary>
/// <remarks>
/// <para>
/// Beside <see cref="VertAlignGeometry"/> and for the same reason: §7's factors and §9's formulas
/// are the arithmetic of a section, kept in one place so that a change to a section is a change to
/// one file. Nothing here shapes, resolves or reports; <see cref="TextShaper"/> does all three and
/// asks this for the numbers.
/// </para>
/// <para>
/// <b>Nothing here is provisional.</b> Unlike §7's three factors, which OPEN-4's oracle rig has yet
/// to measure, §9 states its geometry outright — <c>lineHeightPt(sizePt)</c> for the pitch, the
/// shaped advance for the centring, <c>stackTop + Ascent × sizePt + k × pitch</c> for the baseline
/// — and every term of it is either the caller's input or FS-06 §5's own function. So there is no
/// constant here to tune and no open row to point at.
/// </para>
/// </remarks>
internal static class VerticalStackGeometry
{
    /// <summary>
    /// FS-06 §9's vertical pitch — one <c>lineHeightPt(sizePt)</c> per cluster.
    /// </summary>
    /// <remarks>
    /// The §5 function itself rather than a second spelling of <c>(Ascent + Descent + LineGap) ×
    /// sizePt</c>: §5 says the sum is written once and FS-03 §3.2 and §5's own row-height derivation
    /// already read it there, so a stack whose pitch drifted from a wrapped cell's line height would
    /// be two answers to one question. <see cref="FontMetrics.LineHeightPt"/> is also where the size
    /// is checked, which is why this method has no guard of its own.
    /// </remarks>
    /// <param name="metrics">The stack font's FS-06 §5 metrics.</param>
    /// <param name="sizePt">The size the run asks for.</param>
    /// <returns>The distance from one cluster's baseline to the next, in points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sizePt"/> is not a finite number greater than zero.
    /// </exception>
    internal static double PitchPt(FontMetrics metrics, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return metrics.LineHeightPt(sizePt);
    }

    /// <summary>
    /// FS-06 §9's baseline for the top cluster — the <c>stackTop + Ascent × sizePt</c> of its
    /// formula, with <c>k = 0</c>.
    /// </summary>
    /// <remarks>
    /// <paramref name="stackTopPt"/> is a caller input, not something this module derives: FS-06 §9
    /// names it and FS-03 owns the cell rect it comes out of, the same division of labour §6 closes
    /// with ("FS-06's contract is to shape horizontally and hand back glyphs + metrics"). The sum
    /// grows downwards because the IR's y does (FS-00 §6), so a stack's first baseline is one ascent
    /// <em>below</em> its top edge.
    /// </remarks>
    /// <param name="stackTopPt">The stack's top edge, in the caller's own coordinates.</param>
    /// <param name="metrics">The stack font's FS-06 §5 metrics.</param>
    /// <param name="sizePt">The size the run asks for.</param>
    /// <returns>The baseline of cluster 0, in the caller's own coordinates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    internal static double FirstBaselinePt(double stackTopPt, FontMetrics metrics, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return stackTopPt + (metrics.Ascent * sizePt);
    }

    /// <summary>
    /// FS-06 §9's baseline for cluster <c>k</c>: <c>stackTop + Ascent × sizePt + k × pitch</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The multiplication is deliberate, and an accumulation would not be the same numbers.</b>
    /// The FS writes <c>k × pitch</c>, so every baseline is one multiply and one add away from the
    /// first — where a loop that carried <c>previous + pitch</c> forward would sum the pitch <c>k</c>
    /// times and, binary64 addition not being associative, land somewhere else the further down the
    /// stack it went. The two agree at <c>k = 0</c> and <c>k = 1</c> and part company after, which is
    /// the shape of drift a two-cluster fixture would never see.
    /// </para>
    /// <para>
    /// The <paramref name="firstBaselinePt"/> parameter is <see cref="FirstBaselinePt"/>'s result
    /// rather than <c>stackTop</c> and the metrics again, because the FS's expression associates to
    /// the left — <c>(stackTop + Ascent × sizePt) + k × pitch</c> — so the first two terms really are
    /// summed once for the whole stack and re-adding them per cluster would be a third arithmetic.
    /// </para>
    /// </remarks>
    /// <param name="firstBaselinePt">What <see cref="FirstBaselinePt"/> returned for this stack.</param>
    /// <param name="clusterIndex">The cluster's position, <c>k</c>, counting from 0 at the top.</param>
    /// <param name="pitchPt">What <see cref="PitchPt"/> returned for this stack.</param>
    /// <returns>The cluster's baseline, in the caller's own coordinates.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="clusterIndex"/> is negative.</exception>
    internal static double BaselinePt(double firstBaselinePt, int clusterIndex, double pitchPt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(clusterIndex);
        return firstBaselinePt + (clusterIndex * pitchPt);
    }

    /// <summary>
    /// FS-06 §9's centring: "each cluster is horizontally centred on the stack axis using its shaped
    /// advance width".
    /// </summary>
    /// <remarks>
    /// The <em>shaped</em> advance, which is the sum of the cluster's own glyph advances after §6.5
    /// shaped it — not a design-unit width and not the em. A cluster narrower than its neighbours
    /// therefore starts further right, which is the whole content of the rule: what the stack lines
    /// up is the middle of each cluster, not its left edge.
    /// </remarks>
    /// <param name="axisXPt">The stack axis, a caller input (FS-06 §9, FS-03's cell geometry).</param>
    /// <param name="advancePt">The cluster's shaped advance width in points; never negative.</param>
    /// <returns>The x of the cluster's first glyph, in the caller's own coordinates.</returns>
    internal static double OriginXPt(double axisXPt, double advancePt) => axisXPt - (advancePt / 2.0);
}
