using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.2: which days a timeline shows, and what it writes over them. The places are the ones of Excel's own
/// pages (16.0.20625, 31 December 2026), over the days from 2025 to 2027.
/// </summary>
public sealed class TimelineDrawingTests
{
    private const double Left = 36.0;

    /// <summary>
    /// The first day in view: the one the file states, as long as the selection is seen from it or stands right beside
    /// it. Each label is one of Excel's page, with its distance from the left edge of the timeline.
    /// </summary>
    [Theory]
    [InlineData(TimelineLevel.Months, 364.7, "2026-01-01", "2026-01-31", "2026-02-01", "FEB@6.7 MAR@37.4 DEC@340")]
    [InlineData(TimelineLevel.Months, 364.7, "2026-01-01", "2026-01-31", "2026-01-31", "FEB@7.8 MAR@38.5")]
    [InlineData(TimelineLevel.Months, 364.7, "2026-01-01", "2026-01-31", "2025-02-16", "MAR@21 DEC@323.6")]
    [InlineData(TimelineLevel.Months, 364.7, "2026-01-01", "2026-01-31", "2025-02-12", "SEP@31.9 JAN@166.2 JUN@332.3")]
    [InlineData(TimelineLevel.Months, 364.7, null, null, "2027-12-01", "DEC@6.7")]
    [InlineData(TimelineLevel.Months, 364.7, null, null, "2028-06-01", "MAR@22.1 DEC@324.6")]
    [InlineData(TimelineLevel.Months, 364.7, null, null, "2020-01-01", "JAN@6.7 NOV@341.1")]
    [InlineData(TimelineLevel.Months, 364.7, null, null, null, "MAR@22.1 DEC@324.6")]
    [InlineData(TimelineLevel.Months, 364.7, "2027-12-01", "2027-12-31", "2027-12-01", "DEC@6.7")]
    [InlineData(TimelineLevel.Months, 364.7, "2027-12-01", "2027-12-31", "2020-01-01", "MAR@22.1 DEC@324.6")]
    [InlineData(TimelineLevel.Months, 364.7, "2025-01-01", "2025-01-31", "2027-12-01", "JAN@6.7 NOV@341.1")]
    [InlineData(TimelineLevel.Months, 364.7, "2025-03-01", "2027-06-30", "2020-01-01", "DEC@16.6 JAN@50.7 SEP@318")]
    [InlineData(TimelineLevel.Quarters, 404.7, null, null, "2026-01-01", "Q1@6.7 Q1@110.1")]
    [InlineData(TimelineLevel.Days, 364.7, "2026-01-28", "2026-02-03", "2026-01-31", "31@6.7 1@29.2 15@344.8")]
    [InlineData(TimelineLevel.Days, 300, "2026-01-28", "2026-02-03", null, "25@6.7 1@164.4 6@277.1")]
    [InlineData(TimelineLevel.Months, 1300, "2027-03-01", "2027-03-31", "2027-01-01", "JAN@6.7 JAN@408.2")]
    public void The_first_day_in_view_is_Excels(
        TimelineLevel level, double width, string? first, string? last, string? scroll, string labels)
    {
        List<IrTextOp> texts = Texts(
            Timeline(level) with
            {
                Selection = first is null ? null : new TimelineSelection(Day(first), Day(last!)),
                ScrollPosition = scroll is null ? null : Day(scroll),
            },
            width);

        foreach (string label in labels.Split(' '))
        {
            string[] parts = label.Split('@');
            double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
            texts.Any(text => text.Unicode == parts[0] && Math.Abs(text.XPt - Left - x) < 0.15).ShouldBeTrue(
                label + " in " + string.Join(' ', texts.Select(static text =>
                    string.Create(CultureInfo.InvariantCulture, $"{text.Unicode}@{text.XPt - Left:0.0}"))));
        }

        // Nothing is written before the day the axis begins at, and nothing behind its last.
        texts.ShouldNotContain(static text => text.Unicode == "2024" || text.Unicode == "2028");
    }

