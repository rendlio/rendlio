using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7's headings half — the honest flag <c>printOptions/@headings</c> earns until M4 builds
/// the band.
/// </summary>
/// <remarks>
/// <b>The pair is the deliverable, and one half of it missing is a gate failure.</b> §7 states both
/// ("feature <c>F-LAY-headings</c> reported <c>unsupported</c>, <c>W3007</c>, exit code path 2 per
/// FS-10"), and FS-09 §4 turns exit 2 on the <em>occurrence</em> while FS-03's warning table gives
/// the code <c>warn</c> — so a run that raised the warning and recorded nothing would exit 1, and one
/// that recorded the occurrence and said nothing would leave the user's log silent. Both halves are
/// therefore asserted separately, and both are asserted absent on the sheet that did not ask.
/// </remarks>
public sealed class PrintHeadingsTests
{
    [Fact]
    public void A_sheet_that_asks_for_headings_earns_W3007_and_an_unsupported_occurrence()
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintHeadings.Report(Of(name: "Sheet1"), Setup(headings: true), report);

        CompatibilityReport built = LayoutReport.Seal(report);

        ReportWarning warning = built.Warnings(LayoutWarnings.HeadingsNotSupported).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location.ShouldBe(ReportLocation.ForSheet("Sheet1"));
        warning.Message.ShouldBe("Row/column headings printing not supported until M4");

        FeatureEntry entry = built.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_LAY_Headings);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("Sheet1")]);
        entry.Detail.ShouldBe(PrintHeadings.HeadingsDetail);
    }

    /// <summary>The control arm: an attribute the file does not state asks for nothing.</summary>
    /// <remarks>
    /// <c>false</c> and not merely "absent": §5.5 resolves an absent <c>@headings</c> to
    /// <see langword="false"/>, so the resolved flag is the only thing this half reads and a sheet
    /// that stated <c>headings="0"</c> has to answer the same way.
    /// </remarks>
    [Fact]
    public void A_sheet_that_does_not_ask_earns_neither()
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintHeadings.Report(Of(name: "Sheet1"), Setup(headings: false), report);

        CompatibilityReport built = LayoutReport.Seal(report);
        built.Warnings.ShouldBeEmpty();
        built.Features.ShouldBeEmpty();
    }

    /// <summary>The detail is static text with no cell contents in it (FS-09 §5).</summary>
    /// <remarks>
    /// One wording for every occurrence, because FS-09 §6 keeps the first non-null detail of an
    /// aggregate — "so a stage must vary the location and not the wording". Two sheets, one entry,
    /// two locations, one detail.
    /// </remarks>
    [Fact]
    public void Two_sheets_aggregate_onto_one_entry_with_one_wording()
    {
        ReportBuilder report = LayoutReport.Builder();
        PrintHeadings.Report(Of(name: "First"), Setup(headings: true), report);
        PrintHeadings.Report(Of(name: "Second", index: 1), Setup(headings: true), report);

        FeatureEntry entry = LayoutReport.Seal(report).Features.ShouldHaveSingleItem();
        entry.Count.ShouldBe(2);
        entry.Locations.ShouldBe([ReportLocation.ForSheet("First"), ReportLocation.ForSheet("Second")]);
        entry.Detail.ShouldBe(PrintHeadings.HeadingsDetail);
        PrintHeadings.HeadingsDetail.ShouldNotContain("First");
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = Of();
        ResolvedPageSetup setup = Setup(headings: true);
        ReportBuilder report = LayoutReport.Builder();

        Should.Throw<ArgumentNullException>(() => PrintHeadings.Report(null!, setup, report));
        Should.Throw<ArgumentNullException>(() => PrintHeadings.Report(sheet, null!, report));
        Should.Throw<ArgumentNullException>(() => PrintHeadings.Report(sheet, setup, null!));
    }

    /// <summary>A resolved setup that differs from the default in nothing but the headings flag.</summary>
    private static ResolvedPageSetup Setup(bool headings) => new(
        PaperWPt: 612.0,
        PaperHPt: 792.0,
        Landscape: false,
        ScalePercent: 100,
        FitToWidth: null,
        FitToHeight: null,
        new MarginsPt(0.0, 0.0, 0.0, 0.0, 0.0, 0.0),
        HCenter: false,
        VCenter: false,
        PageOrder.DownThenOver,
        PrintGridlines: false,
        headings,
        ErrorDisplay.Displayed,
        FirstPageNumber: 1,
        UseFirstPageNumber: false,
        HeaderFooterSpec.Defaults);
}
