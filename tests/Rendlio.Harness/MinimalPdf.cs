using System.Globalization;
using System.Text;

namespace Rendlio.Harness;

/// <summary>An 8-bit sRGB colour — the only colour space the FS-13 fixture pages use.</summary>
/// <param name="Red">The red channel.</param>
/// <param name="Green">The green channel.</param>
/// <param name="Blue">The blue channel.</param>
internal readonly record struct MinimalPdfColour(byte Red, byte Green, byte Blue)
{
    /// <summary>Black.</summary>
    internal static MinimalPdfColour Black => new(0, 0, 0);

    /// <summary>White.</summary>
    internal static MinimalPdfColour White => new(255, 255, 255);
}

/// <summary>
/// One entry of a font's <c>/ToUnicode</c> CMap: the byte a content stream writes, and the scalar a
/// text extractor is told it means.
/// </summary>
/// <param name="Code">The single-byte character code, as written into the content stream.</param>
/// <param name="Unicode">The scalar the CMap maps that code to.</param>
/// <remarks>
/// The pair exists so a fixture can separate what a page <em>draws</em> from what its text layer
/// <em>says</em>. FS-13 §3 step 5c's garble rule is about the second, and the only honest way to
/// author a garbled run is to leave the glyphs alone and break the mapping — which is also what a
/// real broken cmap does.
/// </remarks>
internal readonly record struct MinimalPdfUnicodeEntry(char Code, char Unicode);

/// <summary>A font resource on a fixture page.</summary>
/// <param name="Key">The resource name, without the leading slash (<c>F1</c>).</param>
/// <param name="BaseFont">A Standard-14 base font name (<c>Helvetica</c>).</param>
/// <param name="ToUnicode">
/// The <c>/ToUnicode</c> entries, or empty for a font whose codes mean what WinAnsiEncoding says
/// they mean.
/// </param>
/// <remarks>
/// Standard-14 and never embedded: nothing in these fixtures is about font handling, and an
/// embedded face would put a licence question (FS-00 §5) inside a file whose subject is the diff
/// pipeline.
/// </remarks>
internal sealed record MinimalPdfFont(
    string Key,
    string BaseFont,
    IReadOnlyList<MinimalPdfUnicodeEntry> ToUnicode);

/// <summary>One string drawn at an absolute position.</summary>
/// <param name="Text">The characters, which must be representable in WinAnsiEncoding.</param>
/// <param name="LeftPt">Distance from the page's left edge, in points.</param>
/// <param name="BaselineTopPt">Distance from the page's TOP edge to the baseline, in points.</param>
/// <param name="FontKey">The <see cref="MinimalPdfFont.Key"/> to draw with.</param>
/// <param name="SizePt">The font size in points.</param>
/// <remarks>
/// <paramref name="BaselineTopPt"/> is measured from the top because FS-00 §6 fixes a top-left
/// origin for everything in this repo, and the fixture READMEs quote positions the same way. The
/// flip into PDF user space happens once, in <see cref="MinimalPdf"/>.
/// </remarks>
internal sealed record MinimalPdfText(
    string Text,
    double LeftPt,
    double BaselineTopPt,
    string FontKey = "F1",
    double SizePt = 10.0);

/// <summary>One filled rectangle, stated top-left-origin like everything else here.</summary>
/// <param name="LeftPt">Distance from the page's left edge, in points.</param>
/// <param name="TopPt">Distance from the page's top edge to the rectangle's top, in points.</param>
/// <param name="WidthPt">Width in points.</param>
/// <param name="HeightPt">Height in points.</param>
/// <param name="Colour">The fill colour.</param>
/// <remarks>
/// Filled with <c>re … f</c> and never stroked. FS-13 §3 step 4 builds its table masks from
/// <em>stroked</em> path segments longer than 36 pt, so a fill — however long — is not one, and the
/// two fixtures that paint large rectangles rely on that.
/// </remarks>
internal sealed record MinimalPdfFill(
    double LeftPt,
    double TopPt,
    double WidthPt,
    double HeightPt,
    MinimalPdfColour Colour);

