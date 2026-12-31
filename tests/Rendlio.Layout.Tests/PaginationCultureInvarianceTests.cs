using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §6 under a hostile ambient culture — the one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// §6 formats numbers into text in two places — W3003's and W3004's <c>{pt}</c> hole and W3004's row
/// number — and the canonical IR every golden is compared against is numbers throughout. A run that
/// read the ambient culture anywhere on that path would print <c>800,25</c> for a column width, or
/// write a golden that differs by machine, with every comparison in the invariant culture still
/// green. So the whole of §6 is driven twice, once in the invariant culture and once in a real
/// foreign one, and the two runs are held equal: the placements, the report — messages included —
/// and, for the seven committed fixtures, the canonical bytes against the golden itself.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this
/// box's (row 3 of the platform checklist), and all three separate fractions with a comma. This
/// project opts out of the repo-wide <c>InvariantGlobalization</c> so that setting them does
/// something, and each run asserts that it did.
/// </para>
/// </remarks>
public sealed class PaginationCultureInvarianceTests
{
    private static ResolvedFont Face => GridFonts.Font(requested: "Calibri", used: "Carlito");

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void A_sheet_exercising_every_section_6_rule_paginates_and_reports_the_same_under_a_real_foreign_culture(string culture)
    {
        // At 200 %, so the budgets are 255.6 × 342 pt: column A is the title column; B alone exceeds
        // the budget (W3003); row 1 — 400 pt, under §3.1's 409.5 ceiling — alone exceeds it (W3004); a
        // manual break sits after row 50; the block is centred horizontally. Three strips by seven
        // bands: twenty-one pages.
        Sheet sheet = Subject();
        DefinedName[] names = [PrintArea("A1", "C100"), TitleColumns(1, 1)];

        Outcome invariant = Run(sheet, names);
        Outcome foreign = InCulture(culture, () => Run(sheet, names));

        foreign.Pages.ShouldBe(invariant.Pages);
        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report));

        // Not vacuous: the two holes a culture-sensitive format would move are in the messages, and
        // the sheet really did reach every rule it was built to reach.
        invariant.Report.Warnings(LayoutWarnings.ColumnExceedsPrintableWidth).ShouldHaveSingleItem().Message
            .ShouldBe("Column B (859.44 pt) is wider than the page; what does not fit on its page is not printed (matches Excel)");
        invariant.Report.Warnings(LayoutWarnings.RowExceedsPrintableHeight).ShouldHaveSingleItem().Message
            .ShouldBe("Row 1 (398.52 pt) is higher than the page; what does not fit on its page is not printed (matches Excel)");
        invariant.Pages.Count.ShouldBe(21);
        invariant.Pages.ShouldAllBe(static page => page.Scale == 2.0);
        invariant.Report.Feature(Features.F_LAY_Breaks, FeatureStatus.Rendered).ShouldNotBeNull();
        invariant.Report.Feature(Features.F_LAY_Titles, FeatureStatus.Rendered).ShouldNotBeNull();
        invariant.Report.Feature(Features.F_LAY_Centering, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void Every_section_6_fixture_lays_out_to_its_committed_golden_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, §4 to §6, §12's layer 1 and FS-08
        // §6's canonical serializer — under the foreign culture, against the bytes committed from
        // the invariant one.
        foreach (string fixture in PaginationFixtures.All)
        {
            byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));
            byte[] foreign = InCulture(culture, () => LayoutEngineRun.Layout(fixture).Canonical);

            foreign.ShouldBe(golden, $"{fixture} under {culture}");
        }
    }

    private static Outcome Run(Sheet sheet, IReadOnlyList<DefinedName> names)
    {
        ReportBuilder builder = LayoutReport.Builder();
        SheetPages pages = SheetPaginator.Paginate(sheet, names, Styles([Xf()]), Face, 11.0, builder, LayoutReport.Budget(), LayoutReport.Grids(), NoAutoHeightCells.Instance);

        return new Outcome(
            [.. pages.Pages.Select(static page => (page.Slice, page.ScaleFactor, page.BlockWidthPt, page.BlockHeightPt, page.OriginXPt, page.OriginYPt))],
            LayoutReport.Seal(builder));
    }

    /// <summary>Letter portrait at 200 %, <c>defaultRowHeight="15"</c>: A 56.25 pt, B 800.25 pt, C 56.25 pt; row 1 400 pt; a manual break after row 50; horizontally centred.</summary>
    private static Sheet Subject() => Of([Tall(1, 400.0, TestSheets.Text("A1", "x")), PlainRow(100, TestSheets.Text("C100", "x"))]) with
    {
        Format = new SheetFormat(DefaultRowHeightPt: 15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
        Columns =
        [
            Span(1, 1, PaginationFixtures.TenChars),
            Span(2, 2, PaginationFixtures.OversizeChars),
            Span(3, 3, PaginationFixtures.TenChars),
        ],
        Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 200 }) with
        {
            PrintOptions = new PrintOptions(HorizontalCentered: true, VerticalCentered: null, Gridlines: null, Headings: null),
            RowBreaks = [new PageBreak(Id: 50, Min: 0, Max: 16383, Manual: true)],
        },
    };

    private static ColumnSpan Span(int min, int max, double widthChars) =>
        new(min, max, widthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    private static Row Tall(int index1, double heightPt, params Cell[] cells) =>
        new(index1, heightPt, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, cells);

    private static DefinedName PrintArea(string from, string to) => new(
        DefinedName.PrintArea,
        LocalSheetId: 0,
        "Sheet1!" + Absolute(from) + ":" + Absolute(to),
        [new NameArea("Sheet1", NameAreaKind.Rectangle, Range(from, to))]);

    private static DefinedName TitleColumns(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        "Sheet1!$" + Letters(first) + ":$" + Letters(last),
        [new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, first), new CellRef(CellRef.MaxRow, last)))]);

    /// <summary>An address as a defined name spells it: <c>A1</c> becomes <c>$A$1</c>.</summary>
    private static string Absolute(string a1)
    {
        int digits = 0;
        while (digits < a1.Length && char.IsAsciiLetterUpper(a1[digits]))
        {
            digits++;
        }

        return "$" + a1[..digits] + "$" + a1[digits..];
    }

    private static string Letters(int column) => new CellRef(1, column).ToA1()[..^1];

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores the previous one.</summary>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Under InvariantGlobalization setting the culture does nothing at all, and a test that
            // then compares two identical runs passes forever. All three locales separate fractions
            // with a comma.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private sealed record Outcome(
        IReadOnlyList<(PageSlice Slice, double Scale, double Width, double Height, double X, double Y)> Pages,
        CompatibilityReport Report);
}
