using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-03 §14.2: <c>LAY/slicers</c>, <c>LAY/timelines</c> and <c>LAY/slicer-flagged</c> through a conversion. Every text
/// stands where Excel's PDF of the same bytes has it (16.0.20625, 31 December 2026).
/// </summary>
public sealed partial class SlicerConversionTests
{
    /// <summary>The five slicers over one table, each text with its place from the upper left corner of the margins.</summary>
    private static readonly string[] OverTable =
    [
        "Place@6.7,42.5", "coop@13.4,65.2", "co-op@13.4,87.5", "East@13.4,109.8", "North@13.4,132.1", "South@13.4,154.5",
        "West@13.4,176.8",
        "Kind of goods@208.9,42.5", "Fruit@215.6,65.2", "Root@215.6,87.5", "Bark@215.6,109.8", "Leaf@215.6,132.1",
        "(blank)@215.6,154.5",
        "Size@6.7,236.0", "3@13.4,257.7", "7@93.9,257.7", "10@174.3,257.7", "12@13.4,278.0", "2.5@93.9,278.0", "4@174.3,278.0",
        "1000@13.4,298.2", "(blank)@93.9,298.2",
        "Thu@316.6,243.3", "Fri@403.9,243.3", "Sat@316.6,265.6", "Sun@403.9,265.6",
        "A caption that i...@6.7,386.9", "West@13.4,407.9", "South@13.4,425.2", "North@13.4,442.5", "East@13.4,459.8",
        "co-op@13.4,477.1", "coop@13.4,494.3",
    ];

    /// <summary>
    /// The slicer over a pivot table and the three timelines. What Excel ends elsewhere, because its own font is another
    /// one, is not here: the names of the levels, which end at the right edge, and three texts that are cut.
    /// </summary>
    private static readonly string[] OverPivotTable =
    [
        "Region@6.7,42.5", "East@13.4,65.2", "South@13.4,87.5", "Up north@13.4,109.8", "(blank)@13.4,132.1",
        "Months@208.1,42.1", "Jan - Jun 2026@208.1,61.2", "2025@220.9,78.6", "2026@255.0,78.6", "DEC@220.9,94.3",
        "JAN@255.0,94.3", "FEB@289.1,94.3", "MAR@319.9,94.3", "APR@354.1,94.3", "MAY@387.1,94.3", "JUN@421.2,94.3",
        "JUL@454.2,94.3", "AUG@488.3,94.3",
        "Q1 - Q2 2026@6.0,224.2", "JUN 2026@22.6,241.6", "JUL 2026@180.3,241.6", "24@22.6,257.3", "30@157.7,257.3",
        "1@180.3,257.3", "7@315.5,257.3",
        "A caption that …@410.3,205.8", "2026@445.4,258.0", "2027@486.0,258.0",
    ];

    /// <summary>
    /// Boxes of the timeline <c>Months</c> on Excel's page, from the margins: two periods that are not selected, the strip
    /// behind the selected ones, the selection on the scroll bar, its thumb and its two arrows.
    /// </summary>
    private static readonly (double Left, double Top, double Right, double Bottom)[] MonthsInExcel =
    [
        (220.1, 99.6, 252.3, 111.7), (453.4, 99.6, 485.4, 111.7), (254.4, 99.6, 453.4, 111.7), (309.6, 120.6, 354.0, 125.9),
        (299.3, 117.7, 364.1, 128.9), (208.1, 117.7, 218.7, 128.9), (488.7, 117.7, 499.3, 128.9),
    ];

    [Fact]
    public void The_slicers_of_a_table_stand_as_on_Excels_page()
    {
        using ConversionRunResult run = Convert("LAY/slicers", out DocumentIr ir);

        Stand(ir.Pages[1], OverTable, count: OverTable.Length + 1);

        // The four parts of a style of the workbook's own: selected or not, and with data or without.
        Behind(ir.Pages[1], "North@13.4,442.5").ShouldBe(0xFFD9_66FFu);
        Behind(ir.Pages[1], "West@13.4,407.9").ShouldBe(0xFFFF_FFFFu);
        ReportOf(run).ShouldBeEmpty("all five are as in Excel");
    }

