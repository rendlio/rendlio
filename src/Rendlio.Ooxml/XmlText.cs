using System.Text;
using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>Reading an element's text content out of a streaming reader.</summary>
internal static class XmlText
{
    /// <summary>XML's four blanks. A no-break space is none of them.</summary>
    private static readonly char[] Blanks = [' ', '\t', '\r', '\n'];

    /// <summary>
    /// The value of a cell or a part of its text, leaving the reader where <see cref="Read"/> does:
    /// without the blanks around it, unless an <c>xml:space="preserve"</c> holds at the element (FS-01
    /// §4.3, §5).
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <returns>The text.</returns>
    internal static string ReadTrimmed(XmlReader reader)
    {
        // Asked first, because reading the text moves the reader off the element.
        bool preserved = reader.XmlSpace == XmlSpace.Preserve;
        string text = Read(reader);
        return preserved ? text : text.Trim(Blanks);
    }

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
