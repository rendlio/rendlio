using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The newer errors (FS-01 §4.3) and the years, months and numerals of other calendars (FS-02 §10.7, §4) on the
/// page a user gets. What each cell reads as is the subject of the parser's and the number formats' own tests.
/// </summary>
public sealed class ErrorsAndCalendarsConversionTests
{
    private const string Errors = "PARSE/rich-value-errors";
    private const string Calendars = "NUM/calendars";

    /// <summary>The cell of <c>kinds.xlsx</c> whose rich value is a linked record: the saved value prints.</summary>
    private const string Record = "B51";

    [Theory]
    [InlineData("input.xlsx", null)]
    [InlineData("kinds.xlsx", Record)]
    public void Each_error_is_on_the_page_and_only_what_is_no_error_is_reported(string workbook, string? record)
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(Errors), workbook));

        using var excel = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Fixture(Errors), "excel.json")));
        Texts(run).Where(static text => text.StartsWith('#')).ShouldBe(excel.RootElement.GetProperty(workbook).EnumerateObject()
            .Select(shown => shown.Name == record ? "#VALUE!" : shown.Value.GetString().ShouldNotBeNull())
            .Where(static text => text.StartsWith('#')));
        run.Report.Features.Where(static entry => entry.Id == Features.F_PARSE_RichValues)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => location.Ref)
            .ShouldBe(record is null ? [] : [record]);
    }

    /// <summary>
    /// The page's own setting for errors holds for the newer ones too, also in the cells that are saved as a number,
    /// a text, <c>TRUE</c> or nothing.
    /// </summary>
    /// <param name="setting">The value of <c>pageSetup/@errors</c>.</param>
    /// <param name="printed">What stands on the page for each of the errors, or null for nothing.</param>
    [Theory]
    [InlineData("dash", "--")]
    [InlineData("NA", "#N/A")]
    [InlineData("blank", null)]
    public void The_errors_print_as_the_sheet_asks(string setting, string? printed)
    {
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("errors.xlsx");
        File.Copy(Path.Combine(RepoPaths.Fixture(Errors), "kinds.xlsx"), path);
        AddToSheet(path, $"<pageSetup errors=\"{setting}\"/>");

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);

        string[] texts = [.. Texts(run)];
        string[] labels = [.. texts.Where(text => text != printed)];
        labels.ShouldAllBe(static text => char.IsAsciiLetterUpper(text[0]));
        labels.Length.ShouldBe(51);
        texts.Length.ShouldBe(printed is null ? 51 : 102);
    }

    [Fact]
    public void Each_date_and_numeral_is_on_the_page_as_Excel_prints_it()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: InputPath(Calendars));

        using var stored = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Fixture(Calendars), "expected-strings.json")));
        string[] excel =
        [
            .. stored.RootElement.GetProperty("cases").EnumerateArray().Select(static cell => string.Concat(
                cell.GetProperty("expect").GetProperty("segments").EnumerateArray()
                    .Select(static part => part.TryGetProperty("text", out JsonElement text) ? text.GetString() : "#"))),
        ];
        string[] rows =
        [
            .. Ir(run).Pages.SelectMany(static page => page.Ops.OfType<IrTextOp>()
                .GroupBy(static op => op.YBaselinePt)
                .OrderBy(static row => row.Key)
                .Select(static row => string.Concat(row.OrderBy(static op => op.XPt).Select(static op => op.Unicode)))),
        ];

        // A day the calendar does not have fills its cell, however many signs that takes.
        rows.Select(static row => row.Trim('#').Length == 0 ? "#" : row).ShouldBe(excel);
    }

    /// <summary>The calendar and the digits are the workbook's, and never those of the computer that converts it.</summary>
    /// <param name="culture">A culture whose own calendar is not ours.</param>
    [Theory]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    [InlineData("fa-IR")]
    public void The_document_is_the_same_on_a_computer_with_another_calendar(string culture)
    {
        using ConversionRunResult expected = ConversionRun.Run(path: InputPath(Calendars));
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            // Which calendar comes first is the language data's word, and ICU 76 and later put ours first for Saudi
            // Arabia: the computer of this test asks for the other one by itself, as a user does in the settings.
            var computer = new CultureInfo(culture);
            computer.DateTimeFormat.Calendar = computer.OptionalCalendars.First(static calendar => calendar is not GregorianCalendar);
            CultureInfo.CurrentCulture = computer;
            using ConversionRunResult actual = ConversionRun.Run(path: InputPath(Calendars));
            actual.Pdf.ShouldBe(expected.Pdf);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Writes an element behind everything else the workbook's one sheet holds.</summary>
    private static void AddToSheet(string path, string element)
    {
        const string Sheet = "xl/worksheets/sheet1.xml";
        const string End = "</worksheet>";
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        ZipArchiveEntry entry = package.GetEntry(Sheet).ShouldNotBeNull();
        string text;
        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
        {
            text = reader.ReadToEnd();
        }

        text.ShouldEndWith(End);
        text.ShouldNotContain("<pageSetup");
        entry.Delete();
        using var writer = new StreamWriter(package.CreateEntry(Sheet).Open(), new UTF8Encoding(false));
        writer.Write(text[..^End.Length] + element + End);
    }

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static DocumentIr Ir(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

    private static IEnumerable<string> Texts(ConversionRunResult run) =>
        Ir(run).Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Select(static text => text.Unicode);
}
