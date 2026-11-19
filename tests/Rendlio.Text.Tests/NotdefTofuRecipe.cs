using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// The recipe <c>spec/fixtures/PDF/a2b-notdef-tofu</c>'s <em>input</em> is built from, and the one
/// place that builds it: three strings carrying a character no available font covers, shaped and
/// subset by the shipped FS-06 stages over the bundled Carlito, then written out as the display
/// list and the §11.6 handoff the FS-07 emitter is fed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the input of a PDF fixture is produced here, in FS-06's own suite.</b> The same reason
/// <see cref="MinTextRecipe"/> is: the gids in <c>input.ir.json</c> have to be the ones FS-06 §6
/// step 7's chain actually produces, the subset has to be the one FS-06 §11 actually writes for
/// them, and only <c>Rendlio.Text</c> can do either — which the PDF test assembly may not
/// reference, because it holds the second implementation of <c>IPdfEmitter</c> and ADR-001's claim
/// that such an implementation is writable against nothing above stage 6 is proved by that assembly
/// reaching nothing above stage 6.
/// </para>
/// <para>
/// <b>The missing character is U+2318 PLACE OF INTEREST SIGN, and the choice is load-bearing.</b>
/// Two properties are needed and no ordinary "exotic" character has both. It must be uncovered by
/// the <em>whole</em> FS-06 §6.4 chain — neither bundled face has it, and with no
/// <c>--fonts-dir</c> the chain ends at the last-resort Carlito, so §6 step 7 draws gid 0 and
/// FS-06 §10's W5004 is raised beside it. And it must stay <em>inside</em> a Latin run: its
/// <c>Script</c> is <c>Common</c>, so FS-06 §6.2's itemizer attaches it to its neighbours instead
/// of cutting a run at it — which is what makes the middle-of-a-run case reachable at all. A
/// Han or Thai character would have been cut into a run of its own and the interesting case would
/// have quietly become the trivial one. Measured, not assumed: <see cref="Runs"/>'s first entry
/// shapes to five glyphs in one run with gid 0 third, and
/// <c>NotdefTofuRecipeTests</c> asserts exactly that.
/// </para>
/// <para>
/// <b>What each run is for.</b> The first puts the missing glyph in the <b>middle</b> — the case
/// FS-07 §7 row 5 turns on, because a path draws nothing to a viewer's pen and every glyph after it
/// would shift if the emitter did not restart its text matrix. The second carries a leading
/// placeholder, an adjacent <b>pair</b>, and a trailing one, so a stretch of shown glyphs is broken
/// at every position it can be broken at. The third is a run that is <b>nothing but</b> a
/// placeholder, at a second size and in a second colour: it is the run for which no text object is
/// written at all, and it is the second scale the same <c>glyf</c> record is drawn at.
/// </para>
/// <para>
/// <b>Six placeholders, and that number is the fixture's point.</b> W7002 is one entry per document
/// carrying a count, so a fixture with one missing glyph could not tell a per-glyph warning from a
/// per-document one, and a fixture with all of them in one run could not tell a per-run one either.
/// </para>
/// </remarks>
internal static class NotdefTofuRecipe
{
    /// <summary>The fixture this recipe produces the input of.</summary>
    internal const string Fixture = "PDF/a2b-notdef-tofu";

    /// <summary>The display list's file (REG004's slot for an emitter fixture).</summary>
    internal const string InputFile = "input.ir.json";

    /// <summary>FS-06 §11.6's handoff for <c>fonts[0]</c>, minus the bytes.</summary>
    internal const string HandoffFile = "font-0.handoff.json";

    /// <summary>The bytes: the FS-06 §11.2–§11.4 subset font file.</summary>
    internal const string SubsetFile = "font-0.subset.ttf";

    /// <summary>The family every run asks for — FS-06 §2's bundled Carlito, resolved at §1 step 3.</summary>
    internal const string Family = "Carlito";

    /// <summary>
    /// U+2318 PLACE OF INTEREST SIGN: the character no available font covers, which FS-06 §6 step 7
    /// therefore draws as gid 0 of the last-resort face.
    /// </summary>
    internal const string Missing = "⌘";

    /// <summary>How many glyphs of the whole page shape to gid 0 — the <c>{count}</c> W7002 carries.</summary>
    internal const int MissingGlyphs = 6;

    /// <summary>The page width, in points.</summary>
    internal const double WidthPt = 288.0;

    /// <summary>The page height, in points.</summary>
    internal const double HeightPt = 144.0;

    /// <summary>The document title — <c>IrMeta.Title</c>, which FS-07 §9's first rule writes verbatim.</summary>
    internal const string Title = "Missing glyphs";