/// <summary>
/// One straight stroked segment, stated top-left-origin like everything else here.
/// </summary>
/// <param name="FromLeftPt">The first endpoint's distance from the page's left edge.</param>
/// <param name="FromTopPt">The first endpoint's distance from the page's top edge.</param>
/// <param name="ToLeftPt">The second endpoint's distance from the left edge.</param>
/// <param name="ToTopPt">The second endpoint's distance from the top edge.</param>
/// <param name="WidthPt">The stroke width in points; 0 is a PDF hairline.</param>
/// <param name="Colour">The stroking colour.</param>
/// <remarks>
/// The counterpart of <see cref="MinimalPdfFill"/>, and it exists for the difference between them:
/// FS-13 §3 step 4 builds table masks from <em>stroked</em> segments, so a generator that could only
/// fill could assert that a fill is not a table mask and could never show that a stroke is one. No
/// committed fixture uses it — none of FS-13 §Fixtures' eleven rows is about table masks — so a page
/// with no stroke writes exactly the bytes it wrote before this record existed.
/// </remarks>
internal sealed record MinimalPdfStroke(
    double FromLeftPt,
    double FromTopPt,
    double ToLeftPt,
    double ToTopPt,
    double WidthPt,
    MinimalPdfColour Colour);

/// <summary>One page: its fills, painted first, then its strokes, then its text.</summary>
/// <param name="Fills">Rectangles, in paint order.</param>
/// <param name="Runs">Text runs, in draw order.</param>
internal sealed record MinimalPdfPage(
    IReadOnlyList<MinimalPdfFill> Fills,
    IReadOnlyList<MinimalPdfText> Runs)
{
    /// <summary>Stroked segments, painted after the fills and before the text.</summary>
    /// <value>Empty on every committed fixture page.</value>
    /// <remarks>
    /// An init-only property rather than a third positional parameter, so that not one of the
    /// generator's existing call sites moves and the committed bytes cannot change by accident:
    /// <c>HarnessFixtureRegeneration</c> re-derives all twenty PDFs on every run and compares.
    /// </remarks>
    internal IReadOnlyList<MinimalPdfStroke> Strokes { get; init; } = [];

    /// <summary>A page carrying only text.</summary>
    /// <param name="runs">The text runs.</param>
    /// <returns>The page.</returns>
    internal static MinimalPdfPage OfText(params MinimalPdfText[] runs) => new([], runs);
}

/// <summary>A whole document.</summary>
/// <param name="WidthPt">Media-box width in points.</param>
/// <param name="HeightPt">Media-box height in points.</param>
/// <param name="Fonts">The font resources, shared by every page.</param>
/// <param name="Pages">The pages, in order.</param>
internal sealed record MinimalPdfDocument(
    double WidthPt,
    double HeightPt,
    IReadOnlyList<MinimalPdfFont> Fonts,
    IReadOnlyList<MinimalPdfPage> Pages);

