using System.Collections;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §4.8 on hand-built charts: what a data label says, how its box is set and where it stands beside its bar,
/// its point, its area or its slice.
/// </summary>
/// <remarks>
/// Every distance is transcribed from §4.8's table, not read from <c>ChartDefaults</c>. A label of one line of 10 pt
/// Carlito is a box 15.207 pt high — its line, and 1.5 pt over and under it — and 6 pt wider than its text, whose
/// baseline is 3.228 pt under the box's middle.
/// </remarks>
public sealed partial class ChartRendererTests
{
    private const double LabelHeight = Line10 + 3.0;

    private const double LabelBaseline = 3.228;

    /// <summary>What Excel writes for a chart whose labels nobody asked for: every flag is 0.</summary>
    private static readonly DataLabels Off = new(false, false, false, false, false, false, false, null, null, null, null);

    /// <summary>Labels of the values, told from the axis's numbers by their format.</summary>
    private static readonly DataLabels Values = Off with { ShowValue = true, NumberFormat = new NumberFormat("0.00", SourceLinked: false) };

    // ---------------------------------------------------------------- asked for ---

    /// <summary>
    /// §4.8: the <c>c:dLbls</c> Excel saves with every chart has all its flags at 0 and asks for nothing, and neither
    /// does a deleted one; one flag at 1 — a series', a plot's, a single point's or the one for cells — does.
    /// </summary>
    [Fact]
    public void Labels_are_drawn_where_a_flag_asks_for_them()
    {
        int Drawn(DataLabels? plot, DataLabels? series)
        {
            using var one = new ChartRendererTests();
            ChartSeries bars = Series(0, "one", [10.0, 20.0]) with { Labels = series, LabelRange = Texts("A", "B") };
            IReadOnlyList<IrOp> ops = one.Paint(Chart(ColumnPlot() with { Series = [bars], Labels = plot }, Axes()));
            int drawn = ops.OfType<IrTextOp>().Count(static op => op.Unicode is "10.00" or "20.00" or "A" or "B");
            CompatibilityReport report = one.Report();
            report.Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
            report.Features.Any(static entry => entry.Id == Features.F_CHT_DataLabels).ShouldBe(drawn > 0);
            if (drawn > 0)
            {
                Status(report, Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
            }

            return drawn;
        }

        Drawn(Off, null).ShouldBe(0);
        Drawn(null, Off).ShouldBe(0);
        Drawn(null, Values with { Deleted = true }).ShouldBe(0);
        Drawn(Values, null).ShouldBe(2);
        Drawn(Values, Off).ShouldBe(0, "a series' own element stands in place of the plot's");
        Drawn(null, Off with { ShowRange = true }).ShouldBe(2);
        Drawn(null, Off with { Points = [new PointLabel(1, Values)] }).ShouldBe(1);
        Drawn(null, Values with { Points = [new PointLabel(1, Off with { Deleted = true })] }).ShouldBe(1);
    }

    /// <summary>
    /// The parts of a label come in an order of their own, whatever order the file has its flags in, with a comma
    /// between them, or what the file says.
    /// </summary>
    [Theory]
    [InlineData(null, "cell, one, cat0, 10.00")]
    [InlineData("; ", "cell; one; cat0; 10.00")]
    [InlineData(" ", "cell one cat0 10.00")]
    public void A_labels_parts_are_cells_series_category_and_value(string? separator, string expected)
    {
        DataLabels all = Values with { ShowCategoryName = true, ShowSeriesName = true, ShowRange = true, Separator = separator };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = all, LabelRange = Texts("cell") };

        // Wide enough for a label of one line: it may be a fifth of the chart.
        IReadOnlyList<IrOp> ops = PaintIn(700.0, 240.0, Chart(ColumnPlot() with { Series = [series] }, Axes()));

        Text(ops, expected).ShouldNotBeNull();
    }

    /// <summary>A label's number goes through its own format, or its cell's; a section's colour is drawn.</summary>
    [Fact]
    public void A_labels_number_takes_its_own_format_and_else_the_cells()
    {
        ChartSeries series = Coded(Series(0, "one", [10.0, -20.0]), "0.0;[Red]0.0") with { Labels = Off with { ShowValue = true } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        Text(ops, "10.0").Rgba.ShouldBe(Rgba.Black.Value);
        Text(ops, "20.0").Rgba.ShouldBe(0xFF0000FFu);

        using var own = new ChartRendererTests();
        ops = own.Paint(Chart(ColumnPlot() with { Series = [series with { Labels = Values }] }, Axes()));
        Text(ops, "-20.00").Rgba.ShouldBe(Rgba.Black.Value);
    }

    // -------------------------------------------------------------------- bars ---

    /// <summary>
    /// A clustered bar's label stands 3 pt beyond its end by itself; 3 pt inside its end, 3 pt from its foot or in its
    /// middle where the file says so — and under a negative one the other way round.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("outEnd")]
    [InlineData("inEnd")]
    [InlineData("inBase")]
    [InlineData("ctr")]
    public void A_bars_label_stands_three_points_from_its_end(string? place)
    {
        ChartSeries series = Series(0, "one", [30.0, -20.0]) with { Labels = Values with { Position = place }, InvertIfNegative = false };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect[] bars = Rects(ops, Accent1);
        (string Text, double End, double Foot, double Out)[] sides =
        [
            ("30.00", bars[0].Y, bars[0].Y + bars[0].H, -1.0),
            ("-20.00", bars[1].Y + bars[1].H, bars[1].Y, 1.0),
        ];
        for (int at = 0; at < 2; at++)
        {
            (string text, double end, double foot, double outward) = sides[at];
            double off = outward * (3.0 + (LabelHeight / 2.0));
            double middle = place switch
            {
                "inEnd" => end - off,
                "inBase" => foot + off,
                "ctr" => (end + foot) / 2.0,
                _ => end + off,
            };
            IrTextOp label = Text(ops, text);
            label.YBaselinePt.ShouldBe(middle + LabelBaseline, 0.001, text);
            (label.XPt + (Advance(label) / 2.0)).ShouldBe(bars[at].X + (bars[at].W / 2.0), 0.001);
        }
    }

    /// <summary>Beside a horizontal bar it is the label's width that counts, with its 3 pt at each end of the text.</summary>
    [Fact]
    public void A_horizontal_bars_label_stands_beside_its_end()
    {
        ChartSeries series = Series(0, "one", [30.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { BarDir = BarDirection.Bar, Series = [series] }, Axes()));

        IrRect bar = Rects(ops, Accent1).ShouldHaveSingleItem();
        IrTextOp label = Text(ops, "30.00");
        label.XPt.ShouldBe(bar.X + bar.W + 3.0 + 3.0, 0.001);
        label.YBaselinePt.ShouldBe(bar.Y + (bar.H / 2.0) + LabelBaseline, 0.001);
    }

    /// <summary>A stacked bar's label stands in its middle by itself; <c>outEnd</c> is no place of a stack, and the report says so.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("outEnd", true)]
    public void A_stacked_bars_label_stands_in_its_middle(string? place, bool named)
    {
        ChartPlot plot = ColumnPlot() with { Grouping = Grouping.Stacked, Overlap = 100, Labels = Values with { Position = place } };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()));

