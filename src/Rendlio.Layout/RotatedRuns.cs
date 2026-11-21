using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §8.6 step 5 made of one angled cell: its ops as <c>fillPath</c>, and how many of its
/// text runs became one.
/// </summary>
/// <param name="Ops">The cell's ops, in paint order, with every <c>text</c> op flattened.</param>
/// <param name="Runs">
/// How many <c>text</c> ops were emitted as outlines — <b>W3017</b>'s <c>{count}</c>, per cell. A run
/// whose every glyph draws nothing emits no op and is not one of them: the row's own sentence is
/// about runs that <em>were</em> emitted as outlines.
/// </param>
internal readonly record struct RotatedContent(IReadOnlyList<IrOp> Ops, int Runs);

/// <summary>
/// FS-03 §8.6 step 5: an angled cell's ops with step 3's transform baked into their coordinates —
/// glyph outlines as <c>fillPath</c>, because the IR carries no transform (FS-08 §3.2).
/// </summary>
/// <remarks>
/// <para>
/// <b>The frame.</b> The ops arrive in the cell-local space §8.2/§8.3 placed them in, and
/// <see cref="RotatedPlacement.Map"/> takes points of the <em>unrotated block</em> — so every
/// coordinate is moved into block-local space first, by subtracting where the block's top-left
/// corner sits, and then mapped. The two subtractions are the caller's to supply because they are
/// §8.6 step 1's block and not this type's: <c>blockLeftPt</c> is where the widest line starts and
/// <c>blockTopPt</c> is §8.3's block top.
/// </para>
/// <para>
/// <b>The outlines are FS-06 §13's and nothing here re-derives one.</b>
/// <see cref="GlyphOutlineSource.Outline"/> already spells FS-08 §3.1's four commands, raises
/// TrueType's quadratics to cubics by the exact identity, drops a record's redundant closing line and
/// normalises a negative zero — three decisions made once, upstream, where the font tables are. This applies a rotation
/// to what comes back and adds no decision of its own. FS-00 §3 R1 and §4 are why: an outline
/// derived in the layout stage would be font-table parsing on the wrong side of the pipeline.
/// </para>
/// <para>
/// <b>A face with no outlines takes the whole cell out.</b>
/// <see cref="CellFonts.OutlinesOf"/> answers <see langword="null"/> for a CFF-flavoured face
/// (FS-06 §13's OPEN-17), and this returns <see langword="null"/> for the cell rather than
/// flattening the runs it can: half an angled cell drawn turned and half drawn upright is a page no
/// reading of §8.6 produces, and a cell that is one deviation is one report entry.
/// <see cref="CellContentLayout"/> records it.
/// </para>
/// <para>
/// <b>FS-06 §8's rules turn with the block — FS-03 OPEN-45.</b> A decoration arrives as a
/// <c>fillRect</c> in the same cell-local frame, and its four corners go through the same
/// <see cref="RotatedPlacement.Map"/>, which makes it the fourth <c>fillPath</c> that row names.
/// The alternative readings are an axis-aligned bar across turned glyphs and no rule at all; the row
/// carries the reasoning and the probe that would close it.
/// </para>
/// <para>
/// Pure: a function of its arguments and of the face's own bytes — no state, no culture, no clock
/// (FS-03 §1, FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class RotatedRuns
{
    /// <summary>Flattens one angled cell's ops, or answers that this cell cannot be flattened.</summary>
    /// <param name="ops">The cell's ops as §8.2 and FS-06 §8 produced them, cell-local.</param>
    /// <param name="placement">Step 3's transform, anchored where §8.2/§8.3 put the rotated box.</param>
    /// <param name="blockLeftPt">Where the unrotated block's left edge sits, cell-local, in points.</param>
    /// <param name="blockTopPt">Where its top edge sits — §8.3's block top, in points.</param>
    /// <param name="fonts">The pass's font seam, for FS-06 §13's outline service per font id.</param>
    /// <returns>
    /// The flattened cell, or <see langword="null"/> when a face behind one of its runs carries no
    /// TrueType outlines.
    /// </returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The cell emitted an op kind §8 does not produce — the same refusal
    /// <see cref="ContentGeometry.Translate"/> makes about the same two kinds.
    /// </exception>
    internal static RotatedContent? Flatten(
        IReadOnlyList<IrOp> ops,
        RotatedPlacement placement,
        double blockLeftPt,
        double blockTopPt,
        CellFonts fonts)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(fonts);

        List<IrOp> flattened = new(ops.Count);
        int runs = 0;

        foreach (IrOp op in ops)
        {
            switch (op)
            {
                case IrTextOp text:
                    GlyphOutlineSource? outlines = fonts.OutlinesOf(text.FontId);
                    if (outlines is null)
                    {
                        return null;
                    }

                    List<IrPathSeg> path = Run(text, outlines, placement, blockLeftPt, blockTopPt);
                    if (path.Count > 0)
                    {
                        // Nonzero because the contours come back in the record's own order and
                        // direction (GlyphOutlineSource's remarks): an even-odd fill would hollow
                        // out every counter that overlaps its outer contour.
                        flattened.Add(new IrFillPathOp(path, text.Rgba, IrFillRule.Nonzero));
                        runs++;
                    }

                    // A run of nothing but spaces has no ink and emits no op — FS-08 §3.1 has no
                    // empty path and IrValidator refuses one — so it is not a run "emitted as
                    // outlines" and W3017 does not count it.
                    break;

                case IrFillRectOp rect:
                    flattened.Add(new IrFillPathOp(
                        Quadrilateral(rect.Rect, placement, blockLeftPt, blockTopPt),
                        rect.Rgba,
                        IrFillRule.Nonzero));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A cell's content is text and FS-06 §8's decoration rects; {op.Op} is neither.");
            }
        }

        return new RotatedContent(flattened, runs);
    }

    /// <summary>One text run as the path its glyphs draw, turned.</summary>
    /// <param name="text">The run, cell-local.</param>
    /// <param name="outlines">FS-06 §13's service for the run's face.</param>
    /// <param name="placement">Step 3's transform.</param>
    /// <param name="blockLeftPt">The block's left edge, cell-local.</param>
    /// <param name="blockTopPt">The block's top edge, cell-local.</param>
    /// <returns>The run's segments, in paint order; empty for a run with no ink.</returns>
    /// <remarks>
    /// The glyph origins are <see cref="GlyphPlacement"/>'s — FS-07 §4's
    /// <c>xAbs_k = x + Σ_{i&lt;k} adv_i + dx_k</c> — rather than a walk written here, so a rotated run
    /// and the upright run it replaces put glyph <em>k</em> in the same place before the turn. That
    /// helper is the family's one spelling of the formula and its remarks name the two ways a second
    /// one goes wrong.
    /// </remarks>
    private static List<IrPathSeg> Run(
        IrTextOp text,
        GlyphOutlineSource outlines,
        RotatedPlacement placement,
        double blockLeftPt,
        double blockTopPt)
    {
        List<IrPathSeg> path = [];
        GlyphOrigin[] origins = GlyphPlacement.Resolve(text);

        for (int at = 0; at < origins.Length; at++)
        {
            IReadOnlyList<IrPathSeg> glyph = outlines.Outline(text.Glyphs[at].Gid, text.SizePt);
            if (glyph.Count == 0)
            {
                continue;
            }

            // The outline's own origin is the glyph's, so the block-local offset of every one of its
            // points is where that glyph was placed, less where the block starts.
            double dxPt = origins[at].XPt - blockLeftPt;
            double dyPt = origins[at].YPt - blockTopPt;

            foreach (IrPathSeg segment in glyph)
            {
                path.Add(Mapped(segment, placement, dxPt, dyPt));
            }
        }

        return path;
    }

    /// <summary>One path segment with every point moved into block-local space and then turned.</summary>
    /// <param name="segment">The segment, with the glyph's origin at <c>(0, 0)</c>.</param>
    /// <param name="placement">Step 3's transform.</param>
    /// <param name="dxPt">The glyph's block-local x.</param>
    /// <param name="dyPt">Its block-local y.</param>
    /// <returns>The segment in cell-local sheet space.</returns>
    /// <remarks>
    /// The arguments are walked in pairs, which is FS-08 §3.1's whole path language: <c>M</c> and
    /// <c>L</c> carry one point, <c>C</c> carries three, and <c>Z</c> carries none — so a loop over
    /// pairs covers all four commands without a switch that a fifth command could fall through.
    /// A fresh array per segment because <see cref="IrPathSeg.Args"/> is mutable and
    /// <see cref="GlyphOutlineSource"/> promises a fresh one per call for exactly this consumer.
    /// </remarks>
    private static IrPathSeg Mapped(IrPathSeg segment, RotatedPlacement placement, double dxPt, double dyPt)
    {
        double[] source = segment.Args;
        double[] args = new double[source.Length];

        for (int at = 0; at + 1 < source.Length; at += 2)
        {
            (double xPt, double yPt) = placement.Map(source[at] + dxPt, source[at + 1] + dyPt);
            args[at] = Canonical(xPt);
            args[at + 1] = Canonical(yPt);
        }

        return new IrPathSeg(segment.Cmd, args);
    }

    /// <summary>FS-06 §8's rule rect as the four-sided path the same turn makes of it.</summary>
    /// <param name="rect">The rect, cell-local.</param>
    /// <param name="placement">Step 3's transform.</param>
    /// <param name="blockLeftPt">The block's left edge, cell-local.</param>
    /// <param name="blockTopPt">The block's top edge, cell-local.</param>
    /// <returns>The turned rectangle as <c>M L L L Z</c>.</returns>
    /// <remarks>
    /// Corner order is top-left, top-right, bottom-right, bottom-left — one winding for every rect,
    /// which is what makes a decoration's path a function of its rect alone. <c>Z</c> draws the
    /// closing edge, so there is no fourth <c>L</c> back to the start: the spelling
    /// <see cref="GlyphOutlineSource"/> uses for a contour, kept here so one path can hold both.
    /// </remarks>
    private static List<IrPathSeg> Quadrilateral(
        IrRect rect,
        RotatedPlacement placement,
        double blockLeftPt,
        double blockTopPt)
    {
        double leftPt = rect.X - blockLeftPt;
        double topPt = rect.Y - blockTopPt;
        double rightPt = leftPt + rect.W;
        double bottomPt = topPt + rect.H;

        return
        [
            Corner('M', placement, leftPt, topPt),
            Corner('L', placement, rightPt, topPt),
            Corner('L', placement, rightPt, bottomPt),
            Corner('L', placement, leftPt, bottomPt),
            new IrPathSeg('Z', []),
        ];
    }

    /// <summary>One corner of a rule rect, turned.</summary>
    /// <param name="command">The path command this corner is drawn with.</param>
    /// <param name="placement">Step 3's transform.</param>
    /// <param name="xPt">The corner's block-local x.</param>
    /// <param name="yPt">Its block-local y.</param>
    /// <returns>The one-point segment.</returns>
    private static IrPathSeg Corner(char command, RotatedPlacement placement, double xPt, double yPt)
    {
        (double mappedX, double mappedY) = placement.Map(xPt, yPt);
        return new IrPathSeg(command, [Canonical(mappedX), Canonical(mappedY)]);
    }

    /// <summary>
    /// One emitted coordinate, with a negative zero normalised to a positive one — the invariant
    /// <see cref="GlyphOutlineSource"/> holds for what it hands over, held again for what the turn
    /// makes of it.
    /// </summary>
    /// <param name="valuePt">The coordinate in points.</param>
    /// <returns>The coordinate, never a <c>-0</c>.</returns>
    /// <remarks>
    /// The producer's guarantee does not survive a rotation: <c>y·cos θ − x·sin θ</c> is <c>-0</c>
    /// whenever both terms are, which happens at every point of a glyph sitting on the block's
    /// origin. Both serializers below this normalise (FS-08 §6's <c>CanonicalJsonBuilder</c> and
    /// <c>PdfOperands</c>), so this is for the value before either is reached — a run's IR is
    /// compared against a second run's to show it is a pure function of its input (FS-00 §3 R4), and
    /// <c>-0</c> surviving into such a comparison is a difference where there is none.
    /// </remarks>
    private static double Canonical(double valuePt) => valuePt == 0.0 ? 0.0 : valuePt;
}

