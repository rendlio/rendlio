using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// Every warning table the LAYOUT stage can raise a code from, composed once — the table a caller
/// that builds its own <see cref="ReportBuilder"/> for this stage has to use.
/// </summary>
/// <remarks>
/// <para>
/// <b>A short table does not drop a warning, it throws.</b>
/// <c>WarningMessageTable.Format</c> raises an <see cref="ArgumentException"/> for a code it has no
/// template for, and <c>ReportBuilder.Warn</c> formats eagerly — so the first decision that reaches
/// a missing row ends the stage in an exception naming no rule, on whatever workbook happens to
/// trip it. That is why this is one expression in one place rather than a list each caller
/// remembers: FS-03's <c>LayoutConstants</c> makes the same argument about numbers, and a table with
/// two spellings is a table a change can widen in one of them.
/// </para>
/// <para>
/// <b>The six fronts, and why each is reachable from a stage that only lays out pages — except the
/// one that is not, which says so.</b>
/// </para>
/// <list type="bullet">
/// <item><description><c>LayoutWarnings</c> — FS-03's own W3xxx.</description></item>
/// <item><description><c>ShapeWarnings</c> — FS-19's W42xx, raised by <c>ShapeFramePainter</c> and
/// <c>DrawingLayer</c> since RE-1162 phase 4a drew §12's layer 7. <b>The table was composed in one
/// change before that and reachable from nothing for two.</b> RE-1228 wrote FS-19, its registry
/// rows and its five fixtures and rendered nothing; the alternative was a table that first appears
/// in the change that first warns, which is the one ordering that cannot be tested before it
/// matters — FS-19's "Warning codes" section makes that argument and <c>EngineWarnings</c> takes
/// the same one. <c>ConversionEngineTests</c>' census is what holds both.</description></item>
/// <item><description><c>CfWarnings</c> — FS-04's W25xx, through the evaluation of the sheets' rules. FS-00 §4 puts
/// conditional-format evaluation in this stage.</description></item>
/// <item><description><c>TextWarnings</c> — FS-06's W5xxx, through the faces §3.2's measurement and
/// §8's cell pass resolve and the runs §11 shapes. Every workbook that declares Calibri raises one,
/// so this is the front that is always reached.</description></item>
/// <item><description><c>NumberFormatMessages</c> — FS-02's W21xx, through the display formatter
/// §8's cell pass lays a value out with.</description></item>
/// <item><description><c>ParseWarnings</c> — FS-01's codes. <b>Reachable from two sites</b>, and
/// neither is a defensive inclusion. <c>CfDxfReport.WarnReportableNumberFormat</c> raises
/// <c>ParseWarnings.UnknownNumberFormatId</c> (W2001) for a CF <c>dxf</c> whose <c>numFmt</c> claims
/// an id the style table cannot resolve. FS-01 §6.3's ladder documents its contract as "the caller
/// emits", and §6's <c>numFmt</c> facet is a caller — this module — because a style read cannot tell
/// a dxf a CF rule uses from one a table style uses. Left out until RE-1073 review round 1 measured
/// a probe throwing on such a workbook; <c>LayoutProbeTests</c>' census is what holds it now. And
/// since RE-1254 <see cref="SvgPictureArm"/> raises FS-01 §2.1.1's <b>W4104</b> and <b>W4105</b> at
/// the moment layer 7 decides what an SVG picture draws — FS-01 owns the two codes and states them
/// per picture, and only this stage knows the picture's fate.
/// </description></item>
/// </list>
/// <para>
/// <c>EngineWarnings</c> is the conversion-wide superset and starts from the same
/// <c>ParseWarnings</c> row, so a host that threads its own accumulator into
/// <see cref="ILayoutEngine.Layout"/> was never short. This exists for the callers that are not that
/// host: <see cref="LayoutProbe"/>, which composes an accumulator it discards, and the module's own
/// fixture runner.
/// </para>
/// </remarks>
internal static class LayoutStageMessages
{
    /// <summary>The composed code → template table for one layout stage.</summary>
    internal static WarningMessageTable Messages { get; } = LayoutWarnings.Messages
        .Combine(ShapeWarnings.Messages)
        .Combine(CfWarnings.Messages)
        .Combine(TextWarnings.Messages)
        .Combine(NumberFormatMessages.Messages)
        .Combine(ParseWarnings.Messages);
}