        IrRect bar = Rects(ops, Accent2)[2];
        Text(ops, "25.00").YBaselinePt.ShouldBe(bar.Y + (bar.H / 2.0) + LabelBaseline, 0.001, "its own value, not the sum");
        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.DataLabelsApproximated).ShouldBe(named ? 1 : 0);
        Status(report, Features.F_CHT_DataLabels).ShouldBe(named ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    /// <summary>A label that would leave the chart is moved back inside it.</summary>
    [Fact]
    public void A_label_is_kept_inside_the_chart()
    {
        ChartSeries series = Series(0, "one", [30.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(
            ColumnPlot() with { Series = [series] },
            [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(0.0, 30.0, null, false) }]));

        // The bar is as high as the plot, whose top is 11 pt under the chart's: too little for a label and its 3 pt.
        Text(ops, "30.00").YBaselinePt.ShouldBe(FrameTop + (LabelHeight / 2.0) + LabelBaseline, 0.001);
    }

    /// <summary>A label is no wider than a fifth of its chart: it wraps at its words, and a longer word is broken.</summary>
    [Fact]
    public void A_label_wraps_at_a_fifth_of_the_chart()
    {
        ChartSeries series = Series(0, "a name of several words and Donaudampfschifffahrt", [10.0]) with { Labels = Off with { ShowSeriesName = true, Position = "ctr" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrTextOp[] lines = [.. ops.OfType<IrTextOp>().Where(static op => Number(op.Unicode) is null && op.Unicode != "cat0")];
        lines.Length.ShouldBeGreaterThan(3);
        lines.ShouldAllBe(static line => line.Glyphs.Sum(static glyph => glyph.AdvPt) <= (0.2 * 360.0) - 6.0);
        string.Concat(lines.Select(static line => line.Unicode).SelectMany(static text => text.Where(static c => c != ' ')))
            .ShouldBe("anameofseveralwordsandDonaudampfschifffahrt");

        // Centred on each other, a line apart, about the middle of the bar.
        IrRect bar = Rects(ops, Accent1).ShouldHaveSingleItem();
        lines.ShouldAllBe(line => Math.Abs(line.XPt + (Advance(line) / 2.0) - bar.X - (bar.W / 2.0)) < 0.001);
        (lines[1].YBaselinePt - lines[0].YBaselinePt).ShouldBe(Line10, 0.001);
        ((lines[0].YBaselinePt + lines[^1].YBaselinePt) / 2.0).ShouldBe(bar.Y + (bar.H / 2.0) + LabelBaseline, 0.001);
    }

    /// <summary>
    /// A label is no higher than half its chart either (Excel 16.0.20625, 2027-01-01): the last line that it has room for
    /// ends with an ellipsis, after as many whole words as leave room for it. A text that may leave its box is drawn whole,
    /// and one that is clipped has no ellipsis.
    /// </summary>
    [Theory]
    [InlineData(null, 9, true)]
    [InlineData("ellipsis", 9, true)]
    [InlineData("clip", 9, false)]
    [InlineData("overflow", 30, false)]
    public void A_label_is_cut_at_half_the_height_of_the_chart(string? overflow, int expected, bool ends)
    {
        string text = string.Join(' ', Enumerable.Range(10, 60).Select(static at => $"word{at}"));
        IrTextOp[] lines = LinesOf(text, new TextBody(0.0, null, NoWrap: false, overflow));

        lines.Length.ShouldBe(expected);
        lines.ShouldAllBe(static line => Advance(line) <= (0.2 * 360.0) - 6.0);
        lines.Select(static line => line.Unicode.EndsWith('…')).ShouldBe([.. Enumerable.Repeat(false, expected - 1), ends]);
        string drawn = string.Join(' ', lines.Select(static line => line.Unicode.TrimEnd('…').Trim()));
        text.ShouldStartWith(drawn);
        (drawn == text || text[drawn.Length] == ' ').ShouldBeTrue("whole words");
    }

    /// <summary>A label whose own text says nothing about what leaves its box goes by its series (measured).</summary>
    [Theory]
    [InlineData(null, "clip", 9, false)]
    [InlineData(null, "overflow", 30, false)]
    [InlineData("ellipsis", "overflow", 9, true)]
    public void What_leaves_a_label_goes_by_the_series_where_its_own_text_is_silent(string? own, string ofTheSeries, int expected, bool ends)
    {
        string text = string.Join(' ', Enumerable.Range(10, 60).Select(static at => $"word{at}"));
        IrTextOp[] lines = LinesOf(text, new TextBody(null, null, NoWrap: false, own), new TextBody(0.0, null, NoWrap: false, ofTheSeries));

        lines.Length.ShouldBe(expected);
        lines[^1].Unicode.EndsWith('…').ShouldBe(ends);
    }

    /// <summary>On its side a label is as wide and as high as any other, so that its lines are half the chart long.</summary>
    [Theory]
    [InlineData(-90.0, null, 5)]
    [InlineData(90.0, null, 5)]
    [InlineData(90.0, "overflow", 20)]
    public void The_lines_of_a_label_on_end_are_half_the_chart_long(double turn, string? overflow, int expected)
    {
        string text = string.Join(' ', Enumerable.Range(10, 60).Select(static at => $"word{at}"));
        DataLabels own = Off with { Link = Texts(text), Body = new TextBody(turn, null, NoWrap: false, overflow), Position = "ctr", Fill = Solid(Rgba.FromRgb(1, 2, 3)) };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IrRect box = Rects(Paint(Chart(ColumnPlot() with { Series = [series] }, Axes())), 0x010203FFu).ShouldHaveSingleItem();

        box.W.ShouldBe((expected * Line10) + 3.0, 0.001);
        box.H.ShouldBeInRange(100.0, 120.0);
    }

    /// <summary>
    /// The ellipsis stands at the last letter of the last line, in the place of the blanks where the text goes on (measured).
    /// A line that holds nothing but blanks has it alone, and a word too long for it is cut.
    /// </summary>
    [Theory]
    [InlineData("WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW", "WWWWWW…")]
    [InlineData("end\nend\nend\nend\nend\nend\nend\nend\nend\nend", "end…")]
    [InlineData("first\n\n\n\n\n\n\n\n\n\n\nlast", "…")]
    [InlineData("on WWWWWWW on WWWWWWW on WWWWWWW on WWWWWWW on WWWWWWW on WWWWWWW", "on…")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\nii  WWWWWW\nlast", "ii…")]
    [InlineData("first\n\n\n\n\n\n\n\n \nlast", "…")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\n  iiWWWWWW\nlast", "…")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\n iiWWWWWW\nlast", "…")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\n WWWWW\nlast", " WWWWW…")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\n WWWWWWW\nlast", "…")]
    public void The_ellipsis_stands_where_the_text_was_cut(string text, string expected) =>
        LinesOf(text, null)[^1].Unicode.ShouldBe(expected);

    /// <summary>What was cut off a line takes no room: the line stands in the middle of the others, and the box is as wide as what is drawn.</summary>
    [Theory]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\nii WWWWWW\nlast", "ii…")]
    [InlineData("1\n\n\n\n\n\n\n\n\n\nlast", "…")]
    public void A_cut_line_is_as_wide_as_what_is_left_of_it(string text, string last)
    {
        DataLabels own = Off with { Link = Texts(text), Position = "ctr", Fill = Solid(Rgba.FromRgb(1, 2, 3)) };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        IrTextOp[] lines = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode != "cat0")];
        lines[^1].Unicode.ShouldBe(last);
        IrRect box = Rects(ops, 0x010203FFu).ShouldHaveSingleItem();
        box.W.ShouldBe(lines.Max(Advance) + 6.0, 0.001);
        lines.ShouldAllBe(line => Math.Abs(line.XPt + (Advance(line) / 2.0) - box.X - (box.W / 2.0)) < 0.001);
    }

    /// <summary>The ellipsis looks like the letter before it, and not like the words it stands for.</summary>
    [Fact]
    public void The_ellipsis_looks_like_the_letter_before_it()
    {
        static TextProps In(Rgba colour) => new(null, 10.0, null, null, colour, null, false, false);
        DataLabels own = Off with
        {
            Runs = [new ChartTextRun("1\n2\n3\n4\n5\n6\n7\n8\nii", In(Rgba.FromRgb(200, 0, 0))), new ChartTextRun(" WWWWWW\nlast", In(Rgba.FromRgb(0, 0, 200)))],
            Position = "ctr",
        };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IrTextOp last = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]))
            .OfType<IrTextOp>().Last(static op => op.Unicode != "cat0");

        last.Unicode.ShouldBe("ii…");
        last.Rgba.ShouldBe(0xC80000FFu);
    }

    /// <summary>Each line takes the height of its own letters: of 10, 20 and 10 pt two lines stand in the room of three and a half of 10.</summary>
    [Fact]
    public void A_line_of_larger_letters_takes_more_of_the_room()
    {
        static ChartTextRun Of(string text, double sizePt) => new(text, new TextProps(null, sizePt, null, null, null, null, false, false));
        DataLabels own = Off with
        {
            Runs = [Of("one\n", 10.0), Of("two\n", 20.0), Of("three\n", 10.0), Of("four", 10.0)],
            Position = "ctr",
            Size = new ManualLayout(null, null, null, 0.5, ((3.5 * Line10) + 3.0) / 240.0, null, null, null, null),
        };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]))
            .OfType<IrTextOp>().Where(static op => op.Unicode != "cat0").Select(static op => op.Unicode).ShouldBe(["one", "two…"]);
    }

    /// <summary>A label of a stated size has the lines that stand in it between its edges, and one line in every size.</summary>
    [Theory]
    [InlineData(3.2, 3)]
    [InlineData(2.8, 2)]
    [InlineData(0.2, 1)]
    public void A_label_of_a_stated_size_has_the_lines_that_fit_it(double roomInLines, int expected)
    {
        double high = ((roomInLines * Line10) + 3.0) / 240.0;
        DataLabels own = Off with { Link = Texts("one\ntwo\nthree\nfour"), Position = "ctr", Size = new ManualLayout(null, null, null, 0.5, high, null, null, null, null) };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        ops.OfType<IrTextOp>().Count(static op => op.Unicode != "cat0").ShouldBe(expected);
    }

    /// <summary>Excel breaks the lines of a slanted label otherwise, by no rule found; the report says so where there are several.</summary>
    [Theory]
    [InlineData("a text of some words in more than one line", -45.0, true)]
    [InlineData("short", -45.0, false)]
    [InlineData("a text of some words in more than one line", -90.0, false)]
    public void A_slanted_label_of_several_lines_is_reported(string text, double turn, bool isToldOf)
    {
        LinesOf(text, new TextBody(turn, null, NoWrap: false)).ShouldBeEmpty("a turned text is drawn as outlines");

        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(isToldOf ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    /// <summary>
    /// A label that is linked to cells is what they show and nothing else, a blank between two of them, whatever its flags say;
    /// with no text it is not there.
    /// </summary>
    [Theory]
    [InlineData("Feb 20 kg", "Feb 20 kg")]
    [InlineData("Feb||20 kg", "Feb 20 kg")]
    [InlineData("", null)]
    [InlineData("  ", null)]
    public void A_linked_label_is_the_text_of_its_cells(string cells, string? expected)
    {
        DataLabels own = Off with { Link = Texts(cells.Split('|')) };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(expected is null ? ["cat0"] : [expected, "cat0"], ignoreOrder: true);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A copy of many cells that many labels and fields share is looked through once, and a long one no further than a label can
    /// show. What stands behind such a text is not looked at.
    /// </summary>
    [Fact]
    public void The_cells_of_many_labels_and_fields_are_joined_once()
    {
        var sparse = new CountedPoints(5000, static at => at == 4999 ? "ok" : string.Empty);
        var wordy = new CountedPoints(100_000, static at => $"text {at}");
        var behind = new CountedPoints(10, static _ => "never");
        DataRef shared = Of(sparse);
        DataLabels fields = Off with { Runs = [.. Enumerable.Repeat(Field(shared), 200), Field(Of(wordy)), Field(Of(behind))] };
        DataLabels linked = Off with { Link = shared };
        ChartSeries series = Series(0, "one", [.. Enumerable.Repeat(10.0, 40)]) with { Labels = linked with { Points = [new PointLabel(0, fields)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "ok").ShouldBeGreaterThan(39, "one of every linked label, and those of the fields");
        sparse.Read.ShouldBe(5000);
        wordy.Read.ShouldBeInRange(500, 2000);
        behind.Read.ShouldBe(0);

        static DataRef Of(CountedPoints points) => new(true, false, false, points.Count, null, points);
        static ChartTextRun Field(DataRef cells) => new("[CELLREF]", null) { Field = "CELLREF", Cells = cells };
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "a")]
    [InlineData(2, "ab")]
    [InlineData(4, "ab c")]
    [InlineData(5, "ab cd")]
    [InlineData(99, "ab cd")]
    public void A_copy_of_cells_is_joined_up_to_so_many_characters(int most, string expected) =>
        Texts("ab", string.Empty, "cd").Joined(most).ShouldBe(expected);

    /// <summary>A field of a label's text that names a cell is what the cell shows; without one it is what the file has in its place.</summary>
    [Theory]
    [InlineData(true, "Half: 15")]
    [InlineData(false, "Half: [CELLREF]")]
    public void A_field_that_names_a_cell_is_its_text(bool hasCell, string expected)
    {
        DataLabels own = Off with
        {
            Runs = [new ChartTextRun("Half: ", null), new ChartTextRun("[CELLREF]", null) { Field = "CELLREF", Cells = hasCell ? Texts("15") : null }],
        };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        string.Concat(ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain(expected);
    }

    /// <summary>
    /// A chart whose labels name cells of which it holds no copy says so, where such a label is asked for: in a workbook that
    /// is not calculated there is nothing else to take the text from.
    /// </summary>
    [Theory]
    [InlineData("range", true)]
    [InlineData("range of one point", true)]
    [InlineData("field of the range", true)]
    [InlineData("linked", true)]
    [InlineData("field", true)]
    [InlineData("not asked for", false)]
    [InlineData("deleted", false)]
    public void Labels_of_cells_without_a_copy_are_reported(string what, bool isToldOf)
    {
        DataRef none = Texts() with { HasCache = false, Reference = "S!$A$1" };
        DataLabels own = Off with { ShowValue = true };
        DataLabels Point(DataLabels label) => Values with { Points = [new PointLabel(0, label)] };
        DataLabels labels = what switch
        {
            "range" => Off with { ShowRange = true },
            "range of one point" => Off with { Points = [new PointLabel(0, Off with { ShowRange = true })] },
            "field of the range" => Point(own with { Runs = [new ChartTextRun("[CELLRANGE]", null) { Field = "CELLRANGE" }] }),
            "field" => Point(own with { Runs = [new ChartTextRun("[CELLREF]", null) { Field = "CELLREF", Cells = none }] }),
            "linked" => Point(own with { Link = none }),
            "deleted" => Point(own with { Link = none, Deleted = true }),
            _ => Values,
        };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = labels, LabelRange = what.Contains("range", StringComparison.Ordinal) || what == "not asked for" ? none : null };

        Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(isToldOf ? FeatureStatus.Approximated : FeatureStatus.Rendered);
    }

    /// <summary>
    /// What a <c>c:dLbl</c> is silent about it takes from the rest; its box's fill and edge are drawn, and its layout
    /// moves it by a part of the chart.
    /// </summary>
    [Fact]
    public void A_points_own_label_moves_by_its_layout_and_has_its_box_drawn()
    {
        var fill = Rgba.FromRgb(0xFF, 0xFF, 0x99);
        DataLabels own = Off with
        {
            ShowValue = true,
            Layout = new ManualLayout(null, 0.1, -0.05, null, null, null, null, null, null),
            Fill = Solid(fill),
            Line = new LineStyle(Rgba.Black, 0.75, NoLine: false, UnappliedTransforms: false, SubstitutedSystemColor: false),
        };
        ChartSeries series = Series(0, "one", [10.0, 20.0, 30.0]) with { Labels = Values with { Points = [new PointLabel(1, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect bar = Rects(ops, Accent1)[1];
        IrTextOp label = Text(ops, "20.00");
        (label.XPt + (Advance(label) / 2.0)).ShouldBe(bar.X + (bar.W / 2.0) + 36.0, 0.001);
        label.YBaselinePt.ShouldBe(bar.Y - 3.0 - (LabelHeight / 2.0) - 12.0 + LabelBaseline, 0.001);

        IrRect box = Rects(ops, fill.Value).ShouldHaveSingleItem();
        box.W.ShouldBe(Advance(label) + 6.0, 0.001);
        box.H.ShouldBe(LabelHeight, 0.001);
        box.X.ShouldBe(label.XPt - 3.0, 0.001);
    }

    /// <summary>A layout in <c>edge</c> mode is where the label's box begins, from the chart's own corner.</summary>
    [Fact]
    public void A_label_laid_out_from_the_charts_edge_stands_there()
    {
        DataLabels own = Values with { Layout = new ManualLayout(null, 0.6, 0.25, null, null, LayoutMode.Edge, LayoutMode.Edge, null, null) };
        ChartSeries series = Series(0, "one", [10.0, 20.0, 30.0]) with { Labels = Values with { Points = [new PointLabel(1, own)] } };

        IrTextOp label = Text(Paint(Chart(ColumnPlot() with { Series = [series] }, Axes())), "20.00");

        label.XPt.ShouldBe(FrameLeft + (0.6 * 360.0) + 3.0, 0.001);
        label.YBaselinePt.ShouldBe(FrameTop + (0.25 * 240.0) + (LabelHeight / 2.0) + LabelBaseline, 0.001);
    }

    /// <summary>A label's own text has fields the engine fills in: the value as the point has it now, a cell's text.</summary>
    [Fact]
    public void A_labels_own_text_has_its_fields_filled_in()
    {
        DataLabels own = Off with
        {
            ShowValue = true,
            Runs =
            [
                new ChartTextRun("[VALUE]", null) { Field = "VALUE" },
                new ChartTextRun(" of ", null),
                new ChartTextRun("[CELL]", null) { Field = "CELLRANGE" },
            ],
        };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] }, LabelRange = Texts("all") };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        string.Concat(ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldContain("10 of all");
    }

    /// <summary>A label's turn is its own: one on end is as high as its text is long.</summary>
    [Fact]
    public void A_label_on_end_stands_by_its_length()
    {
        DataLabels turned = Values with { TxPr = new TextProps(null, null, null, null, null, -90.0, false, false), Fill = Solid(Rgba.FromRgb(1, 2, 3)) };
        ChartSeries series = Series(0, "one", [10.0, 30.0]) with { Labels = turned };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect bar = Rects(ops, Accent1)[0];
        IrRect box = Rects(ops, 0x010203FFu)[0];
        box.W.ShouldBe(LabelHeight, 0.001);
        box.H.ShouldBeGreaterThan(LabelHeight + 5.0);
        (box.Y + box.H).ShouldBe(bar.Y - 3.0, 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>The legend's sample beside a label stands left of its box.</summary>
    [Fact]
    public void A_legend_key_stands_left_of_its_label()
    {
        ChartSeries series = Series(0, "one", [30.0]) with { Labels = Values with { ShowLegendKey = true, Position = "ctr" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrRect[] rects = Rects(ops, Accent1);
        rects.Length.ShouldBe(2, "the bar and the sample");
        rects[1].W.ShouldBe(5.5, 1e-9);
        (rects[1].X + rects[1].W).ShouldBeLessThan(Text(ops, "30.00").XPt - 3.0);
    }

    // ---------------------------------------------------------- points and areas ---

    /// <summary>
    /// A point's label stands right of it, 3 pt from where a marker of the series ends — also where the series draws
    /// none; and over it, under it, left of it or on it where the file says so.
    /// </summary>
    [Theory]
    [InlineData(null, 8, 1.0, 0.0)]
    [InlineData("r", 8, 1.0, 0.0)]
    [InlineData("l", 8, -1.0, 0.0)]
    [InlineData("t", 8, 0.0, -1.0)]
    [InlineData("b", 8, 0.0, 1.0)]
    [InlineData("ctr", 8, 0.0, 0.0)]
    [InlineData("r", null, 1.0, 0.0)]
    public void A_points_label_stands_three_points_from_its_marker(string? place, int? size, double across, double down)
    {
        var marker = new Marker(size is null ? "none" : "square", size, null, null);
        ChartSeries series = Line(0, "one", [10.0, 20.0, 30.0], marker) with { Labels = Values with { Position = place } };

        IReadOnlyList<IrOp> ops = Paint(Chart(LinePlot(series), Axes()));

        double[] point = Polylines(ops, Accent1).ShouldHaveSingleItem().Path[1].Args;
        IrTextOp label = Text(ops, "20.00");
        double off = 3.0 + ((size ?? 5) / 2.0);
        (label.XPt + (Advance(label) / 2.0)).ShouldBe(point[0] + (across * (off + 3.0 + (Advance(label) / 2.0))), 0.001);
        label.YBaselinePt.ShouldBe(point[1] + (down * (off + (LabelHeight / 2.0))) + LabelBaseline, 0.001);
    }

    /// <summary>An area's labels stand half-way between its two edges; the series' name alone is written once, in the middle.</summary>
    [Fact]
    public void An_areas_labels_stand_in_the_middle_of_its_band()
    {
        ChartPlot plot = AreaPlot(
            Sparse(0, "under", [10.0, 20.0, 10.0]),
            Sparse(1, "over", [20.0, 20.0, 20.0]) with { Labels = Values }) with
        {
            Grouping = Grouping.Stacked,
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, [Axes()[0], Axes()[1] with { CrossBetween = CrossBetween.Between }]));

        // 0 … 45: between 20 and 40 in the middle, and between 10 and 30 beside it.
        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode == "20.00")];
        labels.Select(op => ValueAt(ops, op.YBaselinePt - LabelBaseline)).ShouldBe([20.0, 30.0, 20.0], 0.01);

        using var named = new ChartRendererTests();
        ops = named.Paint(Chart(plot with { Series = [plot.Series[0], plot.Series[1] with { Labels = Off with { ShowSeriesName = true } }] }, Axes()));
        IrTextOp name = Text(ops, "over");
        IrRect rect = PlotRect(ops);
        (name.XPt + (Advance(name) / 2.0)).ShouldBe(rect.X + (rect.W / 2.0), 0.001);
    }

    /// <summary>What a scatter's label calls a category is the point's x.</summary>
    [Fact]
    public void A_scatters_label_names_its_x()
    {
        ChartSeries series = ScatterSeriesOf(0, [1.5, 2.5], [3, 4], Symbol("square")) with { Labels = Values with { ShowCategoryName = true } };

        IReadOnlyList<IrOp> ops = Paint(ScatterChart([ScatterPlotOf(ScatterStyle.Marker, series)]));

        Text(ops, "2.5, 4.00").ShouldNotBeNull();
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>More categories than the axis has points of length: every n-th has a label, and W4013 says so.</summary>
    [Fact]
    public void Labels_closer_than_a_point_are_thinned_and_named()
    {
        ChartSeries series = Series(0, "one", [.. Enumerable.Repeat(1.0, 2000)]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "1.00").ShouldBeInRange(200, 360);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.DataLabelsApproximated).ShouldBe(1);
    }

    /// <summary>The same for the slices of a pie and for the points of a scatter: neighbours in one place have one label.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Labels_in_one_place_are_one(bool pie)
    {
        double[] ones = [.. Enumerable.Repeat(1.0, 1500)];
        ChartSpace chart = pie
            ? Chart(PiePlot(PieSeries(0, "share", ones) with { Labels = Values }))
            : ScatterChart([ScatterPlotOf(ScatterStyle.Marker, ScatterSeriesOf(0, [.. ones.Select(static one => (double?)one)], [.. ones.Select(static one => (double?)one)], null) with { Labels = Values })]);

        IReadOnlyList<IrOp> ops = Paint(chart);

        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "1.00").ShouldBeInRange(1, pie ? 700 : 1);
        Report().Warnings.Count(static warning => warning.Code == ChartWarnings.DataLabelsApproximated).ShouldBe(1);
    }

    // -------------------------------------------------------------------- pies ---

    /// <summary>
    /// Labels that may stand outside cost a pie a sixteenth of the chart's shorter side of its radius; labels in the
    /// middle or inside the end cost it nothing.
    /// </summary>
    [Theory]
    [InlineData(null, 15.0)]
    [InlineData("bestFit", 15.0)]
    [InlineData("outEnd", 15.0)]
    [InlineData("inEnd", 0.0)]
    [InlineData("ctr", 0.0)]
    public void Labels_round_a_pie_make_it_smaller(string? place, double less)
    {
        ChartSeries series = PieSeries(0, "share", [30.0, 20.0, 50.0]);
        double plain = RadiusOf(Paint(Chart(PiePlot(series))));

        using var labelled = new ChartRendererTests();
        double radius = RadiusOf(labelled.Paint(Chart(PiePlot(series with { Labels = Values with { Position = place } }))));

        (plain - radius).ShouldBe(less, 0.001);
    }

    /// <summary>
    /// A pie's label in its slice's middle is half-way out along the slice's middle line; a category and its share
    /// alone stand on two lines, and the share is of the whole.
    /// </summary>
    [Fact]
    public void A_slices_label_has_its_category_over_its_share()
    {
        DataLabels labels = Off with { ShowCategoryName = true, ShowPercent = true, Position = "ctr" };
        ChartSeries series = PieSeries(0, "share", [1.0, 1.0, 2.0]) with { Labels = labels };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        // The last slice is the left half: its middle line points left.
        double radius = RadiusOf(ops);
        double[] centre = ops.OfType<IrFillPathOp>().First().Path[0].Args;
        IrTextOp name = Text(ops, "cat2");
        IrTextOp share = Text(ops, "50%");
        (name.XPt + (Advance(name) / 2.0)).ShouldBe(centre[0] - (radius / 2.0), 0.001);
        (share.YBaselinePt - name.YBaselinePt).ShouldBe(Line10, 0.001);
        ((share.YBaselinePt + name.YBaselinePt) / 2.0).ShouldBe(centre[1] + LabelBaseline, 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// The percentages of a pie add up to a hundred in the format <c>0%</c> and in no other: each row is what Excel wrote.
    /// </summary>
    [Theory]
    [InlineData(null, new[] { 199390.0, 242166.0, 193328.0, 159573.0 }, "25% 31% 24% 20%")]
    [InlineData("0%", new[] { 199390.0, 242166.0, 193328.0, 159573.0 }, "25% 31% 24% 20%")]
    [InlineData("0 %", new[] { 199390.0, 242166.0, 193328.0, 159573.0 }, "25 % 30 % 24 % 20 %")]
    [InlineData("0.0%", new[] { 1.0, 1.0, 1.0 }, "33.3% 33.3% 33.3%")]
    [InlineData(null, new[] { 1.0, 1.0, 1.0 }, "34% 33% 33%")]
    [InlineData(null, new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, "16% 16% 17% 17% 17% 17%")]
    [InlineData(null, new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, "15% 15% 14% 14% 14% 14% 14%")]
    [InlineData(null, new[] { 2.0, 2.0, 2.0, 1.0 }, "28% 29% 29% 14%")]
    [InlineData(null, new[] { 1.0, 1.0, 1.0, 3.0, 3.0, 3.0, 3.0 }, "6% 7% 7% 20% 20% 20% 20%")]
    public void Percentages_add_up_to_a_hundred(string? code, double[] values, string expected)
    {
        DataLabels labels = Off with
        {
            ShowPercent = true,
            Position = "outEnd",
            NumberFormat = code is null ? null : new NumberFormat(code, SourceLinked: false),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(PieSeries(0, "share", values) with { Labels = labels })));

        string.Join(' ', ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldBe(expected);
    }

    /// <summary>
    /// A best-fit label stands inside its slice, its farthest corner 4 pt inside the circle, where the slice holds it,
    /// and else outside; both are named, because Excel moves the one by some points and spreads the other (Open 17).
    /// </summary>
    [Fact]
    public void A_best_fit_label_stands_inside_a_slice_that_holds_it()
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 1.0, 49.0]) with { Labels = Values };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        double radius = RadiusOf(ops);
        double[] centre = ops.OfType<IrFillPathOp>().First().Path[0].Args;
        double Farthest(string text) => Corners(Text(ops, text)).Max(corner => Math.Sqrt(Math.Pow(corner.X - centre[0], 2) + Math.Pow(corner.Y - centre[1], 2)));
        Farthest("50.00").ShouldBe(radius - 4.0, 0.01);
        Farthest("49.00").ShouldBe(radius - 4.0, 0.01);
        Corners(Text(ops, "1.00")).ShouldAllBe(corner => Math.Sqrt(Math.Pow(corner.X - centre[0], 2) + Math.Pow(corner.Y - centre[1], 2)) > radius);

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning => warning.Code == ChartWarnings.DataLabelsApproximated).ShouldBe(1, "once a chart");
        FeatureEntry entry = report.Features.Single(static one => one.Id == Features.F_CHT_DataLabels);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldNotBeNull().ShouldContain("by no rule found");
    }

    /// <summary>
    /// Beside the pie a label's near edge is on a circle a twentieth wider, 0.3 pt off it; at the very side it stands at
    /// the height of its slice's middle.
    /// </summary>
    [Fact]
    public void A_label_outside_a_pie_is_a_twentieth_of_the_radius_off_it()
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]) with { Labels = Values with { Position = "outEnd" } };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        double radius = RadiusOf(ops);
        double[] centre = ops.OfType<IrFillPathOp>().First().Path[0].Args;
        IrTextOp[] labels = [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode == "50.00")];
        (labels[0].XPt - 3.0).ShouldBe(centre[0] + (1.05 * radius) + 0.3, 0.001);
        (labels[1].XPt + Advance(labels[1]) + 3.0).ShouldBe(centre[0] - (1.05 * radius) - 0.3, 0.001);
        labels.ShouldAllBe(op => Math.Abs(op.YBaselinePt - centre[1] - LabelBaseline) < 0.001);
        Status(Report(), Features.F_CHT_DataLabels).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// A leader line goes from the middle of a slice's arc to a label that was moved away from it, the last 4.5 pt of
    /// it level; a label where it belongs has none.
    /// </summary>
    [Theory]
    [InlineData(0.0, false)]
    [InlineData(0.15, true)]
    public void A_leader_line_goes_to_a_label_that_was_moved(double moved, bool drawn)
    {
        DataLabels own = Values with { Position = "outEnd", Layout = new ManualLayout(null, moved, 0.0, null, null, null, null, null, null) };
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]) with
        {
            Labels = Values with { Position = "outEnd", ShowLeaderLines = true, Points = [new PointLabel(0, own)] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(PiePlot(series)));

        IrStrokePathOp[] leaders = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path.Count == 3 && op.Path.All(static seg => seg.Cmd is 'M' or 'L'))];
        leaders.Length.ShouldBe(drawn ? 1 : 0);
        if (drawn)
        {
            double radius = RadiusOf(ops);
            double[] centre = ops.OfType<IrFillPathOp>().First().Path[0].Args;
            IrTextOp label = ops.OfType<IrTextOp>().First(static op => op.Unicode == "50.00");
            leaders[0].Path[0].Args.ShouldBe([centre[0] + radius, centre[1]], 0.001);
            leaders[0].Path[2].Args.ShouldBe([label.XPt - 3.0, centre[1]], 0.001);
            leaders[0].Path[1].Args.ShouldBe([label.XPt - 3.0 - 4.5, centre[1]], 0.001);
        }
    }

    /// <summary>
    /// Beside anything but a pie a leader line goes to a label the file moves, from the end of its bar or from its
    /// point: with a knee to one beside it, straight to the edge of one over it. A label at its own place has none,
    /// nor has one the file moves onto its own bar.
    /// </summary>
    [Theory]
    [InlineData(0.2, -0.2, 3)]
    [InlineData(0.0, -0.3, 2)]
    [InlineData(0.0, 0.4, 0)]
    [InlineData(0.01, 0.0, 0)]
    public void A_leader_line_goes_from_a_bars_end_to_its_moved_label(double across, double down, int vertices)
    {
        DataLabels own = Values with { Layout = new ManualLayout(null, across, down, null, null, null, null, null, null) };
        ChartSeries series = Series(0, "one", [10.0, 20.0, 15.0, 25.0]) with
        {
            Labels = Values with { ShowLeaderLines = true, Points = [new PointLabel(1, own)] },
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, Axes()));

        IrStrokePathOp[] leaders = [.. ops.OfType<IrStrokePathOp>().Where(static op => op.Path.All(static seg => seg.Cmd is 'M' or 'L'))];
        leaders.Length.ShouldBe(vertices > 0 ? 1 : 0);
        if (vertices > 0)
        {
            IrRect bar = Rects(ops, Accent1)[1];
            IrTextOp label = Text(ops, "20.00");
            double middle = label.YBaselinePt - LabelBaseline;
            leaders[0].Path.Count.ShouldBe(vertices);
            leaders[0].Path[0].Args.ShouldBe([bar.X + (bar.W / 2.0), bar.Y], 0.001);
            leaders[0].Path[^1].Args.ShouldBe(
                vertices == 3 ? [label.XPt - 3.0, middle] : [label.XPt + (Advance(label) / 2.0), middle + (LabelHeight / 2.0)],
                0.001);
        }
    }

    // ----------------------------------------------------------- what an exploded slice does ---

    /// <summary>
    /// §3.3: a point's own explosion moves its slice out by that part of the radius, along its middle, and leaves the
    /// radius and the other slices alone; it stops where the slice would leave the chart.
    /// </summary>
    [Theory]
    [InlineData(10, 0.10)]
    [InlineData(400, double.NaN)]
    public void An_exploded_slice_moves_by_a_part_of_the_radius_and_stops_at_the_charts_edge(int explosion, double part)
    {
        ChartSeries series = PieSeries(0, "share", [50.0, 50.0]);
        double plain = RadiusOf(Paint(Chart(PiePlot(series))));

        using var exploded = new ChartRendererTests();
        IReadOnlyList<IrOp> ops = exploded.Paint(Chart(PiePlot(series with { Points = [new DataPoint(0, Fill: null, Line: null, Marker: null, Explosion: explosion)] })));

        RadiusOf(ops).ShouldBe(plain, 1e-9);
        double[][] centres = [.. ops.OfType<IrFillPathOp>().Select(static op => op.Path[0].Args)];
        double moved = centres[0][0] - centres[1][0];
        centres[0][1].ShouldBe(centres[1][1], 1e-9);
        moved.ShouldBe(double.IsNaN(part) ? FrameRight - centres[1][0] - plain : part * plain, 0.01);
        exploded.Report().Warnings.ShouldNotContain(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------- reading ---

    private static DataRef Texts(params string[] texts) => new(
        true,
        false,
        false,
        texts.Length,
        null,
        [.. texts.Select(static (text, at) => new CachePoint(at, null, text, null))]);

    /// <summary>A label whose cells the file holds no copy of shows what its flags ask for, and is no empty one.</summary>
    [Fact]
    public void A_linked_label_without_a_copy_shows_what_its_flags_say()
    {
        DataLabels own = Off with { ShowValue = true, Link = Texts() with { HasCache = false, Reference = "S!$A$1" } };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Points = [new PointLabel(0, own)] } };

        Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]))
            .OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["10", "cat0"], ignoreOrder: true);
    }

    /// <summary>A copy of cells that counts how many of them are looked at.</summary>
    private sealed class CountedPoints(int count, Func<int, string> text) : IReadOnlyList<CachePoint>
    {
        internal int Read { get; private set; }

        public int Count => count;

        public CachePoint this[int index] => new(index, null, text(index), null);

        public IEnumerator<CachePoint> GetEnumerator()
        {
            for (int at = 0; at < count; at++)
            {
                Read++;
                yield return this[at];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>The lines of one label with a text of its own, in a chart 360 pt wide and 240 pt high.</summary>
    private IrTextOp[] LinesOf(string text, TextBody? body, TextBody? ofTheSeries = null)
    {
        DataLabels own = Off with { Link = Texts(text), Body = body, Position = "ctr" };
        ChartSeries series = Series(0, "one", [10.0]) with { Labels = Off with { Body = ofTheSeries, Points = [new PointLabel(0, own)] } };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0], Axes()[1] with { Deleted = true }]));

        return [.. ops.OfType<IrTextOp>().Where(static op => op.Unicode != "cat0")];
    }

    /// <summary>A pie's radius: how far its first slice's arc starts from its centre.</summary>
    private static double RadiusOf(IReadOnlyList<IrOp> ops)
    {
        IReadOnlyList<IrPathSeg> slice = ops.OfType<IrFillPathOp>().First().Path;
        return Math.Sqrt(Math.Pow(slice[1].Args[0] - slice[0].Args[0], 2) + Math.Pow(slice[1].Args[1] - slice[0].Args[1], 2));
    }

    /// <summary>The corners of a label's box, from its one line of text.</summary>
    private static (double X, double Y)[] Corners(IrTextOp label)
    {
        double middle = label.YBaselinePt - LabelBaseline;
        return
        [
            (label.XPt - 3.0, middle - (LabelHeight / 2.0)),
            (label.XPt + Advance(label) + 3.0, middle - (LabelHeight / 2.0)),
            (label.XPt - 3.0, middle + (LabelHeight / 2.0)),
            (label.XPt + Advance(label) + 3.0, middle + (LabelHeight / 2.0)),
        ];
    }
}
