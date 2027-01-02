using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Text;

/// <summary>
/// One styled run of a visual line segment — the input FS-06 §6 shapes (FS-06 §6, FS-02 rich text).
/// </summary>
/// <remarks>
/// <para>
/// FS-06 §6 writes the run tuple as <c>(text, FontKey, sizePt, rgba, vertAlign, underline,
/// strike)</c>. <see cref="VertAlign"/> is here because FS-06 §7 is shaping's own step: the effective
/// size it reduces to is the size the glyphs are scaled by and the size the emitted
/// <c>IrTextOp.SizePt</c> carries, so a producer that pre-reduced <see cref="SizePt"/> instead would
/// have to hand over the original size as well — §7's baseline shift is a fraction of it — and two
/// sizes on one run is a pair two callers can disagree about. <c>underline</c> and <c>strike</c> are
/// not here: FS-06 §8 draws rectangles from what this stage hands back
/// (<see cref="ShapedLine.RunAdvancesPt"/> and <see cref="ShapedLine.RunPlacements"/>) and needs
/// nothing of them while glyphs are being placed.
/// </para>
/// <para>
/// <see cref="SizePt"/> is always the size the workbook asked for. FS-06 §7's reduction is the
/// shaper's, and what it came to per run is <see cref="ShapedLine.RunPlacements"/>.
/// </para>
/// <para>
/// <see cref="Text"/> is the text as the workbook stores it. FS-06 §6.1's filtering is applied by
/// the shaper, not by the producer, so the same run reaches every stage spelled the same way.
/// </para>
/// </remarks>
/// <param name="Text">The run's text, as stored. May be empty; may not be <see langword="null"/>.</param>
/// <param name="Font">The family and style the style record asks for (FS-01 §6).</param>
/// <param name="SizePt">
/// The em size in points, as the workbook asked for it — never pre-reduced. Finite and greater than
/// zero.
/// </param>
/// <param name="Rgba">The run's colour as <c>0xRRGGBBAA</c>, already resolved to sRGB (FS-08 §4).</param>
/// <param name="VertAlign">
/// What the run's <c>vertAlign</c> says (FS-01 §5, §6.4). <see cref="VertAlignKind.Baseline"/> — the
/// default, and what an absent <c>vertAlign</c> resolves to — leaves FS-06 §7 with nothing to do.
/// </param>
public sealed record StyledRun(
    string Text,
    FontKey Font,
    double SizePt,
    uint Rgba,
    VertAlignKind VertAlign = VertAlignKind.Baseline)
{
    /// <summary>
    /// Whether the font's pairs of letters are kerned: always, or never. <see langword="null"/>, a cell's and
    /// a header's, leaves it to FS-06 §6 step 5: only where a control character or one of the signs listed
    /// there stands. The text of a shape states it (FS-19 §7.3), and that of a chart (FS-05 §7).
    /// </summary>
    public bool? Kerned { get; init; }

    /// <summary>
    /// How far a raised or lowered run stands off the line, in parts of its size, upwards;
    /// <see langword="null"/>, a cell's and a header's, takes FS-06 §7's. The text of a shape states it (FS-19 §7.3).
    /// </summary>
    public double? Raise { get; init; }

    /// <summary>
    /// The underline the run asks for. Nothing here draws it (<see cref="RunDecoration"/> says what is drawn): a row that fits
    /// its text makes room for an accounting one (FS-03 §3.2).
    /// </summary>
    public UnderlineKind Underline { get; init; }
}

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
        IReadOnlyList<ShapedCluster> clusters,
        IReadOnlyList<double>? pairsPt)
    {
        StyledRunIndex = styledRunIndex;
        Font = font;
        Op = op;
        Clusters = clusters;
        PairsPt = pairsPt;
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

    /// <summary>
    /// What the kerning beside a sign (FS-06 §6 step 5) added to the advance of each glyph of <see cref="Op"/>, in points and
    /// mostly below zero; <see langword="null"/> where no sign kerns.
    /// </summary>
    internal IReadOnlyList<double>? PairsPt { get; }
}

