using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>One attribute, reduced to the name this front dispatches on.</summary>
/// <param name="Name">
/// The local name for an unprefixed attribute, or <c>xlink:href</c> for the one namespaced
/// attribute the subset reads.
/// </param>
/// <param name="Value">The attribute value.</param>
internal readonly record struct SvgAttribute(string Name, string Value);

/// <summary>One element of a parsed SVG part.</summary>
internal sealed class SvgElement
{
    /// <summary>The local name as written. XML is case-sensitive, so <c>PATH</c> is not <c>path</c>.</summary>
    internal required string Name { get; init; }

    /// <summary>
    /// Where the element is, for a finding's <c>ElementPath</c> — <c>/svg/g[1]/path[3]</c>, indexed
    /// among same-named siblings from 1.
    /// </summary>
    internal required string Path { get; init; }

    /// <summary>The <c>id</c> attribute, or <see langword="null"/>.</summary>
    internal string? Id { get; init; }

    /// <summary>The <c>class</c> attribute split on whitespace; empty when there is none.</summary>
    internal IReadOnlyList<string> Classes { get; init; } = [];

    /// <summary>The attributes, in document order, foreign-namespace ones already dropped.</summary>
    internal IReadOnlyList<SvgAttribute> Attributes { get; init; } = [];

    /// <summary>The element's text content. Collected for <c>style</c> and for nothing else.</summary>
    internal StringBuilder? Text { get; set; }

    /// <summary>The child elements, in document order.</summary>
    internal List<SvgElement> Children { get; } = [];

