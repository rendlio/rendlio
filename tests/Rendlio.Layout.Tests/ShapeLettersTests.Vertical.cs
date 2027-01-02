using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.PaintedShape;

namespace Rendlio.Layout.Tests;

/// <content>FS-19 §7.7: vertical text that a warp bends, and how its lines and its columns are divided.</content>
public sealed partial class ShapeLettersTests
{
    /// <summary>How high and how wide an H of ten points is, in the face that stands in for Arial.</summary>
    private const double High = 6.88;
    private const double Wide = 5.58;

    /// <summary>
    /// How much of a column one letter of ten points takes, and how wide the column is: 1.155 and 1.165 times what the font reaches
    /// above and below its baseline (measured).
    /// </summary>
    private const double Cell = 1.155 * 11.17;
    private const double Column = 1.165 * 11.17;

    /// <summary>
    /// Vertical text between two paths stands level, and is divided at the height of its box: its box is 100 wide and 50 high, and
    /// of three words of 37 points two stand in the width and one in the height.
    /// </summary>
    /// <param name="vertical">How the text stands.</param>
    /// <param name="lines">How many lines there are.</param>
    [Theory]
    [InlineData(TextVertical.Horizontal, 2)]
    [InlineData(TextVertical.Vertical, 3)]
    [InlineData(TextVertical.Vertical270, 3)]
    [InlineData(TextVertical.EastAsianVertical, 3)]
    [InlineData(TextVertical.MongolianVertical, 3)]
    public void Vertical_text_between_its_paths_is_divided_at_the_height(TextVertical vertical, int lines)
    {
        InkOfEach(Standing(Body("Hop Hop Hop", warp: "textPlain"), vertical, TextWrap.Square)).Length.ShouldBe(lines);
        InkOfEach(Standing(Body("Hop Hop Hop", warp: "textPlain"), vertical, TextWrap.None)).Length.ShouldBe(1);
    }

    /// <summary>
    /// A stacked text has a column for each of its paragraphs, and begins another where its letters reach the height of the box:
    /// three of ten points stand in fifty. What lies on its side there has the second column above the first, or below it
    /// where the columns go to the left.
    /// </summary>
    /// <param name="vertical">How the text stands.</param>
    /// <param name="above">Whether the second column lies above the first.</param>
    [Theory]
    [InlineData(TextVertical.WordArtVertical, true)]
    [InlineData(TextVertical.WordArtVerticalRightToLeft, false)]
    public void A_stacked_text_stands_in_columns(TextVertical vertical, bool above)
    {
        InkOfEach(Standing(Body("Hop Hop Hop", size: 10, warp: "textPlain"), vertical, TextWrap.Square)).Length.ShouldBe(3);

        IrRect[] two = InkOfEach(Standing(Lined(Body("H", size: 10, warp: "textPlain"), TextAlignment.Left, "HHH", "HH"), vertical, TextWrap.None));
        two.Length.ShouldBe(2);
        (two[1].Y < two[0].Y).ShouldBe(above);

        // The columns begin at one height.
        two[0].X.ShouldBe(Frame.X, 0.05);
        two[1].X.ShouldBe(Frame.X, 0.05);

        // The first has three letters and the second two, each as far from the one before it as a place is long.
        two[1].W.ShouldBe(Frame.W * (Cell + High) / (Cell + Cell + High), 0.2);
        (Math.Abs(two[1].Y - two[0].Y) / two[0].H).ShouldBe(Column / Wide, 0.05);
    }

    /// <summary>
    /// The places of a column are as long as Windows says that the font reaches which the file names. The face that stands in for
    /// it can have measures of its own: that of Segoe UI reaches 1.20 times its size, and Segoe UI 1.33.
    /// </summary>
    /// <param name="family">The font.</param>
    /// <param name="reach">What it reaches, of its size.</param>
    /// <param name="high">How high an H is, of its size.</param>
    [Theory]
    [InlineData("Calibri", 1.2207, 0.644)]
    [InlineData("Segoe UI", 1.3301, 0.7)]
    public void The_places_of_a_column_are_by_the_measures_of_windows(string family, double reach, double high)
    {
        TextBody body = Body("HH", size: 10, warp: "textPlain", look: run => run with { Typeface = family });
        double place = 1.155 * reach;

        ((Gap(Points(Standing(body, TextVertical.WordArtVertical, TextWrap.None))) - Frame.X) / Frame.W).ShouldBe(place / (place + high), 0.004);
    }

