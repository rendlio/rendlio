using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// One indirect object, as this reader found it.
/// </summary>
/// <param name="Number">Its object number.</param>
/// <param name="Offset">Where its <c>N 0 obj</c> header starts in the file.</param>
/// <param name="Body">Its bytes, header through <c>endobj</c>, decoded ISO-8859-1.</param>
internal sealed record PdfObject(int Number, int Offset, string Body)
{
    /// <summary>
    /// The object's <c>/Type</c> name without the slash, or <see langword="null"/> when it has none
    /// — a content stream and a font-file stream both do.
    /// </summary>
    internal string? Type
    {
        get
        {
            Match match = Regex.Match(Body, @"/Type\s*/([A-Za-z0-9]+)", RegexOptions.None);
            return match.Success ? match.Groups[1].Value : null;
        }
    }

    /// <summary>Whether the object carries a stream.</summary>
    internal bool HasStream =>
        Body.Contains("stream", StringComparison.Ordinal) && Body.Contains("endstream", StringComparison.Ordinal);

    /// <summary>
    /// The object's <b>dictionary</b> — <see cref="Body"/> up to the <c>stream</c> keyword, or the
    /// whole of it when the object carries no stream.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What this is for: a key means something in a dictionary and nothing in a payload.</b> An
    /// assertion that a document carries no <c>/AA</c> or no <c>/BM</c> is a statement about its
    /// structure, and the structure is the dictionaries. Asserting it over the raw file instead
    /// sweeps every Flate-compressed stream as well, where two- and three-byte needles are
    /// arithmetic rather than evidence: over a few kilobytes of compressed data a given three-byte
    /// sequence turns up about once in four thousand documents, deterministically per input — so a
    /// future fixture whose content stream happens to compress to those bytes reddens a
    /// <em>conformance</em> row for a reason that has nothing to do with conformance, and the
    /// failure message names the wrong thing entirely.
    /// </para>
    /// <para>
    /// The boundary is the <c>stream</c> keyword that closes a dictionary (<c>&gt;&gt;</c>, then the
    /// keyword, then the EOL ISO 32000-1 §7.3.8.1 requires), not the first spelling of the word — a
    /// dictionary can hold a caller-controlled string, and FS-07 §9's <c>/Title</c> is one.
    /// </para>
    /// </remarks>
    internal string Dictionary
    {
        get
        {
            if (!HasStream)
            {
                return Body;
            }

            Match match = Regex.Match(Body, @"(?<=>>\s*)stream\r?\n", RegexOptions.None);
            return match.Success ? Body[..match.Index] : Body;
        }
    }

    /// <summary>The value of one name-valued key, without the leading slash of the value.</summary>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The name, or <see langword="null"/> when the key is absent or is not a name.</returns>
    internal string? Name(string key)
    {
        Match match = Regex.Match(
            Body,
            Regex.Escape(key) + @"\s*/([A-Za-z0-9]+)",
            RegexOptions.None);

        return match.Success ? match.Groups[1].Value : null;
    }
}

/// <summary>
/// A PDF reader for the emitter's own output, written from ISO 32000-1 and reading nothing but the
/// bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the tests do not use PdfSharp to read, and do not use the emitter's own
/// <c>PdfBytes</c>.</b> ADR-001 Addendum A §A.6 instruction 8: "anything read back out of a saved
/// file is read out of the bytes — do not settle a question about what PdfSharp wrote by asking
/// PdfSharp to read it". <c>PdfBytes</c> is inside the emitter and exists to reach one object for
/// the §A.4 fixup; using it as the oracle for FS-07 §8.3's object order would make the order
/// assertion agree with the reader that the emitter itself trusts. This type is the second witness.
/// </para>
/// <para>
/// <b>Two paths, cross-checked, which is what makes it an oracle rather than a parser.</b>
/// <see cref="Objects"/> walks the xref table and verifies that every in-use entry's offset lands
/// on that object's own <c>N 0 obj</c> header — arm 6's check, which is what makes ADR-001 §A.4's
/// "length-preserving" a claim rather than a hope. <see cref="ScannedObjectNumbers"/> ignores the
/// xref completely and reads the headers off the file in the order they appear. A test that
/// compares the two is comparing the file's own table of contents against the file's own contents.
/// </para>
/// </remarks>
internal sealed class PdfFile
{
    private static readonly Encoding Latin1 = Encoding.Latin1;

