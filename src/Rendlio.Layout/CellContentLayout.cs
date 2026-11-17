using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// One cell as the content pass sees it: the cell and its row, the format FS-01 §6.2 resolved for
/// it, its rect's size in sheet space, and what of the sheet and the page the §8 rules read.
/// </summary>
/// <param name="Sheet">The sheet, for its name, its column spans and its merged ranges' owner.</param>
/// <param name="Row">The cell's row.</param>
/// <param name="Cell">The cell.</param>
/// <param name="Format">The cell's effective format (FS-01 §6.2).</param>
/// <param name="WidthPt">The cell rect's width in sheet space — its column's §2 width.</param>
/// <param name="HeightPt">The cell rect's height in sheet space — its row's §3 height.</param>
/// <param name="LastColumn">
/// The last column of the page segment the cell sits in — the title band or the body strip — which
/// a <c>centerContinuous</c> run never passes (§8.2).
/// </param>
/// <param name="Grid">The area's grid, for the widths of the columns a run spans.</param>
/// <param name="Merges">The sheet's merged ranges.</param>
/// <param name="Errors">The sheet's resolved <c>pageSetup/@errors</c> (§5.5).</param>
internal sealed record CellSite(
    Sheet Sheet,
    Row Row,
    Cell Cell,
    CellFormat Format,
    double WidthPt,
    double HeightPt,
    int LastColumn,
    SheetGrid Grid,
    MergeIndex Merges,
    ErrorDisplay Errors);

/// <summary>
/// What one cell puts in FS-03 §12's layer 6, in cell-local sheet space: its text ops, and the clip
/// rect §8.10 wraps them in when the content does not provably fit.
/// </summary>
/// <remarks>
/// Cell-local: <c>x</c> and <c>y</c> are measured from the cell rect's top-left corner at scale 1,
/// so <see cref="PageContent"/> places every cell of a page with one translation and one scale.
/// A <c>centerContinuous</c> run's ops and clip extend past the anchor's own width, to the right,
/// which cell-local coordinates express without a second origin.
/// </remarks>
/// <param name="Ops">The text ops, in paint order.</param>
/// <param name="Clip">§8.10's allowed rect when the wrapper is owed, or <see langword="null"/> when the content provably fits.</param>
internal sealed record CellContent(IReadOnlyList<IrTextOp> Ops, IrRect? Clip);