    /// <summary>The selection in words goes by the steps it was made in, and not by the ones on the axis.</summary>
    [Theory]
    [InlineData(TimelineLevel.Years, "2025-01-01", "2026-12-31", "2025 - 2026")]
    [InlineData(TimelineLevel.Years, "2026-01-01", "2026-12-31", "2026")]
    [InlineData(TimelineLevel.Quarters, "2026-01-01", "2026-03-31", "Q1 2026")]
    [InlineData(TimelineLevel.Quarters, "2026-01-01", "2026-06-30", "Q1 - Q2 2026")]
    [InlineData(TimelineLevel.Quarters, "2025-07-01", "2026-03-31", "Q3 2025 - Q1 2026")]
    [InlineData(TimelineLevel.Months, "2026-01-01", "2026-01-31", "Jan 2026")]
    [InlineData(TimelineLevel.Months, "2026-01-01", "2026-06-30", "Jan - Jun 2026")]
    [InlineData(TimelineLevel.Months, "2025-11-01", "2026-02-28", "Nov 2025 - Feb 2026")]
    [InlineData(TimelineLevel.Days, "2026-01-05", "2026-01-05", "Jan 5, 2026")]
    [InlineData(TimelineLevel.Days, "2026-01-05", "2026-01-09", "Jan 5 - 9 2026")]
    [InlineData(TimelineLevel.Days, "2026-01-28", "2026-02-03", "Jan 28 - Feb 3, 2026")]
    [InlineData(TimelineLevel.Days, "2025-12-28", "2026-01-03", "Dec 28, 2025 - Jan 3, 2026")]
    public void The_selection_is_said_in_Excels_words(TimelineLevel level, string first, string last, string expected) =>
        TimelineDrawing.Selected(Timeline(TimelineLevel.Months) with
        {
            SelectionLevel = level,
            Selection = new TimelineSelection(Day(first), Day(last)),
        }).ShouldBe(expected);

    [Fact]
    public void A_timeline_without_a_selection_says_that_it_shows_all() =>
        TimelineDrawing.Selected(Timeline(TimelineLevel.Months)).ShouldBe("All Periods");

    [Fact]
    public void A_label_without_room_before_the_next_is_cut_with_dots()
    {
        Upper("2026-01-30").ShouldBe(["JAN 2026", "FEB 2026"], "two days have room for the month and the year");
        Upper("2026-01-31").ShouldBe(["JAN…", "FEB 2026"], "one day has it for the month, and the dots stand in the place of the blank");

        static IEnumerable<string> Upper(string scroll) =>
            Texts(Timeline(TimelineLevel.Days) with { ScrollPosition = Day(scroll) }, 364.7)
                .Select(static text => text.Unicode)
                .Where(static text => text.Contains("JAN", StringComparison.Ordinal) || text.Contains("FEB", StringComparison.Ordinal));
    }

    /// <summary>
    /// How wide a year, a quarter, a month and a day are goes by the font of the labels over them, and by no other. Each
    /// is read off Excel's page for a year of 365 days, a quarter of 90 and a month of 30.
    /// </summary>
    [Theory]
    [InlineData("Aptos Narrow", 9.0, false, 40.5, 25.5, 33.0, 22.54)]
    [InlineData("Aptos Narrow", 9.0, true, 40.5, 24.0, 34.5, 22.54)]
    [InlineData("Aptos Narrow", 6.0, false, 28.5, 18.0, 22.5, 16.54)]
    [InlineData("Aptos Narrow", 18.0, false, 76.5, 46.5, 61.5, 40.54)]
    [InlineData("Arial", 9.0, false, 43.5, 28.5, 37.5, 24.04)]
    [InlineData("Arial", 14.0, true, 66.0, 40.5, 58.5, 34.54)]
    [InlineData("Times New Roman", 9.0, false, 39.0, 25.5, 36.0, 21.04)]
    [InlineData("Courier New", 12.0, false, 61.5, 33.0, 46.5, 33.04)]
    [InlineData("Calibri", 11.0, false, 48.0, 30.0, 43.5, 25.54)]
    [InlineData("Verdana", 9.0, false, 49.5, 30.0, 40.5, 27.04)]
    public void A_period_is_as_wide_as_its_labels_ask_for(
        string family, double size, bool bold, double year, double quarter, double month, double day)
    {
        using var stage = TextStage.Create();
        SlicerTexts writer = Writer(stage);
        CellFont font = Looks(Style with { SecondLabel = Part(DxfFont.None with { Name = family, SizePt = size, Bold = bold }) }).SecondLabel.Font;

        Of(TimelineLevel.Years, 365.0).ShouldBe(year, 1e-9);
        Of(TimelineLevel.Quarters, 90.0).ShouldBe(quarter, 1e-9);
        Of(TimelineLevel.Months, 30.0).ShouldBe(month, 1e-9);
        Of(TimelineLevel.Days, 1.0).ShouldBe(day, 1e-9);

        double Of(TimelineLevel level, double days) => TimelineDrawing.PerDay(level, font, writer, ReportLocation.ForSheet("S")) * days;
    }