    /// <summary>
    /// A column is aligned in the height of the box, as a line is in its width: with its margins, and without the blanks it ends
    /// with where it is divided.
    /// </summary>
    /// <param name="alignment">The alignment.</param>
    /// <param name="text">The text of the second column; the first has three letters.</param>
    /// <param name="margin">The right margin of the second column in points.</param>
    /// <param name="begins">How far its letter begins below the first of the other, in points.</param>
    [Theory]
    [InlineData(TextAlignment.Left, "H", 0, 0.0)]
    [InlineData(TextAlignment.Center, "H", 0, Cell)]
    [InlineData(TextAlignment.Right, "H", 0, 2.0 * Cell)]
    [InlineData(TextAlignment.Right, "H ", 0, 2.0 * Cell)]
    [InlineData(TextAlignment.Right, "H", 10, (2.0 * Cell) - 10.0)]
    public void A_column_is_aligned_in_the_height(TextAlignment alignment, string text, int margin, double begins)
    {
        TextBody body = Lined(Body("H", size: 10, warp: "textPlain"), alignment, "HHH", text);
        TextParagraph second = body.Paragraphs[1] with { Properties = body.Paragraphs[1].Properties! with { MarginRight = margin * 12_700 } };

        IrRect[] ink = InkOfEach(Standing(body with { Paragraphs = [body.Paragraphs[0], second] }, TextVertical.WordArtVertical, TextWrap.Square));

        ink[0].W.ShouldBe(Frame.W, 0.05);
        ((ink[1].X - Frame.X) / Frame.W).ShouldBe(begins / (Cell + Cell + High), 0.01);
    }

    /// <summary>A margin takes from the height that a column has: of fifty points less twenty are two letters, and not three.</summary>
    [Fact]
    public void A_margin_takes_from_the_height_of_a_column()
    {
        TextBody body = Lined(Body("H", size: 10, warp: "textPlain"), TextAlignment.Left, "HHH");
        TextParagraph inner = body.Paragraphs[0] with { Properties = body.Paragraphs[0].Properties! with { MarginLeft = 254_000 } };

        InkOfEach(Standing(body, TextVertical.WordArtVertical, TextWrap.Square)).Length.ShouldBe(1);
        InkOfEach(Standing(body with { Paragraphs = [inner] }, TextVertical.WordArtVertical, TextWrap.Square)).Length.ShouldBe(2);
    }

    /// <summary>
    /// What a line spacing adds stands to the right of a column, and of what it takes away a quarter goes to its left
    /// (measured). The columns are equal, and the middle one has the spacing.
    /// </summary>
    /// <param name="percent">Its spacing, in thousandths of a percent.</param>
    /// <param name="before">How far it stands from the first, in columns.</param>
    /// <param name="behind">How far the last stands from it.</param>
    [Theory]
    [InlineData(100_000, 1.0, 1.0)]
    [InlineData(200_000, 1.0, 2.0)]
    [InlineData(50_000, 0.875, 0.625)]
    public void A_line_spacing_widens_a_column_to_its_right(int percent, double before, double behind)
    {
        TextBody body = Lined(Body("H", size: 10, warp: "textPlain"), TextAlignment.Left, "H", "H", "H");
        TextParagraph middle = body.Paragraphs[1];
        TextParagraph spaced = middle with
        {
            Properties = middle.Properties! with { LineSpacing = new TextSpacing(TextSpacingUnit.Percent, percent) },
        };
        IrRect[] ink = InkOfEach(Standing(body with { Paragraphs = [body.Paragraphs[0], spaced, body.Paragraphs[2]] }, TextVertical.WordArtVertical, TextWrap.None));

        ink.Length.ShouldBe(3);
        ((ink[0].Y - ink[1].Y) / (ink[1].Y - ink[2].Y)).ShouldBe(before / behind, 0.03);
    }

