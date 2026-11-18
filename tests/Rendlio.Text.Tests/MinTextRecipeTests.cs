using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/min-text</c>'s input and handoff, held to <see cref="MinTextRecipe"/>: the
/// committed <c>input.ir.json</c>, <c>font-0.handoff.json</c> and <c>font-0.subset.ttf</c> are what
/// the shipped FS-06 pipeline produces from the recipe today, and they say about each other what
/// FS-06 §11.6 says about a handoff.
/// </summary>
/// <remarks>
/// The PDF half of the fixture — the content stream, the CMap, the document — is
/// <c>tests/Rendlio.Render.Pdf.Tests/MinTextFixtureTests.cs</c>'s, over these committed files, and
/// the extraction that is the fixture's key assertion is <c>tests/Rendlio.Harness</c>'s. This class
/// is the producer's half. Regenerate all three files with <c>RENDLIO_WRITE_FIXTURES=1</c>; the PDF
/// assembly's outputs then have to be regenerated after, in that order, because they are derived
/// from these.
/// </remarks>
public sealed class MinTextRecipeTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    private static MinTextRecipe.Produced Produced => MinTextRecipe.Shared;

    [Fact]
    public void The_committed_input_and_handoff_are_what_the_recipe_produces_today()
    {
        if (Writing())
        {
            File.WriteAllBytes(Path(MinTextRecipe.InputFile), Produced.CanonicalIr);
            File.WriteAllBytes(Path(MinTextRecipe.HandoffFile), Encoding.ASCII.GetBytes(Produced.HandoffJson));
            File.WriteAllBytes(Path(MinTextRecipe.SubsetFile), Produced.Subset.SubsetBytes.ToArray());
        }

        File.ReadAllBytes(Path(MinTextRecipe.InputFile)).ShouldBe(Produced.CanonicalIr, "input.ir.json is not the recipe's canonical display list");
        File.ReadAllText(Path(MinTextRecipe.HandoffFile)).ShouldBe(Produced.HandoffJson, "font-0.handoff.json is not the recipe's handoff");
        File.ReadAllBytes(Path(MinTextRecipe.SubsetFile)).ShouldBe(Produced.Subset.SubsetBytes.ToArray(), "font-0.subset.ttf is not the recipe's subset");
    }

    [Fact]
    public void The_input_is_a_valid_canonical_display_list_over_one_Carlito_face()
    {
        IrValidationResult validation = IrValidator.Validate(Produced.Document);

        validation.IsValid.ShouldBeTrue(string.Join("\n", validation.Errors.Select(static error => error.ToString())));
        IrJson.WriteUtf8(Produced.Document).ShouldBe(Produced.CanonicalIr);

        IrFont face = Produced.Document.Fonts.ShouldHaveSingleItem();
        face.Family.ShouldBe(MinTextRecipe.Family);
        face.Id.ShouldBe(Produced.Subset.IrFontId);
        Produced.Document.Meta.Title.ShouldBe(MinTextRecipe.Title);
    }

    [Fact]
    public void The_recipes_offsets_are_the_only_difference_between_the_shaped_runs_and_the_input()
    {
        // Everything else — gids, advances, unicode, size, colour — is the shaper's, which is what
        // makes the PdfPig comparison downstream a statement about FS-06's cluster maps and not
        // about a table somebody typed.
        IrTextOp[] runs = [.. Produced.Document.Pages[0].Ops.OfType<IrTextOp>()];

        runs.Length.ShouldBe(MinTextRecipe.Runs.Count);
        for (int index = 0; index < runs.Length; index++)
        {
            IrTextOp shaped = Produced.ShapedRuns[index];
            IrTextOp committed = runs[index];
            MinTextRecipe.TextRecipe recipe = MinTextRecipe.Runs[index];

            committed.Unicode.ShouldBe(recipe.Text);
            shaped.Unicode.ShouldBe(recipe.Text);
            committed.SizePt.ShouldBe(recipe.SizePt);
            committed.Rgba.ShouldBe(recipe.Rgba);
            committed.XPt.ShouldBe(recipe.XPt);
            committed.YBaselinePt.ShouldBe(recipe.YBaselinePt);
            committed.Glyphs.Select(static glyph => glyph.Gid).ShouldBe(shaped.Glyphs.Select(static glyph => glyph.Gid));
            for (int k = 0; k < committed.Glyphs.Count; k++)
            {
                committed.Glyphs[k].AdvPt.ShouldBe(Math.Round(shaped.Glyphs[k].AdvPt, IrJson.CanonicalDecimalPlaces, MidpointRounding.ToEven));
                MinTextRecipe.GlyphOffset offset = recipe.Offsets.FirstOrDefault(candidate => candidate.Index == k);
                committed.Glyphs[k].DxPt.ShouldBe(offset.DxPt);
                committed.Glyphs[k].DyPt.ShouldBe(offset.DyPt);
            }
        }
    }

    [Fact]
    public void The_ligature_is_one_glyph_the_handoff_maps_to_the_two_letters_it_was_typed_as()
    {
        // FS-06 §11.6's lead-glyph rule: "Profit" is six characters and five glyphs, and the fourth
        // glyph — Carlito's fi — maps to "fi", the two-character cluster string a ToUnicode CMap
        // then carries as two UTF-16 code units.
        IrTextOp profit = Produced.Document.Pages[0].Ops.OfType<IrTextOp>().ElementAt(MinTextRecipe.LigatureRun);

        profit.Unicode.ShouldBe("Profit");
        profit.Glyphs.Count.ShouldBe(5);
        Produced.Subset.GidToUnicode[profit.Glyphs[3].Gid].ShouldBe("fi");
    }

    [Fact]
    public void The_handoff_is_total_for_advances_partial_for_unicode_and_ascending_throughout()
    {
        // FS-06 §11.6: the advance map is total over the retained set; the unicode map has an entry
        // for a cluster's lead glyph only, so gid 0 — retained by §11.1, drawn by nothing — has none.
        FontSubset subset = Produced.Subset;

        subset.UsedGids.ShouldBe(subset.UsedGids.Order().Distinct());
        subset.UsedGids[0].ShouldBe((ushort)0);
        subset.GidToAdvance.Keys.ShouldBe(subset.UsedGids);
        subset.GidToUnicode.Keys.ShouldBe(subset.GidToUnicode.Keys.Order());
        subset.GidToUnicode.Keys.ShouldAllBe(gid => subset.UsedGids.Contains(gid) && gid != 0);

        // And every glyph a run draws is retained.
        SortedSet<ushort> drawn = [.. Produced.Document.Pages[0].Ops.OfType<IrTextOp>().SelectMany(static run => run.Glyphs).Select(static glyph => glyph.Gid)];
        drawn.ShouldAllBe(gid => subset.UsedGids.Contains(gid));
        subset.UsedGids.Count.ShouldBe(drawn.Count + 1);
    }

    [Fact]
    public void The_handoff_file_describes_the_subset_file_and_parses_as_the_members_EmbedFont_takes()
    {
        // The two committed files are one handoff: the JSON names the bytes' file and their digest,
        // and every member reads back as the value the recipe handed over.
        byte[] subsetBytes = File.ReadAllBytes(Path(MinTextRecipe.SubsetFile));
        using var handoff = JsonDocument.Parse(File.ReadAllBytes(Path(MinTextRecipe.HandoffFile)));
        JsonElement root = handoff.RootElement;

        root.GetProperty("irFontId").GetInt32().ShouldBe(Produced.Subset.IrFontId);
        root.GetProperty("subsetFile").GetString().ShouldBe(MinTextRecipe.SubsetFile);
        root.GetProperty("subsetSha256").GetString().ShouldBe(Convert.ToHexString(SHA256.HashData(subsetBytes)).ToLowerInvariant());
        root.GetProperty("subsetTag").GetString().ShouldBe(Produced.Subset.SubsetTag);
        root.GetProperty("unitsPerEm").GetInt32().ShouldBe(Produced.Subset.UnitsPerEm);
        root.GetProperty("glyphCount").GetInt32().ShouldBe(Produced.Subset.GlyphCount);
        root.GetProperty("usedGids").EnumerateArray().Select(static gid => (ushort)gid.GetInt32()).ShouldBe(Produced.Subset.UsedGids);
        root.GetProperty("gidToAdvance").EnumerateObject()
            .Select(static entry => KeyValuePair.Create(ushort.Parse(entry.Name, CultureInfo.InvariantCulture), (ushort)entry.Value.GetInt32()))
            .ShouldBe(Produced.Subset.GidToAdvance);
        root.GetProperty("gidToUnicode").EnumerateObject()
            .Select(static entry => KeyValuePair.Create(ushort.Parse(entry.Name, CultureInfo.InvariantCulture), entry.Value.GetString() ?? string.Empty))
            .ShouldBe(Produced.Subset.GidToUnicode);
    }

    [Fact]
    public void The_committed_text_files_are_LF_and_BOM_free_and_the_handoff_is_ASCII()
    {
        foreach (string file in new[] { MinTextRecipe.InputFile, MinTextRecipe.HandoffFile })
        {
            byte[] bytes = File.ReadAllBytes(Path(file));

            (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBeFalse(file + " starts with a BOM");
            bytes.ShouldNotContain((byte)'\r', file + " carries a CR");
            bytes[^1].ShouldBe((byte)'\n', file + " lacks a final newline");
        }

        File.ReadAllBytes(Path(MinTextRecipe.HandoffFile)).ShouldAllBe(octet => octet < 0x80);
    }

    [Fact]
    public void The_README_states_the_tag_and_the_subsets_length_and_digest()
    {
        string readme = File.ReadAllText(TextRepoPaths.FixtureFile(MinTextRecipe.Fixture, "README.md"));

        readme.ShouldContain(Produced.Subset.SubsetTag + "+" + MinTextRecipe.Family);
        readme.ShouldContain(Produced.Subset.SubsetBytes.Length.ToString(CultureInfo.InvariantCulture));
        readme.ShouldContain(Convert.ToHexString(SHA256.HashData(Produced.Subset.SubsetBytes.Span)).ToLowerInvariant());
    }

    private static string Path(string file) => TextRepoPaths.FixtureFile(MinTextRecipe.Fixture, file);

    private static bool Writing() =>
        string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal);
}
