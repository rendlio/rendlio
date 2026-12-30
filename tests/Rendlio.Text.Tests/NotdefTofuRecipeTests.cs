using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/a2b-notdef-tofu</c>'s input and handoff, held to
/// <see cref="NotdefTofuRecipe"/> — and the FS-06 half of FS-07 §7 row 5's claim: the missing
/// character really is uncovered, the placeholder really is gid 0 of the last-resort face, and the
/// subset's gid-0 outline really is the source face's.
/// </summary>
/// <remarks>
/// The PDF half — no <c>Tj</c> to gid 0, W7002, and the drawn path — is
/// <c>tests/Rendlio.Render.Pdf.Tests/NotdefTofuFixtureTests.cs</c>'s, over these committed files.
/// Regenerate all three with <c>RENDLIO_WRITE_FIXTURES=1</c>; the PDF assembly's outputs are
/// derived from them and have to be regenerated after, in that order.
/// </remarks>
public sealed class NotdefTofuRecipeTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    private static NotdefTofuRecipe.Produced Produced => NotdefTofuRecipe.Shared;

    [Fact]
    public void The_committed_input_and_handoff_are_what_the_recipe_produces_today()
    {
        if (Writing())
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path(NotdefTofuRecipe.InputFile))!);
            File.WriteAllBytes(Path(NotdefTofuRecipe.InputFile), Produced.CanonicalIr);
            File.WriteAllBytes(Path(NotdefTofuRecipe.HandoffFile), Encoding.ASCII.GetBytes(Produced.HandoffJson));
            File.WriteAllBytes(Path(NotdefTofuRecipe.SubsetFile), Produced.Subset.SubsetBytes.ToArray());
        }

        File.ReadAllBytes(Path(NotdefTofuRecipe.InputFile)).ShouldBe(Produced.CanonicalIr, "input.ir.json is not the recipe's canonical display list");
        File.ReadAllText(Path(NotdefTofuRecipe.HandoffFile)).ShouldBe(Produced.HandoffJson, "font-0.handoff.json is not the recipe's handoff");
        File.ReadAllBytes(Path(NotdefTofuRecipe.SubsetFile)).ShouldBe(Produced.Subset.SubsetBytes.ToArray(), "font-0.subset.ttf is not the recipe's subset");
    }

    [Fact]
    public void The_input_is_a_valid_canonical_display_list_over_one_Carlito_face()
    {
        IrValidationResult validation = IrValidator.Validate(Produced.Document);

        validation.IsValid.ShouldBeTrue(string.Join("\n", validation.Errors.Select(static error => error.ToString())));
        IrJson.WriteUtf8(Produced.Document).ShouldBe(Produced.CanonicalIr);

        IrFont face = Produced.Document.Fonts.ShouldHaveSingleItem();
        face.Family.ShouldBe(NotdefTofuRecipe.Family);
        face.Id.ShouldBe(Produced.Subset.IrFontId);
        Produced.Document.Meta.Title.ShouldBe(NotdefTofuRecipe.Title);
    }

    [Fact]
    public void The_missing_character_is_uncovered_by_the_whole_FS06_64_chain()
    {
        // The premise the whole fixture rests on, asserted rather than assumed: with no --fonts-dir
        // the chain ends at the last-resort face, and U+2318 reaches it uncovered. If a later
        // bundled face ever carries the character this reddens here — in the producer — instead of
        // turning the PDF assertions quietly vacuous.
        NotdefTofuRecipe.Missing.ShouldBe("⌘");

        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(new FontResolverOptions(), report);
        using var shaper = new TextShaper(resolver, report);

        ShapedLine line = shaper.Shape(
            [new StyledRun(NotdefTofuRecipe.Missing, new FontKey(NotdefTofuRecipe.Family, Bold: false, Italic: false), 12.0, 0x000000FFu)],
            NotdefTofuRecipe.Location);

        line.Ops.ShouldHaveSingleItem().Glyphs.ShouldHaveSingleItem().Gid.ShouldBe((ushort)0);
    }

    [Fact]
    public void Every_run_is_one_run_and_the_first_carries_its_placeholder_in_the_middle()
    {
        // FS-07 §7 row 5's own case. U+2318's Script is Common, so FS-06 §6.2's itemizer keeps it
        // inside the Latin run instead of cutting one at it — which is exactly why this character
        // and not a Han one. Read off the committed display list, so it is the fixture's property
        // and not the shaper's in isolation.
        IrTextOp[] runs = [.. Produced.Document.Pages[0].Ops.OfType<IrTextOp>()];

        runs.Length.ShouldBe(NotdefTofuRecipe.Runs.Count);

        IrTextOp middle = runs[NotdefTofuRecipe.MiddleRun];
        middle.Glyphs.Count.ShouldBe(5);
        middle.Glyphs[2].Gid.ShouldBe((ushort)0);
        middle.Glyphs.Where(static glyph => glyph.Gid == 0).Count().ShouldBe(1);
        middle.Glyphs[0].Gid.ShouldNotBe((ushort)0);
        middle.Glyphs[4].Gid.ShouldNotBe((ushort)0);

        runs[NotdefTofuRecipe.LonePlaceholderRun].Glyphs.ShouldHaveSingleItem().Gid.ShouldBe((ushort)0);
    }

    [Fact]
    public void The_page_draws_exactly_the_placeholders_the_recipe_publishes()
    {
        // The count W7002 carries, established here — on the producer's side, where the number is a
        // property of the shaping — so that the PDF assembly asserts the emitter reported *this*
        // number rather than agreeing with itself.
        Produced.Document.Pages[0].Ops
            .OfType<IrTextOp>()
            .SelectMany(static run => run.Glyphs)
            .Count(static glyph => glyph.Gid == 0)
            .ShouldBe(NotdefTofuRecipe.MissingGlyphs);
    }

    [Fact]
    public void The_recipe_writes_no_offsets_so_every_glyph_sits_where_the_shaper_put_it()
    {
        IrTextOp[] runs = [.. Produced.Document.Pages[0].Ops.OfType<IrTextOp>()];

        for (int index = 0; index < runs.Length; index++)
        {
            IrTextOp shaped = Produced.ShapedRuns[index];
            IrTextOp committed = runs[index];
            NotdefTofuRecipe.TextRecipe recipe = NotdefTofuRecipe.Runs[index];

            committed.Unicode.ShouldBe(recipe.Text);
            committed.SizePt.ShouldBe(recipe.SizePt);
            committed.Rgba.ShouldBe(recipe.Rgba);
            committed.XPt.ShouldBe(recipe.XPt);
            committed.YBaselinePt.ShouldBe(recipe.YBaselinePt);
            committed.Glyphs.Select(static glyph => glyph.Gid).ShouldBe(shaped.Glyphs.Select(static glyph => glyph.Gid));
            committed.Glyphs.ShouldAllBe(glyph => glyph.DxPt == 0.0 && glyph.DyPt == 0.0);
        }
    }

    [Fact]
    public void The_subsets_gid_0_outline_is_the_source_faces_gid_0_outline()
    {
        // The last link in FS-07 §7 row 5's chain, and the one neither back-end can make on its own.
        // The PDF emitter reads gid 0 out of the SUBSET (all EmbedFont hands it) and the raster path
        // reads it out of the WHOLE FACE (all FS-07 §11's lookup hands it), so "identical geometry"
        // needs the two records to be one record. FS-06 §11.2 says they are — a retained glyf record
        // keeps its contours and drops only its hinting program — and this measures it, on the one
        // glyph row 5 draws, through the one reader both fronts decode with.
        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(new FontResolverOptions(), report);
        ResolvedFont face = resolver.Resolve(
            new FontKey(NotdefTofuRecipe.Family, Bold: false, Italic: false),
            NotdefTofuRecipe.Location);

        SfntGlyphOutlines.TryRead(face.FontBytes, "source face", out SfntGlyphOutlines? source).ShouldBeTrue();
        SfntGlyphOutlines.TryRead(Produced.Subset.SubsetBytes, "subset", out SfntGlyphOutlines? subset).ShouldBeTrue();

        source!.UnitsPerEm.ShouldBe(subset!.UnitsPerEm);

        foreach (double sizePt in NotdefTofuRecipe.Runs.Select(static run => run.SizePt).Distinct())
        {
            IReadOnlyList<IrPathSeg> fromFace = source.Outline(0, sizePt).ShouldNotBeNull();
            IReadOnlyList<IrPathSeg> fromSubset = subset.Outline(0, sizePt).ShouldNotBeNull();

            fromSubset.Count.ShouldBe(fromFace.Count);
            for (int index = 0; index < fromFace.Count; index++)
            {
                fromSubset[index].Cmd.ShouldBe(fromFace[index].Cmd);
                fromSubset[index].Args.ShouldBe(fromFace[index].Args);
            }
        }
    }

    [Fact]
    public void The_handoff_is_total_for_advances_partial_for_unicode_and_ascending_throughout()
    {
        FontSubset subset = Produced.Subset;

        subset.UsedGids.ShouldBe(subset.UsedGids.Order().Distinct());
        subset.UsedGids[0].ShouldBe((ushort)0);
        subset.GidToAdvance.Keys.ShouldBe(subset.UsedGids);
        subset.GidToUnicode.Keys.ShouldBe(subset.GidToUnicode.Keys.Order());
        subset.GidToUnicode.Keys.ShouldAllBe(gid => subset.UsedGids.Contains(gid));

        // Unlike PDF/min-text, gid 0 is here because a run DRAWS it and not only because FS-06
        // §11.1 always retains it — the two reasons coincide, and the set is the same either way.
        SortedSet<ushort> drawn = [.. Produced.Document.Pages[0].Ops.OfType<IrTextOp>().SelectMany(static run => run.Glyphs).Select(static glyph => glyph.Gid)];
        drawn.ShouldContain((ushort)0);
        drawn.ShouldAllBe(gid => subset.UsedGids.Contains(gid));

        // One glyph more than was drawn: the silent one of §11.1, which FS-07 §4 hangs the text of a box
        // on, and which reads as a space.
        ushort silent = subset.UsedGids.Except(drawn).ShouldHaveSingleItem();
        subset.GidToUnicode[silent].ShouldBe(" ");

        // And the consequence PDF/min-text cannot show: gid 0 has a `gidToUnicode` entry here.
        // FS-06 §11.6's map is per CLUSTER lead glyph, and a missing character's cluster leads with
        // gid 0 — so the placeholder maps back to the character it stands in for, while it stands for one
        // alone. Under Pdf17 that makes the tofu extractable as U+2318; under PdfA2b nothing shows gid 0
        // (FS-07 §7 row 5), and the box states its text itself.
        subset.GidToUnicode[0].ShouldBe(NotdefTofuRecipe.Missing);
    }

    [Fact]
    public void The_handoff_file_describes_the_subset_file_and_parses_as_the_members_EmbedFont_takes()
    {
        byte[] subsetBytes = File.ReadAllBytes(Path(NotdefTofuRecipe.SubsetFile));
        using var handoff = JsonDocument.Parse(File.ReadAllBytes(Path(NotdefTofuRecipe.HandoffFile)));
        JsonElement root = handoff.RootElement;

        root.GetProperty("irFontId").GetInt32().ShouldBe(Produced.Subset.IrFontId);
        root.GetProperty("subsetFile").GetString().ShouldBe(NotdefTofuRecipe.SubsetFile);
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
        foreach (string file in new[] { NotdefTofuRecipe.InputFile, NotdefTofuRecipe.HandoffFile })
        {
            byte[] bytes = File.ReadAllBytes(Path(file));

            (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBeFalse(file + " starts with a BOM");
            bytes.ShouldNotContain((byte)'\r', file + " carries a CR");
            bytes[^1].ShouldBe((byte)'\n', file + " lacks a final newline");
        }

        File.ReadAllBytes(Path(NotdefTofuRecipe.HandoffFile)).ShouldAllBe(octet => octet < 0x80);
    }

    [Fact]
    public void The_README_states_the_tag_the_subsets_length_and_digest_and_the_placeholder_count()
    {
        string readme = File.ReadAllText(TextRepoPaths.FixtureFile(NotdefTofuRecipe.Fixture, "README.md"));

        readme.ShouldContain(Produced.Subset.SubsetTag + "+" + NotdefTofuRecipe.Family);
        readme.ShouldContain(Produced.Subset.SubsetBytes.Length.ToString(CultureInfo.InvariantCulture));
        readme.ShouldContain(Convert.ToHexString(SHA256.HashData(Produced.Subset.SubsetBytes.Span)).ToLowerInvariant());
        readme.ShouldContain(NotdefTofuRecipe.MissingGlyphs.ToString(CultureInfo.InvariantCulture));
    }

    private static string Path(string file) => TextRepoPaths.FixtureFile(NotdefTofuRecipe.Fixture, file);

    private static bool Writing() =>
        string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal);
}
