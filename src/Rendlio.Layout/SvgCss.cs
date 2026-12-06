using System.Text;

namespace Rendlio.Layout;

/// <summary>One <c>name: value</c> declaration.</summary>
/// <param name="Name">The property name, lower-cased.</param>
/// <param name="Value">The value, trimmed; never empty.</param>
internal readonly record struct SvgDeclaration(string Name, string Value);

/// <summary>
/// One selector of FS-01 §2.1.1's subset: an element name, an id and any number of classes, all
/// optional, all of which must match.
/// </summary>
/// <param name="Element">The element's local name as written, or <see langword="null"/>.</param>
/// <param name="Id">The <c>#id</c>, or <see langword="null"/>.</param>
/// <param name="Classes">The <c>.class</c> names, in the order written.</param>
/// <param name="Specificity">CSS Selectors 3's (b, c, d) triple, packed so it compares as a number.</param>
internal sealed record SvgSelector(
    string? Element,
    string? Id,
    IReadOnlyList<string> Classes,
    int Specificity);

/// <summary>One ruleset: a selector and the declarations it applies.</summary>
/// <param name="Selector">The selector.</param>
/// <param name="Declarations">The declarations, in source order.</param>
/// <param name="Order">The ruleset's position in the document, which breaks specificity ties.</param>
internal sealed record SvgRule(
    SvgSelector Selector,
    IReadOnlyList<SvgDeclaration> Declarations,
    int Order);

/// <summary>
/// The CSS subset FS-01 §2.1.1 carries: <c>&lt;style&gt;</c> rulesets with element, <c>.class</c>
/// and <c>#id</c> selectors, compounds of those, and comma lists.
/// </summary>
/// <remarks>
/// <para><b>Why a cascade at all, when the population never needs one.</b> The probe record's §5.3
/// reading is that Office duplicates every resolved declaration onto the element as a presentation
/// attribute, so a translator that implemented no cascade would still read every colour those files
/// declare. ADR-020 §C answers it: the cascade is "a <em>correctness</em> feature rather than a
/// <em>coverage</em> one" — the same reading says a hook's declared colour is the one Excel
/// <em>ignores</em>, so getting the precedence wrong paints the file's own fallback colour and
/// looks like a working icon.</para>
/// <para><b>Outside the subset is not carried, whole.</b> §2.1.1's not-carried table names "CSS
/// beyond the selector subset above, <c>@import</c>, and any external reference", so a descendant
/// combinator, a universal selector, an attribute selector, a pseudo-class or an at-rule makes the
/// whole stylesheet — and so the whole picture — fall back. This is decided at parse time and
/// reported once; there is no partial stylesheet.</para>
/// </remarks>
internal static class SvgCss
{
    /// <summary>
    /// The specificity weight of an <c>#id</c>. Large enough that no compound selector this subset
    /// admits can out-weigh one with classes alone: a selector is capped at
    /// <see cref="MaximumCompoundParts"/> simple selectors, far below this.
    /// </summary>
    private const int IdWeight = 1_000_000;

    /// <summary>The specificity weight of a <c>.class</c>.</summary>
    private const int ClassWeight = 1_000;

    /// <summary>
    /// How many simple selectors one compound may hold. A bound rather than a rule: a compound
    /// longer than this is not a selector anybody writes, and the cap keeps the specificity
    /// arithmetic inside an <see cref="int"/> by construction.
    /// </summary>
    private const int MaximumCompoundParts = 64;

    /// <summary>Parses a <c>&lt;style&gt;</c> element's text.</summary>
    /// <param name="css">The stylesheet source.</param>
    /// <param name="firstOrder">The order number to give the first ruleset — later sheets continue the count.</param>
    /// <param name="rules">The rulesets, in source order.</param>
    /// <returns>
    /// Whether every construct in the sheet was inside the subset. On <see langword="false"/> the
    /// caller takes the not-carried path; <paramref name="rules"/> is empty.
    /// </returns>
    internal static bool TryParseStylesheet(string css, int firstOrder, out List<SvgRule> rules)
    {
        ArgumentNullException.ThrowIfNull(css);

        rules = [];
        if (!TryStripComments(css, out string source))
        {
            return false;
        }

        int index = 0;
        int order = firstOrder;

        while (true)
        {
            while (index < source.Length && char.IsWhiteSpace(source[index]))
            {
                index++;
            }

            if (index >= source.Length)
            {
                return true;
            }

            // An at-rule -- @import, @media, @font-face -- is named in the not-carried table.
            if (source[index] == '@')
            {
                rules.Clear();
                return false;
            }

            int brace = source.IndexOf('{', index);
            int close = brace < 0 ? -1 : source.IndexOf('}', brace);
            if (brace < 0 || close < 0)
            {
                rules.Clear();
                return false;
            }

            string selectorList = source[index..brace];
            string body = source[(brace + 1)..close];
            index = close + 1;

            if (!TryParseDeclarations(body, out List<SvgDeclaration> declarations))
            {
                rules.Clear();
                return false;
            }

            foreach (string candidate in selectorList.Split(','))
            {
                if (!TryParseSelector(candidate.Trim(), out SvgSelector selector))
                {
                    rules.Clear();
                    return false;
                }

                rules.Add(new SvgRule(selector, declarations, order));
            }

            order++;
        }
    }

