using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.2: where the parts of a slicer stand, how they look, how a text too long is cut, and what the report says.
/// The sizes and places are the ones of Excel's own pages (16.0.20625, 31 December 2026).
/// </summary>
public sealed class SlicerFramesTests
{
    private static readonly ReportLocation Where = ReportLocation.ForSheet("S");

    /// <summary>The height of a header, as Excel's page has it at 600 dots an inch.</summary>
    [Theory]
    [InlineData("Arial", 8, true, 144)]
    [InlineData("Arial", 10, true, 154)]
    [InlineData("Arial", 11, true, 169)]
    [InlineData("Arial", 12, true, 180)]
    [InlineData("Arial", 14, true, 205)]
    [InlineData("Arial", 20, true, 282)]
    [InlineData("Arial", 36, true, 479)]
    [InlineData("Calibri", 10, true, 157)]
    [InlineData("Calibri", 11, true, 172)]
    [InlineData("Calibri", 18, true, 264)]
    [InlineData("Times New Roman", 10, true, 150)]
    [InlineData("Aptos Narrow", 9, true, 152)]
    [InlineData("Aptos Narrow", 11, true, 180)]
    [InlineData("Aptos Narrow", 14, true, 222)]
    [InlineData("Segoe UI", 12, true, 204)]
    [InlineData("Verdana", 10, true, 164)]
    [InlineData("Arial", 15, true, 218)]
    [InlineData("Arial", 30, true, 409)]
    [InlineData("Arial", 11, false, 163)]
    public void A_header_is_as_high_as_Excels(string family, double sizePt, bool bold, double dots) =>
        (SlicerGrid.HeaderPt(Font(family, sizePt, bold), ascent: 0.0, descent: 0.0) / 0.12).ShouldBe(dots, 0.6);

    /// <summary>A font that was not measured gets the height that the measured ones have by their own ascent and descent.</summary>
    [Theory]
    [InlineData("Arial", 0.905, 0.212, 11)]
    [InlineData("Arial", 0.905, 0.212, 20)]
    [InlineData("Calibri", 0.952, 0.269, 11)]
    [InlineData("Calibri", 0.952, 0.269, 20)]
    [InlineData("Verdana", 1.005, 0.21, 14)]
    [InlineData("Segoe UI", 1.079, 0.251, 14)]
    public void A_header_in_another_font_is_worked_out_as_those_come_out(string like, double ascent, double descent, double sizePt)
    {
        SlicerGrid.IsMeasured("Unheard Of").ShouldBeFalse();
        SlicerGrid.IsMeasured(like.ToUpperInvariant()).ShouldBeTrue();
        SlicerGrid.HeaderPt(Font("Unheard Of", sizePt, bold: true), ascent * sizePt, descent * sizePt)
            .ShouldBe(SlicerGrid.HeaderPt(Font(like, sizePt, bold: true), 0.0, 0.0), 0.5);
    }

    [Fact]
    public void The_buttons_stand_in_columns_from_edge_to_edge()
    {
        // Four buttons of 18 points in three columns: two rows of 18 and a gap of 2.25 between them.
        var grid = SlicerGrid.Of(Slicer(columns: 3), buttons: 4, width: 144.0, height: 100.0, header: 20.0);

        (grid.Scrolls, grid.First, grid.Count).ShouldBe((false, 0, 4));
        grid.Top.ShouldBe(23.72);
        grid.Button(0).ShouldBe(new IrRect(6.75, 23.72, 42.0, 18.0));
        grid.Button(2).X.ShouldBe(6.75 + 88.5);
        (grid.Button(2).X + grid.Button(2).W).ShouldBe(144.0 - 6.75);
        grid.Button(3).ShouldBe(new IrRect(6.75, 23.72 + 20.25, 42.0, 18.0));
    }

    /// <summary>
    /// Buttons that do not fit: a scroll bar takes 16.5 points of the width, the last row is cut, and the list begins at
    /// the item the file states, but never so late that room is left below.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 4)]
    [InlineData(2, 2, 4)]
    [InlineData(7, 7, 3)]
    [InlineData(9, 7, 3)]
    [InlineData(int.MaxValue, 7, 3)]
    public void Buttons_that_do_not_fit_scroll(int stated, int first, int count)
    {
        // Ten rows of 20.25 points in a room of 70, which holds three and a half.
        var grid = SlicerGrid.Of(Slicer() with { FirstItem = stated }, buttons: 10, 100.0, 23.72 + 70.0 + 6.75, header: 20.0);

        (grid.Scrolls, grid.First, grid.Count).ShouldBe((true, first, count));
        grid.Button(0).W.ShouldBe(100.0 - 13.5 - 16.5);
    }

