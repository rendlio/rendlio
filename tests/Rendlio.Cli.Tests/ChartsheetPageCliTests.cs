using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-03 §4.3's chartsheet page through the command line (RE-1941): FS-10 §2's three selections and
/// its split mode over <c>LAY/chartsheet-page</c> — a data sheet, then a chartsheet whose one chart
/// frame is an <c>xdr:absoluteAnchor</c> — and what <c>diagnose</c> says about the same bytes.
/// </summary>
/// <remarks>
/// <c>ChartsheetPageFixtureTests</c> holds the page's geometry over a fake painter, and
/// <c>ChartsheetChartFixtureTests</c> the chart a product conversion draws on it. What neither can
/// reach is which sheets a <em>run</em> printed and how many documents it wrote, and every row here is
/// one of those claims, read back off the report the verb wrote.
/// </remarks>
public sealed class ChartsheetPageCliTests
{
    /// <summary>
    /// FS-10 §4 row 1: written, with warnings. The package carries no theme, so the chart's text asks
    /// for Excel's own Aptos Narrow, and Carlito stands in for it (W5001).
    /// </summary>
    private const int Warnings = 1;

    /// <summary>
    /// FS-10 §4 row 2 — the diagnose's exit: a diagnose runs no LAYOUT, so it offers the chart part to
    /// no renderer and FS-05 §12 reports every construct of it <c>unsupported</c> (W4021).
    /// </summary>
    private const int UnsupportedContent = 2;

    /// <summary>FS-10 §4 row 3: invalid usage, no document written.</summary>
    private const int InvalidUsage = 3;

    private const string Prefix = "rendlio-chartsheet-";

    private const string Fixture = "LAY/chartsheet-page";

    /// <summary>The chartsheet's printable body: Letter landscape under its stated margins.</summary>
    private static readonly (double X, double Y, double W, double H) Body = (36.0, 54.0, 720.0, 504.0);

    [Fact]
    public void The_default_run_prints_the_chartsheet_page_after_the_data_sheet_with_the_chart_at_its_anchor_size()
    {
        // FS-03 §4.3: the default selection is every visible worksheet and chartsheet in workbook
        // order, and the chartsheet's page is its own — landscape Letter — with the frame drawn at the
        // body's corner plus xdr:pos (36, 18) pt, at xdr:ext's 576 × 432 pt, nothing fitted.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(Input, output, CliGrammar.EmitIrOption, output.IrPath);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();

        JsonNode report = Report(output.ReportPath);
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(2);
        Rows(report).ShouldBe([("Data", true, 1), ("Chart", true, 1)]);

        JsonArray pages = Ir(output.IrPath)["pages"]!.AsArray();
        pages.Count.ShouldBe(2);

        JsonNode page = pages[1]!;
        page["widthPt"]!.GetValue<double>().ShouldBe(792.0);
        page["heightPt"]!.GetValue<double>().ShouldBe(612.0);

        // §12 for a chartsheet: the background, on it the header and the footer, the body clip, then layer
        // 7's own wrapper — whose clip is the body too, a chartsheet's page showing no region of a sheet.
        JsonArray ops = page["ops"]!.AsArray();
        Kinds(ops).Take(7).ShouldBe(["fillRect", "text", "text", "save", "clipRect", "save", "clipRect"]);
        Rect(ops[4]!).ShouldBe(Body);
        Rect(ops[6]!).ShouldBe(Body);

        // The first op the chart painter emits is the chart area's own fill (FS-05 §4 step 1), and it
        // covers the frame §4.3 places: (36 + 36, 54 + 18) to (72 + 576, 72 + 432).
        JsonNode area = ops[7]!;
        area["op"]!.GetValue<string>().ShouldBe("fillPath");
        (double X, double Y)[] outline = Points(area);
        (outline.Min(static at => at.X), outline.Min(static at => at.Y), outline.Max(static at => at.X), outline.Max(static at => at.Y))
            .ShouldBe((72.0, 72.0, 648.0, 504.0));
    }

    [Fact]
    public void Naming_the_chartsheet_prints_its_page_alone()
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(Input, output, CliGrammar.SheetsOption, "Chart");

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();