    /// <summary>One attribute's value, or <see langword="null"/> when the element has no such attribute.</summary>
    /// <param name="name">The attribute name as <see cref="SvgAttribute.Name"/> spells it.</param>
    /// <returns>The value, or null.</returns>
    internal string? Attribute(string name)
    {
        foreach (SvgAttribute attribute in Attributes)
        {
            if (attribute.Name.Equals(name, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }
}

/// <summary>A parsed SVG part: the element tree, the id index and the stylesheets, in one read.</summary>
internal sealed class SvgDocument
{
    /// <summary>The root <c>svg</c> element.</summary>
    internal required SvgElement Root { get; init; }

    /// <summary>
    /// Every element carrying an <c>id</c>, first occurrence winning — which is what
    /// <c>getElementById</c> does with the duplicate ids a malformed document can carry.
    /// </summary>
    internal required IReadOnlyDictionary<string, SvgElement> ById { get; init; }

    /// <summary>The <c>&lt;style&gt;</c> elements' text, in document order.</summary>
    internal required IReadOnlyList<string> Stylesheets { get; init; }

    /// <summary>How many elements the part held, foreign-namespace subtrees excluded.</summary>
    internal required int ElementCount { get; init; }
}

/// <summary>
/// Reads one SVG part into an <see cref="SvgDocument"/>, through <c>GuardedXml</c> and nothing
/// else (FS-12 §4, RENDLIO005).
/// </summary>
/// <remarks>
/// <para><b>A tree rather than a streaming walk, and the file says why.</b> Three of FS-01
/// §2.1.1's constructs need random access to an element the reader has already passed or has not
/// yet reached: a <c>&lt;style&gt;</c> block applies to elements before it as well as after,
/// <c>use</c> names an element anywhere in the document, and <c>clip-path</c> names a
/// <c>clipPath</c> that is conventionally in a <c>defs</c> at the end. A forward-only reader
/// cannot answer any of the three, and the part is bounded by
/// <see cref="SvgLimits.MaxElements"/> before it is held in memory.</para>
/// <para><b>A foreign namespace is skipped whole and earns no entry</b>, which is SVG 1.1's own
/// rule for one and §2.1.1's first exception restated. The <em>root</em> is the exception to the
/// exception: a root outside the SVG namespace is not a foreign island inside a picture, it is the
/// whole picture, so it takes the not-carried path rather than drawing nothing in silence.</para>
/// </remarks>
internal static class SvgDocumentReader
{
    /// <summary>The SVG namespace.</summary>
    internal const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The XLink namespace, which <c>use</c>'s <c>xlink:href</c> lives in.</summary>
    internal const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>The name <see cref="SvgAttribute"/> gives an <c>xlink:href</c>.</summary>
    internal const string XlinkHref = "xlink:href";

    /// <summary>Reads one part.</summary>
    /// <param name="reader">
    /// The guarded reader over the part's bytes. The caller owns and disposes it; its own refusals
    /// propagate out of here as the exceptions they are everywhere else, and
    /// <see cref="SvgTranslator"/> decides which of them are the picture's.
    /// </param>
    /// <param name="limits">The translator's caps.</param>
    /// <param name="document">The parsed part.</param>
    /// <param name="refusal">
    /// The construct that made the read refuse, or the empty string on success — one of
    /// <see cref="SvgConstructs"/>' names.
    /// </param>
    /// <returns>Whether the part was read.</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static bool TryRead(
        XmlReader reader,
        SvgLimits limits,
        out SvgDocument? document,
        out string refusal)
    {
        ArgumentNullException.ThrowIfNull(reader);

        document = null;
        refusal = string.Empty;

        var byId = new Dictionary<string, SvgElement>(StringComparer.Ordinal);
        var open = new Stack<SvgElement>();
        SvgElement? root = null;
        int elements = 0;

        // How deep inside a foreign-namespace island the reader currently is. A counter rather
        // than XmlReader.Skip(): Skip() leaves the reader ON the following node, so the enclosing
        // `while (reader.Read())` would step over it, and a sibling would be lost from the tree
        // without a word. Counting keeps one uniform loop with one advance in it.
        int foreignDepth = 0;

        while (reader.Read())
        {
            if (foreignDepth > 0)
            {
                if (reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement)
                {
                    foreignDepth++;
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    foreignDepth--;
                }

                continue;
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:

                // Whitespace is character content too, and dropping it CONCATENATES the tokens
                // either side: `<![CDATA[.a]]> <![CDATA[.b{…}]]>` would arrive as `.a.b{…}`, a
                // descendant selector read as a compound one -- a different rule, silently. The
                // ordinary `<style>\n.a{…}\n</style>` does not care, which is why it went unseen.
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    {
                        // Collected for <style> and discarded everywhere else: no other element in the
                        // subset has character content that draws, and section 2.1.1's not-carried
                        // table owns the one that would (`text`).
                        if (open.Count > 0 && open.Peek().Name.Equals("style", StringComparison.Ordinal))
                        {
                            GuardedXml.AppendText(reader, open.Peek().Text ??= new StringBuilder(), reader.Value);
                        }

                        continue;
                    }

                case XmlNodeType.EndElement:
                    open.Pop();
                    continue;

                case XmlNodeType.Element:
                    break;

                default:
                    continue;
            }

            if (!reader.NamespaceURI.Equals(SvgNamespace, StringComparison.Ordinal))
            {
                // An element in a foreign namespace is not drawn, together with its children —
                // SVG 1.1's own rule for one, and one section 2.1.1 states earns no entry. The
                // ROOT is the exception to the exception: it is not an island inside a picture,
                // it is the whole picture, so it falls back rather than drawing nothing in silence.
                if (root is null)
                {
                    refusal = SvgConstructs.Root;
                    return false;
                }

                if (!reader.IsEmptyElement)
                {
                    foreignDepth = 1;
                }

                continue;
            }

            if (++elements > limits.MaxElements)
            {
                refusal = SvgConstructs.ElementLimit;
                return false;
            }

            if (open.Count >= limits.MaxNesting)
            {
                refusal = SvgConstructs.NestingLimit;
                return false;
            }

            SvgElement element = Build(reader, open.Count > 0 ? open.Peek() : null);

            if (element.Id is not null)
            {
                byId.TryAdd(element.Id, element);
            }

            if (root is null)
            {
                if (!element.Name.Equals("svg", StringComparison.Ordinal))
                {
                    refusal = SvgConstructs.Root;
                    return false;
                }

                root = element;
            }
            else
            {
                open.Peek().Children.Add(element);
            }

            if (!reader.IsEmptyElement)
            {
                open.Push(element);
            }
        }

        if (root is null)
        {
            refusal = SvgConstructs.Root;
            return false;
        }

        document = new SvgDocument
        {
            Root = root,
            ById = byId,
            Stylesheets = CollectStylesheets(root),
            ElementCount = elements,
        };

        return true;
    }

    /// <summary>
    /// The <c>&lt;style&gt;</c> texts in document order, taken from the finished tree rather than
    /// accumulated during the read — the text nodes arrive after the element does, so a list built
    /// on the way past would hold the empty strings the elements had at the time.
    /// </summary>
    private static List<string> CollectStylesheets(SvgElement root)
    {
        var sheets = new List<string>();
        var pending = new Stack<SvgElement>();
        pending.Push(root);

        // Iterative: the tree is only depth-bounded by MaxNesting, which a host may raise.
        while (pending.Count > 0)
        {
            SvgElement element = pending.Pop();
            if (element.Name.Equals("style", StringComparison.Ordinal))
            {
                sheets.Add(element.Text?.ToString() ?? string.Empty);
            }

            for (int i = element.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(element.Children[i]);
            }
        }

        return sheets;
    }

    private static SvgElement Build(XmlReader reader, SvgElement? parent)
    {
        string name = reader.LocalName;
        var attributes = new List<SvgAttribute>();
        string? id = null;
        IReadOnlyList<string> classes = [];

        if (reader.HasAttributes)
        {
            for (int i = 0; i < reader.AttributeCount; i++)
            {
                reader.MoveToAttribute(i);

                string attributeName;
                if (reader.NamespaceURI.Length == 0)
                {
                    attributeName = reader.LocalName;
                }
                else if (reader.NamespaceURI.Equals(XlinkNamespace, StringComparison.Ordinal)
                    && reader.LocalName.Equals("href", StringComparison.Ordinal))
                {
                    attributeName = XlinkHref;
                }
                else
                {
                    // A namespace declaration, or an attribute of somebody else's vocabulary
                    // (`inkscape:label`, `sodipodi:*`). Neither carries paint or geometry, so both
                    // are skipped on the same principle the foreign-element rule states.
                    continue;
                }

                attributes.Add(new SvgAttribute(attributeName, reader.Value));

                if (attributeName.Equals("id", StringComparison.Ordinal))
                {
                    id = reader.Value;
                }
                else if (attributeName.Equals("class", StringComparison.Ordinal))
                {
                    classes = reader.Value.Split(
                        (char[]?)null,
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                }
            }

            reader.MoveToElement();
        }

        return new SvgElement
        {
            Name = name,
            Path = ChildPath(parent, name),
            Id = id,
            Classes = classes,
            Attributes = attributes,
        };
    }

    private static string ChildPath(SvgElement? parent, string name)
    {
        if (parent is null)
        {
            return "/" + name;
        }

        int index = 1;
        foreach (SvgElement sibling in parent.Children)
        {
            if (sibling.Name.Equals(name, StringComparison.Ordinal))
            {
                index++;
            }
        }

        return string.Format(CultureInfo.InvariantCulture, "{0}/{1}[{2}]", parent.Path, name, index);
    }
}
