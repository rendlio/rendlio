using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Ir.Tests;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// What a reader can do with the text of a page beyond looking at it: an <c>.otf</c> font stands in the
/// file as what it is, and every run can be copied as the text it was, a missing glyph included
/// (FS-07 §4 and §7 row 5).
/// </summary>
public sealed class PdfFontCompletenessTests
{
    private const uint Black = 0x000000FFu;

    private const double SizePt = 10.0;

    private static readonly IrFont Otf = new(0, CffFace.Family, 400, false, new string('c', 64));

    private static readonly PdfFontPayload Payload = new(
        CffFace.Font(),
        "ABCDEF",
        [0, 1, 2, 3, 5],
        new SortedDictionary<ushort, string> { [1] = " ", [2] = "A", [3] = " ", [5] = "l" },
        new SortedDictionary<ushort, ushort> { [0] = 600, [1] = 250, [2] = 650, [3] = 700, [5] = 240 },
        CffFace.UnitsPerEm,
        (ushort)CffFace.Advances.Length,
        SyntheticStyle.None,
        SyntheticFont.Facts with { IsCff = true });

    [Fact]
    public void An_otf_font_is_embedded_as_an_OpenType_program_of_a_CIDFontType0()
    {
        // ISO 32000-1 table 126: FontFile2 is a TrueType program. One with a CFF table is FontFile3 with
        // the subtype OpenType, its CIDFont is of type 0, and CIDToGIDMap belongs to type 2 alone. A
        // CIDSet would list CIDs, and this program's glyphs have names (FS-07 §7 row 6).
        var file = new PdfFile(Emit(PdfProfile.PdfA2b, Text("Al", 2, 5)));
        PdfObject cidFont = PdfFontObjects.Descendant(file, PdfFontObjects.Type0(file));
        PdfObject descriptor = PdfFontObjects.Referenced(file, cidFont, "/FontDescriptor");
        PdfObject program = PdfFontObjects.Referenced(file, descriptor, "/FontFile3");

        Assert.Equal("CIDFontType0", cidFont.Name("/Subtype"));
        Assert.DoesNotContain("/CIDToGIDMap", cidFont.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("/FontFile2", descriptor.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("/CIDSet", descriptor.Body, StringComparison.Ordinal);
        Assert.Equal("OpenType", program.Name("/Subtype"));
        Assert.DoesNotContain("/Length1", program.Body, StringComparison.Ordinal);
        Assert.Equal(CffFace.Font(), PdfFontObjects.Inflated(file, program));
    }

    [Fact]
    public void A_face_without_capitals_states_no_cap_height()
    {
        var file = new PdfFile(Emit(PdfProfile.Pdf17, Text("Al", 2, 5), Payload with { Descriptor = Payload.Descriptor with { CapHeight = null } }));
        PdfObject cidFont = PdfFontObjects.Descendant(file, PdfFontObjects.Type0(file));

        Assert.DoesNotContain("/CapHeight", PdfFontObjects.Referenced(file, cidFont, "/FontDescriptor").Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_glyph_of_an_otf_font_is_drawn_from_its_charstring_and_says_what_it_stands_for()
    {
        // PDF/A-2b forbids a reference to glyph 0. Its outline is drawn instead, 6.5 pt along; the
        // letters around it keep their places. A reader hangs the text of the box on a shown glyph, so
        // there is one nobody sees: the H, 7 pt wide, drawn as wide as the box, 6 pt. No text has an H; it
        // reads as a space for a reader that does not know /ActualText.
        string[] lines = Lines(Text("A⌘l", 2, 0, 5), PdfProfile.PdfA2b, out int placeholders);

        Assert.Equal(1, placeholders);
        Assert.Equal(
            [
                "BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 10 20 Tm", "[<0002>] TJ", "ET",
                "/Span <</ActualText<FEFF2318>>> BDC",
            ],
            lines[..7]);
        Assert.Contains("17 20 m", lines);
        Assert.Contains("22 20 l", lines);
        Assert.Contains("f", lines);
        Assert.Equal(
            [
                "BT", "/F0 10 Tf", "3 Tr", "85.7143 Tz", "1 0 0 -1 16.5 20 Tm", "<0003> Tj", "100 Tz", "0 Tr", "ET", "EMC",
                "BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 22.5 20 Tm", "[<0005>] TJ", "ET",
            ],
            lines[^16..]);
    }

    [Fact]
    public void A_missing_glyph_shown_by_its_code_says_what_it_stands_for_too()
    {
        // PDF 1.7 shows glyph 0, which has no ToUnicode entry when it stands for several characters. It has
        // ink, so nothing has to be added.
        string[] lines = Lines(Text("A⌘l", 2, 0, 5), PdfProfile.Pdf17, out int placeholders);

        Assert.Equal(0, placeholders);
        int stated = Array.IndexOf(lines, "/Span <</ActualText<FEFF2318>>> BDC");
        Assert.Equal(["BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 16.5 20 Tm", "[<0000>] TJ", "ET", "EMC"], lines[(stated + 1)..(stated + 8)]);
        Assert.DoesNotContain("3 Tr", lines);
        Assert.Equal(["0002", "0000", "0005"], PdfStreams.GlyphCodes(string.Join('\n', lines)));
    }

    [Theory]
    [InlineData("⌘⌘ ⌘", new ushort[] { 0, 0, 1, 0 }, "⌘⌘|⌘")]
    [InlineData("⌘😀l", new ushort[] { 0, 0, 5 }, "⌘😀")]
    [InlineData("A l", new ushort[] { 2, 1, 5 }, " l")]
    [InlineData("Al ", new ushort[] { 2, 5, 1 }, "l ")]
    [InlineData("A⌘Il", new ushort[] { 2, 0, 5, 5 }, "⌘I")]
    [InlineData("A⌘⌘l", new ushort[] { 2, 0, 5 }, "⌘⌘")]
    [InlineData("lA", new ushort[] { 2, 5 }, "lA")]
    [InlineData("A l", new ushort[] { 2, 1, 5 }, "")]
    public void Only_what_the_codes_do_not_spell_is_stated_and_something_with_ink_is_shown_for_it(
        string unicode, ushort[] gids, string stated)
    {
        // Glyph 1 is the space, which has no ink. A no-break space that shares it, two characters in one
        // box, a letter in another's shape, text in another order.
        foreach (PdfProfile profile in new[] { PdfProfile.Pdf17, PdfProfile.PdfA2b })
        {
            string stream = string.Join('\n', Lines(Text(unicode, gids), profile, out _));
            string[] spans = [.. Regex.Matches(stream, "/Span <</ActualText<FEFF([0-9A-F]*)>>> BDC\n(.*?)\nEMC", RegexOptions.Singleline)
                .Select(static match => match.Groups[2].Value)];

            Assert.Equal(stated, string.Join('|', Regex.Matches(stream, "FEFF([0-9A-F]*)")
                .Select(static match => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups[1].Value)))));
            foreach (string span in spans)
            {
                Assert.Contains(PdfStreams.GlyphCodes(span), code => code is "0000" or "0002" or "0003" or "0005");
                Assert.Equal(span.Contains("3 Tr", StringComparison.Ordinal), PdfStreams.GlyphCodes(span).Contains("0003"));
            }

            Assert.Equal(profile == PdfProfile.Pdf17 ? gids.Length : gids.Count(static gid => gid != 0) + spans.Count(static span => span.Contains("3 Tr", StringComparison.Ordinal)),
                PdfStreams.GlyphCodes(stream).Count);
        }
    }

    [Theory]
    [InlineData("Al", false)]
    [InlineData("A", true)]
    [InlineData("AI", true)]
    [InlineData("(A\\l)", true)]
    public void A_run_states_its_text_only_when_its_codes_would_be_copied_as_something_else(string unicode, bool states)
    {
        // "AI": a capital I drawn with the glyph of a small l, as two spellings of one ligature are.
        string[] lines = Lines(Text(unicode, 2, 5), PdfProfile.Pdf17, out _);

        Assert.Equal(states, lines.Any(static line => line.StartsWith("/Span", StringComparison.Ordinal)));
        Assert.Equal(states, lines[^1] == "EMC");
    }

    [Fact]
    public void A_font_without_a_glyph_that_reads_as_a_space_shows_no_letter_in_its_place()
    {
        // The A has ink and is shown, and stands for an A. Shown a second time to nobody it would be copied
        // by every reader that does not know /ActualText: "02500" where the page says a yen sign and 2500.
        PdfFontPayload letters = Payload with
        {
            UsedGids = [0, 2, 5],
            GidToUnicode = new SortedDictionary<ushort, string> { [2] = "A", [5] = "l" },
            GidToAdvance = new SortedDictionary<ushort, ushort> { [0] = 600, [2] = 650, [5] = 240 },
        };

        string[] lines = Lines(Text("A⌘l", 2, 0, 5), PdfProfile.PdfA2b, out _, letters);

        Assert.Contains("/Span <</ActualText<FEFF2318>>> BDC", lines);
        Assert.Equal(["0002", "0005"], PdfStreams.GlyphCodes(string.Join('\n', lines)));
    }

    [Fact]
    public void The_count_of_placeholders_is_refused_when_negative_and_silent_when_zero()
    {
        var report = new ReportBuilder(PdfWarnings.Messages);

        Assert.Equal(
            "placeholders",
            Assert.Throws<ArgumentOutOfRangeException>(() => PdfNotdefPlaceholders.Record(-1, report)).ParamName);
        Assert.Equal(
            "report",
            Assert.Throws<ArgumentNullException>(() => PdfNotdefPlaceholders.Record(1, null!)).ParamName);

        PdfNotdefPlaceholders.Record(0, report);
        CompatibilityReport built = report.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero));
        Assert.Empty(built.Warnings);
        Assert.Empty(built.Features);
    }

