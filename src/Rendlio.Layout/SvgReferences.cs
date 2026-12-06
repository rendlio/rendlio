namespace Rendlio.Layout;

/// <summary>
/// The two ways one element in an SVG part names another — <c>url(#id)</c> in a property and
/// <c>href</c>/<c>xlink:href</c> on <c>use</c> — reduced to the only form FS-01 §2.1.1 carries: a
/// same-document fragment.
/// </summary>
/// <remarks>
/// <b>An external reference is never followed, and that is FS-12's rule before it is this
/// subsection's.</b> §2.1.1's not-carried table puts "any external reference (<c>xlink:href</c> to
/// another document, <c>url()</c> to another file)" in the same row as <c>@import</c>, and
/// FS-12 §4 gives <see cref="System.Xml.XmlReader"/> a null resolver so the engine has no way to
/// fetch one in the first place. Both halves of that are deliberate: this type recognises only a
/// local fragment, so an external reference cannot be mistaken for a local one, and the picture
/// that carries one falls back with an entry rather than being drawn short.
/// </remarks>
internal static class SvgReferences
{
    /// <summary>
    /// The fragment named by a <c>url(#…)</c> property value.
    /// </summary>
    /// <param name="value">The property value, trimmed — for example <c>url(#clip7)</c>.</param>
    /// <returns>
    /// The fragment without its <c>#</c>, or <see langword="null"/> when the value is not a
    /// same-document <c>url()</c>: a bare word, a quoted path, <c>url(other.svg#x)</c> and
    /// <c>url("#x")</c> all answer null, the last because a quoted form is a spelling no table
    /// names.
    /// </returns>
    internal static string? LocalFragment(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!value.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || !value.EndsWith(')'))
        {
            return null;
        }

        string inner = value[4..^1].Trim();
        return Fragment(inner);
    }

    /// <summary>
    /// The fragment named by an <c>href</c> or <c>xlink:href</c> attribute.
    /// </summary>
    /// <param name="value">The attribute value.</param>
    /// <returns>
    /// The fragment without its <c>#</c>, or <see langword="null"/> when the value names anything
    /// but an element of this same document.
    /// </returns>
    internal static string? Fragment(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        string trimmed = value.Trim();
        return trimmed.Length > 1 && trimmed[0] == '#' ? trimmed[1..] : null;
    }
}
