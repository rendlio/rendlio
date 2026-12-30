using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §3.2 steps 2 and 3 over the §8 cell pass itself — one cell laid out as the page will lay
/// it out, and the three numbers §3.2 reads off the result.
/// </summary>
/// <remarks>
/// <para>
/// <b>The §8 pass and not a second measurement of it.</b> Step 3's <c>contentH</c> is stated in
/// three sections' terms — §8.5's line count "at the cell's inner width", §8.6 step 2's <c>h′</c>,
/// and §8.6's <c>clusters × lineHeight</c> for a stacked cell — and every one of those is a
/// consequence of decisions §8 makes on the way to drawing the cell: FS-02's display, §17's width
/// rules, §8.4's indent, §8.5's fill. A pass that re-derived them would be a second arithmetic free
/// to disagree with the one the page draws, and the row height and the block inside it would drift
/// apart. So this asks <see cref="CellContentLayout"/> and reads <see cref="CellContent.LineCount"/>,
/// <see cref="CellContent.RotatedHeightPt"/> and <see cref="CellContent.StackedHeightPt"/> — the
/// three members that record already exists to publish, each documented as §3.2's.
/// </para>
/// <para>
/// <b>Its own accumulator, and its own shaper over the conversion's resolver.</b> Every cell this
/// measures is a cell §12's layer 6 lays out again, per page, on the run's own report — so a
/// measuring pass sharing that report would double every FS-02 diagnostic, every §8.2 alignment
/// occurrence and every FS-06 §6.7 missing-glyph entry the cells earn. The duplicates go to a
/// second <see cref="ReportBuilder"/> over the run's own <see cref="ReportBuilder.Messages"/> and
/// are dropped; what this pass alone decides — <c>F-LAY-row-auto</c> — is recorded by
/// <see cref="RowAutoHeight"/> on the run's.
/// </para>
/// <para>
/// <b>The resolver is shared and the shaper is not.</b> FS-06 §1's resolver memoises, so a face is
/// resolved once for the conversion however many passes ask for it: its substitutions and its
/// <c>IrFontId</c>s stay one numbering, which is what keeps the IR's <c>fonts[]</c> the table
/// FS-08 §3 defines. The shaper is per-report — it writes §6.7's per-cell entries at the moment it
/// shapes — so this pass owns one of its own, and that one's
/// <see cref="TextShaper.Usage"/> is discarded on purpose: FS-06 §11.1's union is over the gids the
/// document <em>draws</em>, and a row measurement draws nothing. <see cref="TextShaper.Measure"/>'s
/// own remarks make the same point for the same reason.
/// </para>
/// <para>
/// <b>The ordinary cell never reaches that layout, and that is a proof rather than an
/// optimisation.</b> <see cref="CannotRaise"/> decides it from the alignment, the font and FS-02's
/// display alone — no shaping, no §8 pass — and the cells it excludes are exactly the ones that can
/// neither trigger §3.2 nor raise its maximum. It matters twice over: a §8 layout per cell of every
/// auto-height row would lay a workbook out twice, and FS-06 §1's script-fallback reporting is per
/// <em>hop</em> rather than per face (the resolver is shared, so those occurrences reach the run's
/// report from either pass), so a measurement of a cell that cannot matter would inflate
/// <c>F-TXT-resolution</c> for a page that shapes the same text once. What is left measured is
/// §3.2's own subject: wrapped cells, rotated cells, cells with a hard LF, and cells whose font is
/// taller than the row. For those — and only where the text needs a §6.4 hop at all — the fallback
/// occurrences <em>are</em> counted twice. That is the same deviation FS-02 §17 rule 2's own width
/// measurement already carries, which
/// <c>CellContentLayoutTests.The_measurement_that_decides_the_hash_still_reports_the_families_the_page_never_shows</c>
/// documents and which RE-970 owns; the fix is <c>FontResolver</c>'s, because suppressing §1's
/// report for a measurement without also suppressing the memo would lose the row for a later cell
/// that <em>does</em> draw the family.
/// </para>
/// <para>
/// <b>Disposable</b>, because the shaper it owns holds HarfBuzz faces. One instance per
/// <see cref="ILayoutEngine.Layout"/> call, used by the single-threaded pagination walk; the caller
/// that builds it disposes it.
/// </para>
/// </remarks>
internal sealed class AutoHeightCells : IAutoHeightCells, IDisposable
{
    private readonly TextShaper _shaper;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly CellContentLayout _cells;
    private readonly CheckpointCounter? _checkpoints;
    private bool _disposed;

