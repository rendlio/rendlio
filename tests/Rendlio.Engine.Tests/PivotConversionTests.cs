using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Workbooks with pivot tables (FS-01 §6.12, FS-03 §6.7, FS-05 §4.10), converted whole: the same bytes in every culture,
/// what a choice of pages and of cells does with the labels that stand once more and with the pages that a pivot table ends,
/// and what the report says of buttons that are not drawn.
/// </summary>
/// <remarks>Where every text, fill and line stands is asked in <c>Rendlio.Layout.Tests/PivotStyleFixtureTests.cs</c>.</remarks>
public sealed class PivotConversionTests
{
    private const string PivotPages = "LAY/pivot-pages";
    private const string FieldButtons = "CHT/pivot-field-buttons";
    private const string BuiltIn = "STY/pivot-style-built-in";

    /// <summary>
    /// The numbers of a pivot table's part, the widths of its chart's buttons and the bounds of its rules ask nothing of the
    /// culture of the computer: a comma for the point, an <c>i</c> that has another capital, a minus that is another sign.
    /// </summary>
    [Theory]
    [InlineData(PivotPages, OutputFormat.Pdf, "de-DE")]
    [InlineData(FieldButtons, OutputFormat.Pdf, "tr-TR")]
    [InlineData(BuiltIn, OutputFormat.PdfA, "sv-SE")]
    public void Every_run_writes_the_same_bytes(string fixture, OutputFormat format, string culture)
    {
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(format: format), path: InputPath(fixture));
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using ConversionRunResult second = ConversionRun.Run(ConversionRun.Options(format: format), path: InputPath(fixture));

            second.Pdf.SequenceEqual(first.Pdf).ShouldBeTrue(culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Pages are chosen when all of them are known, so each has the labels it has among the others.</summary>
    [Theory]
    [InlineData("Ends", 3)]
    [InlineData("ColumnsBoth", 4)]
    [InlineData("Singles", 5)]
    public void A_chosen_page_is_the_one_it_is_among_all_of_them(string sheet, int pages)
    {
        ConvertOptions whole = ConversionRun.Options(sheets: [sheet]);
        string[][] all = Shown(whole, InputPath(PivotPages));

        all.Length.ShouldBe(pages, "as many as Excel has");
        foreach (int page in Enumerable.Range(1, pages))
        {
            Shown(whole with { Pages = page.ToString(CultureInfo.InvariantCulture) }, InputPath(PivotPages))
                .ShouldHaveSingleItem().ShouldBe(all[page - 1]);
        }
    }

    /// <summary>
    /// Cells that a caller names in the place of the print area end their pages and repeat their labels as that print area
    /// does. Excel printed the two sheets with one, and <c>Ends</c> has the pivot table of <c>LeftArea</c> and no print area.
    /// </summary>
    [Fact]
    public void Chosen_cells_print_as_the_same_print_area()
    {
        using var scratch = new OutputDirectory();
        string path = InputPath(PivotPages);

        string[][] area = Shown(ConversionRun.Options(sheets: ["LeftArea"]), path);
        Shown(ConversionRun.Options(sheets: ["Ends"]) with { Ranges = ["Ends!B11:F23"] }, path).ShouldBe(area);

        // The area begins in the middle of the first land, whose label stands in its first row.
        ConvertOptions labels = ConversionRun.Options(sheets: ["Area"]);
        string other = Changed(scratch, PivotPages, static part => part.Replace("Area!$B$9:$F$20", "Area!$B$3:$G$23", StringComparison.Ordinal));
        string[][] stated = Shown(labels, path);
        Shown(labels, other).ShouldNotBe(stated);
        Shown(labels with { Ranges = ["Area!B9:F20"] }, other).ShouldBe(stated);
    }

    /// <summary>Excel prints the buttons that fold an item when a pivot table asks for them, and this release says that it does not.</summary>
    [Theory]
    [InlineData("""printDrill="0" """, false)]
    [InlineData("""printDrill="1" """, true)]
    [InlineData("""printDrill="1" showDrill="0" """, false)]
    public void Buttons_that_Excel_would_print_are_said_to_be_missing(string attributes, bool said)
    {
        using var scratch = new OutputDirectory();
        string path = Changed(scratch, PivotPages, part => part.Replace("itemPrintTitles=", attributes + "itemPrintTitles=", StringComparison.Ordinal));

        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(sheets: ["Tabular"]), path: path);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.Features
            .Count(static entry => entry.Id == Features.F_PARSE_Tables
                && entry.Status == FeatureStatus.Approximated
                && entry.Detail?.Contains("buttons that fold", StringComparison.Ordinal) == true)
            .ShouldBe(said ? 1 : 0);
    }

