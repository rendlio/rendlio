using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>One workbook's §5 resolutions, and the single report all of them wrote to.</summary>
/// <param name="Setups">Each sheet's resolved page setup, in workbook order.</param>
/// <param name="Report">The report the whole workbook produced.</param>
internal sealed record WorkbookRunResult(
    IReadOnlyList<ResolvedPageSetup> Setups,
    CompatibilityReport Report);

/// <summary>
/// A report flattened to a list of strings, so two of them can be compared as one assertion.
/// </summary>
/// <remarks>
/// Every field that a §5 run can influence is in the string and nothing else is: the envelope's
/// members are the caller's, and the timings are the one part of a report that varies between runs
/// of the same input (<c>Timings</c>' own remarks). Comparing the projection rather than the reports
/// keeps a failure readable — the differing line is printed, not two whole object graphs.
/// </remarks>
internal static class ReportShape
{
    /// <summary>The comparable projection of a report.</summary>
    /// <param name="report">The report.</param>
    /// <returns>Its warnings then its feature entries, each as one line, in report order.</returns>
    internal static IReadOnlyList<string> Of(CompatibilityReport report) =>
    [
        .. report.Warnings.Select(static warning => string.Create(
            CultureInfo.InvariantCulture,
            $"W {warning.Code} {warning.Severity} [{warning.Location?.Sheet}] {warning.Message}")),
        .. report.Features.Select(static entry => string.Create(
            CultureInfo.InvariantCulture,
            $"F {entry.Id} {entry.Status} x{entry.Count} "
                + $"[{Sheets(entry.Locations)}]{(entry.LocationsTruncated ? "…" : string.Empty)} {entry.Detail}")),
        .. new[] { string.Create(CultureInfo.InvariantCulture, $"exit {report.Result.ExitCode}") },
    ];

    /// <summary>The sheet names a location list carries, in the order the report published them.</summary>
    /// <param name="locations">The locations.</param>
    /// <returns>The names, comma-separated.</returns>
    internal static string Sheets(IReadOnlyList<ReportLocation> locations) =>
        string.Join(',', locations.Select(static location => location.Sheet));
}

/// <summary>
/// FS-03 §5 driven the way FS-03 §12 will drive it: every sheet of a workbook resolved through
/// <b>one</b> <see cref="ReportBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every other §5 test gives each resolution a builder of its own, which is what makes their
/// silences readable — and it is also why none of them reaches the accumulator behaviour the
/// assembly stage will depend on. FS-09 §6 aggregates a feature by <c>(id, status)</c> across
/// locations and keeps at most <see cref="ReportBuilder.MaxLocations"/> of them, so three claims
/// that are trivially true for one sheet stop being trivial for twenty-five: a substituted paper
/// size must not launder itself into the faithful entry the other sheets earned, a warning must
/// keep the name of the sheet that caused it, and a count must stay exact after its location list
/// has been capped.
/// </para>
/// <para>
/// None of this asks anything new of <see cref="PageSetupResolver"/> — it passes one
/// <see cref="ReportLocation"/> per sheet and that is the whole of its part. What is pinned here is
/// that the pair composes, because each way it could fail is silent: a resolver that reported a
/// workbook-wide location, or that recorded one occurrence per workbook rather than one per sheet,
/// would pass every single-sheet test in this project.
/// </para>
/// </remarks>
public sealed class PageSetupWorkbookReportTests
{
    [Fact]
    public void Each_sheets_warning_names_the_sheet_that_raised_it()
    {
        WorkbookRunResult run = Resolve(
            ("Alpha", PageSetupRun.EmptyPageSetup with { PaperSize = 99 }),
            ("Bravo", PageSetupRun.EmptyPageSetup with { Scale = 500 }),
            ("Charlie", PageSetupRun.EmptyPageSetup with { CellComments = "somethingElse" }),
            ("Delta", PageSetupRun.EmptyPageSetup));

        // FS-09 §6's order: severity descending, then code ordinal, then location — so the two
        // `warn` rows come first and W3001 precedes W3016 whatever order the sheets were read in.
        // Delta states nothing and contributes nothing, which is the row that makes the other three
        // claims about a sheet rather than about the workbook.
        run.Report.Warnings
            .Select(static warning => (warning.Code, warning.Severity, warning.Location?.Sheet))
            .ShouldBe(
            [
                (LayoutWarnings.UnknownPaperSize, WarningSeverity.Warn, "Alpha"),
                (LayoutWarnings.CellCommentsNotSupported, WarningSeverity.Warn, "Charlie"),
                (LayoutWarnings.ScaleClamped, WarningSeverity.Info, "Bravo"),
            ]);
    }