    [Fact]
    public void A_slicer_of_a_pivot_table_and_timelines_stand_as_on_Excels_page()
    {
        using ConversionRunResult run = Convert("LAY/timelines", out DocumentIr ir);

        Stand(ir.Pages[2], OverPivotTable, count: null);
        ReportOf(run).ShouldBeEmpty("all four are as in Excel");

        // The buttons of Region are the items of the pivot cache, so the report does not call that part ignored.
        run.Report.Features.Single(static entry => entry.Id == Features.F_PARSE_PivotRefresh)
            .Detail.ShouldNotBeNull().ShouldNotContain("ignored");

        IrRect[] boxes = [.. ir.Pages[2].Ops.OfType<IrFillRectOp>().Select(static op => op.Rect)];
        foreach ((double left, double top, double right, double bottom) in MonthsInExcel)
        {
            boxes.ShouldContain(
                box => Math.Abs(box.X - 36.0 - left) < 0.25 && Math.Abs(box.Y - 36.0 - top) < 0.25
                    && Math.Abs(box.X + box.W - 36.0 - right) < 0.25 && Math.Abs(box.Y + box.H - 36.0 - bottom) < 0.25,
                $"{left},{top} to {right},{bottom}");
        }

        foreach ((string level, double end) in (ReadOnlySpan<(string, double)>)[("MONTHS", 486.1), ("DAYS", 334.3)])
        {
            IrTextOp text = ir.Pages[2].Ops.OfType<IrTextOp>().Single(op => op.Unicode == level);
            (text.XPt - 36.0 + text.Glyphs.Sum(static glyph => glyph.AdvPt)).ShouldBe(end, 0.25, level);
        }
    }