    /// <summary>
    /// The letters of a raised run have two thirds of the size, and so have their places in the column. What raises them moves them to
    /// the right, which lies above here (measured).
    /// </summary>
    [Fact]
    public void A_raised_run_of_a_stacked_text_has_smaller_places()
    {
        (double Behind, double First, double Second) level = TwoLetters(0);
        (double Behind, double First, double Second) raised = TwoLetters(30_000);

        level.Behind.ShouldBe(Cell / (Cell + High), 0.01);
        level.First.ShouldBe(level.Second, 0.1);
        raised.Behind.ShouldBeLessThan(level.Behind - 0.02);
        raised.First.ShouldBeLessThan(raised.Second - 5.0);

        static (double Behind, double First, double Second) TwoLetters(int baseline)
        {
            TextBody body = Body("H", size: 10, warp: "textPlain");
            var run = (TextRun.Text)body.Paragraphs[0].Runs[0];
            TextParagraph two = body.Paragraphs[0] with
            {
                Runs = [run with { Properties = run.Properties! with { Baseline = baseline } }, run with { Characters = "H" }],
            };
            (double X, double Y)[] corners = Points(Standing(body with { Paragraphs = [two] }, TextVertical.WordArtVertical, TextWrap.None));
            double behind = Gap(corners);
            return (
                (behind - Frame.X) / Frame.W,
                Middle(corners.Where(at => at.X < behind)),
                Middle(corners.Where(at => at.X >= behind)));
        }

        static double Middle(IEnumerable<(double X, double Y)> corners) =>
            (corners.Min(static at => at.Y) + corners.Max(static at => at.Y)) / 2.0;
    }

    /// <summary>
    /// The mark of a list stands in a place of its own, and the text behind it at its margin or right behind the mark: the mark here
    /// is an H, too, and the text 30 points down, or none.
    /// </summary>
    /// <param name="margin">The margin in points.</param>
    /// <param name="begins">Where the letter stands below its mark.</param>
    [Theory]
    [InlineData(30, 30.0)]
    [InlineData(0, Cell)]
    public void The_mark_of_a_list_has_a_place_of_its_own_in_a_column(int margin, double begins)
    {
        TextBody body = Lined(Body("H", size: 10, warp: "textPlain"), TextAlignment.Left, "H");
        ParagraphProperties item = body.Paragraphs[0].Properties! with
        {
            MarginLeft = margin * 12_700,
            Indent = -margin * 12_700,
            Bullet = new TextBullet.Character("H"),
        };
        body = Standing(body with { Paragraphs = [body.Paragraphs[0] with { Properties = item }] }, TextVertical.WordArtVertical, TextWrap.None);

        ((Gap(Points(body)) - Frame.X) / Frame.W).ShouldBe(begins / (begins + High), 0.01);
    }

    /// <summary>
    /// A column without a letter counts as wide as it is: between two others, and as the last of them, where the letters end
    /// before it does (measured).
    /// </summary>
    [Fact]
    public void An_empty_column_counts_as_wide_as_it_is()
    {
        TextBody body = Standing(Lined(Body("H", size: 10, warp: "textPlain"), TextAlignment.Left, "H", "H"), TextVertical.WordArtVertical, TextWrap.None);
        var run = (TextRun.Text)body.Paragraphs[0].Runs[0];
        var empty = new TextParagraph(Properties: null, [], run.Properties);

        IrRect[] around = InkOfEach(body with { Paragraphs = [body.Paragraphs[0], empty, body.Paragraphs[1]] });
        around.Length.ShouldBe(2);
        ((around[0].Y - around[1].Y) / around[0].H).ShouldBe(2.0 * Column / Wide, 0.05);

        IrRect before = InkOfEach(body with { Paragraphs = [body.Paragraphs[0], empty] }).ShouldHaveSingleItem();
        before.H.ShouldBe(Frame.H * Wide / (((Column + Wide) / 2.0) + Column), 0.2);
        (before.Y + before.H).ShouldBe(Frame.Y + Frame.H, 0.05);
    }