    /// <summary>The SHA-256 of the empty input, as every emitter fixture's <c>meta.sourceSha256</c> spells it.</summary>
    internal const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>The index of the run whose placeholder is in the middle — FS-07 §7 row 5's own case.</summary>
    internal const int MiddleRun = 0;

    /// <summary>The index of the run that is nothing but a placeholder.</summary>
    internal const int LonePlaceholderRun = 2;

    /// <summary>The recipe: what is drawn, where, and at which size and colour.</summary>
    internal static IReadOnlyList<TextRecipe> Runs { get; } =
    [
        new("AB" + Missing + "CD", 12.0, 0x000000FFu, 24.0, 40.0),
        new(Missing + "AB" + Missing + Missing + "CD" + Missing, 12.0, 0x000000FFu, 24.0, 76.0),
        new(Missing, 16.0, 0x1F3864FFu, 24.0, 112.0),
    ];

    /// <summary>The location the shaping and the subsetting are reported at.</summary>
    internal static ReportLocation Location { get; } = ReportLocation.ForCell("Sheet1", "A1");

    /// <summary>The recipe built once per test process: shaping and subsetting Carlito is not free.</summary>
    internal static Produced Shared => SharedOnce.Value;

    private static readonly Lazy<Produced> SharedOnce = new(Build);

    /// <summary>Shapes the recipe, subsets the face, and returns the canonical document with its handoff.</summary>
    /// <returns>The produced input.</returns>
    /// <exception cref="InvalidOperationException">A recipe string did not shape to exactly one run.</exception>
    internal static Produced Build()
    {
        var report = new ReportBuilder(TextWarnings.Messages);
        var resolver = new FontResolver(new FontResolverOptions(), report);
        using var shaper = new TextShaper(resolver, report);
        var usage = new GlyphUsage();

        List<IrOp> ops = [new IrFillRectOp(new IrRect(0.0, 0.0, WidthPt, HeightPt), 0xFFFFFFFFu)];
        List<IrTextOp> shaped = [];
        foreach (TextRecipe recipe in Runs)
        {
            ShapedLine line = shaper.Shape(
                [new StyledRun(recipe.Text, new FontKey(Family, Bold: false, Italic: false), recipe.SizePt, recipe.Rgba)],
                Location);
            usage.Add(line);

            IrTextOp op = line.Ops.Count == 1
                ? line.Ops[0]
                : throw new InvalidOperationException(
                    $"'{recipe.Text}' shaped to {line.Ops.Count} runs; the recipe wants one, because "
                    + "a placeholder in the middle of a run is the case FS-07 §7 row 5 turns on and a "
                    + "run cut at it would not be that case.");

            shaped.Add(op);
            ops.Add(op with { XPt = recipe.XPt, YBaselinePt = recipe.YBaselinePt });
        }

        FontSubset subset = new FontSubsetter(resolver, report).SubsetAll(usage, Location).Single();
        var document = new DocumentIr(
            "1.0",
            new IrMeta("0.0.0", EmptySha256, Deterministic: true, Title),
            resolver.ToIrFonts(),
            [],
            [new IrPage(WidthPt, HeightPt, ops)]);

        byte[] canonical = IrJson.WriteUtf8(document);
        return new Produced(
            IrJson.ReadUtf8(canonical),
            canonical,
            subset,
            shaped,
            HandoffJson.Write(subset, SubsetFile));
    }

    /// <summary>One run of the recipe. Unlike <see cref="MinTextRecipe"/>'s there are no offsets:
    /// this fixture's subject is the substitution, and a <c>dx</c> or a <c>dy</c> on top of it would
    /// make a failing assertion ambiguous between the two rules.</summary>
    /// <param name="Text">The string, as a cell would store it.</param>
    /// <param name="SizePt">The em size.</param>
    /// <param name="Rgba">The colour, opaque.</param>
    /// <param name="XPt">The pen origin's x.</param>
    /// <param name="YBaselinePt">The baseline.</param>
    internal sealed record TextRecipe(string Text, double SizePt, uint Rgba, double XPt, double YBaselinePt);

    /// <summary>What the recipe produced.</summary>
    /// <param name="Document">The display list as the committed canonical file carries it.</param>
    /// <param name="CanonicalIr">Those canonical bytes — what <c>input.ir.json</c> holds.</param>
    /// <param name="Subset">FS-06 §11.6's handoff, whole.</param>
    /// <param name="ShapedRuns">The runs as the shaper produced them, before the recipe's origins.</param>
    /// <param name="HandoffJson">The handoff minus the bytes — what <c>font-0.handoff.json</c> holds.</param>
    internal sealed record Produced(
        DocumentIr Document,
        byte[] CanonicalIr,
        FontSubset Subset,
        IReadOnlyList<IrTextOp> ShapedRuns,
        string HandoffJson);
}
