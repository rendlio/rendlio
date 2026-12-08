using Rendlio.Report;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The FS-07 warning table: every code this module owns, with the wording FS-07 publishes for it.
/// FS-00 §8 gives <c>W7xxx</c> — PDF and PNG output — to FS-07.
/// </summary>
/// <remarks>
/// <para><b>Registered exactly once, and complete</b> — every row of FS-07's "Warning codes"
/// section, including the ones a given change does not emit.
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a second FS-07
/// table carrying any of these rows would be a hard failure the moment the engine composed the two.
/// Later children of this front therefore <em>emit</em> these codes; they do not re-register them.
/// The same shape, and the same reason, as <c>Rendlio.Text.TextWarnings</c> and
/// <c>Rendlio.Ooxml.ParseWarnings</c>.</para>
/// <para><b>Who raises what.</b> W7001 is the §12 size budget, measured over the byte array
/// <c>EndDoc</c> returns; W7002 is the PDF/A-2b <c>.notdef</c> substitution of §7 row 5 and W7004
/// its documented fallback when the substitution has no <c>glyf</c> outline to draw (OPEN-19), both
/// through <see cref="PdfNotdefPlaceholders"/>; W7003 is an image transcode from §6's table and
/// W7006 its fallback when no row of that table can be applied at all, both through
/// <see cref="PdfImageReport"/>. The first three rows landed together before any of them had a
/// caller, because the alternative is three children each editing this one file — and because
/// FS-09 §6 requires the wording to come from a table rather than from a call site, which is only
/// true of a table that is there before the first call site is.</para>
/// <para><b>W7005 is not this table's, and the gap is the record of that rather than an
/// oversight.</b> FS-00 §8 gives the whole of <c>W7xxx</c> to FS-07 — PDF <em>and</em> PNG output —
/// while FS-00 §4 makes the two back-ends siblings that may not reference each other, so FS-07's
/// block is published in two tables and this is the PDF one. <c>W7005</c> is claimed by the raster
/// back-end's own not-drawn row, which landed with FS-07 §11's <c>Image</c> row (RE-1232) in
/// <c>Rendlio.Render.Png</c>; a second registration of it here would not be a duplicate template but
/// a hard failure, because <see cref="WarningMessageTable.Combine"/> throws rather than picking a
/// winner the moment <c>Rendlio.Engine</c> composes the run's table. So this front's fallback takes
/// the next free code instead of that one, and FS-07's "Warning codes" section carries both rows,
/// each against the back-end that owns it.</para>
/// <para><b>Templates are the FS text verbatim.</b> The only mechanical change is the placeholder
/// spelling: FS-07 writes named holes (<c>{sizeMB}</c>, <c>{count}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order — the <c>Rendlio.NumberFormats</c> precedent. <c>Fs07WarningTableTests</c> parses FS-07's
/// own table and compares, so a template edited on one side only reddens.</para>
/// </remarks>
public static class PdfWarnings
{
    /// <summary>
    /// The emitted PDF is larger than FS-07 §12's 50 MB budget. The file is still written — the
    /// budget is a report entry, never a refusal to emit.
    /// </summary>
    public const string OutputSizeBudgetExceeded = "W7001";

    /// <summary>
    /// Missing glyphs were drawn as placeholder outlines because PDF/A-2b forbids a
    /// <c>.notdef</c> reference (FS-07 §7 row 5, FS-06 §6 step 7).
    /// </summary>
    public const string NotdefSubstituted = "W7002";

    /// <summary>An image was re-encoded rather than passed through (FS-07 §6).</summary>
    public const string ImageTranscoded = "W7003";

    /// <summary>
    /// Missing glyphs were omitted under PDF/A-2b: the profile forbids referencing
    /// <c>.notdef</c> and their font's embedded subset is CFF-flavoured, so it carries no
    /// <c>glyf</c> outline to draw in its place (FS-07 §7 row 5, OPEN-19).
    /// </summary>
    public const string NotdefOutlineUnavailable = "W7004";

    /// <summary>
    /// An image the display list draws was not drawn by this back-end, because FS-07 §6's table has
    /// no row this build can apply to its payload — the occurrence is <c>unsupported</c> for
    /// <c>F-PDF-images</c> and the space it would have covered is left as it was.
    /// </summary>
    /// <remarks>
    /// Not <c>W7005</c>, which the raster back-end owns; see this type's remarks for why the two
    /// halves of FS-07's block cannot share a table and therefore cannot share a code.
    /// </remarks>
    public const string ImageNotDrawn = "W7006";

    /// <summary>The FS-07 warning-code rows this back-end owns, verbatim (FS-07 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            OutputSizeBudgetExceeded,
            "Output PDF is {0} MB (budget 50 MB); consider --dpi/image-heavy input review."),
        new(
            NotdefSubstituted,
            "{0} missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef "
            + "forbidden)."),
        new(ImageTranscoded, "Image '{0}' transcoded ({1} → {2})."),
        new(
            NotdefOutlineUnavailable,
            "{0} missing glyph(s) omitted: PDF/A-2b forbids a .notdef reference and this font's "
            + "CFF outlines cannot be drawn as a placeholder; --format pdf shows them."),
        new(ImageNotDrawn, "Image '{0}' not drawn: {1}."),
    ]);

    /// <summary>
    /// The phrase <see cref="ImageNotDrawn"/>'s second hole takes, per fallback cause.
    /// </summary>
    /// <param name="fallback">Why the image was not drawn.</param>
    /// <returns>The phrase, which completes the sentence the table publishes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fallback"/> is <see cref="PdfImageFallback.None"/> — which is not a cause —
    /// or outside the declared members. Either would reach a user as an empty clause.
    /// </exception>
    /// <remarks>
    /// <b>The reason phrases are the table's too.</b> FS-09 §6 requires a warning's wording to come
    /// from the table rather than from a call site, so the second hole is not free text: it takes
    /// one of the phrases below, one per <see cref="PdfImageFallback"/> member, published here
    /// beside the sentence they complete. What the phrases deliberately do <em>not</em> carry is the
    /// frame's own numbers — a component count, a precision — because a sentence assembled from a
    /// call site's values is the drift this clause exists to stop; the entry the finding is about is
    /// named by the warning's location instead (<c>PdfImageReport</c>).
    /// </remarks>
    public static string ImageNotDrawnReasons(PdfImageFallback fallback) => fallback switch
    {
        PdfImageFallback.UnreadableHeader => "its bytes carry no readable PNG or JPEG header",
        PdfImageFallback.CodecDisagreesWithBytes => "its declared codec is not the codec its bytes are",
        PdfImageFallback.JpegComponents =>
            "it is a JPEG whose component count names no colour model: not grayscale, YCbCr, RGB, "
            + "CMYK or YCCK",
        PdfImageFallback.JpegPrecision =>
            "it is a JPEG whose samples are not 8-bit, which DCTDecode does not carry and this "
            + "build does not decode",
        PdfImageFallback.JpegProcess =>
            "it is a JPEG whose coding process DCTDecode does not admit — arithmetic, lossless or "
            + "hierarchical — and which this build does not decode",
        PdfImageFallback.Undecodable => "its bytes could not be decoded",
        PdfImageFallback.DimensionsDisagree => "its header and its decoded samples disagree on its size",
        _ => throw new ArgumentOutOfRangeException(
            nameof(fallback),
            fallback,
            "No W7006 reason phrase is published for this cause; FS-09 §6 does not let a call site "
            + "supply one."),
    };
}
