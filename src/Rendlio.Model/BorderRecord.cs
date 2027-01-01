using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Model;

/// <summary>
/// One <c>ST_BorderStyle</c> value (FS-01 §6.6). All fourteen the schema declares are members:
/// the model stores the style verbatim, and the widths and dash arrays they print as belong to
/// the layout module (FS-03 §9.2).
/// </summary>
/// <remarks>
/// <see cref="None"/> is the zero value because it is the schema default for
/// <c>CT_BorderPr/@style</c>: a side element that states no <c>@style</c>, and a side the
/// <c>border</c> element omits entirely, are the same reading — no edge is drawn.
/// </remarks>
public enum BorderStyle
{
    /// <summary><c>none</c> — no edge is drawn. The schema default.</summary>
    None,

    /// <summary><c>hair</c>.</summary>
    Hair,

    /// <summary><c>thin</c>.</summary>
    Thin,

    /// <summary><c>medium</c>.</summary>
    Medium,

    /// <summary><c>thick</c>.</summary>
    Thick,

    /// <summary><c>double</c>.</summary>
    [SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "FS-01 §6.6 spells the ST_BorderStyle tokens; the FS text is the requirement. "
            + "Same reading as UnderlineKind.Double.")]
    Double,

    /// <summary><c>dotted</c>.</summary>
    Dotted,

    /// <summary><c>dashed</c>.</summary>
    Dashed,

    /// <summary><c>dashDot</c>.</summary>
    DashDot,

    /// <summary><c>dashDotDot</c>.</summary>
    DashDotDot,

    /// <summary><c>mediumDashed</c>.</summary>
    MediumDashed,

    /// <summary><c>mediumDashDot</c>.</summary>
    MediumDashDot,

    /// <summary><c>mediumDashDotDot</c>.</summary>
    MediumDashDotDot,

    /// <summary><c>slantDashDot</c>.</summary>
    SlantDashDot,
}

/// <summary>
/// One side of a <c>borders/border</c> record: the <c>(style, rgba)</c> pair FS-01 §6.6 stores
/// verbatim.
/// </summary>
/// <remarks>
/// <para>Verbatim is the whole contract. §6.6 hands "stroke widths in points, dash arrays,
/// edge-conflict resolution between adjacent cells, and merge-range edge composition" to the
/// layout module, so nothing here is normalised, composed or resolved against a neighbour — an
/// edge is what its own element said.</para>
/// <para><see cref="Color"/> is nullable for the reason <see cref="FontRecord.Color"/> is: §6.7
/// rule 5 substitutes the context default for a <c>color</c> <em>element</em> that resolves to
/// nothing, while a side that writes no <c>color</c> element stated nothing at all. §6.7 rule 1's
/// border default is <c>FF000000</c>, which is the consumer's to apply.</para>
/// </remarks>
/// <param name="Style"><c>@style</c>, or <see cref="BorderStyle.None"/> when the side states none.</param>
/// <param name="Color">
/// <c>color</c>, resolved to opaque sRGB through §6.7's ladder, or <see langword="null"/> when the
/// side states no <c>color</c> element.
/// </param>
public sealed record BorderEdge(BorderStyle Style, Rgba? Color)
{
    /// <summary>
    /// An edge that draws nothing: the reading of an absent side, of a side that states no
    /// <c>@style</c>, and of one that states <c>none</c>.
    /// </summary>
    public static BorderEdge None { get; } = new(BorderStyle.None, Color: null);

    /// <summary>Whether the edge draws anything at all (<c>@style</c> is not <c>none</c>).</summary>
    public bool IsDrawn => Style != BorderStyle.None;

    /// <summary>
    /// Whether <see cref="Color"/> is the system's background, <c>@indexed="65"</c>, as Excel writes it between the cells
    /// of its older pivot tables. The line is white as another white one is, but it gives way to every other line
    /// (FS-03 §9.1) and stays white on a sheet in black and white (FS-03 §5.5).
    /// </summary>
    public bool IsBackground { get; init; }
}

/// <summary>
/// One <c>borders/border</c> record (FS-01 §6.6): five sides plus the two flags that say which
/// way a diagonal runs.
/// </summary>
/// <remarks>
/// A record, not a resolved edge set: an adjacent cell's border may win over this one and a merge
/// range composes its outline from several, but both of those are the layout module's (§6.6). What
/// is here is what the <c>border</c> element stated.
/// </remarks>
/// <param name="Left"><c>left</c>.</param>
/// <param name="Right"><c>right</c>.</param>
/// <param name="Top"><c>top</c>.</param>
/// <param name="Bottom"><c>bottom</c>.</param>
/// <param name="Diagonal">
/// <c>diagonal</c> — the style and colour both diagonals share. Which of them is drawn is
/// <see cref="DiagonalUp"/> and <see cref="DiagonalDown"/>.
/// </param>
/// <param name="DiagonalUp">
/// <c>border/@diagonalUp</c> — the diagonal running from the bottom-left corner to the top-right.
/// </param>
/// <param name="DiagonalDown">
/// <c>border/@diagonalDown</c> — the diagonal running from the top-left corner to the
/// bottom-right.
/// </param>
public sealed record BorderRecord(
    BorderEdge Left,
    BorderEdge Right,
    BorderEdge Top,
    BorderEdge Bottom,
    BorderEdge Diagonal,
    bool DiagonalUp,
    bool DiagonalDown)
{
    /// <summary>
    /// The record with no side drawn — what a <c>border</c> element stating nothing is, and the
    /// border slot of FS-01 §6.1's synthetic defaults ("no border").
    /// </summary>
    public static BorderRecord None { get; } = new(
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        BorderEdge.None,
        DiagonalUp: false,
        DiagonalDown: false);

    /// <summary>Whether any of the five sides draws an edge.</summary>
    /// <remarks>
    /// The two diagonal flags do not count on their own: <c>diagonalUp="1"</c> beside a
    /// <c>diagonal</c> of style <c>none</c> states which diagonal <em>would</em> be drawn and
    /// draws neither.
    /// </remarks>
    public bool IsDrawn =>
        Left.IsDrawn || Right.IsDrawn || Top.IsDrawn || Bottom.IsDrawn || Diagonal.IsDrawn;
}
