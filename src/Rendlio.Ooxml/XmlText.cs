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
    /// <param name="blanksAlone">
    /// Whether a text of nothing but blanks is text, as it is in an <c>a:t</c>: the space between two words that
    /// have a run each stands there without an <c>xml:space</c> (FS-19 §7.3).
    /// </param>
    /// <returns>The concatenated text, CDATA and significant whitespace inside the element.</returns>
    /// <exception cref="ResourceLimitException">
    /// The pieces together are longer than <see cref="ResourceLimits.MaxStringLength"/> (FS-12 §4 item 3,
    /// W8102). The guarded reader sees one node at a time, and a comment or a CDATA section between two
    /// characters makes a node of each: this is where they become one string.
    /// </exception>
    /// <remarks>
    /// Hand-rolled rather than <see cref="XmlReader.ReadElementContentAsString()"/>, which throws
    /// <see cref="InvalidOperationException"/> when the element has child elements. That is markup
    /// a hostile file can supply, and an exception type FS-01 §1.4 does not map would leave the run
    /// as an internal error (exit 5) instead of a reported one.
    /// </remarks>
    internal static string Read(XmlReader reader, bool blanksAlone = false)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        var cap = TextCap.Of(reader);
        var text = new StringBuilder();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace
                || (blanksAlone && reader.NodeType == XmlNodeType.Whitespace))
            {
                string piece = reader.Value;
                cap.Check(text.Length + (long)piece.Length);
                text.Append(piece);
            }
        }

        return text.ToString();
    }
}
