using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The content stream as ISO 32000-1 §7.8.2 reads it: a sequence of operands followed by the
/// operator that consumes them, over the operators FS-07 §4 maps its rows onto.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists next to the goldens rather than inside them.</b> A golden pins the emitter to
/// bytes a human once read, and nothing more — regenerate it from a broken emitter and it agrees
/// with the break. That is not hypothetical here: <c>PDF/dash-strokes</c> was first emitted with a
/// doubled space before every path-construction operator (<c>24 60  m</c>), which was caught by
/// deriving the golden from §4's table by hand and comparing. That derivation is provenance, and
/// provenance is not executable — this is, and it fails on a doubled space whichever file the
/// doubled space is in.
/// </para>
/// <para>
/// The checks are syntactic, so they hold no opinion about which operator a row should have
/// produced — <see cref="PdfContentWriterTests"/> and the two fixture classes own that. What they
/// add is the layer underneath: whatever the rows emit has to lex, has to give every operator the
/// operand count ISO 32000-1 fixes for it, and has to write every number in the one form §7.3.3
/// admits. A stream can be wrong against §4 and still valid here; it cannot be valid against §4 and
/// invalid here.
/// </para>
/// </remarks>
public sealed class ContentStreamSyntaxTests
{
    /// <summary>
    /// The operand count ISO 32000-1 fixes for each operator FS-07 §4's rows can currently emit.
    /// </summary>
    /// <remarks>
    /// A closed table on purpose: an operator that is not in it fails
    /// <see cref="Operators_are_all_ones_FS_07_4_maps_a_row_onto"/> rather than being skipped, so a
    /// row of §4 extends this deliberately instead of arriving unchecked. All nine rows are here
    /// now; <c>Do</c> was the last to land, with §6's image table.
    /// </remarks>
    private static readonly Dictionary<string, int> Arity = new(StringComparer.Ordinal)
    {
        ["cm"] = 6,  // §8.3.2 concatenate matrix — FS-07 §3's flip prefix
        ["q"] = 0,   // §8.4.2 save
        ["Q"] = 0,   // §8.4.2 restore
        ["re"] = 4,  // §8.5.2.1 rectangle
        ["W"] = 0,   // §8.5.4 clip, nonzero
        ["n"] = 0,   // §8.5.3.1 end path, no paint
        ["m"] = 2,   // §8.5.2.1 moveto
        ["l"] = 2,   // §8.5.2.1 lineto
        ["c"] = 6,   // §8.5.2.2 cubic, both control points
        ["h"] = 0,   // §8.5.2.1 closepath
        ["f"] = 0,   // §8.5.3.2 fill, nonzero
        ["f*"] = 0,  // §8.5.3.2 fill, even-odd
        ["S"] = 0,   // §8.5.3.1 stroke
        ["rg"] = 3,  // §8.6.8 non-stroking DeviceRGB
        ["RG"] = 3,  // §8.6.8 stroking DeviceRGB
        ["w"] = 1,   // §8.4.3.2 line width
        ["d"] = 2,   // §8.4.3.6 dash: array then phase
        ["J"] = 1,   // §8.4.3.3 line cap
        ["j"] = 1,   // §8.4.3.4 line join
        ["M"] = 1,   // §8.4.3.5 miter limit
        ["gs"] = 1,  // §8.4.4 graphics state from a named ExtGState — FS-07 §5's [gs] bracket
        ["BT"] = 0,  // §9.4.1 begin text object — FS-07 §4's TextRun row
        ["ET"] = 0,  // §9.4.1 end text object
        ["Tf"] = 2,  // §9.3 text font and size: the /F<id> resource name then the size
        ["Tm"] = 6,  // §9.4.2 text matrix — the run's pen origin, unflipped
        ["Tj"] = 1,  // §9.4.3 show a string
        ["TJ"] = 1,  // §9.4.3 show an array of strings and position adjustments
        ["Tr"] = 1,  // §9.3.6 text render mode: 3 for the glyph nobody sees, and back
        ["Tz"] = 1,  // §9.3.4 horizontal scaling: how wide that glyph is, and back
        ["Do"] = 1,  // §8.8 paint a named XObject — FS-07 §4's Image row, the /Im<id> resource
        ["BDC"] = 2, // §14.6 begin marked content with properties: a run that states its own text
        ["EMC"] = 0, // §14.6 end it
    };

