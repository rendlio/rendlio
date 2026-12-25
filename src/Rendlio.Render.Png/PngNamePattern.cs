using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Rendlio.Render.Png;

/// <summary>
/// Why a <c>--png-pattern</c> value cannot be expanded into one file name per printed page. Both
/// codes are FS-10 §4's invalid-input row — exit 3 — and neither is a warning: nothing has been
/// rendered when a pattern is read, so there is no deviation to report (FS-00 §8).
/// </summary>
public enum PngNamePatternErrorCode
{
    /// <summary>
    /// The pattern carries no <c>{page}</c> and the document has more than one page, so every page
    /// would be written to one name. FS-07 §10.4 states this refusal; the others are documented
    /// fallbacks (FS-07 OPEN-9).
    /// </summary>
    MissingPageToken,

    /// <summary>
    /// A <c>{</c> that opens none of the three tokens — <c>{sheet}</c>, <c>{Page}</c>, an unclosed
    /// <c>{</c>. FS-07 §10.4 lists the tokens it accepts and says nothing about a fourth; refusing
    /// is the documented fallback in force, and FS-07 OPEN-9 is where it is open.
    /// </summary>
    UnknownToken,
}

/// <summary>One reason a pattern was refused.</summary>
/// <param name="Code">Which rule refused it.</param>
/// <param name="Message">
/// Why, as the clause FS-10 §4's refusal is composed from: lower case, no flag name and no repeat
/// of the value, because <c>ConvertOptionsReader</c> prefixes both.
/// </param>
public sealed record PngNamePatternError(PngNamePatternErrorCode Code, string Message)
{
    /// <summary>Renders the refusal as its message, for logs and test output.</summary>
    /// <returns>The single-line rendering.</returns>
    public override string ToString() => Message;
}

/// <summary>
/// FS-07 §10.4's naming rule: one file per printed page, named by expanding the <c>{stem}</c>,
/// <c>{page}</c> and <c>{pages}</c> tokens of a <c>--png-pattern</c> value (FS-10 §2).
/// </summary>
/// <remarks>
/// <para>
/// <b>This expands names and writes nothing.</b> FS-12 §10 makes
/// <c>src/Rendlio.Engine/PartialOutputScope.cs</c> the single write site, with the
/// <c>.rendlio-partial</c> temp-then-rename protocol and the <c>CommitAll</c> that makes a
/// multi-page PNG set all-or-nothing; FS-07 §10 says so in as many words. What each page is
/// <em>called</em> is this type; who creates it is not.
/// </para>
/// <para>
/// <b>The expansion is textual, and deliberately so.</b> Every character outside a token is copied
/// verbatim — including <c>/</c>, <c>\</c> and every other character a file system has an opinion
/// about. A name is not a path until something opens it, and the two platforms disagree about
/// which characters separate one: <c>\</c> separates on Windows and is an ordinary name character
/// on Linux, so a refusal written here would make the engine's answer depend on its host, which
/// FS-00 §3 R4 forbids. Where a name becomes a path — FS-12 §10, which already compares output
/// paths case-insensitively — is where that question belongs, and FS-07 OPEN-11 is where it is
/// recorded as open.
/// </para>
/// <para>
/// <b>Two pages of one document can never be handed the same name.</b> Not by convention but by
/// construction: <see cref="PageToken"/> expands to the page's own decimal digits and every other
/// segment is the same on every page, so the names of a document differ exactly where its page
/// numbers do — and a pattern that has no <see cref="PageToken"/> never reaches a multi-page
/// expansion, because §10.4 refuses it first. Case folding cannot bring two of them together
/// either: decimal digits case-fold to themselves. FS-12 §10's collision rule is still the one that
/// matters, because it compares this document's names against whatever else is in the directory.
/// </para>
/// <para>
/// <b>Culture cannot reach any of this.</b> A page number is written with the invariant culture and
/// every comparison is ordinal, so the same pattern and the same document give the same names on
/// every host — the FS-00 §3 R4 property the whole engine is held to, and the reason a name that
/// varied with <c>CurrentCulture</c> would also give one conversion two FS-07 §8.2 document ids.
/// </para>
/// </remarks>
public static class PngNamePattern
{
    /// <summary>FS-10 §2's default value for <c>--png-pattern</c>.</summary>
    public const string DefaultPattern = "{stem}-{page}.png";

