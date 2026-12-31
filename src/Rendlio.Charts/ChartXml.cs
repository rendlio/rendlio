using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Charts;

/// <summary>
/// Walking one ChartML part with a streaming reader: children at a depth, text, and the four
/// attribute types <c>c:</c> elements spend.
/// </summary>
/// <remarks>
/// <para><b>Why this is not <c>Rendlio.Ooxml.XmlSubtree</c>.</b> That type keeps the identical
/// contract and is <see langword="internal"/> to its own assembly, granted to its own tests alone.
/// Widening that grant to reach it from here would publish a traversal helper across an assembly
/// boundary to save a dozen lines, and FS-00 §4's layering is what keeps the parse front's
/// internals the parse front's. The contract is restated in full below so the two can be compared
/// rather than assumed identical.</para>
/// <para><b>The attribute readers return null for "the file stated nothing usable" and warn about
/// nothing.</b> FS-05 publishes no code for a malformed attribute — its W40xx table is written for
/// rendering decisions — and FS-01 §6.8's W2010 is the <em>parse</em> front's code for
/// SpreadsheetML enums, which a ChartML attribute is not. So a value outside its type leaves the
/// member absent, which is the same state an absent attribute leaves it in, and the renderer
/// applies FS-05's own default either way (FS-05 <b>Open 16</b>).</para>
/// </remarks>
internal static class ChartXml
{
    /// <summary>
    /// Walks the element children of the element the reader is on, offering each to
    /// <paramref name="visit"/> and consuming whole every child it does not claim. The reader is
    /// left on the element's end tag.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <param name="visit">
    /// Reads the child the reader is positioned on and returns whether it claimed it. A claiming
    /// visitor owns the child and <b>must</b> leave the reader on that child's end tag — the
    /// contract <see cref="Skip"/> and <see cref="Text"/> already keep. The depth test below is
    /// what stops a grandchild being read as a child, so a visitor that broke the contract would
    /// not merely misread its own element: it would let a nested element arrive as a sibling.
    /// </param>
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

    /// <summary>
    /// Advances past the children of the element the reader is on, leaving it on that element's
    /// end tag.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <remarks>
    /// Hand-rolled on <see cref="XmlReader.Depth"/> rather than <see cref="XmlReader.Skip"/>, for
    /// the reason FS-01 §2.3's decorator gives: <see cref="XmlReader.Skip"/> on a filtering reader
    /// resolves to the base class's traversal of the underlying stream rather than of the filtered
    /// one, and every reader in this repo leaves the end-tag contract behind it instead.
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
    /// The text content of the element the reader is on, leaving it on that element's end tag.
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <param name="blanks">Whether a text of nothing but white space counts, which markup is otherwise laid out with.</param>
    /// <returns>The concatenated text, CDATA and significant whitespace inside the element.</returns>
    internal static string Text(XmlReader reader, bool blanks = false)
    {
        if (!blanks)
        {
            return GuardedXml.ReadText(reader);
        }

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

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace
                or XmlNodeType.Whitespace)
            {
                GuardedXml.AppendText(reader, text, reader.Value);
            }
        }

        return text.ToString();
    }

    /// <summary>Reads a <c>@val</c> as an <c>xsd:boolean</c>.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>
    /// The value, or <see langword="null"/> when the attribute is absent or outside
    /// <c>xsd:boolean</c>'s case-sensitive lexical space (XML Schema Part 2 §3.2.2).
    /// </returns>
    internal static bool? Flag(XmlReader reader) => reader.GetAttribute(ValueAttribute) switch
    {
        "1" or "true" => true,
        "0" or "false" => false,
        _ => null,
    };

    /// <summary>Reads a <c>@val</c> as a signed integer.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The value, or <see langword="null"/> when absent or not an integer.</returns>
    internal static int? Integer(XmlReader reader) => Integer(reader.GetAttribute(ValueAttribute));

    /// <summary>Reads a named attribute as a signed integer.</summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <returns>The value, or <see langword="null"/> when absent or not an integer.</returns>
    internal static int? Integer(string? value) =>
        value is not null
        && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            ? number
            : null;

    /// <summary>Reads a <c>@val</c> as an unsigned integer — an axis id.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The value, or <see langword="null"/> when absent or not an unsigned integer.</returns>
    internal static uint? Unsigned(XmlReader reader) =>
        reader.GetAttribute(ValueAttribute) is { } value
        && uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number)
            ? number
            : null;

    /// <summary>Reads a <c>@val</c> as a finite <c>xsd:double</c>.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The value, or <see langword="null"/> when absent or not a finite double.</returns>
    internal static double? Number(XmlReader reader) => Number(reader.GetAttribute(ValueAttribute));

    /// <summary>Reads a named attribute as a finite <c>xsd:double</c>.</summary>
    /// <param name="value">The raw attribute value, or <see langword="null"/> when absent.</param>
    /// <returns>The value, or <see langword="null"/> when absent or not a finite double.</returns>
    /// <remarks>
    /// Invariant, because a <c>c:x</c> of <c>0.25</c> must not become 25 on a host whose culture
    /// spells the decimal separator with a comma (FS-01 §7's "no locale reads"); and finite,
    /// because <c>double.TryParse</c> accepts <c>NaN</c> and an overflowing literal, neither of
    /// which names a fraction of a chart area.
    /// </remarks>
    internal static double? Number(string? value) =>
        value is not null
        && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
        && double.IsFinite(number)
            ? number
            : null;

    private const string ValueAttribute = "val";
}
