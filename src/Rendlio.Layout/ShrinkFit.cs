namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §8.7 settled for one shrink-to-fit cell: the size its text is drawn at, whether that
/// size is the provisional floor, and whether the widest line fits the box at it.
/// </summary>
/// <param name="SizePt">
/// The em size the cell's text is drawn at, in points — the natural size where step 1 was already
/// satisfied, otherwise step 2's search quantized by step 3 and never below
/// <see cref="LayoutConstants.ShrinkToFitFloorPt"/>.
/// </param>
/// <param name="FloorReached">
/// Whether <paramref name="SizePt"/> is the floor — half of step 4's condition. True also for a cell
/// whose <em>natural</em> size is already at or below the floor, where there is nothing to search.
/// </param>
/// <param name="Fits">
/// Whether the widest line's advance at <paramref name="SizePt"/> is within the available width, to
/// <see cref="LayoutConstants.Eps"/>. <see langword="false"/> with <paramref name="FloorReached"/>
/// is step 4 exactly: "render at floor, clip, W3011".
/// </param>
/// <param name="Shrunk">
/// Whether the search moved the size at all — <see langword="false"/> on step 1's early exit, which
/// is the cell that asked for shrink-to-fit and did not need it.
/// </param>
internal sealed record ShrinkFitResult(double SizePt, bool FloorReached, bool Fits, bool Shrunk);

/// <summary>
/// FS-03 §8.7 steps 1–4 — the shrink-to-fit size search, over a caller-supplied measurement of the
/// widest line at a stated size.
/// </summary>
/// <remarks>
/// <para>
/// <b>The steps, as §8.7 states them.</b> Step 1 shapes at the natural size and is done when the
/// widest line already fits. Step 2 binary-searches the scale <c>f ∈ [fMin, 1]</c> for
/// <see cref="Iterations"/> iterations, <em>reshaping</em> at <c>sizePt × f</c> on every probe
/// rather than scaling one measurement — which is why the measurement arrives as a delegate and not
/// as a number, and why <see cref="Search"/> cannot be given a width to divide. Step 3 quantizes the
/// result <em>down</em> to <see cref="LayoutConstants.ShrinkToFitQuantumFraction"/> of the cell's
/// own size and floors it at <see cref="LayoutConstants.ShrinkToFitFloorPt"/>. Step 4 is the one
/// report this section owes: the floor reached with the text still too wide.
/// </para>
/// <para>
/// <b>Neither constant is spelled here, and they are no longer in the same state</b> —
/// <see cref="LayoutConstants"/> holds both. OPEN-4's rig run of 2026-11-28 settled the
/// quantization as a whole percent of the cell's size and refuted the 0.25 pt it replaced; the
/// floor it refuted without measuring a replacement, so that half stays provisional with the row
/// narrowed to it (fixture <c>LAY/shrink-to-fit</c> remains its discovery vehicle). The floor is a
/// <em>size</em> and not a scale, so <c>fMin</c> is derived per cell as <c>floor / sizePt</c>: 1 pt
/// is the same 1 pt for an 8 pt cell and a 72 pt one, which is what §8.7 step 3's "final size ≥
/// 1 pt" says. The quantum is the other way round — a fraction, so it is the same 1 % for both.
/// </para>
/// <para>
/// <b>Every loop is bounded and the bound is a constant</b> (the hostile-input duty). One cell costs
/// at most <c>2 + </c><see cref="Iterations"/> measurements — step 1's, the search's twenty, and
/// step 3's re-measurement of the quantized size — whatever the text is: the search is over the
/// scale and not over the characters, so an unbreakable megastring costs exactly what a single
/// glyph costs. Nothing here is recursive and nothing iterates the input.
/// </para>
/// <para>
/// <b>What monotonicity is assumed, and where.</b> §8.7 mandates a binary search for "the largest f
/// that fits", which is well-defined only if fitting is monotone in <c>f</c> — a claim about the
/// predicate, not about the advances, and §8.7's own step 2 is careful to disclaim only the latter
/// ("advances are not assumed linear"). <see cref="Fits"/> is therefore measured rather than
/// inferred at the end: whatever the search converged on, the size that is returned has been asked
/// the question directly, so a face that broke the assumption is clipped honestly instead of
/// reported as fitting. The same premise, made once, is what lets
/// <see cref="AnyFittingSize"/> answer §8.1's "no shrink-that-fits" with a single probe.
/// </para>
/// <para>
/// Pure: a function of its arguments and its delegate, with no state, no culture and no clock
/// (FS-03 §1, FS-00 §3 R4). Determinism rests on the delegate being one too — it is
/// <c>TextShaper.Measure</c> over the cell's own runs.
/// </para>
/// </remarks>
internal static class ShrinkFit
{
    /// <summary>§8.7 step 2's iteration count — <b>20</b> probes of the scale, and the loop's bound.</summary>
    /// <remarks>
    /// FS-stated, not provisional: step 2 prints it. It fixes the precision of the search rather
    /// than its outcome — twenty halvings of [fMin, 1] leave an interval under a millionth of the
    /// natural size, far below step 3's 1 % quantum, so the quantized answer is the same as an
    /// exact search's for any size a workbook can state.
    /// </remarks>
    internal const int Iterations = 20;