    /// <summary>The token FS-07 §10.4 expands to the input file name's stem.</summary>
    public const string StemToken = "{stem}";

    /// <summary>The token FS-07 §10.4 expands to the 1-based page number.</summary>
    public const string PageToken = "{page}";

    /// <summary>The token FS-07 §10.4 expands to the document's total page count.</summary>
    public const string PagesToken = "{pages}";

    /// <summary>
    /// Expands a pattern into the name of every page of a document, in page order.
    /// </summary>
    /// <param name="pattern">
    /// The <c>--png-pattern</c> value as typed, or <see cref="DefaultPattern"/> when none was.
    /// </param>
    /// <param name="stem">
    /// What <see cref="StemToken"/> stands for — FS-10 §2's "input filename stem". The caller
    /// chooses it: this type never sees the input, and an input that has no file name at all (a
    /// workbook read from standard input) is the caller's question, the same one FS-07 OPEN-4 asks
    /// about the PDF Title.
    /// </param>
    /// <param name="pageCount">
    /// How many pages were printed, which is also what <see cref="PagesToken"/> stands for.
    /// </param>
    /// <param name="names">
    /// One name per page, page 1 first, when the pattern is one this rule accepts; otherwise null.
    /// </param>
    /// <param name="error">Why the pattern was refused, when it was; otherwise null.</param>
    /// <returns>Whether the pattern expands.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="pattern"/> or <paramref name="stem"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pageCount"/> is below 1. A document with no printed page is not a naming
    /// question: FS-12 §10 has nothing to promote and the run never reaches this rule, so a caller
    /// that arrives here with one is an engine defect (FS-00 §8 exit 5), not a user error.
    /// </exception>
    /// <remarks>
    /// A pattern is read once however many pages it is expanded for, and the refusals are found
    /// during that read: an unknown token is refused where it is met, so a pattern that carries one
    /// <em>and</em> lacks <see cref="PageToken"/> is refused for the token — the earlier fault, and
    /// the one whose remedy is not "add a token you may have meant to write already".
    /// </remarks>
    public static bool TryExpand(
        string pattern,
        string stem,
        int pageCount,
        [NotNullWhen(true)] out IReadOnlyList<string>? names,
        [NotNullWhen(false)] out PngNamePatternError? error)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(stem);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);

        names = null;

        if (!TryRead(pattern, out List<Segment>? segments, out bool namesThePage, out error))
        {
            return false;
        }

        if (!namesThePage && pageCount > 1)
        {
            error = MissingPage(pageCount);
            return false;
        }

        string total = pageCount.ToString(CultureInfo.InvariantCulture);
        string[] expanded = new string[pageCount];
        var builder = new StringBuilder(pattern.Length + total.Length + stem.Length);

        for (int page = 1; page <= pageCount; page++)
        {
            builder.Clear();
            string number = page.ToString(CultureInfo.InvariantCulture);

            foreach (Segment segment in segments)
            {
                builder.Append(segment.Kind switch
                {
                    SegmentKind.Stem => stem,
                    SegmentKind.Page => number,
                    SegmentKind.Pages => total,
                    _ => segment.Text,
                });
            }

            expanded[page - 1] = builder.ToString();
        }

        names = expanded;
        error = null;
        return true;
    }

    /// <summary>
    /// The one refusal that needs no document: a <c>{</c> that opens none of the three tokens.
    /// </summary>
    /// <param name="pattern">The <c>--png-pattern</c> value as typed.</param>
    /// <returns>Why the pattern is refused, or null when it carries no such brace.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is null.</exception>
    /// <remarks>
    /// For a host that wants to refuse a mistyped token before it opens the workbook.
    /// <see cref="TryExpand"/> applies the same rule, so a host that does not ask loses nothing.
    /// </remarks>
    public static PngNamePatternError? Check(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        TryRead(pattern, out _, out _, out PngNamePatternError? error);
        return error;
    }

    /// <summary>
    /// Reads the pattern into the segments an expansion walks, refusing a <c>{</c> that opens none
    /// of the three tokens.
    /// </summary>
    /// <remarks>
    /// A <c>}</c> outside a token is ordinary text and is not looked at: it closes nothing, so a
    /// pattern carrying one is unambiguous. The scan is over <c>{</c> alone, which is the smallest
    /// rule that can refuse <c>{sheet}</c>, <c>{Page}</c> and an unclosed <c>{</c> alike.
    /// </remarks>
    private static bool TryRead(
        string pattern,
        [NotNullWhen(true)] out List<Segment>? segments,
        out bool namesThePage,
        [NotNullWhen(false)] out PngNamePatternError? error)
    {
        List<Segment> read = [];
        namesThePage = false;
        int literalStart = 0;
        int index = 0;

        while (index < pattern.Length)
        {
            if (pattern[index] != '{')
            {
                index++;
                continue;
            }

            if (index > literalStart)
            {
                read.Add(new Segment(SegmentKind.Literal, pattern[literalStart..index]));
            }

            // The three are mutually exclusive at any one index — each carries its own closing
            // brace, so {page} and {pages} differ at the character after "page" — and the order
            // below is therefore a reading convenience rather than a longest-match rule.
            if (Opens(pattern, index, PagesToken))
            {
                read.Add(new Segment(SegmentKind.Pages, PagesToken));
                index += PagesToken.Length;
            }
            else if (Opens(pattern, index, PageToken))
            {
                read.Add(new Segment(SegmentKind.Page, PageToken));
                namesThePage = true;
                index += PageToken.Length;
            }
            else if (Opens(pattern, index, StemToken))
            {
                read.Add(new Segment(SegmentKind.Stem, StemToken));
                index += StemToken.Length;
            }
            else
            {
                segments = null;
                error = Unknown(pattern, index);
                return false;
            }

            literalStart = index;
        }

        if (literalStart < pattern.Length)
        {
            read.Add(new Segment(SegmentKind.Literal, pattern[literalStart..]));
        }

        segments = read;
        error = null;
        return true;
    }

    private static bool Opens(string pattern, int index, string token) =>
        pattern.AsSpan(index).StartsWith(token, StringComparison.Ordinal);

    /// <summary>FS-07 §10.4's stated refusal: one file per page, and this pattern names one file.</summary>
    private static PngNamePatternError MissingPage(int pageCount) => new(
        PngNamePatternErrorCode.MissingPageToken,
        "the document has "
        + pageCount.ToString(CultureInfo.InvariantCulture)
        + " pages and PNG output is one file per page, so a pattern without "
        + PageToken
        + " names one file for all of them; write "
        + PageToken
        + " into it, as the default "
        + DefaultPattern
        + " does");

    /// <summary>
    /// The documented fallback of FS-07 OPEN-9, refusing rather than keeping the run as text.
    /// </summary>
    /// <remarks>
    /// The run quoted back is <c>{</c> up to and including the next <c>}</c>, or the rest of the
    /// pattern when there is none — what the user most likely meant as a token, so the refusal
    /// names the thing they typed rather than one character of it.
    /// </remarks>
    private static PngNamePatternError Unknown(string pattern, int index)
    {
        int close = pattern.IndexOf('}', index);
        string run = close < 0 ? pattern[index..] : pattern[index..(close + 1)];

        return new PngNamePatternError(
            PngNamePatternErrorCode.UnknownToken,
            "'"
            + run
            + "' is not one of its tokens; write "
            + StemToken
            + ", "
            + PageToken
            + " or "
            + PagesToken
            + ", and leave no other '{' in the pattern");
    }

    private enum SegmentKind
    {
        Literal,
        Stem,
        Page,
        Pages,
    }

    /// <summary>A run of the pattern: literal text, or one of the three tokens.</summary>
    /// <param name="Kind">What the run is.</param>
    /// <param name="Text">The text as it was written — the literal itself, or the token's spelling.</param>
    private readonly record struct Segment(SegmentKind Kind, string Text);
}