    /// <summary>
    /// Of a text that is cut at its box the columns that do not stand in it whole are left out, and the first one stays in any
    /// case: of eight that are 13 points wide, seven stand in a hundred.
    /// </summary>
    [Fact]
    public void A_column_that_does_not_stand_in_a_cut_box_is_left_out()
    {
        Columns(10, TextOverflow.Overflow).ShouldBe(8);
        Columns(10, TextOverflow.Clip).ShouldBe(7);
        Columns(10, TextOverflow.Ellipsis).ShouldBe(7);
        Columns(90, TextOverflow.Clip).ShouldBe(1);

        static int Columns(int size, TextOverflow overflow)
        {
            TextBody body = Standing(
                Lined(Body("H", size, warp: "textPlain"), TextAlignment.Left, "H", "H", "H", "H", "H", "H", "H", "H"), TextVertical.WordArtVertical, TextWrap.Square);
            return InkOfEach(body with { Properties = body.Properties with { VerticalOverflow = overflow } }).Length;
        }
    }

    /// <summary>
    /// A line that cuts a word behind its first letter counts with its whole room, and not as far as that letter goes: of a word of
    /// two letters, each in a line of its own, the first stands away from the edge (measured).
    /// </summary>
    /// <param name="vertical">How the text stands.</param>
    /// <param name="size">A size of which one letter stands in a line and two do not.</param>
    [Theory]
    [InlineData(TextVertical.WordArtVertical, 20)]
    [InlineData(TextVertical.Vertical, 40)]
    public void A_line_of_one_letter_of_a_word_counts_with_its_room(TextVertical vertical, int size)
    {
        IrRect[] cut = InkOfEach(Standing(Body("HH", size, warp: "textPlain"), vertical, TextWrap.Square));
        cut.Length.ShouldBe(2);
        cut[0].X.ShouldBeGreaterThan(Frame.X + 3.0);
        Math.Abs(cut[0].Y - cut[1].Y).ShouldBeGreaterThan(5.0);

        // Two words of a letter each are lines of their own, and no word is cut.
        IrRect[] whole = InkOfEach(Standing(Lined(Body("H", size, warp: "textPlain"), TextAlignment.Left, "H", "H"), vertical, TextWrap.Square));
        whole.Length.ShouldBe(2);
        whole[0].X.ShouldBe(Frame.X, 0.05);
    }

    /// <summary>
    /// Blanks at the ends of a column count across the columns and not along them: the letter reaches both ends of the box, and no
    /// longer both sides.
    /// </summary>
    [Fact]
    public void Blanks_at_the_ends_of_a_column_count_across_it()
    {
        IrRect bare = Ink("HH");
        IrRect padded = Ink(" HH ");

        bare.W.ShouldBe(Frame.W, 0.1);
        bare.H.ShouldBe(Frame.H, 0.1);
        padded.W.ShouldBe(Frame.W, 0.1);
        padded.H.ShouldBe(Frame.H * Wide / Column, 0.5);

        static IrRect Ink(string text) =>
            InkOfEach(Standing(Body(text, size: 10, warp: "textPlain"), TextVertical.WordArtVertical, TextWrap.None)).ShouldHaveSingleItem();
    }

    /// <summary>
    /// Each line between paths of its own stands where its own letters put it: a margin before one of them moves neither, and a
    /// stacked one stands in the middle of its curves, however it is aligned (measured).
    /// </summary>
    [Fact]
    public void A_line_between_its_own_paths_stands_by_its_own_letters()
    {
        TextBody body = Lined(Body("H", size: 10, warp: "textDeflateInflate"), TextAlignment.Left, "Hop Hop Hop", "HopH");
        TextParagraph inner = body.Paragraphs[1] with { Properties = body.Paragraphs[1].Properties! with { MarginLeft = 254_000 } };

        IrRect[] level = InkOfEach(body with { Paragraphs = [body.Paragraphs[0], inner] });
        level[0].X.ShouldBe(Frame.X, 0.1);
        level[1].X.ShouldBe(Frame.X, 0.1);

        IrRect[] stacked = InkOfEach(Standing(body, TextVertical.WordArtVertical, TextWrap.None));
        stacked[0].W.ShouldBe(Frame.W, 0.2);
        stacked[1].W.ShouldBeLessThan(Frame.W - 20.0);
        (stacked[1].X + (stacked[1].W / 2.0)).ShouldBe(Frame.X + (Frame.W / 2.0), 0.2);
    }

