using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/min-text</c>: FS-07 §4's <c>TextRun</c> row and its font embedding, over a
/// real FS-06 §11 subset of the bundled Carlito, pinned as a readable content stream, a
/// <c>ToUnicode</c> program and a whole document.
/// </summary>
/// <remarks>
/// <para>
/// <b>Provenance, in two halves.</b> The fixture's <em>input</em> — <c>input.ir.json</c> and the
/// two handoff files — is produced and pinned by <c>tests/Rendlio.Text.Tests/MinTextRecipeTests.cs</c>,
/// FS-06's side of the seam. This class holds the <em>output</em> half: every <c>expected.*</c>
/// file is what the shipped emitter produces from those inputs today, twice, on any host and under
/// any culture. Regenerate the outputs with <c>RENDLIO_WRITE_FIXTURES=1</c> — after the inputs,
/// if those moved, because the outputs are derived from them — then re-read the README's tables
/// against the diff.
/// </para>
/// <para>
/// <b>The key assertion is in the harness.</b> FS-07's row says "PdfPig-extracted text equals
/// source string exactly", and PdfPig is a harness-only dependency (<c>spec/dependency-policy.json</c>),
/// so that comparison is <c>tests/Rendlio.Harness</c>'s <c>MinTextExtractionTests</c>, over the
/// same <c>expected.pdf</c> this class proves the emitter reproduces.
/// </para>
/// </remarks>
public sealed class MinTextFixtureTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    private static MinTextFixture.Built Built => MinTextFixture.Shared;

    [Fact]
    public void Playing_the_input_reproduces_the_golden_content_stream()
    {
        if (Writing())
        {
            File.WriteAllBytes(
                SpecFixtures.FixturePath(SpecFixtures.MinTextContentGolden),
                Encoding.UTF8.GetBytes(MinTextFixture.ContentStream(Built)));
            File.WriteAllBytes(
                SpecFixtures.FixturePath(SpecFixtures.MinTextToUnicodeGolden),
                Encoding.ASCII.GetBytes(MinTextFixture.EmbeddedFont(Built).ToUnicodeCMap()));

            byte[] pdf = MinTextFixture.Pdf(Built);
            File.WriteAllBytes(SpecFixtures.FixturePath(SpecFixtures.MinTextPdfGolden), pdf);
            File.WriteAllBytes(
                SpecFixtures.FixturePath(SpecFixtures.MinText + "/" + PdfEmission.DigestFileName),
                Encoding.ASCII.GetBytes(PdfEmission.Sha256(pdf) + "\n"));
        }

        string golden = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextContentGolden));

        Assert.Equal(golden, MinTextFixture.ContentStream(Built));
    }

    [Fact]
    public void The_ToUnicode_program_is_the_golden()
    {
        string golden = Encoding.ASCII.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextToUnicodeGolden));

        Assert.Equal(golden, MinTextFixture.EmbeddedFont(Built).ToUnicodeCMap());
    }

    [Fact]
    public void Playing_the_input_reproduces_the_committed_document_byte_for_byte()
    {
        // The whole-document pin FS-07 §8 asks for, taken against one committed constant on
        // Windows and, through tools/linux-gate, on Ubuntu. The digest file beside it is the same
        // pin in the form every other PDF fixture carries, and the two have to agree.
        byte[] committed = SpecFixtures.ReadAllBytes(SpecFixtures.MinTextPdfGolden);

        Assert.Equal(committed, MinTextFixture.Pdf(Built));
        Assert.Equal(PdfEmission.PinnedDigest(SpecFixtures.MinText), PdfEmission.Sha256(committed));
    }

    [Fact]
    public void Emitting_twice_gives_byte_identical_documents()
    {
        byte[] first = MinTextFixture.Pdf(Built);
        byte[] second = MinTextFixture.Pdf(Built);

        Assert.Equal(first, second);
        Assert.NotEmpty(first);
    }

    [Fact]
    public void Emitting_under_a_hostile_number_culture_reproduces_the_committed_document()
    {
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.MinTextPdfGolden);

        HostileCulture.Run(() => Assert.Equal(golden, MinTextFixture.Pdf(Built)));
    }

    [Fact]
    public void The_embedded_font_file_is_the_FS06_subset_verbatim_at_its_own_Length1()
    {
        // ADR-001 swap criterion 3, now on a shipped document rather than a probe: the FontFile2
        // stream inflates to exactly the bytes FS-06 handed over, and /Length1 is their length.
        var pdf = new PdfFile(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextPdfGolden));
        PdfObject descriptor = Assert.Single(pdf.Objects, static candidate => string.Equals(candidate.Type, "FontDescriptor", StringComparison.Ordinal));
        PdfObject fontProgram = PdfFontObjects.Referenced(pdf, descriptor, "/FontFile2");

        byte[] subset = Built.Payload.SubsetBytes.ToArray();
        Assert.Equal(subset, PdfFontObjects.Inflated(pdf, fontProgram));
        Assert.Equal(subset.Length, PdfFontObjects.Integer(fontProgram, "/Length1"));
    }

    [Fact]
    public void BaseFont_is_the_handoffs_tag_plus_Carlito_in_all_three_places()
    {
        var pdf = new PdfFile(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextPdfGolden));
        string name = Built.Payload.SubsetTag + "+" + MinTextFixture.Family;

        PdfObject type0 = PdfFontObjects.Type0(pdf);
        PdfObject cidFont = PdfFontObjects.Descendant(pdf, type0);
        PdfObject descriptor = PdfFontObjects.Referenced(pdf, cidFont, "/FontDescriptor");

        Assert.Equal(name, PdfFontObjects.NameValue(type0, "/BaseFont"));
        Assert.Equal(name, PdfFontObjects.NameValue(cidFont, "/BaseFont"));
        Assert.Equal(name, PdfFontObjects.NameValue(descriptor, "/FontName"));
        Assert.Matches("^[A-Z]{6}$", Built.Payload.SubsetTag);
    }

    [Fact]
    public void The_CIDSet_bits_are_the_retained_gids_and_the_CMap_is_the_handoffs_map()
    {
        var pdf = new PdfFile(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextPdfGolden));
        PdfEmbeddedFont font = MinTextFixture.EmbeddedFont(Built);

        PdfObject descriptor = Assert.Single(pdf.Objects, static candidate => string.Equals(candidate.Type, "FontDescriptor", StringComparison.Ordinal));
        Assert.Equal(font.CidSet(), PdfFontObjects.Inflated(pdf, PdfFontObjects.Referenced(pdf, descriptor, "/CIDSet")));

        PdfObject type0 = PdfFontObjects.Type0(pdf);
        Assert.Equal(font.ToUnicodeCMap(), Encoding.ASCII.GetString(PdfFontObjects.Inflated(pdf, PdfFontObjects.Referenced(pdf, type0, "/ToUnicode"))));

        // And the bits are set for exactly the gids the runs use plus gid 0 (FS-06 §11.1).
        SortedSet<ushort> used = [0, .. MinTextFixture.Runs(Built).SelectMany(static run => run.Glyphs).Select(static glyph => glyph.Gid)];
        Assert.Equal(used, Built.Payload.UsedGids);
    }

    [Fact]
    public void The_ligature_is_one_glyph_mapped_to_the_two_letters_it_was_typed_as()
    {
        // FS-06 §11.6's lead-glyph rule, seen from this side: "Profit" is six characters and five
        // glyphs, and the CMap maps the fourth glyph to "fi" — two UTF-16 code units in one bfchar
        // destination, the multi-character support FS-07 §4 names.
        IrTextOp profit = MinTextFixture.Runs(Built)[MinTextFixture.LigatureRun];

        Assert.Equal("Profit", profit.Unicode);
        Assert.Equal(5, profit.Glyphs.Count);

        ushort ligature = profit.Glyphs[3].Gid;
        Assert.Equal("fi", Built.Payload.GidToUnicode[ligature]);
        Assert.Contains(
            "<" + ligature.ToString("X4", CultureInfo.InvariantCulture) + "> <00660069>",
            MinTextFixture.EmbeddedFont(Built).ToUnicodeCMap(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Each_run_is_one_text_object_and_only_the_raised_glyph_starts_a_fresh_Tm()
    {
        // Three runs, three BT..ET blocks. The first two are one TJ array each; the third is a
        // TJ array for "H", a fresh Tm and a Tj for the raised "2", and a fresh Tm and a
        // one-glyph TJ array for "O" back on the baseline — FS-07 §4's rule in both directions.
        string[] lines = MinTextFixture.ContentStream(Built).TrimEnd('\n').Split('\n');

        Assert.Equal(3, lines.Count(static line => line == "BT"));
        Assert.Equal(3, lines.Count(static line => line == "ET"));
        Assert.Equal(5, lines.Count(static line => line.EndsWith(" Tm", StringComparison.Ordinal)));
        Assert.Equal(4, lines.Count(static line => line.EndsWith("] TJ", StringComparison.Ordinal)));
        Assert.Equal(1, lines.Count(static line => line.EndsWith("> Tj", StringComparison.Ordinal)));

        // The raised glyph's Tm is at its resolved origin: x + adv(H), y + 3.
        IrTextOp raised = MinTextFixture.Runs(Built)[MinTextFixture.RaisedRun];
        GlyphOrigin[] origins = GlyphPlacement.Resolve(raised);
        Assert.Contains(
            "1 0 0 -1 " + PdfOperands.Coordinate(origins[1].XPt) + " " + PdfOperands.Coordinate(origins[1].YPt) + " Tm",
            lines);
        Assert.Equal(raised.YBaselinePt + 3.0, origins[1].YPt);
    }

    [Fact]
    public void The_ASCII_run_carries_a_non_zero_TJ_adjustment()
    {
        // The TJ rule is not vacuous on this page: the shaper's advances for "Total 1,234.50" differ
        // from the font's own — Carlito kerns "To" and "ta" — by far more than the pen tolerance, so
        // numbers are written between the glyph strings. Measured, not assumed; the README says which.
        string[] lines = MinTextFixture.ContentStream(Built).TrimEnd('\n').Split('\n');
        string first = lines.First(static line => line.EndsWith("] TJ", StringComparison.Ordinal));

        Assert.Contains(' ', first[1..^4]);
    }

    [Fact]
    public void The_committed_goldens_are_LF_and_BOM_free()
    {
        foreach (string golden in new[]
        {
            SpecFixtures.MinTextContentGolden,
            SpecFixtures.MinTextToUnicodeGolden,
            SpecFixtures.MinText + "/" + PdfEmission.DigestFileName,
        })
        {
            byte[] bytes = SpecFixtures.ReadAllBytes(golden);

            Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, golden);
            Assert.DoesNotContain((byte)'\r', bytes);
            Assert.Equal((byte)'\n', bytes[^1]);
        }
    }

    [Fact]
    public void The_README_states_the_tag_the_subset_and_the_strings_this_fixture_carries()
    {
        string readme = SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.MinText + "/README.md");

        Assert.Contains(Built.Payload.SubsetTag + "+" + MinTextFixture.Family, readme, StringComparison.Ordinal);
        Assert.Contains(Built.Payload.SubsetBytes.Length.ToString(CultureInfo.InvariantCulture), readme, StringComparison.Ordinal);
        foreach (IrTextOp run in MinTextFixture.Runs(Built))
        {
            Assert.Contains("`" + run.Unicode + "`", readme, StringComparison.Ordinal);
        }

        Assert.Contains("OPEN-16", readme, StringComparison.Ordinal);
        Assert.Contains("OPEN-15", readme, StringComparison.Ordinal);
        Assert.Contains(MinTextFixture.HandoffFile, readme, StringComparison.Ordinal);
    }

    private static bool Writing() =>
        string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal);
}
