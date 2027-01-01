using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>A picture that fills an element of a chart, ready to be drawn into any rectangle of a page.</summary>
public sealed class FramePicture
{
    private readonly Func<IrRect, IReadOnlyList<IrOp>> _paint;

    internal FramePicture(
        double width, double height, int dotsAcross, int dotsDown, string digest, Func<IrRect, IReadOnlyList<IrOp>> paint)
    {
        (Width, Height, DotsAcross, DotsDown, Digest, _paint) = (width, height, dotsAcross, dotsDown, digest, paint);
    }

    /// <summary>How wide it is at its own size, in points, which a crop does not change (measured).</summary>
    public double Width { get; }

    /// <summary>How high.</summary>
    public double Height { get; }

    /// <summary>How many of its dots a crop leaves across.</summary>
    public int DotsAcross { get; }

    /// <summary>How many it leaves down.</summary>
    public int DotsDown { get; }

    /// <summary>The SHA-256 of the whole picture's bytes, by which two parts that hold the same one are known.</summary>
    public string Digest { get; }

    /// <summary>Its ops for one rectangle, in page points. An image is in the document from the first of them on.</summary>
    /// <param name="place">The rectangle.</param>
    /// <returns>The ops.</returns>
    public IReadOnlyList<IrOp> Paint(IrRect place) => _paint(place);
}

/// <summary>
/// The pictures of a workbook as the fills of its charts take them: cut, made translucent and entered into the
/// document by the arm that draws the anchored ones (FS-03 §14.1).
/// </summary>
/// <param name="sources">What the layout run draws pictures from.</param>
/// <param name="report">The run's accumulator, for a picture that turns out not to decode.</param>
/// <param name="isGrey">Whether the sheet prints in black and white (FS-03 §5.5), where every picture is grey.</param>
internal sealed class ChartPictures(PictureSources sources, ReportBuilder report, bool isGrey = false)
{
    /// <summary>What a picture is taken to have that states nothing (FS-05 §7.1, measured).</summary>
    private const double DefaultDotsPerInch = 96.0;

    private const double PointsPerInch = 72.0;

    /// <summary>The picture of one part.</summary>
    /// <param name="partName">The part.</param>
    /// <param name="crop">What is cut off, or <see langword="null"/>.</param>
    /// <param name="alpha">How opaque it is, in thousandths of a percent, or <see langword="null"/> for as it is.</param>
    /// <returns>The picture, or <see langword="null"/> when there is none that can be drawn.</returns>
    internal FramePicture? Picture(string partName, PictureCrop? crop, int? alpha)
    {
        if (PictureFramePainter.Payload(PictureSource.Embedded, partName, sources) is not { } image)
        {
            return null;
        }

        PictureCrop? cut = PictureFramePainter.Cropped(crop);
        if (cut is { } sides && !PictureWindow.LeavesAPixel(sides, image))
        {
            return null;
        }

        // Over a rectangle of one by one, so that the plan's own is the share of any other it covers: all of it,
        // but for a crop that adds paper round the picture.
        var whole = new IrRect(0.0, 0.0, 1.0, 1.0);
        var box = new PictureBox(whole, ShapeTransform.Identity);
        PictureRecolour? recolour = alpha is null ? null : new PictureRecolour(Alpha: alpha);
        if (PictureFramePainter.Lay(box, cut, recolour, isGrey, image, sources, report) is not { } plan)
        {
            return null;
        }

        IrRect share = plan.SheetRect;
        PixelWindow left = PictureWindow.Of(whole, cut, image).Window;
        (double across, double down) = image.DotsPerInch ?? (DefaultDotsPerInch, DefaultDotsPerInch);
        return new FramePicture(
            image.Width / across * PointsPerInch,
            image.Height / down * PointsPerInch,
            left.Width,
            left.Height,
            sources.Images.DigestOf(image),
            place => plan.PaintIn(new IrRect(
                place.X + (share.X * place.W),
                place.Y + (share.Y * place.H),
                share.W * place.W,
                share.H * place.H)));
    }
}