/// <summary>
/// A PDF writer with no opinions and no dependencies: it emits exactly the pages it is handed, in
/// bytes that are a pure function of the model.
/// </summary>
/// <remarks>
/// <para><b>Why hand-rolled.</b> The FS-13 §Fixtures pairs are the input to the differential
/// pipeline, so their bytes must not come from the engine's own PDF emitter — a fixture whose bytes
/// follow the code under test cannot falsify it. That is the rule <see cref="ZipBuilder"/> and
/// <see cref="NumFixtures"/> already live by, pointed at a different container. It is also why no
/// package was added: FS-00 §5 makes a PDF-authoring dependency an ADR, and these pages are a few
/// rectangles and a few strings.</para>
/// <para><b>Deterministic bytes.</b> There is no <c>/Info</c> dictionary, no <c>/ID</c>, no
/// <c>/CreationDate</c> and no compression — content streams are written raw. Nothing here reads a
/// clock, an environment or a culture (every number goes through
/// <see cref="CultureInfo.InvariantCulture"/>), and nothing is deflated, so the committed bytes do
/// not depend on which runtime packed them.</para>
/// <para><b>Scope.</b> Standard-14 fonts, WinAnsiEncoding, single-byte codes, uncompressed streams
/// and a classic cross-reference table. Enough for the pairs FS-13 §Fixtures asks for and
/// deliberately nothing more.</para>
/// </remarks>
internal static class MinimalPdf
{
    /// <summary>The header, and the binary marker §7.5.2 recommends so tools do not treat it as text.</summary>
    private static readonly byte[] Header = [.. "%PDF-1.7\n"u8, (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'];

    /// <summary>
    /// The one code outside ASCII these fixtures use: U+00A0, WinAnsi 0xA0. Written as an escape
    /// rather than as itself, so it is visible in a diff: a literal no-break space in source reads
    /// as an ordinary one.
    /// </summary>
    internal const char NoBreakSpace = '\u00A0';

    /// <summary>Renders a document to PDF bytes.</summary>
    /// <param name="document">The model to write.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] Write(MinimalPdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Object numbers are assigned before any body is built, because a page dictionary has to
        // name its font objects and its content stream by number.
        int next = 1;
        int catalogNumber = next++;
        int pagesNumber = next++;

        Dictionary<string, int> fontNumbers = [];
        Dictionary<string, int> toUnicodeNumbers = [];
        Dictionary<string, int> descriptorNumbers = [];
        foreach (MinimalPdfFont font in document.Fonts)
        {
            if (font.ToUnicode.Count > 0)
            {
                toUnicodeNumbers[font.Key] = next++;
                descriptorNumbers[font.Key] = next++;
            }

            fontNumbers[font.Key] = next++;
        }

        int[] pageNumbers = new int[document.Pages.Count];
        int[] contentNumbers = new int[document.Pages.Count];
        for (int i = 0; i < document.Pages.Count; i++)
        {
            pageNumbers[i] = next++;
            contentNumbers[i] = next++;
        }

        // A metrics-bearing font states widths for codes 32-126 only, so a run drawn with one has
        // to stay inside that range or its advances would be undefined — a silently mis-positioned
        // glyph, which is the one defect a fixture pair must never have.
        foreach (MinimalPdfFont font in document.Fonts.Where(f => f.ToUnicode.Count > 0))
        {
            foreach (MinimalPdfText run in document.Pages
                .SelectMany(page => page.Runs)
                .Where(run => string.Equals(run.FontKey, font.Key, StringComparison.Ordinal)))
            {
                foreach (char character in run.Text.Where(c => WinAnsi(c) is < FirstWidthCode or > LastWidthCode))
                {
                    throw new NotSupportedException(
                        $"U+{(int)character:X4} is outside the stated /Widths of font '{font.Key}'.");
                }
            }
        }

        Dictionary<int, byte[]> bodies = [];

        bodies[catalogNumber] = Ascii(
            $"<< /Type /Catalog /Pages {pagesNumber} 0 R >>");

        string kids = string.Join(" ", pageNumbers.Select(n => $"{n.ToString(CultureInfo.InvariantCulture)} 0 R"));
        bodies[pagesNumber] = Ascii(
            $"<< /Type /Pages /Kids [{kids}] /Count {document.Pages.Count.ToString(CultureInfo.InvariantCulture)} >>");

        foreach (MinimalPdfFont font in document.Fonts)
        {
            var dictionary = new StringBuilder();
            dictionary.Append(CultureInfo.InvariantCulture, $"<< /Type /Font /Subtype /Type1 /BaseFont /{font.BaseFont} /Encoding /WinAnsiEncoding");

            if (font.ToUnicode.Count > 0)
            {
                // A /ToUnicode CMap alone is not enough, measured against PdfPig 0.1.15: a Type1
                // font that omits /FirstChar and /Widths takes the library's Standard-14 path, which
                // resolves characters through the encoding and never opens the CMap — the run comes
                // back reading "Region" with the map in place and ignored. Stating the metrics moves
                // the font off that path, and the CMap is then honoured. They are Helvetica's own
                // AFM widths, so the glyph advances are unchanged and the page still rasterises
                // exactly as its unbroken twin does.
                bodies[toUnicodeNumbers[font.Key]] = Stream(Ascii(ToUnicodeCMap(font)));
                bodies[descriptorNumbers[font.Key]] = Ascii(FontDescriptor(font));

                dictionary.Append(CultureInfo.InvariantCulture, $" /FirstChar {FirstWidthCode} /LastChar {LastWidthCode} /Widths [");
                dictionary.AppendJoin(' ', HelveticaWidths.Select(w => w.ToString(CultureInfo.InvariantCulture)));
                dictionary.Append(CultureInfo.InvariantCulture, $"] /FontDescriptor {descriptorNumbers[font.Key]} 0 R");
                dictionary.Append(CultureInfo.InvariantCulture, $" /ToUnicode {toUnicodeNumbers[font.Key]} 0 R");
            }

            dictionary.Append(" >>");
            bodies[fontNumbers[font.Key]] = Ascii(dictionary.ToString());
        }

        string resources = "<< /Font << "
            + string.Join(
                " ",
                document.Fonts.Select(f => $"/{f.Key} {fontNumbers[f.Key].ToString(CultureInfo.InvariantCulture)} 0 R"))
            + " >> >>";

        for (int i = 0; i < document.Pages.Count; i++)
        {
            bodies[pageNumbers[i]] = Ascii(
                "<< /Type /Page /Parent "
                + pagesNumber.ToString(CultureInfo.InvariantCulture)
                + " 0 R /MediaBox [0 0 "
                + Number(document.WidthPt)
                + " "
                + Number(document.HeightPt)
                + "] /Resources "
                + resources
                + " /Contents "
                + contentNumbers[i].ToString(CultureInfo.InvariantCulture)
                + " 0 R >>");

            bodies[contentNumbers[i]] = Stream(ContentStream(document, document.Pages[i]));
        }

        return Assemble(bodies, catalogNumber);
    }

    /// <summary>Serialises the objects, the cross-reference table and the trailer.</summary>
    /// <param name="bodies">Object bodies by object number, 1-based and contiguous.</param>
    /// <param name="catalogNumber">The catalog's object number, for <c>/Root</c>.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] Assemble(Dictionary<int, byte[]> bodies, int catalogNumber)
    {
        using var file = new MemoryStream();
        file.Write(Header);

        int count = bodies.Count;
        int[] offsets = new int[count + 1];
        for (int number = 1; number <= count; number++)
        {
            offsets[number] = (int)file.Length;
            file.Write(Ascii($"{number.ToString(CultureInfo.InvariantCulture)} 0 obj\n"));
            file.Write(bodies[number]);
            file.Write("\nendobj\n"u8);
        }

        int startXref = (int)file.Length;
        file.Write(Ascii($"xref\n0 {(count + 1).ToString(CultureInfo.InvariantCulture)}\n"));

        // Every entry is exactly 20 bytes (PDF 32000-1 §7.5.4): ten digits, a space, five digits, a
        // space, the type, then a two-byte end-of-line. A reader that seeks by multiplication gets
        // the wrong object from a table whose rows are not all the same width.
        file.Write("0000000000 65535 f \n"u8);
        for (int number = 1; number <= count; number++)
        {
            file.Write(Ascii(
                offsets[number].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n"));
        }

        file.Write(Ascii(
            "trailer\n<< /Size "
            + (count + 1).ToString(CultureInfo.InvariantCulture)
            + " /Root "
            + catalogNumber.ToString(CultureInfo.InvariantCulture)
            + " 0 R >>\nstartxref\n"
            + startXref.ToString(CultureInfo.InvariantCulture)
            + "\n%%EOF\n"));

        return file.ToArray();
    }

    /// <summary>Builds one page's content stream.</summary>
    /// <param name="document">The document, for the media-box height the flip needs.</param>
    /// <param name="page">The page.</param>
    /// <returns>The uncompressed stream bytes.</returns>
    private static byte[] ContentStream(MinimalPdfDocument document, MinimalPdfPage page)
    {
        var content = new StringBuilder();

        foreach (MinimalPdfFill fill in page.Fills)
        {
            content.Append(Colour(fill.Colour)).Append(" rg\n");
            content
                .Append(Number(fill.LeftPt))
                .Append(' ')
                .Append(Number(document.HeightPt - fill.TopPt - fill.HeightPt))
                .Append(' ')
                .Append(Number(fill.WidthPt))
                .Append(' ')
                .Append(Number(fill.HeightPt))
                .Append(" re\nf\n");
        }

        foreach (MinimalPdfStroke stroke in page.Strokes)
        {
            // Stroking colour is RG and stroking width is w — the upper-case twins of the rg the
            // fills above use. A page that mixed them up would paint an invisible line and leave the
            // fill colour set for the next operator.
            content.Append(Colour(stroke.Colour)).Append(" RG\n");
            content.Append(Number(stroke.WidthPt)).Append(" w\n");
            content
                .Append(Number(stroke.FromLeftPt))
                .Append(' ')
                .Append(Number(document.HeightPt - stroke.FromTopPt))
                .Append(" m\n")
                .Append(Number(stroke.ToLeftPt))
                .Append(' ')
                .Append(Number(document.HeightPt - stroke.ToTopPt))
                .Append(" l\nS\n");
        }

        if (page.Runs.Count == 0)
        {
            return Ascii(content.ToString());
        }

        // Text is always black, stated rather than inherited: a page that painted a fill first has
        // left the non-stroking colour on that fill.
        content.Append("0 0 0 rg\nBT\n");

        string? activeFont = null;
        double activeSize = double.NaN;
        foreach (MinimalPdfText run in page.Runs)
        {
            if (!string.Equals(activeFont, run.FontKey, StringComparison.Ordinal)
                || !activeSize.Equals(run.SizePt))
            {
                content
                    .Append('/')
                    .Append(run.FontKey)
                    .Append(' ')
                    .Append(Number(run.SizePt))
                    .Append(" Tf\n");
                activeFont = run.FontKey;
                activeSize = run.SizePt;
            }

            content
                .Append("1 0 0 1 ")
                .Append(Number(run.LeftPt))
                .Append(' ')
                .Append(Number(document.HeightPt - run.BaselineTopPt))
                .Append(" Tm\n")
                .Append(Literal(run.Text))
                .Append(" Tj\n");
        }

        content.Append("ET\n");
        return Ascii(content.ToString());
    }

    /// <summary>Wraps bytes as an uncompressed stream object.</summary>
    /// <param name="payload">The stream data.</param>
    /// <returns>The object body.</returns>
    private static byte[] Stream(byte[] payload)
    {
        using var body = new MemoryStream();
        body.Write(Ascii($"<< /Length {payload.Length.ToString(CultureInfo.InvariantCulture)} >>\nstream\n"));
        body.Write(payload);
        body.Write("\nendstream"u8);
        return body.ToArray();
    }

    /// <summary>The first character code <see cref="HelveticaWidths"/> covers.</summary>
    private const int FirstWidthCode = 32;

    /// <summary>The last character code <see cref="HelveticaWidths"/> covers.</summary>
    private const int LastWidthCode = 126;

    /// <summary>
    /// Helvetica's glyph advances for codes 32-126, in 1/1000 em, verbatim from the Adobe Core 14
    /// AFM. They are stated only so a font can carry a <c>/ToUnicode</c> CMap PdfPig will read (see
    /// <see cref="Write"/>); because they are the metrics the viewer would have used anyway, a page
    /// drawn with such a font is pixel-identical to the same page drawn without one.
    /// </summary>
    private static readonly int[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    /// <summary>Renders the font descriptor a metrics-bearing font needs.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The dictionary body.</returns>
    /// <exception cref="NotSupportedException">The base font is not the one the metrics describe.</exception>
    private static string FontDescriptor(MinimalPdfFont font)
    {
        if (!string.Equals(font.BaseFont, "Helvetica", StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"A /ToUnicode CMap needs stated metrics, and the only metrics here are Helvetica's; "
                    + $"'{font.BaseFont}' would be described by numbers that are not its own.");
        }

        // Flags 32 is nonsymbolic; the rest are Helvetica's own AFM values.
        return "<< /Type /FontDescriptor /FontName /Helvetica /Flags 32 "
            + "/FontBBox [-166 -225 1000 931] /ItalicAngle 0 /Ascent 718 /Descent -207 "
            + "/CapHeight 718 /StemV 88 >>";
    }

    /// <summary>Renders a font's <c>/ToUnicode</c> CMap.</summary>
    /// <param name="font">The font, whose entries must be non-empty.</param>
    /// <returns>The CMap program.</returns>
    private static string ToUnicodeCMap(MinimalPdfFont font)
    {
        var map = new StringBuilder();
        map.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        map.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
        map.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
        map.Append("1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
        map.Append(CultureInfo.InvariantCulture, $"{font.ToUnicode.Count} beginbfchar\n");
        foreach (MinimalPdfUnicodeEntry entry in font.ToUnicode)
        {
            map.Append(CultureInfo.InvariantCulture, $"<{WinAnsi(entry.Code):X2}> <{(int)entry.Unicode:X4}>\n");
        }

        map.Append("endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return map.ToString();
    }

    /// <summary>Formats a colour as three DeviceRGB operands.</summary>
    /// <param name="colour">The colour.</param>
    /// <returns>The operands, space-separated.</returns>
    private static string Colour(MinimalPdfColour colour) =>
        Number(colour.Red / 255.0) + " " + Number(colour.Green / 255.0) + " " + Number(colour.Blue / 255.0);

    /// <summary>
    /// Formats a number the way a content stream wants it: invariant, no exponent, six decimals at
    /// most and no trailing zeroes.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The operand.</returns>
    private static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>Renders a string as a PDF literal, escaping what §7.3.4.2 requires.</summary>
    /// <param name="text">The characters.</param>
    /// <returns>The literal, parentheses included.</returns>
    private static string Literal(string text)
    {
        var literal = new StringBuilder("(");
        foreach (char character in text)
        {
            byte code = WinAnsi(character);
            switch (code)
            {
                case (byte)'(':
                case (byte)')':
                case (byte)'\\':
                    literal.Append('\\').Append((char)code);
                    break;
                default:
                    // Anything outside printable ASCII goes out as an octal escape, so the file
                    // stays readable in a diff and no byte can be mistaken for a delimiter.
                    if (code is >= 0x20 and <= 0x7E)
                    {
                        literal.Append((char)code);
                    }
                    else
                    {
                        literal.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                    }

                    break;
            }
        }

        return literal.Append(')').ToString();
    }

    /// <summary>Maps a character to its WinAnsiEncoding code.</summary>
    /// <param name="character">The character.</param>
    /// <returns>The single-byte code.</returns>
    /// <exception cref="NotSupportedException">The character is outside the fixtures' repertoire.</exception>
    private static byte WinAnsi(char character) => character switch
    {
        >= ' ' and <= '~' => (byte)character,

        // U+00A0 is WinAnsi 0xA0, and it is the fixtures' only non-ASCII character: FS-13
        // §Fixtures' number-typo row writes its amounts with the no-break space that fr-FR uses as
        // a grouping separator.
        NoBreakSpace => 0xA0,

        _ => throw new NotSupportedException(
            $"U+{(int)character:X4} is outside WinAnsiEncoding's repertoire as this writer supports "
                + "it. The fixtures use printable ASCII and U+00A0; widening that is a change to "
                + "what FS-13 §Fixtures asks for, not a helper's job."),
    };

    /// <summary>Encodes a string that is already byte-safe.</summary>
    /// <param name="text">The text, which must be Latin-1 or narrower.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);
}
