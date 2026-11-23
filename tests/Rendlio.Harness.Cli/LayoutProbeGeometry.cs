using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §3 step 4's layout half — "mapped through grid metrics and pagination" — as it stands:
/// unavailable, and recorded as such.
/// </summary>
/// <remarks>
/// <para><strong>What was measured, on 2026-11-21 (RE-637).</strong> <c>Rendlio.Layout</c> computes
/// exactly what step 4 asks for and publishes none of it:</para>
/// <list type="bullet">
/// <item><description>FS-03 §2 and §3's grid metrics are built by <c>SheetGridBuilder</c>, which is
/// <see langword="internal"/>. The record it returns, <c>SheetGrid</c>, is public — a shape with no
/// way to obtain one.</description></item>
/// <item><description>FS-03 §6.3's pagination is <c>SheetPaginator</c>, also internal, and its
/// output records <c>SheetPages</c> and <c>AreaPages</c> — the two that carry the grid beside the
/// pages — are internal as well. <c>PageSlice</c> is public on the same terms as
/// <c>SheetGrid</c>.</description></item>
/// <item><description>FS-03 §6.5's placement is <c>PageGeometry.Place</c> returning a
/// <c>PagePlacement</c>: both internal.</description></item>
/// <item><description>That assembly's one <c>InternalsVisibleTo</c> names
/// <c>Rendlio.Layout.Tests</c>.</description></item>
/// <item><description>Its published entry point is <c>ILayoutEngine.Layout</c>, whose
/// <c>LayoutResult</c> is a <c>DocumentIr</c> plus one <c>SheetPageMap</c> per sheet — a name, a
/// printed flag and a page count. An <c>IrPage</c> carries a width, a height and a display list, so
/// nothing on it says which sheet it came from, let alone which rows and columns.</description></item>
/// </list>
/// <para><strong>So there is no published surface that maps a cell range to a page rectangle</strong>,
/// and this is what FS-13 §3 step 4's recorded-empty rule is for: the probe contributes an
/// explicitly empty set, a provenance record and an <c>HRN013</c> naming this reason, never a
/// silently empty region list. The <c>WorkbookProbeReader</c> half runs regardless, so the
/// diagnostic can also say how many chart frames and CF ranges the workbook held — an empty set
/// over a workbook with three charts and an empty set over a workbook with none are different
/// facts.</para>
/// <para><strong>Why nothing here reaches into layout anyway.</strong> Publishing a probe surface
/// is the FS-03 front's decision: the records that would carry it are provisional under that
/// module's own Open rows, and <c>Rendlio.Layout</c>'s csproj is explicit that a provisional number
/// on a public surface is a number that cannot move without being a breaking change. It is filed
/// against that front as a follow-up of RE-637. This project also may not bind a
/// <c>Rendlio.Report</c> type
/// (<c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c>) and <c>ILayoutEngine.Layout</c>
/// takes a <c>ReportBuilder</c>, so even the published entry point is out of reach from here —
/// which is a second, independent reason the seam is an interface rather than an adapter.</para>
/// </remarks>
internal sealed class LayoutProbeGeometry : ISheetProbeGeometry
{
    /// <summary>Why the layout half cannot run, in one clause and without a trailing stop.</summary>
    /// <remarks>
    /// A constant because two readers need it: the <c>HRN013</c> a run emits, and
    /// <c>WorkbookProbeReaderTests</c>, which holds the diagnostic against it rather than against a
    /// paraphrase.
    /// </remarks>
    internal const string Reason =
        "Rendlio.Layout publishes no probe-mode surface for FS-03 §2's grid metrics or §6.3's "
        + "pagination — SheetGridBuilder, SheetPaginator and PageGeometry are internal, and "
        + "ILayoutEngine.Layout returns a DocumentIr whose pages carry no sheet, slice or grid";

    /// <inheritdoc/>
    public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ct.ThrowIfCancellationRequested();

        return SheetGeometryOutcome.Unavailable(Reason);
    }
}
