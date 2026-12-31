using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// Everything <see cref="ChartRenderer.Plan"/> needs that is not the chart: the conversion's text
/// pipeline, its theme, its number-format engine and the accumulator every decision writes to.
/// </summary>
/// <remarks>
/// <para>
/// <b><see cref="Fonts"/> and <see cref="Shaper"/> must be the conversion's own instances</b> — the
/// two <c>Rendlio.Layout.LayoutInputs</c> carries, not a second pair built for charts. It is an
/// invariant rather than a preference: <c>IrTextOp.FontId</c> indexes <c>DocumentIr.Fonts</c>, and
/// that table is the <see cref="FontResolver"/>'s id space. A chart shaped through a second resolver
/// would emit ids from a second table, and the PDF would draw its axis labels with whichever face
/// the sheet's table happened to have at that index. The same instance is also what keeps FS-06
/// §11.1's subset union complete: every gid a chart draws is recorded on the shaper the host later
/// hands to <c>FontSubsetter.SubsetAll</c>, so a chart's glyphs are in the embedded subset.
/// <c>ChartFramePainterTests.The_painter_shapes_through_the_conversions_own_resolver</c> is the pin.
/// </para>
/// <para>
/// <b><see cref="Theme"/> is nullable because a workbook may declare no theme part</b> (FS-01
/// §6.7 rule 5, and <c>spec/fixtures/CHT/detect-families</c> is a package with none). What §4 and §7
/// then paint is FS-05 <b>OPEN-32</b>; <see cref="SeriesPalette"/> and <see cref="ChartRenderer"/>
/// carry the documented fallback.
/// </para>
/// <para>
/// <b><see cref="Report"/> is written from the plan and never from the paint</b> (FS-00 §3 R2). A
/// frame straddling a page break is painted once per page and planned once, so an occurrence written
/// at paint time would count that chart twice.
/// </para>
/// </remarks>
/// <param name="Fonts">The conversion's font resolver (FS-06 §1).</param>
/// <param name="Shaper">The conversion's shaper — the same one the sheet's cells shape through.</param>
/// <param name="Theme">The workbook's resolved theme, or <see langword="null"/> when it declares none.</param>
/// <param name="NumberFormats">FS-02's engine, for §5's axis labels.</param>
/// <param name="Culture">The run's culture (FS-02 §1), for the same.</param>
/// <param name="Date1904">The workbook's epoch (FS-02 §9), for the same.</param>
/// <param name="Palette">The workbook's indexed palette (FS-01 §6.7.1), for the same.</param>
/// <param name="Report">The run's accumulator (FS-09 §6).</param>
public sealed record ChartRenderContext(
    FontResolver Fonts,
    TextShaper Shaper,
    ResolvedTheme? Theme,
    INumberFormatEngine NumberFormats,
    CultureSpec Culture,
    bool Date1904,
    IReadOnlyList<uint> Palette,
    ReportBuilder Report)
{
    /// <summary>
    /// Whether the workbook is a strict one, whose first days are other dates (FS-02 §10.1 rule 8): Excel
    /// labels a date axis that begins at nought by them.
    /// </summary>
    public bool StrictDates { get; init; }
}
