using System.Globalization;
using System.IO.Compression;
using System.Security;
using Rendlio.Charts;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-11 §3.1, §3.3 and §3.6: when the formulas of a workbook are calculated, what a run comes to when they
/// cannot be, and that charts are drawn from the new results. What the results are is not asked here: the engine
/// is a double, so the suite says the same with and without the native library.
/// </summary>
public sealed partial class WorkbookCalculationTests
{
    private const string Missing = """<c r="B2"><f>A1*2</f></c>""";
    private const string Saved = """<c r="B2"><f>A1*2</f><v>7</v></c>""";
    private const string Zero = """<c r="B2"><f>A1*2</f><v>0</v></c>""";

    /// <summary>What stands in a workbook whose results an Excel of today calculated.</summary>
    internal const string Version = """<fileVersion appName="xl" lastEdited="7"/>""";
    internal const string Calculation = """<calcPr calcId="191029"/>""";

    /// <summary>A drawing with the chart of the workbook at D4.</summary>
    internal const string ChartFrame = """
        <xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
        <xdr:oneCellAnchor><xdr:from><xdr:col>3</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>3</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from><xdr:ext cx="900000" cy="400000"/>
        <xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Chart"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>
        <xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart">
        <c:chart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:id="rId1"/>
        </a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:oneCellAnchor></xdr:wsDr>
        """;

    private const string ChartOverB = """
        <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:barChart>
        <c:barDir val="col"/><c:grouping val="clustered"/><c:ser><c:idx val="0"/><c:order val="0"/>
        <c:tx><c:strRef><c:f>S!$A$1</c:f></c:strRef></c:tx><c:cat><c:numRef><c:f>S!$A$1:$A$6</c:f></c:numRef></c:cat>
        <c:val><c:numRef><c:f>S!$B$1:$B$6</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val="1"/>
        <c:pt idx="0"><c:v>99</c:v></c:pt></c:numCache></c:numRef></c:val></c:ser><c:axId val="1"/><c:axId val="2"/>
        </c:barChart></c:plotArea><c:plotVisOnly val="1"/></c:chart></c:chartSpace>
        """;

    [Theory]
    [InlineData(RecalcMode.Auto, Missing, Version, Calculation, true)]
    [InlineData(RecalcMode.Auto, Saved, Version, Calculation, false)]
    [InlineData(RecalcMode.Auto, Saved, Version, """<calcPr calcId="145621"/>""", false)]
    [InlineData(RecalcMode.Auto, Saved, Version, """<calcPr calcId="191029" fullCalcOnLoad="1"/>""", true)]
    [InlineData(RecalcMode.Auto, Saved, "", Calculation, true)]
    [InlineData(RecalcMode.Auto, Saved, Version, "", true)]
    [InlineData(RecalcMode.Auto, Saved, Version, "<calcPr/>", true)]
    [InlineData(RecalcMode.Auto, Saved, Version, """<calcPr calcId="0"/>""", true)]
    [InlineData(RecalcMode.Auto, Zero, "", "", true)]
    [InlineData(RecalcMode.Auto, Missing, "", """<calcPr calcMode="manual" fullCalcOnLoad="1"/>""", false)]
    [InlineData(RecalcMode.Auto, """<c r="B2"><v>7</v></c>""", "", """<calcPr fullCalcOnLoad="1"/>""", false)]
    [InlineData(RecalcMode.Off, Missing, "", "", false)]
    [InlineData(RecalcMode.StrictV1, Saved, Version, Calculation, true)]
    public void A_workbook_is_calculated_when_it_needs_it_or_when_it_is_asked_for(
        RecalcMode mode, string cell, string version, string calculation, bool isCalculated)
    {
        (LoadedWorkbook loaded, CompatibilityReport report) = Load(Package(cell, calculation, version: version), mode);

        ((CellValue.Number?)(B2(loaded) as CellValue.Number))?.Value
            .ShouldBe(isCalculated ? 84 : 7);
        loaded.Formulas.RecalcMode.ShouldBe(isCalculated ? RecalcMode.StrictV1 : RecalcMode.Off);
        loaded.Formulas.ClosureSize.ShouldBe(isCalculated ? 1 : null);
        report.Warnings.Any(static one => one.Code == RecalcWarnings.FormulasCalculated).ShouldBe(isCalculated);
        report.Warnings.ShouldNotContain(one =>
            isCalculated && (one.Code == RecalcWarnings.MissingCachedResult || one.Code == RecalcWarnings.ValuesMayBeStale));
    }

    /// <summary>A cell is said to show an old value only where the page shows the value that was saved.</summary>
    [Theory]
    [InlineData(RecalcMode.Off, 1)]
    [InlineData(RecalcMode.Auto, 1)]
    [InlineData(RecalcMode.StrictV1, 0)]
    public void A_day_that_was_calculated_is_no_old_value(RecalcMode mode, int cells)
    {
        (_, CompatibilityReport report) = Load(
            Package("""<c r="B2"><f>TODAY()</f><v>7</v></c>""", Calculation, version: Version), mode);

        report.Features.Count(static one => one.Id == Features.F_REC_Volatile).ShouldBe(cells);
    }

    [Fact]
    public void Calculating_changes_no_exit_code()
    {
        using ConversionRunResult run = Convert(Package(Missing), RecalcMode.Auto, Calculated);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Result.ExitCode.ShouldBe(0);
        run.Report.Formulas.ShouldBe(new FormulaReport(1, 1, RecalcMode.StrictV1, 1));
    }

    /// <summary>What a person has to know: these cells are empty because of this function, and the document is there.</summary>
    [Fact]
    public void A_workbook_that_cannot_be_calculated_prints_as_it_was_saved_and_says_why()
    {
        using ConversionRunResult run = Convert(Package(Missing), RecalcMode.Auto, Fancy);

        run.Outcome.Outputs.ShouldHaveSingleItem();
        run.Report.Result.ExitCode.ShouldBe(2);
        ReportWarning why = run.Report.Warnings.Single(static one => one.Code == RecalcWarnings.NotCalculatedAsExcel);
        why.Message.ShouldBe("Formulas not calculated: the function FANCY, in 1 formula(s)");
        why.Location!.Ref.ShouldBe("B2");
        run.Report.Warnings.ShouldContain(static one => one.Code == RecalcWarnings.MissingCachedResult);
        run.Report.Features.ShouldContain(static one =>
            one.Id == Features.F_REC_ProfileViolation && one.Status == FeatureStatus.Unsupported);
        run.Report.Formulas.ShouldBe(new FormulaReport(1, 1, RecalcMode.Off, null));
    }

    [Fact]
    public void Where_every_cell_has_a_saved_result_the_reason_is_a_remark()
    {
        using ConversionRunResult run =
            Convert(Package(Saved, """<calcPr fullCalcOnLoad="1"/>"""), RecalcMode.Auto, Fancy);

        run.Report.Result.ExitCode.ShouldBe(0);
        run.Report.Warnings.Where(static one => one.Code.StartsWith("W6", StringComparison.Ordinal))
            .Select(static one => (one.Code, one.Severity)).ShouldBe(
        [
            (RecalcWarnings.ValuesMayBeStale, WarningSeverity.Info),
            (RecalcWarnings.NotCalculatedAsExcel, WarningSeverity.Info),
        ],
            ignoreOrder: true);
    }

    /// <summary>
    /// Programs that calculate nothing save 0 for every formula. Where these cannot be calculated either, the zeros
    /// on the page are no results, and the report and the exit code say so, also for want of the library.
    /// </summary>
    [Theory]
    [InlineData("", "", true, 2)]
    [InlineData("", "", false, 2)]
    [InlineData(Version, """<calcPr calcId="191029" fullCalcOnLoad="1"/>""", true, 2)]
    [InlineData(Version, Calculation, true, 0)]
    public void Zeros_for_every_formula_are_no_results(string version, string calculation, bool hasLibrary, int exitCode)
    {
        using ConversionRunResult run = Convert(
            Package(Zero, calculation, version: version), RecalcMode.Auto, hasLibrary ? Fancy : RecalcEngineSources.None);

        run.Outcome.Outputs.ShouldHaveSingleItem();
        run.Report.Result.ExitCode.ShouldBe(exitCode);
        run.Report.Features.Any(static one =>
            one.Id == Features.F_REC_ProfileViolation && one.Status == FeatureStatus.Unsupported).ShouldBe(exitCode == 2);
        run.Report.Warnings.Any(one => one.Severity == WarningSeverity.Warn
            && one.Code == (hasLibrary ? RecalcWarnings.NotCalculatedAsExcel : RecalcWarnings.EngineUnavailable)).ShouldBe(exitCode == 2);
    }