/// <summary>
/// Where and at what size one styled run's glyphs were drawn — FS-06 §7's answer for that run, and
/// FS-06 §8's input.
/// </summary>
/// <remarks>
/// <para>
/// FS-06 §7's last bullet is why this is a pair and not two unrelated numbers: "underline/strike
/// geometry for such runs uses the reduced size's metrics at the shifted baseline". §8's formulas are
/// written as <c>|UnderlinePos| × sizePt</c> and <c>yB + pos</c>, and for a super/subscript run the
/// <c>sizePt</c> in them is <see cref="EffectiveSizePt"/> and the <c>yB</c> is
/// <see cref="YBaselinePt"/> — so a decoration that read <see cref="StyledRun.SizePt"/> and the
/// segment baseline instead would draw a full-size rule through empty space above a subscript.
/// </para>
/// <para>
/// A <see cref="VertAlignKind.Baseline"/> run's placement is its own size at
/// <c>0.0</c>: §7 makes no change to it, and the value is stated rather than left absent so that §8
/// reads one expression for every run.
/// </para>
/// </remarks>
/// <param name="EffectiveSizePt">
/// The size the run's glyphs were shaped at and the size its <c>IrTextOp.SizePt</c> carries —
/// <c>2/3 × sizePt</c> for a super/subscript run (FS-06 §7), the run's own size otherwise.
/// </param>
/// <param name="YBaselinePt">
/// The run's baseline in the segment's own coordinates: FS-06 §7's shifted baseline, negative for a
/// superscript because the IR's y grows downwards (FS-00 §6), and <c>0.0</c> — the segment's own
/// baseline — for a run §7 did not move.
/// </param>
public readonly record struct RunPlacement(double EffectiveSizePt, double YBaselinePt)
{
    /// <summary>The placement of a run by its size and its vertical alignment.</summary>
    /// <param name="vertAlign">Whether it stands on the line, above it or below it.</param>
    /// <param name="sizePt">The size the run asked for.</param>
    /// <returns>The size it is drawn at and the baseline it stands on.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vertAlign"/> is none of the three.</exception>
    public static RunPlacement Of(VertAlignKind vertAlign, double sizePt) => VertAlignGeometry.PlacementOf(vertAlign, sizePt);
}

