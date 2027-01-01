using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// The layout stage (FS-03 §13, §1) — stage 5 of FS-00 §3's pipeline, and the only entry point into
/// this module.
/// </summary>
/// <remarks>
/// <para>
/// <b>A pure function of (model, options).</b> FS-03 §1 states it and FS-00 §3 R4 generalises it:
/// given identical inputs the <see cref="DocumentIr"/> is byte-identical when serialized canonically.
/// No clock, no locale, no randomness — RENDLIO001 and RENDLIO002 enforce the first and the last, and
/// <see cref="RenderOptions.Culture"/> and <see cref="RenderOptions.ReferenceDateTime"/> are why the
/// middle one needs no ambient read. Every comparison that could be FP-sensitive uses the tolerance
/// FS-03 §1 states.
/// </para>
/// <para>
/// <b>The report is threaded in, not returned</b> (FS-00 §3 R2, FS-03 §1): every deviation this
/// module decides — a clip, a substitution, an approximation — is written to the
/// <see cref="ReportBuilder"/> at the moment of decision with a feature id and a warning code from
/// FS-03's own tables, rather than reconstructed afterwards from the IR. That is the opposite
/// arrangement from FS-02's <c>INumberFormatEngine</c>, which returns its diagnostics — and
/// deliberately so: FS-02 §1 chose that because <c>Rendlio.NumberFormats</c> is a leaf library with
/// no reference to <c>Rendlio.Report</c>, a constraint this stage does not have.
/// </para>
/// <para>
/// <b>What it does not do.</b> No I/O: FS-00 §3 R3 confines reading to PARSE and writing to EMIT. No
/// paper — nothing here knows about PDF or PNG, and FS-00 §3 R1 makes the IR the only thing the
/// emitters see.
/// </para>
/// </remarks>
public interface ILayoutEngine
{
    /// <summary>
    /// Turns a resolved workbook into a page sequence: the IR to emit, and the per-sheet page counts
    /// the compatibility report publishes.
    /// </summary>
    /// <param name="model">
    /// The immutable workbook model (FS-01): styles flattened, colours already resolved to sRGB, the
    /// print markup carried verbatim on <c>Sheet.Print</c> for §5 to resolve.
    /// </param>
    /// <param name="options">The four options FS-03 consumes — see <see cref="RenderOptions"/>.</param>
    /// <param name="report">
    /// The accumulator every stage shares (FS-09). Written to as decisions are made, never read back.
    /// </param>
    /// <returns>The IR and the page maps.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="Rendlio.Ooxml.ResourceLimitException">
    /// The workbook passes one of FS-12 §5's three layout-stage caps, all <c>resource-limit</c>, exit 4:
    /// its print areas' grids total more rows and columns than <c>RENDLIO_MAX_GRID_ENTRIES</c> allows
    /// (W8114), charged per sheet before the first of its grids is built; or it paginates to more
    /// pages than <c>RENDLIO_MAX_PAGES</c> allows (W8113), charged per print area the moment its axes
    /// are cut; or its edited pictures and painted effects have more pixels than
    /// <c>RENDLIO_MAX_EDITED_PIXELS</c> allows (W8115), charged before a picture is decoded or an effect painted.
    /// Each throw precedes the allocation it refuses, and the run ends under FS-12 §10's
    /// no-partial-output protocol instead of returning a clamped document.
    /// </exception>
    public LayoutResult Layout(WorkbookModel model, RenderOptions options, ReportBuilder report);
}

/// <summary>
/// What the layout stage produces (FS-03 §13, §1's "Output" line).
/// </summary>
/// <remarks>
/// Two outputs rather than one, because they have two consumers: FS-00 §3 R1 sends
/// <see cref="Ir"/> to the emitters and nothing else, while <see cref="PageMaps"/> is report data that
/// must never influence what is drawn. Keeping them apart is what stops a later child reaching into
/// the report to decide a page.
/// </remarks>
/// <param name="Ir">
/// The display list (FS-08), pages in output order — §6.4's order within a sheet, and FS-10's sheet
/// selection order across them.
/// </param>
/// <param name="PageMaps">
/// One entry per sheet the run considered, in the same order, <b>including</b> sheets that printed
/// nothing. Ordered because FS-09's <c>sheets[]</c> is, and because FS-00 §3 R4 admits no
/// enumeration-order dependence anywhere the report or the IR can see.
/// </param>
public sealed record LayoutResult(DocumentIr Ir, IReadOnlyList<SheetPageMap> PageMaps);

/// <summary>
/// What one sheet contributed to the output (FS-03 §13; feeds FS-09's <c>sheets[]</c> and the
/// document's <c>pages</c> total).
/// </summary>
/// <remarks>
/// <c>Rendlio.Report</c>'s <c>SheetEntry</c> is the published row and carries three of these four
/// fields; the page count is the one this stage adds, because FS-09's document-level <c>pages</c> is
/// the sum over the printed sheets and only pagination knows the addends. The report adapter maps
/// this to a <c>SheetEntry</c> — this type is not itself a schema type, so FS-09's field names and
/// FS-03's member names are free to differ.
/// </remarks>
/// <param name="SheetIndex">
/// The sheet's index in the workbook, as <c>Rendlio.Model.Sheet.Index</c> assigns it — the workbook's
/// own order, not the position of this entry, which is FS-10's selection order.
/// </param>
/// <param name="SheetName">The sheet's name, verbatim from the model.</param>
/// <param name="Printed">
/// Whether the sheet produced at least one page. §4.2 is the case that makes this its own fact: a
/// sheet with no significant cells "emits zero pages, <c>sheets[].printed=false</c>, <c>W3021</c>".
/// </param>
/// <param name="PageCount">
/// How many pages the sheet contributed — summed across all of its print-area ranges (§6.4), and
/// <c>0</c> exactly when <paramref name="Printed"/> is <see langword="false"/>.
/// </param>
public sealed record SheetPageMap(int SheetIndex, string SheetName, bool Printed, int PageCount);
