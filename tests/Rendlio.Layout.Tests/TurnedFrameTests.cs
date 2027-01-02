using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 step 3: where the lines of a turned text begin. The numbers are Excel's own, read off its PDF exports in pixels
/// of its printer, x from the left edge of the cell and y upwards from its foot.
/// </summary>
public sealed class TurnedFrameTests
{
    /// <summary>How far a line may begin from where Excel begins it, in pixels of the printer: 0.8 pt on paper.</summary>
    private const double TolerancePx = 6.5;

    /// <summary>The same for the lines of a leaning cell.</summary>
    private const double LeaningTolerancePx = 9.0;

    [Theory]
    [InlineData("Calibri", 10, 1, 45, HorizontalAlignment.Left, VerticalAlignment.Bottom, 564, 664.2, 139.1, 76, 15.1)]
    [InlineData("Arial", 11, 1, 20, HorizontalAlignment.Right, VerticalAlignment.Top, 564, 664, 167.4, 387, 496)]
    [InlineData("Times New Roman", 8, 1, -45, HorizontalAlignment.Left, VerticalAlignment.Bottom, 564, 664.2, 124.8, 17, 97.2)]
    [InlineData("Verdana", 14, 1, -75, HorizontalAlignment.Right, VerticalAlignment.Top, 564.2, 664.3, 253.1, 351.2, 608.3)]
    [InlineData("Courier New", 14, 1, 90, HorizontalAlignment.Left, VerticalAlignment.Bottom, 564.2, 664, 210, 122, 15)]
    [InlineData("Calibri", 10, 1, -90, HorizontalAlignment.Right, VerticalAlignment.Top, 564, 664.2, 147.5, 464, 649.3)]
    [InlineData("Arial", 8, 0.75, 75, HorizontalAlignment.Left, VerticalAlignment.Bottom, 423, 498.2, 98.9, 61, 5)]
    [InlineData("Times New Roman", 8, 0.75, 45, HorizontalAlignment.Right, VerticalAlignment.Top, 423, 498.2, 95.3, 338, 376.3)]
    [InlineData("Verdana", 8, 0.75, -20, HorizontalAlignment.Left, VerticalAlignment.Bottom, 423.3, 498, 99.4, 16, 39)]
    [InlineData("Courier New", 14, 0.75, -45, HorizontalAlignment.Right, VerticalAlignment.Top, 423.2, 498, 156.9, 230.2, 414)]
    [InlineData("Calibri", 24, 0.75, 90, HorizontalAlignment.Right, VerticalAlignment.Top, 423, 498.1, 245.1, 360, 230.1)]
    [InlineData("Arial", 11, 0.75, -90, HorizontalAlignment.Left, VerticalAlignment.Bottom, 423, 498.2, 130.2, 29, 137)]
    [InlineData("Times New Roman", 8, 0.5, 20, HorizontalAlignment.Left, VerticalAlignment.Bottom, 282, 332.2, 59.6, 21, -2)]
    [InlineData("Verdana", 10, 0.5, 75, HorizontalAlignment.Right, VerticalAlignment.Top, 282, 332.2, 81.7, 242, 227.2)]
    [InlineData("Courier New", 24, 0.5, -75, HorizontalAlignment.Left, VerticalAlignment.Bottom, 282, 332, 177.6, 25, 186)]
    [InlineData("Calibri", 24, 0.5, -20, HorizontalAlignment.Right, VerticalAlignment.Top, 282, 332.1, 157.3, 84, 218.1)]
    [InlineData("Arial", 11, 0.5, 90, HorizontalAlignment.Left, VerticalAlignment.Bottom, 282.2, 332.1, 89.5, 53, 4.1)]
    [InlineData("Times New Roman", 11, 0.5, -90, HorizontalAlignment.Right, VerticalAlignment.Top, 282, 332, 84, 233, 322)]
    [InlineData("Arial", 10, 0.6, 30, HorizontalAlignment.Left, VerticalAlignment.Center, 197, 299.2, 175.1, 36, 76)]
    [InlineData("Arial", 10, 0.45, -60, HorizontalAlignment.Right, VerticalAlignment.Center, 148, 355, 131.4, 42, 219)]
    [InlineData("Arial", 10, 0.6, 60, HorizontalAlignment.Center, VerticalAlignment.Top, 197, 299, 175.1, 72, 107)]
    [InlineData("Arial", 10, 0.45, -30, HorizontalAlignment.Center, VerticalAlignment.Bottom, 148.2, 355, 131.4, 12, 64)]
    [InlineData("Arial", 10, 0.4, 90, HorizontalAlignment.Right, VerticalAlignment.Center, 263, 199, 116.8, 247, 39)]
    [InlineData("Arial", 10, 0.6, -90, HorizontalAlignment.Left, VerticalAlignment.Center, 197, 299, 175.1, 24, 234)]
    public void One_line_begins_where_Excel_begins_it(
        string font,
        double sizePt,
        double scale,
        int angle,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        double widthPx,
        double heightPx,
        double lengthPx,
        double xPx,
        double yPx)
    {
        Placed(font, sizePt, scale, angle, horizontal, vertical, widthPx, heightPx, [lengthPx], leans: false).ShouldHaveSingleItem()
            .ShouldBeNear(xPx, yPx, TolerancePx);
    }

