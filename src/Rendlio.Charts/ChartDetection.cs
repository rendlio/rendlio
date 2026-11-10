namespace Rendlio.Charts;

/// <summary>
/// What one forward pass over a chart part found (FS-05 §12).
/// </summary>
/// <param name="Constructs">
/// The §12 rows the part satisfies, distinct, ordered by the enum's declaration order so two runs
/// over one part produce the same list (FS-00 §3 R4).
/// </param>
/// <param name="Types">
/// The local names of the chart-type children the pass recognised, distinct and in document order.
/// This is what <b>W4021</b>'s <c>{types}</c> names, and it is the element's own name rather than a
/// family label: it is what the file says, and it needs no second table to stay true.
/// </param>
/// <param name="Failure">
/// The position of the parse failure that ended the pass, or <see langword="null"/> when the part
/// was read to the end. Non-null is <b>W4020</b>'s <c>{detail}</c>; the constructs found before it
/// still stand, because they were in the file.
/// </param>
public sealed record ChartDetection(
    IReadOnlyList<ChartConstruct> Constructs,
    IReadOnlyList<string> Types,
    string? Failure)
{
    /// <summary>A part with nothing in it — no chart-type child, no construct, no failure.</summary>
    public static ChartDetection Empty { get; } = new([], [], null);

    /// <summary>
    /// <b>W4021</b>'s <c>{types}</c>: the recognised chart-type children, or
    /// <see cref="ChartParts.UnknownType"/> when the pass recognised none.
    /// </summary>
    /// <remarks>
    /// The fallback lives here rather than at the emit site so that "what the warning calls a chart
    /// whose plot this module does not know" is one rule with one test, the same shape
    /// <c>Rendlio.Ooxml.MediaParts.UnknownCodec</c> takes for W4102/W4103. A part is reported even
    /// when nothing in it is recognised: it was reached by a <c>chart</c> relationship, so something
    /// was going to be drawn in that frame and nothing is.
    /// </remarks>
    public string TypeList => Types.Count == 0
        ? ChartParts.UnknownType
        : string.Join(", ", Types);
}
