using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="RepeatedPictures"/>: a picture that is repeated smaller than it has been before is drawn larger than the
/// file states (FS-05 §7.1). Every length here with two places is one that Excel 16.0.20625 printed on 31 December 2026,
/// most of them from the workbooks that <c>tools/oracle-probe/fs01-gradients.py</c> calls <c>repeated-...</c>.
/// </summary>
public sealed class RepeatedPicturesTests
{
    /// <summary>What two numbers off Excel's page are apart that it writes with four figures.</summary>
    private const double Printed = 0.07;

    private static readonly ChartPicture Quarters = new("xl/media/image1.png", null, null, null, null, OtherEffects: false);

    /// <summary>
    /// A picture of so many dots a side that has been 0.75 pt a dot, and then one between a dot of the printer and 2.18
    /// for each of its own, and on both sides of these two borders.
    /// </summary>
    [Theory]
    [InlineData(64, 0.98, 7.56)]
    [InlineData(64, 1.01, 23.64)]
    [InlineData(64, 2.17, 23.18)]
    [InlineData(64, 2.20, 16.89)]
    [InlineData(100, 0.99, 11.88)]
    [InlineData(100, 1.00, 36.36)]
    [InlineData(100, 1.50, 36.73)]
    [InlineData(100, 2.18, 36.33)]
    [InlineData(100, 2.19, 26.28)]
    [InlineData(250, 0.99, 29.64)]
    [InlineData(250, 1.00, 90.35)]
    [InlineData(250, 2.18, 90.32)]
    [InlineData(250, 2.19, 65.69)]
    [InlineData(1000, 1.50, 360.68)]
    public void One_that_has_been_larger_is_drawn_too_large(int dots, double printerDots, double drawn)
    {
        var held = new RepeatedPictures();
        double full = 0.75 * dots;

        Use(held, dots, dots, full, full).ShouldBe((full, full));
        (double width, double height) = Use(held, dots, dots, printerDots * dots * 0.12, printerDots * dots * 0.12);

        width.ShouldBe(drawn, Printed);
        height.ShouldBe(drawn, Printed);
    }

    /// <summary>
    /// Piled up in bars of 39 pt, then of 44.57, of 34.67 and of 39 again: the first and each larger one have the
    /// width of their bar, the smaller ones after them have not.
    /// </summary>
    [Fact]
    public void The_first_one_and_every_larger_one_have_the_size_stated()
    {
        var held = new RepeatedPictures();

        double Bar(double width) => Use(held, 256, 256, width, width).Width;

        Bar(39.0).ShouldBe(39.0);
        Bar(39.0).ShouldBe(39.0);
        Bar(312.0 / 7.0).ShouldBe(312.0 / 7.0);
        Bar(312.0 / 9.0).ShouldBe(44.42, Printed);
        Bar(39.0).ShouldBe(44.42, Printed);
    }

    /// <summary>Width and height go each by itself, a picture of 100 by 100 dots having been 75 by 75 pt.</summary>
    [Theory]
    [InlineData(13.2, 25.2, 36.66, 36.52)]
    [InlineData(25.2, 13.2, 36.52, 36.66)]
    [InlineData(27.6, 18.0, 27.6, 36.73)]
    [InlineData(18.0, 27.6, 36.73, 27.6)]
    [InlineData(6.0, 18.0, 6.0, 18.0)]
    [InlineData(18.0, 6.0, 18.0, 6.0)]
    public void Each_side_goes_by_itself(double width, double height, double drawnWidth, double drawnHeight)
    {
        var held = new RepeatedPictures();
        Use(held, 100, 100, 75.0, 75.0);

        (double across, double down) = Use(held, 100, 100, width, height);

        across.ShouldBe(drawnWidth, Printed);
        down.ShouldBe(drawnHeight, Printed);
    }

