using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// One styled run of a visual line segment — the input FS-06 §6 shapes (FS-06 §6, FS-02 rich text).
/// </summary>
/// <remarks>
/// <para>
/// FS-06 §6 writes the run tuple as <c>(text, FontKey, sizePt, rgba, vertAlign, underline,
/// strike)</c>. The last three are carried by the runs FS-02 produces and are consumed by FS-06 §7
/// (super/subscript) and §8 (underline and strikethrough), neither of which is this type's business:
/// §7 shapes a <c>vertAlign</c> run by handing this shaper a run whose <see cref="SizePt"/> is
/// already the reduced one and then shifting the baseline itself, and §8 draws its rectangles from
/// the run widths <see cref="ShapedLine.RunAdvancesPt"/> hands back. So the shaping input carries
/// what shaping reads and nothing else; a field this stage would ignore would be a surface two
/// changes could disagree about.
/// </para>
/// <para>
/// <see cref="Text"/> is the text as the workbook stores it. FS-06 §6.1's filtering is applied by
/// the shaper, not by the producer, so the same run reaches every stage spelled the same way.
/// </para>
/// </remarks>
/// <param name="Text">The run's text, as stored. May be empty; may not be <see langword="null"/>.</param>
/// <param name="Font">The family and style the style record asks for (FS-01 §6).</param>
/// <param name="SizePt">The em size in points. Finite and greater than zero.</param>
/// <param name="Rgba">The run's colour as <c>0xRRGGBBAA</c>, already resolved to sRGB (FS-08 §4).</param>
public sealed record StyledRun(string Text, FontKey Font, double SizePt, uint Rgba);

/// <summary>
/// One cluster of a shaped run: the characters HarfBuzz treated as inseparable, and the glyphs it
/// turned them into.
/// </summary>
/// <remarks>
/// This is the "cluster map (glyph→character range)" FS-06 §6.6 says is retained internally, and it
/// is what FS-06 §11.6 builds its <c>gid → unicode string</c> handoff from: a cluster of several
/// characters maps its whole string to <see cref="FirstGlyph"/>, which is ligature-safe because a
/// ligature is exactly the case where several characters became one glyph. FS-06 §8 reads it too,
/// to place a decoration under part of a run.
/// </remarks>
/// <param name="TextStart">
/// Index of the cluster's first code unit in <see cref="ShapedRun.Text"/>.
/// </param>
/// <param name="TextLength">The cluster's length in code units; never zero.</param>
/// <param name="FirstGlyph">
/// Index of the cluster's first glyph in the run's <c>IrTextOp.Glyphs</c> — its lead glyph.
/// </param>
/// <param name="GlyphCount">How many consecutive glyphs the cluster produced; never zero.</param>
internal readonly record struct ShapedCluster(int TextStart, int TextLength, int FirstGlyph, int GlyphCount);

/// <summary>
/// One shaped run: a maximal stretch of one styled run with a single script and a single resolved
/// font (FS-06 §6.4), and the IR op it became.
/// </summary>
internal sealed class ShapedRun
{
    internal ShapedRun(
        int styledRunIndex,
        ResolvedFont font,
        IrTextOp op,
        IReadOnlyList<ShapedCluster> clusters)
    {
        StyledRunIndex = styledRunIndex;
        Font = font;
        Op = op;
        Clusters = clusters;
    }

    /// <summary>Which of the segment's styled runs this came from.</summary>
    internal int StyledRunIndex { get; }

    /// <summary>The face the run was shaped with — the primary, or a §6.4 fallback.</summary>
    internal ResolvedFont Font { get; }

    /// <summary>The emitted op. Its <c>Unicode</c> is <see cref="Text"/>.</summary>
    internal IrTextOp Op { get; }

    /// <summary>
    /// The run's text: the filtered, logical-order substring the glyphs were shaped from.
    /// </summary>
    internal string Text => Op.Unicode;

    /// <summary>The cluster map, in text order.</summary>
    internal IReadOnlyList<ShapedCluster> Clusters { get; }
}

/// <summary>
/// What FS-06 §6 hands back for one visual line segment: the ops to paint, the width of each styled
/// run, and — internally — the cluster maps §8 and FS-07 read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Coordinates are line-relative.</b> <c>IrTextOp.XPt</c> is the pen's offset from the start of
/// this segment and <c>IrTextOp.YBaselinePt</c> is 0, the segment's own baseline. FS-06 §6 closes
/// by saying that rotated text is not handled here and that "FS-06's contract is to shape
/// horizontally and hand back glyphs + metrics" — so the consumer that turns these into page
/// coordinates is <b>FS-03</b>, which owns the cell rect, the text insets, the horizontal and
/// vertical alignment and the baseline, and for rotated text the coordinate mechanism of FS-08.
/// Translating an op is adding the segment origin to <c>XPt</c> and the baseline to
/// <c>YBaselinePt</c>; nothing else about an op changes.
/// </para>
/// <para>
/// The ops are in paint order and the glyphs inside each are in visual order, which for M1's
/// left-to-right direction is also logical order (FS-08 §3.1).
/// </para>
/// </remarks>
public sealed class ShapedLine
{
    internal ShapedLine(
        IReadOnlyList<IrTextOp> ops,
        IReadOnlyList<double> runAdvancesPt,
        double advancePt,
        int missingGlyphCount,
        bool containsRightToLeft,
        IReadOnlyList<ShapedRun> runs)
    {
        Ops = ops;
        RunAdvancesPt = runAdvancesPt;
        AdvancePt = advancePt;
        MissingGlyphCount = missingGlyphCount;
        ContainsRightToLeft = containsRightToLeft;
        Runs = runs;
    }

