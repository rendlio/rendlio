using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §8: underline and strikethrough over shaped runs, as <c>fillRect</c> ops after the
/// <c>text</c> ops they decorate.
/// </summary>
/// <remarks>
/// <para>
/// <b>A second stage over FS-06 §6's output, not a branch inside it.</b> §6's input tuple carries
/// <c>underline</c> and <c>strike</c>, but placing glyphs needs neither, and what §8 draws from is
/// exactly what §6 hands back: <see cref="ShapedLine.RunAdvancesPt"/> for the span,
/// <see cref="ShapedLine.RunPlacements"/> for the size and baseline (the pair §7's last bullet owes
/// this section), and the shaped runs' own faces for the metrics. So the decoration lives here and
/// <see cref="StyledRun"/> stays about text. What the two stages together produce is §6's stated
/// output — "one or more IR <c>TextRun</c> ops plus underline/strike <c>FillRect</c> ops" — and it is
/// this type's return value rather than <see cref="ShapedLine.Ops"/>, which remains the text alone.
/// </para>
/// <para>
/// <b>Paint order is the point of the composition.</b> §8's first sentence is "all decorations are
/// emitted as <c>FillRect</c> ops <b>after</b> the corresponding <c>TextRun</c> (paint order: line
/// over glyph descenders)", and the IR paints ops in list order (FS-08 §3.1) — so the rule sits after
/// the run's ops in the list this returns, and a <c>g</c> or a <c>y</c> whose descender crosses the
/// underline is crossed by the line rather than the other way round. Interleaved per run rather than
/// appended per segment, because "the corresponding <c>TextRun</c>" is a run and not a line: a
/// segment whose second run is underlined and whose third is not would otherwise have the second
/// run's rule painted over the third run's glyphs.
/// </para>
/// <para>
/// <b>The unit is the styled run</b> — the run whose <c>u</c> and <c>strike</c> asked for the
/// decoration — and not the shaped run §6.4 may have cut it into. So one styled run gets one rule
/// spanning <see cref="ShapedLine.RunAdvancesPt"/>, measured from the metrics of the face that drew
/// its first glyph. Which of those two units §8 means, when a fallback hop splits one styled run
/// across two faces, is <b>FS-06 OPEN-15</b>: the split case and a cell whose several runs each ask
/// for an accounting kind are two faces of the one unanswered question, and the reading implemented
/// here is stated in that row.
/// </para>
/// <para>
/// <b>What it does not do.</b> It computes no cell geometry: the accounting span is
/// <see cref="CellContentSpan"/>, which is FS-03's to compute and this front's to consume, and the
/// ops it returns are in the segment's own coordinates like the ones it was given. It reads no font
/// bytes of its own either — the faces are the ones <see cref="TextShaper"/> already resolved and
/// shaped with.
/// </para>
/// <para>
/// <b>Determinism.</b> Nothing here reads the clock, the environment or a random source, every list
/// is built in run order, and the choice between an underline rule and a strikethrough rule is a
/// fixed order rather than a set (<c>DecorationGeometry.Append</c>) — so decorating the same segments
/// twice produces byte-identical IR (FS-00 §3 R4).
/// </para>
/// <para>
/// <b>One instance per conversion.</b> FS-06 §5's metrics are read from the face's own tables on
/// first use and memoised per <c>IrFontId</c>, so a sheet of underlined cells parses each face once
/// rather than once per run. That memo is the only mutable state, and it is what the lock is for;
/// <see cref="ReportBuilder"/> takes its own.
/// </para>
/// </remarks>
public sealed class TextDecorator
{
    private readonly object _gate = new();
    private readonly ReportBuilder _report;
    private readonly Dictionary<int, FontMetrics> _metrics = [];

