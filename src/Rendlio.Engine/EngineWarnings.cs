using Rendlio.Charts;
using Rendlio.Layout;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Render.Pdf;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Engine;

/// <summary>
/// Every warning code the engine can raise, in one table. FS-09 §6 has each module contribute its
/// own range (FS-00 §8) and the engine compose them; this is that composition, and the orchestrator
/// is where it belongs because it is the only project that references everything (FS-00 §4).
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="ReportBuilder"/> can only record a code its table knows — <c>Warn</c> throws
/// otherwise — and FS-12 §10.4 makes the report unconditional, so a run whose builder was composed
/// from the wrong subset would reach the one place a warning may not be lost. Composing all of
/// them once, here, is what makes that impossible to get wrong per call site.
/// </para>
/// <para>
/// The set is the tables that exist, and it is one per FS module rather than one per project:
/// <c>Rendlio.Layout</c> publishes three, FS-03's <see cref="LayoutWarnings"/>, FS-04's
/// <see cref="CfWarnings"/> and FS-19's <see cref="ShapeWarnings"/>, while FS-07's
/// <see cref="PdfWarnings"/> covers both emitters — FS-00 §8 gives <c>W7xxx</c> to one module, not
/// one per back-end, so <c>Rendlio.Render.Png</c> will emit from this table rather than publish a
/// second. FS-05's <see cref="ChartWarnings"/> joined the expression with the §12 detection stage,
/// and nineteen of its twenty-one rows are still unraised for the reason the next sentence gives.
/// <b>None of FS-07's three rows is raised yet, and none of FS-19's sixteen</b> — RE-1228 wrote that
/// module and its fixtures and renders nothing — and they are composed in anyway: the alternative is
/// a table that first appears in the change that first warns, which is the one ordering that cannot
/// be tested before it matters.
/// <b>A module that gains a table joins this expression in the same change</b> —
/// <see cref="WarningMessageTable.Combine"/> throws on a duplicate code, so two modules claiming
/// one code fails the build's own tests rather than resolving silently, and a module left out of it
/// fails at the first <c>Warn</c> its own stage reaches. That second half is no longer left to
/// whoever remembers it: <c>ConversionEngineTests</c> censuses every warning-code constant the
/// module assemblies declare against this table, so a table that is added and not joined fails on
/// the day it is added rather than the day it first warns.
/// </para>
/// </remarks>
public static class EngineWarnings
{
    /// <summary>The composed code → template table for a conversion.</summary>
    public static WarningMessageTable Messages { get; } = ParseWarnings.Messages
        .Combine(NumberFormatMessages.Messages)
        .Combine(SecurityWarnings.Messages)
        .Combine(TextWarnings.Messages)
        .Combine(RecalcWarnings.Messages)
        .Combine(LayoutWarnings.Messages)
        .Combine(ShapeWarnings.Messages)
        .Combine(ChartWarnings.Messages)
        .Combine(CfWarnings.Messages)
        .Combine(LicenseWarnings.Messages)
        .Combine(PdfWarnings.Messages);
}
