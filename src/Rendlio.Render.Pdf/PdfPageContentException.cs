using System.Globalization;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The content of one page has more bytes than <see cref="PdfSharpEmitter.MaxPageContentBytes"/> allows. The document is
/// not written: a page that ended in the middle would be a page with something missing.
/// </summary>
/// <remarks>
/// This assembly knows neither the limits of a run nor their warning codes (FS-07 §1), so whoever set the limit says what
/// it means: a conversion ends as at every other limit, with W8116 (FS-12 §5).
/// </remarks>
public sealed class PdfPageContentException : Exception
{
    /// <summary>Creates the exception for one page.</summary>
    /// <param name="page">The page's number in the document, from 1.</param>
    /// <param name="maxBytes">The most bytes its content may have.</param>
    internal PdfPageContentException(int page, long maxBytes)
        : base(string.Format(CultureInfo.InvariantCulture, "The content of page {0} exceeds {1} bytes.", page, maxBytes))
    {
        Page = page;
        MaxBytes = maxBytes;
    }

    /// <summary>The page's number in the document that was being written, from 1.</summary>
    public int Page { get; }

    /// <summary>The most bytes the content of a page may have.</summary>
    public long MaxBytes { get; }
}
