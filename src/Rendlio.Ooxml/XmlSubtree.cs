using System.Xml;

namespace Rendlio.Ooxml;

/// <summary>Consuming an element the caller does not want to look inside.</summary>
internal static class XmlSubtree
{
    /// <summary>
    /// Advances past the children of the element the reader is positioned on, leaving the reader
    /// on that element's end tag so the caller's own <see cref="XmlReader.Read"/> continues with
    /// the next sibling.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <remarks>
    /// Hand-rolled on <see cref="XmlReader.Depth"/> rather than <see cref="XmlReader.Skip"/>, for
    /// the same reason <see cref="XmlText.Read"/> is: this is the end-tag contract every reader in
    /// this project already leaves behind it, and it holds identically through the §2.3 Markup
    /// Compatibility decorator, whose <see cref="XmlReader.Skip"/> would resolve to the base
    /// class's own traversal of the underlying reader rather than of the filtered stream.
    /// </remarks>
    internal static void Skip(XmlReader reader)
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
        }
    }
}
