using System.Text;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>Reading an element's text content out of a streaming reader.</summary>
internal static class XmlText
{
    /// <summary>
    /// The text of the element the reader is positioned on, leaving the reader on that element's
    /// end tag so the caller's own <see cref="XmlReader.Read"/> continues normally.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <returns>The concatenated text, CDATA and significant whitespace inside the element.</returns>
    /// <remarks>
    /// Hand-rolled rather than <see cref="XmlReader.ReadElementContentAsString()"/>, which throws
    /// <see cref="InvalidOperationException"/> when the element has child elements. That is markup
    /// a hostile file can supply, and an exception type FS-01 §1.4 does not map would leave the run
    /// as an internal error (exit 5) instead of a reported one.
    /// </remarks>
    internal static string Read(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        var text = new StringBuilder();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace)
            {
                text.Append(reader.Value);
            }
        }

        return text.ToString();
    }
}
