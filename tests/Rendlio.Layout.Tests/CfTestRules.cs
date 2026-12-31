using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>Conditional-formatting rules and sheets stated in code, and the page the engine makes of them.</summary>
internal static class CfTestRules
{
    /// <summary>A rule of a type over a range, with everything else unstated.</summary>
    internal static CfRule Rule(CfRuleType type, string from, string to, int priority = 1, int? dxfId = null) => new(
        priority,
        type,
        StopIfTrue: false,
        dxfId,
        [Range(from, to)],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);

    /// <summary><c>cellIs greaterThan 0</c>, which every positive number matches and no engine is asked for.</summary>
    internal static CfRule Positive(string from, string to, int dxfId, int priority = 1) =>
        Rule(CfRuleType.CellIs, from, to, priority, dxfId) with
        {
            Operator = CfOperator.GreaterThan,
            Operands = [new CfOperand(CfOperandKind.Number, 0, Str: null, Bool: null, Ref: null, false, false)],
        };

    /// <summary>A <c>dataBar</c> rule over <c>A1:A9</c>.</summary>
    internal static CfRule DataBar(DataBarSpec bar) => Rule(CfRuleType.DataBar, "A1", "A9") with { DataBar = bar };

    /// <summary>A <c>cfRule/formula</c> as the parse leaves one that is not a literal.</summary>
    internal static CfOperand Formula(string text) =>
        new(CfOperandKind.Expression, Number: null, text, Bool: null, Ref: null, false, false);

    /// <summary>FS-04 §4's statistics over a column of numbers.</summary>
    internal static CfRangeStatistics Statistics(params double[] values) =>
        CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A9");

    /// <summary>A sheet with one block per rule.</summary>
    internal static Sheet With(Sheet sheet, params CfRule[] rules) => sheet with
    {
        ConditionalFormatting = [.. rules.Select(static rule => new CfBlock(rule.Ranges, [rule], Pivot: false))],
    };

    /// <summary>A style table with one cell format and the given differential formats.</summary>
    internal static StyleTable Styles(params DxfRecord[] formats) => new(
        [CellFormat.Default],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        [FontRecord.Default],
        [Fill.None],
        [BorderRecord.None],
        formats,
        tableStyleCount: 0,
        IndexedPalette.Default);

    /// <summary>The first page of a workbook of one sheet, and the report of the run.</summary>
    internal static (IReadOnlyList<IrOp> Ops, CompatibilityReport Report, IReadOnlyList<IrFont> Fonts) Page(
        Sheet sheet,
        StyleTable styles,
        ResourceLimits? limits = null)
    {
        (IReadOnlyList<IrPage> pages, CompatibilityReport report, IReadOnlyList<IrFont> fonts) = Pages(sheet, styles, limits);
        return (pages[0].Ops, report, fonts);
    }

    /// <summary>Every page of such a workbook, with the names it defines.</summary>
    internal static (IReadOnlyList<IrPage> Pages, CompatibilityReport Report, IReadOnlyList<IrFont> Fonts) Pages(
        Sheet sheet,
        StyleTable styles,
        ResourceLimits? limits = null,
        params DefinedName[] names)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], names, DocProps: null, WorkbookDetections.None);
        var inputs = new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            limits ?? ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));

        LayoutResult result = new LayoutEngine(inputs).Layout(model, LayoutEngineRun.Options, report);
        IrValidator.Validate(result.Ir).Errors.ShouldBeEmpty();
        return (result.Ir.Pages, LayoutReport.Seal(report), result.Ir.Fonts);
    }
}