    /// <summary>One formula with another result, and all of them are what the program knew.</summary>
    [Fact]
    public void Zeros_beside_another_result_are_results()
    {
        using ConversionRunResult run = Convert(
            Package(Zero + """<c r="C2"><f>A1</f><v>42</v></c>"""), RecalcMode.Auto, Fancy);

        run.Report.Result.ExitCode.ShouldBe(0);
        run.Report.Warnings.Single(static one => one.Code == RecalcWarnings.NotCalculatedAsExcel).Severity.ShouldBe(WarningSeverity.Info);
    }

    [Fact]
    public void Strict_v1_writes_no_document_and_the_report_says_why()
    {
        using ConversionRunResult run = Convert(Package(Saved), RecalcMode.StrictV1, Fancy);

        run.Outcome.Failure.ShouldBeOfType<FormulasRefusedException>();
        run.Outcome.Outputs.ShouldBeEmpty();
        Directory.GetFiles(run.Output.FullPath).ShouldBeEmpty();
        run.Report.Result.ExitCode.ShouldBe(2);
        run.Report.Formulas.RecalcMode.ShouldBe(RecalcMode.StrictV1);
        run.Report.Warnings.ShouldContain(static one =>
            one.Code == RecalcWarnings.NotCalculatedAsExcel && one.Severity == WarningSeverity.Warn);
    }

    /// <summary>A build without the library: nothing is wrong with the workbook (FS-11 §3.7).</summary>
    [Fact]
    public void Without_an_engine_auto_prints_what_was_saved_and_strict_v1_is_a_fault()
    {
        using ConversionRunResult auto = Convert(Package(Missing), RecalcMode.Auto, RecalcEngineSources.None);
        auto.Report.Result.ExitCode.ShouldBe(1);
        auto.Report.Warnings.ShouldContain(static one => one.Code == RecalcWarnings.EngineUnavailable);
        auto.Outcome.Outputs.ShouldHaveSingleItem();

        using ConversionRunResult strict = Convert(Package(Missing), RecalcMode.StrictV1, RecalcEngineSources.None);
        strict.Report.Result.ExitCode.ShouldBe(5);
        strict.Outcome.Outputs.ShouldBeEmpty();
    }

    [Fact]
    public void A_sandboxed_run_calculates_nothing()
    {
        byte[] package = Package(Missing);
        using var directory = new OutputDirectory();
        string path = directory.PathTo("in.xlsx");
        File.WriteAllBytes(path, package);

        using var run = new ConversionRunResult(
            ConversionRun.Options() with { Sandbox = true },
            path: path,
            engineFactory: static () => throw new InvalidOperationException("the engine was asked for"));

        run.Report.Formulas.RecalcMode.ShouldBe(RecalcMode.Off);
        run.Report.Result.ExitCode.ShouldBe(1);
    }

    /// <summary>A diagnose says what a conversion would do, and refuses nothing.</summary>
    [Theory]
    [InlineData(RecalcMode.Auto)]
    [InlineData(RecalcMode.StrictV1)]
    public void A_diagnose_calculates_too(RecalcMode mode)
    {
        Diagnose(Package(Missing), mode, Calculated).Formulas.ShouldBe(new FormulaReport(1, 1, RecalcMode.StrictV1, 1));

        CompatibilityReport refused = Diagnose(Package(Missing), mode, Fancy);
        refused.Result.ExitCode.ShouldBe(2);
        refused.Warnings.ShouldContain(static one => one.Code == RecalcWarnings.NotCalculatedAsExcel);
    }

    /// <summary>
    /// What Excel 16.0.20625 writes into a chart it saves (2026-12-30): a hidden row is left out, a text and an
    /// error are 0, <c>#N/A</c> and an empty cell are no points, and a truth value is 1.
    /// </summary>
    [Fact]
    public void A_chart_is_drawn_from_the_calculated_cells()
    {
        const string rows = """
            <row r="1"><c r="A1"><v>42</v></c><c r="B1"><f>1</f></c></row><row r="2">%B2%</row>
            <row r="3" hidden="1"><c r="A3"><v>5</v></c><c r="B3"><v>5</v></c></row>
            <row r="4"><c r="A4"><v>6</v></c><c r="B4" t="e"><v>#N/A</v></c></row>
            <row r="5"><c r="A5"><v>7</v></c><c r="B5" t="b"><v>1</v></c></row>
            <row r="6"><c r="A6" s="1"><v>8</v></c><c r="B6" t="str"><v>x</v></c></row>
            """;
        (LoadedWorkbook loaded, _) = Load(
            Package(rows.Replace("%B2%", Missing, StringComparison.Ordinal), chart: ChartOverB), RecalcMode.Auto);

        ChartSeries series = loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0];
        series.Name.ShouldBe("42");
        series.Values!.PtCount.ShouldBe(5);
        series.Values.Points.Select(static point => (point.Idx, point.Number)).ShouldBe(
            [(0, 11), (1, 84), (2, null), (3, 1), (4, 0)]);
        series.Values.Points.Single(static point => point.NotAvailable).Idx.ShouldBe(2, "a line runs on over it, as over no empty cell");
        series.Categories!.IsNumeric.ShouldBeTrue();
        series.Categories.Points.Select(static point => (point.Idx, point.Number, point.FormatCode)).ShouldBe(
            [(0, 42, null), (2, 6, null), (3, 7, null), (4, 8, "0%")]);