    /// <summary>
    /// Stacked lines between paths of their own are as large a part of a long curve as of a short one, and a line that is thinner than
    /// the others lies at the one or the other edge of its room, as it is aligned (measured).
    /// </summary>
    [Fact]
    public void Stacked_lines_between_their_own_paths_fill_them_alike()
    {
        TextBody three = Lined(Body("H", size: 10), TextAlignment.Left, "HH", "HH", "HH");
        var curved = new ShapeGeometry.Preset("textDeflateInflateDeflate", [new GeometryGuide("adj", "val 3000")]);
        IrRect[] ink = InkOfEach(Standing(three with { Properties = three.Properties with { Warp = curved } }, TextVertical.WordArtVertical, TextWrap.None));
        ink.Length.ShouldBe(3);
        ink.ShouldAllBe(static one => Math.Abs(one.W - Frame.W) < 0.3);

        Below(TextAlignment.Left).ShouldBe(0.0, 0.1);
        Below(TextAlignment.Center).ShouldBe(Below(TextAlignment.Right) / 2.0, 0.5);
        Below(TextAlignment.Right).ShouldBeGreaterThan(10.0);

        // How much room there is below the last of two lines, an I under an H.
        static double Below(TextAlignment alignment)
        {
            IrRect thin = InkOfEach(Standing(
                Lined(Body("H", size: 10, warp: "textDeflateInflate"), alignment, "H", "I"), TextVertical.WordArtVertical, TextWrap.None))[1];
            return Frame.Y + Frame.H - thin.Y - thin.H;
        }
    }

    /// <summary>
    /// A turned or a stacked text in an envelope stands as Excel prints it, and is nothing to report but for an underline of the
    /// stacked one. East Asian and Mongolian text does not: Excel lays Chinese letters on their side there too. A text that has too
    /// many letters for its envelope, or a path in the place of it, stands without its warp, and as it always did.
    /// </summary>
    /// <param name="vertical">How the text stands.</param>
    /// <param name="warp">Its warp.</param>
    /// <param name="letters">How many letters it has.</param>
    /// <param name="underlined">Whether it has a line under it.</param>
    /// <param name="named">What each warning of it has in its sentence.</param>
    [Theory]
    [InlineData(TextVertical.Vertical, "textPlain", 3, true)]
    [InlineData(TextVertical.EastAsianVertical, "textPlain", 3, true, "@vert drawn as vert")]
    [InlineData(TextVertical.MongolianVertical, "textPlain", 3, false, "@vert drawn as vert")]
    [InlineData(TextVertical.WordArtVertical, "textPlain", 3, false)]
    [InlineData(TextVertical.WordArtVertical, "textPlain", 3, true, "an underline drawn under each letter of a stacked text")]
    [InlineData(TextVertical.WordArtVerticalRightToLeft, "textPlain", 3, true, "an underline drawn under each letter of a stacked text")]
    [InlineData(TextVertical.WordArtVertical, "textArchUp", 3, false, "a warp that leads vertical text along a path", "drawn as one stack")]
    [InlineData(TextVertical.WordArtVertical, "textPlain", 5_001, false, "more than 5,000 letters", "drawn as one stack")]
    [InlineData(TextVertical.EastAsianVertical, "textPlain", 5_001, false, "@vert drawn as vert", "more than 5,000 letters")]
    [InlineData(TextVertical.Vertical, "textPlain", 5_001, false, "more than 5,000 letters")]
    public void A_vertical_text_in_an_envelope_is_reported_only_where_it_differs(
        TextVertical vertical, string warp, int letters, bool underlined, params string[] named)
    {
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        TextBody body = Standing(
            Body(new string('H', letters), 10, warp, run => run with { Underline = underlined ? "sng" : null }), vertical, TextWrap.None);
        Painted(ShapeEffects.None, lined: false, content => content with { Text = body }, reports: report).ShouldNotBeEmpty();

        string[] said = Said(report);
        said.Length.ShouldBe(named.Length, string.Join(" / ", said));
        foreach ((string message, string part) in said.Zip(named))
        {
            message.ShouldContain(part);
        }
    }