    /// <summary>
    /// The <c>text</c> ops of this segment, in paint order (FS-06 §6.6).
    /// </summary>
    /// <remarks>
    /// A styled run that filtering emptied, and one whose text was empty to begin with, contributes
    /// none — so this list is not index-aligned with the styled runs. <see cref="RunAdvancesPt"/>
    /// is.
    /// </remarks>
    public IReadOnlyList<IrTextOp> Ops { get; }

    /// <summary>
    /// The advance width of each styled run, in points and in the caller's own order — FS-06 §8's
    /// <c>wRun</c>.
    /// </summary>
    /// <remarks>
    /// Index-aligned with the styled runs the caller passed, so a run that shaped to nothing is
    /// <c>0.0</c> rather than absent. Interior and trailing spaces are included, because they are
    /// glyphs with advances like any other; whether Excel's underline spans a trailing space is
    /// FS-06 OPEN-6 and is §8's question, not this one's.
    /// </remarks>
    public IReadOnlyList<double> RunAdvancesPt { get; }

    /// <summary>The whole segment's advance width in points — the sum of <see cref="RunAdvancesPt"/>.</summary>
    public double AdvancePt { get; }

    /// <summary>
    /// How many characters of this segment ended as <c>.notdef</c> after the full FS-06 §6.4 chain.
    /// </summary>
    /// <remarks>
    /// The per-cell total of this is what W5004 reports (FS-06 §6.7); it is exposed per segment
    /// because a caller that wrapped a cell over several segments can then attribute the count.
    /// </remarks>
    public int MissingGlyphCount { get; }

    /// <summary>
    /// Whether any character of this segment has Bidi_Class <c>R</c> or <c>AL</c> (FS-06 §6.3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Per segment for the reason <see cref="MissingGlyphCount"/> is: §6.3's cadence is one W5005
    /// per <em>cell</em>, and a cell FS-03 wrapped over several segments cannot be answered until
    /// the last of them has been read. <see cref="ShapedCell.ContainsRightToLeft"/> is the or of
    /// these and is what the report is written from.
    /// </para>
    /// <para>
    /// Internal, unlike its neighbours, because it is an M1 signal: FS-06's warning table retires
    /// W5005 at M4, when §6.3's other half reorders the text instead of reporting that it did not.
    /// A public property outliving the milestone that gave it meaning is the kind of surface a
    /// consumer would still be compiling against long after it stopped saying anything.
    /// </para>
    /// </remarks>
    internal bool ContainsRightToLeft { get; }

    /// <summary>The shaped runs behind <see cref="Ops"/>, carrying the cluster maps.</summary>
    internal IReadOnlyList<ShapedRun> Runs { get; }
}

/// <summary>
/// What FS-06 §6 hands back for one cell: its visual line segments, and the missing-glyph count
/// W5004 reported for it.
/// </summary>
/// <remarks>
/// The cell rather than the segment is the unit because FS-06 §6.7 counts missing glyphs "per cell,
/// one W5004 per cell with the count" — a count that spans segments cannot be reported until the
/// last of them has been shaped. FS-06 §6.3's W5005 has the same cadence, "once per cell", for a
/// reason that is not the same one: there the cell is what the FS declares the unit of the
/// <em>rule</em> to be, not merely the unit a total is complete over.
/// </remarks>
public sealed class ShapedCell
{
    internal ShapedCell(IReadOnlyList<ShapedLine> lines, int missingGlyphCount, bool containsRightToLeft)
    {
        Lines = lines;
        MissingGlyphCount = missingGlyphCount;
        ContainsRightToLeft = containsRightToLeft;
    }

    /// <summary>The shaped segments, in the order the caller supplied them.</summary>
    public IReadOnlyList<ShapedLine> Lines { get; }

    /// <summary>
    /// How many characters of the cell ended as <c>.notdef</c> — the number W5004 carries, and 0
    /// when no warning was emitted (FS-06 §6.7).
    /// </summary>
    public int MissingGlyphCount { get; }

    /// <summary>
    /// Whether any character of the cell has Bidi_Class <c>R</c> or <c>AL</c> — whether W5005 was
    /// emitted for it (FS-06 §6.3).
    /// </summary>
    /// <remarks>Internal for the reason <see cref="ShapedLine.ContainsRightToLeft"/> is.</remarks>
    internal bool ContainsRightToLeft { get; }
}
