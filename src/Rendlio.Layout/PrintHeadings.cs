using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §7's second half — <c>printOptions/@headings</c>, the row-number and column-letter band,
/// and the honest flag it earns until M4 builds one.
/// </summary>
/// <remarks>
/// <para>
/// <b>§7 states the whole of this milestone's behaviour.</b> "Headings
/// (<c>printOptions/@headings="1"</c>): row numbers and column letters in a band left of / above the
/// body. <b>M4.</b> Until then: feature <c>F-LAY-headings</c> reported <c>unsupported</c>,
/// <c>W3007</c>, exit code path 2 per FS-10." So nothing is drawn, nothing is reserved, and the pair
/// of entries below is the deliverable rather than a placeholder for one. Drawing an approximation
/// of the band would be the silent approximation FS-00 §3 R2 forbids; reserving space for one would
/// move every coordinate on the page for a band that is not there.
/// </para>
/// <para>
/// <b>The pair is what costs the run exit 2, and one missed pair is a gate failure.</b> FS-09 §4
/// makes any <c>unsupported</c> occurrence exit 2 whatever the warning's severity, and FS-03's
/// warning table gives <c>W3007</c> <c>warn</c> — the combination its own closing sentence names
/// ("severity <c>warn</c> rows above whose feature occurrence is <c>unsupported</c> participate in
/// exit code 2 per FS-10 §4"). A sheet that asked for headings and got neither entry would be a run
/// that printed a page missing a band and reported success.
/// </para>
/// <para>
/// <b>Once per sheet, at the decision.</b> The attribute is a sheet-level fact and the decision not
/// to draw the band is taken once for the sheet, so the entries are written where §5's resolution is
/// first consumed — before any page of it exists, and whether or not any does. A worksheet that
/// prints nothing (§4.2's <c>W3021</c>) still asked, and the band it asked for is still not drawn;
/// a chartsheet's setup resolves too (§4.3) and carries no <c>printOptions</c> to ask with, and a
/// dialog or macro sheet has no resolved setup at all — which is why the caller passes one rather
/// than a sheet.
/// </para>
/// <para>
/// <b>Static, unlike <see cref="GridlineLayer"/>.</b> There is no per-page work and no state to
/// accumulate across pages: the whole of §7's headings half is one branch on one resolved flag.
/// </para>
/// </remarks>
internal static class PrintHeadings
{
    /// <summary>The detail an <c>F-LAY-headings</c> occurrence carries (§7).</summary>
    /// <remarks>
    /// Static text with no cell contents in it, per FS-09 §5, and one wording for every occurrence:
    /// FS-09 §6 keeps the first non-null detail of an aggregate, "so a stage must vary the location
    /// and not the wording".
    /// </remarks>
    internal const string HeadingsDetail =
        "printOptions/@headings asks for the row-number and column-letter band, which is M4; no band "
        + "is drawn and no page space is reserved for one";

    /// <summary>§7's headings flag for one sheet.</summary>
    /// <param name="sheet">The sheet, for the occurrence's location.</param>
    /// <param name="setup">The sheet's resolved page setup (§5).</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Report(Sheet sheet, ResolvedPageSetup setup, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(report);

        if (!setup.PrintHeadings)
        {
            return;
        }

        var location = ReportLocation.ForSheet(sheet.Name);
        report.Warn(
            LayoutWarnings.HeadingsNotSupported,
            LayoutWarnings.Severity(LayoutWarnings.HeadingsNotSupported),
            [],
            location);
        report.Add(Features.F_LAY_Headings, FeatureStatus.Unsupported, location, HeadingsDetail);
    }
}
