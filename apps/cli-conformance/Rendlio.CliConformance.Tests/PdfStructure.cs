using System.Globalization;
using System.Text;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// A cross-reference-level read of a PDF, enough to say the word "parseable" and mean it.
/// </summary>
/// <remarks>
/// <para>Deliberately not a PDF library. <c>PdfPig</c> is pinned in the repo but restricted to the
/// <c>tests/Rendlio.Harness*</c> family by <c>spec/dependency-policy.json</c>, and any other reader would
/// be a new package — which this lane cannot add without an M1-queue item first
/// (apps/README.md, "Dependencies"). What the contract needs is narrow: that the file declares a
/// header, that its trailer points at a cross-reference table, that every offset in that table
/// lands on the object it claims, and that the catalogue and page tree agree with the page count
/// the report reported. All of that is byte work.</para>
/// <para>Reads the file as Latin-1, which is a total mapping from bytes to chars: PDF syntax is
/// ASCII, and a stream's binary payload must survive the round trip without a decoder replacing
/// bytes it dislikes.</para>
/// </remarks>
internal sealed class PdfStructure
{
    private readonly string _text;

    private PdfStructure(string text)
    {
        _text = text;
    }

    /// <summary>Object numbers the cross-reference table marks as in use, and their offsets.</summary>
    private readonly Dictionary<int, int> _inUse = [];

    /// <summary>
    /// Reads a PDF and asserts it is structurally sound: header, trailer, a cross-reference table
    /// whose every in-use entry points at the matching <c>N 0 obj</c>, and a resolvable catalogue.
    /// </summary>
    /// <param name="path">The document path.</param>
    /// <returns>The parsed structure, for further per-row assertions.</returns>
    internal static PdfStructure ReadAndAssertParseable(string path)
    {
        File.Exists(path).ShouldBeTrue($"'{path}' was not written.");

        byte[] bytes = File.ReadAllBytes(path);
        var pdf = new PdfStructure(Encoding.Latin1.GetString(bytes));

        pdf._text.StartsWith("%PDF-1.", StringComparison.Ordinal).ShouldBeTrue(
            $"'{path}' does not start with a %PDF-1.x header.");
        pdf._text.TrimEnd('\n', '\r').EndsWith("%%EOF", StringComparison.Ordinal).ShouldBeTrue(
            $"'{path}' does not end with %%EOF.");

        int startxref = pdf._text.LastIndexOf("startxref", StringComparison.Ordinal);
        startxref.ShouldBeGreaterThan(-1, $"'{path}' has no startxref.");

        int xrefOffset = int.Parse(
            pdf._text[(startxref + "startxref".Length)..].Trim().Split('\n')[0].Trim(),
            CultureInfo.InvariantCulture);

        // The whole point of startxref: follow it and the table has to be there. A file whose
        // offset is wrong opens in nothing, however well-formed the rest of it reads.
        pdf._text[xrefOffset..].StartsWith("xref", StringComparison.Ordinal).ShouldBeTrue(
            $"'{path}': startxref points at offset "
            + $"{xrefOffset.ToString(CultureInfo.InvariantCulture)}, which is not an xref table.");

        pdf.ReadCrossReferenceTable(xrefOffset, path);

        int root = pdf.TrailerReference("/Root", path);
        ShouldDeclareType(pdf.Dictionary(root), "Catalog", $"'{path}'s catalogue");

        return pdf;
    }