/// <summary>
/// What FS-06 §6 hands back for one visual line segment: the ops to paint, the width and placement of
/// each styled run, and — internally — the cluster maps §8 and FS-07 read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Coordinates are line-relative.</b> <c>IrTextOp.XPt</c> is the pen's offset from the start of
/// this segment, and <c>IrTextOp.YBaselinePt</c> is measured from the segment's own baseline —
/// <c>0</c>, or FS-06 §7's shift off it for a super/subscript run. FS-06 §6 closes by saying that
/// rotated text is not handled here and that "FS-06's contract is to shape horizontally and hand
/// back glyphs + metrics" — so the consumer that turns these into page coordinates is <b>FS-03</b>,
/// which owns the cell rect, the text insets, the horizontal and vertical alignment and the
/// baseline, and for rotated text the coordinate mechanism of FS-08. Translating an op is adding the
/// segment origin to <c>XPt</c> and the baseline to <c>YBaselinePt</c>; nothing else about an op
/// changes, and a §7 shift survives that addition because it is already relative.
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
        IReadOnlyList<RunPlacement> runPlacements,
        double advancePt,
        int missingGlyphCount,
        bool containsRightToLeft,
        IReadOnlyList<ShapedRun> runs)
    {
        Ops = ops;
        RunAdvancesPt = runAdvancesPt;
        RunPlacements = runPlacements;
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

    /// <summary>
    /// The size and baseline each styled run was drawn at — FS-06 §7 applied, in the caller's own
    /// order.
    /// </summary>
    /// <remarks>
    /// Index-aligned with the styled runs the caller passed, like <see cref="RunAdvancesPt"/>, and
    /// filled for every one of them: a placement is a function of the run's <c>vertAlign</c> and its
    /// size alone, so a run that filtering emptied still has the one it would have been drawn at
    /// rather than a hole its reader has to interpret. FS-06 §8 is the consumer §7's last bullet
    /// names.
    /// </remarks>
    public IReadOnlyList<RunPlacement> RunPlacements { get; }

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

    /// <summary>
    /// How far apart the letters of a word are drawn at most, in parts of their size. A reader of the PDF sees a blank
    /// between two letters by the gap alone: pdf.js from 0.102, pdfium from half the font's own blank, which is 0.11 in
    /// the narrowest of the bundled ones, MuPDF from 0.15 (measured). Xpdf does it from 0.07
    /// where a word stands alone in its line; that is not followed, because the word would be too narrow beside Excel's.
    /// </summary>
    internal const double WidestLetterGap = 0.09;

    /// <summary>The same glyphs with every word as wide as asked: they move apart or together, each by the same.</summary>
    /// <param name="widthPt">
    /// The width in points of a word or of one space, from the index of its styled run, the id of the face it was shaped
    /// with and its characters; <see langword="null"/> leaves it as it is.
    /// </param>
    /// <param name="before">
    /// Letters never stand so far apart that a word falls to pieces in a PDF reader. What a word then lacks of the width
    /// asked for stays free beside it, and this is the part of it in front of the word: 0 for text that is set against the
    /// left, 1 against the right, a half in the middle.
    /// </param>
    /// <param name="goesOn">
    /// Whether Excel draws the styled run of an index and the one behind it as one, so that the second follows the drawn letters
    /// of the first; <see langword="null"/>: it draws each by itself.
    /// </param>
    /// <returns>The line; this one where nothing changes, and for text that is read from the right.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="widthPt"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Excel counts the advance of a character in whole pixels of the printer, so its words are not as wide as the font's. The pairs
    /// beside a sign (FS-06 §6 step 5) make a word narrower than that, and nothing else: the run behind it, and the end of the
    /// line, stand where they would without them (measured).
    /// </remarks>
    public ShapedLine WithWordWidths(Func<int, int, string, double?> widthPt, double before, Func<int, bool>? goesOn = null)
    {
        ArgumentNullException.ThrowIfNull(widthPt);
        if (ContainsRightToLeft || Runs.Count == 0)
        {
            return this;
        }

        IrGlyph[][] glyphs = [.. Runs.Select(static run => run.Op.Glyphs.ToArray())];
        double[] leads = new double[Runs.Count];

        // The word that is being laid out: its first letter, its last glyph so far, and what it lacks. It may go on in
        // the next run, in another font or colour.
        (int Run, int Glyph)? word = null;
        (int Run, int Glyph) end = default;
        double lackPt = 0.0;

        for (int index = 0; index < Runs.Count; index++)
        {
            ShapedRun run = Runs[index];
            for (int first = 0; first < run.Clusters.Count;)
            {
                int next = first + 1;
                bool space = IsSpace(run, first);
                while (next < run.Clusters.Count && !space && !IsSpace(run, next))
                {
                    next++;
                }

                if (space)
                {
                    CloseWord();
                }

                ShapedCluster last = run.Clusters[next - 1];
                int start = run.Clusters[first].TextStart;
                int firstGlyph = run.Clusters[first].FirstGlyph;
                int endGlyph = last.FirstGlyph + last.GlyphCount;
                double own = 0.0;
                double pairs = 0.0;
                for (int glyph = firstGlyph; glyph < endGlyph; glyph++)
                {
                    own += glyphs[index][glyph].AdvPt;
                    pairs += run.PairsPt?[glyph] ?? 0.0;
                }

                double? wanted = widthPt(run.StyledRunIndex, run.Font.IrFontId, run.Text[start..(last.TextStart + last.TextLength)]) + pairs;
                if (wanted is double asked)
                {
                    double each = (asked - own) / (next - first);
                    double drawn = space ? each : Math.Min(each, WidestLetterGap * run.Op.SizePt);
                    lackPt += (each - drawn) * (next - first);
                    for (int at = first; at < next; at++)
                    {
                        int glyph = run.Clusters[at].FirstGlyph + run.Clusters[at].GlyphCount - 1;
                        glyphs[index][glyph] = glyphs[index][glyph] with { AdvPt = glyphs[index][glyph].AdvPt + drawn };
                    }
                }

                if (!space)
                {
                    word ??= (index, firstGlyph);
                    end = (index, endGlyph - 1);
                }

                first = next;
            }
        }

        CloseWord();

        var ops = new List<IrTextOp>(Runs.Count);
        var runs = new List<ShapedRun>(Runs.Count);
        double[] advances = new double[RunAdvancesPt.Count];
        double pen = 0.0;
        double pairsPt = 0.0;
        for (int index = 0; index < Runs.Count; index++)
        {
            ShapedRun run = Runs[index];
            IrTextOp op = run.Op with { XPt = pen + leads[index], Glyphs = glyphs[index] };
            double advance = leads[index] + glyphs[index].Sum(static glyph => glyph.AdvPt);
            pairsPt += run.PairsPt?.Sum() ?? 0.0;
            if (index + 1 == Runs.Count || (Runs[index + 1].StyledRunIndex != run.StyledRunIndex && goesOn?.Invoke(run.StyledRunIndex) != true))
            {
                advance -= pairsPt;
                pairsPt = 0.0;
            }

            advances[run.StyledRunIndex] += advance;
            pen += advance;
            ops.Add(op);
            runs.Add(new ShapedRun(run.StyledRunIndex, run.Font, op, run.Clusters, run.PairsPt));
        }

        return new ShapedLine(ops, advances, RunPlacements, pen, MissingGlyphCount, ContainsRightToLeft, runs);

        void CloseWord()
        {
            if (word is { } from && lackPt > 0.0)
            {
                if (from.Glyph > 0)
                {
                    IrGlyph blank = glyphs[from.Run][from.Glyph - 1];
                    glyphs[from.Run][from.Glyph - 1] = blank with { AdvPt = blank.AdvPt + (lackPt * before) };
                }
                else
                {
                    leads[from.Run] = lackPt * before;
                }

                IrGlyph letter = glyphs[end.Run][end.Glyph];
                glyphs[end.Run][end.Glyph] = letter with { AdvPt = letter.AdvPt + (lackPt * (1.0 - before)) };
            }

            word = null;
            lackPt = 0.0;
        }
    }

    /// <summary>How many gaps the line has: spaces side by side are one.</summary>
    /// <param name="atTheEnd">Whether the one that ends the line counts.</param>
    /// <returns>The number of gaps, the one in front of the first word among them.</returns>
    public int GapCount(bool atTheEnd) => Gaps(atTheEnd).Count;

    /// <summary>The same line with its gaps wider, each by the same whatever the number of its spaces.</summary>
    /// <param name="eachPt">What each gap gains, in points.</param>
    /// <param name="atTheEnd">Whether the one that ends the line is widened too.</param>
    /// <returns>The line; this one where nothing changes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="eachPt"/> is negative or no finite number.</exception>
    /// <remarks>So Excel stretches a justified line: over every gap of it, the one in front of its first word too (FS-03 §8.2).</remarks>
    public ShapedLine WithWiderGaps(double eachPt, bool atTheEnd)
    {
        if (!double.IsFinite(eachPt) || eachPt < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(eachPt), eachPt, "A gap gains a finite length that is not negative.");
        }

        List<(int Run, int Cluster)> gaps = Gaps(atTheEnd);
        if (gaps.Count == 0 || eachPt == 0.0)
        {
            return this;
        }

        var ops = new List<IrTextOp>(Runs.Count);
        var runs = new List<ShapedRun>(Runs.Count);
        double[] advances = [.. RunAdvancesPt];
        int widened = 0;
        for (int index = 0; index < Runs.Count; index++)
        {
            ShapedRun run = Runs[index];
            IrGlyph[] glyphs = [.. run.Op.Glyphs];
            int before = widened;
            for (; widened < gaps.Count && gaps[widened].Run == index; widened++)
            {
                ShapedCluster space = run.Clusters[gaps[widened].Cluster];
                int glyph = space.FirstGlyph + space.GlyphCount - 1;
                glyphs[glyph] = glyphs[glyph] with { AdvPt = glyphs[glyph].AdvPt + eachPt };
            }

            IrTextOp op = run.Op with { XPt = run.Op.XPt + (before * eachPt), Glyphs = glyphs };
            advances[run.StyledRunIndex] += (widened - before) * eachPt;
            ops.Add(op);
            runs.Add(new ShapedRun(run.StyledRunIndex, run.Font, op, run.Clusters, run.PairsPt));
        }

        return new ShapedLine(ops, advances, RunPlacements, AdvancePt + (widened * eachPt), MissingGlyphCount, ContainsRightToLeft, runs);
    }

    // The last space of each gap. One that goes on from a run of the text into the next is counted once and widened in both,
    // so that as many at the end of the line are not (measured in Excel).
    private List<(int Run, int Cluster)> Gaps(bool atTheEnd)
    {
        List<(int Run, int Cluster)> places = [];
        int gaps = 0;
        bool open = false;
        for (int run = 0; run < Runs.Count; run++)
        {
            bool seam = run > 0 && Runs[run].StyledRunIndex != Runs[run - 1].StyledRunIndex;
            for (int cluster = 0; cluster < Runs[run].Clusters.Count; cluster++)
            {
                if (!IsSpace(Runs[run], cluster))
                {
                    open = false;
                }
                else if (open && !(seam && cluster == 0))
                {
                    places[^1] = (run, cluster);
                }
                else
                {
                    places.Add((run, cluster));
                    gaps += open ? 0 : 1;
                    open = true;
                }
            }
        }

        return places[..(open && !atTheEnd ? gaps - 1 : gaps)];
    }

    /// <summary>The words of the line without the spaces round them, each where it stands in this line.</summary>
    /// <returns>One line for each stretch without a space.</returns>
    /// <remarks>Excel draws the rules of a stretched line under its words and not under the spaces (FS-03 §8.2).</remarks>
    public IReadOnlyList<ShapedLine> Words()
    {
        List<ShapedLine> words = [];
        List<ShapedRun> word = [];
        foreach (ShapedRun run in Runs)
        {
            double pen = run.Op.XPt;
            int first = 0;
            for (int cluster = 0; cluster <= run.Clusters.Count; cluster++)
            {
                bool space = cluster < run.Clusters.Count && IsSpace(run, cluster);
                if (cluster < run.Clusters.Count && !space)
                {
                    continue;
                }

                if (cluster > first)
                {
                    word.Add(Part(run, first, cluster, pen));
                    pen += AdvanceOf(run, first, cluster);
                }

                if (space)
                {
                    Close();
                    pen += AdvanceOf(run, cluster, cluster + 1);
                    first = cluster + 1;
                }
            }
        }

        Close();
        return words;

        void Close()
        {
            if (word.Count == 0)
            {
                return;
            }

            double[] advances = new double[RunAdvancesPt.Count];
            foreach (ShapedRun part in word)
            {
                advances[part.StyledRunIndex] += AdvanceOf(part, 0, part.Clusters.Count);
            }

            words.Add(new ShapedLine(
                [.. word.Select(static part => part.Op)],
                advances,
                RunPlacements,
                advances.Sum(),
                missingGlyphCount: 0,
                ContainsRightToLeft,
                word));
            word = [];
        }

        static double AdvanceOf(ShapedRun run, int first, int end)
        {
            double advance = 0.0;
            for (int cluster = first; cluster < end; cluster++)
            {
                ShapedCluster at = run.Clusters[cluster];
                for (int glyph = at.FirstGlyph; glyph < at.FirstGlyph + at.GlyphCount; glyph++)
                {
                    advance += run.Op.Glyphs[glyph].AdvPt;
                }
            }

            return advance;
        }

        static ShapedRun Part(ShapedRun run, int first, int end, double penPt)
        {
            ShapedCluster last = run.Clusters[end - 1];
            int text = run.Clusters[first].TextStart;
            int glyph = run.Clusters[first].FirstGlyph;
            IrTextOp op = run.Op with
            {
                XPt = penPt,
                Unicode = run.Text[text..(last.TextStart + last.TextLength)],
                Glyphs = [.. run.Op.Glyphs.Skip(glyph).Take(last.FirstGlyph + last.GlyphCount - glyph)],
            };
            return new ShapedRun(
                run.StyledRunIndex,
                run.Font,
                op,
                [
                    .. run.Clusters.Skip(first).Take(end - first).Select(part =>
                        part with { TextStart = part.TextStart - text, FirstGlyph = part.FirstGlyph - glyph }),
                ],
                run.PairsPt is { } pairs ? [.. pairs.Skip(glyph).Take(op.Glyphs.Count)] : null);
        }
    }

    private static bool IsSpace(ShapedRun run, int cluster) => run.Text[run.Clusters[cluster].TextStart] == ' ';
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
    /// emitted for it (FS-06 §6.3). FS-03 §8.2 asks: such a cell changes how Excel stretches the lines after it.
    /// </summary>
    public bool ContainsRightToLeft { get; }

    /// <summary>The cell with other lines in place of its own.</summary>
    /// <param name="line">What stands for a line, from its index and the line.</param>
    /// <returns>The cell.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
    public ShapedCell WithLines(Func<int, ShapedLine, ShapedLine> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new ShapedCell([.. Lines.Select((shaped, index) => line(index, shaped))], MissingGlyphCount, ContainsRightToLeft);
    }
}