    /// <summary>A run at (10, 20) over glyphs of the face, each at its own advance.</summary>
    private static IrTextOp Text(string unicode, params ushort[] gids) => new(
        0,
        SizePt,
        Black,
        10.0,
        20.0,
        IrTextDirection.Ltr,
        unicode,
        [.. gids.Select(static gid => new IrGlyph(gid, CffFace.Advances[gid] * SizePt / CffFace.UnitsPerEm, 0.0, 0.0))]);

    /// <summary>The operators one run writes, without the page's flip.</summary>
    private static string[] Lines(IrTextOp run, PdfProfile profile, out int placeholders, PdfFontPayload? other = null)
    {
        PdfFontPayload payload = other ?? Payload;
        var writer = new PdfContentWriter(100.0, PdfExtGStateTable.Empty);
        var font = new PdfEmbeddedFont(
            Otf,
            payload.SubsetBytes,
            payload.SubsetTag,
            payload.UsedGids,
            payload.GidToUnicode,
            payload.GidToAdvance,
            payload.UnitsPerEm,
            payload.GlyphCount,
            payload.Synthetic,
            payload.Descriptor);
        writer.TextRun(run, font, profile);
        placeholders = writer.NotdefPlaceholders;
        return writer.ToStreamText().TrimEnd('\n').Split('\n')[1..];
    }

    private static byte[] Emit(PdfProfile profile, IrTextOp run, PdfFontPayload? payload = null)
    {
        var document = new DocumentIr(
            "1.0",
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, "Fonts"),
            [Otf],
            [],
            [new IrPage(216.0, 144.0, [run])]);
        using var emitter = new PdfSharpEmitter(document);
        return IrPlayback.Play(
            document,
            emitter,
            PdfEmission.DeterministicMeta(document),
            profile,
            new Dictionary<int, PdfFontPayload> { [0] = payload ?? Payload });
    }
}
