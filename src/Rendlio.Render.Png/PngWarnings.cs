using Rendlio.Report;

namespace Rendlio.Render.Png;

/// <summary>
/// The FS-07 warning codes this back-end owns, with the wording FS-07 publishes for them. FS-00 §8
/// gives <c>W7xxx</c> — PDF <em>and</em> PNG output — to FS-07, so the block is shared and the
/// tables are not.
/// </summary>
/// <remarks>
/// <para>
/// <b>A second FS-07 table, and the split is FS-00 §4's rather than a preference.</b>
/// <c>Rendlio.Render.Pdf.PdfWarnings</c> holds W7001–W7004 and this holds W7005, because the two
/// back-ends are siblings that must not reference each other: a row registered on the PDF side
/// would be a constant this project cannot name, and moving the whole table below both would put
/// one module's message text in a leaf library that owns no FS section.
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so the partition
/// is enforced the moment <c>Rendlio.Engine</c> composes the run's table — a code added to both
/// sides is a hard failure and not a silent preference. The FS's own table is the census of the
/// two: <c>tests/Rendlio.Render.Png.Tests/Fs07PngWarningTableTests.cs</c> holds this half to it and
/// <c>tests/Rendlio.Render.Pdf.Tests/Fs07WarningTableTests.cs</c> the other, each naming the rows it
/// does not own, so an FS row nobody registers reddens.
/// </para>
/// <para>
/// <b>Every row of this table is registered exactly once, and it is registered here.</b> Later
/// children of this front <em>emit</em> the code; they do not re-register it —
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate. The same shape, and the same
/// reason, as <c>Rendlio.Text.TextWarnings</c> and <c>Rendlio.Ooxml.ParseWarnings</c>.
/// </para>
/// <para>
/// <b>The reason phrases are the table's too.</b> FS-09 §6 requires a warning's wording to come
/// from the table rather than from a call site, so W7005's second hole is not free text: it takes
/// one of <see cref="ImageNotDrawnReasons"/>, one phrase per <see cref="PngImageFallback"/> value,
/// published here beside the sentence they complete.
/// </para>
/// </remarks>
public static class PngWarnings
{
    /// <summary>
    /// An image the display list draws was not drawn, and FS-07 §6's fallback was taken instead —
    /// the occurrence is <c>unsupported</c> for <c>F-PDF-images</c> and the space it would have
    /// covered is left as it was.
    /// </summary>
    public const string ImageNotDrawn = "W7005";

    /// <summary>The FS-07 warning-code rows this back-end owns, verbatim (FS-07 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(ImageNotDrawn, "Image '{0}' not drawn: {1}."),
    ]);

    /// <summary>
    /// The phrase <see cref="ImageNotDrawn"/>'s second hole takes, per fallback cause.
    /// </summary>
    /// <param name="fallback">Why the image was not drawn.</param>
    /// <returns>The phrase, which completes the sentence the table publishes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fallback"/> is outside <see cref="PngImageFallback"/>. A cause added to the
    /// enum without a phrase would otherwise reach a user as an empty clause.
    /// </exception>
    public static string ImageNotDrawnReasons(PngImageFallback fallback) => fallback switch
    {
        PngImageFallback.Unresolved => "the document's images[] table has no entry with that id",
        PngImageFallback.UnsupportedCodec => "its codec is neither 'png' nor 'jpeg'",
        PngImageFallback.Undecodable => "its bytes could not be decoded",
        PngImageFallback.SubPixelRect =>
            "its destination rectangle covers no whole device pixel at this resolution",
        PngImageFallback.BudgetExceeded =>
            "it is larger than the image-pixel budget admits, or resampling it to its destination "
            + "rectangle would be",
        _ => throw new ArgumentOutOfRangeException(
            nameof(fallback),
            fallback,
            "No W7005 reason phrase is published for this cause; FS-09 §6 does not let a call site "
            + "supply one."),
    };
}