    private readonly byte[] _bytes;

    private readonly string _text;

    /// <summary>Reads one PDF.</summary>
    /// <param name="bytes">The file.</param>
    /// <exception cref="InvalidOperationException">The file does not describe itself well enough to walk.</exception>
    internal PdfFile(byte[] bytes)
    {
        _bytes = bytes ?? throw new ArgumentNullException(nameof(bytes));
        _text = Latin1.GetString(bytes);

        XrefSections = CountXrefSections(_text);
        FreeEntries = ReadXref(_text, out Dictionary<int, int> offsets);
        Objects = offsets
            .OrderBy(entry => entry.Key)
            .Select(entry => ReadObject(_text, entry.Key, entry.Value))
            .ToList();
    }

    /// <summary>The whole file.</summary>
    internal byte[] Bytes => _bytes;

    /// <summary>The in-use objects, in object-number order, as the xref lists them.</summary>
    internal IReadOnlyList<PdfObject> Objects { get; }

    /// <summary>How many <c>xref</c> keywords the file carries. FS-07 §8.3 requires exactly one.</summary>
    internal int XrefSections { get; }

    /// <summary>
    /// How many xref entries are marked free, excluding the mandatory object-0 head of the free
    /// list. FS-07 §8.3's "no free-list reuse" is about a file with none of its own.
    /// </summary>
    internal int FreeEntries { get; }

    /// <summary>The PDF header line, e.g. <c>%PDF-1.7</c>.</summary>
    /// <remarks>
    /// The comparison is named rather than defaulted, and that is not decoration: this file is
    /// compiled into <c>tests/Rendlio.Engine.Tests</c> as well, which opts out of the repo-wide
    /// <c>InvariantGlobalization</c> so its own suite can force a hostile culture — and CA1307,
    /// which is inert while every real culture collapses to the invariant one, is an error there.
    /// Ordinal is also what a byte scan over a Latin-1 decoding of a PDF means.
    /// </remarks>
    internal string Header => _text[.._text.IndexOf('\n', StringComparison.Ordinal)].TrimEnd('\r');

    /// <summary>The object numbers in the order their <c>N 0 obj</c> headers appear, xref ignored.</summary>
    internal IReadOnlyList<int> ScannedObjectNumbers =>
        Regex.Matches(_text, @"(?:^|[\r\n])(\d+) 0 obj", RegexOptions.None)
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();

    /// <summary>The trailer dictionary's text.</summary>
    internal string Trailer
    {
        get
        {
            int at = _text.LastIndexOf("trailer", StringComparison.Ordinal);
            Assert.True(at >= 0, "the file has no trailer");

            int end = _text.IndexOf("startxref", at, StringComparison.Ordinal);
            return end < 0 ? _text[at..] : _text[at..end];
        }
    }

    /// <summary>
    /// The two entries of the trailer's <c>/ID</c> array, each as the hex digits it was written
    /// with, upper-cased so two spellings of one value compare equal.
    /// </summary>
    internal IReadOnlyList<string> DocumentIds
    {
        get
        {
            Match match = Regex.Match(
                Trailer,
                @"/ID\s*\[\s*<([0-9A-Fa-f]*)>\s*<([0-9A-Fa-f]*)>\s*\]",
                RegexOptions.None);

            Assert.True(match.Success, "the trailer carries no /ID array of two hex strings: " + Trailer);
            return [match.Groups[1].Value.ToUpperInvariant(), match.Groups[2].Value.ToUpperInvariant()];
        }
    }