    /// <summary>
    /// §8.7 steps 1–4 for one cell.
    /// </summary>
    /// <param name="sizePt">The cell font's natural size, in points; finite and above zero.</param>
    /// <param name="availableWidthPt">
    /// §8.7 step 1's <c>wIn − indent</c>. May be zero or negative for a cell narrower than its own
    /// insets, which no size fits — the floor and W3011 are the answer there, as they are for any
    /// other unfittable cell.
    /// </param>
    /// <param name="widestAt">
    /// The widest line's advance when the cell's text is reshaped at the size given. Called at most
    /// <c>2 + </c><see cref="Iterations"/> times.
    /// </param>
    /// <returns>The size to draw at, and what §8.10 and step 4 need to know about it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="widestAt"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not finite and above zero.</exception>
    internal static ShrinkFitResult Search(double sizePt, double availableWidthPt, Func<double, double> widestAt)
    {
        ArgumentNullException.ThrowIfNull(widestAt);
        if (!double.IsFinite(sizePt) || sizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt), sizePt, "A cell font's size is a finite number of points above zero.");
        }

        // Step 1: "Shape at natural size; if widest ≤ wIn − indent + EPS → done."
        if (Fits(widestAt(sizePt), availableWidthPt))
        {
            return new ShrinkFitResult(sizePt, FloorReached: false, Fits: true, Shrunk: false);
        }

        double floorPt = LayoutConstants.ShrinkToFitFloorPt;

        // A cell already at or below the floor has no range to search: [fMin, 1] is empty or a
        // point. It is drawn as it is and clipped, and the floor is "hit" in step 4's sense —
        // the size the text is refused at is the smallest this release will draw.
        if (sizePt <= floorPt)
        {
            return new ShrinkFitResult(sizePt, FloorReached: true, Fits: false, Shrunk: false);
        }

        // Step 2: binary-search f ∈ [fMin, 1] for the largest that fits, reshaping at each probe.
        // `low` is the best fitting scale found and starts at fMin without being tested — where even
        // the floor does not fit, no probe moves it and step 3 lands on the floor, which is what
        // step 4 then reports.
        double low = floorPt / sizePt;
        double high = 1.0;
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            double mid = (low + high) / 2.0;
            if (Fits(widestAt(sizePt * mid), availableWidthPt))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        // Step 3: "Quantize the final size down to whole percents of the cell's own size", never
        // below the floor. Down and not to-nearest because rounding up could undo the fit the search
        // just found. A fraction OF THE SIZE and not a length in points: measured on the rig for
        // OPEN-4, where a 72 pt base came out on exact whole percents and an absolute quarter-point
        // was refuted by two cells of an 11 pt sweep.
        double quantum = LayoutConstants.ShrinkToFitQuantumFraction * sizePt;
        double quantized = Math.Floor(sizePt * low / quantum) * quantum;
        bool floorReached = quantized <= floorPt;
        double finalPt = floorReached ? floorPt : quantized;

        // Step 4's other half: whether the size chosen actually carries the text. Measured, not
        // inferred — see the type's remarks on what the search assumes.
        return new ShrinkFitResult(
            finalPt,
            floorReached,
            Fits(widestAt(finalPt), availableWidthPt),
            Shrunk: true);
    }

    /// <summary>
    /// Whether <em>some</em> size in §8.7's range carries the text — FS-03 §8.1's "no
    /// shrink-that-fits" clause, asked before the display is resolved.
    /// </summary>
    /// <param name="sizePt">The cell font's natural size, in points.</param>
    /// <param name="availableWidthPt">§8.7 step 1's <c>wIn − indent</c>.</param>
    /// <param name="widestAt">The widest line's advance at a stated size.</param>
    /// <returns>Whether a shrink exists that fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="widestAt"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// One probe, at the floor, and no search: the smallest size §8.7 will draw is the one most
    /// likely to fit, so if it does not, nothing in [fMin, 1] does. That is the same monotonicity
    /// §8.7 step 2's binary search already rests on, made once rather than twenty times — see the
    /// type's remarks. A natural size at or below the floor is probed at itself, which is the only
    /// size such a cell has.
    /// </para>
    /// <para>
    /// It exists because §8.1's hash trigger reads "not wrapped, <b>no shrink-that-fits</b>", so
    /// whether a numeric cell hashes depends on an answer only §8.7 can give — and the question is
    /// asked of §17 rule 2's fill-less display, which is the very width §8.1's trigger is defined
    /// over, so the two are one question in one set of terms.
    /// </para>
    /// </remarks>
    internal static bool AnyFittingSize(double sizePt, double availableWidthPt, Func<double, double> widestAt)
    {
        ArgumentNullException.ThrowIfNull(widestAt);

        double smallest = Math.Min(sizePt, LayoutConstants.ShrinkToFitFloorPt);
        return Fits(widestAt(smallest), availableWidthPt);
    }

    /// <summary>§8.7 step 1's comparison: <c>widest ≤ wIn − indent + EPS</c>.</summary>
    private static bool Fits(double widestPt, double availableWidthPt) =>
        widestPt <= availableWidthPt + LayoutConstants.Eps;
}