    /// <summary>
    /// Parses a declaration list — the body of a ruleset, and the whole of a <c>style</c>
    /// attribute.
    /// </summary>
    /// <param name="text">The declarations, semicolon-separated.</param>
    /// <param name="declarations">The parsed declarations, in source order.</param>
    /// <returns>
    /// Whether every declaration was well-formed and free of <c>!important</c>. An empty list is
    /// well-formed.
    /// </returns>
    internal static bool TryParseDeclarations(string text, out List<SvgDeclaration> declarations)
    {
        ArgumentNullException.ThrowIfNull(text);

        declarations = [];

        int start = 0;
        int depth = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length)
            {
                // Tracked so that a semicolon inside url(...) does not split a declaration in two.
                if (text[i] == '(')
                {
                    depth++;
                    continue;
                }

                if (text[i] == ')')
                {
                    depth--;
                    continue;
                }

                if (text[i] != ';' || depth != 0)
                {
                    continue;
                }
            }

            ReadOnlySpan<char> declaration = text.AsSpan(start, i - start).Trim();
            start = i + 1;

            if (declaration.IsEmpty)
            {
                continue;
            }

            int colon = declaration.IndexOf(':');
            if (colon <= 0)
            {
                declarations.Clear();
                return false;
            }

            ReadOnlySpan<char> value = declaration[(colon + 1)..].Trim();
            if (value.IsEmpty)
            {
                declarations.Clear();
                return false;
            }

            // !important reorders the cascade, so it cannot be dropped in silence; no table names
            // it, so it takes the not-carried path with every other unnamed syntax.
            if (value.Contains('!'))
            {
                declarations.Clear();
                return false;
            }

            declarations.Add(new SvgDeclaration(
                declaration[..colon].Trim().ToString().ToLowerInvariant(),
                value.ToString()));
        }

        return true;
    }

    /// <summary>
    /// Parses one compound selector: an optional element name followed by any number of
    /// <c>#id</c> and <c>.class</c> parts, in any order.
    /// </summary>
    /// <param name="text">The selector text, already trimmed.</param>
    /// <param name="selector">The parsed selector.</param>
    /// <returns>Whether it was inside the subset.</returns>
    internal static bool TryParseSelector(string text, out SvgSelector selector)
    {
        ArgumentNullException.ThrowIfNull(text);

        selector = new SvgSelector(null, null, [], 0);
        if (text.Length == 0)
        {
            return false;
        }

        string? element = null;
        string? id = null;
        var classes = new List<string>();
        int specificity = 0;
        int parts = 0;
        int index = 0;

        while (index < text.Length)
        {
            if (++parts > MaximumCompoundParts)
            {
                return false;
            }

            char lead = text[index];
            if (lead is '#' or '.')
            {
                index++;
                string name = ReadIdentifier(text, ref index);
                if (name.Length == 0)
                {
                    return false;
                }

                if (lead == '#')
                {
                    // Two ids in one compound can never both match, and CSS Selectors 3 counts
                    // both — a shape no real sheet writes and one this subset does not admit.
                    if (id is not null)
                    {
                        return false;
                    }

                    id = name;
                    specificity += IdWeight;
                }
                else
                {
                    classes.Add(name);
                    specificity += ClassWeight;
                }

                continue;
            }

            // An element name may only lead, so a second one is a descendant combinator with its
            // space lost -- outside the subset either way.
            if (element is not null || parts != 1)
            {
                return false;
            }

            element = ReadIdentifier(text, ref index);
            if (element.Length == 0)
            {
                return false;
            }

            specificity += 1;
        }

        selector = new SvgSelector(element, id, classes, specificity);
        return true;
    }

    /// <summary>Whether <paramref name="selector"/> matches an element.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="elementName">The element's local name as written.</param>
    /// <param name="id">The element's <c>id</c>, or <see langword="null"/>.</param>
    /// <param name="classes">The element's <c>class</c> tokens.</param>
    /// <returns>Whether every simple selector in the compound matches.</returns>
    internal static bool Matches(
        SvgSelector selector,
        string elementName,
        string? id,
        IReadOnlyList<string> classes)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(elementName);
        ArgumentNullException.ThrowIfNull(classes);

        if (selector.Element is not null && !selector.Element.Equals(elementName, StringComparison.Ordinal))
        {
            return false;
        }

        // Ordinal: an id and a class are identifiers the file chose, not words in a language, and
        // CSS matches them case-sensitively in an XML document.
        if (selector.Id is not null && (id is null || !selector.Id.Equals(id, StringComparison.Ordinal)))
        {
            return false;
        }

        foreach (string required in selector.Classes)
        {
            bool found = false;
            foreach (string candidate in classes)
            {
                if (required.Equals(candidate, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Removes <c>/* … */</c> comments.
    /// </summary>
    /// <param name="css">The stylesheet source.</param>
    /// <param name="stripped">The source with comments replaced by nothing.</param>
    /// <returns>Whether every comment was closed.</returns>
    private static bool TryStripComments(string css, out string stripped)
    {
        stripped = css;
        if (!css.Contains("/*", StringComparison.Ordinal))
        {
            return true;
        }

        var builder = new StringBuilder(css.Length);
        int index = 0;
        while (index < css.Length)
        {
            int open = css.IndexOf("/*", index, StringComparison.Ordinal);
            if (open < 0)
            {
                builder.Append(css, index, css.Length - index);
                break;
            }

            builder.Append(css, index, open - index);

            int close = css.IndexOf("*/", open + 2, StringComparison.Ordinal);
            if (close < 0)
            {
                // An unterminated comment swallows the rest of the sheet, which means the rules
                // after it are silently gone. Refuse the sheet instead.
                stripped = string.Empty;
                return false;
            }

            index = close + 2;
        }

        stripped = builder.ToString();
        return true;
    }

    private static string ReadIdentifier(string text, ref int index)
    {
        int start = index;
        while (index < text.Length
            && (char.IsAsciiLetterOrDigit(text[index]) || text[index] is '-' or '_'))
        {
            index++;
        }

        return text[start..index];
    }
}
