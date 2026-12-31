using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §1.4: a part whose first element is not the one of such a part. Every reader lets go what it
/// does not know, so before this rule such a part gave nothing and the run was a success.
/// </summary>
public sealed class PartRootTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Strict = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string StrictDrawing = "http://purl.oclc.org/ooxml/drawingml/spreadsheetDrawing";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const string WorkbookPart = "xl/workbook.xml";
    private const string FirstSheet = "xl/worksheets/sheet1.xml";
    private const string SecondSheet = "xl/worksheets/sheet2.xml";
    private const string Styles = "xl/styles.xml";
    private const string Strings = "xl/sharedStrings.xml";
    private const string Theme = "xl/theme/theme1.xml";
    private const string DrawingPart = "xl/drawings/drawing1.xml";
    private const string Table = "xl/tables/table1.xml";
    private const string Pivot = "xl/pivotTables/pivotTable1.xml";

    [Fact]
    public void The_workbook_the_cases_are_cut_from_is_read_whole()
    {
        (WorkbookIntake? intake, CompatibilityReport report, ContainerGuardException? fault) = Read(Parts());

        fault.ShouldBeNull();
        report.Warnings.ShouldNotContain(static one => one.Code == ParseWarnings.MalformedOptionalPart);
        intake.ShouldNotBeNull();
        Sheet first = intake.Workbook.Sheets[0];
        first.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(2);
        first.Drawings.ShouldHaveSingleItem();
        first.Tables.ShouldHaveSingleItem();
        first.PivotTables.ShouldHaveSingleItem();
        intake.Workbook.Sheets[1].Rows.ShouldHaveSingleItem();
        intake.Theme.ShouldNotBeNull();
    }

    /// <summary>Excel refuses the first four of these and drops every format of the last two.</summary>
    [Theory]
    [InlineData(WorkbookPart, "urn:other", "workbook")]
    [InlineData(WorkbookPart, Main, "book")]
    [InlineData(Strings, "urn:other", "sst")]
    [InlineData(Strings, Main, "strings")]
    [InlineData(Styles, "urn:other", "styleSheet")]
    [InlineData(Styles, Main, "styles")]
    public void A_part_the_workbook_cannot_do_without_is_refused(string part, string root, string name)
    {
        (_, CompatibilityReport report, ContainerGuardException? fault) = Read(Rooted(part, root, name));

        fault.ShouldNotBeNull().Fault.Code.ShouldBe(ParseWarnings.RequiredPartMissing);
        fault.Message.ShouldContain(part);
        fault.Message.ShouldContain("its first element is not the ");
        report.Result.ExitCode.ShouldBe(3);
    }

    /// <summary>Excel reads these: the strict name of a root is the name of such a part (§2.3).</summary>
    [Theory]
    [InlineData(FirstSheet, Strict, "worksheet")]
    [InlineData(Styles, Strict, "styleSheet")]
    [InlineData(Strings, Strict, "sst")]
    [InlineData(DrawingPart, StrictDrawing, "wsDr")]
    public void One_part_in_the_strict_format_is_read_like_the_others(string part, string root, string name)
    {
        (WorkbookIntake? intake, CompatibilityReport report, ContainerGuardException? fault) = Read(Rooted(part, root, name));

        fault.ShouldBeNull();
        report.Warnings.ShouldNotContain(static one => one.Code == ParseWarnings.MalformedOptionalPart);
        Sheet first = intake.ShouldNotBeNull().Workbook.Sheets[0];
        first.Rows.ShouldHaveSingleItem().Cells.Count.ShouldBe(2);
        first.Drawings.ShouldHaveSingleItem();
        report.Features.ShouldNotContain(static one =>
            one.Id == Features.F_PARSE_Worksheet && one.Status == FeatureStatus.Unsupported);
    }

    /// <summary>Excel opens the workbook, shows this sheet empty and prints the other.</summary>
    [Theory]
    [InlineData("urn:other", "worksheet")]
    [InlineData(Main, "chartsheet")]
    [InlineData(Main, "styleSheet")]
    public void A_sheet_whose_part_is_no_worksheet_is_empty_and_said_so(string root, string name)
    {
        (WorkbookIntake? intake, CompatibilityReport report, ContainerGuardException? fault) =
            Read(Rooted(FirstSheet, root, name));

        fault.ShouldBeNull();
        intake.ShouldNotBeNull().Workbook.Sheets[0].Rows.ShouldBeEmpty();
        intake.Workbook.Sheets[1].Rows.ShouldHaveSingleItem();

        FeatureEntry entry = report.Features
            .Where(static one => one.Id == Features.F_PARSE_Worksheet && one.Status == FeatureStatus.Unsupported)
            .ShouldHaveSingleItem();
        entry.Locations.ShouldHaveSingleItem().Sheet.ShouldBe("One");
        entry.Detail.ShouldNotBeNull().ShouldContain("not a worksheet");
        report.Result.ExitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData(Theme, "theme")]
    [InlineData(DrawingPart, "wsDr")]
    [InlineData(Table, "table")]
    [InlineData(Pivot, "pivotTableDefinition")]
    public void A_part_the_workbook_can_do_without_is_skipped_and_named(string part, string name)
    {
        (WorkbookIntake? intake, CompatibilityReport report, ContainerGuardException? fault) =
            Read(Rooted(part, "urn:other", name));

        fault.ShouldBeNull();
        intake.ShouldNotBeNull().Workbook.Sheets[0].Rows.ShouldHaveSingleItem();
        report.Warnings.Where(static one => one.Code == ParseWarnings.MalformedOptionalPart)
            .ShouldHaveSingleItem()
            .Message.ShouldBe($"Optional part {part} cannot be read; part skipped.");
        report.Result.ExitCode.ShouldBeGreaterThan(0);
    }

    /// <summary>Excel refuses all three.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("<sheets/>")]
    [InlineData("<sheets><sheet sheetId=\"1\" r:id=\"rId1\"/></sheets>")]
    public void A_workbook_that_names_no_sheet_is_refused(string sheets)
    {
        Dictionary<string, string> parts = Parts();
        parts[WorkbookPart] = $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relationships}\">{sheets}</workbook>";

        (_, CompatibilityReport report, ContainerGuardException? fault) = Read(parts);

        fault.ShouldNotBeNull().Fault.Code.ShouldBe(ParseWarnings.RequiredPartMissing);
        fault.Message.ShouldContain("it names no sheet");
        report.Result.ExitCode.ShouldBe(3);
    }

    /// <summary>The workbook with another first element in one part, and its content as it was.</summary>
    private static Dictionary<string, string> Rooted(string part, string root, string name)
    {
        Dictionary<string, string> parts = Parts();
        string whole = parts[part];
        string stated = whole[1..whole.IndexOf(' ', StringComparison.Ordinal)];
        int colon = stated.IndexOf(':', StringComparison.Ordinal);
        string prefix = stated[..(colon + 1)];
        string bound = colon < 0 ? "xmlns=\"" : $"xmlns:{stated[..colon]}=\"";
        int from = whole.IndexOf(bound, StringComparison.Ordinal) + bound.Length;
        int to = whole.IndexOf('"', from);
        parts[part] = (whole[..from] + root + whole[to..])
            .Replace($"<{stated} ", $"<{prefix}{name} ", StringComparison.Ordinal)
            .Replace($"</{stated}>", $"</{prefix}{name}>", StringComparison.Ordinal);
        parts[part].ShouldNotBe(whole);
        return parts;
    }

    private static Dictionary<string, string> Parts() => new(StringComparer.Ordinal)
    {
        ["[Content_Types].xml"] = TestPackage.ContentTypes(
            ("/" + WorkbookPart, TestPackage.WorkbookType),
            ("/" + FirstSheet, TestPackage.WorksheetType),
            ("/" + SecondSheet, TestPackage.WorksheetType)),
        ["_rels/.rels"] = TestPackage.Rels(Rel.Office("rId1", "officeDocument", WorkbookPart)),
        [WorkbookPart] =
            $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relationships}\"><sheets>"
            + "<sheet name=\"One\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"Two\" sheetId=\"2\" r:id=\"rId2\"/>"
            + "</sheets></workbook>",
        ["xl/_rels/workbook.xml.rels"] = TestPackage.Rels(
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"),
            Rel.Office("rId3", "styles", "styles.xml"),
            Rel.Office("rId4", "sharedStrings", "sharedStrings.xml"),
            Rel.Office("rId5", "theme", "theme/theme1.xml")),
        [FirstSheet] =
            $"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Relationships}\"><sheetData><row r=\"1\"><c r=\"A1\"><v>7</v></c>"
            + "<c r=\"B1\" t=\"s\"><v>0</v></c></row></sheetData><drawing r:id=\"rId1\"/>"
            + "<tableParts count=\"1\"><tablePart r:id=\"rId2\"/></tableParts></worksheet>",
        ["xl/worksheets/_rels/sheet1.xml.rels"] = TestPackage.Rels(
            Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
            Rel.Office("rId2", "table", "../tables/table1.xml"),
            Rel.Office("rId3", "pivotTable", "../pivotTables/pivotTable1.xml")),
        [SecondSheet] =
            $"<worksheet xmlns=\"{Main}\"><sheetData><row r=\"1\"><c r=\"A1\"><v>22</v></c></row></sheetData></worksheet>",
        [Styles] =
            $"<styleSheet xmlns=\"{Main}\"><fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<cellXfs count=\"1\"><xf fontId=\"0\"/></cellXfs></styleSheet>",
        [Strings] = $"<sst xmlns=\"{Main}\"><si><t>Words</t></si></sst>",
        [Theme] =
            $"<a:theme xmlns:a=\"{DrawingMl}\"><a:themeElements><a:clrScheme name=\"x\"><a:dk1><a:srgbClr val=\"112233\"/></a:dk1>"
            + "</a:clrScheme></a:themeElements></a:theme>",
        [DrawingPart] =
            $"<xdr:wsDr xmlns:xdr=\"{Drawing}\"><xdr:absoluteAnchor><xdr:pos x=\"0\" y=\"0\"/><xdr:ext cx=\"9\" cy=\"9\"/>"
            + "<xdr:contentPart/><xdr:clientData/></xdr:absoluteAnchor></xdr:wsDr>",
        [Table] =
            $"<table xmlns=\"{Main}\" id=\"1\" name=\"T\" displayName=\"T\" ref=\"A1:B1\" headerRowCount=\"0\"><tableColumns count=\"0\"/></table>",
        [Pivot] =
            $"<pivotTableDefinition xmlns=\"{Main}\" name=\"P\"><location ref=\"A1:B1\"/></pivotTableDefinition>",
    };

    private static (WorkbookIntake? Intake, CompatibilityReport Report, ContainerGuardException? Fault) Read(
        Dictionary<string, string> parts)
    {
        byte[] container = TestPackage.Of([.. parts.Select(static part => (part.Key, part.Value))]);
        var builder = new ReportBuilder(GuardedRun.Messages);
        WorkbookIntake? intake = null;
        ContainerGuardException? fault = null;

        using ResourceGovernor governor = GuardedRun.Governor();
        using var stream = new MemoryStream(container, writable: false);
        try
        {
            using var package = GuardedPackage.Open(stream, governor);
            intake = WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, builder), governor, builder);
        }
        catch (ContainerGuardException exception)
        {
            fault = exception;
            fault.Fault.Report(builder);
        }

        return (
            intake,
            builder.Build(GuardedRun.Envelope(container, fault?.Fault.Terminal ?? TerminalCondition.None)),
            fault);
    }
}