    /// <summary>What Excel puts in the file for programs that know no slicer is never printed, and nothing is lost.</summary>
    [Fact]
    public void The_text_for_older_programs_is_on_no_page()
    {
        foreach (string fixture in (ReadOnlySpan<string>)["LAY/slicer-flagged", "LAY/slicers", "LAY/timelines"])
        {
            using ConversionRunResult run = Convert(fixture, out DocumentIr ir);

            string printed = string.Join('|', ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Select(static op => op.Unicode));
            printed.ShouldNotContain("This program");
            printed.ShouldNotContain("This shape");
            run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Shape || entry.Id == Features.F_LAY_Textbox);
        }
    }

    /// <summary>
    /// Excel asks for one of two things in front of a slicer, and one of them we know: then the slicer itself is read and
    /// not the text beside it. Half of the real workbooks with slicers are written so.
    /// </summary>
    [Theory]
    [InlineData("LAY/slicers", "drawing2")]
    [InlineData("LAY/timelines", "drawing3")]
    [InlineData("LAY/slicer-flagged", "drawing1")]
    public void A_slicer_is_drawn_whatever_the_file_asks_in_front_of_it(string fixture, string drawing)
    {
        using ConversionRunResult run = Convert(fixture, out DocumentIr ir);
        using var directory = new OutputDirectory();
        string path = Edited(directory, fixture, $"xl/drawings/{drawing}.xml", static text => Required().Replace(
            text, "<mc:Choice xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" Requires=\"a14\">"));
        using ConversionRunResult other = Convert(path, out DocumentIr same, fixture: false);

        ReportOf(other).ShouldBeEmpty();
        Texts(same).ShouldBe(Texts(ir));

        static List<(string, double, double)> Texts(DocumentIr ir) =>
        [
            .. ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()
                .Select(static op => (op.Unicode, op.XPt, op.YBaselinePt)),
        ];
    }

    /// <summary>
    /// The sheet with the slicers can be printed alone, and the sheet with their table is hidden in most dashboards: the
    /// slicers know its rows all the same.
    /// </summary>
    [Theory]
    [InlineData("LAY/slicers", "Slicers", "name=\"Table\"", 2)]
    [InlineData("LAY/timelines", "Board", "name=\"Pivot\"", 3)]
    public void A_slicer_needs_no_page_of_what_it_filters(string fixture, string sheet, string filtered, int page)
    {
        using ConversionRunResult whole = Convert(fixture, out DocumentIr all);
        using ConversionRunResult alone = ConversionRun.Run(
            ConversionRun.Options(sheets: [sheet]), emitIr: true, path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        using var directory = new OutputDirectory();
        string path = Edited(directory, fixture, "xl/workbook.xml", text =>
            text.Replace(filtered, filtered + " state=\"hidden\"", StringComparison.Ordinal));
        using ConversionRunResult hidden = Convert(path, out DocumentIr rest, fixture: false);

        string[] expected = Texts(all.Pages[page - 1]);
        expected.Length.ShouldBeGreaterThan(30);
        Texts(IrJson.ReadUtf8(File.ReadAllBytes(alone.Output.PathTo(ConversionRun.IrName))).Pages[0]).ShouldBe(expected);
        rest.Pages.Count.ShouldBe(all.Pages.Count - 1);
        Texts(rest.Pages[page - 2]).ShouldBe(expected);
        ReportOf(alone).ShouldBeEmpty();
        ReportOf(hidden).ShouldBeEmpty();

        static string[] Texts(IrPage page) =>
        [
            .. page.Ops.OfType<IrTextOp>().Select(static op =>
                string.Create(CultureInfo.InvariantCulture, $"{op.Unicode}@{op.XPt:0.00},{op.YBaselinePt:0.00}")),
        ];
    }

    /// <summary>
    /// The same bytes a second time, and also on a computer that writes numbers and names its months in its own way: what
    /// a slicer counts and what a timeline says in words comes from the file alone.
    /// </summary>
    [Theory]
    [InlineData("LAY/slicers")]
    [InlineData("LAY/timelines")]
    public void The_language_of_the_computer_is_on_no_slicer(string fixture)
    {
        byte[] first = Pdf();
        Pdf().ShouldBe(first);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            string[] months = [.. Enumerable.Range('a', 12).Select(static month => "m" + (char)month), string.Empty];
            var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            other.NumberFormat.NumberDecimalSeparator = ",";
            other.NumberFormat.NegativeSign = "!";
            other.DateTimeFormat.AbbreviatedMonthNames = months;
            other.DateTimeFormat.AbbreviatedMonthGenitiveNames = months;
            CultureInfo.CurrentCulture = other;

            // Else this would prove nothing.
            new DateOnly(2026, 1, 1).ToString("MMM", CultureInfo.CurrentCulture).ShouldBe("ma");
            Pdf().ShouldBe(first);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        byte[] Pdf()
        {
            using ConversionRunResult run = Convert(fixture, out _);
            return run.Pdf;
        }
    }

    /// <summary>A hidden slicer is on no page of Excel's, and one that does not print with its sheet is not either.</summary>
    [Theory]
    [InlineData("name=\"Region\"", "name=\"Region\" hidden=\"1\"", "Excel does not show a hidden slicer")]
    [InlineData("<xdr:clientData/>", "<xdr:clientData fPrintsWithSheet=\"0\"/>", "The slicer or timeline is set not to print")]
    public void A_slicer_that_Excel_leaves_off_the_page_is_skipped(string before, string after, string said)
    {
        using var directory = new OutputDirectory();
        string path = Edited(directory, "LAY/slicer-flagged", "xl/drawings/drawing1.xml", text => text.Replace(before, after, StringComparison.Ordinal));
        using ConversionRunResult run = Convert(path, out DocumentIr ir, fixture: false);

        ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Count(static op => op.Unicode == "Region")
            .ShouldBe(1, "the heading of the table, and not the caption");
        (FeatureStatus status, int count, string detail) = ReportOf(run).ShouldHaveSingleItem();
        (status, count).ShouldBe((FeatureStatus.Skipped, 1));
        detail.ShouldStartWith(said);
    }

    /// <summary>
    /// On a sheet in black and white Excel prints a slicer, its fills in colours, and on one in draft quality none (FS-03 §5.5,
    /// measured). A diagnose says of it what a conversion says.
    /// </summary>
    [Theory]
    [InlineData("blackAndWhite", true)]
    [InlineData("draft", false)]
    public void A_slicer_keeps_its_colours_in_black_and_white_and_is_on_no_draft(string option, bool prints)
    {
        using var directory = new OutputDirectory();
        string path = Edited(directory, "LAY/slicer-flagged", "xl/worksheets/sheet1.xml", text =>
            text.Replace("<pageSetup ", $"<pageSetup {option}=\"1\" ", StringComparison.Ordinal));
        using ConversionRunResult run = Convert(path, out DocumentIr ir, fixture: false);
        CompatibilityReport asked = ConversionEngine.Convert(
            ConversionRun.Request(path, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { }).Report;

        ir.Pages.SelectMany(static page => page.Ops).OfType<IrFillRectOp>()
            .Any(static op => (byte)(op.Rgba >> 24) != (byte)(op.Rgba >> 16))
            .ShouldBe(prints, "no cell of the sheet has a fill there, so a colour is the slicer's");
        foreach (CompatibilityReport report in (ReadOnlySpan<CompatibilityReport>)[run.Report, asked])
        {
            FeatureEntry[] entries = [.. report.Features.Where(static entry =>
                entry.Id == Features.F_LAY_Slicer && entry.Status != FeatureStatus.Rendered)];
            entries.Length.ShouldBe(prints ? 0 : 1);
            entries.ShouldAllBe(static entry => entry.Status == FeatureStatus.Skipped
                && entry.Detail != null && entry.Detail.Contains("draft quality", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// What black and white changes of the slicers is the lines of their frames and under their headings, which are black,
    /// each as wide as it was (FS-03 §5.5, measured). The lines of the buttons keep their colours, and so does every fill and
    /// every text.
    /// </summary>
    [Fact]
    public void The_frame_of_a_slicer_is_black_in_black_and_white_and_its_buttons_are_not()
    {
        using var directory = new OutputDirectory();
        string path = Edited(directory, "LAY/slicers", "xl/worksheets/sheet2.xml", static text =>
            text.Replace("<pageSetup ", "<pageSetup blackAndWhite=\"1\" ", StringComparison.Ordinal));
        using ConversionRunResult plain = Convert("LAY/slicers", out DocumentIr colours);
        using ConversionRunResult run = Convert(path, out DocumentIr ir, fixture: false);

        IrPage before = colours.Pages[1];
        IrPage after = ir.Pages[1];
        Look(after).ShouldBe(Look(before));
        after.Ops.OfType<IrLineOp>().Select(Place).ShouldBe(before.Ops.OfType<IrLineOp>().Select(Place));
        (uint Before, uint After)[] changed =
        [
            .. before.Ops.OfType<IrLineOp>().Zip(after.Ops.OfType<IrLineOp>(), static (one, two) => (one.Rgba, two.Rgba))
                .Where(static pair => pair.Item1 != pair.Item2),
        ];
        changed.ShouldAllBe(static pair => pair.After == 0x0000_00FFu);

        // The style of the workbook's own: a brown frame round buttons with yellow lines.
        changed.Count(static pair => pair.Before == 0x7F60_00FFu).ShouldBe(8, "four sides of the slicer and four of its heading");
        after.Ops.OfType<IrLineOp>().ShouldNotContain(static line => line.Rgba == 0x7F60_00FFu);
        after.Ops.OfType<IrLineOp>().ShouldContain(static line => line.Rgba == 0xBF90_00FFu);
        ReportOf(run).ShouldBeEmpty("all five are as in Excel");

        static IEnumerable<(object What, uint Rgba)> Look(IrPage page) => page.Ops.Select(static op => op switch
        {
            IrTextOp text => ((object)text.Unicode, text.Rgba),
            IrFillRectOp fill => (fill.Rect, fill.Rgba),
            _ => (op.GetType(), 0u),
        });

        static (double, double, double, double, double) Place(IrLineOp line) => (line.X1, line.Y1, line.X2, line.Y2, line.WidthPt);
    }

    /// <summary>A workbook whose slicer parts are missing or broken still has its cells, and the report says the rest.</summary>
    [Theory]
    [InlineData("xl/slicers/slicer1.xml", "<slicers", "<nothing")]
    [InlineData("xl/slicers/slicer1.xml", "caption=", "caption")]
    [InlineData("xl/slicerCaches/slicerCache1.xml", "tableId=\"1\"", "tableId=\"7\"")]
    [InlineData("xl/slicerCaches/slicerCache1.xml", "<slicerCacheDefinition", "<slicerCacheDefinitio")]
    public void A_slicer_that_the_file_does_not_describe_is_reported_and_not_drawn(string part, string before, string after)
    {
        using var directory = new OutputDirectory();
        string path = Edited(directory, "LAY/slicer-flagged", part, text => text.Replace(before, after, StringComparison.Ordinal));
        using ConversionRunResult run = Convert(path, out DocumentIr ir, fixture: false);

        run.Outcome.ExitCode.ShouldBe(2);
        ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().ShouldContain(static op => op.Unicode == "North");
        (FeatureStatus status, _, string detail) = ReportOf(run).ShouldHaveSingleItem();
        status.ShouldBe(FeatureStatus.Unsupported);
        detail.ShouldStartWith("The slicer is not drawn: ");
    }

    /// <summary>A style part without a slicer style, and none at all: Excel's own are not in the file in either case.</summary>
    [Fact]
    public void The_styles_of_Excel_need_none_of_the_workbooks()
    {
        using var directory = new OutputDirectory();
        string path = Edited(directory, "LAY/slicer-flagged", "xl/_rels/workbook.xml.rels", static text =>
        {
            int at = text.IndexOf("relationships/styles", StringComparison.Ordinal);
            int start = text.LastIndexOf('<', at);
            return text.Remove(start, text.IndexOf('>', at) + 1 - start);
        });
        using ConversionRunResult run = Convert(path, out DocumentIr ir, fixture: false);

        ReportOf(run).Select(static entry => entry.Status).ShouldNotContain(FeatureStatus.Unsupported);
        ir.Pages.SelectMany(static page => page.Ops).OfType<IrFillRectOp>().Select(static op => op.Rgba).Distinct().Count()
            .ShouldBeGreaterThan(1, "white behind the slicer and the colour of the selected buttons");
    }

    private static List<(FeatureStatus Status, int Count, string Detail)> ReportOf(ConversionRunResult run) =>
    [
        .. run.Report.Features
            .Where(static entry => entry.Id == Features.F_LAY_Slicer)
            .Select(static entry => (entry.Status, entry.Count, entry.Detail ?? string.Empty)),
    ];

    private static void Stand(IrPage page, string[] expected, int? count)
    {
        IrTextOp[] texts = [.. page.Ops.OfType<IrTextOp>()];
        foreach (string text in expected)
        {
            At(texts, text).ShouldNotBeNull(text + " in " + string.Join(' ', texts.Select(static op =>
                string.Create(CultureInfo.InvariantCulture, $"{op.Unicode}@{op.XPt - 36.0:0.0},{op.YBaselinePt - 36.0:0.0}"))));
        }

        if (count is int all)
        {
            texts.Length.ShouldBe(all, "the heading in A1 is the only other text: Wed, whose button is cut above it, is not written");
        }
    }

    private static IrTextOp? At(IEnumerable<IrTextOp> texts, string expected)
    {
        int at = expected.LastIndexOf('@');
        string[] place = expected[(at + 1)..].Split(',');
        double x = double.Parse(place[0], CultureInfo.InvariantCulture) + 36.0;
        double y = double.Parse(place[1], CultureInfo.InvariantCulture) + 36.0;
        return texts.FirstOrDefault(op => op.Unicode == expected[..at] && Math.Abs(op.XPt - x) < 0.35 && Math.Abs(op.YBaselinePt - y) < 0.5);
    }

    /// <summary>The colour of the last box that is filled behind a text.</summary>
    private static uint Behind(IrPage page, string text)
    {
        IrTextOp found = At(page.Ops.OfType<IrTextOp>(), text).ShouldNotBeNull();
        return page.Ops.TakeWhile(op => !ReferenceEquals(op, found)).OfType<IrFillRectOp>().Last(op =>
            op.Rect.X < found.XPt && op.Rect.X + op.Rect.W > found.XPt
            && op.Rect.Y < found.YBaselinePt && op.Rect.Y + op.Rect.H > found.YBaselinePt).Rgba;
    }

    private static ConversionRunResult Convert(string what, out DocumentIr ir, bool fixture = true)
    {
        ConversionRunResult run = ConversionRun.Run(
            emitIr: true, path: fixture ? Path.Combine(RepoPaths.Fixture(what), "input.xlsx") : what);
        ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        return run;
    }

    [GeneratedRegex("<mc:Choice [^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Required();

    private static string Edited(OutputDirectory directory, string fixture, string part, Func<string, string> edit)
    {
        string path = directory.PathTo("input.xlsx");
        File.Copy(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"), path);
        File.SetAttributes(path, FileAttributes.Normal);
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        ZipArchiveEntry entry = package.GetEntry(part).ShouldNotBeNull(part);
        string text;
        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
        {
            text = reader.ReadToEnd();
        }

        string edited = edit(text);
        edited.ShouldNotBe(text, part);
        entry.Delete();
        using Stream into = package.CreateEntry(part).Open();
        into.Write(Encoding.UTF8.GetBytes(edited));
        return path;
    }
}