    /// <summary>
    /// How much memory the letters of a text may take goes by their looks: every fill, line, effect and warp is one for each
    /// letter, and a gradient ten.
    /// </summary>
    [Fact]
    public void The_looks_of_letters_are_counted()
    {
        Looks(out TextRunProperties plain, out TextRunProperties dressed);

        ShapeTextLayout.LooksOf(Body("Hop", look: _ => plain), ThrownLetters.None).ShouldBe(0);
        ShapeTextLayout.LooksOf(Body("Hop", warp: "textPlain", look: _ => plain), ThrownLetters.None).ShouldBe(3 * 2);
        ShapeTextLayout.LooksOf(Body("Hop", look: _ => plain), ThrownLetters.All).ShouldBe(3 * 2);

        // A gradient, a line, a shadow, and once more the first two for the reflection.
        ShapeTextLayout.LooksOf(Body("Hop", look: _ => dressed), ThrownLetters.None).ShouldBe(3 * (10 + 1 + 1 + 11));

        // A title of thirty letters with a gradient, a line and a shadow can stand on 260 sheets.
        TextRunProperties title = dressed with { Effects = ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 12_700, 0) } };
        long each = ShapeTextLayout.LooksOf(Body(new string('a', 30), look: _ => title), ThrownLetters.None);
        (260 * each).ShouldBeLessThan(PictureEdits.MostLooks);
    }

    /// <summary>
    /// A text that brings the letters of the workbook to more looks than are drawn is plain and reported, and a smaller one behind it
    /// is drawn as ever.
    /// </summary>
    [Fact]
    public void A_workbook_has_only_so_many_looks_of_letters()
    {
        Looks(out _, out TextRunProperties dressed);
        PictureSources workbook = TestPictures.None;

        Of(4_000, workbook).ShouldBeEmpty();
        Of(4_000, workbook).ShouldHaveSingleItem().ShouldContain("more than 100,000 looks on all pages together");
        Of(200, workbook).ShouldBeEmpty();
        Of(4_000, TestPictures.None).ShouldBeEmpty();

        string[] Of(int letters, PictureSources sources)
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            TextBody body = Body("H" + new string(' ', letters - 1), look: _ => dressed);
            Painted(ShapeEffects.None, lined: false, content => content with { Text = body }, sources, reports: report)
                .OfType<ShapeTextOp>().ShouldHaveSingleItem();
            return Said(report);
        }
    }

    /// <summary>What a report says of the texts of shapes.</summary>
    private static string[] Said(ReportBuilder report) =>
    [
        .. LayoutReport.Seal(report).Warnings
            .Where(static warning => warning.Code == ShapeWarnings.TextApproximated)
            .Select(static warning => warning.Message),
    ];

    private static void Looks(out TextRunProperties plain, out TextRunProperties dressed)
    {
        plain = TextRunProperties.Inherited with { SizeHundredths = 1_000, Typeface = "Arial" };
        dressed = plain with
        {
            Fill = new Model.ShapeFill.Gradient(
                [new GradientStopEntry(0, ShapeColor.Of(Rgba.Black)), new GradientStopEntry(100_000, ShapeColor.Of(Rgba.White))],
                new GradientShading.Linear(0, Scaled: false),
                RotateWithShape: true,
                TileRect: null),
            Outline = Model.ShapeLine.Empty with { Width = 12_700, Fill = Red },
            Effects = ShapeEffects.None with
            {
                Shadow = new ShapeShadow(Black, 0, 12_700, 0),
                Reflection = new ShapeReflection(
                    0, 100_000, 0, 0, 100_000, 0, 5_400_000, -100_000, RectangleAlignment.Bottom, RotatesWithShape: true),
            },
        };
    }

    /// <summary>Where the second of two letters that lie beside each other begins.</summary>
    private static double Gap((double X, double Y)[] corners)
    {
        double[] across = [.. corners.Select(static at => at.X).Order()];
        return across[Enumerable.Range(1, across.Length - 1).MaxBy(at => across[at] - across[at - 1])];
    }

    private static TextBody Standing(TextBody body, TextVertical vertical, TextWrap wrap) =>
        body with { Properties = body.Properties with { Vertical = vertical, Wrap = wrap } };
}
