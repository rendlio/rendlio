using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="ChartPictures"/>: a picture as the fill of a chart's element takes it (FS-05 §7.1), with its own size,
/// what is cut off it, and how much shows through.
/// </summary>
public sealed class ChartPicturesTests : IDisposable
{
    private readonly ResourceGovernor _governor = new(ResourceLimits.Defaults, CancellationToken.None);

    public void Dispose() => _governor.Dispose();

    private const string Part = "xl/media/image1.png";

    private static readonly IrRect Place = new(10.0, 20.0, 80.0, 40.0);

    /// <summary>A picture is as large as its pixels at the density it states, and at 96 to the inch where it states none.</summary>
    [Fact]
    public void Its_own_size_goes_by_the_density_it_states()
    {
        Picture(density: null).ShouldNotBeNull().ShouldSatisfyAllConditions(
            static picture => picture.Width.ShouldBe(1.5, 1e-9),
            static picture => picture.Height.ShouldBe(1.5, 1e-9));
        Picture(density: (192.0, 72.0)).ShouldNotBeNull().ShouldSatisfyAllConditions(
            static picture => picture.Width.ShouldBe(0.75, 1e-9),
            static picture => picture.Height.ShouldBe(2.0, 1e-9),
            static picture => (picture.DotsAcross, picture.DotsDown).ShouldBe((2, 2)));
    }

    [Fact]
    public void It_covers_the_place_it_is_given()
    {
        FramePicture picture = Picture().ShouldNotBeNull();

        picture.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().Rect.ShouldBe(Place);
        picture.Paint(new IrRect(0.0, 0.0, 1.0, 2.0)).OfType<IrImageOp>().ShouldHaveSingleItem().Rect.ShouldBe(new IrRect(0.0, 0.0, 1.0, 2.0));
    }

    /// <summary>What a crop cuts off is not there; what it leaves covers the whole place, and the picture's own size is as before (measured).</summary>
    [Fact]
    public void A_crop_leaves_the_size_of_a_picture()
    {
        FramePicture picture = Picture(new PictureCrop(50_000, 0, 0, 0)).ShouldNotBeNull();

        picture.Width.ShouldBe(1.5, 1e-9);
        picture.Height.ShouldBe(1.5, 1e-9);
        (picture.DotsAcross, picture.DotsDown).ShouldBe((1, 2));
        Bounds(picture).ShouldBe(Place);
    }

    /// <summary>A crop below nought adds paper round the picture, which then covers its share of the place.</summary>
    [Fact]
    public void A_crop_below_nought_adds_room_beside_the_picture()
    {
        FramePicture picture = Picture(new PictureCrop(-100_000, 0, 0, 0)).ShouldNotBeNull();

        picture.Width.ShouldBe(1.5, 1e-9);
        IrRect image = picture.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().Rect;
        image.X.ShouldBe(50.0, 1e-6);
        image.W.ShouldBe(40.0, 1e-6);
        image.H.ShouldBe(40.0, 1e-6);
    }

    [Fact]
    public void One_that_is_made_translucent_is_another_picture_than_the_opaque_one()
    {
        PictureSources sources = Sources(density: null);
        var pictures = new ChartPictures(sources, LayoutReport.Builder());

        int opaque = pictures.Picture(Part, crop: null, alpha: null)!.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().ImageId;
        int faint = pictures.Picture(Part, crop: null, alpha: 40_000)!.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().ImageId;

        faint.ShouldNotBe(opaque);
    }

    /// <summary>On a sheet in black and white it is grey, like every other picture there.</summary>
    [Fact]
    public void One_on_a_sheet_in_black_and_white_is_another_picture_than_the_coloured_one()
    {
        PictureSources sources = Sources(density: null);

        int coloured = new ChartPictures(sources, LayoutReport.Builder()).Picture(Part, null, null)!.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().ImageId;
        int grey = new ChartPictures(sources, LayoutReport.Builder(), isGrey: true).Picture(Part, null, null)!.Paint(Place).OfType<IrImageOp>().ShouldHaveSingleItem().ImageId;

        grey.ShouldNotBe(coloured);
    }

    /// <summary>Two parts with the same bytes are known as one picture.</summary>
    [Fact]
    public void A_picture_is_known_by_its_bytes()
    {
        MediaImage one = PictureFramePainterTests.Media(Part).Values.Single();
        byte[] other = [.. one.Bytes.Span, 0];
        var media = new Dictionary<string, MediaImage>(StringComparer.OrdinalIgnoreCase)
        {
            ["a"] = one with { PartName = "a" },
            ["b"] = one with { PartName = "b", Bytes = one.Bytes.ToArray() },
            ["c"] = one with { PartName = "c", Bytes = other },
        };
        var pictures = new ChartPictures(TestPictures.None with { Images = new ImageTable(media), Governor = _governor }, LayoutReport.Builder());

        string digest = pictures.Picture("a", null, null).ShouldNotBeNull().Digest;
        pictures.Picture("b", new PictureCrop(50_000, 0, 0, 0), null).ShouldNotBeNull().Digest.ShouldBe(digest);
        pictures.Picture("c", null, null).ShouldNotBeNull().Digest.ShouldNotBe(digest);
    }

    /// <summary>A part the workbook has no picture for, and a crop that leaves nothing of it.</summary>
    [Fact]
    public void There_is_none_where_there_is_nothing_to_draw()
    {
        new ChartPictures(Sources(density: null), LayoutReport.Builder()).Picture("xl/media/image9.png", null, null).ShouldBeNull();
        Picture(new PictureCrop(60_000, 0, 60_000, 0)).ShouldBeNull();
    }

    private FramePicture? Picture(PictureCrop? crop = null, (double X, double Y)? density = null) =>
        new ChartPictures(Sources(density), LayoutReport.Builder()).Picture(Part, crop, alpha: null);

    /// <summary>What is seen of the picture in its place: the image, and the clip where it is drawn under one.</summary>
    private static IrRect Bounds(FramePicture picture)
    {
        IReadOnlyList<IrOp> ops = picture.Paint(Place);
        IrRect image = ops.OfType<IrImageOp>().ShouldHaveSingleItem().Rect;
        return ops.OfType<IrClipRectOp>().SingleOrDefault()?.Rect ?? image;
    }

    private PictureSources Sources((double X, double Y)? density)
    {
        IReadOnlyDictionary<string, MediaImage> media = PictureFramePainterTests.Media(Part)
            .ToDictionary(static one => one.Key, one => one.Value with { DotsPerInch = density }, StringComparer.OrdinalIgnoreCase);
        return TestPictures.None with { Images = new ImageTable(media), Governor = _governor };
    }
}
