using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.3's rich values: the errors a cell's own value cannot name, over
/// <c>spec/fixtures/PARSE/rich-value-errors</c>, where <c>excel.json</c> holds what Excel shows.
/// </summary>
public sealed class RichValuesTests
{
    private const string Fixture = "PARSE/rich-value-errors";
    private const string Values = "xl/richData/rdrichvalue.xml";
    private const string Structures = "xl/richData/rdrichvaluestructure.xml";
    private const string Metadata = "xl/metadata.xml";
    private const string Sheet = "xl/worksheets/sheet1.xml";

    /// <summary>The one cell of <c>kinds.xlsx</c> whose rich value is no error.</summary>
    private const string Record = "B51";

    [Theory]
    [InlineData("input.xlsx")]
    [InlineData("kinds.xlsx")]
    public void Each_cell_holds_the_error_Excel_shows(string workbook)
    {
        Dictionary<string, CellValue> cells = Read(File.ReadAllBytes(PathOf(workbook))).Cells;

        using var excel = JsonDocument.Parse(File.ReadAllText(PathOf("excel.json")));
        int errors = 0;
        foreach (JsonProperty shown in excel.RootElement.GetProperty(workbook).EnumerateObject())
        {
            string text = shown.Value.GetString().ShouldNotBeNull();
            if (text.StartsWith('#'))
            {
                errors++;
                cells[shown.Name].ShouldBe(
                    Errors.Of(text) is CellError known
                        ? new CellValue.Error(known)
                        : new CellValue.Error(CellError.Unknown, text),
                    shown.Name);
            }
        }

        errors.ShouldBeGreaterThan(5);
    }

    [Fact]
    public void A_formula_whose_error_stands_in_the_rich_value_has_a_result()
    {
        // The cell has its formula and no `v`; a formula without a result would be reported.
        Reading read = Read(Changed(
            Sheet,
            "<c r=\"B43\" vm=\"43\"></c>",
            "<c r=\"B43\" vm=\"43\"><f>_xlfn.SEQUENCE(3)</f></c>"));

        Cell cell = read.Sheet.Rows.SelectMany(static row => row.Cells).Single(static cell => A1Text.Cell(cell.Ref) == "B43");
        cell.Value.ShouldBe(new CellValue.Error(CellError.Calc));
        cell.Formula.ShouldBe(new CellFormula(FormulaKind.Normal, HasCachedValue: true, null));
    }

