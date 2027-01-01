using System.Collections.Immutable;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-09 §5's format-code pass: FS-02's compile-time diagnostics for the code of every cell that
/// carries a value, once per code per run, with no value formatted (RE-1458).
/// </summary>
/// <remarks>
/// <para>
/// The <c>[ENG]</c> modifier is the vehicle throughout — FS-02's
/// <c>DiagnosticKind.UnrecognisedBracketedModifier</c>, which <c>CellDisplayFormatter</c> maps to
/// <c>F-NUM-lang-modifier</c> <c>unsupported</c> — because it is decided while the code is
/// <em>compiled</em>. That is what makes it reachable from a run that formats no value, and what the
/// eight fixtures of RE-1458 were losing.
/// </para>
/// <para>
/// The rows are the pass's two boundaries and its cadence: a code reaches the report exactly when a
/// cell carrying a value names it — through FS-01 §6.2's ladder, not only its own <c>@s</c> — and not
/// when no cell or only a blank one does, since a conversion compiles neither; it reaches it once per
/// run, at the first cell; and the walk checkpoints on FS-12 §6 item 2's row cadence.
/// </para>
/// <para>
/// The accumulator is built over FS-02's message table rather than <c>LayoutReport.Builder</c>'s,
/// since the codes this pass raises are FS-02's; the report is sealed by the same helper, which is
/// in diagnose mode as every seal in this project is.
/// </para>
/// </remarks>
public sealed class NumberFormatInspectionTests
{
    /// <summary>FS-02 §4's unrecognised modifier, whose diagnostic is a property of the code alone.</summary>
    private const string DroppedCode = "[ENG]0";

    /// <summary>The first id OOXML leaves to a workbook's own <c>numFmts</c> (FS-01 §6.3).</summary>
    private const int FirstCustomId = 164;

    /// <summary>
    /// <c>cellXfs</c> 0 is the default and 1 names that code — the style table every row below
    /// classifies against, so a row's outcome is decided by which cells name <c>xf</c> 1.
    /// </summary>
    private static readonly StyleTable DroppedStyles = Table(Xf(), Xf(numberFormatId: FirstCustomId));

