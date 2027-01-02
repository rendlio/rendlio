using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.NumberFormats;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Excel's own "Long Date" and "Time" formats on a machine with a regional profile (FS-02 §15 rule 2),
/// through the whole conversion: a cell and a chart's axis print that machine's date.
/// </summary>
/// <remarks>
/// The formats and their patterns are <c>Rendlio.NumberFormats.Tests</c>' subject. What only a conversion
/// shows is that the profile reaches the two places that print a number.
/// </remarks>
public sealed class RegionalSystemFormatConversionTests
{
    /// <summary>A workbook with <c>[$-F800]</c> and <c>[$-F400]</c>, alone and beside a pattern of their own.</summary>
    private const string Cells = "NUM/locale-lcid";

    private const string Chart = "CHT/date-axis";

    /// <summary>The number format of the cells below the charts of that workbook, which their date axes follow.</summary>
    private const string AxisCode = @"yyyy\-mm\-dd";

    private static RegionalProfile Romanian { get; } = new(
        "ro-RO", "ro-RO", 1048, "dd.MM.yyyy", "dddd, d MMMM yyyy", "HH:mm", "HH:mm:ss", ".", ":", ";", ",", ".", "RON", 3, 8, "a.m.", "p.m.", 1);

    [Fact]
    public void A_cell_prints_the_long_date_and_the_time_of_the_stated_machine()
    {
        // The workbook states no column width, and a long date in a column of the default one is `#`.
        using var scratch = new OutputDirectory();
        string path = Rewritten(
            Cells,
            "xl/worksheets/sheet",
            "<sheetData>",
            "<cols><col min=\"1\" max=\"1\" width=\"40\" customWidth=\"1\"/></cols><sheetData>",
            scratch.PathTo("wide.xlsx"));

        using ConversionRunResult romanian = Convert(path, Romanian, "ro-RO");
        Texts(romanian).Count(static text => text == "duminică, 1 ianuarie 2023").ShouldBe(3);
        Texts(romanian).ShouldContain("18:00:00");
        Codes(romanian).ShouldNotContain(NumberFormatWarnings.SystemFormatExpanded);

        // The same workbook on no stated machine: the en-US date, and the report says that it is one.
        using ConversionRunResult pinned = Convert(path, profile: null, ConvertOptions.DefaultCulture);
        Texts(pinned).Count(static text => text == "Sunday, January 1, 2023").ShouldBe(3);
        Texts(pinned).ShouldContain("6:00:00 PM");
        Codes(pinned).ShouldContain(NumberFormatWarnings.SystemFormatExpanded);
    }

    [Fact]
    public void A_charts_axis_prints_the_long_date_of_the_stated_machine()
    {
        using var scratch = new OutputDirectory();

        // A label a year, so that one of so many letters fits level: a turned one is outlines, which hold no text.
        string yearly = Rewritten(
            Chart,
            "xl/charts/chart",
            "<c:baseTimeUnit val=\"days\"/>",
            "<c:baseTimeUnit val=\"days\"/><c:majorUnit val=\"1\"/><c:majorTimeUnit val=\"years\"/>",
            scratch.PathTo("yearly.xlsx"));
        string path = RewrittenFile(yearly, "xl/styles.xml", AxisCode, "[$-F800]", scratch.PathTo("axis.xlsx"));

        using ConversionRunResult stated = Convert(path, Romanian, "ro-RO");
        using ConversionRunResult pinned = Convert(path, profile: null, "ro-RO");

        // One culture, two machines: the day stands before the month on the first one only.
        string.Join(' ', Texts(stated)).ShouldContain(", 1 ianuarie ");
        string.Join(' ', Texts(pinned)).ShouldContain(", ianuarie 1, ");
        string.Join(' ', Texts(stated)).ShouldNotContain(", ianuarie 1, ");
    }

    private static ConversionRunResult Convert(string path, RegionalProfile? profile, string culture) =>
        new(ConversionRun.Options() with { RegionalProfile = profile, Culture = culture }, emitIr: true, path: path);

    private static IReadOnlyList<string> Texts(ConversionRunResult run) =>
    [
        .. IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages
            .SelectMany(static page => page.Ops)
            .OfType<IrTextOp>()
            .Select(static text => text.Unicode),
    ];

    private static IEnumerable<string> Codes(ConversionRunResult run) =>
        run.Report.Warnings.Select(static warning => warning.Code);

    /// <summary>A fixture's workbook with one text replaced in some of its parts.</summary>
    private static string Rewritten(string fixture, string parts, string from, string to, string path) =>
        RewrittenFile(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"), parts, from, to, path);

    /// <summary>The same for a workbook anywhere.</summary>
    private static string RewrittenFile(string workbook, string parts, string from, string to, string path)
    {
        using ZipArchive source = ZipFile.OpenRead(workbook);
        using FileStream file = File.Create(path);
        using var target = new ZipArchive(file, ZipArchiveMode.Create);
        int replaced = 0;
        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();
            if (!entry.FullName.StartsWith(parts, StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            using var text = new StreamReader(reading, Encoding.UTF8);
            string part = text.ReadToEnd();
            replaced += part.Contains(from, StringComparison.Ordinal) ? 1 : 0;

            using var rewritten = new StreamWriter(writing, new UTF8Encoding(false));
            rewritten.Write(part.Replace(from, to, StringComparison.Ordinal));
        }

        replaced.ShouldBeGreaterThan(0, $"{workbook} no longer states {from}.");
        return path;
    }
}