    /// <summary>From one row of labels to the next, as Excel's pages have it, in fonts whose lines are not equally high.</summary>
    [Theory]
    [InlineData("Aptos Narrow", 9.0, 15.72)]
    [InlineData("Aptos Narrow", 12.0, 19.44)]
    [InlineData("Arial", 10.0, 15.72)]
    [InlineData("Arial", 14.0, 20.28)]
    [InlineData("Times New Roman", 12.0, 18.0)]
    [InlineData("Courier New", 12.0, 18.0)]
    public void The_rows_are_as_high_as_the_lines_of_their_font(string family, double size, double expected)
    {
        DxfRecord part = Part(DxfFont.None with { Name = family, SizePt = size });
        List<IrTextOp> texts = [.. Ops(Style with { FirstLabel = part, SecondLabel = part }).OfType<IrTextOp>()];

        (Baseline("JAN") - Baseline("2026")).ShouldBe(expected, 0.25);

        double Baseline(string text) => texts.First(op => op.Unicode == text).YBaselinePt;
    }

    /// <summary>The caption stands above a line that stays; the selection and the level share one row, which goes with both.</summary>
    [Fact]
    public void The_rows_that_a_timeline_does_not_show_leave_no_room()
    {
        Timeline full = Timeline(TimelineLevel.Months);
        double line = Labels(full);

        Labels(full with { ShowHeader = false }).ShouldBe(line - 0.72, 0.001, "the room of the lowest caption stays");
        Labels(full with { ShowSelectionLabel = false }).ShouldBe(line - 1.285, 0.001, "the level is a point smaller");
        Labels(full with { ShowSelectionLabel = false, ShowTimeLevel = false }).ShouldBe(line - 20.28, 0.001);

        static double Labels(Timeline timeline) =>
            Texts(timeline with { ScrollPosition = new DateOnly(2025, 1, 1) }, 364.7).First(static text => text.Unicode == "JAN").YBaselinePt;
    }

    /// <summary>The first and the last days there are: the axis ends at them, and so does the loop over its blocks.</summary>
    [Theory]
    [InlineData(TimelineLevel.Years)]
    [InlineData(TimelineLevel.Quarters)]
    [InlineData(TimelineLevel.Months)]
    [InlineData(TimelineLevel.Days)]
    public void The_axis_may_reach_from_the_first_day_to_the_last(TimelineLevel level)
    {
        Timeline all = Timeline(level) with { First = DateOnly.MinValue, End = DateOnly.MaxValue };
        DateOnly?[] scrolls = [null, DateOnly.MinValue, DateOnly.MaxValue, DateOnly.MaxValue.AddDays(-1)];
        TimelineSelection?[] selections =
        [
            null,
            new TimelineSelection(DateOnly.MinValue, DateOnly.MinValue),
            new TimelineSelection(DateOnly.MaxValue, DateOnly.MaxValue),
            new TimelineSelection(DateOnly.MinValue, DateOnly.MaxValue),
        ];
        foreach (DateOnly? scroll in scrolls)
        {
            foreach (TimelineSelection? selection in selections)
            {
                Texts(all with { ScrollPosition = scroll, Selection = selection }, 364.7).Count.ShouldBeInRange(3, 60);
            }
        }
    }

