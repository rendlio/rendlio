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
/// Where the points of a flattened outline go: the frame a caller laid its ops out in, mapped onto
/// the frame it emits in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two callers, one plumbing.</b> FS-03 §8.6 step 5 turns an angled cell and FS-19 §7.5 turns a
/// shape's text body, and both do it by the same route — FS-06 §13's outline of every glyph the
/// shaper placed, each point moved and then mapped, one <c>fillPath</c> per run. What differs is the
/// frame: a cell's block is placed by step 3's <see cref="RotatedPlacement"/>
/// (<see cref="CellBlockFrame"/>), and a text body by the shape's own composed transform
/// (<see cref="ShapeTextFrame"/>). So the frame is the seam, and what becomes of a glyph and of a rule
/// rect is <see cref="RotatedRuns"/>' alone; which of a body's letters a page is given, where the body
/// stands on several pages, is <see cref="TurnedText"/>'s.
/// </para>
/// <para>
/// <b>Two members, because the cell's arithmetic is kept exactly.</b> A glyph point is
/// <see cref="Map"/> of <c>point + Offset(origin)</c> and a rule rect's corners are <see cref="Map"/>
/// of <c>Offset(corner) + side</c> — the additions in the order §8.6's flattening has always made
/// them, so the angled cells' goldens are the same doubles whichever frame type carried them.
/// </para>
/// </remarks>
internal interface IOutlineFrame
{
    /// <summary>
    /// A position of the caller's own frame — a glyph's origin, or a rule rect's corner — as the
    /// offset <see cref="Map"/> reads it.
    /// </summary>
    /// <param name="xPt">The position's <c>x</c>, in the caller's frame, in points.</param>
    /// <param name="yPt">Its <c>y</c>.</param>
    /// <returns>The offset, in the frame <see cref="Map"/> takes.</returns>
    public (double XPt, double YPt) Offset(double xPt, double yPt);

    /// <summary>One point of the offset frame, mapped into the frame the ops are emitted in.</summary>
    /// <param name="xPt">The point's <c>x</c>, in points.</param>
    /// <param name="yPt">Its <c>y</c>.</param>
    /// <returns>The mapped point.</returns>
    public (double XPt, double YPt) Map(double xPt, double yPt);
}

/// <summary>
/// FS-03 §8.6's frame: cell-local points moved into the unrotated block and put through step 3's
/// transform.
/// </summary>
/// <param name="Placement">Step 3's transform, anchored where §8.2/§8.3 put the rotated box.</param>
/// <param name="BlockLeftPt">Where the unrotated block's left edge sits, cell-local, in points.</param>
/// <param name="BlockTopPt">Where its top edge sits — §8.3's block top, in points.</param>
internal readonly record struct CellBlockFrame(
    RotatedPlacement Placement,
    double BlockLeftPt,
    double BlockTopPt) : IOutlineFrame
{
    /// <inheritdoc/>
    public (double XPt, double YPt) Offset(double xPt, double yPt) => (xPt - BlockLeftPt, yPt - BlockTopPt);

    /// <inheritdoc/>
    public (double XPt, double YPt) Map(double xPt, double yPt) => Placement.Map(xPt, yPt);
}

/// <summary>
/// FS-19 §7.5's frame: a text body's own points put through the transform that turns it — the
/// shape's, composed with the body's own rotation — and nothing subtracted first.
/// </summary>
/// <param name="Transform">The body's composed transform, body-local points to sheet points.</param>
/// <remarks>
/// <see cref="Map"/> is <see cref="ShapeTransform.Apply"/> — the per-point map
/// <see cref="PathTransform"/> applies to a shape's outline — so a turned shape's text and the
/// outline around it are put on the page by one arithmetic.
/// </remarks>
internal readonly record struct ShapeTextFrame(ShapeTransform Transform) : IOutlineFrame
{
    /// <inheritdoc/>
    public (double XPt, double YPt) Offset(double xPt, double yPt) => (xPt, yPt);

    /// <inheritdoc/>
    public (double XPt, double YPt) Map(double xPt, double yPt) => Transform.Apply(xPt, yPt);
}