        JsonNode report = Report(output.ReportPath);
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(1);
        Rows(report).ShouldBe([("Data", false, 0), ("Chart", true, 1)]);
    }

    [Fact]
    public void A_range_on_the_chartsheet_is_refused_because_it_has_no_cells()
    {
        // FS-10 §2: a range is a rectangle of cells, so one that names a chartsheet can only be a
        // mistake. Printing the whole page instead would tell nobody.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(Input, output, CliGrammar.RangeOption, "Chart!A1:B2");

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("'Chart' (from --range 'Chart!A1:B2') is a chart sheet: it has no cells");
        File.Exists(output.Path).ShouldBeFalse();
    }

    [Fact]
    public void Pointing_active_sheet_at_the_chartsheet_prints_its_page_alone()
    {
        // FS-10 §2: --active-sheet selects the sheet @activeTab names, a chartsheet as any other. The
        // committed fixture states no bookViews (so its @activeTab is 0, the data sheet); these are
        // its bytes with one workbookView naming the chartsheet.
        using var workbook = new ScratchWorkbook(WithActiveTab(File.ReadAllBytes(Input), activeTab: 1));
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(workbook.Path, output, CliGrammar.ActiveSheetOption);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();

        JsonNode report = Report(output.ReportPath);
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(1);
        Rows(report).ShouldBe([("Data", false, 0), ("Chart", true, 1)]);
    }

    [Fact]
    public void Split_sheets_writes_the_chartsheet_a_document_of_its_own()
    {
        // FS-10 §2's {stem}-{NN}-{sheet}, the index the workbook's: the chartsheet is index 1.
        using var directory = new PageDirectory(Prefix);
        using var report = new ReportFile(Prefix);
        var run = CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            Input,
            CliGrammar.ShortOutputOption,
            directory.Path,
            CliGrammar.SplitSheetsOption,
            CliGrammar.ReportOption,
            report.Path,
        ]);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        directory.Names().ShouldBe(["input-00-Data.pdf", "input-01-Chart.pdf"]);

        JsonNode json = report.Read();
        json["pages"]!["count"]!.GetValue<int>().ShouldBe(2);
        json["sheets"]!.AsArray()
            .Select(static sheet => sheet!["output"]!.GetValue<string>())
            .ShouldBe(["input-00-Data.pdf", "input-01-Chart.pdf"]);
    }

    [Fact]
    public void A_diagnose_reads_the_chartsheet_printed_and_reaches_the_chart_behind_its_drawing()
    {
        // FS-09 §5 and OPEN-6 (a): a diagnose cuts no page, and reads a chartsheet whose drawing holds
        // a chart frame as printed — the same answer the conversion above gives. FS-03 §4.3's
        // F-LAY-chartsheet `rendered` is a diagnose's to publish (FS-09 §3 keeps `rendered` out of a
        // conversion's report). And the chart's own ids are there at all only because FS-01 §2.1's
        // chartsheet relationship row walks the chartsheet's .rels to its drawing and the chart behind
        // it: without the row a chart hung off a chartsheet reached no front, on either verb.
        using var report = new ReportFile(Prefix);
        var run = CliRun.Of(["sheets", CliGrammar.Diagnose, Input, CliGrammar.ReportOption, report.Path]);

        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);

        JsonNode json = report.Read();
        Rows(json).Select(static row => (row.Name, row.Printed)).ShouldBe([("Data", true), ("Chart", true)]);

        JsonNode chartsheet = Feature(json, "F-LAY-chartsheet");
        chartsheet["status"]!.GetValue<string>().ShouldBe("rendered");
        chartsheet["locations"]!.AsArray().Single()!["sheet"]!.GetValue<string>().ShouldBe("Chart");

        Feature(json, "F-CHT-column-clustered")["status"]!.GetValue<string>().ShouldBe("unsupported");
        json["warnings"]!.AsArray()
            .Select(static warning => warning!["code"]!.GetValue<string>())
            .ShouldContain("W4021");
    }

    [Fact]
    public void A_chart_of_a_kind_that_is_not_drawn_keeps_its_page_and_is_named()
    {
        // FS-03 §4.3: the page prints all the same, with its header and footer and an empty frame, and FS-05
        // §12 says which chart is missing from it. A surface chart is of a kind that is not drawn yet.
        using var workbook = new ScratchWorkbook(
            Edited(File.ReadAllBytes(Input), "xl/charts/chart1.xml", "c:barChart", "c:surfaceChart"));
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(workbook.Path, output, CliGrammar.EmitIrOption, output.IrPath);

        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);
        output.ShouldBeADocument();

        JsonNode report = Report(output.ReportPath);
        Rows(report).ShouldBe([("Data", true, 1), ("Chart", true, 1)]);
        Feature(report, "F-CHT-other")["status"]!.GetValue<string>().ShouldBe("unsupported");
        report["warnings"]!.AsArray()
            .Single(static warning => warning!["code"]!.GetValue<string>() == "W4021")!["message"]!.GetValue<string>()
            .ShouldContain("surfaceChart");

        JsonNode page = Ir(output.IrPath)["pages"]!.AsArray()[1]!;
        page["widthPt"]!.GetValue<double>().ShouldBe(792.0);
        JsonArray ops = page["ops"]!.AsArray();
        Kinds(ops).ShouldNotContain("fillPath");
        ops.Where(static op => op!["op"]!.GetValue<string>() == "text")
            .Select(static op => op!["unicode"]!.GetValue<string>())
            .ShouldBe(["Chart", "Page 2 of 2"]);
    }

    [Fact]
    public void An_object_beside_the_chart_is_named_once_and_alike_by_both_verbs()
    {
        // FS-03 §4.3 grades every frame of a chartsheet's drawing, so what grades a worksheet's frames says
        // nothing of these: no F-LAY-shape and no F-LAY-smartart beside the F-LAY-chartsheet.
        using var workbook = new ScratchWorkbook(Edited(
            File.ReadAllBytes(Input),
            "xl/drawings/drawing2.xml",
            "</xdr:wsDr>",
            Shape("Seen", string.Empty) + Shape("Unseen", " hidden=\"1\"") + Diagram("Diagram") + "</xdr:wsDr>"));

        using var output = new DocumentOutput(Prefix);
        Convert(workbook.Path, output).ExitCode.ShouldBe(UnsupportedContent);

        using var diagnosed = new ReportFile(Prefix);
        CliRun.Of(["sheets", CliGrammar.Diagnose, workbook.Path, CliGrammar.ReportOption, diagnosed.Path])
            .ExitCode.ShouldBe(UnsupportedContent);

        foreach (JsonNode report in new[] { Report(output.ReportPath), diagnosed.Read() })
        {
            JsonNode[] features = [.. report["features"]!.AsArray().Select(static entry => entry!)];
            features.Select(static entry => entry["id"]!.GetValue<string>())
                .Where(static id => id is "F-LAY-shape" or "F-LAY-smartart")
                .ShouldBeEmpty();
            features
                .Where(static entry => entry["id"]!.GetValue<string>() == "F-LAY-chartsheet"
                    && entry["status"]!.GetValue<string>() != "rendered")
                .SelectMany(static entry => entry["locations"]!.AsArray(), static (entry, at) => (
                    Status: entry["status"]!.GetValue<string>(),
                    Object: at!["objectId"]!.GetValue<string>()))
                .ShouldBe([("unsupported", "Seen"), ("unsupported", "Diagram"), ("skipped", "Unseen")], ignoreOrder: true);
        }
    }

    [Fact]
    public void A_workbook_of_nothing_but_a_chartsheet_is_a_document_of_one_page()
    {
        // No worksheet at all: there is a page, so FS-10 §2's "no sheet has printable content" is not said.
        using var workbook = new ScratchWorkbook(Edited(
            File.ReadAllBytes(Input),
            "xl/workbook.xml",
            "<sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/>",
            string.Empty));
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(workbook.Path, output);

        run.ExitCode.ShouldBe(Warnings, run.Diagnostics);
        output.ShouldBeADocument();
        Rows(Report(output.ReportPath)).ShouldBe([("Chart", true, 1)]);
    }

    [Fact]
    public void Two_runs_over_the_chartsheet_write_the_same_bytes()
    {
        using var first = new DocumentOutput(Prefix);
        using var second = new DocumentOutput(Prefix);
        Convert(Input, first, CliGrammar.DeterministicOption).ExitCode.ShouldBe(Warnings);
        Convert(Input, second, CliGrammar.DeterministicOption).ExitCode.ShouldBe(Warnings);

        File.ReadAllBytes(second.Path).ShouldBe(File.ReadAllBytes(first.Path));
    }

    /// <summary>A rectangle of 200 by 100 points in the drawing's own space.</summary>
    private static string Shape(string name, string more) =>
        $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="2540000" cy="1270000"/><xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="9" name="{name}"{more}/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="2540000" cy="1270000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:sp><xdr:clientData/></xdr:absoluteAnchor>""";

    /// <summary>A SmartArt frame of 200 by 100 points, without the parts it names.</summary>
    private static string Diagram(string name) =>
        $"""<xdr:absoluteAnchor><xdr:pos x="0" y="0"/><xdr:ext cx="2540000" cy="1270000"/><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="10" name="{name}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/diagram"/></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:absoluteAnchor>""";

    private static string Input => SheetExportFixtureRegeneration.FixtureFile(Fixture, "input.xlsx");

    private static CliRun Convert(string input, DocumentOutput output, params string[] options) =>
        CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            input,
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            output.ReportPath,
            .. options,
        ]);

    private static JsonNode Report(string path) =>
        JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidOperationException("the report is not JSON.");

    private static JsonNode Ir(string path) =>
        JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidOperationException("the IR is not JSON.");

    /// <summary>Each <c>sheets[]</c> row's name, <c>printed</c> and <c>pages</c>, in the report's order.</summary>
    private static (string Name, bool Printed, int Pages)[] Rows(JsonNode report) =>
    [
        .. report["sheets"]!.AsArray().Select(static sheet => (
            sheet!["name"]!.GetValue<string>(),
            sheet["printed"]!.GetValue<bool>(),
            sheet["pages"]?.GetValue<int>() ?? 0)),
    ];

    private static JsonNode Feature(JsonNode report, string id) =>
        report["features"]!.AsArray()
            .Single(entry => string.Equals(entry!["id"]!.GetValue<string>(), id, StringComparison.Ordinal))!;

    private static IEnumerable<string> Kinds(JsonArray ops) =>
        ops.Select(static op => op!["op"]!.GetValue<string>());

    private static (double X, double Y, double W, double H) Rect(JsonNode op)
    {
        JsonNode rect = op["rect"]!;
        return (rect["x"]!.GetValue<double>(), rect["y"]!.GetValue<double>(), rect["w"]!.GetValue<double>(), rect["h"]!.GetValue<double>());
    }

    /// <summary>Every point a path op moves or draws to, in order.</summary>
    private static (double X, double Y)[] Points(JsonNode op) =>
    [
        .. op["path"]!.AsArray()
            .Where(static segment => segment!["cmd"]!.GetValue<string>() is "M" or "L")
            .Select(static segment => (
                segment!["args"]![0]!.GetValue<double>(),
                segment["args"]![1]!.GetValue<double>())),
    ];

    /// <summary>The package with one <c>bookViews/workbookView</c> stating <paramref name="activeTab"/>.</summary>
    /// <remarks>
    /// <c>CT_Workbook</c> puts <c>bookViews</c> before <c>sheets</c>, so it is spliced in there. Built
    /// here and never committed: the committed bytes are the ones desktop Excel was observed opening,
    /// and these are not.
    /// </remarks>
    private static byte[] WithActiveTab(byte[] package, int activeTab) => Edited(
        package,
        "xl/workbook.xml",
        "<sheets>",
        $"<bookViews><workbookView activeTab=\"{activeTab}\"/></bookViews><sheets>");

    /// <summary>The package with every <paramref name="old"/> of one part replaced; the part must hold one.</summary>
    private static byte[] Edited(byte[] package, string part, string old, string replacement)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        stream.Position = 0;

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(part)
                ?? throw new InvalidOperationException($"the fixture has no {part}");

            string text;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            string edited = text.Replace(old, replacement, StringComparison.Ordinal);
            edited.ShouldNotBe(text, $"the fixture's {part} has nothing to replace");

            entry.Delete();
            ZipArchiveEntry replaced = archive.CreateEntry(part);
            using var writer = new StreamWriter(replaced.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(edited);
        }

        return stream.ToArray();
    }

    /// <summary>A generated workbook on disk, under the OS temp directory, named like a fixture's.</summary>
    private sealed class ScratchWorkbook : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory(Prefix).FullName;

        internal ScratchWorkbook(byte[] bytes)
        {
            File.WriteAllBytes(Path, bytes);
        }

        internal string Path => System.IO.Path.Combine(_directory, "input.xlsx");

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
