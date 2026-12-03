using Rendlio.Model;

namespace Rendlio.Text;

/// <summary>
/// What one styled run asks to have drawn over its glyphs — the <c>underline</c> and <c>strike</c>
/// members of FS-06 §6's run tuple, which FS-06 §8 is what reads.
/// </summary>
/// <remarks>
/// <para>
/// Not on <see cref="StyledRun"/>, and deliberately: FS-06 §6 places glyphs and needs neither of
/// them to do it, so the pair travels beside the shaped line instead of through it. What §8 then
/// draws from is what §6 handed back — <see cref="ShapedLine.RunAdvancesPt"/> for the span and
/// <see cref="ShapedLine.RunPlacements"/> for the size and baseline — which is the seam FS-06 §7's
/// last bullet names.
/// </para>
/// <para>
/// <see cref="UnderlineKind"/> is <c>Rendlio.Model</c>'s, the <c>ST_UnderlineValues</c> enum FS-01
/// §5/§6.4 already owns and the rich-text reader already produces. A second enum spelling one OOXML
/// token would be the thing <c>FontEnums.cs</c>'s own remark warns against: the same fact with two
/// encodings, and two readers free to disagree about which means what.
/// </para>
/// </remarks>
/// <param name="Underline">
/// Which of <c>ST_UnderlineValues</c> the run asks for. <see cref="UnderlineKind.None"/> — the
/// default, and what an absent <c>u</c> resolves to — draws no rule.
/// </param>
/// <param name="Strike">Whether the run asks for a strikethrough.</param>
public readonly record struct RunDecoration(UnderlineKind Underline, bool Strike)
{
    /// <summary>A run that asks for neither — <see cref="UnderlineKind.None"/> and no strike.</summary>
    /// <remarks>
    /// The same value as <see langword="default"/>, because <see cref="UnderlineKind.None"/> is the
    /// enum's zero and <see langword="false"/> is <see cref="bool"/>'s. Named so that a caller
    /// filling a list for an undecorated segment says what it means.
    /// </remarks>
    public static RunDecoration None => default;

    /// <summary>Whether this run has any decoration at all to draw.</summary>
    public bool Draws => Underline != UnderlineKind.None || Strike;
}