    /// <summary>
    /// The one dictionary FS-07 §4 writes into a content stream: <c>BDC</c>'s property list with the
    /// text of a run (ISO 32000-1 §14.9.4), spelled without a space so that it is one token here.
    /// </summary>
    private static readonly Regex PdfActualText = new(@"^<</ActualText<FEFF([0-9A-F]{4})*>>>$", RegexOptions.CultureInvariant);

    /// <summary>
    /// ISO 32000-1 §7.3.3's numeric syntax, which is the whole of it: an optional sign, digits, and
    /// at most one <c>.</c>. No exponent — <c>1E-05</c> is a valid <see langword="double"/>
    /// round-trip and not a valid PDF number — and no <c>,</c>, which is what a culture leak writes.
    /// </summary>
    private static readonly Regex PdfNumber = new(@"^[+-]?(\d+\.?\d*|\.\d+)$", RegexOptions.CultureInvariant);

    /// <summary>
    /// ISO 32000-1 §7.3.5's name syntax: a solidus and then regular characters — none of §7.2.2's
    /// delimiters and no whitespace. The one operand FS-07 §4's rows write that is not a number:
    /// <c>gs</c> takes the <c>ExtGState</c>'s name, <c>/GS1</c>.
    /// </summary>
    private static readonly Regex PdfName = new(@"^/[^\s()<>\[\]{}/%]+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// ISO 32000-1 §7.3.4.3's hexadecimal string: angle brackets around hex digits. The operand
    /// FS-07 §4's TextRun row writes for a glyph code, on its own after <c>Tj</c> and inside the
    /// array before <c>TJ</c> — two-byte codes under <c>Identity-H</c>, so an even digit count.
    /// </summary>
    private static readonly Regex PdfHexString = new(@"^<[0-9A-Fa-f]*>$", RegexOptions.CultureInvariant);

    /// <summary>Every content stream this assembly can put in front of the checks, named.</summary>
    /// <returns>One case per stream: a name for the failure message, and the stream's text.</returns>
    public static TheoryData<string, string> Streams()
    {
        TheoryData<string, string> streams = [];

        foreach ((string name, string text) in AllStreams())
        {
            streams.Add(name, text);
        }

        return streams;
    }

    /// <summary>The theory's cases, as the sequence the coverage assertion also reads.</summary>
    /// <returns>One case per stream.</returns>
    private static IEnumerable<(string Name, string Text)> AllStreams()
    {
        // The three committed goldens. Checked as files rather than as emitter output, because the
        // failure this catches is a golden regenerated from a broken emitter — at which point the
        // emitter and the golden agree and only an outside rule can tell.
        yield return (SpecFixtures.ClipNestingGolden, GoldenText(SpecFixtures.ClipNestingGolden));
        yield return (SpecFixtures.DashStrokesGolden, GoldenText(SpecFixtures.DashStrokesGolden));
        yield return (SpecFixtures.AlphaExtGStateGolden, GoldenText(SpecFixtures.AlphaExtGStateGolden));

        // And the emitter directly, one case per FS-07 §4 row implemented so far, so the table above
        // is exercised by the type that has to satisfy it and not only by two files.
        foreach ((string name, PdfContentWriter stream) in Rows())
        {
            yield return (name, stream.ToStreamText());
        }

        // And every page of every PdfA2b document this emitter produces, which is FS-07 §7 row 10
        // — "content stream operator hygiene (no undefined operators, valid ordering)", whose
        // implementation column is "operators generated from the §4 table only". The three goldens
        // above are one page each and are written by hand from §4's table; these are what the
        // veraPDF gate validates, and they include the pages no golden covers (PDF/min-text's three
        // text runs, PDF/a2b-verapdf's fills). Discovered rather than listed, for the reason
        // Fs07DoubleRunGateTests gives.
        foreach ((string name, string text) in Fs07PdfA2bChecklistTests.PdfA2bPageStreams())
        {
            yield return (name, text);
        }
    }

    [Theory]
    [MemberData(nameof(Streams))]
    public void Every_line_lexes_into_operands_and_the_operator_that_consumes_them(string name, string text)
    {
        // The doubled-space defect, as a rule rather than as a golden: `24 60  m` splits to an empty
        // token between the operands and the operator. ISO 32000-1 §7.2.3 does treat a run of
        // whitespace as one separator, so a viewer would have drawn this correctly — which is why it
        // survived a green suite and had to be found by reading. It is still two spellings of one
        // stream, and FS-07 §8's byte-identical guarantee is over the bytes.

        // A blank line is the same defect one level up, and it has to be read off the raw text:
        // `Lines` splits with RemoveEmptyEntries, so no per-line assertion can ever see one.
        Assert.True(
            !text.Contains("\n\n", StringComparison.Ordinal),
            $"{name}: the stream carries an empty line");

        foreach (string line in Lines(text))
        {
            Assert.True(
                !line.Contains("  ", StringComparison.Ordinal),
                $"{name}: '{line}' separates two tokens with more than one space");

            Assert.True(line.Trim() == line, $"{name}: '{line}' has leading or trailing whitespace");

            // The total form of "one space between tokens": a line IS its tokens joined by exactly
            // one. This is the rule that catches the doubled space's mirror — a missing separator.
            // §7.2.3 makes `]` self-delimiting, so `[9 4.5]5.5 d` is three tokens to a viewer and
            // satisfies every other rule here (a valid §7.3.3 number, arity still two); it is not
            // the spelling §4 fixes, and only the round trip says so. The doubled space itself
            // round-trips through the empty token it produces, which is what the next rule holds.
            Assert.True(
                string.Join(' ', Tokenise(line)) == line,
                $"{name}: '{line}' is not its tokens separated by exactly one space");

            Assert.All(
                Tokenise(line),
                token => Assert.True(token.Length > 0, $"{name}: '{line}' lexes to an empty token"));
        }
    }

    [Theory]
    [MemberData(nameof(Streams))]
    public void Operators_are_all_ones_FS_07_4_maps_a_row_onto(string name, string text)
    {
        // Closed rather than open: an operator outside the table is a row that arrived without
        // extending it, and this is the assertion that makes extending it deliberate.
        List<string> unknown =
        [
            .. Tokens(text)
                .Where(token => !PdfNumber.IsMatch(token) && !PdfName.IsMatch(token) && !PdfActualText.IsMatch(token)
                    && !PdfHexString.IsMatch(token) && !token.StartsWith('['))
                .Where(token => !Arity.ContainsKey(token))
                .Distinct(StringComparer.Ordinal),
        ];

        Assert.True(
            unknown.Count == 0,
            $"{name}: {string.Join(", ", unknown)} — not an operator any FS-07 §4 row maps onto");
    }

    [Theory]
    [MemberData(nameof(Streams))]
    public void Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it(string name, string text)
    {
        // The layer a golden cannot state. A dropped operand still lexes and still looks like a
        // plausible stream — `1 2 3 4 5 c` is five numbers and a `c`, and a viewer rejects the page
        // rather than the segment, so the report names neither the op nor the row.
        int operands = 0;
        int checkedOperators = 0;

        foreach (string token in Tokens(text))
        {
            if (Arity.TryGetValue(token, out int expected))
            {
                Assert.True(
                    expected == operands,
                    $"{name}: '{token}' takes {expected} operand(s) and was handed {operands}");

                operands = 0;
                checkedOperators++;
                continue;
            }

            operands++;
        }

        // A stream ends on an operator, never mid-group: a trailing operand is an incomplete
        // sequence the viewer discards silently.
        Assert.True(operands == 0, $"{name}: {operands} operand(s) follow the last operator");
        Assert.True(checkedOperators > 0, $"{name}: no operator was reached, so nothing was checked");
    }

    [Theory]
    [MemberData(nameof(Streams))]
    public void Every_number_is_written_in_the_one_form_ISO_32000_1_7_3_3_admits(string name, string text)
    {
        // Two failures land here and neither is visible in a golden read by eye on this host: a
        // culture leak writing `4,25`, which lexes as two operands and shifts every operand after
        // it, and an exponent — `1E-05` is what "R" gives a small double and is not a PDF number.
        // A name operand is the one non-numeric operand §4's rows write (`/GS1 gs`) and is held to
        // §7.3.5 by the operator check instead; a hexadecimal string is the other, and it is filtered
        // AFTER the array split rather than before — the TextRun row's `TJ` array interleaves glyph
        // codes with adjustments, so `[<0024> 0.0046 <006F>]` carries both kinds and a filter applied
        // only to whole tokens would let the codes through as numbers.
        List<string> numbers =
        [
            .. Tokens(text)
                .Where(token => !Arity.ContainsKey(token) && !PdfName.IsMatch(token) && !PdfActualText.IsMatch(token))
                .SelectMany(token => token.StartsWith('[')
                    ? token.Trim('[', ']').Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    : [token])
                .Where(token => !PdfHexString.IsMatch(token)),
        ];

        Assert.All(
            numbers,
            number => Assert.True(
                PdfNumber.IsMatch(number),
                $"{name}: '{number}' is not a number ISO 32000-1 §7.3.3 admits"));

        Assert.True(numbers.Count > 0, $"{name}: no operand was reached, so nothing was checked");
    }

    [Theory]

    // The doubled space that actually happened, and the same stream with one space.
    [InlineData(nameof(Every_line_lexes_into_operands_and_the_operator_that_consumes_them), "24 60  m\n", "24 60 m\n")]

    // Its mirror: no separator at all between a dash array and the phase. This is the row that
    // holds the round trip — delete that assertion and the broken arm lexes and counts cleanly.
    [InlineData(nameof(Every_line_lexes_into_operands_and_the_operator_that_consumes_them), "[9 4.5]0 d\n", "[9 4.5] 0 d\n")]

    // A blank line, which `Lines` drops and so no per-line rule can reach.
    [InlineData(nameof(Every_line_lexes_into_operands_and_the_operator_that_consumes_them), "0 0 m\n\n", "0 0 m\n")]

    // `v` is PDF's other cubic — a real operator, and not one any FS-07 §4 row maps onto.
    [InlineData(nameof(Operators_are_all_ones_FS_07_4_maps_a_row_onto), "1 2 3 4 v\n", "1 2 3 4 5 6 c\n")]

    // A `c` one operand short, which is the shape a mis-mapped `C` segment would take.
    [InlineData(nameof(Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it), "1 2 3 4 5 c\n", "1 2 3 4 5 6 c\n")]

    // A trailing operand: the last group never reaches its operator.
    [InlineData(nameof(Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it), "0 0 m 5\n", "0 0 m\n")]

    // A culture leak, which lexes as two operands and shifts every operand after it.
    [InlineData(nameof(Every_number_is_written_in_the_one_form_ISO_32000_1_7_3_3_admits), "4,25 w\n", "4.25 w\n")]

    // An exponent: what "R" gives a small double, and not a PDF number.
    [InlineData(nameof(Every_number_is_written_in_the_one_form_ISO_32000_1_7_3_3_admits), "1E-05 w\n", "0.0001 w\n")]

    // And one inside a dash array, which is the operand form the other rows never produce.
    [InlineData(nameof(Every_number_is_written_in_the_one_form_ISO_32000_1_7_3_3_admits), "[9 4,5] 0 d\n", "[9 4.5] 0 d\n")]

    // FS-07 §5's operand without its solidus: not a name, not a number, not an operator — what the
    // `gs` line degrades to if the emitter ever drops the `/` from the ExtGState's name.
    [InlineData(nameof(Operators_are_all_ones_FS_07_4_maps_a_row_onto), "GS1 gs\n", "/GS1 gs\n")]

    // `gs` takes exactly one name; two is the shape a coalesced pair of states would take.
    [InlineData(nameof(Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it), "/GS1 /GS2 gs\n", "/GS1 gs\n")]
    public void Each_check_fails_on_a_stream_that_breaks_it_and_passes_on_the_one_that_does_not(
        string check,
        string broken,
        string fixedUp)
    {
        // Without this, a checker that tokenised everything into nothing would pass all four
        // theories over every stream and assert exactly nothing. Both arms are asserted and that is
        // the point: the broken one proves the rule fires, and the corrected one proves it fired on
        // the defect rather than on some incidental property of a hand-written stream.
        Action<string, string> rule = check switch
        {
            nameof(Every_line_lexes_into_operands_and_the_operator_that_consumes_them) =>
                Every_line_lexes_into_operands_and_the_operator_that_consumes_them,
            nameof(Operators_are_all_ones_FS_07_4_maps_a_row_onto) =>
                Operators_are_all_ones_FS_07_4_maps_a_row_onto,
            nameof(Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it) =>
                Every_operator_is_handed_the_operand_count_ISO_32000_1_fixes_for_it,
            _ => Every_number_is_written_in_the_one_form_ISO_32000_1_7_3_3_admits,
        };

        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => rule(check, broken));

        rule(check, fixedUp);
    }