/// <summary>
/// FS-03 §8.1–§8.4 and §8.10 for one cell: classify the display, measure the inner box, align, and
/// emit single-line, unrotated <c>text</c> ops with their baseline (FS-00 §6) — the first content
/// emission of the layout stage.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pass, in the order §8 states it.</b> FS-02 renders the value (<see cref="CellDisplayFormatter"/>,
/// with §5.5's <c>@errors</c> applied to an error cell); §8.1 gives the inner box; §8.4 gives the
/// indent where the alignment admits one; FS-02 §17's two width rules run against the inner width —
/// the <c>*</c> fill expands and a too-narrow numeric display becomes <c>#</c> repeats, both through
/// <see cref="SegmentFillResolver"/> and never re-derived here; §8.2 places the block horizontally,
/// §8.3 vertically with the baseline at block top plus ascent; §8.10 decides whether the ops need
/// the clip wrapper. FS-06 shapes the text (<see cref="TextShaper.ShapeCell"/>, once per cell, so
/// §6.7's per-cell entries are recorded once) and this type consumes the shaped runs with their
/// widths, as FS-06 §6's closing paragraph asks.
/// </para>
/// <para>
/// <b>Where the sibling children slot in, and what this child does meanwhile.</b> The seams are
/// read off <see cref="CellAlignment"/> and each is one test at one place:
/// <list type="bullet">
/// <item><description><b>§8.5 wrap</b> — <c>wrapText=1</c>, and the "+wrap" half of <c>justify</c>'s
/// and <c>distributed</c>'s fallback. Here every cell is one line; a wrapped cell's text is laid out
/// unbroken and clipped like any other. The wrap sibling breaks the line and carries the line count
/// into §8.3's block height, and §8.1's "not wrapped" clause on the hash rule is already read
/// (<see cref="HashRuleApplies"/>).</description></item>
/// <item><description><b>§8.7 shrink-to-fit</b> — <c>shrinkToFit=1</c>. Not shrunk here; the hash
/// rule's "no shrink-that-fits" clause is read as "no shrink asked for", so a shrink cell's number
/// renders at its size and is clipped rather than hashed until the shrink sibling decides whether
/// the shrink fits. <see cref="TextShaper.Measure"/> is the reshaping route it will probe with.</description></item>
/// <item><description><b>§8.6 rotation and stacking</b> — <c>textRotation</c>. Drawn upright and
/// unrotated here; the rotation sibling anchors the rotated box and flattens to <c>fillPath</c>,
/// and the stacked sibling calls <see cref="TextShaper.ShapeVertical"/>.</description></item>
/// <item><description><b>§8.8 spill</b> — a text block wider than its inner box is clipped to the
/// inner box here, which is §8.8 step 3's allowed rect with no admitted neighbours; the spill
/// sibling widens the rect and nothing else changes.</description></item>
/// <item><description><b>§8.9 merges</b> — a value stored in a non-anchor member is ignored here,
/// which is §8.9's own sentence and costs one lookup (<see cref="MergeIndex"/>); the union rect,
/// the anchor's layout over it, the fill, the perimeter borders and W3013 are the merge
/// sibling's, and until it lands an anchor is laid out against its own cell rect.</description></item>
/// <item><description><b>FS-06 §8 decorations</b> — underline and strikethrough are
/// <c>FillRect</c> ops FS-06 §8's <c>TextDecorator</c> draws from the shaped line and the run
/// decorations; a dedicated sibling integrates them after the shaped ops of each run, and the
/// <c>UnderlineKind</c>/<c>Strike</c> of the font record and the rich runs are not read here.</description></item>
/// </list>
/// None of these is reported as a deviation here: each is a section a sibling owns, the way §6's
/// pagination left §5.3's fit search and its W3005 to the fit sibling, and the entries are that
/// sibling's to record at the decision it makes.
/// </para>
/// <para>
/// <b>Rich text.</b> FS-02 §12 rule 3: the engine renders the concatenated characters, and layout
/// re-applies the runs when the display is exactly that text — so a display that is one
/// <see cref="OutText"/> equal to the runs' concatenation is shaped run by run with each run's own
/// font, size, colour and <c>vertAlign</c> over the cell font's (<see cref="CellFonts.Run"/>), and
/// any other display — literals around the <c>@</c>, a skip, a fill — demotes to the cell font.
/// §8.3's block height and baseline are the cell font's line height and ascent, which is the one
/// reading of "lineHeightPt" the section's text supports; a run at another size shares the line's
/// baseline (FS-06 §7 moves only a <c>vertAlign</c> run), and what a mixed-size line measures is
/// recorded as FS-03 <b>OPEN-38</b> rather than answered here.
/// </para>
/// <para>
/// <b>Reporting, per cell, at the decision.</b> <c>F-LAY-halign</c> for the four M1 edge rows,
/// <c>F-LAY-halign-fill</c> and <c>F-LAY-halign-cc</c> for theirs, <c>F-LAY-valign</c> for a placed
/// block, <c>F-LAY-indent</c> where an indent moved the block, <c>F-LAY-print-errors</c> for an error
/// cell laid out under a stated non-default <c>@errors</c>, and — the one deviation this child
/// decides — <c>F-LAY-halign-justify</c> <c>approximated</c> with <b>W3010</b> for each axis that
/// took its M4 fallback. FS-09 §6 aggregates the occurrences with locations, so the cadence is the
/// cell; FS-02's diagnostics are the formatter's and FS-06's are the shaper's and the resolver's.
/// </para>
/// <para>
/// Pure (FS-03 §1, FS-00 §3 R4): a function of the cell, its format, its rect and the conversion's
/// inputs, with every ambient read excluded and every list built in text order.
/// </para>
/// </remarks>
internal sealed class CellContentLayout
{
    /// <summary>
    /// The detail every <c>F-LAY-halign-justify</c> <c>approximated</c> occurrence carries. One
    /// wording for the conversion — FS-09 §6 keeps the first non-null detail per aggregate.
    /// </summary>
    internal const string JustifyApproximatedDetail =
        "Justify and distributed alignment are M4: horizontally the cell is rendered left-aligned "
        + "and vertically top-aligned meanwhile (FS-03 §8.2, §8.3); W3010 beside this entry names "
        + "each alignment that took its fallback.";

    /// <summary>W3010's <c>{fallback}</c> for a horizontal justify or distributed (§8.2).</summary>
    internal const string HorizontalFallback = "left";

    /// <summary>W3010's <c>{fallback}</c> for a vertical justify or distributed (§8.3).</summary>
    internal const string VerticalFallback = "top";

    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly StyleTable _styles;
    private readonly ReportBuilder _report;