    /// <summary>
    /// The whole of a style and its parts, each asked of Excel. A part that states anything of a font but its family and
    /// its character set has nothing of the whole's, and one that states nothing has all of it. No text has a line.
    /// </summary>
    [Fact]
    public void A_part_that_states_a_font_has_nothing_of_the_whole()
    {
        DxfFont whole = DxfFont.None with
        {
            Name = "Arial",
            SizePt = 14.0,
            Bold = true,
            Color = Rgba.White,
            Underline = UnderlineKind.Single,
            Strike = true,
        };
        TimelineLooks looks = Looks(Style with
        {
            Whole = Part(whole),
            SelectionLabel = Part(DxfFont.None),
            Level = Part(DxfFont.None with { Family = 2, Charset = 0 }),
            FirstLabel = Part(DxfFont.None with { Bold = false }),
            SecondLabel = Part(DxfFont.None with { Color = Rgba.Black, SizePt = 8.0, VertAlign = VertAlignKind.Superscript }),
        });

        Font of14 = new("Arial", 14.0, true, Rgba.White);
        Of(looks.Header).ShouldBe(of14);
        Of(looks.SelectionLabel).ShouldBe(of14);
        Of(looks.Level).ShouldBe(of14);
        Of(looks.FirstLabel).ShouldBe(new Font("Aptos Narrow", 9.0, false, null));
        Of(looks.SecondLabel).ShouldBe(new Font("Aptos Narrow", 8.0, false, Rgba.Black));
        foreach (SlicerLook look in (SlicerLook[])[looks.Whole, looks.Header, looks.SecondLabel])
        {
            (look.Font.Underline, look.Font.Strike, look.Font.VertAlign).ShouldBe((UnderlineKind.None, false, VertAlignKind.Baseline));
        }

        // A size that the whole does not state stays the part's own.
        looks = Looks(Style with { Whole = Part(DxfFont.None with { Bold = true }) });
        ((SlicerLook[])[looks.Header, looks.SelectionLabel, looks.Level, looks.SecondLabel]).Select(Of).ShouldBe(
        [
            new Font("Aptos Narrow", 11.0, true, null),
            new Font("Aptos Narrow", 10.0, true, null),
            new Font("Aptos Narrow", 9.0, true, null),
            new Font("Aptos Narrow", 9.0, true, null),
        ]);

        static Font Of(SlicerLook look) => new(look.Font.Key.Family, look.Font.SizePt, look.Font.Key.Bold, look.Font.Color);
    }

    /// <summary>The rows are measured for the labels of Excel's own styles, bold ones too; the report says so of the others.</summary>
    [Fact]
    public void The_rows_of_other_fonts_and_sizes_are_worked_out()
    {
        DxfRecord bold = Part(DxfFont.None with { Bold = true });
        DxfRecord arial = Part(DxfFont.None with { Name = "Arial" });
        DxfRecord small = Part(DxfFont.None with { SizePt = 8.0 });
        Looks(Style).IsMeasured.ShouldBeTrue();
        Looks(Style with { Whole = bold }).IsMeasured.ShouldBeTrue();
        Looks(Style with { Header = arial }).IsMeasured.ShouldBeTrue();
        Looks(Style with { Header = Part(DxfFont.None with { SizePt = 29.0 }) }).IsMeasured.ShouldBeFalse();
        foreach (DxfRecord other in (DxfRecord[])[arial, small])
        {
            Looks(Style with { SelectionLabel = other }).IsMeasured.ShouldBeFalse();
            Looks(Style with { Level = other }).IsMeasured.ShouldBeFalse();
            Looks(Style with { FirstLabel = other }).IsMeasured.ShouldBeFalse();
            Looks(Style with { SecondLabel = other }).IsMeasured.ShouldBeFalse();
        }
    }