    /// <summary>The object the trailer's <c>/Info</c> points at.</summary>
    internal PdfObject Info => Referenced(Trailer, "/Info");

    /// <summary>The object the trailer's <c>/Root</c> points at.</summary>
    internal PdfObject Catalog => Referenced(Trailer, "/Root");

    /// <summary>The object the catalog's <c>/Metadata</c> points at, or <see langword="null"/>.</summary>
    internal PdfObject? XmpMetadata =>
        ReferenceNumber(Catalog.Body, "/Metadata") is int number ? Object(number) : null;

    /// <summary>One object by number.</summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object.</returns>
    internal PdfObject Object(int number) =>
        Objects.SingleOrDefault(candidate => candidate.Number == number)
        ?? throw new InvalidOperationException(
            "no in-use object " + number.ToString(CultureInfo.InvariantCulture) + " in the xref");

    /// <summary>
    /// The value of one literal-string entry in a DocInfo-style dictionary, undecoded — the bytes
    /// between the parentheses, as written.
    /// </summary>
    /// <param name="body">The object's body.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The literal, or <see langword="null"/> when the key is absent or is not a literal string.</returns>
    internal static string? LiteralString(string body, string key)
    {
        // Deliberately not `\(([^)]*)\)`: PdfSharp escapes a nested parenthesis, and that pattern
        // stops at the first `\)`, measures the body one character short and leaves a stray `)`.
        // ADR-001 Addendum A arm 7 records the trap by name. This one skips an escaped character
        // as a unit.
        Match match = Regex.Match(
            body,
            Regex.Escape(key) + @"\s*\(((?:\\.|[^\\()])*)\)",
            RegexOptions.Singleline);

        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Every offset in the file at which an XMP <c>uuid:</c> literal begins.</summary>
    /// <returns>The offsets, ascending.</returns>
    internal IReadOnlyList<int> UuidLiteralOffsets()
    {
        List<int> found = [];
        int at = 0;
        while (true)
        {
            int next = _text.IndexOf("uuid:", at, StringComparison.Ordinal);
            if (next < 0)
            {
                return found;
            }

            found.Add(next);
            at = next + 1;
        }
    }

    /// <summary>The object one key of one dictionary references.</summary>
    /// <param name="body">The dictionary text.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The object.</returns>
    private PdfObject Referenced(string body, string key)
    {
        int? number = ReferenceNumber(body, key);
        Assert.True(number is not null, $"no indirect reference under {key} in: {body}");
        return Object(number!.Value);
    }

    /// <summary>The object number one key of one dictionary references.</summary>
    /// <param name="body">The dictionary text.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    private static int? ReferenceNumber(string body, string key)
    {
        Match match = Regex.Match(
            body,
            Regex.Escape(key) + @"\s+(\d+)\s+(\d+)\s+R\b",
            RegexOptions.None);

        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Reads the xref table the last <c>startxref</c> names.</summary>
    /// <param name="text">The file, ISO-8859-1 decoded.</param>
    /// <param name="offsets">Receives the in-use entries.</param>
    /// <returns>How many entries were marked free, excluding object 0.</returns>
    private static int ReadXref(string text, out Dictionary<int, int> offsets)
    {
        int startxref = text.LastIndexOf("startxref", StringComparison.Ordinal);
        Assert.True(startxref >= 0, "the file has no startxref");

        Match pointer = Regex.Match(
            text[startxref..],
            @"startxref\s+(\d+)",
            RegexOptions.None);
        Assert.True(pointer.Success, "startxref is not followed by an offset");

        int sectionAt = int.Parse(pointer.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(
            sectionAt >= 0 && sectionAt < text.Length,
            $"startxref points outside the file, at {sectionAt.ToString(CultureInfo.InvariantCulture)}");
        Assert.StartsWith("xref", text[sectionAt..], StringComparison.Ordinal);

        offsets = [];
        int free = 0;
        int cursor = sectionAt + "xref".Length;

        while (true)
        {
            Match subsection = Regex.Match(
                text[cursor..],
                @"\A\s*(\d+)\s+(\d+)\s*[\r\n]+",
                RegexOptions.None);

            if (!subsection.Success)
            {
                return free;
            }

            int first = int.Parse(subsection.Groups[1].Value, CultureInfo.InvariantCulture);
            int count = int.Parse(subsection.Groups[2].Value, CultureInfo.InvariantCulture);
            cursor += subsection.Length;

            for (int index = 0; index < count; index++)
            {
                Match entry = Regex.Match(
                    text[cursor..],
                    @"\A(\d{10}) (\d{5}) ([nf])",
                    RegexOptions.None);

                Assert.True(entry.Success, $"xref entry {index.ToString(CultureInfo.InvariantCulture)} of the subsection starting at object {first.ToString(CultureInfo.InvariantCulture)} is malformed");

                if (entry.Groups[3].Value == "n")
                {
                    offsets[first + index] = int.Parse(entry.Groups[1].Value, CultureInfo.InvariantCulture);
                }
                else if (first + index != 0)
                {
                    // Object 0 is always the free-list head (ISO 32000-1 §7.5.4) and is not a reused
                    // slot; anything else marked free is.
                    free++;
                }

                // An entry is 20 bytes, but the trailing two are either "\r\n", " \r", " \n" or
                // "\n\n" depending on the producer, so the cursor advances over whatever whitespace
                // is actually there rather than over an assumed pair.
                cursor += entry.Length;
                while (cursor < text.Length && (text[cursor] == ' ' || text[cursor] == '\r' || text[cursor] == '\n'))
                {
                    cursor++;
                }
            }
        }
    }

    /// <summary>How many <c>xref</c> section keywords the file carries.</summary>
    /// <param name="text">The file, ISO-8859-1 decoded.</param>
    /// <returns>The count.</returns>
    private static int CountXrefSections(string text) => Regex.Count(
        text,
        @"(?:^|[\r\n])xref[\r\n]",
        RegexOptions.None);

    /// <summary>Reads one object at the offset the xref gave, checking the header is its own.</summary>
    /// <param name="text">The file, ISO-8859-1 decoded.</param>
    /// <param name="number">The object number the xref listed.</param>
    /// <param name="offset">The offset the xref listed.</param>
    /// <returns>The object.</returns>
    private static PdfObject ReadObject(string text, int number, int offset)
    {
        string header = number.ToString(CultureInfo.InvariantCulture) + " 0 obj";
        Assert.True(
            offset >= 0 && offset + header.Length <= text.Length,
            $"the xref offset for object {number.ToString(CultureInfo.InvariantCulture)} is outside the file");

        // ADR-001 Addendum A arm 6: every in-use entry's offset must land on its own header. This
        // is the check, and it is what would catch a rewrite that moved a byte.
        Assert.Equal(header, text.Substring(offset, header.Length));

        // Closed at the first `endobj` after the header — a simplification the product reader no
        // longer shares: PdfBytes closes a stream by the /Length its dictionary states, because the
        // metadata stream carries the caller's title and a title can spell the word (RE-689). This
        // oracle reads every object, DocInfo's literal /Title included, so such a title would
        // truncate two of them; the rows that spell PDF keywords into the title
        // (Fs07InvarianceTests) therefore read the whole file rather than through this type. A row
        // that needs one of those titles through the oracle is the row that teaches it the syntax.
        int end = text.IndexOf("endobj", offset, StringComparison.Ordinal);
        Assert.True(end >= 0, $"object {number.ToString(CultureInfo.InvariantCulture)} is not closed by an endobj");

        return new PdfObject(number, offset, text[offset..(end + "endobj".Length)]);
    }
}