    [Theory]
    [InlineData(0.6, true)]
    [InlineData(0.4, false)]
    [InlineData(-0.1, false)]
    public void Buttons_may_stand_out_by_half_a_point_before_they_scroll(double over, bool scrolls) =>
        SlicerGrid.Of(Slicer(), buttons: 3, 100.0, 23.72 + 58.5 + 6.75 - over, header: 20.0).Scrolls.ShouldBe(scrolls);

    [Fact]
    public void A_frame_without_room_for_a_button_has_none()
    {
        SlicerGrid.Of(Slicer(), buttons: 5, width: 100.0, height: 20.0, header: 20.0).Count.ShouldBe(0);
        SlicerGrid.Of(Slicer(columns: 20_000), buttons: 5, width: 100.0, height: 100.0, header: 20.0).Count.ShouldBe(0);
        SlicerGrid.Of(Slicer(), buttons: 0, width: 100.0, height: 100.0, header: 20.0).Scrolls.ShouldBeFalse();
    }

    /// <summary>
    /// The line under a header ends where the buttons do. It goes from edge to edge when the header states a fill, or a
    /// line at another side, one that is none among them.
    /// </summary>
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]
    [InlineData(false, BorderStyle.Thin, true)]
    [InlineData(false, BorderStyle.None, true)]
    public void The_line_under_a_header_is_long_or_short(bool filled, BorderStyle? left, bool full)
    {
        DxfRecord header = Look(
            filled ? 0x112233u : null,
            DxfBorder.None with { Bottom = new BorderEdge(BorderStyle.Thin, Rgba.Black), Left = left is { } style ? new BorderEdge(style, null) : null });

        SlicerLooks.Of(Styles(("S", Plain with { Header = header })), "s", Normal).FullLine.ShouldBe(full);
    }

    [Fact]
    public void A_part_has_of_the_whole_what_it_does_not_state()
    {
        DxfRecord whole = new(
            DxfFont.None with { Name = "Georgia", SizePt = 9.0, Italic = true },
            null,
            Fill(0x00FF00u),
            DxfBorder.None with { Bottom = new BorderEdge(BorderStyle.Thick, Rgba.Black) },
            null,
            null);
        DxfRecord header = whole with { Font = DxfFont.None with { Bold = true, SizePt = 14.0 }, Fill = null, Border = null };
        var looks = SlicerLooks.Of(Styles(("S", Plain with { Whole = whole, Header = header })), "S", Normal);

        looks.Known.ShouldBeTrue();
        looks.Whole.Font.Key.ShouldBe(new FontKey("Georgia", Bold: false, Italic: true));
        looks.Header.Font.Key.ShouldBe(new FontKey("Georgia", Bold: true, Italic: true));
        looks.Header.Font.SizePt.ShouldBe(14.0);
        looks.Header.Lines.Bottom!.Style.ShouldBe(BorderStyle.Thick);

        // A button has the font and the lines, and lets the fill behind it through.
        SlicerLook button = looks.Of(new SlicerButton("a", Selected: true, HasData: true));
        button.Font.Key.Family.ShouldBe("Georgia");
        button.Lines.Bottom!.Style.ShouldBe(BorderStyle.Thick);
        button.Fill.ShouldBeNull();
    }

    /// <summary>
    /// What a fill of a style paints on a button in Excel: its second colour, stated with a kind or without. The first
    /// colour alone is none, and so is a fill of the kind that has none.
    /// </summary>
    [Fact]
    public void A_fill_without_a_second_colour_does_not_show_on_a_button()
    {
        DxfFill second = Fill(3u);
        Button(second).ShouldBe(second);
        Button(second with { Pattern = null }).ShouldBe(second with { Pattern = null });
        Button(second with { Foreground = Rgba.Black }).ShouldNotBeNull();
        Button(new DxfFill(PatternType.Solid, Rgba.Black, null)).ShouldBeNull();
        Button(new DxfFill(null, Rgba.Black, null)).ShouldBeNull();
        Button(new DxfFill(null, null, null)).ShouldBeNull();
        Button(second with { Pattern = PatternType.None }).ShouldBeNull();
        Button(new DxfFill(PatternType.DarkGrid, null, null)).ShouldNotBeNull();
        Button(Shade(7u, 200u)).ShouldNotBeNull();

        static DxfFill? Button(DxfFill fill) =>
            SlicerLooks.Of(Styles(("S", Plain with { Selected = Look(fill) })), "S", Normal).Selected.Fill;
    }

    [Fact]
    public void Each_state_of_a_button_has_a_part_of_its_own()
    {
        var looks = SlicerLooks.Of(
            Styles(("S", Plain with
            {
                Selected = Look(1u),
                SelectedNoData = Look(2u),
                Unselected = Look(3u),
                UnselectedNoData = Look(4u),
            })),
            "S",
            Normal);

        Fill(true, true).ShouldBe(1u);
        Fill(true, false).ShouldBe(2u);
        Fill(false, true).ShouldBe(3u);
        Fill(false, false).ShouldBe(4u);

        uint? Fill(bool selected, bool hasData) =>
            looks.Of(new SlicerButton("a", selected, hasData)).Fill!.Background!.Value.Value >> 8;
    }

    /// <summary>
    /// §5.5: on a sheet in black and white the lines of the slicer and of its header are black, each in its own style, but
    /// one in the system's background; the fills, the texts and the buttons are as ever.
    /// </summary>
    [Fact]
    public void The_lines_of_a_slicer_and_of_its_header_are_black_in_black_and_white()
    {
        var red = new BorderEdge(BorderStyle.Dashed, Rgba.FromRgb(255, 0, 0));
        var white = new BorderEdge(BorderStyle.Medium, Rgba.White);
        BorderEdge background = white with { IsBackground = true };
        DxfRecord Lined(uint rgb, BorderEdge? edge) => Look(rgb, DxfBorder.None with { Left = red, Top = background, Right = red, Bottom = edge });
        SlicerStyles styles = Styles(("Mine", Plain with { Whole = Lined(5u, white), Header = Lined(6u, null), Selected = Lined(7u, white) }));

        var looks = SlicerLooks.Of(styles, "Mine", Normal);
        SlicerLooks asked = looks.InBlackAndWhite();

        BorderEdge blackRed = red with { Color = Rgba.Black };
        BorderEdge blackWhite = white with { Color = Rgba.Black };
        var lines = new SlicerLines(blackRed, background, blackRed, blackWhite);
        asked.ShouldBe(looks with { Whole = looks.Whole with { Lines = lines }, Header = looks.Header with { Lines = lines } });
    }

    /// <summary>
    /// No name is the workbook's default. A name that is no style gets the frame of Excel's first, whatever that default
    /// is, and plain buttons.
    /// </summary>
    [Fact]
    public void A_slicer_without_a_style_has_the_default_and_one_with_an_unknown_name_has_not()
    {
        SlicerStyles styles = Styles(
            ("Mine", Plain with { Whole = Look(5u), Selected = Look(6u) }),
            (SlicerStyles.FirstSlicerStyle, Plain with { Whole = Look(7u), Selected = Look(8u) })) with
        {
            DefaultSlicerStyle = "Mine",
        };

        var unnamed = SlicerLooks.Of(styles, null, Normal);
        (unnamed.Known, unnamed.Whole.Fill, unnamed.Selected.Fill).ShouldBe((true, Fill(5u), Fill(6u)));
        var unknown = SlicerLooks.Of(styles, "Gone", Normal);
        (unknown.Known, unknown.Whole.Fill, unknown.Selected.Fill).ShouldBe((false, Fill(7u), null));
    }

    [Fact]
    public void A_slicer_cuts_within_the_word_and_a_timeline_behind_it()
    {
        using var stage = TextStage.Create();
        SlicerTexts texts = Texts(stage);
        CellFont font = Font("Calibri", 11.0, bold: false);

        texts.Fitted("Some words", font, 500.0, Where).ShouldBe("Some words");
        texts.Fitted("Some words", font, Room("Some wo..."), Where).ShouldBe("Some wo...");
        texts.Fitted("Some words", font, Room("..."), Where).ShouldBe("...");
        texts.Fitted("Some words", font, Room(".."), Where).ShouldBe("..");
        texts.Fitted("Some words", font, 0.5, Where).ShouldBeEmpty();
        texts.Fitted("Two\r\nlines", font, 500.0, Where).ShouldBe("Twolines", "Excel prints them in one, without a blank");

        texts.FittedWords("Some words", font, 500.0, Where).ShouldBe("Some words");
        texts.FittedWords("Some words", font, Room("Some wo…"), Where).ShouldBe("Some…");
        texts.FittedWords("Some words", font, Room("Some…"), Where).ShouldBe("Some…", "the blank behind the word needs no room");
        texts.FittedWords("Two  words", font, Room("Two…"), Where).ShouldBe("Two…");
        texts.FittedWords("Two words more", font, Room("Two words…"), Where).ShouldBe("Two words…");
        texts.FittedWords("Some-words", font, Room("Some-wo…"), Where).ShouldBe("Some-…");
        texts.FittedWords("Some words", font, Room("Som…"), Where).ShouldBe("Som…", "no word has room, so as much of the first as has");
        texts.FittedWords("Some words", font, 0.5, Where).ShouldBeEmpty();

        double Room(string text) => texts.WidthPt(text, font, Where) + 0.01;
    }

    [Fact]
    public void A_cut_parts_no_pair_of_surrogates()
    {
        using var stage = TextStage.Create();
        SlicerTexts texts = Texts(stage);
        CellFont font = Font("Calibri", 11.0, bold: false);
        const string smiles = "😀😀😀😀😀😀";

        for (double room = 0.0; room < texts.WidthPt(smiles, font, Where); room += 1.5)
        {
            texts.Fitted(smiles, font, room, Where).TrimEnd('.').Length.ShouldBe(texts.Fitted(smiles, font, room, Where).Count(char.IsHighSurrogate) * 2);
            texts.FittedWords(smiles, font, room, Where).TrimEnd('…').Length.ShouldBe(texts.FittedWords(smiles, font, room, Where).Count(char.IsHighSurrogate) * 2);
        }

        string longest = "x" + string.Concat(Enumerable.Repeat("😀", 5_000));
        texts.Fitted(longest, font, 1e9, Where).Length.ShouldBe(SlicerTexts.MostCharacters - 1);
    }

    /// <summary>What the report says of a slicer.</summary>
    [Fact]
    public void The_report_says_what_became_of_each_slicer()
    {
        Said("Drawn").ShouldBe("Rendered: ");
        Said("Styled").ShouldStartWith("Approximated: The slicer names \"Gone\", which is no slicer style of the workbook");
        Said("Shaded").ShouldStartWith("Approximated: The gradient behind it is drawn as 64 bands");
        Said("Even").ShouldBe("Rendered: ", "a gradient from one colour to the same is one box");
        Said("Hatched").ShouldStartWith("Approximated: A pattern of its style is drawn as the mixture of its two colours");
        Said("Empty").ShouldStartWith("Unsupported: The slicer is not drawn: the file does not list its items");
        Said("Nobody").ShouldStartWith("Unsupported: The slicer is not drawn: the file has no description of the name");
        Said("Time").ShouldBe("Rendered: ");
        Said("Time, hatched").ShouldStartWith("Approximated: A pattern of its style is drawn as the mixture of its two colours");
        Said("Nowhen", timeline: true).ShouldStartWith("Unsupported: The timeline is not drawn: the file has no description");

        DrawingFrame quiet = Frame("Drawn") with { PrintsWithSheet = false };
        Report((frames, report) => frames.Plan(quiet, Box, 1.0, Where, report).ShouldBeNull())
            .ShouldStartWith("Skipped: The slicer or timeline is set not to print");

        static string Said(string name, bool timeline = false)
        {
            DrawingFrame frame = Frame(name) with
            {
                Graphic = timeline || name.StartsWith("Time", StringComparison.Ordinal) ? GraphicFrameContent.Timeline : GraphicFrameContent.Slicer,
            };
            return Report((frames, report) => _ = frames.Plan(frame, Box, 1.0, Where, report));
        }
    }

    /// <summary>Excel writes the text of all slicers in the size of the first one's sheet, which is not copied and is said.</summary>
    [Fact]
    public void A_slicer_on_a_sheet_of_another_scale_is_told_apart()
    {
        string said = Report((frames, report) =>
        {
            _ = frames.Plan(Frame("Drawn"), Box, 1.0, Where, report);
            _ = frames.Plan(Frame("Drawn"), Box, 1.0, Where, report);
            _ = frames.Plan(Frame("Drawn"), Box, 0.5, Where, report);
        });

        said.ShouldContain("Approximated: Excel writes the text of every slicer in the size that suits the sheet of the first one");
        said.ShouldContain("Rendered: ");
    }

    /// <summary>A small file can name a slicer of ten thousand buttons in ten thousand frames.</summary>
    [Fact]
    public void The_buttons_of_a_workbook_are_counted_before_they_are_drawn()
    {
        int drawn = 0;
        string said = Report((frames, report) =>
        {
            for (int at = 0; at < 12; at++)
            {
                drawn += frames.Plan(Frame("Long"), new IrRect(0.0, 0.0, 100.0, 250_000.0), 1.0, Where, report) is null ? 0 : 1;
            }
        });

        drawn.ShouldBe(9, "each costs its ten thousand buttons and one for itself, and there are a hundred thousand");
        said.ShouldContain("Unsupported: The slicer is not drawn: the slicers of this workbook show more buttons than are drawn");
        Report((frames, report) => frames.Plan(Frame("Long, shaded"), Box with { H = 250_000.0 }, 1.0, Where, report).ShouldBeNull())
            .ShouldStartWith("Unsupported: ", customMessage: "a gradient is drawn as bands, and ten thousand of these are too many");
    }

    /// <summary>A gradient that ends in the colour it begins with is one box, and so are most periods of Excel's own styles.</summary>
    [Fact]
    public void A_gradient_of_one_colour_is_one_box()
    {
        List<IrOp> ops = [];
        SlicerInk.Fill(ops, Box, Shade(7u, 7u), straight: true);
        IrFillRectOp box = ops.ShouldHaveSingleItem().ShouldBeOfType<IrFillRectOp>();
        (box.Rect, box.Rgba).ShouldBe((Box, 0x0000_07FFu));

        ops.Clear();
        SlicerInk.Fill(ops, Box, Shade(7u, 200u), straight: true);
        ops.Count.ShouldBe(GradientBands.ShapeCount);
    }

    /// <summary>
    /// A gradient in any part of a slicer is straight lines from stop to stop, as in a cell, and no bell, and one there and
    /// back has its other colour where its stop is (measured). Behind a timeline and in its blocks it is a shape's.
    /// </summary>
    [Fact]
    public void The_gradients_of_a_slicer_are_straight_and_those_of_a_timeline_are_a_shapes()
    {
        List<IrFillPathOp[]> back = Gradients("There and back");
        back.Count.ShouldBeGreaterThan(2, "behind the slicer, in its header and in a button");
        foreach (IrFillPathOp[] gradient in back)
        {
            Green(gradient, 0.3).ShouldBe(200.0, 7.0);
            Green(gradient, 0.65).ShouldBe(100.0, 5.0, "half the way back");
        }

        List<IrFillPathOp[]> one = Gradients("One way");
        one.Count.ShouldBe(back.Count);
        foreach (IrFillPathOp[] gradient in one)
        {
            Green(gradient, 0.25).ShouldBe(50.0, 4.0);
            Green(gradient, 0.5).ShouldBe(100.0, 4.0);
        }

        List<IrFillPathOp[]> time = Gradients("Time, there and back");
        time.Count.ShouldBeGreaterThan(2, "behind the timeline and in its blocks");
        foreach (IrFillPathOp[] gradient in time)
        {
            Green(gradient, 0.5).ShouldBe(200.0, 7.0, "in the middle, wherever its stop is");
            Green(gradient, 0.24).ShouldBe(Green(gradient, 0.76), 1.0);
        }

        // The bands of each gradient that the frame draws.
        static List<IrFillPathOp[]> Gradients(string name)
        {
            List<IrFillPathOp[]> gradients = [];
            Report((frames, report) =>
            {
                DrawingFrame frame = Frame(name) with
                {
                    Graphic = name.StartsWith("Time", StringComparison.Ordinal) ? GraphicFrameContent.Timeline : GraphicFrameContent.Slicer,
                };
                gradients.AddRange(frames.Plan(frame, Box, 1.0, Where, report).ShouldNotBeNull()
                    .Paint(new FrameTransform(0.0, 0.0, 1.0), Box)
                    .OfType<IrFillPathOp>()
                    .Where(static op => op.Rgba >> 24 == 0x10u)
                    .Chunk(GradientBands.ShapeCount));
            });
            return gradients;
        }

        // How green the band is that lies so far down its gradient.
        static double Green(IrFillPathOp[] bands, double share)
        {
            double top = bands.Min(static band => Downs(band).Min());
            double bottom = bands.Max(static band => Downs(band).Max());
            double y = top + (share * (bottom - top));
            return (bands.Last(band => Downs(band).Min() <= y && Downs(band).Max() >= y).Rgba >> 16) & 0xFFu;
        }

        static IEnumerable<double> Downs(IrFillPathOp band) => band.Path.Where(static part => part.Args.Length > 1).Select(static part => part.Args[1]);
    }

    [Fact]
    public void A_timeline_shows_so_many_periods_and_no_more()
    {
        Report((frames, report) => frames.Plan(Time, Box with { W = 9_000 * 22.54 }, 1.0, Where, report).ShouldNotBeNull())
            .ShouldBe("Rendered: ");
        Report((frames, report) => frames.Plan(Time, Box with { W = 11_000 * 22.54 }, 1.0, Where, report).ShouldBeNull())
            .ShouldStartWith("Unsupported: The timeline is not drawn: it shows more periods than are drawn");

        DrawingFrame shaded = Time with { SlicerName = "Time, shaded" };
        Report((frames, report) => frames.Plan(shaded, Box with { W = 9_000 * 22.54 }, 1.0, Where, report).ShouldBeNull())
            .ShouldStartWith("Unsupported: ", customMessage: "a gradient is drawn as bands, and nine thousand of these are too many");
    }

    /// <summary>A page takes the part of a long timeline that stands on it, and not the thousands of days beside it.</summary>
    [Fact]
    public void A_page_has_its_own_part_of_a_timeline()
    {
        int whole = 0;
        int page = 0;
        _ = Report((frames, report) =>
        {
            IChartFramePlan plan = frames.Plan(Time, Box with { W = 9_000 * 22.54 }, 1.0, Where, report).ShouldNotBeNull();
            whole = plan.Paint(new FrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 1e6, 800.0)).Count;
            IReadOnlyList<IrOp> ops = plan.Paint(new FrameTransform(-50_000.0, 0.0, 0.5), new IrRect(36.0, 0.0, 500.0, 800.0));
            page = ops.Count;

            // From half a page's width before the clip to behind it, and no block missing in between.
            double[] lefts = [.. ops.OfType<IrFillRectOp>().Where(static op => op.Rect.W is > 5.0 and < 12.0).Select(static op => op.Rect.X).Order()];
            lefts[0].ShouldBeLessThan(37.0);
            lefts[^1].ShouldBeGreaterThan(520.0);
        });

        page.ShouldBeLessThan(whole / 50);
    }

    /// <summary>The upper row of labels, the months over the days, may be larger: the days stay as wide as their own.</summary>
    [Fact]
    public void A_period_is_as_wide_as_the_labels_right_over_it_ask_for()
    {
        double plain = Day(Time);
        plain.ShouldBe(22.54, 0.001);
        Day(Time with { SlicerName = "Time, large months" }).ShouldBe(plain, 0.001);

        static double Day(DrawingFrame frame)
        {
            double width = 0.0;
            _ = Report((frames, report) =>
            {
                IChartFramePlan plan = frames.Plan(frame, Box with { W = 400.0 }, 1.0, Where, report).ShouldNotBeNull();
                IrTextOp[] texts = [.. plan.Paint(new FrameTransform(0.0, 0.0, 1.0), Box with { W = 400.0 }).OfType<IrTextOp>()];
                width = texts.Single(static text => text.Unicode == "3").XPt - texts.Single(static text => text.Unicode == "2").XPt;
            });
            return width;
        }
    }

    /// <summary>
    /// A slicer that stands on several pages has on each the buttons of that page, and one that the edge of the page goes
    /// through on both. None is missing, and no page has those of all the others.
    /// </summary>
    [Fact]
    public void A_page_has_its_own_part_of_a_slicer()
    {
        const double height = 700.0;
        const double width = 90.0;
        const int across = 4;
        const int down = 5;

        // The edge between the first two columns of pages goes through a button, in front of its text.
        IrRect box = new(0.0, 0.0, (across * width) - 50.0, down * height);
        _ = Report((frames, report) =>
        {
            IChartFramePlan plan = frames.Plan(Frame("Long, in columns"), box, 1.0, Where, report).ShouldNotBeNull();
            List<IrTextOp> all = Page(0, 0, box);
            all.Count.ShouldBeGreaterThan(500);
            for (int row = 0; row < down; row++)
            {
                for (int column = 0; column < across; column++)
                {
                    List<IrTextOp> page = Page(column, row, new IrRect(0.0, 0.0, width, height));
                    page.Count.ShouldBeLessThan(all.Count / 5);
                    string[] printed = [.. page.Select(static text => text.Unicode)];

                    // What has ink on the page: a text that begins on it, and whose upper half stands in it or reaches into it.
                    foreach (IrTextOp text in all.Where(text =>
                        text.XPt >= column * width && text.XPt < (column + 1) * width
                        && text.YBaselinePt > row * height && text.YBaselinePt - 5.0 < (row + 1) * height))
                    {
                        printed.ShouldContain(text.Unicode, $"page {column},{row}");
                    }
                }
            }

            List<IrTextOp> Page(int column, int row, IrRect clip) =>
                [.. plan.Paint(new FrameTransform(-column * width, -row * height, 1.0), clip).OfType<IrTextOp>()];
        });
    }

    private static readonly SlicerStyle Plain = new(null, null, null, null, null, null);

    private static readonly CellFont Normal = Font("Calibri", 11.0, bold: false);

    private static readonly IrRect Box = new(0.0, 0.0, 200.0, 130.0);

    private static readonly DrawingFrame Time = Frame("Time") with { Graphic = GraphicFrameContent.Timeline };

    private static CellFont Font(string family, double sizePt, bool bold) => new(
        new FontKey(family, bold, Italic: false), sizePt, Color: null, VertAlignKind.Baseline, UnderlineKind.None, Strike: false);

    private static DxfFill Fill(uint rgb) => new(PatternType.Solid, null, new Rgba((rgb << 8) | 0xFFu));

    private static DxfFill Shade(uint from, uint to) => new(null, null, null, new Fill.Gradient(
        GradientType.Linear, 90.0, 0.0, 0.0, 0.0, 0.0,
        [new GradientStop(0.0, new Rgba((from << 8) | 0xFFu)), new GradientStop(1.0, new Rgba((to << 8) | 0xFFu))]));

    /// <summary>A gradient down, from a colour without green to one with a good deal of it, and back again.</summary>
    /// <param name="middle">Where the greener one stands; at 1 it is the last one.</param>
    private static DxfFill Greener(double middle)
    {
        var plain = Rgba.FromRgb(0x10, 0, 0);
        List<GradientStop> stops = [new(0.0, plain), new(middle, Rgba.FromRgb(0x10, 200, 0))];
        if (middle < 1.0)
        {
            stops.Add(new GradientStop(1.0, plain));
        }

        return new DxfFill(null, null, null, new Fill.Gradient(GradientType.Linear, 90.0, 0.0, 0.0, 0.0, 0.0, [.. stops]));
    }

    private static DxfRecord Look(DxfFill fill) => Look((uint?)null) with { Fill = fill };

    private static DxfRecord Look(uint? rgb, DxfBorder? border = null) =>
        new(null, null, rgb is uint value ? Fill(value) : null, border, null, null);

    private static SlicerStyles Styles(params (string Name, SlicerStyle Style)[] slicers) => SlicerStyles.None with
    {
        Slicers = slicers.ToDictionary(static one => one.Name, static one => one.Style, StringComparer.OrdinalIgnoreCase),
    };

    private static Slicer Slicer(int columns = 1) => new("S", "Caption", true, columns, 18.0, null, null);

    private static DrawingFrame Frame(string name) => new(
        DrawingFrameKind.GraphicFrame,
        GraphicFrameContent.Slicer,
        new DrawingAnchor(DrawingAnchorKind.Absolute, null, null, null, null),
        name,
        Hidden: false,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true)
    {
        SlicerName = name,
    };

    private static SlicerTexts Texts(TextStage stage) => new(
        stage.Shaper,
        new CellFonts(CfTestRules.Styles(), stage.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
        new TextDecorator(stage.Report));

    /// <summary>
    /// Runs an arm over a workbook of slicers, and gives what the report says: each status with its sentence.
    /// </summary>
    private static string Report(Action<SlicerFrames, ReportBuilder> act)
    {
        using var stage = TextStage.Create();
        PivotSlicerSource three = Source(3);
        var workbook = new WorkbookModel(DateSystem.Date1900, [], [], DocProps: null, WorkbookDetections.None)
        {
            Slicers = new Dictionary<string, Slicer>(StringComparer.OrdinalIgnoreCase)
            {
                ["Drawn"] = Slicer() with { Source = three },
                ["Styled"] = Slicer() with { Source = three, Style = "Gone" },
                ["Shaded"] = Slicer() with { Source = three, Style = "Shaded" },
                ["Even"] = Slicer() with { Source = three, Style = "Even" },
                ["There and back"] = Slicer() with { Source = three, Style = "There and back" },
                ["One way"] = Slicer() with { Source = three, Style = "One way" },
                ["Hatched"] = Slicer() with { Source = three, Style = "Hatched" },
                ["Empty"] = Slicer(),
                ["Long"] = Slicer() with { Source = Source(10_000) },
                ["Long, shaded"] = Slicer() with { Source = Source(10_000), Style = "Buttons" },
                ["Long, in columns"] = Slicer(columns: 7) with { Source = Source(10_000) },
            },
            Timelines = new Dictionary<string, Timeline>(StringComparer.OrdinalIgnoreCase)
            {
                ["Time"] = new(
                    "Time", "Time", TimelineLevel.Days, TimelineLevel.Days, DateOnly.MinValue, null, DateOnly.MinValue, DateOnly.MaxValue, null),
                ["Time, shaded"] = new(
                    "Time", "Time", TimelineLevel.Days, TimelineLevel.Days, DateOnly.MinValue, "Shaded", DateOnly.MinValue, DateOnly.MaxValue, null),
                ["Time, there and back"] = new(
                    "Time", "Time", TimelineLevel.Days, TimelineLevel.Days, DateOnly.MinValue, "There and back", DateOnly.MinValue, DateOnly.MaxValue, null),
                ["Time, hatched"] = new(
                    "Time", "Time", TimelineLevel.Days, TimelineLevel.Days, DateOnly.MinValue, "Hatched", DateOnly.MinValue, DateOnly.MaxValue, null),
                ["Time, large months"] = new(
                    "Time", "Time", TimelineLevel.Days, TimelineLevel.Days, DateOnly.MinValue, "Large", DateOnly.MinValue, DateOnly.MaxValue, null),
            },
        };
        StyleTable styles = CfTestRules.Styles();
        var items = new SlicerItems(workbook, styles, CultureSpec.EnUs, regional: null, governor: null);
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        act(new SlicerFrames(workbook, new StyleTableWith(styles).Table, items, Texts(stage)), report);
        return string.Join('\n', LayoutReport.Seal(report).Features
            .Where(static entry => entry.Id == Features.F_LAY_Slicer)
            .Select(static entry => entry.Status + ": " + entry.Detail));

        static PivotSlicerSource Source(int items) => new(
            [.. Enumerable.Range(0, items).Select(static at => new PivotSlicerItem(new Rendlio.Model.CellValue.Number(at), null, true, true))],
            0,
            SlicerNoData.Last);
    }

    /// <summary>The plain styles of a workbook with Excel's first styles among them, a slicer's and a timeline's.</summary>
    private sealed class StyleTableWith(StyleTable plain)
    {
        internal StyleTable Table { get; } = new(
            plain.CellFormats,
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            plain.Fonts,
            plain.Fills,
            plain.Borders,
            plain.DifferentialFormats,
            plain.TableStyleCount,
            plain.Palette)
        {
            SlicerStyles = Styles(
                (SlicerStyles.FirstSlicerStyle, First),
                ("Shaded", First with { Header = Look(Shade(7u, 200u)) }),
                ("Even", First with { Header = Look(Shade(7u, 7u)) }),
                ("There and back", new SlicerStyle(Look(Greener(0.3)), null, Look(Greener(0.3)), null, null, null)),
                ("One way", new SlicerStyle(Look(Greener(1.0)), null, Look(Greener(1.0)), null, null, null)),
                ("Buttons", First with { Selected = Look(Shade(7u, 200u)) }),
                ("Hatched", First with { UnselectedNoData = Look(Hatch) })) with
            {
                Timelines = new Dictionary<string, TimelineStyle>(StringComparer.OrdinalIgnoreCase)
                {
                    [SlicerStyles.FirstTimelineStyle] = new(null, null, null, null, null, null, Look(9u), null, null),
                    ["Hatched"] = new(null, null, null, null, null, null, null, Look(Hatch), null),
                    ["There and back"] = new(
                        Look(Greener(0.3)), null, null, null, null, null, Look(Greener(0.3)), Look(Greener(0.3)), null),
                    ["Shaded"] = new(null, null, null, null, null, null, Look(Shade(7u, 200u)), null, null),
                    ["Large"] = new(
                        null, null, null, null, Look((uint?)null) with { Font = DxfFont.None with { SizePt = 18.0 } }, null, null, null, null),
                },
            },
        };

        private static SlicerStyle First { get; } =
            Plain with { Whole = Look((uint?)null) with { Font = DxfFont.None with { Name = "Calibri" } } };

        private static DxfFill Hatch { get; } = new(PatternType.DarkGrid, null, null);
    }
}