    /// <summary>
    /// The lines of a style: a part has one around it where its four sides are the same thin line, and the one under the
    /// header is the whole's.
    /// </summary>
    [Fact]
    public void A_part_has_a_line_around_it_where_its_sides_are_alike()
    {
        BorderEdge red = new(BorderStyle.Thin, Red);
        BorderEdge green = new(BorderStyle.Thin, Green);
        DxfBorder alike = new(red, red, red, red, null, null, null);
        Lines(alike).ShouldBe((5, 0), "the frame and the line under the header");
        Lines(alike with { Bottom = green }).ShouldBe((0, 0));
        Lines(alike with { Top = null }).ShouldBe((0, 0));
        Lines(alike with { Left = red with { Style = BorderStyle.Medium } }).ShouldBe((0, 0));
        foreach (BorderStyle style in (BorderStyle[])[BorderStyle.Medium, BorderStyle.Dashed, BorderStyle.Hair, BorderStyle.Double])
        {
            BorderEdge other = red with { Style = style };
            Lines(new DxfBorder(other, other, other, other, null, null, null)).ShouldBe((0, 0), style.ToString());
        }

        DxfBorder own = new(green, green, green, green, null, null, null);
        Lines(null, own).ShouldBe((0, 1), "a header has its own around it, and no line under it");
        Lines(alike, own).ShouldBe((5, 1));

        (int Red, int Green) Lines(DxfBorder? whole, DxfBorder? header = null)
        {
            List<IrOp> ops = Ops(Style with { Whole = Part(border: whole), Header = Part(border: header) });
            return (ops.OfType<IrLineOp>().Count(static op => op.Rgba == Red.Value), Outlines(ops, Green));
        }
    }

    [Fact]
    public void The_periods_have_the_fill_and_the_line_of_their_part()
    {
        BorderEdge red = new(BorderStyle.Thin, Red);
        BorderEdge green = new(BorderStyle.Thin, Green);
        List<IrOp> ops = Ops(Style with
        {
            SelectedBlock = Part(border: new DxfBorder(red, red, red, red, null, null, null)),
            UnselectedBlock = Part(fill: new DxfFill(PatternType.Solid, Green, Red)),
            SelectedGap = Part(border: new DxfBorder(green, green, green, green, null, null, null)),
        });

        Outlines(ops, Red).ShouldBe(3, "three months are selected");
        Outlines(ops, Green).ShouldBe(1, "one line around all of them");
        ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == Red.Value).ShouldBeGreaterThan(3);
        ops.OfType<IrFillRectOp>().ShouldNotContain(static op => op.Rgba == Green.Value);