    [Fact]
    public void The_cases_cover_every_operator_the_arity_table_names()
    {
        // The theories are only as broad as their data. Seven rows are implemented — Save, Restore,
        // ClipRect, FillRect, FillPath, StrokePath and Line — plus §5's `gs` on the four paint rows,
        // and the three goldens plus the per-row streams have to reach every operator the table
        // names, or the arity of the ones they miss is unasserted.
        string[] reached =
        [
            .. AllStreams()
                .SelectMany(stream => Tokens(stream.Text))
                .Where(Arity.ContainsKey)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        string[] named = [.. Arity.Keys.Order(StringComparer.Ordinal)];

        Assert.Equal(named, reached);
    }

    [Fact]
    public void An_array_operand_the_next_token_abuts_lexes_without_dropping_a_character()
    {
        // The four rules above are only as truthful as the tokens they are handed, so the lexer is
        // asserted on its own and not only through them. `]` closes the operand, which means the
        // scan resumes AT the next character and not after it: resuming after it dropped a
        // character, and `[9 4.5]5.5 d` came out carrying `.5` for its phase — still a valid
        // §7.3.3 number, still arity two, so all four rules read a stream the file does not hold.
        string[] abutted = [.. Tokenise("[9 4.5]5.5 d")];
        Assert.Equal(["[9 4.5]", "5.5", "d"], abutted);

        // And the separator is still consumed when there is one, which is the shape every real
        // stream takes: the array, one space, the phase.
        string[] separated = [.. Tokenise("[9 4.5] 0 d")];
        Assert.Equal(["[9 4.5]", "0", "d"], separated);
    }

    [Fact]
    public void A_line_and_a_strokePath_carrying_the_same_paint_write_the_same_paint_state()
    {
        // FS-07 §4's Line row is spelled "same paint state", and the whole of that claim is the four
        // groups above the path — colour, width, dash, cap/join/miter-limit. The row's own tests pin
        // its cap and join line; this pins the other three with it, so a Line that stopped writing a
        // dash, or wrote `rg` for `RG`, would fail here rather than only inside a golden.
        var line = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        line.Line(1.0, 2.0, 3.0, 4.0, 0x4472C4FFu, 2.5, [3.0, 1.5]);

        var strokePath = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        strokePath.StrokePath(
            [new IrPathSeg('M', [1.0, 2.0]), new IrPathSeg('L', [3.0, 4.0])],
            0x4472C4FFu,
            2.5,
            [3.0, 1.5],
            EmitterStrokeState.LineOpCap,
            EmitterStrokeState.LineOpJoin);

        // Lines 1..4 of each: everything between the flip prefix and the path construction.
        Assert.Equal(Lines(strokePath.ToStreamText())[1..5], Lines(line.ToStreamText())[1..5]);
        Assert.Equal(
            ["0.2667 0.4471 0.7686 RG", "2.5 w", "[3 1.5] 0 d", "0 J 0 j 10 M"],
            Lines(line.ToStreamText())[1..5]);
    }

    /// <summary>One stream per FS-07 §4 row <see cref="PdfContentWriter"/> implements.</summary>
    /// <returns>The row's name and a stream carrying only it.</returns>
    private static IEnumerable<(string Name, PdfContentWriter Stream)> Rows()
    {
        IrPathSeg[] path =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('L', [10.0, 0.0]),
            new IrPathSeg('C', [1.5, 2.25, 3.0, 4.0, 5.0, 6.0]),
            new IrPathSeg('Z', []),
        ];

        var saveRestore = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        saveRestore.Save();
        saveRestore.ClipRect(new IrRect(1.0, 2.0, 3.0, 4.0));
        saveRestore.Restore();
        yield return ("Save/ClipRect/Restore", saveRestore);

        var fillRect = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        fillRect.FillRect(new IrRect(1.0, 2.0, 3.0, 4.0), 0x4472C4FFu);
        yield return ("FillRect", fillRect);

        var fillPath = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        fillPath.FillPath(path, 0x4472C4FFu, IrFillRule.Nonzero);
        fillPath.FillPath(path, 0x4472C4FFu, IrFillRule.Evenodd);
        yield return ("FillPath", fillPath);

        var strokePath = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        strokePath.StrokePath(path, 0x4472C4FFu, 2.5, [3.0, 1.5], IrLineCap.Square, IrLineJoin.Bevel);
        strokePath.StrokePath(path, 0x4472C4FFu, 1.0, null, IrLineCap.Round, IrLineJoin.Round);
        yield return ("StrokePath", strokePath);

        var line = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        line.Line(1.0, 2.0, 3.0, 4.0, 0x4472C4FFu, 0.5, [2.0]);
        yield return ("Line", line);

        // And each paint row once more, translucent, so the `gs` operand FS-07 §5 puts in front of
        // every one of them is lexed and counted on the type that writes it and not only in the
        // committed golden. One table, one alpha: the name is /GS1 whichever row names it.
        PdfExtGStateTable table = TableWith(0x80);

        var translucentFillRect = new PdfContentWriter(10.0, table);
        translucentFillRect.FillRect(new IrRect(1.0, 2.0, 3.0, 4.0), 0x4472C480u);
        yield return ("FillRect, translucent", translucentFillRect);

        var translucentFillPath = new PdfContentWriter(10.0, table);
        translucentFillPath.FillPath(path, 0x4472C480u, IrFillRule.Evenodd);
        yield return ("FillPath, translucent", translucentFillPath);

        var translucentStrokePath = new PdfContentWriter(10.0, table);
        translucentStrokePath.StrokePath(path, 0x4472C480u, 2.5, [3.0, 1.5], IrLineCap.Round, IrLineJoin.Round);
        yield return ("StrokePath, translucent", translucentStrokePath);

        var translucentLine = new PdfContentWriter(10.0, table);
        translucentLine.Line(1.0, 2.0, 3.0, 4.0, 0x4472C480u, 0.5, null);
        yield return ("Line, translucent", translucentLine);
    }

