using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// The recipe <c>spec/fixtures/PDF/min-text</c>'s <em>input</em> is built from, and the one place
/// that builds it: three strings with their sizes, colours and origins, plus two per-glyph offsets
/// the shaper would never produce — shaped and subset by the shipped FS-06 stages over the bundled
/// Carlito, then written out as the display list and the §11.6 handoff the FS-07 emitter is fed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the input of a PDF fixture is produced here, in FS-06's own suite.</b> FS-07's Fixtures
/// row for <c>PDF/min-text</c> is "PdfPig-extracted text equals source string exactly", and that
/// extraction runs over a real embedded font: the glyph ids in <c>input.ir.json</c> have to be
/// Carlito's, the subset has to carry exactly those glyphs, and the <c>ToUnicode</c> CMap has to
/// say what FS-06 §11.6's cluster maps say. All three come out of one shaping of the same strings,
/// and the only code that can do that shaping and subsetting is <c>Rendlio.Text</c>'s — which the
/// PDF test assembly may not reference: it holds the second implementation of <c>IPdfEmitter</c>,
/// and ADR-001's claim that such an implementation is writable against nothing above stage 6 is
/// proved by that assembly reaching nothing above stage 6. So this front produces the input and the
/// handoff and commits both beside the fixture, and <c>tests/Rendlio.Render.Pdf.Tests</c> reads the
/// committed files — exactly the shape of the real seam, where <c>Rendlio.Engine</c> hands the
/// emitter a <c>PdfFontPayload</c> it did not derive.
/// </para>
/// <para>
/// <b>What is committed, and who pins what.</b> <c>input.ir.json</c> is the canonical display list;
/// <c>font-0.handoff.json</c> is FS-06 §11.6's handoff for <c>fonts[0]</c> minus the bytes — the
/// tag, the em, the retained gids, and the two maps — and <c>font-0.subset.ttf</c> is the bytes,
/// whose SHA-256 the handoff states so the two files describe each other. <see cref="MinTextRecipeTests"/>
/// asserts all three are what this recipe produces today, and regenerates them under
/// <c>RENDLIO_WRITE_FIXTURES=1</c>; the PDF assembly's <c>MinTextFixtureTests</c> asserts the
/// fixture's <em>outputs</em> — the content stream, the CMap, the whole document — are what the
/// emitter produces from these inputs. A shaper or subsetter change therefore surfaces here first,
/// as a diff in the input, before it can surface there as a puzzling change in a PDF.
/// </para>
/// <para>
/// <b>What each run is for.</b> The first is plain ASCII with digits and punctuation — the ordinary
/// case, whose <c>TJ</c> array shows the shaper's kerning against the font's advances. The second
/// carries Carlito's <c>fi</c> ligature typed as two letters, so one glyph maps to a two-character
/// string in the CMap (FS-06 §11.6's lead-glyph rule); its last glyph is pulled left by a
/// <c>dx</c>, which is the case FS-07 §4's literal adjustment formula omits and the pen-tracked form
/// handles. The third has a glyph with a non-zero <c>dy</c> — a subscript, <c>+y</c> down — which is
/// the case FS-07 §4's fresh-<c>Tm</c> rule exists for; it is drawn at a second size and in a second
/// colour so both operands appear in the golden with a value other than the first run's.
/// </para>
/// <para>
/// <b>The ligature is spelled one way only, on purpose.</b> FS-06 OPEN-14 chooses the shortest
/// string when two clusters of one document reach one gid, and Carlito's <c>fi</c> is that row's own
/// counterexample: a document that also typed U+FB01 would extract both spellings as the
/// presentation form, and the fixture's key assertion would be false by design. The row is this
/// front's to close and the fixture stays out of its subject, as <c>TXT/subset-determinism</c> does.
/// </para>
/// </remarks>
internal static class MinTextRecipe
{
    /// <summary>The fixture this recipe produces the input of.</summary>
    internal const string Fixture = "PDF/min-text";

    /// <summary>The display list's file (REG004's slot for an emitter fixture).</summary>
    internal const string InputFile = "input.ir.json";

    /// <summary>FS-06 §11.6's handoff for <c>fonts[0]</c>, minus the bytes.</summary>
    internal const string HandoffFile = "font-0.handoff.json";

    /// <summary>The bytes: the FS-06 §11.2–§11.4 subset font file.</summary>
    internal const string SubsetFile = "font-0.subset.ttf";

