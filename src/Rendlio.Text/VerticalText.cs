using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// Where a vertical stack starts — FS-06 §9's <c>stackTop</c> and its stack axis.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both are caller inputs and neither is derived here.</b> §9 writes its baseline as
/// <c>stackTop + Ascent × sizePt + k × pitch</c> and centres each cluster "on the stack axis"
/// without saying where either is, because neither is FS-06's to say: the cell rect, its text
/// insets and its horizontal and vertical alignment are FS-03's, and FS-06 §6 closes by handing
/// rotated text back to it. A default computed here would be this module inventing cell geometry.
/// </para>
/// <para>
/// The coordinates are the caller's own, in points, with y growing downwards (FS-00 §6) — so
/// <see cref="StackTopPt"/> is above the first baseline and the stack runs down the page. Unlike
/// <see cref="ShapedLine"/>, whose ops are line-relative and which FS-03 translates, a
/// <see cref="ShapedVerticalText"/>'s ops come back already in these coordinates: the origin was an input,
/// so there is nothing left to add.
/// </para>
/// </remarks>
/// <param name="StackTopPt">The stack's top edge. Must be a finite number.</param>
/// <param name="AxisXPt">
/// The vertical line each cluster is centred on. Must be a finite number.
/// </param>
public readonly record struct VerticalStackOrigin(double StackTopPt, double AxisXPt);

/// <summary>
/// One grapheme cluster of a vertical stack: which characters it is, which ops drew it, and where
/// FS-06 §9 put it.
/// </summary>
/// <remarks>
/// The offsets index the run's <em>filtered</em> text (FS-06 §6.1), which is also what the ops'
/// <c>unicode</c> carries — the convention <see cref="ShapedCluster"/> and <see cref="ScriptSpan"/>
/// already use, so one reading of the text serves every stage.
/// </remarks>
/// <param name="TextStart">Index of the cluster's first code unit.</param>
/// <param name="TextLength">Its length in code units; never zero.</param>
/// <param name="FirstOp">
/// Index of the cluster's first op in <see cref="ShapedVerticalText.Ops"/>.
/// </param>
/// <param name="OpCount">
/// How many consecutive ops the cluster produced. Normally one; more when FS-06 §6.4's chain had to
/// change font part-way through the cluster, and <b>zero</b> when the cluster drew nothing at all —
/// a default-ignorable the resolved font has no invisible glyph for, which §6 drops rather than
/// emitting an op that paints nothing.
/// </param>
/// <param name="AdvancePt">
/// The cluster's shaped advance width in points — the sum of its glyphs' advances, and the width
/// FS-06 §9 centres it by.
/// </param>
/// <param name="XPt">
/// Where the cluster's first glyph sits: the stack axis less half of <paramref name="AdvancePt"/>.
/// </param>
/// <param name="YBaselinePt">The cluster's baseline: <c>stackTop + Ascent × sizePt + k × pitch</c>.</param>
public readonly record struct StackedCluster(
    int TextStart,
    int TextLength,
    int FirstOp,
    int OpCount,
    double AdvancePt,
    double XPt,
    double YBaselinePt)
{
    /// <summary>The index of the run the cluster is of; 0 in a stack of one run.</summary>
    public int Run { get; init; }
}

/// <summary>
/// What FS-06 §9 hands back for one vertical cell (rotation 255): the ops to paint, and where each
/// grapheme cluster of the stack ended up.
/// </summary>
/// <remarks>
/// <para>
/// <b>The ops are already in the caller's coordinates</b> — see <see cref="VerticalStackOrigin"/>.
/// They are in paint order, which here is stack order: the top cluster's ops first, then the next
/// one down. Within a cluster the glyphs are in visual order, which for M1's left-to-right
/// direction is logical order (FS-08 §3.1).
/// </para>
/// <para>
/// <b>One op per cluster, not one merged run.</b> FS-06 §9 allows either — "emitted as one
/// <c>TextRun</c> per cluster (or merged runs with per-glyph dx/dy — implementation's choice, IR
/// output must be position-identical)" — and the per-cluster form is what this takes, because the
/// isolation the same sentence demands is then structural rather than asserted: a cluster is handed
/// to HarfBuzz as its own buffer, so no ligature, kerning pair or mark attachment can reach across a
/// boundary even in principle. A merged emission would have to reproduce these positions as
/// per-glyph offsets, and <c>VerticalStackTests</c> is what would hold it to them.
/// </para>
/// </remarks>
public sealed class ShapedVerticalText
{
    internal ShapedVerticalText(
        IReadOnlyList<IrTextOp> ops,
        IReadOnlyList<StackedCluster> clusters,
        double pitchPt,
        int missingGlyphCount,
        IReadOnlyList<ShapedLine> lines)
    {
        Ops = ops;
        Clusters = clusters;
        PitchPt = pitchPt;
        MissingGlyphCount = missingGlyphCount;
        Lines = lines;
    }

