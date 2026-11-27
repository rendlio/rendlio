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

    /// <summary>
    /// Walks the children of the element the reader is on, offering each element child to
    /// <paramref name="visit"/> and consuming whole every child it does not claim.
    /// </summary>
    /// <param name="reader">A reader positioned on an element; left on that element's end tag.</param>
    /// <param name="visit">
    /// Reads the child the reader is positioned on and returns whether it claimed it. A claiming
    /// visitor owns the child and must leave the reader on its end tag — the contract
    /// <see cref="XmlText.Read"/> and <see cref="Skip"/> already keep.
    /// </param>
    /// <remarks>
    /// <para>The depth test is what keeps a nested element from being read as a child of this one,
    /// the same rule <see cref="WorksheetReader"/>'s own dispatch applies: a <c>cfvo</c> inside an
    /// <c>extLst</c> inside a <c>dataBar</c> is not the data bar's, and a visitor that forgot to
    /// consume its child cannot make it so.</para>
    /// <para><b>Namespace-blind, where <see cref="XmlChildren.Each"/> is not.</b> That one offers
    /// only SpreadsheetML children and consumes everything else unseen, which is right for the
    /// worksheet's own elements and wrong for an <c>ext</c>: the readers of FS-04 §1 and §9.1 are
    /// looking for <c>x14:</c> and <c>xm:</c> children and would never be offered one. So a visitor
    /// here tests the namespace itself — which is also why the two helpers are not one.</para>
    /// </remarks>
    internal static void Children(XmlReader reader, Func<bool> visit)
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

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
            {
                continue;
            }

            if (!visit())
            {
                Skip(reader);
            }
        }
    }
}