/// <summary>
/// FS-03 §8.6 step 5: an angled cell's ops with step 3's transform baked into their coordinates —
/// glyph outlines as <c>fillPath</c>, because the IR carries no transform (FS-08 §3.2). The letters of a
/// shape that are drawn as outlines (FS-19 §7.7) take the same route through
/// <see cref="Flatten{TFrame}(IReadOnlyList{IrOp}, TFrame, CellFonts, IrRect?, Action, Func{ResolvedFont, double})"/>,
/// and a turned body (§7.5) letter by letter through <see cref="Add{TFrame}"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The frame.</b> The ops arrive in the cell-local space §8.2/§8.3 placed them in, and
/// <see cref="RotatedPlacement.Map"/> takes points of the <em>unrotated block</em> — so every
/// coordinate is moved into block-local space first, by subtracting where the block's top-left
/// corner sits, and then mapped. The two subtractions are the caller's to supply because they are
/// §8.6 step 1's block and not this type's: <c>blockLeftPt</c> is where the widest line starts and
/// <c>blockTopPt</c> is §8.3's block top. A text body states its frame whole instead
/// (<see cref="ShapeTextFrame"/>), and <see cref="IOutlineFrame"/> is what lets the two share the
/// walk.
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
/// <b>FS-06 §8's rules turn with the block, as in Excel (measured).</b> A decoration arrives as a
/// <c>fillRect</c> in the same cell-local frame, and its four corners go through the same
/// <see cref="RotatedPlacement.Map"/>, which makes it a <c>fillPath</c> of four corners.
/// </para>
/// <para>
/// Pure: a function of its arguments and of the face's own bytes — no state, no culture, no clock
/// (FS-03 §1, FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class RotatedRuns
{
    /// <summary>No letter reaches further from its origin than its advance and this share of its size.</summary>
    private const double LetterEm = 3.0;

    /// <summary>How many letters are outlined between two looks at the run's limits: several megabytes of paths.</summary>
    private const int CheckpointInterval = 1_000;

    /// <summary>Flattens one angled cell's ops.</summary>
    /// <param name="ops">The cell's ops as §8.2 and FS-06 §8 produced them, cell-local.</param>
    /// <param name="placement">Step 3's transform, anchored where §8.2/§8.3 put the rotated box.</param>
    /// <param name="blockLeftPt">Where the unrotated block's left edge sits, cell-local, in points.</param>
    /// <param name="blockTopPt">Where its top edge sits — §8.3's block top, in points.</param>
    /// <param name="fonts">The pass's font seam, for FS-06 §13's outline service per font id.</param>
    /// <param name="shown">What the page shows; letters far outside it are left out. <see langword="null"/> for all of them.</param>
    /// <returns>The flattened cell.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The cell emitted an op kind §8 does not produce — the same refusal
    /// <see cref="ContentGeometry.Translate"/> makes about the same two kinds.
    /// </exception>
    internal static RotatedContent Flatten(
        IReadOnlyList<IrOp> ops,
        RotatedPlacement placement,
        double blockLeftPt,
        double blockTopPt,
        CellFonts fonts,
        IrRect? shown = null) =>
        Flatten(ops, new CellBlockFrame(placement, blockLeftPt, blockTopPt), fonts, shown);

    /// <summary>
    /// Flattens ops laid out in any frame <see cref="IOutlineFrame"/> can map — §8.6 step 5's walk,
    /// asked for by FS-19 §7.7's letters as well as by an angled cell.
    /// </summary>
    /// <typeparam name="TFrame">The frame's type — a struct, so the map is not boxed per point.</typeparam>
    /// <param name="ops">The ops, as FS-06 §6 and §8 produced them, in the frame's own coordinates.</param>
    /// <param name="frame">Where their points go.</param>
    /// <param name="fonts">The pass's font seam, for FS-06 §13's outline service per font id.</param>
    /// <param name="shown">What the page shows; letters far outside it are left out. <see langword="null"/> for all of them.</param>
    /// <param name="checkpoint">Called every so many letters (FS-12 §6), or <see langword="null"/>.</param>
    /// <param name="slant">
    /// How far the letters of a face lean, as a share of their height, or null where they stand as the face has them. An
    /// outline does not get the slant that the back-ends give a text whose face has no italic (FS-06 §14.2), so whoever
    /// turns a text into outlines says it. An angled cell does not: Excel leans those letters too, but sets them further
    /// back, and with the one without the other a cell is farther from Excel's than upright (measured).
    /// </param>
    /// <returns>The flattened ops.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An op is neither a <c>text</c> nor a <c>fillRect</c> — the two kinds FS-06 §6 and §8 produce.
    /// </exception>
    internal static RotatedContent Flatten<TFrame>(
        IReadOnlyList<IrOp> ops,
        TFrame frame,
        CellFonts fonts,
        IrRect? shown = null,
        Action? checkpoint = null,
        Func<ResolvedFont, double>? slant = null)
        where TFrame : struct, IOutlineFrame
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(fonts);

        List<IrOp> flattened = new(ops.Count);
        int runs = 0;
        int seen = 0;

        foreach (IrOp op in ops)
        {
            switch (op)
            {
                case IrTextOp text:
                    seen += text.Glyphs.Count;
                    if (seen >= CheckpointInterval)
                    {
                        seen = 0;
                        checkpoint?.Invoke();
                    }

                    double lean = slant?.Invoke(fonts.FaceOf(text.FontId)) ?? 0.0;
                    List<IrPathSeg> path = Run(text, fonts.OutlinesOf(text.FontId), frame, lean, shown, out bool beside);
                    if (path.Count > 0)
                    {
                        // Nonzero because the contours come back in the record's own order and
                        // direction (GlyphOutlineSource's remarks): an even-odd fill would hollow
                        // out every counter that overlaps its outer contour.
                        flattened.Add(new IrFillPathOp(path, text.Rgba, IrFillRule.Nonzero));
                    }

                    runs += path.Count > 0 || beside ? 1 : 0;

                    // A run of nothing but spaces has no ink and emits no op — FS-08 §3.1 has no
                    // empty path and IrValidator refuses one — so it is not a run "emitted as
                    // outlines" and neither W3017 nor FS-19's W4208 counts it.
                    break;

                case IrFillRectOp rect:
                    flattened.Add(new IrFillPathOp(
                        Quadrilateral(rect.Rect, frame),
                        rect.Rgba,
                        IrFillRule.Nonzero));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Text content is text and FS-06 §8's decoration rects; {op.Op} is neither.");
            }
        }

        return new RotatedContent(flattened, runs);
    }

    /// <summary>One text run as the path its glyphs draw, turned.</summary>
    /// <typeparam name="TFrame">The frame's type.</typeparam>
    /// <param name="text">The run, in the frame's own coordinates.</param>
    /// <param name="outlines">FS-06 §13's service for the run's face.</param>
    /// <param name="frame">Where its points go.</param>
    /// <param name="lean">How far its letters lean, as a share of their height.</param>
    /// <param name="shown">What the page shows, or <see langword="null"/>.</param>
    /// <param name="beside">Whether letters with ink were left out.</param>
    /// <returns>The run's segments, in paint order; empty for a run with no ink on the page.</returns>
    /// <remarks>
    /// The glyph origins are <see cref="GlyphPlacement"/>'s — FS-07 §4's
    /// <c>xAbs_k = x + Σ_{i&lt;k} adv_i + dx_k</c> — rather than a walk written here, so a rotated run
    /// and the upright run it replaces put glyph <em>k</em> in the same place before the turn. That
    /// helper is the family's one spelling of the formula and its remarks name the two ways a second
    /// one goes wrong.
    /// </remarks>
    private static List<IrPathSeg> Run<TFrame>(
        IrTextOp text, GlyphOutlineSource outlines, TFrame frame, double lean, IrRect? shown, out bool beside)
        where TFrame : struct, IOutlineFrame
    {
        List<IrPathSeg> path = [];
        GlyphOrigin[] origins = GlyphPlacement.Resolve(text);
        beside = false;

        for (int at = 0; at < origins.Length; at++)
        {
            if (shown is IrRect window && IsBeside(window, frame, origins[at], text.Glyphs[at].AdvPt + (LetterEm * text.SizePt)))
            {
                beside = beside || outlines.Outline(text.Glyphs[at].Gid, text.SizePt).Count > 0;
                continue;
            }

            IReadOnlyList<IrPathSeg> glyph = outlines.Outline(text.Glyphs[at].Gid, text.SizePt);
            if (glyph.Count == 0)
            {
                continue;
            }

            Add(path, glyph, origins[at], frame, lean);
        }

        return path;
    }

    /// <summary>Adds one letter's outline to a path, turned.</summary>
    /// <typeparam name="TFrame">The frame's type.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="glyph">The outline, with the glyph's origin at <c>(0, 0)</c>.</param>
    /// <param name="origin">Where the glyph was placed, in the frame's own coordinates.</param>
    /// <param name="frame">Where its points go.</param>
    /// <param name="lean">How far it leans, as a share of its height.</param>
    internal static void Add<TFrame>(
        List<IrPathSeg> path, IReadOnlyList<IrPathSeg> glyph, GlyphOrigin origin, TFrame frame, double lean)
        where TFrame : struct, IOutlineFrame
    {
        // The outline's own origin is the glyph's, so the offset of every one of its points is
        // where that glyph was placed — less where a cell's block starts, for §8.6's frame.
        (double dxPt, double dyPt) = frame.Offset(origin.XPt, origin.YPt);

        foreach (IrPathSeg segment in glyph)
        {
            path.Add(Mapped(segment, frame, dxPt, dyPt, lean));
        }
    }

    /// <summary>Whether a letter stands outside of what the page shows, with all its ink.</summary>
    private static bool IsBeside<TFrame>(IrRect window, TFrame frame, GlyphOrigin origin, double reachPt)
        where TFrame : struct, IOutlineFrame
    {
        (double dxPt, double dyPt) = frame.Offset(origin.XPt, origin.YPt);
        (double xPt, double yPt) = frame.Map(dxPt, dyPt);
        return xPt < window.X - reachPt
            || xPt > window.X + window.W + reachPt
            || yPt < window.Y - reachPt
            || yPt > window.Y + window.H + reachPt;
    }

    /// <summary>One path segment with every point moved by the glyph's offset and then mapped.</summary>
    /// <typeparam name="TFrame">The frame's type.</typeparam>
    /// <param name="segment">The segment, with the glyph's origin at <c>(0, 0)</c>.</param>
    /// <param name="frame">Where its points go.</param>
    /// <param name="dxPt">The glyph's offset x.</param>
    /// <param name="dyPt">Its offset y.</param>
    /// <param name="lean">How far the glyph leans, as a share of its height: about its origin, which stays.</param>
    /// <returns>The segment in the frame the ops are emitted in.</returns>
    /// <remarks>
    /// The arguments are walked in pairs, which is FS-08 §3.1's whole path language: <c>M</c> and
    /// <c>L</c> carry one point, <c>C</c> carries three, and <c>Z</c> carries none — so a loop over
    /// pairs covers all four commands without a switch that a fifth command could fall through.
    /// A fresh array per segment because <see cref="IrPathSeg.Args"/> is mutable and
    /// <see cref="GlyphOutlineSource"/> promises a fresh one per call for exactly this consumer.
    /// </remarks>
    private static IrPathSeg Mapped<TFrame>(IrPathSeg segment, TFrame frame, double dxPt, double dyPt, double lean)
        where TFrame : struct, IOutlineFrame
    {
        double[] source = segment.Args;
        double[] args = new double[source.Length];

        for (int at = 0; at + 1 < source.Length; at += 2)
        {
            (double xPt, double yPt) = frame.Map(source[at] - (lean * source[at + 1]) + dxPt, source[at + 1] + dyPt);
            args[at] = Canonical(xPt);
            args[at + 1] = Canonical(yPt);
        }

        return new IrPathSeg(segment.Cmd, args);
    }

    /// <summary>FS-06 §8's rule rect as the four-sided path the same turn makes of it.</summary>
    /// <typeparam name="TFrame">The frame's type.</typeparam>
    /// <param name="rect">The rect, in the frame's own coordinates.</param>
    /// <param name="frame">Where its corners go.</param>
    /// <returns>The turned rectangle as <c>M L L L Z</c>.</returns>
    /// <remarks>
    /// Corner order is top-left, top-right, bottom-right, bottom-left — one winding for every rect,
    /// which is what makes a decoration's path a function of its rect alone. <c>Z</c> draws the
    /// closing edge, so there is no fourth <c>L</c> back to the start: the spelling
    /// <see cref="GlyphOutlineSource"/> uses for a contour, kept here so one path can hold both.
    /// </remarks>
    internal static List<IrPathSeg> Quadrilateral<TFrame>(IrRect rect, TFrame frame)
        where TFrame : struct, IOutlineFrame
    {
        (double leftPt, double topPt) = frame.Offset(rect.X, rect.Y);
        double rightPt = leftPt + rect.W;
        double bottomPt = topPt + rect.H;

        return
        [
            Corner('M', frame, leftPt, topPt),
            Corner('L', frame, rightPt, topPt),
            Corner('L', frame, rightPt, bottomPt),
            Corner('L', frame, leftPt, bottomPt),
            new IrPathSeg('Z', []),
        ];
    }

    /// <summary>One corner of a rule rect, turned.</summary>
    /// <typeparam name="TFrame">The frame's type.</typeparam>
    /// <param name="command">The path command this corner is drawn with.</param>
    /// <param name="frame">Where the corner goes.</param>
    /// <param name="xPt">The corner's offset x.</param>
    /// <param name="yPt">Its offset y.</param>
    /// <returns>The one-point segment.</returns>
    private static IrPathSeg Corner<TFrame>(char command, TFrame frame, double xPt, double yPt)
        where TFrame : struct, IOutlineFrame
    {
        (double mappedX, double mappedY) = frame.Map(xPt, yPt);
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
/// <b>A cell is the key and a run is the unit.</b> W3017 counts runs, and a run is what FS-06 §6
/// hands back and §8.10 calls "the cell's text runs" — one <c>text</c> op, one colour, one
/// <c>fillPath</c> after step 5. So a two-line angled cell counts two and a cell of one line counts one, while the same cell drawn on three pages still counts what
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
