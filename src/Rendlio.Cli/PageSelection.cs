using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Engine;

namespace Rendlio.Cli;

/// <summary>
/// One run of consecutive pages a <c>--pages</c> selection names, inclusive at both ends.
/// </summary>
/// <param name="First">The first page, 1-based as FS-10 §2 writes them.</param>
/// <param name="Last">
/// The last page, never smaller than <paramref name="First"/> — a single page is a range of one.
/// </param>
public readonly record struct PageRange(int First, int Last);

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
/// <b>The set is held as intervals, and that is a correctness property rather than a
/// micro-optimisation.</b> §2 bounds neither end of a range and <see cref="TryReadPage"/> refuses
/// only a page below 1, so <c>--pages 1-2147483647</c> is a selection §2 admits. Materialising it
/// would allocate two billion entries inside the CLI's argument reader — which runs
/// <em>before</em> <c>ConvertCommand</c> builds the run's <c>ResourceLimits</c>, so neither FS-12 §5
/// cap can reach it and the process never arrives at FS-10 §4's ladder at all. Merged intervals
/// cost one entry per token typed whatever the ranges span, and <see cref="Render"/> reconstructs
/// exactly the same <see cref="Canonical"/> string from them.
/// </para>
/// <para>
/// <b>Syntax only.</b> §2 makes the selection "page selection after pagination", so whether a page
/// this names exists is a question about a document that has not been laid out yet — and FS-10
/// OPEN-10 records that §2 states no rule for a selection naming a page the document has not got.
/// Nothing here answers it: this type refuses a value that is not a selection and accepts every
/// value that is. Intersecting <see cref="Ranges"/> with a real page count is the pagination
/// front's, and that is the point at which expanding a range is both bounded and meaningful.
/// </para>
/// </remarks>
public sealed class PageSelection
{
    /// <summary>The FS-10 §2 default — every page pagination produced.</summary>
    public static PageSelection All { get; } = new(true, []);

    private PageSelection(bool isAll, IReadOnlyList<PageRange> ranges)
    {
        IsAll = isAll;
        Ranges = ranges;
        Canonical = isAll ? ConvertOptions.AllPages : Render(ranges);
    }

    /// <summary>Whether the selection is <c>all</c> rather than a list of pages.</summary>
    public bool IsAll { get; }

    /// <summary>
    /// The runs of pages the selection names: ascending, non-overlapping, and never adjacent —
    /// <c>1-2</c> and <c>3-4</c> merge into one <c>1-4</c>. Empty when <see cref="IsAll"/>.
    /// </summary>
    /// <remarks>
    /// The normalised set, in the only shape that is safe to hold for a range §2 admits. Empty
    /// rather than "every page" for <c>all</c>: the page count is not known until pagination, so an
    /// expansion here would have to invent one.
    /// </remarks>
    public IReadOnlyList<PageRange> Ranges { get; }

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
    /// <remarks>
    /// Linear in the number of tokens typed and in nothing else, which is the property the class
    /// remarks argue for: a selection is read before the run has any limits to enforce.
    /// </remarks>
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

        List<PageRange> typed = [];

        foreach (string token in value.Split(','))
        {
            if (!TryReadToken(token, out PageRange range, out error))
            {
                selection = null;
                return false;
            }

            typed.Add(range);
        }

        if (typed.Count == 0)
        {
            // Unreachable through Split, which yields at least one token for any string — including
            // the empty one, which TryReadToken refuses by name. Kept because "a selection that
            // selects nothing" is the one shape the loop above could not otherwise rule out, and an
            // empty Ranges list would silently mean `all` at every later reader.
            selection = null;
            error = Refusal(value, "it names no page");
            return false;
        }

        selection = new PageSelection(false, Normalise(typed));
        error = null;
        return true;
    }

    /// <summary>
    /// The typed ranges as one ascending, non-overlapping, non-adjacent set.
    /// </summary>
    /// <remarks>
    /// Adjacent runs merge as well as overlapping ones, because the §7.1 form is a form of the
    /// <em>set</em>: <c>1,2,3</c> and <c>1-3</c> name the same pages and have to render the same
    /// way, or one conversion gets two FS-07 §8.2 document IDs.
    /// </remarks>
    private static List<PageRange> Normalise(List<PageRange> typed)
    {
        typed.Sort(static (left, right) => left.First != right.First
            ? left.First.CompareTo(right.First)
            : left.Last.CompareTo(right.Last));

        List<PageRange> merged = [];

        foreach (PageRange range in typed)
        {
            if (merged.Count == 0)
            {
                merged.Add(range);
                continue;
            }

            PageRange last = merged[^1];

            // `range.First - 1 <= last.Last` rather than `last.Last + 1 >= range.First`: the second
            // overflows when a range ends at int.MaxValue, and the first cannot underflow because
            // TryReadPage refuses anything below 1.
            if (range.First - 1 <= last.Last)
            {
                merged[^1] = last with { Last = Math.Max(last.Last, range.Last) };
                continue;
            }

            merged.Add(range);
        }

        return merged;
    }

    private static bool TryReadToken(
        string token,
        out PageRange range,
        [NotNullWhen(false)] out string? error)
    {
        range = default;

        int dash = token.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0)
        {
            if (!TryReadPage(token, out int page, out error))
            {
                return false;
            }

            range = new PageRange(page, page);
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

        range = new PageRange(first, last);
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
    /// Runs are written as ranges rather than page by page, because the form has to be canonical:
    /// <c>1,2,3</c> and <c>1-3</c> are one selection, and a form that wrote them differently would
    /// give one run two document IDs. <see cref="Normalise"/> has already made every entry a
    /// maximal run, so this is a rendering step and nothing more.
    /// </remarks>
    private static string Render(IReadOnlyList<PageRange> ranges) => string.Join(
        ',',
        ranges.Select(static range => range.First == range.Last
            ? range.First.ToString(CultureInfo.InvariantCulture)
            : $"{range.First.ToString(CultureInfo.InvariantCulture)}-{range.Last.ToString(CultureInfo.InvariantCulture)}"));

    private static string Refusal(string what, string why) =>
        $"token '{what}': {why}. Write '{ConvertOptions.AllPages}', or pages and ranges like "
        + "'1-5,8'";
}