/// <summary>
/// FS-03 §16's <b>W3017</b> at the cadence its own row states — once per sheet, with the count of
/// the rotated text runs that sheet emitted as outlines.
/// </summary>
/// <remarks>
/// <para>
/// <b>The cadence is the whole reason this type exists.</b> The cell pass runs per cell <em>and per
/// page</em>: §6.1's repeated title band lays one sheet row out again on every page that repeats it,
/// and §8.9's merged range is drawn by every page its union reaches. A counter incremented where the
/// ops are emitted would therefore report a number that depends on how the sheet paginated. §8.9's
/// own paragraph settles it for W3013 in so many words — "a cardinality cannot depend on how many
/// pages then draw the range" — and this row is worded over the <em>sheet</em>, so the same reading
/// applies: a cell is counted once for the sheet, by its reference, however many pages draw it.
/// </para>
/// <para>
/// <b>A cell is the key and a run is the unit.</b> W3017's text is "{count} rotated text runs emitted
/// as outlines", and a run is what FS-06 §6 hands back and §8.10 calls "the cell's text runs" — one
/// <c>text</c> op, one colour, one <c>fillPath</c> after step 5. So a two-line angled cell counts
/// two and a cell of one line counts one, while the same cell drawn on three pages still counts what
/// it counted on the first. That also makes the number a reading of the page rather than a second
/// spelling of <c>F-LAY-rotation</c>'s occurrence count, which is per cell and is recorded beside it.
/// </para>
/// <para>
/// <b>Keyed by sheet, flushed by sheet.</b> <see cref="PageContent"/> is per conversion (its own
/// remarks say why), so this cannot be a field reset by a constructor the way
/// <see cref="MergeLayout"/>'s records are; the engine flushes each sheet after its last page, beside
/// §7's, §9's and §8.9's layers, and the bucket is dropped as it goes.
/// </para>
/// <para>
/// Not thread-safe, and not shared: one instance per conversion, used by the single-threaded layout
/// walk.
/// </para>
/// </remarks>
internal sealed class RotatedRunLedger
{
    private readonly Dictionary<string, SheetTally> _sheets = new(StringComparer.Ordinal);