    /// <summary>The family every run asks for — FS-06 §2's bundled Carlito, resolved at §1 step 3.</summary>
    internal const string Family = "Carlito";

    /// <summary>The page width, in points.</summary>
    internal const double WidthPt = 288.0;

    /// <summary>The page height, in points.</summary>
    internal const double HeightPt = 144.0;

    /// <summary>The document title — <c>IrMeta.Title</c>, which FS-07 §9's first rule writes verbatim.</summary>
    internal const string Title = "Minimal text";

    /// <summary>The SHA-256 of the empty input, as every emitter fixture's <c>meta.sourceSha256</c> spells it.</summary>
    internal const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>The index of the run whose last glyph carries the <c>dx</c>.</summary>
    internal const int LigatureRun = 1;

    /// <summary>The index of the run whose middle glyph carries the <c>dy</c>.</summary>
    internal const int RaisedRun = 2;

    /// <summary>The recipe: what is drawn, where, and with which offsets the shaper did not make.</summary>
    internal static IReadOnlyList<TextRecipe> Runs { get; } =
    [
        new("Total 1,234.50", 12.0, 0x000000FFu, 24.0, 40.0, []),
        new("Profit", 12.0, 0x000000FFu, 24.0, 72.0, [new GlyphOffset(4, -0.75, 0.0)]),
        new("H2O", 16.0, 0x1F3864FFu, 24.0, 112.0, [new GlyphOffset(1, 0.0, 3.0)]),
    ];

    /// <summary>The location the shaping and the subsetting are reported at.</summary>
    internal static ReportLocation Location { get; } = ReportLocation.ForCell("Sheet1", "A1");

    /// <summary>The recipe built once per test process: shaping and subsetting Carlito is not free.</summary>
    internal static Produced Shared => SharedOnce.Value;

    private static readonly Lazy<Produced> SharedOnce = new(Build);

    /// <summary>Shapes the recipe, subsets the face, and returns the canonical document with its handoff.</summary>
    /// <returns>The produced input.</returns>
    internal static Produced Build()
    {
        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(new FontResolverOptions(), report);
        using var shaper = new TextShaper(resolver, report);

        List<IrOp> ops = [new IrFillRectOp(new IrRect(0.0, 0.0, WidthPt, HeightPt), 0xFFFFFFFFu)];
        List<IrTextOp> shaped = [];
        foreach (TextRecipe recipe in Runs)
        {
            ShapedLine line = shaper.Shape(
                [new StyledRun(recipe.Text, new FontKey(Family, Bold: false, Italic: false), recipe.SizePt, recipe.Rgba)],
                Location);

            IrTextOp op = line.Ops.Count == 1
                ? line.Ops[0]
                : throw new InvalidOperationException($"'{recipe.Text}' shaped to {line.Ops.Count} runs; the recipe wants one.");
            shaped.Add(op);

            IrGlyph[] glyphs = [.. op.Glyphs];
            foreach (GlyphOffset offset in recipe.Offsets)
            {
                glyphs[offset.Index] = glyphs[offset.Index] with { DxPt = offset.DxPt, DyPt = offset.DyPt };
            }

            ops.Add(op with { XPt = recipe.XPt, YBaselinePt = recipe.YBaselinePt, Glyphs = glyphs });
        }

        // The shaper's own union, not one assembled beside it: FS-06 §11.1's accumulator is
        // TextShaper.Usage (OPEN-17), so the handoff this fixture commits comes off the same route
        // a conversion takes. A recipe that added lines to a GlyphUsage of its own would still
        // produce these bytes and would stop proving that the shipped route does.
        FontSubset subset = new FontSubsetter(resolver, report).SubsetAll(shaper.Usage, Location).Single();
        var document = new DocumentIr(
            "1.0",
            new IrMeta("0.0.0", EmptySha256, Deterministic: true, Title),
            resolver.ToIrFonts(),
            [],
            [new IrPage(WidthPt, HeightPt, ops)]);

        byte[] canonical = IrJson.WriteUtf8(document);
        return new Produced(IrJson.ReadUtf8(canonical), canonical, subset, shaped, Handoff(subset));
    }

