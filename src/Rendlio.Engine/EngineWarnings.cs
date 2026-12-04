using Rendlio.Charts;
using Rendlio.Layout;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Render.Pdf;
using Rendlio.Render.Png;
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
/// The set is the tables that exist, and it is neither one per FS module nor one per project:
/// <c>Rendlio.Layout</c> publishes three, FS-03's <see cref="LayoutWarnings"/>, FS-04's
/// <see cref="CfWarnings"/> and FS-19's <see cref="ShapeWarnings"/>, while FS-07's <c>W7xxx</c>
/// block is published in <em>two</em> tables — <see cref="PdfWarnings"/>' four rows and
/// <see cref="PngWarnings"/>' one. FS-00 §8 gives the block to one module rather than one per
/// back-end, and an earlier draft of this paragraph read the consequence the other way round: that
/// <c>Rendlio.Render.Png</c> would emit from the PDF project's table rather than publish its own.
/// It cannot — FS-00 §4 makes the two back-ends siblings that must not reference each other, so the
/// raster front can no more name <c>PdfWarnings.ImageTranscoded</c> than the PDF front can name
/// <c>PngWarnings.ImageNotDrawn</c> — and a shared table below both would put one module's message
/// text in a leaf library that owns no FS section. So the block is partitioned between two tables
/// and composed here, which is exactly what <see cref="WarningMessageTable.Combine"/> makes safe:
/// it throws rather than picking a winner, so a row claimed on both sides fails at this line.
/// FS-05's <see cref="ChartWarnings"/> joined the expression with the §12 detection stage, and
/// nineteen of its twenty-one rows are still unraised for the reason the next sentence gives.
/// <b>One of FS-07's five rows is raised</b> — W7005, by FS-07 §11's image row — <b>and none of
/// FS-19's sixteen</b>, RE-1228 having written that module and its fixtures and rendering nothing.
/// The other four and all sixteen are composed in anyway: the alternative is a table that first
/// appears in the change that first warns, which is the one ordering that cannot be tested before
/// it matters.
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
        .Combine(PdfWarnings.Messages)
        .Combine(PngWarnings.Messages);
}