    [Fact]
    public void A_faithful_entry_aggregates_across_the_sheets_that_earned_it()
    {
        WorkbookRunResult run = Resolve(
            ("Alpha", PageSetupRun.EmptyPageSetup),
            ("Bravo", PageSetupRun.EmptyPageSetup),
            ("Charlie", PageSetupRun.EmptyPageSetup));

        foreach (string id in (string[])[Features.F_LAY_Margins, Features.F_LAY_Paper, Features.F_LAY_Scale])
        {
            FeatureEntry entry = Entry(run, id, FeatureStatus.Rendered);

            entry.Count.ShouldBe(3, customMessage: id);
            entry.LocationsTruncated.ShouldBeFalse(customMessage: id);
            ReportShape.Sheets(entry.Locations).ShouldBe("Alpha,Bravo,Charlie", customMessage: id);
        }

        // Three sheets, three ids, one entry each — not nine, and not one entry naming one sheet.
        run.Report.Features.Count.ShouldBe(3);
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_substituted_paper_size_stays_out_of_the_entry_the_other_sheets_earned()
    {
        WorkbookRunResult run = Resolve(
            ("Alpha", PageSetupRun.EmptyPageSetup with { PaperSize = 99 }),
            ("Bravo", PageSetupRun.EmptyPageSetup with { PaperSize = 9 }),
            ("Charlie", PageSetupRun.EmptyPageSetup with { PaperSize = 1 }));

        FeatureEntry rendered = Entry(run, Features.F_LAY_Paper, FeatureStatus.Rendered);
        rendered.Count.ShouldBe(2);
        ReportShape.Sheets(rendered.Locations).ShouldBe("Bravo,Charlie");
        rendered.Detail.ShouldBeNull();

        FeatureEntry approximated = Entry(run, Features.F_LAY_Paper, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(1);
        ReportShape.Sheets(approximated.Locations).ShouldBe("Alpha");
        approximated.Detail.ShouldBe(PageSetupResolver.UnknownPaperSizeDetail);

        // And only the one sheet got a page it did not ask for.
        run.Setups[0].PaperWPt.ShouldBe(612.0);
        run.Setups[1].PaperWPt.ShouldBe(210.0 * (72.0 / 25.4), tolerance: LayoutConstants.Eps);
        run.Setups[2].PaperWPt.ShouldBe(612.0);
    }

    [Fact]
    public void A_workbook_wider_than_the_location_cap_still_counts_every_sheet()
    {
        const int Sheets = ReportBuilder.MaxLocations + 5;

        WorkbookRunResult run = Resolve(
            [.. Enumerable.Range(1, Sheets).Select(static index => (Name(index), PageSetupRun.EmptyPageSetup))]);

        FeatureEntry margins = Entry(run, Features.F_LAY_Margins, FeatureStatus.Rendered);

        // FS-09 §6: the count is every occurrence, the list is capped at twenty, and the flag says
        // it was. A count taken from the list's length would report twenty sheets for a workbook of
        // twenty-five — which is the number a reader would then use to decide whether to look.
        margins.Count.ShouldBe(Sheets);
        margins.Locations.Count.ShouldBe(ReportBuilder.MaxLocations);
        margins.LocationsTruncated.ShouldBeTrue();

        // Which twenty are kept is recording order (FS-09 OPEN-3), and these names sort ordinally
        // the way they were recorded, so the retained set is visible as well as its size.
        ReportShape.Sheets(margins.Locations)
            .ShouldBe(string.Join(',', Enumerable.Range(1, ReportBuilder.MaxLocations).Select(Name)));

        run.Setups.Count.ShouldBe(Sheets);
    }

    [Fact]
    public void Resolving_a_whole_workbook_twice_yields_the_same_report()
    {
        // FS-00 §3 R4 at workbook scale. The single-sheet determinism test covers one resolution's
        // entries; what is added here is the ORDER two sheets' entries end up in relative to each
        // other, which is the half a --deterministic double-run IR diff would actually trip over.
        (string Name, PageSetup Setup)[] sheets =
        [
            ("Alpha", PageSetupRun.EmptyPageSetup with { PaperSize = 99, Orientation = "landscape" }),
            ("Bravo", PageSetupRun.EmptyPageSetup with { Scale = 500, BlackAndWhite = true, Draft = true }),
            ("Charlie", PageSetupRun.EmptyPageSetup with { CellComments = "somethingElse", Errors = "dash" }),
            ("Delta", PageSetupRun.EmptyPageSetup),
        ];

        WorkbookRunResult first = Resolve(sheets);
        WorkbookRunResult second = Resolve(sheets);

        first.Setups.ShouldBe(second.Setups);
        ReportShape.Of(first.Report).ShouldBe(ReportShape.Of(second.Report));

        // Not vacuous: the workbook really does raise the three entries whose order is being pinned,
        // and Charlie's `unsupported` really does carry the run to exit 2.
        first.Report.Warnings.Count.ShouldBe(3);
        first.Report.Result.ExitCode.ShouldBe(2);
    }

    /// <summary>One feature entry, failing the test when the report has no such row.</summary>
    /// <param name="run">The run.</param>
    /// <param name="id">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry.</returns>
    private static FeatureEntry Entry(WorkbookRunResult run, string id, FeatureStatus status) =>
        run.Report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>A zero-padded sheet name, so ordinal order and workbook order agree.</summary>
    /// <param name="index">The 1-based position.</param>
    /// <returns>The name.</returns>
    private static string Name(int index) => string.Create(CultureInfo.InvariantCulture, $"Sheet{index:D2}");

    /// <summary>Resolves every sheet through one builder, the way §12 will assemble a workbook.</summary>
    /// <param name="sheets">Each sheet's name and its <c>pageSetup</c>, in workbook order.</param>
    /// <returns>The setups and the one report they all wrote to.</returns>
    private static WorkbookRunResult Resolve(params (string Name, PageSetup Setup)[] sheets)
    {
        var builder = new ReportBuilder(LayoutWarnings.Messages);
        List<ResolvedPageSetup> setups =
        [
            .. sheets.Select((sheet, index) => PageSetupResolver.Resolve(
                PageSetupRun.Sheet(PageSetupRun.Print(sheet.Setup)) with { Name = sheet.Name, Index = index },
                builder)),
        ];

        return new WorkbookRunResult(setups, builder.Build(PageSetupRun.Envelope()));
    }
}