    /// <summary>Builds the seam over one conversion's inputs, culture and date system.</summary>
    /// <param name="inputs">The engine's inputs — styles, the Normal face and size, and the FS-06 §1 resolver.</param>
    /// <param name="culture">The render culture (<see cref="RenderOptions.Culture"/>).</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="report">
    /// The run's accumulator. It is read for its <see cref="ReportBuilder.Messages"/> and never
    /// written to: what this pass records goes to the second accumulator built here, and
    /// <c>F-LAY-row-auto</c> is <see cref="RowAutoHeight"/>'s to write on the run's own.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal AutoHeightCells(
        LayoutInputs inputs,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);

        var measured = new ReportBuilder(report.Messages);
        _shaper = new TextShaper(inputs.Fonts, measured);
        _fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        _display = new CellDisplayFormatter(inputs.Styles, culture, dateSystem, measured, inputs.Regional);
        _cells = new CellContentLayout(_shaper, _fonts, _display, inputs.Styles, measured);
        _checkpoints = inputs.Governor is { } governor
            ? CheckpointCounter.PerRow(governor, PipelineStage.Layout)
            : null;
    }

    /// <inheritdoc/>
    public AutoHeightCell? Of(CellSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _checkpoints?.Advance();

        var location = ReportLocation.ForCell(site.Sheet.Name, site.Cell.Ref.ToA1());

        // FS-02 before FS-06, and not only for the pruning below: a cell that displays nothing
        // resolves no font in the §8 pass either, and resolving one here would put a family in the
        // IR's fonts[] (FS-08 §3) that no op on any page addresses.
        //
        // A cell that survives CannotRaise has its display formatted a SECOND time inside
        // CellContentLayout.Layout, because that pass takes a cell and not a display. Both writes
        // go to the dropped accumulator so the report is unaffected, and it is one number format
        // on a path that is already laying the cell out twice — but it is a real cost and is
        // stated rather than left to be rediscovered. Threading the display through Layout would
        // widen §8's signature for §3.2's benefit alone.
        CellDisplay display = _display.Display(
            site.Cell.Value,
            site.Format,
            site.Errors,
            location,
            site.Sheet.ShowZeros);
        if (!display.IsVisible)
        {
            return null;
        }

        // Step 2, at the cell font's own size. Not the size §8.7 may have shrunk to: §8.7's own
        // sentence is that shrink-to-fit "never changes row height", and §3.2's closing paragraph
        // says it from this side.
        CellFont font = _fonts.Of(site.Format.FontId);
        double lineHeightPt = _fonts.MetricsOf(_fonts.Resolve(font.Key, location)).LineHeightPt(font.SizePt);

        if (CannotRaise(site, display, lineHeightPt))
        {
            return null;
        }

        // Step 1's "has a display string" in full — a display §17's width rules emptied, and a
        // stacked cell whose text FS-06 §6.1 filtered away, both lay out to nothing.
        // The row grows to the whole of a turned value, so it is measured before §8.1 may replace it.
        CellContent? content = _cells.Layout(site, measuresRow: true);
        if (content is null)
        {
            return null;
        }

        // Step 3's three readings of contentH, in the order that makes each one's condition its own:
        // a stacked cell is not divided into lines at all (§8.6), an angled one is measured by its
        // rotated bounding box, and everything else is `lines × lineHeightPt` — which is also the
        // plain cell's `1 × lineHeightPt`, since §8.5 always yields at least one line.
        double contentHeightPt = content.StackedHeightPt
            ?? content.RotatedHeightPt
            ?? (content.LineCount * lineHeightPt);

        return new AutoHeightCell(
            lineHeightPt,
            contentHeightPt,
            Divides: content.StackedHeightPt is null && content.LineCount > 1);
    }

    /// <summary>
    /// Whether this cell can neither trigger §3.2 nor raise its maximum — so that measuring it
    /// could not change the row's height whatever the answer came out as.
    /// </summary>
    /// <param name="site">The cell, with the row's base height.</param>
    /// <param name="display">FS-02's display for it.</param>
    /// <param name="lineHeightPt">Step 2's line height for its font.</param>
    /// <returns>Whether the cell can be skipped.</returns>
    /// <remarks>
    /// <para>
    /// <b>The four trigger arms, and step 5's maximum, taken together.</b> A cell that does not
    /// wrap (§8.5's trigger, <see cref="CellContentLayout.WrapApplies"/>), states no rotation and
    /// carries no hard LF is divided into exactly one line by §8.5, so step 3 gives it
    /// <c>contentH = 1 × lineHeightPt</c> and step 4 gives it
    /// <c>need = RoundUpToMultipleOf(lineHeightPt + 1.5, 0.75)</c>. When that need is already
    /// inside the base, step 5's maximum cannot move — and the fourth trigger arm ("a font whose
    /// single-line height exceeds the base height") cannot fire either, since
    /// <c>lineHeightPt &lt; lineHeightPt + 1.5 ≤ need ≤ base</c>. So the cell is provably inert and
    /// the section's answer is the same with it and without it.
    /// </para>
    /// <para>
    /// <b>The LF test is on FS-02's display and is deliberately one-sided.</b> §17's width rules
    /// run after this and can only <em>remove</em> a break — rule 3's <c>#</c> repeats and the fill
    /// paragraph's copies carry none — so a display with an LF is measured in full and may turn out
    /// to be one line, while a display without one cannot become two. Rich text needs no separate
    /// test: FS-02 §12 rule 3 makes the display exactly the concatenation of the runs, which is
    /// what these segments are.
    /// </para>
    /// </remarks>
    private static bool CannotRaise(CellSite site, CellDisplay display, double lineHeightPt)
    {
        CellAlignment alignment = site.Format.Alignment;
        if (CellContentLayout.WrapApplies(alignment) || alignment.TextRotation != 0)
        {
            return false;
        }

        if (GridMath.AutoHeightNeedPt(lineHeightPt) > site.HeightPt + LayoutConstants.Eps)
        {
            return false;
        }

        foreach (OutSegment segment in display.Segments)
        {
            if (segment is OutText text && text.Text.Contains(CellLines.HardBreak, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shaper.Dispose();
    }
}