    /// <summary>
    /// Asserts the page tree carries exactly <paramref name="expected"/> pages: the
    /// <c>/Count</c> the catalogue's <c>/Pages</c> declares, the number of <c>/Kids</c> it lists,
    /// and the number of objects that are actually <c>/Type /Page</c> all agree.
    /// </summary>
    /// <param name="expected">The page count the report claims.</param>
    internal void ShouldHavePageCount(int expected)
    {
        int catalogue = TrailerReference("/Root", "<pdf>");
        int pagesObject = Reference(Dictionary(catalogue), "/Pages");
        string pages = Dictionary(pagesObject);

        Count(pages).ShouldBe(expected, "the page tree's /Count");
        Kids(pages).Length.ShouldBe(expected, "the page tree's /Kids");

        foreach (int kid in Kids(pages))
        {
            ShouldDeclareType(
                Dictionary(kid),
                "Page",
                $"page-tree kid {kid.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    // Deliberately no accessor for the raw text. The obvious use would be asserting the stub's
    // banner, and no FS pins that string — a suite that is the swap-day contract must not
    // assert an implementation's wording. What the contract says about the document is that it
    // exists, parses, and has the page count the report claims, which is all above.

    private void ReadCrossReferenceTable(int xrefOffset, string path)
    {
        // `xref\n<first> <count>\n` then <count> fixed-width 20-byte entries.
        string[] header = _text[(xrefOffset + "xref".Length)..]
            .TrimStart('\r', '\n')
            .Split('\n')[0]
            .Trim()
            .Split(' ');

        header.Length.ShouldBe(2, $"'{path}': malformed xref subsection header.");
        int first = int.Parse(header[0], CultureInfo.InvariantCulture);
        int count = int.Parse(header[1], CultureInfo.InvariantCulture);
        count.ShouldBeGreaterThan(0, $"'{path}': the xref table declares no entries.");

        int entries = _text.IndexOf('\n', _text.IndexOf("xref", xrefOffset, StringComparison.Ordinal)) + 1;
        entries = _text.IndexOf('\n', entries) + 1;

        for (int index = 0; index < count; index++)
        {
            string entry = _text.Substring(entries + (index * 20), 20);
            char kind = entry[17];
            if (kind == 'f')
            {
                continue;
            }

            kind.ShouldBe('n', $"'{path}': xref entry {index.ToString(CultureInfo.InvariantCulture)} is neither 'n' nor 'f'.");
            int offset = int.Parse(entry[..10], CultureInfo.InvariantCulture);
            int number = first + index;

            // The load-bearing assertion: an offset that does not land on `N 0 obj` is a table
            // that no reader can use, and it is exactly what a hand-built PDF gets wrong.
            string expected = $"{number.ToString(CultureInfo.InvariantCulture)} 0 obj";
            _text[offset..].StartsWith(expected, StringComparison.Ordinal).ShouldBeTrue(
                $"'{path}': xref says object {number.ToString(CultureInfo.InvariantCulture)} is at "
                + $"offset {offset.ToString(CultureInfo.InvariantCulture)}, where the file reads "
                + $"'{_text.Substring(offset, Math.Min(24, _text.Length - offset))}'.");

            _inUse[number] = offset;
        }
    }

    /// <summary>Asserts a dictionary's <c>/Type</c> is the named one.</summary>
    /// <remarks>
    /// <para><b>The white space between a key and a name value is optional, so this cannot be a
    /// substring search for <c>"/Type /Catalog"</c>.</b> A PDF name is self-delimiting
    /// (ISO 32000-1 §7.3.5), and writers differ: the stub writes the space, PdfSharp — which the
    /// engine emits through — writes <c>/Type/Catalog</c>. The spaced spelling was what this reader
    /// asked for until RE-1037, so a perfectly ordinary catalogue read as an unparseable document,
    /// and the failure was a property of the writer rather than of anything the contract
    /// states.</para>
    /// <para>The name's end is checked as well as its start, so <c>/Type/Pages</c> is not a
    /// <c>/Page</c>: the two live in one page tree and the difference is the whole of what
    /// <see cref="ShouldHavePageCount"/> is counting.</para>
    /// <para><b>And the KEY is found the same way the value is read — boundary-terminated, at the
    /// top level.</b> <c>/Type</c> is a prefix of <c>/Type1</c>, and a page's own
    /// <c>/Resources &lt;&lt; /Font &lt;&lt; … /Subtype /Type1 &gt;&gt; &gt;&gt;</c> may be written
    /// before its <c>/Type /Page</c> — nothing in ISO 32000-1 orders a dictionary's keys — so a
    /// first-match search would read a font subtype, or a nested dictionary's own <c>/Type</c>, as
    /// this dictionary's and fail for a reason nothing states. Depth is counted over
    /// <c>&lt;&lt;</c> and <c>&gt;&gt;</c> exactly as <see cref="Dictionary"/> counts it, and
    /// shares its one limitation: a literal string containing an unbalanced <c>&lt;&lt;</c> would
    /// throw the count off. No fixture or engine output in this suite has one.</para>
    /// </remarks>
    /// <param name="dictionary">The dictionary text.</param>
    /// <param name="type">The type name, without its leading solidus.</param>
    /// <param name="subject">What to call the dictionary in a failure message.</param>
    private static void ShouldDeclareType(string dictionary, string type, string subject)
    {
        int at = TopLevelKey(dictionary, "/Type");
        at.ShouldBeGreaterThan(-1, $"{subject} declares no /Type: {dictionary}");

        int value = at + "/Type".Length;
        while (value < dictionary.Length && char.IsWhiteSpace(dictionary[value]))
        {
            value++;
        }

        string name = "/" + type;
        int end = value + name.Length;
        bool declared = dictionary.AsSpan(value).StartsWith(name, StringComparison.Ordinal)
            && (end >= dictionary.Length || IsNameBoundary(dictionary[end]));

        declared.ShouldBeTrue($"{subject} should declare /Type {name} and reads: {dictionary}");
    }

    /// <summary>Whether a character ends a PDF name — white space, or an ISO 32000-1 §7.2.2 delimiter.</summary>
    /// <param name="character">The character after the name.</param>
    /// <returns>Whether the name ends there.</returns>
    private static bool IsNameBoundary(char character) =>
        char.IsWhiteSpace(character) || "()<>[]{}/%".Contains(character, StringComparison.Ordinal);

    /// <summary>
    /// Where <paramref name="key"/> appears as a key of <paramref name="dictionary"/> itself: a
    /// complete name, outside every sub-dictionary.
    /// </summary>
    /// <param name="dictionary">The dictionary text, as <see cref="Dictionary"/> returns it.</param>
    /// <param name="key">The key, leading solidus included.</param>
    /// <returns>The index, or <c>-1</c>.</returns>
    private static int TopLevelKey(string dictionary, string key)
    {
        // `Dictionary` returns the outer `<<` and `>>` as part of the text, so this dictionary's own
        // keys sit one pair in. Skipping the pair it opens with is what makes "top level" mean this
        // dictionary and not the one wrapping it — count from index 0 and every key here is nested.
        int start = dictionary.StartsWith("<<", StringComparison.Ordinal) ? 2 : 0;

        int depth = 0;
        for (int index = start; index < dictionary.Length; index++)
        {
            if (index < dictionary.Length - 1 && dictionary[index] == '<' && dictionary[index + 1] == '<')
            {
                depth++;
                index++;
                continue;
            }

            if (index < dictionary.Length - 1 && dictionary[index] == '>' && dictionary[index + 1] == '>')
            {
                depth--;
                index++;
                continue;
            }

            int end = index + key.Length;
            if (depth == 0
                && dictionary.AsSpan(index).StartsWith(key, StringComparison.Ordinal)
                && (end >= dictionary.Length || IsNameBoundary(dictionary[end])))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>One object's dictionary text, between <c>&lt;&lt;</c> and its matching <c>&gt;&gt;</c>.</summary>
    private string Dictionary(int number)
    {
        _inUse.ContainsKey(number).ShouldBeTrue(
            $"object {number.ToString(CultureInfo.InvariantCulture)} is not in the xref table.");

        int open = _text.IndexOf("<<", _inUse[number], StringComparison.Ordinal);
        open.ShouldBeGreaterThan(-1);

        int depth = 0;
        for (int index = open; index < _text.Length - 1; index++)
        {
            if (_text[index] == '<' && _text[index + 1] == '<')
            {
                depth++;
                index++;
            }
            else if (_text[index] == '>' && _text[index + 1] == '>')
            {
                depth--;
                index++;
                if (depth == 0)
                {
                    return _text[open..(index + 1)];
                }
            }
        }

        throw new InvalidOperationException(
            $"object {number.ToString(CultureInfo.InvariantCulture)} has an unterminated dictionary.");
    }

    private int TrailerReference(string key, string path)
    {
        int trailer = _text.LastIndexOf("trailer", StringComparison.Ordinal);
        trailer.ShouldBeGreaterThan(-1, $"'{path}' has no trailer.");
        return Reference(_text[trailer..], key);
    }

    /// <summary>The object number an <c>/Key N 0 R</c> entry names.</summary>
    private static int Reference(string dictionary, string key)
    {
        int at = dictionary.IndexOf(key, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, $"no {key} entry.");

        // `>` is a separator here for the same reason it is one in `Count` below, and the same
        // reason ShouldDeclareType cannot search for "/Type /Catalog": nothing obliges a writer to
        // put white space before the `>>` that closes the dictionary, so the last token of
        // `/Pages 2 0 R>>` is `R` and reading it as `R>>` refuses a lawful file. Neither binary in
        // this suite writes it that way today — this is the reader being right rather than lucky.
        string[] parts = dictionary[(at + key.Length)..]
            .TrimStart()
            .Split([' ', '\r', '\n', '>'], StringSplitOptions.RemoveEmptyEntries);

        parts.Length.ShouldBeGreaterThanOrEqualTo(3);
        parts[2].ShouldBe("R", $"{key} is not an indirect reference.");
        return int.Parse(parts[0], CultureInfo.InvariantCulture);
    }

    private static int Count(string dictionary)
    {
        int at = dictionary.IndexOf("/Count", StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, "the page tree has no /Count.");
        return int.Parse(
            dictionary[(at + "/Count".Length)..]
                .TrimStart()
                .Split([' ', '\r', '\n', '>'], StringSplitOptions.RemoveEmptyEntries)[0],
            CultureInfo.InvariantCulture);
    }

    private static int[] Kids(string dictionary)
    {
        int open = dictionary.IndexOf("/Kids", StringComparison.Ordinal);
        open.ShouldBeGreaterThan(-1, "the page tree has no /Kids.");
        open = dictionary.IndexOf('[', open);
        int close = dictionary.IndexOf(']', open);

        string[] tokens = dictionary[(open + 1)..close]
            .Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        // `N 0 R` triples.
        (tokens.Length % 3).ShouldBe(0, "/Kids is not a list of indirect references.");
        return [.. Enumerable.Range(0, tokens.Length / 3)
            .Select(triple => int.Parse(tokens[triple * 3], CultureInfo.InvariantCulture))];
    }
}