    [Fact]
    public void A_rich_value_that_is_no_error_leaves_the_saved_value_and_is_reported()
    {
        Reading read = Read(File.ReadAllBytes(PathOf("kinds.xlsx")));

        read.Cells[Record].ShouldBe(new CellValue.Error(CellError.Value));
        FeatureEntry entry = read.Report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PARSE_RichValues);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe(Record);
        entry.Detail.ShouldBe(TypedCellValueReader.RichValueDetail);
        read.Report.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<rv s=\"1\"><v>8</v><v></v></rv>", CellError.Value)]
    [InlineData("<rv s=\"1\"><v>8</v><v>12</v></rv>", CellError.Field)]
    public void What_is_no_number_is_the_error_of_no_name(string changed, CellError expected)
    {
        Reading read = Read(Changed(Values, "<rv s=\"1\"><v>8</v><v>8</v></rv>", changed));

        read.Cells["B40"].ShouldBe(new CellValue.Error(expected), "the cell is saved as the number 5");
    }

    /// <summary>The sub type makes <c>#PYTHON!</c> of 18 from 1 to 5, wherever the structure has its key.</summary>
    [Theory]
    [InlineData("<v>18</v><v>2</v>", true)]
    [InlineData("<v>18</v><v>4</v>", true)]
    [InlineData("<v>18</v><v>x</v>", false)]
    [InlineData("<v>18</v>", false)]
    [InlineData("<v>11</v><v>3</v>", false)]
    public void Only_a_sub_type_that_names_it_makes_a_Python_error(string fields, bool python)
    {
        Reading read = Read(Changed(Values, "<rv s=\"3\"><v>18</v><v>3</v></rv>", "<rv s=\"3\">" + fields + "</rv>"));

        read.Cells["B49"].ShouldBe(python
            ? new CellValue.Error(CellError.Python)
            : new CellValue.Error(CellError.Unknown, "#UNKNOWN!"));
    }

    [Fact]
    public void An_error_without_its_number_leaves_the_saved_value()
    {
        Reading read = Read(Changed(Values, "<rv s=\"1\"><v>8</v><v>8</v></rv>", "<rv s=\"1\"><v>8</v></rv>"));

        read.Cells["B40"].ShouldBe(new CellValue.Number(5));
    }

    /// <summary>
    /// A file can say anything on the way from a cell to its error. Whatever leads nowhere leaves every
    /// cell as it was saved, and nothing here ends the run.
    /// </summary>
    [Theory]
    [InlineData(Metadata, "<rc t=\"2\" v=\"0\"/>", "<rc t=\"1\" v=\"0\"/>", "#VALUE!")]
    [InlineData(Metadata, "<rc t=\"2\" v=\"0\"/>", "<rc t=\"2\" v=\"-1\"/>", "#VALUE!")]
    [InlineData(Metadata, "<rc t=\"2\" v=\"0\"/>", "<rc t=\"2\" v=\"99999999999999999999\"/>", "#VALUE!")]
    [InlineData(Metadata, "<rc t=\"2\" v=\"0\"/>", "", "#VALUE!")]
    [InlineData(Metadata, "<xlrd:rvb i=\"0\"/>", "", "#VALUE!")]
    [InlineData(Metadata, "<xlrd:rvb i=\"0\"/>", "<xlrd:rvb i=\"2147483647\"/>", "#VALUE!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv s=\"9\"><v>8</v></rv>", "#VALUE!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv><v>8</v></rv>", "#VALUE!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv s=\"0\"><v>8</v></rv>", "#SPILL!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv s=\"0\"><v><v>8</v></v></rv>", "#SPILL!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv s=\"0\"/>", "#VALUE!")]
    [InlineData(Values, "<rv s=\"2\"><v>A name</v></rv>", "<rv s=\"1\"><v>8</v><v>1e3</v></rv>", "#VALUE!")]
    [InlineData(Sheet, "vm=\"50\"", "vm=\"0\"", "#VALUE!")]
    [InlineData(Sheet, "vm=\"50\"", "vm=\"51\"", "#VALUE!")]
    [InlineData(Sheet, "vm=\"50\"", "vm=\"-2147483648\"", "#VALUE!")]
    [InlineData(Sheet, "vm=\"50\"", "vm=\"\"", "#VALUE!")]
    public void A_step_that_leads_nowhere_leaves_the_saved_value(string part, string old, string changed, string expected)
    {
        Reading read = Read(Changed(part, old, changed));

        read.Cells[Record].ShouldBe(new CellValue.Error(Errors.Of(expected).ShouldNotBeNull()));
        read.Cells["B8"].ShouldBe(new CellValue.Error(CellError.Spill), "the other cells read as before");
        read.Report.Features.ShouldBeEmpty();
        read.Report.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Metadata)]
    [InlineData(Values)]
    [InlineData(Structures)]
    public void A_broken_part_costs_the_rich_values_alone_and_is_named(string part)
    {
        Reading read = Read(Changed(part, "xmlns=", "xmlns:=\"\" xmlns="));

        read.Cells["B8"].ShouldBe(new CellValue.Error(CellError.Value));
        ReportWarning warning = read.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.MalformedOptionalPart);
        warning.Message.ShouldContain(part);
    }

    [Theory]
    [InlineData("<Relationship Id=\"rId3\"", "sheetMetadata")]
    [InlineData("<Relationship Id=\"rId4\"", "rdRichValue")]
    [InlineData("<Relationship Id=\"rId5\"", "rdRichValueStructure")]
    public void A_missing_part_leaves_the_saved_values(string relationship, string suffix)
    {
        string text = Text("xl/_rels/workbook.xml.rels");
        int start = text.IndexOf(relationship, StringComparison.Ordinal);
        string element = text[start..(text.IndexOf("/>", start, StringComparison.Ordinal) + 2)];
        element.ShouldContain("/" + suffix + "\"");

        Reading read = Read(Changed("xl/_rels/workbook.xml.rels", element, string.Empty));

        read.Cells["B8"].ShouldBe(new CellValue.Error(CellError.Value));
        read.Report.Warnings.ShouldBeEmpty();
    }

    private static string PathOf(string file) => Path.Combine(RepoPaths.Fixture(Fixture), file);

    /// <summary><c>kinds.xlsx</c> with one place of one part changed.</summary>
    private static byte[] Changed(string part, string old, string changed)
    {
        using ZipArchive source = ZipFile.OpenRead(PathOf("kinds.xlsx"));
        var parts = new List<(string Name, string Content)>();
        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            string text = reader.ReadToEnd();
            if (entry.FullName == part)
            {
                int place = text.LastIndexOf(old, StringComparison.Ordinal);
                place.ShouldBeGreaterThan(0, $"{part} has no '{old}'");
                text = text[..place] + changed + text[(place + old.Length)..];
            }

            parts.Add((entry.FullName, text));
        }

        return TestPackage.Of([.. parts]);
    }

    private static string Text(string part)
    {
        using ZipArchive source = ZipFile.OpenRead(PathOf("kinds.xlsx"));
        using var reader = new StreamReader(source.GetEntry(part).ShouldNotBeNull().Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Reading Read(byte[] container)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(container), governor);
        var report = new ReportBuilder(IntakeMessages.Messages);
        WorkbookIntake intake = WorkbookIntakeReader.Read(package, OpcPartGraph.Build(package, governor, report), governor, report);
        return new Reading(intake.Workbook.Sheets.ShouldHaveSingleItem(), report.Build(GuardedRun.Envelope(container, TerminalCondition.None)));
    }

    /// <summary>The one sheet of a workbook, and what the report says of it in a conversion.</summary>
    private sealed record Reading(Sheet Sheet, CompatibilityReport Report)
    {
        internal Dictionary<string, CellValue> Cells { get; } = Sheet.Rows
            .SelectMany(static row => row.Cells)
            .ToDictionary(static cell => A1Text.Cell(cell.Ref), static cell => cell.Value);
    }
}
