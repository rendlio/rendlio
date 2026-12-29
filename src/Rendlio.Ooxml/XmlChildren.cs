using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>Walking the element children of the element a streaming reader is positioned on.</summary>
internal static class XmlChildren
{
    /// <summary>
    /// Moves to the root element of a part and says whether it is the SpreadsheetML element expected there.
    /// </summary>
    /// <param name="reader">A reader at the start of a part.</param>
    /// <param name="localName">The local name of the root.</param>
    /// <returns><see langword="false"/> for any other root.</returns>
    internal static bool MoveToRoot(XmlReader reader, string localName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
                    && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
            }
        }

        return false;
    }

    /// <summary>
    /// Invokes <paramref name="child"/> once for every SpreadsheetML element child of the element
    /// the reader is positioned on, leaving the reader on that element's end tag so the caller's
    /// own <see cref="XmlReader.Read"/> continues with the next sibling.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <param name="child">
    /// Called with the child's local name, positioned on the child's start tag. It may read the
    /// child's attributes and leave it alone, or consume it whole (as <see cref="XmlText.Read"/>
    /// does) — either way this method leaves the cursor where the next sibling follows.
    /// </param>
    /// <remarks>
    /// <para>Only <em>direct</em> children in the SpreadsheetML namespace reach the callback.
    /// Anything else — a producer's own extension element, content in a namespace
    /// <c>mc:Ignorable</c> names (FS-01 §2.3) — is consumed whole rather than stepped over, which
    /// is the rule FS-01 OPEN-23 (f) settles: stepping over an element and then reading its
    /// children would let a file place a child one level inside a wrapper and have it read as the
    /// element's own.</para>
    /// <para>The same rule is why the depth is checked rather than the name alone: without it a
    /// grandchild sharing a child's name would arrive as a child.</para>
    /// </remarks>
    internal static void Each(XmlReader reader, Action<string> child)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.Depth == depth + 1
                && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
            {
                child(reader.LocalName);
            }

            // Consumed only when the callback left it unconsumed. Skipping a reader already sitting
            // on the child's end tag would run to the *next* sibling's end tag and swallow it, so
            // the callback's two allowed positions are told apart rather than assumed.
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1)
            {
                XmlSubtree.Skip(reader);
            }
        }
    }
}
