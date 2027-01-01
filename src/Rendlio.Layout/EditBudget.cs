using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>
/// The workbook-total budget of FS-12 §5's <c>RENDLIO_MAX_EDITED_PIXELS</c> (W8115): the pixels
/// <see cref="PictureEdits"/> writes again, each edit charged before its picture is read, and those a frame is
/// painted with.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the image cap does not do it.</b> <c>RENDLIO_MAX_IMAGE_PIXELS</c> bounds one decode and
/// <c>RENDLIO_MAX_IMAGES_PER_SHEET</c> the pictures of one sheet, but every crop of a picture is a payload
/// of its own: a file of a few kilobytes can crop one flat 100-megapixel PNG a thousand times, one pixel
/// apart, and each costs a decode, a compression and what is left of it until the document is written.
/// </para>
/// <para>
/// <b>The first edit of a photograph is not charged.</b> It is cut, turned and made grey in its own coefficients
/// and stays about as large as it was (<see cref="Rendlio.Ir.JpegEdits"/>), so the file's own size bounds a report
/// whose photographs are each edited once, however many they are. Every further crop of the same photograph is one
/// more payload of that size, and counts like any other.
/// </para>
/// <para>
/// <b>Nor is the first reading of a picture that a frame is painted with</b>, for the same reason: the file bounds
/// how many there are. One that <see cref="RasterMemory"/> has let go of is read again and counts whole.
/// </para>
/// <para>
/// <b>Not graceful</b>, for <see cref="PageBudget"/>'s reason and in its shape: the document would be short
/// of pictures nobody could name, so the run ends at exit 4.
/// </para>
/// </remarks>
/// <param name="limit">The cap: <see cref="ResourceLimits.MaxEditedPixels"/> from the run's registry.</param>
internal sealed class EditBudget(long limit)
{
    /// <summary>The pixels charged so far.</summary>
    internal long Charged { get; private set; }

    /// <summary>Adds the pixels of one edit, one reading or one painting to the workbook's, before it is made.</summary>
    /// <param name="pixels">How many it keeps, reads or paints.</param>
    /// <exception cref="ResourceLimitException">The total passes the cap: W8115, exit 4.</exception>
    internal void Charge(long pixels)
    {
        Charged += pixels;
        if (Charged > limit)
        {
            throw new ResourceLimitException(LimitKind.EditedPixels, Charged, limit);
        }
    }
}