    /// <summary>
    /// FS-06 §11.6's handoff as one JSON document — every member but the bytes, in the order
    /// <c>EmbedFont</c> takes them, with the bytes' SHA-256 so the two committed files describe each
    /// other. Written by hand, LF-terminated, ASCII, keys and gids in the handoff's own ascending
    /// order, so the file is the same on every host.
    /// </summary>
    /// <param name="subset">The handoff.</param>
    /// <returns>The JSON text.</returns>
    internal static string Handoff(FontSubset subset)
    {
        var json = new StringBuilder();
        json.Append("{\n");
        json.Append("  \"irFontId\": ").Append(subset.IrFontId.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        json.Append("  \"subsetFile\": \"").Append(SubsetFile).Append("\",\n");
        json.Append("  \"subsetSha256\": \"").Append(Convert.ToHexString(SHA256.HashData(subset.SubsetBytes.Span)).ToLowerInvariant()).Append("\",\n");
        json.Append("  \"subsetTag\": \"").Append(subset.SubsetTag).Append("\",\n");
        json.Append("  \"unitsPerEm\": ").Append(subset.UnitsPerEm.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        json.Append("  \"glyphCount\": ").Append(subset.GlyphCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        json.Append("  \"usedGids\": [")
            .Append(string.Join(", ", subset.UsedGids.Select(static gid => gid.ToString(CultureInfo.InvariantCulture))))
            .Append("],\n");

        json.Append("  \"gidToAdvance\": {\n");
        json.Append(string.Join(
            ",\n",
            subset.GidToAdvance.Select(static entry =>
                "    \"" + entry.Key.ToString(CultureInfo.InvariantCulture) + "\": " + entry.Value.ToString(CultureInfo.InvariantCulture))));
        json.Append("\n  },\n");

        json.Append("  \"gidToUnicode\": {\n");
        json.Append(string.Join(
            ",\n",
            subset.GidToUnicode.Select(static entry =>
                "    \"" + entry.Key.ToString(CultureInfo.InvariantCulture) + "\": " + JsonString(entry.Value))));
        json.Append("\n  }\n");
        json.Append("}\n");
        return json.ToString();
    }

    /// <summary>A string as a JSON literal, ASCII only: the two characters JSON must escape, control characters, and everything above U+007E as <c>\uXXXX</c>.</summary>
    /// <param name="value">The string.</param>
    /// <returns>The literal, quotes included.</returns>
    private static string JsonString(string value)
    {
        var literal = new StringBuilder("\"");
        foreach (char unit in value)
        {
            switch (unit)
            {
                case '"':
                    literal.Append("\\\"");
                    break;
                case '\\':
                    literal.Append("\\\\");
                    break;
                default:
                    if (unit is < ' ' or > '~')
                    {
                        literal.Append("\\u").Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        literal.Append(unit);
                    }

                    break;
            }
        }

        return literal.Append('"').ToString();
    }

    /// <summary>One run of the recipe.</summary>
    /// <param name="Text">The string, as a cell would store it — and the string a reader must give back.</param>
    /// <param name="SizePt">The em size.</param>
    /// <param name="Rgba">The colour, opaque.</param>
    /// <param name="XPt">The pen origin's x.</param>
    /// <param name="YBaselinePt">The baseline.</param>
    /// <param name="Offsets">Per-glyph offsets applied after shaping.</param>
    internal sealed record TextRecipe(
        string Text,
        double SizePt,
        uint Rgba,
        double XPt,
        double YBaselinePt,
        IReadOnlyList<GlyphOffset> Offsets);

    /// <summary>An offset written onto one glyph of a shaped run.</summary>
    /// <param name="Index">The glyph's index in visual order.</param>
    /// <param name="DxPt">Its <c>dxPt</c>.</param>
    /// <param name="DyPt">Its <c>dyPt</c>, <c>+y</c> down.</param>
    internal readonly record struct GlyphOffset(int Index, double DxPt, double DyPt);

    /// <summary>What the recipe produced.</summary>
    /// <param name="Document">The display list as the committed canonical file carries it.</param>
    /// <param name="CanonicalIr">Those canonical bytes — what <c>input.ir.json</c> holds.</param>
    /// <param name="Subset">FS-06 §11.6's handoff, whole.</param>
    /// <param name="ShapedRuns">The runs as the shaper produced them, before the recipe's offsets and origins.</param>
    /// <param name="HandoffJson">The handoff minus the bytes — what <c>font-0.handoff.json</c> holds.</param>
    internal sealed record Produced(
        DocumentIr Document,
        byte[] CanonicalIr,
        FontSubset Subset,
        IReadOnlyList<IrTextOp> ShapedRuns,
        string HandoffJson);
}
