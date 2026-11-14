using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// One row of FS-03 §9.1's precedence table: a style, the rank it competes at, and the weight class
/// the section prints beside it.
/// </summary>
/// <param name="Style">The <c>ST_BorderStyle</c> value (FS-01 §6.6).</param>
/// <param name="Rank">
/// §9.1's rank, 13 (<c>double</c>) down to 0 (<c>none</c>). Higher wins; 0 never draws.
/// </param>
/// <param name="WeightPx">
/// The weight class §9.1's third column states, in 96-dpi pixels: 3, 2, 1, or 0 for <c>none</c>.
/// This is the <em>class</em> the table groups styles by and not the width a stroke is drawn at —
/// <c>double</c> is class 3 ("3 px total (1-1-1)") and is drawn as two 1 px lines, which is
/// <see cref="BorderStroke.WidthPt"/>'s business.
/// </param>
internal readonly record struct BorderRankRow(BorderStyle Style, int Rank, int WeightPx);

/// <summary>
/// A stroke FS-03 §9.1 decided for one edge: the winning style and the colour it draws in.
/// </summary>
/// <param name="Style">The winning style; never <see cref="BorderStyle.None"/>.</param>
/// <param name="Color">
/// The colour, already through FS-01 §6.7 rule 1's <c>FF000000</c> default, so a consumer never has
/// to ask whether the side stated one.
/// </param>
internal readonly record struct BorderPaint(BorderStyle Style, Rgba Color);

/// <summary>
/// FS-03 §9.1's conflict resolution — the fourteen-row rank table as data, and the winner of one
/// shared edge.
/// </summary>
/// <remarks>
/// <para>
/// <b>The table is the code.</b> §9.1 prints fourteen rows and <see cref="Table"/> holds those
/// fourteen rows and nothing else; the two lookups below are indexes built from it, so there is one
/// place a rank lives and no second spelling of the order to fall out of step with it.
/// </para>
/// <para>
/// <b>The order is normative for determinism and may not be reordered to make output look
/// right.</b> §9.1: "This total order is normative for determinism; its match to Excel is verified
/// by OPEN-9." So the table is not a guess to be tuned — it is the published rule, and the fixture
/// <c>LAY/border-conflict</c> exists to measure it against Excel. Until that measurement has been
/// taken, moving a row here would replace a documented order with an undocumented one, and the
/// fixture's golden would then agree with the change rather than catch it. The row's discovery task
/// is in FS-03's Open-decisions table; <see cref="LayoutConstants"/>' remarks state the same
/// discipline for the provisional numbers.
/// </para>
/// <para>
/// <b>The tie-break is part of the total order, not a fallback.</b> §9.1: "Tie (equal rank,
/// different color): for a horizontal edge the <b>upper</b> cell wins; for a vertical edge the
/// <b>left</b> cell wins". Equal rank at equal colour draws the same stroke either way, so
/// <see cref="Winner"/> applies the tie-break without asking whether the colours differ — the
/// section's parenthetical says when the choice is <em>observable</em>, not when it is made.
/// </para>
/// </remarks>
internal static class BorderPrecedence
{
    /// <summary>§9.1's rank 0 — <c>none</c>, the rank that "never draws".</summary>
    internal const int NoneRank = 0;

    /// <summary>§9.1's highest rank, 13 (<c>double</c>).</summary>
    internal const int HighestRank = 13;

    /// <summary>
    /// §9.1's table, top row first — <c>double</c> at rank 13 down to <c>none</c> at rank 0.
    /// </summary>
    /// <remarks>
    /// A field ahead of the two indexes below because static field initializers run in textual
    /// order: an index built before the rows it reads would be an index of zeroes, and every rank
    /// in the module would then be 0.
    /// </remarks>
    private static readonly BorderRankRow[] Rows =
    [
        new(BorderStyle.Double, 13, 3),
        new(BorderStyle.Thick, 12, 3),
        new(BorderStyle.Medium, 11, 2),
        new(BorderStyle.SlantDashDot, 10, 2),
        new(BorderStyle.MediumDashed, 9, 2),
        new(BorderStyle.MediumDashDot, 8, 2),
        new(BorderStyle.MediumDashDotDot, 7, 2),
        new(BorderStyle.Thin, 6, 1),
        new(BorderStyle.Dashed, 5, 1),
        new(BorderStyle.DashDot, 4, 1),
        new(BorderStyle.DashDotDot, 3, 1),
        new(BorderStyle.Dotted, 2, 1),
        new(BorderStyle.Hair, 1, 1),
        new(BorderStyle.None, 0, 0),
    ];