    /// <summary>The buttons of a pivot chart take most of their names from the part of the cache, and without it none is drawn.</summary>
    [Theory]
    [InlineData("<pivotCacheDefinition ", "<other ")]
    [InlineData("<cacheFields ", "<cacheFields")]
    [InlineData("<cacheField name=", "<cacheField propertyName=")]
    public void A_cache_that_cannot_be_read_costs_the_buttons_and_not_the_chart(string part, string damaged)
    {
        using var scratch = new OutputDirectory();
        string path = Changed(scratch, FieldButtons, text => text.Contains("<pivotCacheDefinition ", StringComparison.Ordinal)
            ? text.Replace(part, damaged, StringComparison.Ordinal)
            : text);
        ConvertOptions options = ConversionRun.Options(sheets: ["All"]);

        using ConversionRunResult whole = ConversionRun.Run(options, path: InputPath(FieldButtons));
        using ConversionRunResult run = ConversionRun.Run(options, path: path);

        Missing(whole.Report).ShouldBe(0);
        run.Outcome.Failure.ShouldBeNull();
        Missing(run.Report).ShouldBe(1);

        static int Missing(CompatibilityReport report) => report.Features.Count(static entry =>
            entry.Status == FeatureStatus.Approximated && entry.Detail?.Contains("shows field buttons", StringComparison.Ordinal) == true);
    }

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>What stands on each page below its header, which names the sheet: the texts and the fills with their places and colours.</summary>
    private static string[][] Shown(ConvertOptions options, string path)
    {
        using ConversionRunResult run = ConversionRun.Run(options, emitIr: true, path: path);
        run.Outcome.Failure.ShouldBeNull();
        return
        [
            .. IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.Select(static page => page.Ops
                .Select(static op => op switch
                {
                    IrTextOp { YBaselinePt: > 45.0 } text => string.Create(
                        CultureInfo.InvariantCulture,
                        $"{text.Unicode} {text.XPt} {text.YBaselinePt} {text.SizePt} {text.Rgba:X8}"),
                    IrFillRectOp fill => string.Create(
                        CultureInfo.InvariantCulture,
                        $"{fill.Rect.X} {fill.Rect.Y} {fill.Rect.W} {fill.Rect.H} {fill.Rgba:X8}"),
                    _ => string.Empty,
                })
                .Where(static one => one.Length > 0)
                .ToArray()),
        ];
    }

    /// <summary>A copy of a fixture with its parts of XML rewritten.</summary>
    private static string Changed(OutputDirectory scratch, string fixture, Func<string, string> rewrite)
    {
        string path = scratch.PathTo("changed.xlsx");
        File.Copy(InputPath(fixture), path);
        int changed = 0;
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach (string name in package.Entries.Select(static entry => entry.FullName)
            .Where(static name => name.EndsWith(".xml", StringComparison.Ordinal)).ToArray())
        {
            string content;
            using (var reader = new StreamReader(package.GetEntry(name)!.Open(), Encoding.UTF8))
            {
                content = reader.ReadToEnd();
            }

            string rewritten = rewrite(content);
            if (rewritten != content)
            {
                package.GetEntry(name)!.Delete();
                using var writer = new StreamWriter(package.CreateEntry(name).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(rewritten);
                changed++;
            }
        }

        changed.ShouldBePositive("a workbook that was not rewritten asks nothing");
        return path;
    }
}