    /// <summary>
    /// A document's <c>ExtGState</c> table holding one state, built the only way a table comes into
    /// existence — <see cref="PdfExtGStateTable.Collect"/> over a document that paints the alpha.
    /// </summary>
    /// <param name="alpha">The one alpha, below 255.</param>
    /// <returns>The table; its one state is <c>/GS1</c>.</returns>
    private static PdfExtGStateTable TableWith(byte alpha) => PdfExtGStateTable.Collect(
        new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(10.0, 10.0, [new IrFillRectOp(new IrRect(1.0, 2.0, 3.0, 4.0), 0xFFFFFF00u | alpha)])]));

    /// <summary>One committed golden's text.</summary>
    /// <param name="relativePath">Its path under <c>spec/fixtures</c>.</param>
    /// <returns>The decoded text.</returns>
    private static string GoldenText(string relativePath) =>
        System.Text.Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(relativePath));

    /// <summary>A stream's lines, without the trailing empty one the final LF produces.</summary>
    /// <param name="text">The stream.</param>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Every token of a stream, in order, across all its lines.</summary>
    /// <param name="text">The stream.</param>
    /// <returns>The tokens.</returns>
    private static IEnumerable<string> Tokens(string text) => Lines(text).SelectMany(Tokenise);

    /// <summary>
    /// One line's tokens, with a <c>[…]</c> array held together as one — it is a single operand
    /// however many numbers it carries, and splitting it on spaces would make <c>[9 12] 0 d</c> look
    /// like a <c>d</c> with four.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The tokens, in order.</returns>
    private static IEnumerable<string> Tokenise(string line)
    {
        int at = 0;

        while (at < line.Length)
        {
            int end;

            if (line[at] == '[')
            {
                end = line.IndexOf(']', at);

                // An unclosed array is a malformed operand rather than a token; report it as one
                // token to the end of the line so the arity check fails on it.
                end = end < 0 ? line.Length : end + 1;
            }
            else
            {
                end = line.IndexOf(' ', at);
                end = end < 0 ? line.Length : end;
            }

            yield return line[at..end];

            // Consume the separator when there is one. When there is not — a `]` the next token
            // abuts — the operand still ended, so the scan resumes AT that character rather than
            // after it; `end + 1` on this branch dropped it. Holding the separator to exactly one
            // space is the rules' job, not this loop's.
            at = end < line.Length && line[end] == ' ' ? end + 1 : end;
        }
    }
}