    /// <summary>A cell of 338 by 448 pixels with a border on every side, Arial 10 on a page at 60 %.</summary>
    /// <param name="angle">The angle.</param>
    /// <param name="horizontal">The side the text stands at.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    /// <param name="lengthsPx">How long the lines are.</param>
    /// <param name="xPx">Where Excel begins each.</param>
    /// <param name="yPx">And how high above the foot of the cell.</param>
    [Theory]
    [InlineData(45, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 391.9, 533.6, 511.4 }, new[] { 248.0, 236.0, 341.2 }, new[] { 103.0, 3.0, 20.0 })]
    [InlineData(-45, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 391.9, 533.6, 511.4 }, new[] { -32.0, -220.0, -290.0 }, new[] { 283.0, 384.2, 367.2 })]
    [InlineData(20, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 997.8, 453.0 }, new[] { 143.0, 843.3 }, new[] { 1.0, 190.0 })]
    [InlineData(-70, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 136.0, 62.0, 17.0, -15.0 }, new[] { 377.2, 398.2, 343.2, 248.0 })]
    [InlineData(90, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 128.0, 188.0, 248.0, 308.0 }, new[] { 4.0, 4.0, 4.0, 4.0 })]
    [InlineData(-90, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 282.0, 223.0, 164.0, 105.0 }, new[] { 400.2, 423.2, 364.2, 263.0 })]
    [InlineData(45, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 391.9, 533.6, 511.4 }, new[] { 176.0, 214.0, 310.2 }, new[] { 60.1, 10.1, 18.1 })]
    [InlineData(20, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 997.8, 453.0 }, new[] { 222.0, 662.3 }, new[] { 21.1, 116.1 })]
    [InlineData(-70, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 108.0, 38.0, -17.0, -67.0 }, new[] { 396.1, 407.1, 379.1, 332.1 })]
    [InlineData(90, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 92.0, 152.0, 212.0, 272.0 }, new[] { 23.1, 11.1, 41.1, 91.1 })]
    [InlineData(-90, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 246.0, 187.0, 128.0, 69.0 }, new[] { 418.1, 430.1, 400.1, 350.1 })]
    [InlineData(45, HorizontalAlignment.Left, VerticalAlignment.Top, new[] { 391.9, 533.6, 511.4 }, new[] { 104.0, 192.0, 280.2 }, new[] { 16.0, 16.0, 16.0 })]
    [InlineData(-45, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 391.9, 533.6, 511.4 }, new[] { -45.0, -233.0, -303.0 }, new[] { 296.3, 397.3, 380.2 })]
    [InlineData(20, HorizontalAlignment.Left, VerticalAlignment.Top, new[] { 997.8, 453.0 }, new[] { 297.0, 478.2 }, new[] { 41.0, 41.0 })]
    [InlineData(-70, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 129.0, 55.0, 10.0, -22.0 }, new[] { 395.2, 416.3, 361.2, 266.3 })]
    [InlineData(90, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 128.0, 188.0, 248.0, 308.0 }, new[] { 41.0, 18.0, 77.0, 178.3 })]
    [InlineData(-90, HorizontalAlignment.Left, VerticalAlignment.Top, new[] { 391.9, 416.9, 355.8, 258.4 }, new[] { 210.0, 151.0, 92.0, 33.0 }, new[] { 437.2, 437.2, 437.2, 437.2 })]
    [InlineData(45, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 119.5 }, new[] { 631.2 }, new[] { 311.0 })]
    [InlineData(-45, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 119.5 }, new[] { -145.0 }, new[] { 396.0 })]
    [InlineData(-70, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 119.5 }, new[] { 123.0 }, new[] { 416.0 })]
    [InlineData(90, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 119.5 }, new[] { 314.0 }, new[] { 317.0 })]
    [InlineData(-90, HorizontalAlignment.Right, VerticalAlignment.Top, new[] { 119.5 }, new[] { 282.0 }, new[] { 437.0 })]
    [InlineData(45, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 119.5 }, new[] { 361.2 }, new[] { 157.0 })]
    [InlineData(-45, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 119.5 }, new[] { -107.0 }, new[] { 242.0 })]
    [InlineData(20, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 119.5 }, new[] { 727.2 }, new[] { 173.0 })]
    [InlineData(-70, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 119.5 }, new[] { 49.0 }, new[] { 267.0 })]
    [InlineData(90, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 119.5 }, new[] { 185.0 }, new[] { 161.0 })]
    public void The_lines_of_a_leaning_cell_begin_where_Excel_begins_them(
        int angle, HorizontalAlignment horizontal, VerticalAlignment vertical, double[] lengthsPx, double[] xPx, double[] yPx)
    {
        ArgumentNullException.ThrowIfNull(lengthsPx);
        ArgumentNullException.ThrowIfNull(xPx);
        ArgumentNullException.ThrowIfNull(yPx);

        Place[] places = Placed("Arial", 10, 0.6, angle, horizontal, vertical, 338, 448, lengthsPx, leans: true);

        places.Length.ShouldBe(xPx.Length);
        for (int line = 0; line < places.Length; line++)
        {
            places[line].ShouldBeNear(xPx[line], yPx[line], LeaningTolerancePx);
        }
    }

    /// <summary>
    /// Lines of unlike length in a leaning cell of 517 by 747 pixels, Arial 10 on a page at 100 %: the first one stands next to
    /// the side that a falling block leans on, whether it is the longest or not.
    /// </summary>
    /// <param name="angle">The angle.</param>
    /// <param name="horizontal">The side the text stands at.</param>
    /// <param name="lengthsPx">How long the lines are.</param>
    /// <param name="xPx">Where Excel begins each.</param>
    /// <param name="yPx">And how high above the foot of the cell.</param>
    [Theory]
    [InlineData(-45, HorizontalAlignment.Left, new[] { 199.2, 518.7, 189.9 }, new[] { 170.0, 24.0, -122.0 }, new[] { 370.0, 370.0, 371.0 })]
    [InlineData(-70, HorizontalAlignment.Left, new[] { 199.2, 518.7, 189.9 }, new[] { 171.0, 60.0, -49.0 }, new[] { 491.0, 491.0, 490.0 })]
    [InlineData(45, HorizontalAlignment.Left, new[] { 199.2, 518.7, 189.9 }, new[] { 151.0, 297.0, 443.0 }, new[] { 8.0, 8.0, 8.0 })]
    [InlineData(70, HorizontalAlignment.Left, new[] { 199.2, 518.7, 189.9 }, new[] { 111.0, 221.0, 331.0 }, new[] { 9.0, 9.0, 9.0 })]
    [InlineData(-45, HorizontalAlignment.Center, new[] { 199.2, 518.7, 189.9 }, new[] { 306.0, 49.0, 18.0 }, new[] { 259.0, 370.0, 256.0 })]
    [InlineData(-70, HorizontalAlignment.Center, new[] { 199.2, 518.7, 189.9 }, new[] { 305.0, 140.0, 86.0 }, new[] { 343.0, 491.0, 338.0 })]
    [InlineData(45, HorizontalAlignment.Center, new[] { 199.2, 518.7, 189.9 }, new[] { 287.0, 322.0, 583.0 }, new[] { 119.0, 8.0, 123.0 })]
    [InlineData(70, HorizontalAlignment.Center, new[] { 199.2, 518.7, 189.9 }, new[] { 245.0, 301.0, 466.0 }, new[] { 157.0, 9.0, 161.0 })]
    [InlineData(-45, HorizontalAlignment.Center, new[] { 240.8, 555.7 }, new[] { 205.0, -53.0 }, new[] { 290.0, 402.0 })]
    [InlineData(-45, HorizontalAlignment.Right, new[] { 199.2, 518.7, 189.9 }, new[] { 222.0, -146.0, -64.0 }, new[] { 148.0, 370.0, 142.0 })]
    [InlineData(-70, HorizontalAlignment.Right, new[] { 199.2, 518.7, 189.9 }, new[] { 332.0, 114.0, 115.0 }, new[] { 196.0, 491.0, 187.0 })]
    [InlineData(45, HorizontalAlignment.Right, new[] { 199.2, 518.7, 189.9 }, new[] { 425.0, 349.0, 723.0 }, new[] { 230.0, 8.0, 236.0 })]
    public void Leaning_lines_of_unlike_length_begin_where_Excel_begins_them(
        int angle, HorizontalAlignment horizontal, double[] lengthsPx, double[] xPx, double[] yPx)
    {
        ArgumentNullException.ThrowIfNull(lengthsPx);
        ArgumentNullException.ThrowIfNull(xPx);
        ArgumentNullException.ThrowIfNull(yPx);

        Place[] places = Placed("Arial", 10, 1.0, angle, horizontal, VerticalAlignment.Bottom, 517, 747, lengthsPx, leans: true);

        for (int line = 0; line < places.Length; line++)
        {
            places[line].ShouldBeNear(xPx[line], yPx[line], LeaningTolerancePx);
        }
    }

    /// <summary>
    /// In a row of 121 pixels Excel breaks "Dept" behind "ep" and "Total" behind "To", lines of 94 and 93 pixels, and puts the
    /// "o" of "Comments", with which a line would have 97, on the next one.
    /// </summary>
    /// <param name="angle">The angle.</param>
    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public void A_line_at_a_right_angle_is_as_long_as_Excel_makes_it(int angle)
    {
        const double PixelPt = PrintedGrid.PrinterPixelPt;
        var frame = new TurnedFrame(
            ExcelFonts.Of(new FontKey("Calibri", Bold: false, Italic: false)), 11.0, 1.0, angle, 400.0 * PixelPt, 121.0 * PixelPt, leans: false, italic: false, merged: false);

        (frame.DividedPt / PixelPt).ShouldBeInRange(94.0, 96.9);
    }

    /// <summary>
    /// The longest line that Excel printed of a text it divided, and the shortest that it did not: with one letter more. Random
    /// letters, in rows of two heights.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="sizePt">Its size.</param>
    /// <param name="scale">The scale of the page.</param>
    /// <param name="angle">The angle.</param>
    /// <param name="heightPx">The height of the row on paper.</param>
    /// <param name="what">Whether the cell is merged or its text italic.</param>
    /// <param name="longestPx">The longest line.</param>
    /// <param name="tooLongPx">The shortest that had no room.</param>
    [Theory]
    [InlineData("Calibri", 11, 1, 75, 390, "", 345, 346)]
    [InlineData("Calibri", 8, 1, 37, 307, "", 372, 373)]
    [InlineData("Calibri", 14, 1, 60, 481, "", 433, 438)]
    [InlineData("Calibri", 18, 1, 88, 977, "", 930, 932)]
    [InlineData("Calibri", 24, 1, 25, 1276, "", 2423, 2425)]
    [InlineData("Calibri", 36, 1, 30, 1096, "", 1464, 1469)]
    [InlineData("Arial", 20, 1, 15, 1077, "", 3361, 3366)]
    [InlineData("Verdana", 9, 1, 52, 340, "", 329, 330)]
    [InlineData("Segoe UI", 10, 1, 80, 365, "", 321, 324)]
    [InlineData("Tahoma", 10, 1, 45, 365, "", 384, 387)]
    [InlineData("Calibri", 11, 0.6, 10, 373, "", 1704, 1706)]
    [InlineData("Calibri", 11, 0.85, 20, 332, "", 664, 668)]
    [InlineData("Calibri", 11, 1.4, -75, 869, "", 817, 823)]
    [InlineData("Verdana", 9, 1.4, 85, 476, "", 425, 435)]
    [InlineData("Calibri", 24, 0.6, 37, 766, "", 1030, 1034)]
    [InlineData("Calibri", 11, 1, 15, 390, "merged", 994, 1001)]
    [InlineData("Calibri", 11, 1, 75, 621, "merged", 576, 577)]
    [InlineData("Calibri", 11, 1, -90, 621, "merged", 588, 593)]
    [InlineData("Arial", 10, 1, 45, 621, "merged", 737, 741)]
    [InlineData("Calibri", 11, 0.6, 30, 373, "merged", 581, 590)]
    [InlineData("Calibri", 11, 1, 30, 390, "italic", 527, 529)]
    [InlineData("Calibri", 11, 1, 90, 621, "italic", 579, 582)]
    public void A_line_of_a_divided_text_is_as_long_as_Excel_makes_it(
        string font, double sizePt, double scale, int angle, double heightPx, string what, double longestPx, double tooLongPx)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / scale;
        bool italic = what == "italic";
        var frame = new TurnedFrame(
            ExcelFonts.Of(new FontKey(font, Bold: false, Italic: italic)),
            sizePt,
            scale,
            angle,
            400.0 * pixelPt,
            heightPx * pixelPt,
            leans: false,
            italic,
            merged: what == "merged");

        (frame.DividedPt / pixelPt).ShouldBeInRange(longestPx - 1.5, tooLongPx + 1.5);
    }

    /// <summary>Two lines, "two" and "lines", in a cell of 517 by 598 pixels, Calibri 11 with an accounting underline.</summary>
    /// <param name="angle">The angle.</param>
    /// <param name="horizontal">The side the text stands at.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    /// <param name="xPx">Where Excel begins each.</param>
    /// <param name="yPx">And how high above the foot of the cell.</param>
    [Theory]
    [InlineData(45, HorizontalAlignment.Left, VerticalAlignment.Bottom, new[] { 82.5, 279.5 }, new[] { 18.5, 18.5 })]
    [InlineData(45, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 127.5, 315.5 }, new[] { 208.5, 199.5 })]
    [InlineData(-45, HorizontalAlignment.Right, VerticalAlignment.Bottom, new[] { 315.5, 100.5 }, new[] { 121.5, 140.5 })]
    [InlineData(-45, HorizontalAlignment.Center, VerticalAlignment.Center, new[] { 278.5, 72.5 }, new[] { 311.5, 321.5 })]
    public void Slanted_lines_with_an_accounting_underline_begin_where_Excel_begins_them(
        int angle, HorizontalAlignment horizontal, VerticalAlignment vertical, double[] xPx, double[] yPx)
    {
        ArgumentNullException.ThrowIfNull(xPx);
        ArgumentNullException.ThrowIfNull(yPx);

        Place[] places = Placed("Calibri", 11, 1, angle, horizontal, vertical, 517, 598, [143, 167], leans: false, UnderlineKind.SingleAccounting);

        places.Length.ShouldBe(xPx.Length);
        for (int line = 0; line < places.Length; line++)
        {
            places[line].ShouldBeNear(xPx[line], yPx[line], TolerancePx);
        }
    }

    /// <summary>
    /// How many lines of six Excel prints at a right angle in columns of 116 to 466 pixels: fewer where each has an accounting
    /// underline, and upwards as many as downwards.
    /// </summary>
    /// <param name="font">The font.</param>
    /// <param name="sizePt">Its size.</param>
    /// <param name="underline">The underline.</param>
    /// <param name="lines">The lines in each column.</param>
    [Theory]
    [InlineData("Calibri", 11, UnderlineKind.None, new[] { 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4, 4, 4 })]
    [InlineData("Calibri", 11, UnderlineKind.SingleAccounting, new[] { 1, 1, 1, 2, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 3, 4 })]
    [InlineData("Calibri", 11, UnderlineKind.DoubleAccounting, new[] { 1, 1, 1, 2, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 3, 4 })]
    [InlineData("Arial", 10, UnderlineKind.SingleAccounting, new[] { 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4, 4, 4 })]
    [InlineData("Arial", 10, UnderlineKind.DoubleAccounting, new[] { 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 4 })]
    public void As_many_lines_stand_in_a_column_as_Excel_prints(string font, double sizePt, UnderlineKind underline, int[] lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        double[] columnsPx = [116, 141, 163, 188, 210, 235, 257, 282, 304, 329, 351, 376, 398, 423, 445, 466];

        Counted(90).ShouldBe(lines);
        Counted(-90).ShouldBe(lines);

        int[] Counted(int angle) =>
            [.. columnsPx.Select(widthPx => Framed(font, sizePt, 1, angle, widthPx, 332, leans: false, underline).LinesWithRoom)];
    }

    /// <summary>
    /// "1234.5" on the right of a cell of 564 by 498 pixels whose borders lean with it, falling at 45 degrees, in Calibri 11:
    /// Excel moves it 24 pixels to the left for an accounting underline. Here it moves half as far, and never away from there.
    /// </summary>
    [Fact]
    public void In_a_leaning_cell_an_accounting_underline_brings_falling_text_nearer_to_where_Excel_sets_it()
    {
        At(UnderlineKind.None).ShouldBe(209.4, LeaningTolerancePx);
        At(UnderlineKind.SingleAccounting).ShouldBe(185.2, LeaningTolerancePx + 6.0);

        static double At(UnderlineKind underline) => Placed(
            "Calibri", 11, 1, -45, HorizontalAlignment.Right, VerticalAlignment.Bottom, 564, 498, [256], leans: true, underline).ShouldHaveSingleItem().XPx;
    }

    private static TurnedFrame Framed(
        string font, double sizePt, double scale, int angle, double widthPx, double heightPx, bool leans, UnderlineKind underline)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / scale;
        ExcelFont excel = ExcelFonts.Of(new FontKey(font, Bold: false, Italic: false));
        return new TurnedFrame(
            excel, sizePt, scale, angle, widthPx * pixelPt, heightPx * pixelPt, leans, italic: false, merged: false,
            excel.PrintedUnderlinePx(sizePt * scale, underline) * pixelPt);
    }

    private static Place[] Placed(
        string font,
        double sizePt,
        double scale,
        int angle,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        double widthPx,
        double heightPx,
        double[] lengthsPx,
        bool leans,
        UnderlineKind underline = UnderlineKind.None)
    {
        double pixelPt = PrintedGrid.PrinterPixelPt / scale;
        TurnedFrame frame = Framed(font, sizePt, scale, angle, widthPx, heightPx, leans, underline);
        ContentEdge edge = horizontal switch
        {
            HorizontalAlignment.Left => ContentEdge.Left,
            HorizontalAlignment.Center => ContentEdge.Center,
            _ => ContentEdge.Right,
        };
        ContentEdge along = Math.Abs(angle) != 90 ? edge
            : vertical == VerticalAlignment.Center ? ContentEdge.Center
            : vertical == VerticalAlignment.Bottom == angle > 0 ? ContentEdge.Left
            : ContentEdge.Right;

        return
        [
            .. frame.Place([.. lengthsPx.Select(length => length * pixelPt)], edge, vertical, along, spread: false, leftPt: 0.0, rightPt: 0.0)
                .Select(at => new Place(at.XPt / pixelPt, heightPx - (at.YPt / pixelPt))),
        ];
    }

    private readonly record struct Place(double XPx, double YPx)
    {
        internal void ShouldBeNear(double xPx, double yPx, double tolerancePx)
        {
            XPx.ShouldBe(xPx, tolerancePx, "along the row");
            YPx.ShouldBe(yPx, tolerancePx, "above the foot");
        }
    }
}
