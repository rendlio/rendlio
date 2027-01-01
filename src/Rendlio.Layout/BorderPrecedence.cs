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
/// The weight class §9.1's third column states: how many thin lines the border is wide, 3, 2, 1, or 0 for
/// <c>none</c>. <c>double</c> is class 3, two thin lines and the gap between them; <c>hair</c> is class 1 and
/// is drawn finer (<see cref="BorderStroke.Of"/>).
/// </param>
internal readonly record struct BorderRankRow(BorderStyle Style, int Rank, int WeightPx);

/// <summary>
/// A stroke FS-03 §9.1 decided for one edge: the winning style and the colour it draws in.
/// </summary>
/// <param name="Style">The winning style; never <see cref="BorderStyle.None"/>.</param>
/// <param name="Color">The colour on paper.</param>
/// <param name="IsBackground">Whether that is the system's background (<see cref="BorderEdge.IsBackground"/>).</param>
internal readonly record struct BorderPaint(BorderStyle Style, Rgba Color, bool IsBackground = false)
{
    /// <summary>What a stated side looks like on paper.</summary>
    /// <param name="edge">The side.</param>
    /// <returns>
    /// The style in its colour — black where the side states none (FS-01 §6.7 rule 1), and black for
    /// <c>hair</c> whatever it states, as Excel prints it, but for one in the system's background, which is a
    /// <c>thin</c> white line — or <see langword="null"/> for a side that draws nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="edge"/> is <see langword="null"/>.</exception>
    internal static BorderPaint? Of(BorderEdge edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        return edge.Style switch
        {
            BorderStyle.None => null,
            BorderStyle.Hair when !edge.IsBackground => new BorderPaint(BorderStyle.Hair, Rgba.Black),
            BorderStyle.Hair => new BorderPaint(BorderStyle.Thin, edge.Color ?? Rgba.White, IsBackground: true),
            _ => new BorderPaint(edge.Style, edge.Color ?? Rgba.Black, edge.IsBackground),
        };
    }
}

/// <summary>
/// FS-03 §9.1's conflict resolution: the fourteen-row rank table as data, and the winner of one shared edge.
/// </summary>
/// <remarks>
/// <para>
/// <b>The table is the code</b>, and it is Excel's: every pair of the thirteen styles that draw was printed
/// side by side and one above the other (<c>tools/oracle-probe/fs03-borders.py</c>, sheets <c>PairsH</c> and
/// <c>PairsV</c>), and the 338 winners are one order. A rank moves by another reading and for no other reason.
/// </para>
/// <para>
/// <b>Of two equal styles the darker colour wins</b>, whichever side states it (sheet <c>Ties</c>: 19 pairs of
/// colours, each both ways round). Dark is what is dark to the eye: blue wins over a dark grey, and a dark
/// green over red.
/// </para>
/// </remarks>
internal static class BorderPrecedence
{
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
        new(BorderStyle.MediumDashed, 10, 2),
        new(BorderStyle.MediumDashDot, 9, 2),
        new(BorderStyle.SlantDashDot, 8, 2),
        new(BorderStyle.MediumDashDotDot, 7, 2),
        new(BorderStyle.Thin, 6, 1),
        new(BorderStyle.Dashed, 5, 1),
        new(BorderStyle.Dotted, 4, 1),
        new(BorderStyle.DashDot, 3, 1),
        new(BorderStyle.DashDotDot, 2, 1),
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

    /// <summary>The weight class §9.1 prints beside a style.</summary>
    /// <param name="style">The style.</param>
    /// <returns>3, 2, 1, or 0 for <c>none</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static int WeightPx(BorderStyle style) => Weights[Slot(style)];

    /// <summary>§9.1 for one shared edge: which of the two adjacent cells' declarations is drawn.</summary>
    /// <param name="near">What the cell above or to the left states for the edge.</param>
    /// <param name="far">What the cell below or to the right states for it.</param>
    /// <returns>The stroke to paint, or <see langword="null"/> when neither side draws.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="near"/> or <paramref name="far"/> is <see langword="null"/>.</exception>
    internal static BorderPaint? Winner(BorderEdge near, BorderEdge far)
    {
        if (BorderPaint.Of(near) is not { } first)
        {
            return BorderPaint.Of(far);
        }

        if (BorderPaint.Of(far) is not { } second)
        {
            return first;
        }

        // Whatever the two styles are: a thin line is drawn where the other cell has a thick one in the background's colour.
        if (first.IsBackground != second.IsBackground)
        {
            return first.IsBackground ? second : first;
        }

        int order = Rank(first.Style).CompareTo(Rank(second.Style));
        return order > 0 || (order == 0 && Lightness(first.Color) <= Lightness(second.Color)) ? first : second;
    }

    /// <summary>How light a colour is to the eye, in thousandths of a step of 255.</summary>
    private static int Lightness(Rgba color) => (299 * color.R) + (587 * color.G) + (114 * color.B);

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
