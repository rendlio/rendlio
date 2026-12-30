using System.Text.Json.Nodes;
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
        [0, 2, 5],
        new SortedDictionary<ushort, string> { [2] = "A", [5] = "l" },
        new SortedDictionary<ushort, ushort> { [0] = 600, [2] = 650, [5] = 240 },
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
    private static string[] Lines(IrTextOp run, PdfProfile profile, out int placeholders)
    {
        var writer = new PdfContentWriter(100.0, PdfExtGStateTable.Empty);
        var font = new PdfEmbeddedFont(
            Otf,
            Payload.SubsetBytes,
            Payload.SubsetTag,
            Payload.UsedGids,
            Payload.GidToUnicode,
            Payload.GidToAdvance,
            Payload.UnitsPerEm,
            Payload.GlyphCount,
            Payload.Synthetic,
            Payload.Descriptor);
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
