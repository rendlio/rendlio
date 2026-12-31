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
        Upper("2026-01-31").ShouldBe(["JAN …", "FEB 2026"], "one day has it for the month, and the cut is behind the word");

        static IEnumerable<string> Upper(string scroll) =>
            Texts(Timeline(TimelineLevel.Days) with { ScrollPosition = Day(scroll) }, 364.7)
                .Select(static text => text.Unicode)
                .Where(static text => text.Contains("JAN", StringComparison.Ordinal) || text.Contains("FEB", StringComparison.Ordinal));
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

    [Theory]
    [InlineData(0.0)]
    [InlineData(5.0)]
    [InlineData(20.0)]
    public void A_timeline_too_narrow_for_its_edges_is_drawn_all_the_same(double width) =>
        Texts(Timeline(TimelineLevel.Days) with { ScrollPosition = new DateOnly(2026, 1, 1) }, width).Count.ShouldBeLessThan(6);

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

    private static List<IrTextOp> Texts(Timeline timeline, double width)
    {
        using var stage = TextStage.Create();
        var writer = new SlicerTexts(
            stage.Shaper,
            new CellFonts(CfTestRules.Styles(), stage.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new TextDecorator(stage.Report));
        return
        [
            .. TimelineDrawing.Of(
                    timeline,
                    TimelineLooks.Of(SlicerStyles.None, null),
                    new IrRect(Left, 36.0, width, 130.0),
                    writer,
                    ReportLocation.ForSheet("S"))
                .OfType<IrTextOp>(),
        ];
    }
}