    private static readonly int[] Ranks = Index(static row => row.Rank);

    private static readonly int[] Weights = Index(static row => row.WeightPx);

    /// <summary>§9.1's table, in the section's own order.</summary>
    internal static IReadOnlyList<BorderRankRow> Table => Rows;

    /// <summary>The rank §9.1 gives a style.</summary>
    /// <param name="style">The style.</param>
    /// <returns>13 down to 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static int Rank(BorderStyle style) => Ranks[Slot(style)];

    /// <summary>The weight class §9.1 prints beside a style, in 96-dpi pixels.</summary>
    /// <param name="style">The style.</param>
    /// <returns>3, 2, 1, or 0 for <c>none</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static int WeightPx(BorderStyle style) => Weights[Slot(style)];

    /// <summary>Whether a style draws at all — §9.1's "rank 0 never draws".</summary>
    /// <param name="style">The style.</param>
    /// <returns><see langword="false"/> for <c>none</c>, otherwise <see langword="true"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static bool Draws(BorderStyle style) => Rank(style) > NoneRank;

    /// <summary>
    /// §9.1 for one shared edge: the winner of the two adjacent cells' declarations, or
    /// <see langword="null"/> when neither draws.
    /// </summary>
    /// <param name="near">
    /// The declaration of the cell on the <em>near</em> side — the upper cell of a horizontal edge,
    /// the left cell of a vertical one. This is the side the tie-break favours.
    /// </param>
    /// <param name="far">The declaration of the cell on the other side.</param>
    /// <returns>
    /// The stroke to paint — the winning style with its colour resolved through FS-01 §6.7 rule 1 —
    /// or <see langword="null"/> when both sides are <c>none</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="near"/> or <paramref name="far"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <b>The colour default is applied here because this is the consumer.</b> FS-01 §6.6 stores a
    /// side's <c>(style, rgba)</c> verbatim and <see cref="BorderEdge.Color"/> is
    /// <see langword="null"/> for a side that wrote no <c>color</c> element; §6.7 rule 1 makes the
    /// border default <c>FF000000</c>, "which is the consumer's to apply". Applying it before the
    /// comparison rather than after also keeps the tie-break honest: two equal-rank sides that both
    /// state no colour are the same stroke, and §9.1's "different color" clause then has nothing to
    /// distinguish.
    /// </remarks>
    internal static BorderPaint? Winner(BorderEdge near, BorderEdge far)
    {
        ArgumentNullException.ThrowIfNull(near);
        ArgumentNullException.ThrowIfNull(far);

        // The near side wins the tie: for a horizontal edge that is the upper cell, for a vertical
        // one the left cell (§9.1), which is what the caller's argument order says.
        BorderEdge won = Rank(near.Style) >= Rank(far.Style) ? near : far;
        return Draws(won.Style)
            ? new BorderPaint(won.Style, won.Color ?? Rgba.Black)
            : null;
    }

    private static int Slot(BorderStyle style)
    {
        int slot = (int)style;
        if (slot < 0 || slot > HighestRank)
        {
            throw new ArgumentOutOfRangeException(
                nameof(style),
                style,
                "FS-01 §6.6 declares fourteen ST_BorderStyle values and this is not one of them.");
        }

        return slot;
    }

    /// <summary>One column of <see cref="Rows"/>, indexed by the enum value for O(1) lookup.</summary>
    private static int[] Index(Func<BorderRankRow, int> column)
    {
        int[] slots = new int[HighestRank + 1];
        foreach (BorderRankRow row in Rows)
        {
            slots[(int)row.Style] = column(row);
        }

        return slots;
    }
}