        // A workbook that prints its saved results draws the chart from those.
        (loaded, _) = Load(Package(rows.Replace("%B2%", Saved, StringComparison.Ordinal)
            .Replace("<f>1</f>", "<v>1</v>", StringComparison.Ordinal), Calculation, ChartOverB, version: Version), RecalcMode.Auto);
        loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Values!.Points.Select(static point => point.Number)
            .ShouldBe([1, 7, null, 1, 0]);
    }

    /// <summary>
    /// How far a print area goes that is a formula can be a result (FS-01 §4.6). B2 is nothing, 0 or 7 in the file, and
    /// 84 when it is calculated.
    /// </summary>
    [Theory]
    [InlineData(RecalcMode.Auto, Missing, "", 84)]
    [InlineData(RecalcMode.Auto, Zero, "", 84)]
    [InlineData(RecalcMode.Auto, Saved, """<calcPr fullCalcOnLoad="1"/>""", 84)]
    [InlineData(RecalcMode.Auto, Saved, Calculation, 7)]
    [InlineData(RecalcMode.Off, Saved, "", 7)]
    public void A_print_area_ends_where_the_calculated_cells_say(RecalcMode mode, string cell, string calculation, int rows)
    {
        string names = Names((DefinedName.PrintArea, "OFFSET(S!$A$1,0,0,S!$B$2,2)"))
            .Replace("<definedName ", """<definedName localSheetId="0" """, StringComparison.Ordinal);
        byte[] package = Package(cell, names + calculation, version: calculation == Calculation ? Version : "");

        (LoadedWorkbook loaded, _) = Load(package, mode);

        NameArea area = loaded.Workbook.DefinedNames.ShouldHaveSingleItem().Areas.ShouldHaveSingleItem();
        area.Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(rows, 2)));
        using ConversionRunResult run = Convert(package, mode, Calculated);
        run.Report.PageCount.ShouldBe(rows > 50 ? 2 : 1);
        run.Report.Result.ExitCode.ShouldBe(0);
        Diagnose(package, mode, Calculated).Result.ExitCode.ShouldBe(0, "a print area that cannot be told is 2");
    }

    /// <summary>
    /// What a chart takes from cells that have a name, and what it keeps (Excel 16.0.20625, 2026-12-31). B1:B6 are 11, 84,
    /// 5, 6, 7 and 8 when they are calculated, and the chart holds one old value, two old categories and an old name.
    /// There are no more categories than values.
    /// </summary>
    [Theory]
    [InlineData("[0]!Sales", "84 5 6 7 8", "84 5 6 7 8", "84 5 6 7 8")]
    [InlineData("S!Sales", "84 5 6 7 8", "84 5 6 7 8", "84 5 6 7 8")]
    [InlineData(" =([0]!sales) ", "84 5 6 7 8", "84 5 6 7 8", "84 5 6 7 8")]
    [InlineData("[0]!Grown", "11 84 5 6 7 8", "11 84 5 6 7 8", "11 84 5 6 7 8")]
    [InlineData("[0]!Two", "11 84 6 7", "11 84 6 7", "11 84 6 7")]
    [InlineData("[0]!ยอดขายที่ได้", "84 5 6 7 8", "84 5 6 7 8", "84 5 6 7 8")]
    [InlineData("[0]!Kosten_m²", "84 5 6 7 8", "84 5 6 7 8", "84 5 6 7 8")]
    [InlineData("[0]!Gone", "99", "a", "old")]
    [InlineData("[0]!Broken", "99", "a", "old")]
    [InlineData("Nowhere!Sales", "99", "a", "old")]
    [InlineData("[1]!Sales", "99", "a", "old")]
    [InlineData("[1]S!$B$2:$B$6", "99", "a", "old")]
    [InlineData("[0]!Empty", "1", "", "old", true)]
    [InlineData("Sales", "99", null, null)]
    [InlineData("S!#REF!", "99", null, null)]
    [InlineData("OFFSET(S!$B$2,0,0,5,1)", "99", null, null)]
    [InlineData("[0]!Five", "99", "a", "old", true)]
    [InlineData("[0]!Copied", "84 5 6 7 8", "84 5 6 7 8", "old", true)]
    [InlineData("[0]!Hollow", "99", "a", "old", true)]
    [InlineData("[0]!Counted", "99", "a", "old", true)]
    [InlineData("S!$B:$B", "99", "a", "old", true)]
    [InlineData("S!$A$2:$B$2", "84", "84", "old", true)]
    public void A_chart_reads_the_cells_a_name_stands_for(
        string reference, string values, string? categories, string? name, bool isToldOf = false)
    {
        const string rows = """
            <row r="1"><c r="B1"><f>1</f></c></row><row r="2"><c r="B2"><f>1</f></c></row><row r="3"><c r="B3"><v>5</v></c></row>
            <row r="4"><c r="B4"><v>6</v></c></row><row r="5"><c r="B5"><v>7</v></c></row><row r="6"><c r="B6"><v>8</v></c></row>
            """;
        string chart = $"""
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:layout/><c:barChart><c:ser><c:idx val="0"/><c:order val="0"/>
            <c:tx><c:strRef><c:f>{reference}</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>old</c:v></c:pt></c:strCache></c:strRef></c:tx>
            <c:cat><c:strRef><c:f>{reference}</c:f><c:strCache><c:ptCount val="2"/><c:pt idx="0"><c:v>a</c:v></c:pt><c:pt idx="1"><c:v>b</c:v></c:pt></c:strCache></c:strRef></c:cat>
            <c:val><c:numRef><c:f>{reference}</c:f><c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>99</c:v></c:pt></c:numCache></c:numRef></c:val>
            </c:ser></c:barChart></c:plotArea></c:chart></c:chartSpace>
            """;
        string names = Names(
            ("Sales", "S!$B$2:$B$6"),
            ("Grown", "OFFSET(S!$B$1,0,0,COUNT(S!$B$1:$B$9),1)"),
            ("Two", "S!$B$1:$B$2,S!$B$4:$B$5"),
            ("ยอดขายที่ได้", "OFFSET(S!$B$1,1,0,5,1)"),
            ("Kosten_m²", "S!$B$2:$B$6"),
            ("Broken", "S!#REF!"),
            ("Empty", "OFFSET(S!$B$1,0,0,0,1)"),
            ("Five", "5"),
            ("Copied", "IFERROR(S!$B$2:$B$6,0)"),
            ("Hollow", "IFERROR(S!$B$2:$B$7,0)"),
            ("Counted", "OFFSET(S!$B$1,0,0,SUBTOTAL(2,S!$B$1:$B$9),1)"));
        byte[] package = Package(rows, names, chart, drawing: ChartFrame);

        (LoadedWorkbook loaded, CompatibilityReport report) = Load(package, RecalcMode.Auto);

        ChartSeries series = loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0];
        Said(series.Values).ShouldBe(values);
        Said(series.Categories).ShouldBe(categories);
        series.Name.ShouldBe(name);
        KeptCopies(report).Count.ShouldBe(isToldOf ? 1 : 0);
        if (isToldOf)
        {
            KeptCopies(report).ShouldBe([new ReportLocation("S", "D4", "Chart")]);
            KeptCopies(Diagnose(package, RecalcMode.Auto, Calculated)).Count.ShouldBe(1);
            using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated);
            run.Report.Result.ExitCode.ShouldBe(2);
        }

        static string? Said(DataRef? data) =>
            data is null ? null : string.Join(' ', data.Points.Select(static point => point.Text ?? point.Number?.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A name in small letters is found in capitals, in a chart and in a print area, whatever the language of the computer:
    /// in Turkish the capital of <c>i</c> is not <c>I</c>. Nothing is owed to anyone (Excel 16.0.20625, 2027-01-01).
    /// </summary>
    [Theory]
    [InlineData("Titel_m²", "TITEL_M²")]
    [InlineData("Linie_ที่ได้", "LINIE_ที่ได้")]
    public void A_name_in_every_script_is_found_in_capitals(string name, string capitals)
    {
        string names = Names((DefinedName.PrintArea, $"OFFSET(S!$A$1,0,0,ROWS({capitals}),2)"), (name, "OFFSET(S!$B$1,1,0,5,1)"))
            .Replace($"<definedName name=\"{DefinedName.PrintArea}\"", $"<definedName name=\"{DefinedName.PrintArea}\" localSheetId=\"0\"", StringComparison.Ordinal);
        byte[] package = Package(
            Missing, names, ChartOverB.Replace("S!$B$1:$B$6", $"[0]!{capitals}", StringComparison.Ordinal), drawing: ChartFrame);
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            name.ToUpper(CultureInfo.CurrentCulture).ShouldNotBe(capitals, "the test needs a computer that knows Turkish");

            (LoadedWorkbook loaded, CompatibilityReport report) = Load(package, RecalcMode.Auto);

            loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].Values!.Points
                .Select(static point => (point.Idx, point.Number)).ShouldBe([(0, 84)]);
            loaded.Workbook.DefinedNames.Single(static one => one.Name == DefinedName.PrintArea).Areas.ShouldHaveSingleItem()
                .Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(5, 2)));
            KeptCopies(report).ShouldBeEmpty();
            using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated);
            run.Report.Result.ExitCode.ShouldBe(0);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// The entry of a name is written before the chart and the print area ask for it, so it leaves open whether anything
    /// does: here both come from it, and the page shows it.
    /// </summary>
    [Fact]
    public void The_report_says_of_no_name_on_the_page_that_it_is_not_used()
    {
        string names = Names((DefinedName.PrintArea, "OFFSET(S!$A$1,0,0,ROWS(Sales),2)"), ("Sales", "OFFSET(S!$B$1,1,0,5,1)"))
            .Replace($"<definedName name=\"{DefinedName.PrintArea}\"", $"<definedName name=\"{DefinedName.PrintArea}\" localSheetId=\"0\"", StringComparison.Ordinal);
        byte[] package = Package(Missing, names, ChartOverB.Replace("S!$B$1:$B$6", "[0]!Sales", StringComparison.Ordinal), drawing: ChartFrame);

        (LoadedWorkbook loaded, _) = Load(package, RecalcMode.Auto);
        loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].Values!.Points.ShouldHaveSingleItem().Number.ShouldBe(84);
        loaded.Workbook.DefinedNames.Single(static one => one.Name == DefinedName.PrintArea).Areas.ShouldHaveSingleItem()
            .Range.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(5, 2)));

        using ConversionRunResult run = Convert(package, RecalcMode.Auto, Calculated);
        FeatureEntry entry = run.Report.Features.Single(static one => one.Id == Features.F_PARSE_DefinedNames);
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Sales");
        entry.Detail.ShouldNotBeNull().ShouldContain("sets no print area and no print titles itself");
        entry.Detail.ShouldContain("does not say whether a chart, a formula or anything else in the workbook uses it");
        run.Report.Result.ExitCode.ShouldBe(0);
    }

    /// <summary>The values of several columns are read one column after the other (Excel 16.0.20625, 2026-12-31).</summary>
    [Fact]
    public void The_values_of_a_block_go_down_its_columns()
    {
        const string rows = """
            <row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c><c r="C1"><v>3</v></c></row>
            <row r="2"><c r="A2"><v>4</v></c>%B2%<c r="C2"><v>6</v></c></row>
            """;
        string chart = ChartOverB.Replace("S!$B$1:$B$6", "S!$A$1:$C$2", StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(Package(rows.Replace("%B2%", Missing, StringComparison.Ordinal), chart: chart), RecalcMode.Auto);

        loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].Values!.Points
            .Select(static point => point.Number).ShouldBe([1, 4, 2, 84, 3, 6]);
    }

    /// <summary>The longest series says how many categories there are (Excel 16.0.20625, 2026-12-31).</summary>
    [Theory]
    [InlineData("S!$A$1:$A$2", "S!$A$1:$A$4", 4)]
    [InlineData("S!$A$1:$A$2", "S!$A$1", 2)]
    [InlineData("S!$A$1:$A$6", "S!$A$1:$A$2", 6)]
    public void Names_beyond_the_longest_series_are_no_categories(string first, string second, int categories)
    {
        string series = ChartOverB[ChartOverB.IndexOf("<c:ser>", StringComparison.Ordinal)..ChartOverB.IndexOf("<c:axId", StringComparison.Ordinal)];
        string chart = ChartOverB.Replace(series, Over(first) + Over(second), StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(Package(Missing, chart: chart), RecalcMode.Auto);

        foreach (ChartSeries one in loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series)
        {
            one.Categories!.PtCount.ShouldBe(categories);
            one.Categories.Points.ShouldAllBe(point => point.Idx < categories);
        }

        string Over(string values) => series.Replace("S!$B$1:$B$6", values, StringComparison.Ordinal);
    }

    /// <summary>
    /// A small file can name a million cells a thousand times, or a thousand long texts. What goes beyond the 4,194,304
    /// cells that the charts of a workbook read together keeps its copy, and the smaller rest is still read (FS-11 §3.6).
    /// </summary>
    [Fact]
    public void Charts_read_a_limited_number_of_cells_together()
    {
        const string longest = "S!$B$1:$B$1048575";
        string series = ChartOverB[ChartOverB.IndexOf("<c:ser>", StringComparison.Ordinal)..ChartOverB.IndexOf("<c:axId", StringComparison.Ordinal)];
        string many = ChartOverB.Replace(series, string.Concat(new[] { longest, longest, longest, longest, "S!$B$1:$B$2" }.Select(Over)), StringComparison.Ordinal);

        Values(Load(Package(Missing, chart: many, drawing: ChartFrame), RecalcMode.Auto)).ShouldBe([1_048_575, 1_048_575, 1_048_575, 1, 2]);

        string rows = $"<row r=\"2\">{Missing}</row>" + string.Concat(Enumerable.Range(3, 1000).Select(static row =>
            $"<row r=\"{row}\"><c r=\"C{row}\" t=\"str\"><v>{new string('x', 300)}</v></c></row>"));
        string texts = ChartOverB.Replace("S!$A$1:$A$6", string.Join(',', Enumerable.Repeat("S!$C$3:$C$1002", 500)), StringComparison.Ordinal);
        (LoadedWorkbook Loaded, CompatibilityReport Report) one = Load(Package(rows, chart: texts, drawing: ChartFrame), RecalcMode.Auto);

        Values(one).ShouldBe([1], "the texts took all there was");
        one.Loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series[0].Categories!.Points.ShouldBeEmpty();

        string Over(string values) => series.Replace("S!$B$1:$B$6", values, StringComparison.Ordinal);

        static IEnumerable<int?> Values((LoadedWorkbook Loaded, CompatibilityReport Report) run)
        {
            KeptCopies(run.Report).Count.ShouldBe(1);
            return run.Loaded.Charts.Values.ShouldHaveSingleItem().PlotArea.Plots[0].Series.Select(static one => one.Values!.PtCount);
        }
    }

    /// <summary>Of a copy that stays nothing is said where it is not printed, or where Excel made it with the results.</summary>
    [Fact]
    public void A_copy_that_stays_is_told_of_where_it_is_printed_and_can_be_old()
    {
        string names = Names(("Counted", "OFFSET(S!$B$1,0,0,SUBTOTAL(2,S!$B$1:$B$9),1)"));
        string tiles = Shapes("[0]!Counted", "F");

        Kept(tiles, RecalcMode.Auto).ShouldBe(2, "alone, and in a group");
        Kept(tiles, RecalcMode.Off).ShouldBe(2, "no Excel saved the results, and so none made the copy");
        KeptCopies(Load(Package(Saved, names + Calculation, drawing: tiles, version: Version), RecalcMode.Off).Report).ShouldBeEmpty();
        KeptCopies(Load(Package(Missing, names + Calculation, drawing: tiles, version: Version), RecalcMode.Auto).Report).Count.ShouldBe(2, "new results");
        KeptCopies(Load(Package(Saved, names + Calculation.Replace("/>", " fullCalcOnLoad=\"1\"/>", StringComparison.Ordinal), drawing: tiles, version: Version), RecalcMode.Off).Report)
            .Count.ShouldBe(2, "the file asks for new results");
        Kept(tiles.Replace("<xdr:clientData/>", """<xdr:clientData fPrintsWithSheet="0"/>""", StringComparison.Ordinal), RecalcMode.Auto).ShouldBe(0);
        Kept(tiles.Replace("name=\"Tile\"", "name=\"Tile\" hidden=\"1\"", StringComparison.Ordinal), RecalcMode.Auto).ShouldBe(0);

        int Kept(string drawing, RecalcMode mode) => KeptCopies(Load(Package(Missing, names, drawing: drawing), mode).Report).Count;
    }

    /// <summary>
    /// How many points Excel 16.0.20625 takes (2026-12-30) beside a table in A1:B6 with a total row: that row is
    /// none where a range of the table ends in it.
    /// </summary>
    [Theory]
    [InlineData("S!$A$2:$A$6", true, 4)]
    [InlineData("S!$A$1:$A$6", true, 5)]
    [InlineData("S!$A$5:$A$6", true, 1)]
    [InlineData("S!$A$6", true, 1)]
    [InlineData("S!$A$6:$B$6", true, 2)]
    [InlineData("S!$A$2:$A$8", true, 7)]
    [InlineData("S!$C$2:$C$6", true, 5)]
    [InlineData("(S!$A$2:$A$5,S!$A$6)", true, 5)]
    [InlineData("S!$A$2:$A$6", false, 5)]
    public void The_total_row_of_a_table_is_no_point(string reference, bool visibleOnly, int points)
    {
        string chart = ChartOverB.Replace("S!$B$1:$B$6", reference, StringComparison.Ordinal);
        if (!visibleOnly)
        {
            chart = chart.Replace("""plotVisOnly val="1" """.Trim(), """plotVisOnly val="0" """.Trim(), StringComparison.Ordinal);
        }

        (LoadedWorkbook loaded, _) = Load(Package(Missing, chart: chart), RecalcMode.Off);
        var table = new SheetTable("T", new CellRange(new CellRef(1, 1), new CellRef(6, 2)), true, true, null);
        WorkbookModel workbook = loaded.Workbook with { Sheets = [loaded.Workbook.Sheets[0] with { Tables = [table] }] };
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);

        var texts = new CellTexts(workbook, loaded.Styles, null, CultureSpec.EnUs);
        var cells = new WorkbookCells(workbook);
        ChartValues.FromCells(loaded.Charts, workbook, cells, new NamedCells(workbook), texts, governor, new ReportBuilder(EngineWarnings.Messages), CellCopies.Of(workbook, isCalculated: true))
            .Values.Single().PlotArea.Plots[0].Series[0].Values!.PtCount.ShouldBe(points);
    }

    /// <summary>What Excel 16.0.20625 makes of a cell that names a series or a chart (2026-12-31).</summary>
    [Theory]
    [InlineData("><v>46203</v>", @"dd\.mm\.yyyy", "30.06.2026")]
    [InlineData("><v>0.125</v>", "0.0%", "12.5%")]
    [InlineData("><v>46023</v>", "mmm yyyy", "Jan 2026")]
    [InlineData("><v>0.333333333333333</v>", "General", "0.333333333")]
    [InlineData("><v>123456789012</v>", "General", "1.23457E+11")]
    [InlineData("><v>-5</v>", "#,##0;[Red](#,##0)", "(5)")]
    [InlineData("><v>5</v>", "_-* #,##0.00 €_-", " 5.00 € ")]
    [InlineData("><v>1.5</v>", "# ?/?", "1 1/2")]
    [InlineData("><v>-3</v>", "yyyy-mm-dd", "#######")]
    [InlineData("><v>7</v>", ";;;", "")]
    [InlineData(">", "0.00", "")]
    [InlineData(""" t="str"><v>x</v>""", "\"pre \"@", "pre x")]
    [InlineData(""" t="str"><v></v>""", "General", "")]
    [InlineData(""" t="b"><v>1</v>""", "General", "TRUE")]
    [InlineData(""" t="e"><v>#DIV/0!</v>""", "General", "#DIV/0!")]
    [InlineData(""" t="e"><v>#DIV/0!</v>""", "0.0;;;", "")]
    [InlineData(""" t="e"><v>#N/A</v>""", "\"pre \"@", "pre #N/A")]
    [InlineData(""" t="b"><v>1</v>""", "0;0;0;\"t: \"@", "t: TRUE")]
    [InlineData("><v>5</v>", "\"pre \"@", "5")]
    public void A_title_and_a_name_are_what_the_cell_shows(string cell, string format, string expected)
    {
        string rows = $"""<row r="1"><c r="A1" s="1"{cell}</c></row><row r="2">{Missing}</row>""";
        string chart = ChartOverB.Replace(
            "<c:chart>", "<c:chart><c:title><c:tx><c:strRef><c:f>S!$A$1</c:f></c:strRef></c:tx></c:title>", StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(Package(rows, chart: chart, format: format), RecalcMode.Auto);

        ChartSpace drawn = loaded.Charts.Values.Single();
        drawn.PlotArea.Plots[0].Series[0].Name.ShouldBe(expected);
        drawn.Title!.Runs.ShouldHaveSingleItem().Text.ShouldBe(expected);
    }

    /// <summary>
    /// What Excel 16.0.20625 shows in a shape that is linked to a cell (2026-12-31), and what stays as it was saved. A
    /// body is written here as its runs: <c>F</c> the field of a link, <c>N</c> one of another kind, <c>R</c> a run,
    /// <c>B</c> a break, <c>|</c> a new paragraph. Each held "old".
    /// </summary>
    [Theory]
    [InlineData("S!$B$2", "F", "84.0 kg")]
    [InlineData("$B$2", "F", "84.0 kg")]
    [InlineData(" =s!B2 ", "F", "84.0 kg")]
    [InlineData("S!$A$1:$B$2", "F", "42")]
    [InlineData("S!$A:$B", "F", "42")]
    [InlineData("S!$C$2", "F", " ")]
    [InlineData("S!$D$2", "F", " ")]
    [InlineData("S!$Z$9", "F", " ")]
    [InlineData("Pay", "F", "84.0 kg")]
    [InlineData("[0]!pay", "F", "84.0 kg")]
    [InlineData("Both", "F", "42")]
    [InlineData("'S'!Both", "F", "42")]
    [InlineData("[0]!Both", "F", "84.0 kg")]
    [InlineData("[0]!Own", "F", "42")]
    [InlineData("Larger", "F", "84.0 kg")]
    [InlineData("[0]!Larger", "F", "84.0 kg")]
    [InlineData("ที่ได้", "F", "84.0 kg")]
    [InlineData("[0]!ที่ได้", "F", "84.0 kg")]
    [InlineData("OFFSET(S!$A$1,1,1)", "F", "84.0 kg")]
    [InlineData("OFFSET($A$1,1,1)", "F", "84.0 kg")]
    [InlineData("OFFSET(Nowhere!$A$1,1,1)", "F", "old")]
    [InlineData("SUM(S!$A$1:$B$2)", "F", "old")]
    [InlineData("[0]!Loose", "F", "old")]
    [InlineData("[0]!Gone", "F", "old")]
    [InlineData("Twice", "F", "old")]
    [InlineData("S!$B$2*2", "F", "old")]
    [InlineData("(S!$B$2,S!$A$1)", "F", "old")]
    [InlineData("S!$B$2,S!$A$1", "F", "old")]
    [InlineData("Gone!$B$2", "F", "old")]
    [InlineData("", "F", "old")]
    [InlineData("S!$B$2", "FR", "84.0 kg old")]
    [InlineData("S!$B$2", "FF", "84.0 kg old")]
    [InlineData("S!$B$2", "F|F", "84.0 kg old")]
    [InlineData("S!$B$2", "RF", "old old")]
    [InlineData("S!$B$2", "|F", "old")]
    [InlineData("S!$B$2", "BF", "old")]
    [InlineData("S!$B$2", "R", "old")]
    [InlineData("S!$B$2", "N", "old")]
    public void A_shape_shows_the_cell_it_is_linked_to(string link, string body, string expected)
    {
        const string names = """
            <definedNames><definedName name="Pay">S!$B$2</definedName><definedName name="Twice">S!$B$2*2</definedName>
            <definedName name="ที่ได้">S!$B$2</definedName>
            <definedName name="Both">S!$B$2</definedName><definedName name="Both" localSheetId="0">S!$A$1</definedName>
            <definedName name="Own" localSheetId="0">S!$A$1</definedName><definedName name="Loose">INDIRECT("B2")</definedName>
            <definedName name="Larger">IF(S!$B$2&gt;S!$A$1,S!$B$2,S!$A$1)</definedName></definedNames>
            """;
        string cells = Missing.Replace("<c ", """<c s="1" """, StringComparison.Ordinal)
            + """<c r="C2" t="str"><v></v></c><c r="D2" s="2"><v>-1</v></c>""";
        byte[] package = Package(cells, names, drawing: Shapes(link, body), format: "0.0 \"kg\"");

        (LoadedWorkbook loaded, _) = Load(package, RecalcMode.Auto);
        (LoadedWorkbook saved, _) = Load(package, RecalcMode.Off);

        TextsOf(loaded).ShouldBe([expected, expected], "alone, and in a group");

        // Without a calculation B2 has no result: its copy stays, and every other cell is read all the same.
        string left = expected.Replace("84.0 kg", "old", StringComparison.Ordinal);
        TextsOf(saved).ShouldBe([left, left]);
    }

    /// <summary>
    /// A linked shape shows a number in the format of its cell, and a text, a truth value and an error as they are, whatever the
    /// format makes of texts (Excel 16.0.20625, 2027-01-02, some 120 shapes). A title and a name do take that part.
    /// </summary>
    [Theory]
    [InlineData("t=\"str\"><v>x</v>", "\"pre \"@", "x")]
    [InlineData("t=\"str\"><v>x</v>", "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)", "x")]
    [InlineData("t=\"str\"><v>x</v>", ";;;", "x")]
    [InlineData("t=\"str\"><v>x</v>", "0;0;0;\"t\"", "x")]
    [InlineData("t=\"b\"><v>1</v>", "\"pre \"@", "TRUE")]
    [InlineData("t=\"e\"><v>#N/A</v>", "0;;;\"t: \"@", "#N/A")]
    [InlineData("><v>5</v>", "0.0;;;\"t: \"@", "5.0")]
    [InlineData("><v>-5</v>", "0.0;\"neg \"0", "neg 5")]
    [InlineData("><v>5</v>", "\"pre \"@", "5")]
    [InlineData("><v>5</v>", ";;;", " ")]
    public void A_shape_takes_from_a_format_what_is_for_numbers(string cell, string format, string expected)
    {
        string rows = $"<row r=\"2\"><c r=\"B2\" s=\"1\" {cell}</c></row>";

        TextsOf(Load(Package(rows, drawing: Shapes("S!$B$2", "F"), format: format), RecalcMode.Auto).Loaded).ShouldBe([expected, expected]);
    }

    /// <summary>What the shapes of the first sheet say, those in a group too.</summary>
    private static string[] TextsOf(LoadedWorkbook loaded) =>
    [
        .. loaded.Workbook.Sheets[0].Drawings
            .Select(static frame => frame.Content is GroupContent group ? group.Members[0].Content : frame.Content)
            .Select(static content => string.Join(' ', ((ShapeContent)content!).Text!.Paragraphs
                .SelectMany(static paragraph => paragraph.Runs)
                .Select(static run => (run as TextRun.Field)?.Characters ?? (run as TextRun.Text)?.Characters)
                .Where(static text => text is not null))),
    ];

    /// <summary>Excel keeps 255 characters of a name, and half a letter would be none.</summary>
    [Fact]
    public void A_name_ends_after_255_characters()
    {
        string text = new string('y', 254) + "\U0001F600yy";
        string rows = $"""<row r="1"><c r="A1" t="str"><v>{text}</v></c></row><row r="2">{Missing}</row>""";

        (LoadedWorkbook loaded, _) = Load(Package(rows, chart: ChartOverB), RecalcMode.Auto);

        loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Name.ShouldBe(text[..254]);
    }

    /// <summary>In the language of the run, as the cell itself is printed.</summary>
    [Fact]
    public void The_names_of_a_chart_are_in_the_language_of_the_run()
    {
        string rows = $"""<row r="1"><c r="A1" s="1"><v>46082</v></c></row><row r="2">{Missing}</row>""";
        EngineCultures.TryGet("de-DE", out CultureSpec? german).ShouldBeTrue();

        (LoadedWorkbook loaded, _) = Load(Package(rows, chart: ChartOverB, format: "mmmm"), RecalcMode.Auto, german);

        loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Name.ShouldBe("März");
    }

    /// <summary>
    /// What Excel 16.0.20625 writes for categories in several columns and rows (2026-12-31 to 2027-01-02): the direction of
    /// the values says whether a column or a row is a level, and what is hidden is none. A level without one name is none
    /// either, and the last name of any level is the last category that is counted.
    /// </summary>
    [Theory]
    [InlineData("S!$A$2:$B$6", "S!$D$2:$D$6", true, "one two four seven", "A A B ")]
    [InlineData("S!$A$2:$C$3", "S!$D$2:$D$3", true, "i ii", "one two|A A")]
    [InlineData("S!$A$2:$C$3", "S!$A$7:$C$7", true, "A two ii", "A one i")]
    [InlineData("S!$A$2:$C$4", "S!$D$2:$D$4", true, "i ii iii", "one two four|A A B")]
    [InlineData("S!$A$2:$C$4", "S!$A$7:$C$7", true, "B four iii", "A two ii|A one i")]
    [InlineData("S!$A$2:$B$4", "S!$A$7:$B$7", true, "B four", "A two|A one")]
    [InlineData("S!$F$2:$G$6", "S!$D$2:$D$6", false, "A A B", "")]
    [InlineData("S!$F$2:$F$6", "S!$D$2:$D$6", false, "A A B", "")]
    [InlineData("S!$G$2:$H$6", "S!$D$2:$D$6", false, "10 20 40 70", "")]
    [InlineData("S!$H$2:$I$6", "S!$D$2:$D$6", true, "Jan 2026 Feb 2026 Mar 2026 May 2026", "10 20 40 70")]
    [InlineData("S!$A$2:$C$2", "S!$A$7:$C$7", false, "A one i", "")]
    [InlineData("(S!$A$2:$B$3,S!$A$4:$B$6)", "S!$D$2:$D$6", true, "one two four seven", "A A B ")]
    [InlineData("(S!$A$2:$C$3,S!$B$4:$C$6)", "S!$D$2:$D$6", true, "i ii iii v", "one two four seven|A A  ")]
    [InlineData("(S!$D$2:$F$3,S!$A$4:$C$6)", "S!$D$2:$D$6", true, "A A iii v", "  four seven|10 20 B ")]
    [InlineData("S!$A$2:$B$6", "S!$D$2:$D$3", true, "one two", "A A")]
    [InlineData("S!$D$2:$F$6", "S!$D$2:$D$6", true, "A A B ", "10 20 40 70")]
    [InlineData("S!$A$2:$E$6", "S!$D$2:$D$6", true, "10 20 40 70", "i ii iii v|one two four seven|A A B ")]
    [InlineData("S!$A$2:$B$8", "S!$D$2:$D$8", true, "one two four seven 20", "A A B  10")]
    [InlineData("S!$D$2:$E$6", "S!$D$2:$D$6", false, "10 20 40 70", "")]
    [InlineData("S!$E$2:$F$6", "S!$D$2:$D$6", false, "A A B", "")]
    public void Categories_in_several_columns_and_rows_are_levels(string categories, string values, bool hasLevels, string names, string outer)
    {
        // Row 5 and column G are hidden, column E is empty, and column I holds months.
        string[][] cells =
        [
            ["A", "one", "i", "10", "", "A", "one", "10", "46023"],
            ["A", "two", "ii", "20", "", "A", "two", "20", "46054"],
            ["B", "four", "iii", "40", "", "B", "four", "40", "46082"],
            ["C", "six", "iv", "60", "", "C", "six", "60", "46113"],
            ["", "seven", "v", "70", "", "", "seven", "70", "46143"],
            ["10", "20", "30"],
        ];
        IEnumerable<string> rows = cells.Select((row, r) =>
            $"""<row r="{r + 2}"{(r == 3 ? " hidden=\"1\"" : "")}>{string.Concat(row.Select((text, c) => CellOf(text, c, r + 2)))}</row>""");
        string chart = ChartOverB.Replace("S!$A$1:$A$6", categories, StringComparison.Ordinal)
            .Replace("S!$B$1:$B$6", values, StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(
            Package($"""<row r="1"><c r="E1"><f>1</f></c></row>{string.Concat(rows)}""", chart: chart, format: "mmm yyyy", hiddenColumn: 7),
            RecalcMode.Auto);

        DataRef drawn = loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Categories!;
        drawn.MultiLevel.ShouldBe(hasLevels);
        Joined(drawn.Points).ShouldBe(names);
        string.Join('|', drawn.OuterLevels.Select(Joined)).ShouldBe(outer);
        drawn.OuterLevels.Append(drawn.Points).SelectMany(static level => level).ShouldAllBe(one => one.Idx < drawn.PtCount);

        string Joined(IReadOnlyList<CachePoint> level) =>
            string.Join(' ', Enumerable.Range(0, drawn.PtCount!.Value).Select(at => level.SingleOrDefault(one => one.Idx == at))
                .Select(static one => one?.Text ?? one?.Number?.ToString(CultureInfo.InvariantCulture)));

        static string CellOf(string text, int column, int row)
        {
            bool isNumber = double.TryParse(text, CultureInfo.InvariantCulture, out _);
            string attributes = !isNumber ? " t=\"str\"" : column == 8 ? " s=\"1\"" : string.Empty;
            return text.Length == 0 ? string.Empty : $"""<c r="{(char)('A' + column)}{row}"{attributes}><v>{text}</v></c>""";
        }
    }

    /// <summary>Numbers stay numbers where a list of categories is put together of two.</summary>
    [Fact]
    public void Numbers_out_of_two_ranges_are_numbers()
    {
        string chart = ChartOverB.Replace("S!$A$1:$A$6", "(S!$A$1:$A$2,S!$A$4:$A$5)", StringComparison.Ordinal);
        string rows = string.Concat(Enumerable.Range(1, 5).Select(static r => $"""<row r="{r}"><c r="A{r}"><v>{r}</v></c><c r="B{r}"><f>{r}</f></c></row>"""));

        (LoadedWorkbook loaded, _) = Load(Package(rows, chart: chart), RecalcMode.Auto);

        DataRef drawn = loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Categories!;
        drawn.IsNumeric.ShouldBeTrue();
        drawn.Points.Select(static one => one.Number).ShouldBe([1.0, 2.0, 4.0, 5.0]);
    }

    /// <summary>Excel writes no copy of categories that are all without a name, be their cells empty or show nothing (2027-01-02).</summary>
    [Theory]
    [InlineData("")]
    [InlineData("""<c r="A1" t="str"><v></v></c><c r="B1" t="str"><v></v></c>""")]
    public void Columns_without_a_name_give_no_copy(string cells)
    {
        string chart = ChartOverB.Replace("S!$A$1:$A$6", "S!$A$1:$B$2", StringComparison.Ordinal).Replace("S!$B$1:$B$6", "S!$C$1:$C$2", StringComparison.Ordinal);

        (LoadedWorkbook loaded, _) = Load(
            Package($"""<row r="1">{cells}<c r="C1"><v>1</v></c></row><row r="2"><c r="C2"><v>2</v></c><c r="D2"><f>1</f></c></row>""", chart: chart),
            RecalcMode.Auto);

        ChartSeries drawn = loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0];
        drawn.Values!.Points.Select(static one => one.Number).ShouldBe([1.0, 2.0]);
        drawn.Categories.ShouldNotBeNull().HasCache.ShouldBeFalse();
        (drawn.Categories.PtCount, drawn.Categories.Points.Count, drawn.Categories.OuterLevels.Count).ShouldBe((null, 0, 0));
    }

    /// <summary>
    /// Names out of thirty-three columns are all drawn; of one column more the innermost alone is, and the report says so. A
    /// column without a name is not counted, wherever it stands.
    /// </summary>
    [Theory]
    [InlineData(33, 0, false)]
    [InlineData(34, 0, true)]
    [InlineData(40, 7, false)]
    [InlineData(40, 6, true)]
    public void More_columns_of_names_than_a_chart_draws_are_told(int columns, int unnamed, bool isTold)
    {
        string values = new CellRef(2, columns + 1).ToA1();
        IEnumerable<string> rows = Enumerable.Range(2, 2).Select(row =>
            $"""<row r="{row}">{string.Concat(Enumerable.Range(1, columns).Where(column => column % 5 != 0 || column > 5 * unnamed).Select(column => $"""<c r="{new CellRef(row, column).ToA1()}" t="str"><v>n{column}</v></c>"""))}<c r="{new CellRef(row, columns + 1).ToA1()}"><v>{row}</v></c></row>""");
        string chart = ChartOverB.Replace("S!$A$1:$A$6", $"S!A2:{new CellRef(3, columns).ToA1()}", StringComparison.Ordinal)
            .Replace("S!$B$1:$B$6", $"S!{values}:{new CellRef(3, columns + 1).ToA1()}", StringComparison.Ordinal)
            .Replace("</c:barChart>", """</c:barChart><c:catAx><c:axId val="1"/><c:delete val="0"/><c:crossAx val="2"/><c:noMultiLvlLbl val="0"/></c:catAx><c:valAx><c:axId val="2"/><c:crossAx val="1"/></c:valAx>""", StringComparison.Ordinal);

        using ConversionRunResult run = Convert(
            Package($"""<row r="1"><c r="A1"><f>1</f></c></row>{string.Concat(rows)}""", chart: chart, drawing: ChartFrame), RecalcMode.Auto, Calculated);

        run.Report.Formulas.RecalcMode.ShouldBe(RecalcMode.StrictV1);
        run.Report.Features.Where(static one => one.Id == Features.F_CHT_AxisCategory).Select(static one => one.Status)
            .ShouldBe(isTold ? [FeatureStatus.Approximated] : []);
    }

    /// <summary>A scatter has two lists of numbers, and the title of an axis can be a cell as the one of the chart can.</summary>
    [Fact]
    public void A_scatter_and_the_title_of_its_axis_are_drawn_from_the_calculated_cells()
    {
        string rows = $"""<row r="1"><c r="A1"><v>42</v></c><c r="B1"><f>1</f></c></row><row r="2"><c r="A2"><v>43</v></c>{Missing}</row>""";
        const string old = """<c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>99</c:v></c:pt></c:numCache>""";
        const string chart = $"""
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:scatterChart>
            <c:scatterStyle val="lineMarker"/><c:ser><c:idx val="0"/><c:order val="0"/>
            <c:xVal><c:numRef><c:f>S!$B$1:$B$2</c:f>{old}</c:numRef></c:xVal><c:yVal><c:numRef><c:f>S!$A$1:$A$2</c:f>{old}</c:numRef></c:yVal></c:ser>
            <c:axId val="1"/><c:axId val="2"/></c:scatterChart>
            <c:valAx><c:axId val="1"/><c:axPos val="b"/><c:title><c:tx><c:strRef><c:f>S!$B$2</c:f></c:strRef></c:tx></c:title><c:crossAx val="2"/></c:valAx>
            <c:valAx><c:axId val="2"/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx></c:plotArea></c:chart></c:chartSpace>
            """;

        (LoadedWorkbook loaded, _) = Load(Package(rows, chart: chart), RecalcMode.Auto);

        PlotArea drawn = loaded.Charts.Values.ShouldHaveSingleItem().PlotArea;
        ChartSeries series = drawn.Plots[0].Series.ShouldHaveSingleItem();
        series.XValues!.Points.Select(static point => point.Number).ShouldBe([11, 84]);
        series.YValues!.Points.Select(static point => point.Number).ShouldBe([42, 43]);
        drawn.Axes[0].Title!.Runs.ShouldHaveSingleItem().Text.ShouldBe("84");
    }

    /// <summary>A day has another number in a workbook that counts from 1904, in a name as in <c>TEXT</c>.</summary>
    [Fact]
    public void Days_count_from_1904_where_the_workbook_says_so()
    {
        string rows = $"""<row r="1"><c r="A1" s="1"><v>45000</v></c></row><row r="2">{Missing}</row>""";
        foreach ((string properties, string day) in new[] { ("", "2023-03-15"), ("""<workbookPr date1904="1"/>""", "2027-03-16") })
        {
            (LoadedWorkbook loaded, _) = Load(Package(rows, chart: ChartOverB, format: "yyyy-mm-dd", version: properties), RecalcMode.Auto);

            loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Name.ShouldBe(day);
            new TextInFormat(loaded.Workbook).Write(EngineValue.OfNumber(45000), "yyyy-mm-dd")!.Text.ShouldBe(day);
        }
    }

    /// <summary>The cells a pivot chart names hold its grand totals too, which it does not plot.</summary>
    [Fact]
    public void A_chart_of_a_pivot_table_keeps_its_points()
    {
        string chart = ChartOverB.Replace(
            "<c:chart>", """<c:pivotSource><c:name>[a]S!P</c:name><c:fmtId val="0"/></c:pivotSource><c:chart>""", StringComparison.Ordinal);
        (LoadedWorkbook loaded, _) = Load(Package(Missing, chart: chart), RecalcMode.Auto);

        loaded.Formulas.RecalcMode.ShouldBe(RecalcMode.StrictV1);
        loaded.Charts.Values.Single().PlotArea.Plots[0].Series[0].Values!.Points.ShouldHaveSingleItem().Number.ShouldBe(99);
    }

    /// <summary>Texts that Excel 16.0.20625 has for <c>TEXT</c> (2026-12-30).</summary>
    [Theory]
    [InlineData(1234.5, "#,##0.00", "1,234.50")]
    [InlineData(-1234.567, "$#,##0.00;[Red]-$#,##0.00", "-$1,234.57")]
    [InlineData(1234.5, """_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)""", " $1,234.50 ")]
    [InlineData(46385.75, "dddd, mmmm d, yyyy", "Tuesday, December 29, 2026")]
    [InlineData(46385.75, "h:mm AM/PM", "6:00 PM")]
    [InlineData(43.5, "[h]:mm", "1044:00")]
    [InlineData(-5, "", "-")]
    [InlineData(123456789012.345, "General", "1.23457E+11")]
    [InlineData(-5, "d mmm yyyy", "#VALUE!")]
    [InlineData(2958466, "yyyy", "#VALUE!")]
    [InlineData(1, "00:00", null)]
    [InlineData(1, "\"day\"00:00", null)]
    [InlineData(1.5, "# ?/?", "1 1/2")]
    [InlineData(1.5, "#\" and \"?/?", null)]
    [InlineData(1, "standard", null)]
    public void Text_writes_as_the_cells_do(double value, string format, string? expected)
    {
        EngineValue? text = new TextInFormat(Workbook()).Write(EngineValue.OfNumber(value), format);

        (text?.Kind == EngineValueKind.Error ? CellErrorLiterals.Of(text.Error) : text?.Text).ShouldBe(expected);
    }

    [Fact]
    public void Text_keeps_a_text_that_the_format_says_nothing_about()
    {
        TextInFormat texts = new(Workbook());

        texts.Write(EngineValue.OfText("abc"), "0.00")!.Text.ShouldBe("abc");
        texts.Write(EngineValue.OfText("abc"), "\"<\"@\">\"")!.Text.ShouldBe("<abc>");
        texts.Write(EngineValue.OfText("abc"), string.Empty)!.Text.ShouldBe("abc");
    }

    /// <summary>Where a chart or a shape stands that is reported to keep the copy the file holds.</summary>
    internal static IReadOnlyList<ReportLocation> KeptCopies(CompatibilityReport report)
    {
        FeatureEntry? entry = report.Features.SingleOrDefault(
            static one => one.Id == Features.F_REC_ProfileViolation && one.Status == FeatureStatus.Unsupported);
        entry?.Detail.ShouldNotBeNull().ShouldContain("keeps the copy of them that the file holds");
        return entry?.Locations ?? [];
    }

    internal static string Names(params (string Name, string Text)[] names) =>
        $"<definedNames>{string.Concat(names.Select(static name => $"<definedName name=\"{name.Name}\">{SecurityElement.Escape(name.Text)}</definedName>"))}</definedNames>";

    private static CellValue B2(LoadedWorkbook loaded) =>
        loaded.Workbook.Sheets[0].Rows.SelectMany(static row => row.Cells).Single(static cell => cell.Ref.ToA1() == "B2").Value;

    private static WorkbookModel Workbook() => Load(Package(Saved), RecalcMode.Off).Loaded.Workbook;

    internal static IRecalcEngine Calculated() => new CellEngine([]);

    private static IRecalcEngine Fancy() =>
        new CellEngine([new FormulaCall(new FunctionCall("FANCY", []), 1, new SheetCell(0, new CellRef(2, 2)))]);

    internal static (LoadedWorkbook Loaded, CompatibilityReport Report) Load(
        byte[] bytes, RecalcMode mode, CultureSpec? culture = null)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(bytes), governor);
        var report = new ReportBuilder(EngineWarnings.Messages);
        LoadedWorkbook loaded = WorkbookLoading.Load(
            package,
            governor,
            report,
            calculation: new WorkbookCalculationRequest(mode, ConversionRun.ReferenceDate, Calculated, culture));
        return (loaded, report.Build(new ReportEnvelope(
            RendlioBuild.Engine, new InputInfo(new string('0', 64), 0, null), [], ReportMode.Convert, 1, loaded.Formulas, Timings.Zero)));
    }

    internal static ConversionRunResult Convert(byte[] bytes, RecalcMode mode, Func<IRecalcEngine?> engine, bool emitIr = false)
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("in.xlsx");
        File.WriteAllBytes(path, bytes);
        return new ConversionRunResult(ConversionRun.Options() with { Recalculate = mode }, emitIr, path, engineFactory: engine);
    }

    private static CompatibilityReport Diagnose(byte[] bytes, RecalcMode mode, Func<IRecalcEngine?> engine)
    {
        using var directory = new OutputDirectory();
        string path = directory.PathTo("in.xlsx");
        File.WriteAllBytes(path, bytes);
        return ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options() with { Recalculate = mode }) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(path, engine),
            static _ => { }).Report;
    }

    /// <summary>A drawing with a shape that is linked to a cell, alone and in a group.</summary>
    private static string Shapes(string link, string body)
    {
        string paragraphs = string.Concat(body.Split('|').Select(static runs => $"<a:p>{string.Concat(runs.Select(Run))}</a:p>"));
        string shape = $"""
            <xdr:sp macro="" textlink="{SecurityElement.Escape(link)}"><xdr:nvSpPr><xdr:cNvPr id="2" name="Tile"/><xdr:cNvSpPr/></xdr:nvSpPr>
            <xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="900000" cy="400000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr>
            <xdr:txBody><a:bodyPr/><a:lstStyle/>{paragraphs}</xdr:txBody></xdr:sp>
            """;
        const string box = """<a:off x="0" y="0"/><a:ext cx="900000" cy="400000"/><a:chOff x="0" y="0"/><a:chExt cx="900000" cy="400000"/>""";
        string group = $"""
            <xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="3" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>
            <xdr:grpSpPr><a:xfrm>{box}</a:xfrm></xdr:grpSpPr>{shape}</xdr:grpSp>
            """;
        return "<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\""
            + " xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
            + string.Concat(new[] { shape, group }.Select(static content => $"""
                <xdr:oneCellAnchor><xdr:from><xdr:col>3</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>3</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>
                <xdr:ext cx="900000" cy="400000"/>{content}<xdr:clientData/></xdr:oneCellAnchor>
                """)) + "</xdr:wsDr>";

        static string Run(char kind) => kind switch
        {
            'F' => """<a:fld id="{B8ADDEFE-BF52-4FD4-8C5D-6B85EF6FF701}" type="TxLink"><a:t>old</a:t></a:fld>""",
            'N' => """<a:fld id="{B8ADDEFE-BF52-4FD4-8C5D-6B85EF6FF702}" type="slidenum"><a:t>old</a:t></a:fld>""",
            'B' => "<a:br/>",
            _ => "<a:r><a:t>old</a:t></a:r>",
        };
    }

    /// <summary>
    /// One sheet as a program writes it. <paramref name="cells"/> is the row 2, or whole rows, and
    /// <paramref name="format"/> the number format of the cells with <c>s="1"</c>; <c>s="2"</c> is a day.
    /// </summary>
    internal static byte[] Package(
        string cells, string properties = "", string? chart = null, string format = "0%", int hiddenColumn = 0,
        string version = "", string? drawing = null, int columnStyle = 0)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string sheets = "application/vnd.openxmlformats-officedocument.spreadsheetml";
        string rows = cells.StartsWith("<row", StringComparison.Ordinal)
            ? cells
            : $"""<row r="1"><c r="A1"><v>42</v></c></row><row r="2">{cells}</row>""";
        string columns = columnStyle != 0 ? $"""<cols><col min="2" max="3" style="{columnStyle}"/></cols>"""
            : hiddenColumn == 0 ? string.Empty : $"""<cols><col min="{hiddenColumn}" max="{hiddenColumn}" hidden="1"/></cols>""";
        var parts = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = $"""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="{sheets}.sheet.main+xml"/>
                <Override PartName="/xl/styles.xml" ContentType="{sheets}.styles+xml"/>
                <Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>
                <Override PartName="/xl/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="{sheets}.worksheet+xml"/></Types>
                """,
            ["_rels/.rels"] = $"""<Relationships xmlns="{relationships}"><Relationship Id="rId1" Type="{office}/officeDocument" Target="xl/workbook.xml"/></Relationships>""",
            ["xl/workbook.xml"] = $"""<workbook xmlns="{main}" xmlns:r="{office}">{version}<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets>{properties}</workbook>""",
            ["xl/_rels/workbook.xml.rels"] = $"""
                <Relationships xmlns="{relationships}"><Relationship Id="rId1" Type="{office}/worksheet" Target="worksheets/sheet1.xml"/>
                <Relationship Id="rId2" Type="{office}/styles" Target="styles.xml"/></Relationships>
                """,
            ["xl/styles.xml"] = $"""
                <styleSheet xmlns="{main}"><numFmts count="1"><numFmt numFmtId="164" formatCode="{SecurityElement.Escape(format)}"/></numFmts>
                <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
                <fills count="1"><fill><patternFill patternType="none"/></fill></fills><borders count="1"><border/></borders>
                <cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="3"><xf/><xf numFmtId="164" applyNumberFormat="1"/><xf numFmtId="14" applyNumberFormat="1"/></cellXfs>
                </styleSheet>
                """,
            ["xl/worksheets/sheet1.xml"] = $"""
                <worksheet xmlns="{main}" xmlns:r="{office}">{columns}<sheetData>{rows}</sheetData>{(chart is null && drawing is null ? string.Empty : """<drawing r:id="rId1"/>""")}</worksheet>
                """,
        };
        if (chart is not null || drawing is not null)
        {
            parts["xl/worksheets/_rels/sheet1.xml.rels"] = $"""<Relationships xmlns="{relationships}"><Relationship Id="rId1" Type="{office}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""";
            parts["xl/drawings/drawing1.xml"] = drawing ?? """<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"/>""";
        }

        if (chart is not null)
        {
            parts["xl/drawings/_rels/drawing1.xml.rels"] = $"""<Relationships xmlns="{relationships}"><Relationship Id="rId1" Type="{office}/chart" Target="../charts/chart1.xml"/></Relationships>""";
            parts["xl/charts/chart1.xml"] = chart;
        }

        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in parts)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return bytes.ToArray();
    }

    /// <summary>An engine that gives 84 for B2 and 11 for every other formula, and does no rule.</summary>
    private sealed class CellEngine(IReadOnlyList<FormulaCall> calls) : IRecalcEngine
    {
        public Rendlio.Recalc.EngineInfo Info { get; } = new("fakecalc", "1.2.3", 1);

        public RecalcProfile SupportedFunctions() => RecalcProfile.Published;

        public IFormulaCalculation LoadFormulas(
            WorkbookModel model, IReadOnlyList<FormulaCell> formulas, Action checkpoint) =>
            new Calculation(formulas, calls);

        public IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken cancellationToken) =>
            throw new NotSupportedException("no rule asks here.");

        public PreparedExpression PrepareExpression(
            IWorkbookHandle workbook, int sheetIndex, CellRef origin, string formulaText) =>
            throw new NotSupportedException("no rule asks here.");

        public IReadOnlyList<EngineValue> EvaluateExpressions(
            IWorkbookHandle workbook,
            PreparedExpression expression,
            IReadOnlyList<CellRef> cells,
            EvalOptions options,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("no rule asks here.");

        public void Dispose()
        {
        }

        private sealed class Calculation(IReadOnlyList<FormulaCell> formulas, IReadOnlyList<FormulaCall> calls)
            : IFormulaCalculation
        {
            private bool _isDone;

            public FormulaFacts Facts { get; } = new(formulas.Count, calls, []);

            public IReadOnlyList<CalculatedCell> Calculate(int count, TextFunction text)
            {
                if (_isDone)
                {
                    return [];
                }

                _isDone = true;
                return [.. formulas.Select(static one => new CalculatedCell(
                    one.At, EngineValue.OfNumber(one.At.Cell.ToA1() == "B2" ? 84 : 11)))];
            }

            public void Dispose()
            {
            }
        }
    }
}