    /// <summary>Binds the pass to one conversion's shaper, fonts, formatter, styles and report.</summary>
    /// <param name="shaper">FS-06 §6's shaper for the conversion.</param>
    /// <param name="fonts">The cell-font resolution over the conversion's resolver.</param>
    /// <param name="display">The FS-02 seam.</param>
    /// <param name="styles">The workbook's style table.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal CellContentLayout(
        TextShaper shaper,
        CellFonts fonts,
        CellDisplayFormatter display,
        StyleTable styles,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);

        _shaper = shaper;
        _fonts = fonts;
        _display = display;
        _styles = styles;
        _report = report;
    }

    /// <summary>
    /// §8.1's hash-rule precondition, read off the alignment: "not wrapped, no shrink-that-fits".
    /// </summary>
    /// <param name="alignment">The cell's alignment.</param>
    /// <returns>Whether a numeric display wider than the inner box is replaced by <c>#</c> repeats.</returns>
    /// <remarks>
    /// The shrink half is read as "no shrink asked for" until the §8.7 sibling can say whether a
    /// shrink fits — see the type's remarks. Whether the display is numeric is FS-02's
    /// (<see cref="CellDisplay.NumericHashEligible"/>) and is tested beside this.
    /// </remarks>
    internal static bool HashRuleApplies(CellAlignment alignment)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        return !alignment.WrapText && !alignment.ShrinkToFit;
    }

    /// <summary>Lays out one cell's content, or answers that the cell draws nothing.</summary>
    /// <param name="site">The cell and what the rules read.</param>
    /// <returns>The ops and clip in cell-local sheet space, or <see langword="null"/> for a cell with nothing to draw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="site"/> is <see langword="null"/>.</exception>
    internal CellContent? Layout(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);

        Cell cell = site.Cell;
        var location = ReportLocation.ForCell(site.Sheet.Name, cell.Ref.ToA1());

        // §8.9: "values stored in non-anchor members are ignored". The anchor's layout over the
        // union rect is the merge sibling's; this sentence costs one lookup and is faithful now.
        if (site.Merges.Covering(cell.Ref.Row1, cell.Ref.Col1) is CellRange merge
            && !MergeIndex.IsAnchor(merge, cell.Ref.Row1, cell.Ref.Col1))
        {
            return null;
        }

        CellDisplay display = _display.Display(cell.Value, site.Format, site.Errors, location);

        // §5.5's application point: an error cell laid out under a stated non-default @errors is
        // the occurrence — including `blank`, whose whole effect is that nothing is drawn. The
        // default is not an occurrence, on the reading FS-01 §6.8 takes for a default alignment.
        if (cell.Value is ModelValue.Error && site.Errors != ErrorDisplay.Displayed)
        {
            _report.Add(Features.F_LAY_PrintErrors, FeatureStatus.Rendered, location);
        }

        if (!display.IsVisible)
        {
            return null;
        }

        CellAlignment alignment = site.Format.Alignment;
        CellFont font = _fonts.Of(site.Format.FontId);
        FontMetrics metrics = _fonts.MetricsOf(_fonts.Resolve(font.Key, location));

        double innerLeft = LayoutConstants.HorizontalTextInsetPt;
        double innerWidth = ContentGeometry.InnerWidth(site.WidthPt);
        double innerTop = LayoutConstants.VerticalTextInsetPt;
        double innerHeight = ContentGeometry.InnerHeight(site.HeightPt);

        var horizontal = HorizontalRule.Of(alignment.Horizontal, display.Class);
        var advances = new CellAdvances(_shaper, font, display.ColorOverride, location);

        // §8.4: applies to left, right and distributed only; one unit is the provisional multiple
        // of the space advance (OPEN-2), and the count is clamped before it is multiplied.
        double indentPt = horizontal.TakesIndent && alignment.Indent > 0
            ? ContentGeometry.IndentPt(alignment.Indent, advances.Of(' '))
            : 0.0;

        // FS-02 §17, in its numbered order: rule 2's W is the fixed segments' width, fills at 0;
        // rules 3 and 4 replace the whole display when a numeric one is wider than the inner box;
        // only a display that survives has the Fill paragraph expand its copies against the width
        // the fixed text left. (§17 numbers four rules; the fill is its own paragraph, not a fifth.)
        //
        // §17 rule 2's A is "column width minus padding and indent (FS-03)", where §8.1 words both
        // triggers against wIn alone — `> wIn + EPS` for the hash, `(wIn − otherContentW + EPS)` for
        // the fill — and §8.4 gives the indent a narrower job: it "reduces wIn for wrapping and
        // shrink-to-fit purposes". The two sentences disagree for a left- or right-aligned numeric
        // cell that states an indent, which hashes under one reading and renders under the other.
        // §8.1's is implemented, because §8 is the section that owns this decision and states it
        // twice in its own arithmetic; FS-03 OPEN-39 carries the reconciliation.
        IReadOnlyList<OutSegment> segments = display.Segments;

        // Rule 3's trigger, and nothing shaped for the page yet: a width decides what a numeric
        // cell draws, so that width is measured through TextShaper.Measure, which records none of
        // FS-06 §6.7's per-cell entries (§1's per-family ones still fire — RE-970, in FixedWidth).
        // Reading it off a shaping of the display instead would publish FS-06 §6.7's per-cell
        // entries for text a hashed cell then discards — and rule 4's own sentence is that "the
        // compat report is unaffected" by hashing. The measurement is asked for only where it can
        // change what is drawn, so a text cell, a boolean, an error and a wrapped or shrink-to-fit
        // number are shaped once and never measured (see FixedWidth's remarks).
        bool hashes = display.NumericHashEligible
            && HashRuleApplies(alignment)
            && FixedWidth(segments, cell.Value, display, font, advances, location) > innerWidth + LayoutConstants.Eps;

        segments = WidthRules(segments, hashes, innerWidth, advances.Of);

        if (!Visible(segments, display))
        {
            return null;
        }

        // FS-06 §6 shapes the pieces the display divides into — one segment per text run, a skip
        // between them — once per cell, and over the characters the page shows, so §6.7's entries
        // are the cell's and are about what was drawn.
        var pieces = Pieces.Of(segments, cell.Value, display, font, advances);
        ShapedCell shaped = _shaper.ShapeCell(pieces.Segments, location);
        double textWidth = pieces.Width(shaped);

        // §8.3: a single-line block; justify and distributed take the top fallback (M4).
        VerticalAlignment vertical = alignment.Vertical;
        bool verticalApproximated = vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed;
        if (verticalApproximated)
        {
            vertical = VerticalAlignment.Top;
        }

        double lineHeight = metrics.LineHeightPt(font.SizePt);
        double blockTop = ContentGeometry.BlockTop(vertical, innerTop, innerHeight, lineHeight);
        double baseline = ContentGeometry.Baseline(blockTop, metrics, font.SizePt);

        // §8.2, by row. The allowed rect is §8.8 step 3's with no admitted neighbours — the own
        // inner box horizontally, and step 4's cell rect vertically — or the run's union for a
        // centerContinuous anchor.
        List<IrTextOp> ops = [];
        double contentLeft;
        double contentRight;
        double allowedWidth = innerWidth;
        switch (horizontal.Kind)
        {
            case HorizontalKind.Edge:
                contentLeft = ContentGeometry.HorizontalStart(horizontal.Edge, innerLeft, innerWidth, textWidth, indentPt);
                contentRight = contentLeft + textWidth;
                pieces.Place(shaped, contentLeft, baseline, ops);
                break;

            case HorizontalKind.Fill:
                // Whole copies, left-packed from the left inner edge; k = 0 draws nothing (OPEN-8).
                int copies = ContentGeometry.FillCopies(innerWidth, textWidth);
                contentLeft = innerLeft;
                contentRight = innerLeft + (copies * textWidth);
                for (int copy = 0; copy < copies; copy++)
                {
                    pieces.Place(shaped, innerLeft + (copy * textWidth), baseline, ops);
                }

                break;

            case HorizontalKind.CenterContinuous:
                int last = CenterContinuousRuns.LastColumn(site.Sheet, _styles, site.Row, cell, site.LastColumn, site.Merges);
                allowedWidth = ContentGeometry.InnerWidth(RunWidth(site.Grid, cell.Ref.Col1, last));
                contentLeft = ContentGeometry.HorizontalStart(ContentEdge.Center, innerLeft, allowedWidth, textWidth, indentPt: 0.0);
                contentRight = contentLeft + textWidth;
                pieces.Place(shaped, contentLeft, baseline, ops);
                break;

            default:
                throw new InvalidOperationException("FS-03 §8.2 has three shapes of horizontal rule.");
        }

        Report(horizontal, alignment, verticalApproximated, indentPt > 0.0, location);

        // §8.10: the wrapper only where the advance box does not provably fit the allowed rect.
        var allowed = new IrRect(innerLeft, 0.0, Math.Max(0.0, allowedWidth), site.HeightPt);
        IrRect? clip = ContentGeometry.Fits(contentLeft, contentRight, blockTop, blockTop + lineHeight, allowed)
            ? null
            : allowed;

        return new CellContent(ops, clip);
    }

    /// <summary>The per-cell report entries §8.2–§8.4 owe, at the cell.</summary>
    private void Report(
        HorizontalRule horizontal,
        CellAlignment alignment,
        bool verticalApproximated,
        bool indented,
        ReportLocation location)
    {
        switch (horizontal.Kind)
        {
            case HorizontalKind.Fill:
                _report.Add(Features.F_LAY_HalignFill, FeatureStatus.Rendered, location);
                break;
            case HorizontalKind.CenterContinuous:
                _report.Add(Features.F_LAY_HalignCc, FeatureStatus.Rendered, location);
                break;
            default:
                if (!horizontal.Approximated)
                {
                    _report.Add(Features.F_LAY_Halign, FeatureStatus.Rendered, location);
                }

                break;
        }

        if (horizontal.Approximated)
        {
            Warn(Token(alignment.Horizontal), HorizontalFallback, location);
        }

        if (verticalApproximated)
        {
            Warn(Token(alignment.Vertical), VerticalFallback, location);
        }
        else
        {
            _report.Add(Features.F_LAY_Valign, FeatureStatus.Rendered, location);
        }

        // One occurrence per cell however many axes fell back: the id covers "horizontal & vertical",
        // and two entries at one location would count one cell twice.
        if (horizontal.Approximated || verticalApproximated)
        {
            _report.Add(Features.F_LAY_HalignJustify, FeatureStatus.Approximated, location, JustifyApproximatedDetail);
        }

        if (indented)
        {
            _report.Add(Features.F_LAY_Indent, FeatureStatus.Rendered, location);
        }
    }

    /// <summary>W3010, with the severity FS-03's own row assigns it.</summary>
    private void Warn(string alignment, string fallback, ReportLocation location) =>
        _report.Warn(
            LayoutWarnings.AlignmentApproximated,
            LayoutWarnings.Severity(LayoutWarnings.AlignmentApproximated),
            [alignment, fallback],
            location);

    /// <summary>The attribute token FS-01 §6.8 reads for a horizontal value — W3010's <c>{align}</c>.</summary>
    private static string Token(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Justify => "justify",
        HorizontalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Only the two M4 values take W3010."),
    };

    /// <summary>The attribute token FS-01 §6.8 reads for a vertical value — W3010's <c>{align}</c>.</summary>
    private static string Token(VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Justify => "justify",
        VerticalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Only the two M4 values take W3010."),
    };

    /// <summary>
    /// FS-02 §17 rule 2's <c>W</c>: the display's fixed segments' width in the cell font, fills
    /// counted at 0, measured through <see cref="TextShaper.Measure"/> — which records none of
    /// FS-06 §6.7's per-cell entries, and is not silent altogether (see below).
    /// </summary>
    /// <remarks>
    /// <para>
    /// "Fills at 0" is why the fill is dropped before the display is divided rather than measured and
    /// discarded: <see cref="Pieces"/> is the shape §6 shapes and an unresolved fill has no width to
    /// give it — the copies do not exist until the <b>Fill</b> paragraph has expanded them against a
    /// width this very number is an input to. A numeric cell whose code carries a <c>*</c> reaches
    /// here — rule 2 counts fills at 0, so the hash trigger is asked of a display whose copies do not
    /// exist yet — so this is a path a workbook takes and not a defensive one.
    /// </para>
    /// <para>
    /// <b>Measured and not read off the shaping that draws, even where the two are the same number.</b>
    /// For a display with no fill this width is the display's own, and <see cref="TextShaper"/>'s
    /// contract makes <c>Measure</c> and <c>Shape</c> agree over the same runs — so reading it off
    /// the pass's own <see cref="TextShaper.ShapeCell"/> call would save a shaping. It would also
    /// mean shaping a display before knowing whether the cell draws it, and <c>ShapeCell</c> writes
    /// FS-06 §6.7's three per-cell entries on every call: a hashed cell would then carry W5004's
    /// "rendered as placeholder", §6.3's W5005 and an <c>F-TXT-rtl</c> <c>Unsupported</c> earned by
    /// characters the page never shows. §17 rule 4 states the opposite outright ("the compat report
    /// is unaffected"). So the pass measures once and shapes once, for the page.
    /// </para>
    /// <para>
    /// <b>"Measures once" is not "reports nothing" — RE-970.</b> <see cref="TextShaper.Measure"/>
    /// withholds §6.7's <i>per-cell</i> entries and not FS-06 §1's <i>per-family</i> resolution
    /// reporting, which fires for any family a run needs — including one needed only by a
    /// format-code literal inside the display the <c>#</c> repeats then replace. So a hashed cell
    /// under such a code carries a second <c>fonts.substitutions[]</c> row whose only new content is
    /// a <c>Fallback</c> reason, its W5003 ("fell back to") and one more <c>F-TXT-resolution</c>
    /// occurrence, where the same value under a literal-free code draws the identical page and
    /// carries none of the three. That is the half of §17 rule 4 this call site does not yet meet,
    /// and it is recorded rather than claimed away: <c>CellContentLayoutTests</c>'
    /// <c>The_measurement_that_decides_the_hash_still_reports_the_families_the_page_never_shows</c>
    /// pins both arms, and <b>RE-970</b> owns the fix. It is not this section's to make: suppressing
    /// §1's report for a measurement without also suppressing <c>FontResolver</c>'s memo would lose
    /// the row for a later cell that <i>does</i> draw the family, so the change is FS-06's, in the
    /// same way §6.7's entries are.
    /// </para>
    /// <para>
    /// The cost is bounded by asking only where the answer can change what is drawn: the caller's
    /// trigger short-circuits on <see cref="CellDisplay.NumericHashEligible"/> and
    /// <see cref="HashRuleApplies"/>, so text, booleans, errors and wrapped or shrink-to-fit numbers
    /// never reach here. §8.7's shrink sibling adds up to twenty more probes per cell to the same
    /// arrangement, which is what <c>Measure</c> exists for; deferring §6.7's entries instead would
    /// need a report-later call on <see cref="TextShaper"/> that a caller can forget, which is the
    /// one thing <c>ShapeCell</c>'s remarks say its signature exists to prevent — an FS-06 change,
    /// not this section's.
    /// </para>
    /// </remarks>
    private double FixedWidth(
        IReadOnlyList<OutSegment> segments,
        ModelValue value,
        CellDisplay display,
        CellFont font,
        CellAdvances advances,
        ReportLocation location)
    {
        var pieces = Pieces.Of(WithoutFill(segments), value, display, font, advances);

        double width = pieces.SkipWidth;
        foreach (IReadOnlyList<StyledRun> runs in pieces.Segments)
        {
            width += _shaper.Measure(runs, location).AdvancePt;
        }

        return width;
    }

    /// <summary>
    /// FS-02 §17's two width-derived replacements over one display: rule 4's <c>#</c> repeats where
    /// rule 3's trigger fired, then the <b>Fill</b> paragraph's expansion of whatever rule 4 left.
    /// </summary>
    /// <param name="segments">The display FS-02 rendered.</param>
    /// <param name="hashes">Whether rule 3's trigger fired — the caller's, since it owns the width.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">
    /// The advance of one character in the cell font, in points — shaped, and memoised per character
    /// by the caller.
    /// </param>
    /// <returns>The display the cell draws: nothing here is unresolved.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segments"/> or <paramref name="advance"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// <b>The fill expands over what rule 4 left, and not as its alternative.</b> Both replacements can
    /// decline — <see cref="Hashed"/> where <c>#</c> has no advance, <see cref="Expanded"/> where a
    /// character of the display has none — and a hash rule that declines hands back a display that
    /// still carries its <c>*</c>. <see cref="Pieces.Of"/> refuses an unresolved fill, so the two
    /// steps are sequenced rather than exclusive: whatever survives rule 4 goes through the fill
    /// expansion, and what comes out of here is drawable on every arm of both guards.
    /// </remarks>
    internal static IReadOnlyList<OutSegment> WidthRules(
        IReadOnlyList<OutSegment> segments,
        bool hashes,
        double innerWidth,
        Func<char, double> advance)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(advance);

        if (hashes)
        {
            segments = Hashed(segments, innerWidth, advance);
        }

        return HasFill(segments) ? Expanded(segments, innerWidth, advance) : segments;
    }

    /// <summary>
    /// FS-02 §17's <b>Fill</b> expansion of a display's fill — or the display with the fill dropped,
    /// where the resolver's argument contract cannot be met.
    /// </summary>
    /// <param name="segments">The display, which carries exactly one <see cref="OutFill"/>.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">The cell font's shaped advance of one character.</param>
    /// <returns>The resolved display.</returns>
    /// <remarks>
    /// <para>
    /// §8.1: <c>copies = max(0, Floor((wIn − otherContentW + EPS) / adv(char)))</c>, which is the
    /// resolver's <c>floor((A − W) / adv)</c> at <c>A = wIn + EPS</c>. The count is FS-02's
    /// arithmetic and is not re-derived here.
    /// </para>
    /// <para>
    /// <b>The guard is every character the resolver measures, not just the fill's.</b>
    /// <c>SegmentFillResolver.Resolve</c> asks the delegate for the fill character <em>and</em> for
    /// every character of every <see cref="OutText"/> and every <see cref="OutSkip"/> — its rule 2
    /// sum — and refuses an advance that is not finite and positive, which its own argument contract
    /// states outright. The advances this stage supplies are shaped ones, and a shaped advance is
    /// legitimately <b>zero</b> for a character that occupies no width: a soft hyphen, a zero-width
    /// space or joiner, a combining mark. Those are reachable from an ordinary workbook — a format
    /// code may carry any of them as a literal, a <c>_</c> skip subject or the <c>*</c> character
    /// itself — so asking the resolver about one would be this stage breaking a contract it was
    /// handed, and the conversion would end in an <see cref="ArgumentOutOfRangeException"/> rather
    /// than a page.
    /// </para>
    /// <para>
    /// The disposition is the one §8.1's silence already implies for the fill character alone: §17
    /// divides by an advance and states nothing for zero, and a character of no width contributes 0
    /// to rule 2's <c>W</c> either way — so dropping the fill changes no count and draws every
    /// character the display actually carries. Nothing visible is approximated by it and no W3xxx
    /// row describes it, so nothing is reported (CONTRIBUTING.md's warning-codes rule).
    /// </para>
    /// </remarks>
    private static IReadOnlyList<OutSegment> Expanded(
        IReadOnlyList<OutSegment> segments,
        double innerWidth,
        Func<char, double> advance) =>
        Measurable(segments, advance)
            ? SegmentFillResolver.Resolve(segments, innerWidth + LayoutConstants.Eps, advance)
            : WithoutFill(segments);

    /// <summary>
    /// FS-02 §17 rule 4's replacement display — <c>#</c> repeated to
    /// <c>max(1, Floor(wIn / adv('#')))</c> — or the display unchanged where <c>#</c> has no width.
    /// </summary>
    /// <param name="segments">The display the hash would replace.</param>
    /// <param name="innerWidth">§8.1's <c>wIn</c>.</param>
    /// <param name="advance">The cell font's shaped advance of one character.</param>
    /// <returns>The hash display, or <paramref name="segments"/> itself when the rule cannot be applied.</returns>
    /// <remarks>
    /// <c>HashFill</c> divides by <c>adv('#')</c> under the same argument contract
    /// <see cref="Expanded"/> describes, and a face whose <c>#</c> resolves to a zero-advance glyph
    /// would end the conversion in it. Returning the display unchanged renders the number and lets
    /// §8.10 clip it, which is what a cell too narrow for one <c>#</c> comes to anyway — rule 4's own
    /// <c>max(1, …)</c> says a single clipped <c>#</c> is the answer there, and a <c>#</c> of no
    /// width is a single <c>#</c> nobody can see. That display may still carry a fill, which is why
    /// <see cref="WidthRules"/> sequences the fill expansion after this rather than beside it.
    /// </remarks>
    private static IReadOnlyList<OutSegment> Hashed(
        IReadOnlyList<OutSegment> segments,
        double innerWidth,
        Func<char, double> advance) =>
        advance('#') > 0.0 ? SegmentFillResolver.HashFill(innerWidth, advance) : segments;

    /// <summary>
    /// Whether every character <c>SegmentFillResolver.Resolve</c> would measure has a positive
    /// advance — the resolver's argument contract, checked before it is handed the delegate.
    /// </summary>
    /// <param name="segments">The display.</param>
    /// <param name="advance">The cell font's shaped advance of one character, memoised per character.</param>
    /// <returns>Whether the resolver may be asked.</returns>
    /// <remarks>
    /// The same walk the resolver's own rule 2 sum makes, in the same order: every character of every
    /// <see cref="OutText"/>, each <see cref="OutSkip"/>'s character, and the fill's. The advances are
    /// memoised per character on <see cref="CellAdvances"/>, so the characters this asks about are the
    /// ones the resolver would ask about and each is shaped once for both.
    /// </remarks>
    private static bool Measurable(IReadOnlyList<OutSegment> segments, Func<char, double> advance)
    {
        foreach (OutSegment segment in segments)
        {
            switch (segment)
            {
                case OutText text:
                    foreach (char character in text.Text)
                    {
                        if (!(advance(character) > 0.0))
                        {
                            return false;
                        }
                    }

                    break;

                case OutSkip skip when !(advance(skip.Ch) > 0.0):
                case OutFill fill when !(advance(fill.Ch) > 0.0):
                    return false;

                default:
                    break;
            }
        }

        return true;
    }

    /// <summary>Whether a resolved display still puts a glyph on the page (<see cref="CellDisplay.IsVisible"/>).</summary>
    /// <param name="segments">The resolved display.</param>
    /// <param name="display">The display it came from, for the members the resolution does not change.</param>
    /// <returns>Whether anything is drawn.</returns>
    /// <remarks>
    /// Asked of the display <see cref="WidthRules"/> answered with and not of the one FS-02 rendered:
    /// zero copies of a fill that was the cell's only content is a display with nothing left in it,
    /// and an op with no glyphs is an op the IR would carry for nothing.
    /// </remarks>
    private static bool Visible(IReadOnlyList<OutSegment> segments, CellDisplay display) =>
        new CellDisplay(segments, display.ColorOverride, display.Class, display.NumericHashEligible).IsVisible;

    /// <summary>The union width of a centerContinuous run's columns, hidden ones at zero (§8.2).</summary>
    private static double RunWidth(SheetGrid grid, int first, int last)
    {
        double width = 0.0;
        for (int column = first; column <= last; column++)
        {
            width += ColumnWidth(grid, column);
        }

        return width;
    }

    /// <summary>A column's §2 width from the grid, or zero for one the grid does not carry.</summary>
    /// <remarks>
    /// The grid covers the area and its title band (<see cref="SheetPaginator"/>), and a run is
    /// bounded by the page segment the anchor sits in, so every column asked about is inside it; the
    /// zero is for the seam, not for a case a page can reach.
    /// </remarks>
    internal static double ColumnWidth(SheetGrid grid, int column)
    {
        ArgumentNullException.ThrowIfNull(grid);

        int at = column - grid.Cols[0].Index;
        return at >= 0 && at < grid.Cols.Count ? grid.Cols[at].WidthPt : 0.0;
    }

    private static bool HasFill(IReadOnlyList<OutSegment> segments)
    {
        foreach (OutSegment segment in segments)
        {
            if (segment is OutFill)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The display with its fill dropped — what zero copies of it come to.</summary>
    private static List<OutSegment> WithoutFill(IReadOnlyList<OutSegment> segments)
    {
        List<OutSegment> kept = [];
        foreach (OutSegment segment in segments)
        {
            if (segment is not OutFill)
            {
                kept.Add(segment);
            }
        }

        return kept;
    }

    /// <summary>The three shapes §8.2's rows come in, once <c>general</c> is classified.</summary>
    private enum HorizontalKind
    {
        Edge,
        Fill,
        CenterContinuous,
    }

    /// <summary>
    /// §8.2's table, one row resolved: the shape of the rule, its edge where it has one, whether
    /// §8.4's indent applies, and whether the row is an M4 fallback that owes W3010.
    /// </summary>
    private readonly record struct HorizontalRule(HorizontalKind Kind, ContentEdge Edge, bool TakesIndent, bool Approximated)
    {
        /// <summary>§8.2's rows, exhaustively, with FS-02 §17's classification for <c>general</c>.</summary>
        internal static HorizontalRule Of(HorizontalAlignment alignment, ValueClass valueClass) => alignment switch
        {
            // general: text → left; numbers/dates/times → right; booleans and errors → center.
            // No indent: §8.4 admits it for left, right and distributed, and general is none of them.
            HorizontalAlignment.General => valueClass switch
            {
                ValueClass.Text => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: false, Approximated: false),
                ValueClass.Number or ValueClass.Date => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: false, Approximated: false),
                ValueClass.Boolean or ValueClass.Error => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(valueClass),
                    valueClass,
                    "A blank display has no content to align and is excluded before §8.2 is asked."),
            },
            HorizontalAlignment.Left => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Center => new(HorizontalKind.Edge, ContentEdge.Center, TakesIndent: false, Approximated: false),
            HorizontalAlignment.Right => new(HorizontalKind.Edge, ContentEdge.Right, TakesIndent: true, Approximated: false),
            HorizontalAlignment.Fill => new(HorizontalKind.Fill, ContentEdge.Left, TakesIndent: false, Approximated: false),
            HorizontalAlignment.CenterContinuous => new(HorizontalKind.CenterContinuous, ContentEdge.Center, TakesIndent: false, Approximated: false),

            // M4: rendered as left, approximated, W3010.
            //
            // The two differ on the indent, and which question that answers is worth stating,
            // because §8.2's fallback for both rows is the same words ("render as left") and `left`
            // takes an indent. §8.4 admits the indent for "left, right, and distributed" — a list of
            // *stated* alignments, and the alignment these cells state is `justify` and
            // `distributed`, not `left`. So the indent follows what the workbook asked for and not
            // what this release draws instead: `distributed` is on §8.4's list and keeps its indent,
            // `justify` is not on it and has none. Reading the fallback the other way — the drawn
            // alignment decides — would give `justify` an indent §8.4 never grants it, and would
            // make the M4 wrap sibling's arrival silently move the cell. Neither reading is stated
            // outright; this one is, here, and it is the one whose answer does not change when the
            // fallback does.
            HorizontalAlignment.Justify => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: false, Approximated: true),
            HorizontalAlignment.Distributed => new(HorizontalKind.Edge, ContentEdge.Left, TakesIndent: true, Approximated: true),
            _ => throw new ArgumentOutOfRangeException(
                nameof(alignment),
                alignment,
                "FS-01 §6.8 defines eight horizontal values and FS-03 §8.2 has a row for each."),
        };
    }

    /// <summary>
    /// FS-02 §17's <c>advance</c> delegate for one cell: the shaped advance of one character in the
    /// cell font at its size, measured without recording anything and remembered per character.
    /// </summary>
    /// <remarks>
    /// Shaped rather than read off <c>hmtx</c>, because §8.1's <c>adv(char)</c> is the width the
    /// character would draw at — for a character the cell font does not cover, that is the fallback
    /// face's advance, which only the shaping pipeline knows. A one-character run has no neighbour
    /// to kern with or ligate against, so for a covered character the two readings agree.
    /// </remarks>
    private sealed class CellAdvances
    {
        private readonly TextShaper _shaper;
        private readonly CellFont _font;
        private readonly uint? _colorOverride;
        private readonly ReportLocation _location;
        private readonly Dictionary<char, double> _measured = [];

        internal CellAdvances(TextShaper shaper, CellFont font, uint? colorOverride, ReportLocation location)
        {
            _shaper = shaper;
            _font = font;
            _colorOverride = colorOverride;
            _location = location;
        }

        internal double Of(char character)
        {
            if (!_measured.TryGetValue(character, out double advance))
            {
                advance = _shaper.Measure(
                    [CellFonts.Run(character.ToString(), _font, _colorOverride, props: null)],
                    _location).AdvancePt;
                _measured.Add(character, advance);
            }

            return advance;
        }
    }

    /// <summary>
    /// The display divided the way FS-06 §6 shapes it: one segment of styled runs per stretch of
    /// text, and the skips between them as pen movements with no glyphs (FS-02 §17 "Skip").
    /// </summary>
    private sealed class Pieces
    {
        private readonly List<Piece> _pieces;

        private Pieces(List<Piece> pieces, IReadOnlyList<IReadOnlyList<StyledRun>> segments, double skipWidth)
        {
            _pieces = pieces;
            Segments = segments;
            SkipWidth = skipWidth;
        }

        /// <summary>The text segments, in order — what <see cref="TextShaper.ShapeCell"/> is handed.</summary>
        internal IReadOnlyList<IReadOnlyList<StyledRun>> Segments { get; }

        /// <summary>The width of every skip, summed — pen movement that draws nothing.</summary>
        internal double SkipWidth { get; }

        /// <summary>Divides a display into pieces.</summary>
        /// <remarks>
        /// FS-02 §12 rule 3's re-application of rich runs happens here and only for the display it
        /// names: one <see cref="OutText"/> that is exactly the runs' concatenation. Anything else
        /// — literals around the <c>@</c>, a skip, a fill's copies — is the cell font's.
        /// </remarks>
        internal static Pieces Of(
            IReadOnlyList<OutSegment> segments,
            ModelValue value,
            CellDisplay display,
            CellFont font,
            CellAdvances advances)
        {
            List<Piece> pieces = [];
            List<IReadOnlyList<StyledRun>> texts = [];
            double skipWidth = 0.0;

            RichText? rich = value is ModelValue.Text text
                && display.Class == ValueClass.Text
                && segments.Count == 1
                && segments[0] is OutText only
                && string.Equals(only.Text, CfCellText.Flatten(text.Value), StringComparison.Ordinal)
                    ? text.Value
                    : null;

            foreach (OutSegment segment in segments)
            {
                switch (segment)
                {
                    case OutText outText:
                        IReadOnlyList<StyledRun> runs = rich is null
                            ? [CellFonts.Run(outText.Text, font, display.ColorOverride, props: null)]
                            : [.. rich.Runs.Select(run => CellFonts.Run(run.Text, font, display.ColorOverride, run.Props))];
                        pieces.Add(new Piece(texts.Count, 0.0));
                        texts.Add(runs);
                        break;

                    case OutSkip skip:
                        double advance = advances.Of(skip.Ch);
                        pieces.Add(new Piece(-1, advance));
                        skipWidth += advance;
                        break;

                    case OutFill:
                        throw new InvalidOperationException("A fill is resolved before the display is divided into pieces (FS-02 §17).");

                    default:
                        throw new InvalidOperationException(
                            $"FS-02 §1 defines three segment kinds and {segment.GetType().Name} is not one of them.");
                }
            }

            return new Pieces(pieces, texts, skipWidth);
        }

        /// <summary>The whole display's advance width: the shaped segments plus the skips.</summary>
        /// <param name="shaped">The cell as FS-06 shaped it, one line per <see cref="Segments"/> entry.</param>
        /// <returns>The advance width, in points.</returns>
        internal double Width(ShapedCell shaped)
        {
            double width = SkipWidth;
            foreach (ShapedLine line in shaped.Lines)
            {
                width += line.AdvancePt;
            }

            return width;
        }

        /// <summary>
        /// Emits one copy of the display with its pen starting at <paramref name="startX"/> on
        /// <paramref name="baseline"/>: each shaped segment's ops translated by the pen position
        /// its predecessors and the skips left it at, exactly as <see cref="ShapedLine"/>'s remarks
        /// describe the translation.
        /// </summary>
        internal void Place(ShapedCell shaped, double startX, double baseline, List<IrTextOp> into)
        {
            double pen = startX;
            foreach (Piece piece in _pieces)
            {
                if (piece.Segment < 0)
                {
                    pen += piece.SkipWidth;
                    continue;
                }

                ShapedLine line = shaped.Lines[piece.Segment];
                foreach (IrTextOp op in line.Ops)
                {
                    into.Add(op with { XPt = pen + op.XPt, YBaselinePt = baseline + op.YBaselinePt });
                }

                pen += line.AdvancePt;
            }
        }

        /// <summary>One piece: a text segment's index, or −1 and a skip's width.</summary>
        private readonly record struct Piece(int Segment, double SkipWidth);
    }
}