    /// <summary>Records what one angled cell emitted, once however many pages draw that cell.</summary>
    /// <param name="sheetName">The sheet the cell is on.</param>
    /// <param name="cellRef">The cell, in A1 notation — the key that makes a repeat idempotent.</param>
    /// <param name="runs">How many of its text runs became <c>fillPath</c> ops.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="runs"/> is negative.</exception>
    internal void Record(string sheetName, string cellRef, int runs)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ArgumentNullException.ThrowIfNull(cellRef);
        ArgumentOutOfRangeException.ThrowIfNegative(runs);

        if (!_sheets.TryGetValue(sheetName, out SheetTally? tally))
        {
            tally = new SheetTally();
            _sheets.Add(sheetName, tally);
        }

        // The second drawing of one cell adds nothing. It is the same cell laid out again — the pass
        // is pure over its site, so it emitted the same runs — and the set is what makes saying so
        // cost one lookup rather than a comparison of two op lists.
        if (tally.Cells.Add(cellRef))
        {
            tally.Runs += runs;
        }
    }

    /// <summary>Writes the sheet's <b>W3017</b>, if it drew any, and forgets the sheet.</summary>
    /// <param name="report">The run's accumulator.</param>
    /// <param name="sheetName">The sheet whose pages have all been drawn.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// A sheet that drew no angled cell raises nothing: FS-03 §16's row is about runs that were
    /// emitted as outlines, and a warning saying zero of them were would be a row about an absence.
    /// The bucket is removed as it is written, so a second flush of one sheet cannot double it.
    /// </remarks>
    internal void Report(ReportBuilder report, string sheetName)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(sheetName);

        if (!_sheets.Remove(sheetName, out SheetTally? tally) || tally.Runs == 0)
        {
            return;
        }

        report.Warn(
            LayoutWarnings.RotatedRunsOutlined,
            LayoutWarnings.Severity(LayoutWarnings.RotatedRunsOutlined),
            [tally.Runs],
            ReportLocation.ForSheet(sheetName));
    }

    /// <summary>One sheet's angled cells and the runs they emitted.</summary>
    private sealed class SheetTally
    {
        /// <summary>The cells counted so far, by A1 reference.</summary>
        internal HashSet<string> Cells { get; } = new(StringComparer.Ordinal);

        /// <summary>The sum of their run counts.</summary>
        internal int Runs { get; set; }
    }
}
