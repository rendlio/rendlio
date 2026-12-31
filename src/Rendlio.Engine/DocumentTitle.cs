using System.Text;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>FS-07 §9's Title, its three ordered rules, for every document of a run.</summary>
internal static class DocumentTitle
{
    private const string ChangedDetail =
        "FS-07 §9: the title holds a character that the metadata of a PDF cannot hold, such as a control "
        + "character of a file name, and a space stands in its place in the document's title.";

    /// <summary>The Title to write, or <see langword="null"/> to omit the field entirely.</summary>
    /// <param name="irTitle">
    /// <c>IrMeta.Title</c>: FS-10 §2's <c>--title</c> carried verbatim (FS-08 §3), or
    /// <see langword="null"/> for the run that asked for none.
    /// </param>
    /// <param name="fileName">The input's file name, or <see langword="null"/> for stdin.</param>
    /// <param name="report">The run's accumulator, for a title that is not written as it is stated.</param>
    /// <returns>The title.</returns>
    /// <remarks>
    /// <para>
    /// The two nulls mean different things, which is why the resolution happens here and not in the
    /// emitter (<c>PdfDocMeta.Title</c>'s remarks): <c>IrMeta.Title</c>'s means "derive from the
    /// file name", <c>PdfDocMeta.Title</c>'s means "omit". Rule 3's null is a stdin run that asked
    /// for nothing, and it is <b>FS-07 OPEN-4</b>'s documented fallback: a piped run that <em>was</em>
    /// given a Title takes rule 1 like any other.
    /// </para>
    /// <para>
    /// A title stands in the document twice, once in an XMP packet, and XML text holds no control
    /// character but tab and line feed, no half of a surrogate pair and neither of the two last
    /// numbers of the first plane; a carriage return reads back as a line feed. File names outside
    /// Windows and <c>--title</c> may carry all of them. The document is written with a space for each,
    /// and the report says so (FS-07 OPEN-17). The option is made fit before the layout takes it, because
    /// the IR document cannot hold half a pair either; it then passes here a second time unchanged.
    /// </para>
    /// </remarks>
    internal static string? Of(string? irTitle, string? fileName, ReportBuilder report)
    {
        if ((irTitle ?? Path.GetFileNameWithoutExtension(fileName)) is not { } title)
        {
            return null;
        }

        string written = Written(title);
        if (!string.Equals(title, written, StringComparison.Ordinal))
        {
            report.Add(
                Features.F_PDF_Metadata,
                FeatureStatus.Approximated,
                ReportLocation.ForObject(null, "Title"),
                ChangedDetail);
        }

        return written;
    }

    private static string Written(string title)
    {
        StringBuilder? written = null;
        for (int index = 0; index < title.Length; index++)
        {
            char character = title[index];
            if (index + 1 < title.Length && char.IsSurrogatePair(character, title[index + 1]))
            {
                index++;
            }
            else if (character == '\r' || !XmlConvert.IsXmlChar(character))
            {
                (written ??= new StringBuilder(title))[index] = ' ';
            }
        }

        return written?.ToString() ?? title;
    }
}
