using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The notes of a workbook (FS-03 §16), converted whole: what the report says of the printed ones and of the others,
/// <c>diagnose</c> as well as <c>convert</c>, which header and which number their pages have, what a choice of pages,
/// sheets and cells does with them, and texts that are long or stand in boxes over a thousand pages.
/// </summary>
/// <remarks>Where every word and every box stands is asked in <c>Rendlio.Layout.Tests/NotesFixtureTests.cs</c>.</remarks>
public sealed class NotesConversionTests
{
    private const string AtEnd = "LAY/notes-at-end";
    private const string AsDisplayed = "LAY/notes-as-displayed";

    /// <summary>The first sheet of <see cref="AsDisplayed"/> has the note "right and below" in F10, in a box at I13:K15.</summary>
    private const string FirstText = "right and below";

    private const string FirstAnchor = "8, 0, 12, 0, 10, 0, 15, 0";

    [Fact]
    public void The_notes_of_a_sheet_that_does_not_ask_for_them_are_the_only_ones_reported_as_not_printed()
    {
        using ConversionRunResult run = Convert(InputPath(AtEnd));

        // What is printed is no entry.
        FeatureEntry entry = run.Report.Features.Single(static entry => entry.Id == Features.F_LAY_CommentsPrint);
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Locations.Select(static at => at.ObjectId)
            .ShouldBe(["xl/comments12.xml", "xl/drawings/vmlDrawing12.vml"], ignoreOrder: true);
        run.Report.Warnings.Count(static warning => warning.Code == ParseWarnings.CommentsPresent).ShouldBe(1);
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported);
    }

    [Theory]
    [InlineData(AtEnd, "", "", 1, 0)]
    [InlineData(AsDisplayed, "", "", 0, 0)]
    [InlineData(AsDisplayed, "mso-direction-alt:auto", "layout-flow:vertical", 0, 19)]
    [InlineData(AsDisplayed, "cellComments=\"asDisplayed\"", "cellComments=\"none\"", 1, 0)]
    [InlineData(AsDisplayed, "cellComments=\"asDisplayed\"", "cellComments=\"aside\"", 1, 20)]
    public void Diagnose_says_of_the_notes_what_convert_says(string fixture, string part, string changed, int notPrinted, int otherwise)
    {
        using var scratch = new OutputDirectory();
        string path = Changed(scratch, fixture, text => part.Length == 0 ? text : text.Replace(part, changed, StringComparison.Ordinal));

        using ConversionRunResult run = Convert(path);

        run.Report.Warnings.Count(static warning => warning.Code == ParseWarnings.CommentsPresent).ShouldBe(notPrinted);
        run.Report.Warnings.Count(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported).ShouldBe(otherwise);
        Said(Diagnose(path)).ShouldBe(Said(run.Report));

        // A diagnose lists the notes that are printed too, which a conversion leaves out (FS-09 §6).
        static string[] Said(CompatibilityReport report) =>
        [
            .. report.Features.Where(static entry => entry.Id == Features.F_LAY_CommentsPrint && entry.Status != FeatureStatus.Rendered)
                .Select(static entry => $"{entry.Status} {entry.Count} {entry.Detail}"),
            .. report.Warnings.Where(static warning => warning.Code is ParseWarnings.CommentsPresent or LayoutWarnings.CellCommentsNotSupported)
                .Select(static warning => $"{warning.Code} {warning.Location?.Sheet} {warning.Message}"),
        ];
    }

    /// <summary>
    /// A page of notes is a page of the document like any other. It has the first header where it is the first one printed,
    /// else the odd or the even one by its place among all pages, whatever number it bears; and the numbers of a sheet that
    /// states its first one go on over its notes and behind them (31 pages of Excel 16.0.20625, 1 January 2027).
    /// </summary>
    [Fact]
    public void A_page_of_notes_has_the_header_and_the_number_of_its_place()
    {
        const string header = "<headerFooter><oddHeader>&amp;L&amp;A &amp;P/&amp;N</oddHeader></headerFooter>";
        const string three = """<headerFooter differentOddEven="1" differentFirst="1"><oddHeader>&amp;L&amp;A &amp;P/&amp;N odd</oddHeader>"""
            + "<evenHeader>&amp;L&amp;A &amp;P/&amp;N even</evenHeader><firstHeader>&amp;L&amp;A &amp;P/&amp;N first</firstHeader></headerFooter>";
        using var scratch = new OutputDirectory();

        // The second sheet has one page of cells and three of notes.
        string path = Changed(scratch, AtEnd, static text => text
            .Replace(header, three, StringComparison.Ordinal)
            .Replace("scale=\"80\"", """scale="80" firstPageNumber="7" useFirstPageNumber="1" """, StringComparison.Ordinal));

        Headers(ConversionRun.Options(), path)[..8].ShouldBe(
        [
            "list 1/32 first", "list 2/32 even",
            "pages 7/32 odd", "pages 8/32 even", "pages 9/32 odd", "pages 10/32 even",
            "area 11/32 odd", "area 12/32 even",
        ]);
        Headers(ConversionRun.Options(sheets: ["notes only"]), path).ShouldBe(["notes only 1/1 first"]);
    }

    /// <summary>The pages of notes are chosen by number and with their sheet, and cells in the place of the print area choose the notes too.</summary>
    [Fact]
    public void A_choice_of_pages_sheets_and_cells_is_one_of_notes()
    {
        string path = InputPath(AtEnd);
        ConvertOptions list = ConversionRun.Options(sheets: ["list"]);

        Headers(ConversionRun.Options(pages: "2,6"), path).ShouldBe(["list 2/32", "pages 6/32"]);
        Headers(list, path).ShouldBe(["list 1/2", "list 2/2"]);
        Cells(list).ShouldBe(["A1", "C1", "B2", "A3", "B3", "C3", "A4", "H60"]);
        Cells(list with { Ranges = ["list!A1:B2"] }).ShouldBe(["A1", "B2"]);
        Cells(list with { Ranges = ["list!D1:E9"] }).ShouldBeEmpty();

        // What stands behind "Cell:", line by line.
        string[] Cells(ConvertOptions options) =>
        [
            .. Pages(options, path).Select(static page => page.Ops.OfType<IrTextOp>().ToArray())
                .SelectMany(static texts => texts.Zip(texts.Skip(1)))
                .Where(static pair => pair.First.Unicode == "Cell:").Select(static pair => pair.Second.Unicode),
        ];
    }

    /// <summary>
    /// The lengths and shares of a box are read, and its text is measured, without asking the culture of the computer: a
    /// comma for the point, an <c>i</c> that has another capital, a minus that is another sign.
    /// </summary>
    [Theory]
    [InlineData(AtEnd, OutputFormat.Pdf, "de-DE")]
    [InlineData(AsDisplayed, OutputFormat.Pdf, "tr-TR")]
    [InlineData(AsDisplayed, OutputFormat.PdfA, "sv-SE")]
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

    /// <summary>
    /// A box may lie over every column or a hundred thousand rows, and is painted on each page it reaches. A page holds
    /// what of the text stands on it or near it, and a word is not measured with ten thousand before it: each of the
    /// files took minutes and gigabytes otherwise.
    /// </summary>
    /// <param name="piece">What the text repeats.</param>
    /// <param name="times">How often.</param>
    /// <param name="anchor">The place of the box.</param>
    [Theory]
    [InlineData("a ", 16_000, "0, 0, 0, 0, 16383, 0, 20, 0")]
    [InlineData("a\n", 8_000, "0, 0, 0, 0, 3, 0, 100000, 0")]
    public void A_long_text_in_a_box_over_a_thousand_pages_takes_no_minutes(string piece, int times, string anchor)
    {
        using var scratch = new OutputDirectory();
        string path = Changed(scratch, AsDisplayed, text => text
            .Replace(FirstText, string.Concat(Enumerable.Repeat(piece, times)), StringComparison.Ordinal)
            .Replace(FirstAnchor, anchor, StringComparison.Ordinal));

        using ConversionRunResult run = Convert(path, emitIr: true);

        run.Outcome.Failure.ShouldBeNull();
        IrPage[] pages = [.. IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages];
        pages.Length.ShouldBeGreaterThan(1_000);
        pages.Max(static page => page.Ops.OfType<IrTextOp>().Sum(static text => text.Glyphs.Count)).ShouldBeLessThan(2_000);

        // The text ends long before its box does. Every page up to there has its piece of it.
        pages.Skip(1).Take(50).ShouldAllBe(static page => page.Ops.OfType<IrTextOp>().Any(static text => text.Unicode.Contains('a', StringComparison.Ordinal)));
    }

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static ConversionRunResult Convert(string path, bool emitIr = false) => new(
        path: path,
        emitIr: emitIr,
        limits: ResourceLimits.Defaults with { Timeout = TimeSpan.FromMinutes(1), MaxMemoryBytes = 4L << 30 });

    private static IrPage[] Pages(ConvertOptions options, string path)
    {
        using ConversionRunResult run = ConversionRun.Run(options, emitIr: true, path: path);
        run.Outcome.Failure.ShouldBeNull();
        return [.. IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages];
    }

    /// <summary>What stands above the upper margin of each page.</summary>
    private static string[] Headers(ConvertOptions options, string path) =>
    [
        .. Pages(options, path).Select(static page => string.Concat(page.Ops.OfType<IrTextOp>()
            .Where(static text => text.YBaselinePt < 45.0).OrderBy(static text => text.XPt).Select(static text => text.Unicode))),
    ];

    private static CompatibilityReport Diagnose(string path)
    {
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { });
        outcome.Failure.ShouldBeNull();
        return outcome.Report;
    }

    /// <summary>A copy of a fixture with every part rewritten.</summary>
    private static string Changed(OutputDirectory scratch, string fixture, Func<string, string> rewrite)
    {
        string path = scratch.PathTo("changed.xlsx");
        File.Copy(InputPath(fixture), path);
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach (string name in package.Entries.Select(static entry => entry.FullName).ToArray())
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
            }
        }

        return path;
    }
}