    [Fact]
    public void A_code_a_cell_carrying_a_value_names_is_published_at_that_cell()
    {
        CompatibilityReport built = Classify(DroppedStyles, Of(rows: [PlainRow(2, Number("B2", 1, style: 1))]));

        FeatureEntry entry = built.Feature(Features.F_NUM_LangModifier, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell("Sheet1", "B2")]);
    }

    /// <summary>
    /// The code is that of the cell's own format (FS-01 §6.2), which is what a conversion compiles: a
    /// whole row's or a whole column's format is for the places without a cell, and those have no number.
    /// </summary>
    [Fact]
    public void The_code_of_a_whole_row_or_column_is_not_that_of_the_cells_in_it()
    {
        CompatibilityReport inRow = Classify(DroppedStyles, Of(rows: [StyledRow(1, styleXf: 1, Number("A1", 1, style: 0))]));
        CompatibilityReport inColumn = Classify(
            DroppedStyles,
            Of(rows: [PlainRow(1, Number("C1", 1, style: 0))], columns: [StyledColumns(3, 3, styleXf: 1)]));
        CompatibilityReport own = Classify(DroppedStyles, Of(rows: [StyledRow(1, styleXf: 0, Number("A1", 1, style: 1))]));

        inRow.Features.ShouldBeEmpty();
        inColumn.Features.ShouldBeEmpty();
        own.Feature(Features.F_NUM_LangModifier, FeatureStatus.Unsupported).ShouldNotBeNull();
    }

    /// <summary>
    /// FS-02 §5's cadence, which this pass inherits rather than restates: two cells and two sheets
    /// carrying one code are one code, published once per run at the first cell that carried it.
    /// </summary>
    [Fact]
    public void One_code_on_two_cells_of_two_sheets_is_published_once_at_the_first()
    {
        ReportBuilder report = Builder();
        using ResourceGovernor governor = Governor();
        NumberFormatInspection pass = Pass(DroppedStyles, report, governor);

        pass.Classify(Of(rows: [PlainRow(4, Number("A4", 1, style: 1), Number("B4", 2, style: 1))], name: "First"));
        pass.Classify(Of(rows: [PlainRow(1, Number("A1", 3, style: 1))], name: "Second", index: 1));

        FeatureEntry entry = LayoutReport.Seal(report).Feature(Features.F_NUM_LangModifier, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([ReportLocation.ForCell("First", "A4")]);
    }

    /// <summary>
    /// The first of the two boundaries a conversion draws: a code the file declares and no cell
    /// names is a code no conversion compiles, so a diagnose that refused a workbook for one would
    /// answer exit 2 where a conversion answers below it.
    /// </summary>
    [Fact]
    public void A_code_no_cell_names_is_not_compiled()
    {
        CompatibilityReport built = Classify(DroppedStyles, Of(rows: [PlainRow(1, Number("A1", 1, style: 0))]));

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// The second: <c>CellDisplayFormatter.Display</c> compiles no blank's code, FS-02 §13 rendering
    /// a blank as nothing whatever its code — so a form whose empty input cells carry such a format
    /// is not a workbook either verb refuses.
    /// </summary>
    [Fact]
    public void A_code_only_a_blank_cell_names_is_not_compiled()
    {
        CompatibilityReport built = Classify(
            DroppedStyles,
            Of(rows: [PlainRow(1, Number("A1", 1, style: 0), Blank("B1", style: 1))]));

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-03 §4.3, as the print-settings pass applies it: a sheet that is not a worksheet is laid
    /// out by neither verb, and FS-01 §4.9's unrendered-sheet pass reports it whole.
    /// </summary>
    [Theory]
    [InlineData(SheetKind.Chartsheet)]
    [InlineData(SheetKind.DialogSheet)]
    [InlineData(SheetKind.MacroSheet)]
    public void A_sheet_that_is_not_a_worksheet_is_not_walked(SheetKind kind)
    {
        CompatibilityReport built = Classify(DroppedStyles, Of(rows: [PlainRow(1, Number("A1", 1, style: 1))], kind: kind));

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    /// <summary>The control arm: cells whose codes compile cleanly say nothing.</summary>
    [Fact]
    public void Cells_carrying_ordinary_codes_publish_nothing()
    {
        CompatibilityReport built = Classify(
            Table(Xf(), Xf(numberFormatId: 2)),
            Of(rows: [PlainRow(1, Number("A1", 1, style: 0), Number("B1", 1.5, style: 1))]));

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-12 §6 item 2's layout-row cadence, observed through the one effect a checkpoint has on a
    /// host that has cancelled: the throw. The thousandth row checkpoints and the 999th does not,
    /// and the count runs across sheets, so two sheets of 500 rows reach it in the second.
    /// </summary>
    [Theory]
    [InlineData(999, 0, false)]
    [InlineData(1_000, 0, true)]
    [InlineData(500, 499, false)]
    [InlineData(500, 500, true)]
    public void The_walk_checkpoints_every_thousand_rows_counted_across_sheets(int first, int second, bool checkpoints)
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancelled.Token);
        var pass = NumberFormatInspection.Create(
            DroppedStyles,
            CultureSpec.EnUs,
            DateSystem.Date1900,
            Builder(),
            governor);

        void Walk()
        {
            pass.Classify(Of(rows: Rows(first), name: "First"));
            pass.Classify(Of(rows: Rows(second), name: "Second", index: 1));
        }

        if (checkpoints)
        {
            Should.Throw<OperationCanceledException>(Walk);
        }
        else
        {
            Should.NotThrow(Walk);
        }

        // Rows that carry nothing still count: the cadence is a function of the rows the model
        // holds, so where a run checkpoints never depends on what a row happens to carry.
        static IReadOnlyList<Row> Rows(int count) => [.. Enumerable.Range(1, count).Select(static index => PlainRow(index))];
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        ReportBuilder report = Builder();
        using ResourceGovernor governor = Governor();

        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Create(null!, CultureSpec.EnUs, DateSystem.Date1900, report, governor));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Create(DroppedStyles, null!, DateSystem.Date1900, report, governor));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Create(DroppedStyles, CultureSpec.EnUs, DateSystem.Date1900, null!, governor));
        Should.Throw<ArgumentNullException>(() =>
            NumberFormatInspection.Create(DroppedStyles, CultureSpec.EnUs, DateSystem.Date1900, report, null!));
        Should.Throw<ArgumentNullException>(() => Pass(DroppedStyles, report, governor).Classify(null!));
    }

    private static CompatibilityReport Classify(StyleTable styles, Sheet sheet)
    {
        ReportBuilder report = Builder();
        using ResourceGovernor governor = Governor();
        Pass(styles, report, governor).Classify(sheet);
        return LayoutReport.Seal(report);
    }

    private static NumberFormatInspection Pass(StyleTable styles, ReportBuilder report, ResourceGovernor governor) =>
        NumberFormatInspection.Create(styles, CultureSpec.EnUs, DateSystem.Date1900, report, governor);

    /// <summary>
    /// A governor nothing will trip — no cap set, the default deadline, an uncancelled token — so a
    /// row's outcome is the classification's alone.
    /// </summary>
    private static ResourceGovernor Governor() => new(ResourceLimits.Defaults, CancellationToken.None);

    private static ReportBuilder Builder() => new(NumberFormatMessages.Messages);

    /// <summary>A style table whose <c>cellXfs</c> are <paramref name="formats"/> and whose one custom code is that code.</summary>
    private static StyleTable Table(params CellFormat[] formats) => new(
        cellFormats: formats,
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string> { [FirstCustomId] = DroppedCode }.ToImmutableDictionary(),
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