        // A fill that states no second colour is white, and not left out.
        Ops(Style with { UnselectedBlock = Part(fill: new DxfFill(PatternType.Solid, Green, null)) })
            .OfType<IrFillRectOp>().Count(static op => op.Rect.H == TimelineRows.BlockHeight && op.Rgba == Rgba.White.Value)
            .ShouldBeGreaterThan(3);
    }

    /// <summary>
    /// The selection on the scroll bar is a light shade of the selected periods, and grey where these have no colour.
    /// The colours are read off Excel's pages.
    /// </summary>
    [Fact]
    public void The_selection_on_the_scroll_bar_is_a_light_shade_of_the_selected_periods()
    {
        Band(new DxfFill(PatternType.Solid, null, new Rgba(0x5B9BD5FF))).ShouldBe("D6E6F5");
        Band(new DxfFill(null, null, new Rgba(0x5B9BD5FF))).ShouldBe("D6E6F5");
        Band(null).ShouldBe("E6E6E6");
        Band(new DxfFill(PatternType.Solid, new Rgba(0x5B9BD5FF), null)).ShouldBe("E6E6E6");
        Band(new DxfFill(PatternType.DarkGrid, Rgba.Black, new Rgba(0x5B9BD5FF))).ShouldBe("E6E6E6");
        Band(new DxfFill(null, null, null, new Fill.Gradient(
            GradientType.Linear, 90.0, 0.0, 0.0, 0.0, 0.0, [new GradientStop(0.0, Red), new GradientStop(1.0, new Rgba(0x5B9BD5FF))])))
            .ShouldBe("D6E6F5", "the last colour of a gradient");

        static string Band(DxfFill? fill) => Ops(Style with { SelectedBlock = Part(fill: fill), SelectedGap = Part(fill: new DxfFill(null, null, Green)) })
            .OfType<IrFillRectOp>().Single(static op => op.Rect.H == 5.28).Rgba.ToString("X8", CultureInfo.InvariantCulture)[..6];
    }

    /// <summary>A selection may run on behind the last day of the axis. Behind that day there is nothing to be selected.</summary>
    [Fact]
    public void Nothing_is_selected_behind_the_end_of_the_axis()
    {
        Timeline year = Timeline(TimelineLevel.Months) with
        {
            End = new DateOnly(2026, 1, 1),
            ScrollPosition = new DateOnly(2025, 1, 1),
            Selection = new TimelineSelection(new DateOnly(2025, 11, 1), new DateOnly(2026, 6, 30)),
        };
        TimelineLooks looks = Looks(Style with
        {
            SelectedBlock = Part(fill: new DxfFill(PatternType.Solid, null, Red)),
            SelectedGap = Part(fill: new DxfFill(PatternType.Solid, null, Green)),
        });

        List<IrOp> ops = Draw(year, 700.0, looks);

        double november = ops.OfType<IrTextOp>().Single(static text => text.Unicode == "NOV").XPt;
        double december = ops.OfType<IrTextOp>().Single(static text => text.Unicode == "DEC").XPt;
        double end = december + (31.0 * (december - november) / 30.0);
        IrRect[] selected = [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rgba == Red.Value).Select(static op => op.Rect)];
        selected.Length.ShouldBe(2, "November and December");
        IrRect strip = ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == Green.Value).Rect;
        (strip.X + strip.W).ShouldBeInRange(selected[^1].X + selected[^1].W - 0.001, end);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(5.0)]
    [InlineData(20.0)]
    public void A_timeline_too_narrow_for_its_edges_is_drawn_all_the_same(double width) =>
        Texts(Timeline(TimelineLevel.Days) with { ScrollPosition = new DateOnly(2026, 1, 1) }, width).Count.ShouldBeLessThan(6);

    private static readonly Rgba Red = new(0xFF0000FF);

    private static readonly Rgba Green = new(0x00AA00FF);

    private static readonly TimelineStyle Style = new(null, null, null, null, null, null, null, null, null);

    private static DxfRecord Part(DxfFont? font = null, DxfFill? fill = null, DxfBorder? border = null) =>
        new(font, null, fill, border, null, null);

    private static SlicerStyles Styles(TimelineStyle style) => SlicerStyles.None with
    {
        Timelines = new Dictionary<string, TimelineStyle>(StringComparer.OrdinalIgnoreCase) { ["S"] = style },
    };

    private static TimelineLooks Looks(TimelineStyle style) => TimelineLooks.Of(Styles(style), "S");

    private static int Outlines(List<IrOp> ops, Rgba colour) => ops.OfType<IrStrokePathOp>().Count(op => op.Rgba == colour.Value);

    /// <summary>A timeline of months in a style of its own, with three of them selected.</summary>
    private static List<IrOp> Ops(TimelineStyle style) => Draw(
        Timeline(TimelineLevel.Months) with
        {
            ScrollPosition = new DateOnly(2026, 1, 1),
            Selection = new TimelineSelection(new DateOnly(2026, 3, 1), new DateOnly(2026, 5, 31)),
        },
        364.7,
        Looks(style));

    private static Timeline Timeline(TimelineLevel level) => new(
        "T",
        "Caption",
        level,
        level,
        ScrollPosition: null,
        Style: null,
        new DateOnly(2025, 1, 1),
        new DateOnly(2028, 1, 1),
        Selection: null);

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static List<IrTextOp> Texts(Timeline timeline, double width) =>
        [.. Draw(timeline, width, TimelineLooks.Of(SlicerStyles.None, null)).OfType<IrTextOp>()];

    private static List<IrOp> Draw(Timeline timeline, double width, TimelineLooks looks)
    {
        using var stage = TextStage.Create();
        SlicerTexts writer = Writer(stage);
        var where = ReportLocation.ForSheet("S");
        double perDay = TimelineDrawing.PerDay(timeline.Level, looks.SecondLabel.Font, writer, where);
        return [.. TimelineDrawing.Of(timeline, looks, perDay, new IrRect(Left, 36.0, width, 130.0), writer, where)];
    }

    private static SlicerTexts Writer(TextStage stage) => new(
        stage.Shaper,
        new CellFonts(CfTestRules.Styles(), stage.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
        new TextDecorator(stage.Report));

    private sealed record Font(string Family, double SizePt, bool Bold, Rgba? Color);
}
