using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>
/// The worksheet's <c>extLst</c>: one walk, dispatching each <c>ext</c> to whichever reader claims
/// its <c>@uri</c>.
/// </summary>
/// <remarks>
/// <para><b>Why the walk is a type of its own.</b> A streamed reader passes an element once, so the
/// two FS-04 extensions that live in this list — §1's conditional formatting and §9.1's sparklines —
/// cannot each walk it. Either one reader knows about the other's uri, which puts sparklines inside
/// a type named for conditional formatting, or the walk is lifted out. It is lifted out, and each
/// reader keeps its own uri constant and its own <c>ReadExtension</c> entry point.</para>
/// <para><b>Every other <c>ext</c> is consumed untouched</b>, which is the rule
/// <see cref="ConditionalFormattingReader"/> already stated and which matters more now that the
/// claimed set has two members rather than one: ordinary Excel output carries several, and a
/// uri-blind reader that claimed them would read a data bar out of a slicer.</para>
/// </remarks>
internal static class SheetExtensionList
{
    private const string ExtensionElement = "ext";
    private const string UriAttribute = "uri";

    /// <summary>
    /// Walks the sheet's <c>extLst</c>, handing each recognised <c>ext</c> to its reader.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the <c>extLst</c> start tag. Left on its end tag, so the streamed
    /// pass continues with the next sibling.
    /// </param>
    /// <param name="conditionalFormatting">The reader of FS-04 §1's extension.</param>
    /// <param name="sparklines">The reader of FS-04 §9.1's extension.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static void Read(
        XmlReader reader,
        ConditionalFormattingReader conditionalFormatting,
        SparklineReader sparklines)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(conditionalFormatting);
        ArgumentNullException.ThrowIfNull(sparklines);

        XmlSubtree.Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
                || !string.Equals(reader.LocalName, ExtensionElement, StringComparison.Ordinal))
            {
                return false;
            }

            // The uri is a GUID in registry format, whose hex digits are case-insensitive
            // (RFC 4122 §3), so matching ordinal-exact against one spelling would refuse a producer
            // that wrote the same GUID in another case.
            string? uri = reader.GetAttribute(UriAttribute);
            if (Is(uri, ConditionalFormattingReader.X14ConditionalFormattingUri))
            {
                conditionalFormatting.ReadExtension(reader);
                return true;
            }

            if (Is(uri, SparklineReader.X14SparklineUri))
            {
                sparklines.ReadExtension(reader);
                return true;
            }

            return false;
        });
    }

    private static bool Is(string? uri, string known) =>
        string.Equals(uri, known, StringComparison.OrdinalIgnoreCase);
}