    /// <summary>Creates the decorator for one conversion.</summary>
    /// <param name="report">
    /// The conversion's report accumulator — the same one <see cref="FontResolver"/> and
    /// <see cref="TextShaper"/> write to, so that a cell's resolution, its glyphs and its rules are
    /// one report.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public TextDecorator(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        _report = report;
    }

    /// <summary>
    /// Decorates one visual line segment that is the whole of its cell (FS-06 §8).
    /// </summary>
    /// <remarks>
    /// The common case, and the shape <see cref="TextShaper.Shape"/> produces. A cell FS-03 wrapped
    /// over several segments goes through
    /// <see cref="DecorateCell(IReadOnlyList{DecoratedSegment}, ReportLocation, CellOccasion)"/>
    /// instead, so that
    /// the feature entries are recorded once for the cell rather than once per line.
    /// </remarks>
    /// <param name="segment">The shaped segment and what its runs ask for.</param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <returns>The segment's ops in paint order: each run's <c>text</c> ops, then its rules.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segment"/> or <paramref name="location"/> is <see langword="null"/>, or the
    /// segment carries no line or no decoration list.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The segment's decoration list is not one entry per styled run.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's underline is not one of the five <c>ST_UnderlineValues</c>, or the segment's
    /// accounting span is not finite and non-negative.
    /// </exception>
    public IReadOnlyList<IrOp> Decorate(DecoratedSegment segment, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return DecorateCell([segment], location)[0];
    }

    /// <summary>
    /// Decorates every visual line segment of one cell (FS-06 §8), and records the cell's feature
    /// entries once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cell is the unit for the reason it is <see cref="TextShaper.ShapeCell"/>'s: FS-09 §6
    /// aggregates a feature entry's occurrences and counts them, and a cell FS-03 wrapped over four
    /// lines is one underlined cell rather than four. Passing the segments together is what makes
    /// that count right without a separate end-of-cell call a caller could forget — a forgotten one
    /// would drop the entry silently, which FS-00 §10 does not allow.
    /// </para>
    /// <para>
    /// Each segment is decorated independently, and its own <see cref="DecoratedSegment.ContentSpan"/>
    /// is used: the span is stated in the segment's coordinates, and a wrapped cell that FS-03 then
    /// centred gives its segments different origins over one content box.
    /// </para>
    /// </remarks>
    /// <param name="segments">The cell's segments, in visual order. May be empty.</param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">
    /// Whether this call is the cell's first, and so the one its entries are recorded on (FS-06 §6's
    /// opening paragraph, which words §8's two ids with the rest). <see cref="CellOccasion.First"/>
    /// by default; FS-03 §8's pass, which draws one cell on every page that repeats it, passes
    /// <see cref="CellOccasion.Repeat"/> for the later ones.
    /// </param>
    /// <returns>One op list per segment, in the order the segments were given.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segments"/> or <paramref name="location"/> is <see langword="null"/>, or a
    /// segment, its line or its decoration list is.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A segment's decoration list is not one entry per styled run.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A run's underline is not one of the five <c>ST_UnderlineValues</c>, or a segment's accounting
    /// span is not finite and non-negative.
    /// </exception>
    public IReadOnlyList<IReadOnlyList<IrOp>> DecorateCell(
        IReadOnlyList<DecoratedSegment> segments,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(location);
        Validate(segments);

        lock (_gate)
        {
            List<IReadOnlyList<IrOp>> decorated = new(segments.Count);
            DrawnKinds drawn = DrawnKinds.None;
            foreach (DecoratedSegment segment in segments)
            {
                (IReadOnlyList<IrOp> ops, DrawnKinds segmentDrawn) = DecorateSegment(segment);
                decorated.Add(ops);
                drawn = drawn.Or(segmentDrawn);
            }

            Report(drawn, occasion, location);
            return decorated;
        }
    }

    /// <summary>
    /// Decorates a vertical stack (FS-06 §9) — §8's rules over the clusters of one rotation-255
    /// cell, and the cell's feature entries recorded once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A composition of two stated rules, not a third rule.</b> §8's first sentence is "all
    /// decorations are emitted as <c>FillRect</c> ops <b>after</b> the corresponding
    /// <c>TextRun</c>", and §9 emits a stack as "one <c>TextRun</c> per cluster" — so the
    /// corresponding <c>TextRun</c> of a stacked cell is a cluster, and each cluster's rules follow
    /// its own ops with the span, the size and the baseline that cluster was drawn at. Nothing here
    /// decides a rectangle: <c>DecorationGeometry</c> is the table, exactly as it is for a
    /// horizontal segment, and its two OPEN-5 constants have one home.
    /// </para>
    /// <para>
    /// <b>One decoration for the stack,</b> which is of one run. A stack of several is <see cref="DecorateStackRuns"/>.
    /// </para>
    /// <para>
    /// <b>The ops come back in the stack's own coordinates</b> — the ones
    /// <see cref="ShapedVerticalText.Ops"/> is already in, which are whatever
    /// <see cref="VerticalStackOrigin"/> the caller shaped with — and
    /// <see cref="DecoratedSegment.ContentSpan"/>'s convention holds here too:
    /// <see cref="CellContentSpan.XPt"/> is measured in that same frame. A caller that shaped at
    /// the stack's own origin and translates afterwards passes a span in the stack's coordinates and
    /// translates the rules with the glyphs.
    /// </para>
    /// <para>
    /// <b>A cluster that drew nothing is not decorated</b>, on the same stance
    /// <see cref="DecorateSegment"/> takes for a run: §9 keeps every cluster of the text in
    /// <see cref="ShapedVerticalText.Clusters"/> so that <c>k</c> counts them all, and one whose
    /// <see cref="StackedCluster.OpCount"/> is zero established no position for a rule to sit at.
    /// </para>
    /// </remarks>
    /// <param name="stack">The stack, as <see cref="TextShaper.ShapeVertical"/> returned it.</param>
    /// <param name="decoration">What the stack's one run asks for.</param>
    /// <param name="contentSpan">
    /// FS-06 §8's accounting span, in the stack's own coordinates. Read only by the two accounting
    /// kinds; pass <see cref="CellContentSpan.Unavailable"/> when neither is asked for.
    /// </param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">
    /// Whether this call is the cell's first, and so the one its entries are recorded on — exactly
    /// as <see cref="DecorateCell"/>'s, and for the same reason: §6.1's repeated title band reaches
    /// a rotation-255 cell like any other.
    /// </param>
    /// <returns>The stack's ops in paint order: each cluster's <c>text</c> ops, then its rules.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stack"/> or <paramref name="location"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decoration"/>'s underline is not one of the five <c>ST_UnderlineValues</c>, or
    /// <paramref name="contentSpan"/> is not finite and non-negative.
    /// </exception>
    public IReadOnlyList<IrOp> DecorateStack(
        ShapedVerticalText stack,
        RunDecoration decoration,
        CellContentSpan contentSpan,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(location);

        if (!Enum.IsDefined(decoration.Underline))
        {
            throw new ArgumentOutOfRangeException(
                nameof(decoration),
                decoration.Underline,
                "A run's underline must be one of the five ST_UnderlineValues (FS-01 §5).");
        }

        return DecorateStackRuns(stack, [decoration], contentSpan, location, occasion);
    }

    /// <summary>The same for a stack of several runs, each with rules of its own.</summary>
    /// <param name="stack">The stack, as <see cref="TextShaper.ShapeVerticalRuns"/> returned it.</param>
    /// <param name="decorations">What each run asks for, by <see cref="StackedCluster.Run"/>.</param>
    /// <param name="contentSpan">FS-06 §8's accounting span, in the stack's own coordinates.</param>
    /// <param name="location">The cell — where the report should say this happened.</param>
    /// <param name="occasion">Whether this call is the cell's first, and so the one its entries are recorded on.</param>
    /// <returns>The stack's ops in paint order: each cluster's <c>text</c> ops, then its rules.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stack"/>, <paramref name="decorations"/> or <paramref name="location"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An underline is not one of the five <c>ST_UnderlineValues</c>, or <paramref name="contentSpan"/> is not finite and
    /// non-negative.
    /// </exception>
    public IReadOnlyList<IrOp> DecorateStackRuns(
        ShapedVerticalText stack,
        IReadOnlyList<RunDecoration> decorations,
        CellContentSpan contentSpan,
        ReportLocation location,
        CellOccasion occasion = CellOccasion.First)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(decorations);
        ArgumentNullException.ThrowIfNull(location);

        foreach (RunDecoration asked in decorations)
        {
            if (!Enum.IsDefined(asked.Underline))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(decorations),
                    asked.Underline,
                    "A run's underline must be one of the five ST_UnderlineValues (FS-01 §5).");
            }
        }

        CheckSpan(contentSpan.XPt, index: 0, nameof(CellContentSpan.XPt), nameof(contentSpan));
        CheckSpan(
            contentSpan.WidthPt,
            index: 0,
            nameof(CellContentSpan.WidthPt),
            nameof(contentSpan),
            nonNegative: true);

        lock (_gate)
        {
            List<IrOp> ops = new(stack.Ops.Count);
            DrawnKinds drawn = DrawnKinds.None;

            for (int index = 0; index < stack.Clusters.Count; index++)
            {
                StackedCluster cluster = stack.Clusters[index];
                for (int op = 0; op < cluster.OpCount; op++)
                {
                    ops.Add(stack.Ops[cluster.FirstOp + op]);
                }

                RunDecoration decoration = decorations[cluster.Run];
                if (cluster.OpCount == 0 || !decoration.Draws)
                {
                    continue;
                }

                // The face is the one that drew the cluster's first glyph and the size is §7's
                // effective size for it, read off the cluster's own shaped line — the same two
                // choices DecorateSegment makes about a run, and FS-06 OPEN-15's for the same
                // reason. §9 states no vertAlign, so the effective size is the run's own.
                ShapedLine line = stack.Lines[index];
                drawn = drawn.Or(DecorationGeometry.Append(
                    ops,
                    decoration,
                    MetricsOf(line.Runs[0].Font),
                    new DecoratedRun(
                        XPt: cluster.XPt,
                        AdvancePt: cluster.AdvancePt,
                        SizePt: line.RunPlacements[0].EffectiveSizePt,
                        YBaselinePt: cluster.YBaselinePt,
                        Rgba: stack.Ops[cluster.FirstOp].Rgba,
                        ContentSpan: contentSpan)));
            }

            Report(drawn, occasion, location);
            return ops;
        }
    }

    /// <summary>
    /// FS-06 §8's report for one cell: one <c>rendered</c> entry per decoration the cell actually
    /// drew.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Nothing is recorded for a cell that drew none</b>, and the two ids are independent: a cell
    /// that is underlined and not struck records <c>F-TXT-underline</c> alone. FS-09 §6 aggregates by
    /// (id, status), so a workbook's entry carries the number of cells and their locations, and a
    /// cell whose runs asked for four different underline kinds is still one occurrence — the entry
    /// says a cell was decorated, not how many rules were in it.
    /// </para>
    /// <para>
    /// <b>And independent per kind even within one run</b>, which is what the argument being a
    /// <see cref="DrawnKinds"/> from <c>DecorationGeometry.Append</c> rather than a re-reading of the
    /// run's <see cref="RunDecoration"/> buys: a run asking for both, on a face whose strikeout size
    /// is zero, draws its underline and no strike, and the entry it earns is
    /// <c>F-TXT-underline</c> alone. FS-09 §6's <c>rendered</c> names the cell it happened in, so the
    /// other reading would point a reader at a cell to see a rule that is not there.
    /// </para>
    /// <para>
    /// <b><c>rendered</c>, and not <c>approximated</c>, even though the accounting rows are
    /// provisional.</b> Two of <c>DecorationGeometry</c>'s constants are open under FS-06 OPEN-5, and
    /// FS-09 §3's <c>approximated</c> is for a conversion that deviated from the FS — not for a
    /// conversion that followed an FS whose own number is still to be measured. The distinction is
    /// the one <see cref="TextShaper"/> already draws for §7's three OPEN-4 factors and §5's OPEN-2
    /// padding: an <c>approximated</c> here would tell a user their workbook had been approximated by
    /// every open question in the specification.
    /// </para>
    /// <para>
    /// <b>No warning.</b> FS-06's W5xxx table has no code for a decoration, and FS-00 §8 closes the
    /// set — a decoration drawn per §8 is faithful rendering, and there is nothing to report but that
    /// it happened. FS-09 §3's convert-mode filter drops a <c>rendered</c> entry, so a faithful
    /// workbook costs a reader nothing and <c>--diagnose</c> can still say the rules were drawn.
    /// </para>
    /// <para>
    /// <b>And on the cell's first occasion only.</b> Both ids are worded per cell, and FS-03 §8's
    /// pass — this module's caller for a cell — runs per cell <em>and per page</em>: §6.1's repeated
    /// title band decorates one sheet cell again on every page that repeats it. See
    /// <see cref="CellOccasion"/>, and FS-06 §6's opening paragraph, which words the cadence for
    /// every per-cell entry this document records including these two.
    /// </para>
    /// </remarks>
    /// <param name="drawn">Which kinds of rule the cell drew.</param>
    /// <param name="occasion">Whether this is the cell's first drawing, and so the one that records.</param>
    /// <param name="location">The cell.</param>
    private void Report(DrawnKinds drawn, CellOccasion occasion, ReportLocation location)
    {
        if (occasion != CellOccasion.First)
        {
            return;
        }

        if (drawn.Underline)
        {
            _report.Add(Features.F_TXT_Underline, FeatureStatus.Rendered, location);
        }

        if (drawn.Strike)
        {
            _report.Add(Features.F_TXT_Strike, FeatureStatus.Rendered, location);
        }
    }

    /// <summary>
    /// FS-06 §8 over one segment: the run's ops, then the run's rules, run by run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Written over groups of shaped runs rather than over styled-run indices.</b> FS-06 §6 emits
    /// one styled run's ops consecutively — <c>TextShaper.ShapeSegment</c> walks the styled runs in
    /// order and appends — so a styled run is exactly one group and the two spellings agree. The
    /// group form is the one taken here because it cannot silently drop a decoration if that ever
    /// stopped being true: it decorates whatever block of ops it just emitted, where an
    /// index-driven loop would skip a run whose ops turned out not to be contiguous.
    /// </para>
    /// <para>
    /// <b>A run that drew nothing is not decorated.</b> A styled run whose text FS-06 §6.1 filtered
    /// away, or whose glyphs HarfBuzz dropped, contributes no ops at all — and a rule under it would
    /// be a rule under nothing, at a position no glyph established. The same stance
    /// <c>TextShaper.DrewAVertAlignRun</c> takes for §7's occurrence, for the same reason.
    /// </para>
    /// <para>
    /// <b>The metrics are the face that drew the run's first glyph.</b> That is always a face this
    /// segment used, so every decorated run has an answer; when §6.4 split the run across two faces
    /// it is a choice, and it is FS-06 OPEN-15's.
    /// </para>
    /// </remarks>
    /// <param name="segment">The segment.</param>
    /// <returns>The ops in paint order, and which kinds of rule were drawn.</returns>
    private (IReadOnlyList<IrOp> Ops, DrawnKinds Drawn) DecorateSegment(DecoratedSegment segment)
    {
        ShapedLine line = segment.Line;
        List<IrOp> ops = new(line.Ops.Count);
        DrawnKinds drawn = DrawnKinds.None;

        int index = 0;
        while (index < line.Runs.Count)
        {
            int styledRunIndex = line.Runs[index].StyledRunIndex;
            ShapedRun first = line.Runs[index];
            do
            {
                ops.Add(line.Runs[index].Op);
                index++;
            }
            while (index < line.Runs.Count && line.Runs[index].StyledRunIndex == styledRunIndex);

            RunDecoration decoration = segment.Decorations[styledRunIndex];
            if (!decoration.Draws)
            {
                continue;
            }

            // What was asked for and what was drawn are not the same thing — a rule that would paint
            // nothing is not emitted (DecorationGeometry.Rule) — and the report is about the second.
            // So the answer comes back from the branch that appended the rect, per kind: this run may
            // have drawn either half of what it asked for, and nothing visible from here says which.
            drawn = drawn.Or(DecorationGeometry.Append(
                ops,
                decoration,
                MetricsOf(first.Font),
                new DecoratedRun(
                    XPt: first.Op.XPt,
                    AdvancePt: line.RunAdvancesPt[styledRunIndex],
                    SizePt: line.RunPlacements[styledRunIndex].EffectiveSizePt,
                    YBaselinePt: line.RunPlacements[styledRunIndex].YBaselinePt,
                    Rgba: first.Op.Rgba,
                    ContentSpan: segment.ContentSpan)));
        }

        return (ops, drawn);
    }

    /// <summary>FS-06 §5's metrics of one face, read once per <c>IrFontId</c> per conversion.</summary>
    /// <param name="font">The face, as FS-06 §1 resolved it.</param>
    /// <returns>Its metrics, as ratios of the em.</returns>
    private FontMetrics MetricsOf(ResolvedFont font)
    {
        if (_metrics.TryGetValue(font.IrFontId, out FontMetrics? metrics))
        {
            return metrics;
        }

        metrics = FontMeasurement.ReadMetrics(font);
        _metrics[font.IrFontId] = metrics;
        return metrics;
    }

    /// <summary>
    /// The public boundary's argument check.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="DecoratedSegment"/> and <see cref="CellContentSpan"/> validate nothing of their
    /// own, so this is where a caller's mistake is named. Two of the three checks are the ones a
    /// caller can plausibly get wrong and that would otherwise fail silently:
    /// </para>
    /// <list type="bullet">
    /// <item>
    /// a decoration list of the wrong length decorates the wrong runs — it is index-aligned with the
    /// styled runs, and <see cref="ShapedLine.RunAdvancesPt"/> is the length that says how many
    /// there were;
    /// </item>
    /// <item>
    /// a non-finite or negative span puts a NaN or an inside-out rectangle in the IR, which FS-08 §7
    /// rejects far downstream of the call that caused it.
    /// </item>
    /// </list>
    /// <para>
    /// The underline kind is checked here too, and here rather than only where
    /// <c>DecorationGeometry.Append</c> switches on it, for the reason <c>TextShaper.Validate</c>
    /// checks <c>vertAlign</c> at its own boundary: this call runs before anything has been built, so
    /// a refusal is a refusal rather than a half-decorated cell — and the <c>ParamName</c> a consumer
    /// catches is a parameter of the method they called. <c>Append</c> refuses it as well, for an
    /// internal caller that has no boundary of its own.
    /// </para>
    /// </remarks>
    /// <param name="segments">The segments to check.</param>
    private static void Validate(IReadOnlyList<DecoratedSegment> segments)
    {
        for (int index = 0; index < segments.Count; index++)
        {
            DecoratedSegment segment = segments[index];
            ArgumentNullException.ThrowIfNull(segment, nameof(segments));
            ArgumentNullException.ThrowIfNull(segment.Line, nameof(segments));
            ArgumentNullException.ThrowIfNull(segment.Decorations, nameof(segments));

            foreach (RunDecoration decoration in segment.Decorations)
            {
                if (!Enum.IsDefined(decoration.Underline))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(segments),
                        decoration.Underline,
                        "A run's underline must be one of the five ST_UnderlineValues (FS-01 §5).");
                }
            }

            if (segment.Decorations.Count != segment.Line.RunAdvancesPt.Count)
            {
                throw new ArgumentException(
                    FormattableString.Invariant(
                        $"Segment {index} carries {segment.Decorations.Count} decoration(s) for {segment.Line.RunAdvancesPt.Count} styled run(s): the list is index-aligned with the runs the shaper was given (FS-06 §8)."),
                    nameof(segments));
            }

            CheckSpan(segment.ContentSpan.XPt, index, nameof(CellContentSpan.XPt), nameof(segments));
            CheckSpan(
                segment.ContentSpan.WidthPt,
                index,
                nameof(CellContentSpan.WidthPt),
                nameof(segments),
                nonNegative: true);
        }
    }

    /// <summary>One coordinate of an accounting span: finite, and for a width also not negative.</summary>
    /// <param name="value">The value.</param>
    /// <param name="index">Which segment it came from.</param>
    /// <param name="member">Which member of the span it is.</param>
    /// <param name="parameter">The public parameter to blame.</param>
    /// <param name="nonNegative">Whether the value is a length.</param>
    private static void CheckSpan(
        double value,
        int index,
        string member,
        string parameter,
        bool nonNegative = false)
    {
        // IsFinite first, for the reason FontMetrics.LineHeightPt states: NaN is neither negative nor
        // zero, so a negativity test alone waves it through and the NaN reaches the IR.
        if (!double.IsFinite(value) || (nonNegative && value < 0.0))
        {
            throw new ArgumentOutOfRangeException(
                parameter,
                value,
                FormattableString.Invariant(
                    $"Segment {index}'s accounting span has {member} = {value}: the span is a finite rectangle in the segment's own coordinates, and its width is a length (FS-00 §6)."));
        }
    }
}
