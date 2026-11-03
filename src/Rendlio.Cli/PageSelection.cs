using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Engine;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's <c>--pages</c> value: <c>all</c>, or a selection like <c>1-5,8</c>.
/// </summary>
/// <remarks>
/// <para>
/// A <b>set</b> of page numbers and not the tokens it was typed with, because that is what FS-10
/// §7.1's row for this option says the echo carries — "the §2 selection re-rendered ascending and
/// de-duplicated". Two spellings of one selection have to reach the same
/// <see cref="Canonical"/> string or the same run gets two FS-07 §8.2 document IDs, which is the
/// failure that form exists to prevent; keeping the tokens would make that impossible to
/// guarantee.
/// </para>
/// <para>
/// <b>Syntax only.</b> §2 makes the selection "page selection after pagination", so whether a page
/// this names exists is a question about a document that has not been laid out yet — and FS-10
/// OPEN-10 records that §2 states no rule for a selection naming a page the document has not got.
/// Nothing here answers it: this type refuses a value that is not a selection and accepts every
/// value that is.
/// </para>
/// </remarks>
public sealed class PageSelection
{
    /// <summary>The FS-10 §2 default — every page pagination produced.</summary>
    public static PageSelection All { get; } = new(true, []);

    private PageSelection(bool isAll, IReadOnlyList<int> pages)
    {
        IsAll = isAll;
        Pages = pages;
        Canonical = isAll ? ConvertOptions.AllPages : Render(pages);
    }

    /// <summary>Whether the selection is <c>all</c> rather than a list of pages.</summary>
    public bool IsAll { get; }

    /// <summary>
    /// The pages the selection names, ascending and without duplicates; empty when
    /// <see cref="IsAll"/>.
    /// </summary>
    /// <remarks>
    /// 1-based, as §2 writes them. Empty rather than "every page" for <c>all</c>: the page count is
    /// not known until pagination, so an expansion here would have to invent one.
    /// </remarks>
    public IReadOnlyList<int> Pages { get; }

    /// <summary>
    /// The FS-10 §7.1 form of the selection: <c>all</c>, or the pages ascending and de-duplicated
    /// as comma-joined <c>N</c> / <c>A-B</c> tokens with no spaces.
    /// </summary>
    public string Canonical { get; }

    /// <summary>
    /// Reads an FS-10 §2 <c>--pages</c> value.
    /// </summary>
    /// <param name="value">The value as typed.</param>
    /// <param name="selection">The selection, when the value is one.</param>
    /// <param name="error">
    /// What is wrong with the value and how to write it instead, when it is not — one line, without
    /// the program name, for FS-10 §4's exit-3 row.
    /// </param>
    /// <returns>Whether the value is a selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public static bool TryParse(
        string value,
        [NotNullWhen(true)] out PageSelection? selection,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (string.Equals(value, ConvertOptions.AllPages, StringComparison.Ordinal))
        {
            selection = All;
            error = null;
            return true;
        }

        SortedSet<int> pages = [];

        foreach (string token in value.Split(','))
        {
            if (!TryReadToken(token, pages, out error))
            {
                selection = null;
                return false;
            }
        }

        if (pages.Count == 0)
        {
            // Unreachable through Split, which yields at least one token for any string — including
            // the empty one, which TryReadToken refuses by name. Kept because "a selection that
            // selects nothing" is the one shape the loop above could not otherwise rule out, and an
            // empty Pages list would silently mean `all` at every later reader.
            selection = null;
            error = Refusal(value, "it names no page");
            return false;
        }

        selection = new PageSelection(false, [.. pages]);
        error = null;
        return true;
    }

    private static bool TryReadToken(
        string token,
        SortedSet<int> pages,
        [NotNullWhen(false)] out string? error)
    {
        int dash = token.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            if (!TryReadPage(token, out int page, out error))
            {
                return false;
            }

            _ = pages.Add(page);
            return true;
        }

        if (!TryReadPage(token[..dash], out int first, out error)
            || !TryReadPage(token[(dash + 1)..], out int last, out error))
        {
            return false;
        }

        if (last < first)
        {
            error = Refusal(token, "a range runs upwards, so its second page cannot be the smaller");
            return false;
        }

        for (int page = first; page <= last; page++)
        {
            _ = pages.Add(page);
        }

        error = null;
        return true;
    }

    private static bool TryReadPage(string text, out int page, [NotNullWhen(false)] out string? error)
    {
        // NumberStyles.None and the invariant culture together: no sign, no thousands separator, no
        // surrounding whitespace, and the same answer on every host (FS-00 §3 R4). A selection is
        // part of the byte string FS-07 §8.2 hashes, so it may not vary with CurrentCulture.
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out page))
        {
            error = Refusal(
                text,
                text.Length == 0
                    ? "a page number is missing"
                    : "a page is a whole number written in ASCII digits, with no sign and no spaces");
            return false;
        }

        if (page < 1)
        {
            error = Refusal(text, "pages are numbered from 1");
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>The §7.1 form: maximal runs of consecutive pages, comma-joined, no spaces.</summary>
    /// <remarks>
    /// Runs are collapsed rather than each page written out, because the form has to be canonical:
    /// <c>1,2,3</c> and <c>1-3</c> are one selection, and a form that wrote them differently would
    /// give one run two document IDs.
    /// </remarks>
    private static string Render(IReadOnlyList<int> pages)
    {
        List<string> tokens = [];

        for (int index = 0; index < pages.Count;)
        {
            int first = pages[index];
            int last = first;
            while (index + 1 < pages.Count && pages[index + 1] == last + 1)
            {
                index++;
                last = pages[index];
            }

            index++;
            tokens.Add(first == last
                ? first.ToString(CultureInfo.InvariantCulture)
                : $"{first.ToString(CultureInfo.InvariantCulture)}-{last.ToString(CultureInfo.InvariantCulture)}");
        }

        return string.Join(',', tokens);
    }

    private static string Refusal(string what, string why) =>
        $"token '{what}': {why}. Write '{ConvertOptions.AllPages}', or pages and ranges like "
        + "'1-5,8'";
}