    /// <summary>The stack's <c>text</c> ops, in paint order (FS-06 §6.6, §9).</summary>
    public IReadOnlyList<IrTextOp> Ops { get; }

    /// <summary>
    /// The stack's grapheme clusters, top to bottom — one entry per cluster of the run's filtered
    /// text, including any that drew nothing.
    /// </summary>
    /// <remarks>
    /// Every cluster is here, and <see cref="StackedCluster.OpCount"/> is what says whether it was
    /// drawn: FS-06 §9's <c>k</c> counts clusters of the text, so dropping an undrawn one would
    /// shift every baseline below it by one pitch.
    /// </remarks>
    public IReadOnlyList<StackedCluster> Clusters { get; }

    /// <summary>
    /// The stack's vertical pitch — <c>lineHeightPt(sizePt)</c> of the requested font (FS-06 §9, §5).
    /// </summary>
    /// <remarks>
    /// One pitch for the whole stack, because §9 states one: the formula's <c>sizePt</c> is the
    /// run's and its <c>Ascent</c> is the resolved font's, neither of which varies down the stack.
    /// A cluster that FS-06 §6.4's chain drew with a fallback face is still stacked at this pitch —
    /// the alternative, a pitch that changed with the face a cluster happened to reach, is a rule
    /// §9 does not state and would make the stack's spacing depend on which fonts the machine had.
    /// </remarks>
    public double PitchPt { get; }

    /// <summary>
    /// How many characters of the stack ended as <c>.notdef</c> after the full FS-06 §6.4 chain —
    /// the number W5004 reported for this cell, and 0 when it emitted none (FS-06 §6.7).
    /// </summary>
    public int MissingGlyphCount { get; }

    /// <summary>
    /// Each cluster shaped as its own segment, index-aligned with <see cref="Clusters"/> — the
    /// §6.6 cluster maps behind <see cref="Ops"/>, which <see cref="GlyphUsage.Add(ShapedVerticalText)"/>
    /// reads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the public pair is not enough for FS-06 §11.6.</b> <see cref="Ops"/> carries the gids
    /// and <see cref="StackedCluster.FirstOp"/> says which ops a cluster produced, but §11.6's map
    /// is "the whole cluster string to its lead glyph" and a <see cref="StackedCluster"/> holds
    /// offsets into a filtered string this type does not publish. Reconstructing the string from the
    /// ops' own <c>unicode</c> would also be coarser than §11.6 asks: one op is a maximal
    /// same-font piece of the cluster and can hold more than one <em>shaping</em> cluster, and the
    /// whole op's text against its first glyph is not the rule. These lines are the same information
    /// at §11.6's own granularity, so the vertical accumulation is the horizontal one and not a
    /// second reading of it.
    /// </para>
    /// <para>
    /// The ops here are the untranslated originals — <see cref="Ops"/> holds copies with §9's
    /// <c>x</c> and baseline written on. Only the position differs, so a gid, a font id and a
    /// cluster map read from either side are the same.
    /// </para>
    /// </remarks>
    internal IReadOnlyList<ShapedLine> Lines { get; }

    /// <summary>The same letters at other places: in several columns, or closer together.</summary>
    /// <param name="place">Where a cluster goes, from its index: the line it is centred on, and its baseline.</param>
    /// <returns>The stack with every cluster moved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="place"/> is <see langword="null"/>.</exception>
    public ShapedVerticalText MovedTo(Func<int, VerticalClusterPlace> place)
    {
        ArgumentNullException.ThrowIfNull(place);

        IrTextOp[] ops = [.. Ops];
        StackedCluster[] clusters = [.. Clusters];
        for (int index = 0; index < clusters.Length; index++)
        {
            StackedCluster cluster = clusters[index];
            VerticalClusterPlace to = place(index);
            double xPt = to.AxisXPt - (cluster.AdvancePt / 2.0);
            for (int op = cluster.FirstOp; op < cluster.FirstOp + cluster.OpCount; op++)
            {
                ops[op] = ops[op] with
                {
                    XPt = ops[op].XPt + (xPt - cluster.XPt),
                    YBaselinePt = ops[op].YBaselinePt + (to.YBaselinePt - cluster.YBaselinePt),
                };
            }

            clusters[index] = cluster with { XPt = xPt, YBaselinePt = to.YBaselinePt };
        }

        return new ShapedVerticalText(ops, clusters, PitchPt, MissingGlyphCount, Lines);
    }
}

/// <summary>Where one cluster of a stack stands.</summary>
/// <param name="AxisXPt">The vertical line it is centred on.</param>
/// <param name="YBaselinePt">Its baseline.</param>
public readonly record struct VerticalClusterPlace(double AxisXPt, double YBaselinePt);