    /// <summary>
    /// A side below one dot of the printer for each of its own makes another picture of it, and the other side follows
    /// what that one has been: 100 dots at 50 across, and 110 and then 100 down.
    /// </summary>
    [Fact]
    public void One_that_is_made_smaller_has_its_own_past()
    {
        var held = new RepeatedPictures();
        Use(held, 100, 100, 75.0, 75.0);

        Use(held, 100, 100, 6.0, 13.2).ShouldBe((6.0, 13.2));
        (double width, double height) = Use(held, 100, 100, 6.0, 12.0);

        width.ShouldBe(6.0);
        height.ShouldBe(12.0 * 36.0 / 33.0, 1e-9);
    }

    /// <summary>One longer than 1,536 dots is made as small as that first, both sides alike.</summary>
    [Theory]
    [InlineData(1600, 400, 553.18, 138.51)]
    [InlineData(400, 1600, 138.51, 553.18)]
    public void A_large_picture_has_no_more_than_1536_dots(int across, int down, double drawnWidth, double drawnHeight)
    {
        var held = new RepeatedPictures();
        Use(held, across, down, 0.75 * across, 0.75 * down);

        (double width, double height) = Use(held, across, down, 0.19 * 0.75 * across, 0.19 * 0.75 * down);

        width.ShouldBe(drawnWidth, 0.5);
        height.ShouldBe(drawnHeight, 0.5);
    }

    /// <summary>
    /// Another part, another crop, another opacity and an effect make another picture, which has not been larger; how
    /// it is laid makes none, and neither does a second part that holds the same bytes.
    /// </summary>
    [Fact]
    public void Another_picture_has_another_past()
    {
        var held = new RepeatedPictures();
        Use(held, 100, 100, 75.0, 75.0);

        foreach (ChartPicture other in (ChartPicture[])
            [
                Quarters with { ImagePartName = "xl/media/image2.png" },
                Quarters with { Crop = new PictureCrop(1_000, 0, 0, 0) },
                Quarters with { Alpha = 40_000 },
                Quarters with { OtherEffects = true },
            ])
        {
            held.Of(other, Dots(100, 100))(18.0, 18.0).ShouldBe((18.0, 18.0));
        }

        ChartPicture laid = Quarters with { Tile = new ChartPictureTile(1.0, 2.0, 0.5, 0.5, "ctr"), Format = "stackScale", StackUnit = 3.0 };
        held.Of(laid, Dots(100, 100))(18.0, 18.0).Width.ShouldBe(36.73, Printed);

        ChartImage known = Dots(100, 100) with { Digest = "00" };
        held.Of(Quarters, known)(75.0, 75.0).ShouldBe((75.0, 75.0));
        held.Of(Quarters with { ImagePartName = "xl/media/image2.png" }, known)(18.0, 18.0).Width.ShouldBe(36.73, Printed);
    }

    /// <summary>A picture whose dots nobody knows has the size stated, and no length however odd is anything but a length.</summary>
    [Fact]
    public void Odd_sizes_are_still_sizes()
    {
        var held = new RepeatedPictures();
        Func<double, double, (double Width, double Height)> unknown = held.Of(Quarters, new ChartImage(75.0, 75.0, static _ => []));
        unknown(75.0, 75.0).ShouldBe((75.0, 75.0));
        unknown(18.0, 18.0).ShouldBe((18.0, 18.0));

        foreach (double side in (double[])[1e9, 1e300, 1e-9, 1e-300, 0.12, 0.05])
        {
            (double width, double height) = Use(held, 1, int.MaxValue, side, side);
            (double.IsFinite(width) && width >= side).ShouldBeTrue();
            (double.IsFinite(height) && height >= side).ShouldBeTrue();
        }
    }

    private static (double Width, double Height) Use(RepeatedPictures held, int across, int down, double width, double height) =>
        held.Of(Quarters, Dots(across, down))(width, height);

    private static ChartImage Dots(int across, int down) =>
        new(0.75 * across, 0.75 * down, static _ => []) { DotsAcross = across, DotsDown = down };
}