/// <summary>
/// FS-06 §8's accounting span: the horizontal extent the two accounting underline kinds are drawn
/// over, in the segment's own coordinates.
/// </summary>
/// <remarks>
/// <para>
/// <b>An input, never derived here.</b> FS-06 §8 spells the span as "full cell content width (cell
/// inner rect minus FS-03 text insets and indent)", and every term of that is FS-03's: §2's cell
/// rect, §8.1's 1.5 pt horizontal insets and §8.4's indent unit. FS-06 owns no notion of a cell at
/// all — its input is "one visual line segment" and its output is in that segment's coordinates
/// (<see cref="ShapedLine"/>) — so a span computed in this assembly would be a second, private
/// definition of a cell's content box, and the two would drift the first time FS-03 §8.4's indent
/// unit moved — as it did on 2026-11-28, when OPEN-2's rig run took the multiplier from 2 to 3 and
/// moved the font it is measured on. Nothing in this file changed for it. The caller supplies the
/// span; this front consumes it and asserts nothing about how it was reached.
/// </para>
/// <para>
/// <b>The coordinates are the segment's, not the cell's.</b> <see cref="ShapedLine"/> puts
/// <c>IrTextOp.XPt</c> at the pen's offset from the start of the segment, and the rects FS-06 §8
/// emits sit beside those ops in the same frame — so <see cref="XPt"/> is measured from the segment
/// origin too, and a caller holding a cell rect subtracts the segment origin from the content box's
/// left edge before passing it. For left-aligned text the two coincide and <see cref="XPt"/> is
/// <c>0</c>; for centred or right-aligned text they do not, which is why the span is per segment
/// rather than per cell (<see cref="DecoratedSegment"/>).
/// </para>
/// <para>
/// Only the two accounting kinds read it. A segment whose runs ask for
/// <see cref="UnderlineKind.Single"/>, <see cref="UnderlineKind.Double"/> or a strikethrough spans
/// the run's own advance width and never this, so such a caller may pass
/// <see cref="Unavailable"/>.
/// </para>
/// </remarks>
/// <param name="XPt">
/// The content box's left edge in the segment's own coordinates, in points. Finite; may be negative,
/// because an accounting rule starts at the cell's content edge and a centred segment starts to the
/// right of it.
/// </param>
/// <param name="WidthPt">The content box's width in points. Finite and not negative.</param>
public readonly record struct CellContentSpan(double XPt, double WidthPt)
{
    /// <summary>
    /// The span a caller passes when no run of the segment asks for an accounting kind: zero-width
    /// at the segment origin.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not a sentinel and not checked for. It is a real span of zero width, which draws nothing
    /// (<see cref="TextDecorator"/> emits no rect that would paint nothing), so a caller that passed
    /// it and then asked for <see cref="UnderlineKind.SingleAccounting"/> gets no rule rather than a
    /// wrong one — visible immediately, and not a silently mis-placed rule the way a defaulted
    /// guessed width would be.
    /// </para>
    /// <para>
    /// <b>Visible on the page, and nowhere else: the report is silent too.</b> That pair records no
    /// <c>F-TXT-underline</c> entry at all — the entry is about what was drawn, and nothing was
    /// (<c>DrawnKinds</c>) — so a reader looking for a diagnostic will not find one, and this remark
    /// is here so that nobody infers the diagnostic from the absence. It is deliberately not
    /// invented here: FS-06 §8 states no rule for a caller who asks for an accounting kind without a
    /// content box, and FS-06's W5xxx table has no code for it (FS-00 §8 closes that set). The pair
    /// is a caller's contract violation rather than a property of a workbook, and the contract
    /// belongs to whoever computes the span — FS-03 §8.5 — which has not merged. If it ever becomes
    /// reachable from a real conversion, the report entry is that caller's to make at the moment it
    /// decides it has no box (FS-00 §10), not this type's to guess at afterwards.
    /// </para>
    /// </remarks>
    public static CellContentSpan Unavailable => default;
}

/// <summary>
/// One visual line segment together with what FS-06 §8 is to draw over it: what each of its styled
/// runs asks for, and the accounting span for that segment.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Decorations"/> is index-aligned with the styled runs the caller handed
/// <see cref="TextShaper"/> — the same order as <see cref="ShapedLine.RunAdvancesPt"/> and
/// <see cref="ShapedLine.RunPlacements"/>, and checked against their length at the boundary
/// (<see cref="TextDecorator"/>). That check is the whole of what stops the one mistake this shape
/// admits: a list that lost or gained an entry would decorate the wrong runs, silently and
/// plausibly.
/// </para>
/// <para>
/// <see cref="ContentSpan"/> is per segment rather than per cell for the reason
/// <see cref="CellContentSpan"/> gives: the span is stated in the segment's own coordinates, and a
/// cell that FS-03 wrapped and then centred gives its segments different origins over one content
/// box.
/// </para>
/// </remarks>
/// <param name="Line">The shaped segment, as <see cref="TextShaper"/> returned it.</param>
/// <param name="Decorations">
/// What each styled run asks for, in the caller's own order. One entry per styled run, including
/// runs that shaped to nothing.
/// </param>
/// <param name="ContentSpan">
/// The accounting span for this segment. Read only by <see cref="UnderlineKind.SingleAccounting"/>
/// and <see cref="UnderlineKind.DoubleAccounting"/>; pass <see cref="CellContentSpan.Unavailable"/>
/// when no run asks for either.
/// </param>
public sealed record DecoratedSegment(
    ShapedLine Line,
    IReadOnlyList<RunDecoration> Decorations,
    CellContentSpan ContentSpan);
